using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lowering;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Analysis;

/// <summary>
/// Follows every path through a lowered function body to find out which code is
/// reachable and which locals are assigned at each point, and through the code that creates an
/// object which of its properties are. It reports:
/// <list type="bullet">
/// <item>reading a local, or passing it to a <c>ref</c> parameter, where it is not assigned on every path (rules 6.3, 6.7);</item>
/// <item>assigning a <c>let</c>, or passing it to an <c>out</c> parameter, where it may already have been assigned (rule 6.2);</item>
/// <item>reading a property of an object that is being created, or using the object in any other way,
/// before the property, or every one, is assigned, and constructors that leave one unassigned (rule 4.6.3);</item>
/// <item>using a member of such an object that a subclass can override, as a warning (rule 4.7.4);</item>
/// <item>using a function in an initializer at the top level that reads the property being
/// initialized or a later one, as a warning (rule 4.22.7, see <see cref="EarlyReads"/>);</item>
/// <item>unreachable statements (rule 6.28);</item>
/// <item>a function that returns a value whose end is reachable.</item>
/// </list>
/// </summary>
/// <remarks>
/// The analysis runs on the lowered program, so it only follows <c>if</c>, loops,
/// blocks and jumps: <c>when</c>, <c>for</c> and range tests reach it as the code they
/// run as. Lowered nodes keep the syntax of the source they came from, so diagnostics
/// point at the source.
/// <para>
/// It walks the tree with an abstract <see cref="State"/>. Branches split the state and
/// join it again afterwards. A condition ends in two states, one where it is true and one where it is
/// false, and a value that may be null in one where it is null and one where it is not, so a branch
/// starts with what is assigned on the paths that enter it. A loop can be left through its condition or a <c>break</c>,
/// and its head is reached from its entry, the end of its body, or a <c>continue</c>; it
/// is walked repeatedly, without reporting, until the state at its head stops changing,
/// and then once more to report. Each walk of an outer loop reaches an inner one with the
/// state of the walk before, joined with that of more paths. So the inner loop goes on from
/// the head it had, and is not walked to find its head again if no path added anything:
/// the time does not double with each nested loop.
/// </para>
/// </remarks>
internal sealed class FlowAnalysis : LoweredTreeVisitor
{
    private readonly DiagnosticBag _diagnostics;
    private State _state;

    // Whether the point the lowerer marked unreachable can be reached.
    private bool _reachesUnreachable;

    // The locals that start with a value, and so are assigned wherever they can be used. They are not in the state, which each
    // branch copies, because the lowerer adds many.
    private readonly HashSet<ValueSymbol> _initialized = [];

    // The properties that must be assigned before the object that the code creates can be used, in
    // source order. There are none in code that creates no object.
    private readonly ImmutableArray<PropertySymbol> _properties;

    // Where an object, or a property of it, that is not assigned yet has been reported as used. A compound assignment
    // calls the getter and the setter of a property that it names once.
    private readonly HashSet<TextSpan> _reportedUses = [];

    // The calls of setters that FlowAnalysisResult.FirstAssignments has.
    private readonly HashSet<BoundCallExpression> _firstAssignments = [];

    // The properties that FlowAnalysisResult.UnassignedProperties has.
    private readonly HashSet<PropertySymbol> _unassigned = [];

    // Whether the code creates an object that may be one of a subclass, whose overrides then run too early.
    private readonly bool _mayRunOverrides;

    // Where a member that a subclass can override has been reported as used. A compound assignment uses it twice.
    private readonly HashSet<TextSpan> _reportedOverridable = [];

    // The constructor whose body is walked, or null anywhere else.
    private ConstructorSymbol? _constructor;

    // Whether the body that is walked is that of a constructor with ': self(...)' in its header.
    private bool _isAfterDelegation;

    // Off while a loop body is walked to find the state at the loop's head.
    private bool _reporting = true;

    // What is assigned after a value that the lowerer has stored in a local, where that is null and where it is not.
    private readonly Dictionary<VariableSymbol, (State WhenNull, State WhenPresent)> _storedOutcomes = [];

    // What is assigned after a call whose result the lowerer has stored in a local, where that is true and where it is false.
    private readonly Dictionary<VariableSymbol, (State WhenTrue, State WhenFalse)> _storedResults = [];

    // The local that stands for each operand of a comparison, or argument of a call, while the ones after it are walked, as if the
    // lowerer had stored it.
    private readonly Dictionary<BoundExpression, VariableSymbol> _operands = [];

    // What is assigned in the innermost 'try' around the code being walked, or null outside one.
    private HashSet<ValueSymbol>? _assignedInTry;

    // The 'return's of a constructor found so far in the innermost 'try' with a 'finally' whose 'try' or 'catch' blocks are being
    // walked, with what is assigned at each, or null outside one.
    private List<(SyntaxNode Syntax, State Path)>? _returns;

    // The states at the jumps to each loop's exit and to its continue point.
    private readonly Dictionary<LoopTarget, List<State>> _breaks = new();
    private readonly Dictionary<LoopTarget, List<State>> _continues = new();

    // Those found so far in the innermost 'try' with a 'finally' whose 'try' or 'catch' blocks are being walked, each with the index of its
    // state, or null outside one. A loop in the 'try' may have ended.
    private List<(Dictionary<LoopTarget, List<State>> Jumps, LoopTarget Loop, int Index)>? _jumpsInTry;

    // The state last found at the head of each loop.
    private readonly Dictionary<LoopTarget, State> _heads = new();

    // The loops whose bodies enclose the code being walked, innermost on top.
    private readonly Stack<LoopTarget> _enclosingLoops = new();

    // Where what the walked code uses is recorded, or null if that is not needed.
    private EarlyReads.Code? _code;

    private FlowAnalysis(DiagnosticBag diagnostics, ImmutableArray<PropertySymbol> properties)
    {
        _diagnostics = diagnostics;
        _properties = properties;
        _state = State.Start(properties);
    }

    /// <summary>
    /// Creates the analysis of code that creates the objects of <paramref name="type"/>.
    /// </summary>
    private FlowAnalysis(DiagnosticBag diagnostics, BoundDeclaredType type)
        : this(diagnostics, type.PropertiesToAssign)
        => _mayRunOverrides = type.Symbol is ClassSymbol { CanBeExtended: true };

    /// <summary>
    /// Analyzes the parameter defaults and the body of every constructor and function of
    /// <paramref name="program"/>, and the initializers of its types and of its top-level properties.
    /// The code that has one of the <paramref name="errors"/> of the parser and the binder is left out (rule 6.29).
    /// </summary>
    public static FlowAnalysisResult Analyze(LoweredProgram program, CodeWithErrors errors)
    {
        var diagnostics = new DiagnosticBag();
        HashSet<BoundCallExpression> firstAssignments = [];
        HashSet<PropertySymbol> unassigned = [];
        var earlyReads = program.Properties.Symbols.IsEmpty ? null : new EarlyReads();
        var constructors = program.Types.SelectMany(static type => type.Constructors);
        foreach (var (parameter, value) in constructors.Concat<BoundCallable>(program.Functions).SelectMany(static callable => callable.Parameters.Zip(callable.Defaults)))
        {
            var code = earlyReads?.CodeOf(parameter);
            if (value is null)
                continue;
            if (errors.Has(value))
            {
                code?.HasError = true;
                continue;
            }

            DiagnosticBag found = [];
            new FlowAnalysis(found, properties: []) { _code = code }.Visit(value);
            AddFound(found);
        }

        // An initializer that names a top-level property too early is reported by the binder (rule 4.22.7). After one that never ends, the
        // next one can't be reached. One of a property whose type is unknown is no assignment. The first one that
        // can't be reached may be one that is left out; the ones after it are then not reported.
        FlowAnalysis? before = null;
        foreach (var store in program.Properties.Initializers.Statements.OfType<BoundFieldAssignmentStatement>())
        {
            var code = earlyReads?.AddInitializer(((BackingFieldSymbol)store.Field).Property);
            if (errors.Has(store.Value))
            {
                code?.HasError = true;
                before?._state.MarkEndReported();
                continue;
            }

            DiagnosticBag found = [];
            var initializer = new FlowAnalysis(found, properties: []) { _code = code };
            if (before is not null)
                initializer._state = before._state;
            initializer.ReportIfUnreachable(store.Syntax, isInSource: true);
            initializer.Visit(store.Value);
            AddFound(found);
            before = initializer;
        }

        foreach (var type in program.Types)
        {
            if (errors.Has(type))
            {
                earlyReads?.CodeOf(type.Symbol).HasError = true;
                foreach (var constructor in type.Constructors)
                    earlyReads?.CodeOf(constructor.Symbol).HasError = true;
                // Any of them may be one that is not assigned.
                unassigned.UnionWith(type.PropertiesToAssign);
                continue;
            }

            DiagnosticBag found = [];
            var construction = AnalyzeConstruction(type, found, earlyReads);
            AddFound(found);
            firstAssignments.UnionWith(construction._firstAssignments);
            unassigned.UnionWith(construction._unassigned);
        }

        foreach (var function in program.Functions)
        {
            var symbol = function.Symbol;
            var code = earlyReads?.CodeOf(symbol);
            if (function.Body is not { } body)
                continue;
            if (errors.Has(function))
            {
                code?.HasError = true;
                continue;
            }

            // A function that returns a value or 'Nothing' must not be able to fall off its end.
            var returnType = symbol.ReturnType;
            DiagnosticBag found = [];
            var completes = Analyze(body, found, code);
            if (completes && returnType != TypeSymbol.Unit)
                ReportEnd(function, found);
            AddFound(found);
        }

        earlyReads?.Report(diagnostics);
        return new FlowAnalysisResult(diagnostics, firstAssignments, unassigned, earlyReads);

        // Unreachable code is left out beside another error, which may be the reason that no path gets there (rule 6.28).
        void AddFound(DiagnosticBag found)
        {
            var isAlone = found.All(static diagnostic => diagnostic.Severity != DiagnosticSeverity.Error || IsUnreachableCode(diagnostic));
            diagnostics.AddRangeExcept(found, isAlone ? FrozenSet<Diagnostic>.Empty : found.Where(IsUnreachableCode).ToHashSet());
        }

        static bool IsUnreachableCode(Diagnostic diagnostic) => diagnostic.Descriptor == DiagnosticDescriptors.Binder.UnreachableCode;
    }

    /// <summary>
    /// Reports that the end of <paramref name="function"/>, which returns a value or <c>Nothing</c>, can be reached.
    /// </summary>
    private static void ReportEnd(BoundFunction function, DiagnosticBag diagnostics)
    {
        var symbol = function.Symbol;
        var returnType = symbol.ReturnType;
        ImmutableArray<DiagnosticNote> notes = function.MissingReturn is { } value ? [new(value, "write 'return' here to return this value")] : [];
        if (symbol is AccessorSymbol { Property.Name: var property, Syntax: { } accessor })
        {
            diagnostics.Report(DiagnosticDescriptors.Binder.MissingValueOfGetter, accessor.Keyword.Span, notes, property, returnType.Name);
            return;
        }

        var declaration = symbol.Declaration
            ?? throw new UnreachableException($"Function '{symbol.Name}' has no declaration.");
        if (returnType == TypeSymbol.Nothing)
            diagnostics.Report(DiagnosticDescriptors.Binder.FunctionMustNeverComplete, declaration.Name.Span, symbol.DisplayName);
        else
            diagnostics.Report(DiagnosticDescriptors.Binder.MissingReturnValue, declaration.Name.Span, notes, symbol.DisplayName, returnType.Name);
    }

    /// <summary>
    /// Analyzes a lowered <paramref name="body"/>, reporting into <paramref name="diagnostics"/> and
    /// recording what it uses in <paramref name="code"/>, and returns whether its end is reachable:
    /// the end of the block, or the <see cref="BoundUnreachableStatement"/> that the lowerer ends a
    /// function that returns a value with. The <c>return</c> that the lowerer ends a <c>Unit</c>
    /// function with makes the end of its body unreachable.
    /// </summary>
    private static bool Analyze(BoundBlockStatement body, DiagnosticBag diagnostics, EarlyReads.Code? code)
    {
        var analysis = new FlowAnalysis(diagnostics, properties: []) { _code = code };
        analysis.Visit(body);
        return analysis._reachesUnreachable || analysis._state.IsReachable;
    }

    /// <summary>
    /// Analyzes the code that creates the objects of <paramref name="type"/>. The initializers run in
    /// every constructor that does not delegate, after its call of the base constructor, so they are walked
    /// once, and the body of each of these constructors goes on from where they end. In one that delegates,
    /// the other constructor has assigned every property. <paramref name="earlyReads"/>, if any, gets what the code uses.
    /// </summary>
    /// <returns>
    /// The analysis, which has those of <see cref="FlowAnalysisResult.FirstAssignments"/> and
    /// <see cref="FlowAnalysisResult.UnassignedProperties"/> that the code has.
    /// </returns>
    private static FlowAnalysis AnalyzeConstruction(BoundDeclaredType type, DiagnosticBag diagnostics, EarlyReads? earlyReads)
    {
        var analysis = new FlowAnalysis(diagnostics, type);
        foreach (var property in type.Symbol.PrimaryConstructor?.Properties ?? [])
        {
            if (property is not null)
                analysis._state.Assign(property);
        }

        // The base class has no properties of the type, so its constructor assigns none.
        var start = analysis._state;
        Dictionary<BoundConstructor, State> baseCalls = [];
        foreach (var constructor in type.Constructors)
        {
            if (constructor.Delegates)
                continue;

            analysis._state = start.Clone();
            if (earlyReads is not null)
            {
                analysis._code = earlyReads.CodeOf(constructor.Symbol);
                analysis._code.Runs.Add(earlyReads.CodeOf(type.Symbol));
            }

            analysis.VisitOptional(constructor.Call);
            baseCalls.Add(constructor, analysis._state);
        }

        // The initializers run right after the base call. So if none ends, the first of them is the first code that can't be reached,
        // unless a statement in the header of each constructor has been reported for that. An interface has no constructors.
        analysis._state = baseCalls.Values.Where(static called => !called.IsEndReported)
            .DefaultIfEmpty(baseCalls.Values.FirstOrDefault(start))
            .Aggregate(State.Join);
        analysis._code = earlyReads?.CodeOf(type.Symbol);
        analysis.ReportIfUnreachable(type.Initializers.Statements.FirstOrDefault()?.Syntax, isInSource: true);
        analysis.VisitSequence(type.Initializers.Statements, type.Initializers.Syntax);

        // The body of a constructor comes after the initializers, unless its base call never ends. If no path gets out of the
        // initializers, each body is reported, unless one of them has been.
        var initialized = analysis._state;
        var bodies = baseCalls.ToDictionary(static call => call.Key, call => call.Value.IsReachable ? initialized.CloneForOtherCode() : call.Value);
        foreach (var constructor in type.Constructors)
        {
            if (!bodies.TryGetValue(constructor, out var body))
            {
                var delegating = new FlowAnalysis(diagnostics, type) { _code = earlyReads?.CodeOf(constructor.Symbol), _isAfterDelegation = true };
                delegating.VisitOptional(constructor.Call);
                delegating.Visit(constructor.Body);
                continue;
            }

            analysis._constructor = constructor.Symbol;
            analysis._code = earlyReads?.CodeOf(constructor.Symbol);
            analysis._state = body;
            analysis.Visit(constructor.Body);
            analysis.CheckEveryPropertyIsAssigned(end: null);
        }

        return analysis;
    }

    // ---- Statements ----

    /// <summary>
    /// Visits the statements of a block, or of code that the lowerer has made a block, with <paramref name="syntax"/>. The first one
    /// that can't be reached is reported once, if the source wrote it, and so is the value of <paramref name="block"/>, the
    /// block expression that they are in, if any. The caller visits the value, and calls <see cref="EnterBlock"/> before and
    /// <see cref="State.Leave"/> after both.
    /// </summary>
    private void VisitSequence(IReadOnlyList<BoundStatement> statements, SyntaxNode? syntax, BoundBlockExpression? block = null)
    {
        var previous = (syntax as Block)?.OpenBrace?.Span;
        foreach (var statement in statements)
        {
            ReportIfUnreachable(statement.Syntax, StartsAfter(statement.Syntax, previous));

            // A local that the lowerer stores an operand in has the syntax of the construct that the block stands for. The
            // block of a 'when' only stores its subject.
            if (statement is BoundVariableDeclaration { Initializer: { } operand } stored && (stored.Syntax == block?.Syntax || block?.Syntax is WhenExpression) && MayBeNull(operand))
                Store(stored.Variable, operand);
            else if (statement is BoundVariableDeclaration { Variable: var returned, Initializer: BoundCallExpression call, Syntax: CallExpression callSyntax } && callSyntax == block?.Syntax)
                StoreResult(returned, call);
            else
                Visit(statement);

            // A safe call on a receiver whose type is not nullable always runs (rule 6.7.1).
            if (statement is BoundVariableDeclaration { Variable: { IsCopyOfNullable: true } receiver, Initializer: { } value } && !MayBeNull(value))
                _storedOutcomes[receiver] = (State.Impossible(_state), _state.Clone());
            previous = statement.Syntax?.Span ?? previous;
        }

        // The value of a block is its last statement, and that of a 'when' may be the body of its last entry.
        if (block?.Value is not { } result)
            return;
        if (syntax is Block { Statements: [.., var last] })
            ReportIfUnreachable(last, isInSource: true);
        else
            ReportBranchIfUnreachable(result.Syntax, syntax is WhenEntry || StartsAfter(result.Syntax, previous));

        // Code that the lowerer adds for a construct has the construct's span, so code it adds before or after the code it
        // keeps does not start after the code before it. Statements the source wrote do.
        static bool StartsAfter(SyntaxNode? code, TextSpan? previous) => code?.Span.Start >= previous?.End;
    }

    /// <summary>
    /// Enters the block with <paramref name="syntax"/>, and returns what counts as the end of the paths that end in it for the code
    /// after it: after a block that can be entered, the first statement that can't be reached is reported even if one in the block
    /// has been. For any other block, and for code that the lowerer has made one, it returns <see langword="null"/>.
    /// </summary>
    private PathEnd? EnterBlock(SyntaxNode? syntax)
        => _state.IsReachable && syntax is Block ? new PathEnd() : null;

    /// <summary>
    /// Reports the statement <paramref name="syntax"/> if it is the first one that can't be reached. Code that the lowerer adds,
    /// which is not <paramref name="isInSource"/>, is not reported. Of a block, as that of an <c>init</c>, the first statement is
    /// reported when it is visited.
    /// </summary>
    private void ReportIfUnreachable(SyntaxNode? syntax, bool isInSource)
    {
        // The walks of a loop that do not report leave the statement to the one that does.
        if (_state.IsReachable || _state.IsEndReported || !_reporting || !isInSource || syntax is null or Block)
            return;

        Report(DiagnosticDescriptors.Binder.UnreachableCode, syntax.Span);
        _state.MarkEndReported();
    }

    /// <summary>
    /// Reports <paramref name="syntax"/>, the body of an entry of a <c>when</c> or the <c>if</c> after an <c>else</c>, like
    /// <see cref="ReportIfUnreachable"/>. The bodies of the entries that a <c>when</c> goes on with are reported when it is visited.
    /// </summary>
    private void ReportBranchIfUnreachable(SyntaxNode? syntax, bool isInSource)
    {
        if (syntax is not WhenEntry)
            ReportIfUnreachable(syntax, isInSource);
    }

    /// <summary>
    /// Goes on from <paramref name="state"/> in <paramref name="branch"/>, one of the two of <paramref name="conditional"/>. The
    /// branches of a ternary, and those that the lowerer adds, which have the syntax of the conditional, are no statements.
    /// </summary>
    private void EnterBranch(BoundIfExpression conditional, BoundExpression? branch, State state)
    {
        _state = state;
        if (conditional.Syntax is IfExpression or WhenEntry && branch is not null && branch.Syntax != conditional.Syntax)
            ReportBranchIfUnreachable(conditional.Syntax is WhenEntry entry && branch == conditional.Then ? entry.Body : branch.Syntax, isInSource: true);
    }

    /// <inheritdoc/>
    protected internal override void VisitBlockStatement(BoundBlockStatement node)
    {
        var blockEnd = EnterBlock(node.Syntax);
        VisitSequence(node.Statements, node.Syntax);
        _state = _state.Leave(blockEnd);
    }

    /// <inheritdoc/>
    protected internal override void VisitExpressionStatement(BoundExpressionStatement node)
        => Visit(node.Expression);

    /// <inheritdoc/>
    protected internal override void VisitVariableDeclaration(BoundVariableDeclaration node)
    {
        if (node.Initializer is { } initializer)
        {
            Visit(initializer);
            _initialized.Add(node.Variable);
            return;
        }

        _state.Declare(node.Variable);
    }

    /// <inheritdoc/>
    protected internal override void VisitAssignmentStatement(BoundAssignmentStatement node)
    {
        Visit(node.Value);
        Assign(node.Variable, node.Syntax is AssignmentStatement a ? a.Target.Span : node.Syntax.Span);
    }

    /// <inheritdoc/>
    protected internal override void VisitFieldAssignmentStatement(BoundFieldAssignmentStatement node)
    {
        if (node is { Field: BackingFieldSymbol { Property: var property }, Receiver: var receiver } && IsSelf(receiver))
        {
            Visit(node.Value);
            Assign(property, node.Syntax is AssignmentStatement assignment ? NameOf(assignment).Span : node.Syntax.Span);
            return;
        }

        // Of a property at the top level, only a setter gets here.
        if (node.Field is BackingFieldSymbol { IsStatic: true, Property: var stored })
            _code?.Writes.Add(stored);

        // The field of an unassigned struct does not assign the struct, so its variable is read. The other
        // fields of 'self' are inherited ones, which the base constructor has left assigned.
        if (!IsSelf(node.Receiver))
            VisitOptional(node.Receiver);
        Visit(node.Value);
    }

    /// <inheritdoc/>
    protected internal override void VisitSelfAssignmentStatement(BoundSelfAssignmentStatement node)
        => Visit(node.Value);

    /// <inheritdoc/>
    protected internal override void VisitElementAssignmentStatement(BoundElementAssignmentStatement node)
    {
        Visit(node.Array);
        Visit(node.Index);
        Visit(node.Value);
    }

    /// <inheritdoc/>
    protected internal override void VisitWhileStatement(BoundWhileStatement loop)
    {
        var head = FindLoopHead(loop.Target, state =>
        {
            _state = state;
            _state = VisitCondition(loop.Condition).WhenTrue;
            return VisitLoopBody(loop.Target, loop.Body);
        });

        _state = head;
        _breaks[loop.Target] = [];
        var condition = VisitCondition(loop.Condition);
        _state = condition.WhenTrue;
        VisitLoopBody(loop.Target, loop.Body);

        // `while true` only ends through a break.
        _state = JoinJumps(IsConstant(loop.Condition, true) ? condition.WhenFalse.End() : condition.WhenFalse, _breaks[loop.Target]);
    }

    /// <inheritdoc/>
    protected internal override void VisitDoWhileStatement(BoundDoWhileStatement loop)
    {
        var head = FindLoopHead(loop.Target, state =>
        {
            _state = state;
            _state = VisitLoopBody(loop.Target, loop.Body);
            var repeats = VisitCondition(loop.Condition).WhenTrue;
            return IsConstant(loop.Condition, false) ? repeats.End() : repeats;
        });

        _state = head;
        _breaks[loop.Target] = [];
        _state = VisitLoopBody(loop.Target, loop.Body);
        var ends = VisitCondition(loop.Condition).WhenFalse;
        _state = JoinJumps(IsConstant(loop.Condition, true) ? ends.End() : ends, _breaks[loop.Target]);
    }

    /// <summary>
    /// Records whether the end of a function that returns a value or <c>Nothing</c>, which the lowerer
    /// marks as unreachable, can be reached. Nothing runs after it.
    /// </summary>
    protected internal override void VisitUnreachableStatement(BoundUnreachableStatement node)
    {
        _reachesUnreachable |= _state.IsReachable;
        _state = _state.End();
    }

    /// <summary>
    /// Visits a loop body and returns the state at the loop's continue point, where
    /// the end of the body and every <c>continue</c> meet.
    /// </summary>
    private State VisitLoopBody(LoopTarget target, BoundStatement body)
    {
        _continues[target] = [];
        _enclosingLoops.Push(target);
        Visit(body);
        _enclosingLoops.Pop();
        return JoinJumps(_state, _continues[target]);
    }

    /// <summary>
    /// The state where <paramref name="end"/>, the end of the body of a loop or its normal exit, and the <paramref name="jumps"/> to
    /// there meet. A jump that a <c>finally</c> block keeps from getting there is none.
    /// </summary>
    private static State JoinJumps(State end, List<State> jumps)
        => jumps.Where(static jump => jump.IsReachable).Aggregate(end, State.Join);

    /// <summary>
    /// Records the state at a jump to <paramref name="target"/>, unless no path gets to the jump. Code after the jump is
    /// unreachable.
    /// </summary>
    private void Jump(Dictionary<LoopTarget, List<State>> jumps, LoopTarget target)
    {
        if (_state.IsReachable)
        {
            if (!jumps.TryGetValue(target, out var states))
                jumps[target] = states = [];
            _jumpsInTry?.Add((jumps, target, states.Count));
            states.Add(_state);
        }

        _state = _state.End();
    }

    /// <summary>
    /// Finds the state at the head of the loop of <paramref name="target"/>: the join of the
    /// state on entry and the states on every path back to the head. <paramref name="iterate"/>
    /// walks one iteration from a head state and returns the state it branches back with.
    /// Nothing is reported while iterating, and nothing is iterated if the state on entry
    /// adds nothing to the head found when the loop was last walked.
    /// </summary>
    private State FindLoopHead(LoopTarget target, Func<State, State> iterate)
    {
        var walked = _heads.GetValueOrDefault(target);
        var head = walked is null ? _state : State.Join(_state, walked);
        var wasReporting = _reporting;
        _reporting = false;

        while (walked is null || !head.IsSameAs(walked))
        {
            walked = head;
            head = State.Join(walked, iterate(walked.Clone()));
        }

        _reporting = wasReporting;
        _heads[target] = head;
        return head.Clone();
    }

    private static bool IsConstant(BoundExpression condition, bool value)
        => condition is BoundLiteralExpression { Value.Type: SpecialType.Bool } literal && literal.Value.BooleanValue == value;

    // ---- Expressions ----

    /// <inheritdoc/>
    protected internal override void VisitLiteralExpression(BoundLiteralExpression node) { }

    /// <inheritdoc/>
    protected internal override void VisitTypedConstantExpression(BoundTypedConstantExpression node) { }

    /// <inheritdoc/>
    protected internal override void VisitVariableExpression(BoundVariableExpression node)
        => Read(node.Variable, node.Syntax.Span);

    /// <inheritdoc/>
    protected internal override void VisitParameterExpression(BoundParameterExpression node) { }

    /// <summary>
    /// Checks a use of the whole object. A use of one of its members does not get here.
    /// </summary>
    protected internal override void VisitSelfExpression(BoundSelfExpression node)
    {
        if (!node.IsOnlyCompared)
            UseObject(node.Syntax);
    }

    /// <summary>
    /// Gets whether <paramref name="receiver"/> is <c>self</c>, smart-cast or not.
    /// </summary>
    private static bool IsSelf(BoundExpression? receiver)
        => receiver is BoundSelfExpression or BoundCastExpression { Kind: CastKind.Known, Operand: BoundSelfExpression };

    /// <inheritdoc/>
    protected internal override void VisitFieldExpression(BoundFieldExpression node)
    {
        if (node is { Field: BackingFieldSymbol { Property: var property }, Receiver: var receiver } && IsSelf(receiver))
            Read(property, NameOf(node.Syntax).Span);
        else if (!IsSelf(node.Receiver))
            VisitOptional(node.Receiver);

        if (node.Field is BackingFieldSymbol { IsStatic: true, Property: var read } && _reporting && _state.IsReachable)
            _code?.Reads.Add(read);
    }

    /// <inheritdoc/>
    protected internal override void VisitArrayCreationExpression(BoundArrayCreationExpression node) { }

    /// <inheritdoc/>
    protected internal override void VisitElementExpression(BoundElementExpression node)
    {
        Visit(node.Array);
        Visit(node.Index);
    }

    /// <inheritdoc/>
    protected internal override void VisitCallExpression(BoundCallExpression node) => VisitCall(node);

    /// <summary>
    /// Follows <paramref name="node"/> and returns the states where it gives <c>true</c> and where it gives <c>false</c>, or
    /// <see langword="null"/> if they do not differ. <see cref="_state"/> is the state after either. Where a .NET method says that an
    /// argument is not null (rule 10.1.1), the arguments of a safe call in it have run.
    /// </summary>
    private (State WhenTrue, State WhenFalse)? VisitCall(BoundCallExpression node)
    {
        // What a member of 'self' needs is checked when the call runs, after the arguments.
        var receiver = node.Receiver is BoundCastExpression { Kind: CastKind.Known, Operand: BoundSelfExpression smartCast } ? smartCast : node.Receiver;
        if (receiver is not BoundSelfExpression)
            VisitOptional(receiver);

        // Of a local passed to a `ref` or `out` parameter, an argument takes only the address. The
        // call itself, which runs after every argument, reads the first kind and overwrites the
        // second (rule 4.19.2). Of a field or an element, what holds it is read in its turn.
        List<(BoundVariableExpression Local, bool IsRead)>? references = null;
        List<(VariableSymbol Argument, State WhenNull, State WhenPresent, CallResults NotNullAfter)>? tested = null;
        for (var i = 0; i < node.Arguments.Count; i++)
        {
            if (node.ParameterOf(i) is { TakesVariable: true } parameter && node.Arguments[i] is BoundVariableExpression local)
                (references ??= []).Add((local, parameter.IsRef));
            else if (node.NotNullAfter(i) is var results && results == CallResults.None)
                Visit(node.Arguments[i]);
            else if (VisitNullable(node.Arguments[i]) is var (whenNull, whenPresent))
                (tested ??= []).Add((StoreOperand(node.Arguments[i], whenNull, whenPresent), whenNull, whenPresent, results));
        }

        foreach (var (local, _) in references?.Where(static reference => reference.IsRead) ?? [])
            Read(local.Variable, local.Syntax.Span);
        foreach (var (local, _) in references?.Where(static reference => !reference.IsRead) ?? [])
            Assign(local.Variable, local.Syntax.Span);

        if (_reporting)
            _code?.Add(node, _state.IsReachable);

        if (node.IsDelegation)
            AssignEveryProperty();
        else if (receiver is BoundSelfExpression self && !node.InitializesReceiver)
        {
            var isFirstAssignment = !ReadsInheritedProperty(node, self.Type) && CallMemberOfObject(node);
            if (!isFirstAssignment)
                WarnIfOverridable(node);
        }

        // As after a 'throw', no code runs after it (rule 6.28).
        if (node.NeverReturns)
        {
            _state = _state.End();
            return null;
        }

        if (tested is null)
            return null;

        _state = AfterResults(CallResults.Any);
        return (AfterResults(CallResults.True), AfterResults(CallResults.False));

        State AfterResults(CallResults results)
            => tested.Where(argument => argument.NotNullAfter == results)
                .Aggregate(_state.Clone(), static (state, argument) => state.Where(argument.Argument, argument.WhenPresent, argument.WhenNull));
    }

    /// <summary>
    /// Reports <paramref name="call"/>, on the object that the code creates, if it runs the override of a subclass,
    /// whose own properties are not assigned yet (rule 4.7.4). A use that is an error is not reported again.
    /// </summary>
    private void WarnIfOverridable(BoundCallExpression call)
    {
        if (!_mayRunOverrides || !_reporting || !_state.IsReachable || call.IsSuperCall)
            return;

        var name = call.Function switch
        {
            MethodSymbol { CanBeOverridden: true } method => method.Name,
            AccessorSymbol { Property: { CanBeOverridden: true } property } => property.Name,
            MetadataMethod { IsVirtual: true, IsFinal: false } method => IsAccessorOfIndexer(method) ? MetadataIndexer.SilkName
                // The name of any other accessor is that of the property after 'get_' or 'set_'.
                : method.IsSpecialName ? method.Name[4..]
                : method.Name,
            _ => null,
        };

        // A call that the program does not write, such as that of the setter that stores a changed copy of a struct
        // back, or of 'ToString' in a string template, names something else.
        if (name is null || FindMemberOfSelf(call.Syntax) is not ({ } used, var span) || used != name)
            return;
        if (!_reportedUses.Contains(span) && !_reportedUses.Contains(NameOf(call.Syntax).Span) && _reportedOverridable.Add(span))
            Report(DiagnosticDescriptors.Binder.OverridableMemberInConstruction, span, name);

        // The accessors of an indexer also take its arguments, and a setter takes the value.
        static bool IsAccessorOfIndexer(MetadataMethod method)
            => method.IsSpecialName && method.Parameters.Count > (method.ReturnType == TypeSymbol.Unit ? 1 : 0);
    }

    /// <summary>
    /// Finds the member of <c>self</c> that <paramref name="syntax"/> calls, reads or assigns, and where it is named:
    /// <c>Item</c> in <c>self.Item = item</c>. A subscript has no name, and is found at its <c>[</c>. There is none in
    /// <c>self.Item.Count = 1</c>, which assigns a member of another value.
    /// </summary>
    private static (string? Name, TextSpan Span) FindMemberOfSelf(SyntaxNode syntax) => syntax switch
    {
        AssignmentStatement assignment => FindMemberOfSelf(assignment.Target),
        UnaryExpression increment => FindMemberOfSelf(increment.Operand),
        CallExpression call => FindMemberOfSelf(call.Callee),
        ParenthesizedExpression parenthesized => FindMemberOfSelf(parenthesized.Expression),
        MemberAccessExpression member when IsSelf(member.Target) => (member.Name, member.MemberName.Span),
        IndexExpression subscript when IsSelf(subscript.Target) => (MetadataIndexer.SilkName, subscript.OpenBracket.Span),
        IdentifierExpression identifier => (identifier.Name, identifier.Identifier.Span),
        _ => (null, syntax.Span),
    };

    /// <summary>
    /// Gets whether <paramref name="call"/>, on <c>self</c> of <paramref name="type"/>, reads a property of a
    /// base class. The base constructor has run, so it can be read before the properties of the type are
    /// assigned (rule 4.7.3). A default property of an interface has no value of its own, and may read those of the type.
    /// </summary>
    private static bool ReadsInheritedProperty(BoundCallExpression call, TypeSymbol type)
        => call.Property is { DeclaringType.IsInterface: false }
            || call.Function is AccessorSymbol { Property: var property } && call.Function == property.Getter && property.DeclaringType != type && property.DeclaringType is not InterfaceSymbol;

    /// <summary>
    /// Follows <paramref name="call"/>, a call on <c>self</c>.
    /// A generated setter only assigns its property, and a getter only reads it unless the program
    /// writes one of the accessors. Any other member may use the whole object (rule 4.6.3).
    /// </summary>
    /// <returns>Whether the call is one of <see cref="FlowAnalysisResult.FirstAssignments"/>.</returns>
    private bool CallMemberOfObject(BoundCallExpression call)
    {
        var (function, syntax) = (call.Function, call.Syntax);
        if (function is AccessorSymbol { IsGenerated: true, Property: var property }
            && (function == property.Setter || !property.HasCustomAccessor))
        {
            if (function != property.Setter)
            {
                Read(property, NameOf(syntax).Span);
                return false;
            }

            // One that only counts as assigned after an error, such as a read that came too early, has no value yet either.
            var isFirstAssignment = property.CanBeOverridden
                && _properties.Contains(property)
                && !(_state.IsAssigned(property) && _state.MayBeAssigned(property));

            // A loop is walked again to report once the state at its head is known.
            if (_reporting && isFirstAssignment)
                _firstAssignments.Add(call);
            Assign(property, NameOf(syntax).Span);
            return isFirstAssignment;
        }

        UseObject(syntax);
        return false;
    }

    /// <inheritdoc/>
    protected internal override void VisitUnaryExpression(BoundUnaryExpression node)
        => Visit(node.Operand);

    /// <inheritdoc/>
    protected internal override void VisitIncrementExpression(BoundIncrementExpression node)
        => Read(node.Variable, node.Syntax.Span);

    /// <inheritdoc/>
    protected internal override void VisitConversionExpression(BoundConversionExpression node)
        => Visit(node.Operand);

    /// <inheritdoc/>
    protected internal override void VisitConcatenationExpression(BoundConcatenationExpression node)
    {
        foreach (var operand in node.Operands)
            Visit(operand);
    }

    /// <inheritdoc/>
    protected internal override void VisitTypeTestExpression(BoundTypeTestExpression node)
        => Visit(node.Operand);

    /// <inheritdoc/>
    protected internal override void VisitCastExpression(BoundCastExpression node)
        => Visit(node.Operand);

    /// <inheritdoc/>
    protected internal override void VisitNotNullExpression(BoundNotNullExpression node)
    {
        if (VisitNullable(node.Operand) is { } outcomes)
            _state = outcomes.WhenPresent;
    }

    /// <inheritdoc/>
    protected internal override void VisitCoalesceExpression(BoundCoalesceExpression node)
    {
        Visit(node.Left);
        var isNotNull = _state.Clone();
        Visit(node.Right);
        _state = State.Join(isNotNull, _state);
    }

    /// <inheritdoc/>
    protected internal override void VisitBlockExpression(BoundBlockExpression node)
    {
        var blockEnd = EnterBlock(node.Syntax);
        VisitSequence(node.Statements, node.Syntax, node);
        VisitOptional(node.Value);
        _state = _state.Leave(blockEnd);
    }

    /// <summary>
    /// Follows a <c>try</c> (rule 6.7.2). An exception may come before or after each assignment in its block. So in a <c>catch</c>, what
    /// was not assigned before the <c>try</c> may be unassigned, and what the block assigns anywhere may be assigned. The same holds in
    /// <c>finally</c>, which comes after all blocks, and which every path out of them goes through, also one that jumps out of a loop.
    /// </summary>
    protected internal override void VisitTryExpression(BoundTryExpression node)
        => _state = FollowTry(node, block =>
        {
            Visit(block);
            return (_state.Clone(), _state);
        }).First;

    /// <summary>
    /// Follows <paramref name="node"/> as <see cref="VisitTryExpression"/> says, and returns the states after it for two outcomes of its
    /// value, which are not the same object. For those of each <c>try</c> and <c>catch</c> block, it calls <paramref name="follow"/>.
    /// </summary>
    private (State First, State Second) FollowTry(BoundTryExpression node, Func<BoundExpression, (State First, State Second)> follow)
    {
        var start = _state.Clone();
        var around = _assignedInTry;
        var (jumpsAround, returnsAround) = (_jumpsInTry, _returns);
        List<(Dictionary<LoopTarget, List<State>> Jumps, LoopTarget Loop, int Index)> jumps = [];
        List<(SyntaxNode Syntax, State Path)> returns = [];
        if (node.Finally is not null)
            (_jumpsInTry, _returns) = (jumps, returns);
        _assignedInTry = [];
        var (first, second) = follow(node.Body);
        foreach (var value in _assignedInTry)
            start.MayAssign(value);

        foreach (var clause in node.Catches)
        {
            _state = start.Clone();
            Visit(clause);
            var ends = follow(clause.Body);
            (first, second) = (State.Join(first, ends.First), State.Join(second, ends.Second));
        }

        // After the 'try' too, an assignment counts that a jump follows.
        foreach (var value in _assignedInTry)
        {
            first.MayAssign(value);
            second.MayAssign(value);
        }

        around?.UnionWith(_assignedInTry);
        if (node.Finally is not null)
        {
            (_jumpsInTry, _returns) = (jumpsAround, returnsAround);
            foreach (var value in _assignedInTry)
                start.MayAssign(value);
            _state = start;
            _assignedInTry = [];
            Visit(node.Finally);

            var endOfFinally = _state;
            foreach (var jump in jumps.Where(jump => _enclosingLoops.Contains(jump.Loop)))
            {
                var states = jump.Jumps[jump.Loop];
                states[jump.Index] = State.Through(states[jump.Index], endOfFinally, _assignedInTry);
                jumpsAround?.Add(jump);
            }

            foreach (var (syntax, path) in returns)
            {
                _state = State.Through(path, endOfFinally, _assignedInTry);
                Return(syntax);
            }

            (first, second) = (State.Through(first, endOfFinally, _assignedInTry), State.Through(second, endOfFinally, _assignedInTry));
            around?.UnionWith(_assignedInTry);
        }

        _assignedInTry = around;

        return (first, second);
    }

    /// <summary>
    /// Declares the variable of a <c>catch</c>, whose block <see cref="FollowTry"/> follows.
    /// </summary>
    protected internal override void VisitCatchClause(BoundCatchClause node)
    {
        if (node.Variable is { } variable)
            _initialized.Add(variable);
    }

    /// <inheritdoc/>
    protected internal override void VisitThrowExpression(BoundThrowExpression node)
    {
        VisitOptional(node.Exception);
        _state = _state.End();
    }

    /// <inheritdoc/>
    protected internal override void VisitReturnExpression(BoundReturnExpression node)
    {
        VisitOptional(node.Value);
        Return(node.Syntax);
        _state = _state.End();
    }

    /// <summary>
    /// Checks that a constructor has assigned every property at <paramref name="syntax"/>, a <c>return</c>, once the innermost
    /// <c>finally</c> block that runs after it, if any, has been walked.
    /// </summary>
    private void Return(SyntaxNode syntax)
    {
        if (_constructor is null)
            return;

        // The walks of a loop that do not report would add the same 'return' again.
        if (_returns is null)
            CheckEveryPropertyIsAssigned(end: syntax);
        else if (_reporting)
            _returns.Add((syntax, _state));
    }

    /// <inheritdoc/>
    protected internal override void VisitBreakExpression(BoundBreakExpression node)
        => Jump(_breaks, node.Target);

    /// <inheritdoc/>
    protected internal override void VisitContinueExpression(BoundContinueExpression node)
        => Jump(_continues, node.Target);

    /// <inheritdoc/>
    protected internal override void VisitErrorExpression(BoundErrorExpression node)
        => throw new UnreachableException("Code with an error is not analyzed.");

    private static bool IsSelf(Expression expression)
        => expression is SelfExpression || expression is ParenthesizedExpression parenthesized && IsSelf(parenthesized.Expression);

    /// <inheritdoc/>
    protected internal override void VisitBinaryExpression(BoundBinaryExpression binary)
    {
        RecordEquality(binary);

        // The right operand of && and || only runs on some paths.
        if (binary.Operator.Kind is BoundBinaryOperatorKind.LogicalAnd or BoundBinaryOperatorKind.LogicalOr)
        {
            var (whenTrue, whenFalse) = VisitCondition(binary);
            _state = State.Join(whenTrue, whenFalse);
            return;
        }

        Visit(binary.Left);
        Visit(binary.Right);
    }

    // An 'Equals' of the program may run.
    private void RecordEquality(BoundBinaryExpression binary)
    {
        if (binary.Operator.Kind is BoundBinaryOperatorKind.ObjectEqual or BoundBinaryOperatorKind.ObjectNotEqual)
            _code?.MayRunOverridesOfDotNet = true;
    }

    /// <inheritdoc/>
    protected internal override void VisitIfExpression(BoundIfExpression ifExpression)
    {
        var condition = VisitCondition(ifExpression.Condition);

        EnterBranch(ifExpression, ifExpression.Then, condition.WhenTrue);
        Visit(ifExpression.Then);
        var afterThen = _state;

        EnterBranch(ifExpression, ifExpression.Else, condition.WhenFalse);
        VisitOptional(ifExpression.Else);

        _state = State.Join(afterThen, _state);
    }

    // ---- Conditions ----

    /// <summary>
    /// Follows <paramref name="condition"/>, of type <c>Bool</c>, and returns the states where it is true and where it is
    /// false, which are not the same object. The caller goes on from either.
    /// </summary>
    private (State WhenTrue, State WhenFalse) VisitCondition(BoundExpression condition)
    {
        switch (condition)
        {
            case BoundLiteralExpression { Value.Type: SpecialType.Bool } literal:
                return ConstantCondition(literal.Value.BooleanValue);

            case BoundUnaryExpression { Operator.Kind: BoundUnaryOperatorKind.LogicalNegation } not:
                return Negate(VisitCondition(not.Operand));

            case BoundBinaryExpression { Operator.Kind: (BoundBinaryOperatorKind.LogicalAnd or BoundBinaryOperatorKind.LogicalOr) and var kind } binary:
                var left = VisitCondition(binary.Left);
                _state = kind == BoundBinaryOperatorKind.LogicalAnd ? left.WhenTrue : left.WhenFalse;
                return ShortCircuit(kind == BoundBinaryOperatorKind.LogicalAnd, left, VisitCondition(binary.Right));

            case BoundBinaryExpression
            {
                Operator.Kind: (BoundBinaryOperatorKind.Equal or BoundBinaryOperatorKind.NotEqual) and var kind,
            } equality when (equality.Right as BoundLiteralExpression ?? equality.Left as BoundLiteralExpression) is { Value: { Type: SpecialType.Bool } value } literal:
                return NegateUnless(value.BooleanValue == kind is BoundBinaryOperatorKind.Equal, VisitCondition(literal == equality.Right ? equality.Left : equality.Right));

            case BoundBinaryExpression
            {
                Operator.Kind: (BoundBinaryOperatorKind.StringEqual or BoundBinaryOperatorKind.StringNotEqual or BoundBinaryOperatorKind.ObjectEqual or BoundBinaryOperatorKind.ObjectNotEqual) and var kind,
            } equality when ExcludesNull(equality.Left) || ExcludesNull(equality.Right):
                return NegateUnless(kind is BoundBinaryOperatorKind.StringEqual or BoundBinaryOperatorKind.ObjectEqual, VisitEqualityWithPresent(equality));

            case BoundCallExpression call:
                return VisitCall(call) ?? (_state, _state.Clone());

            case BoundVariableExpression { Variable: var variable } when _storedResults.TryGetValue(variable, out var stored):
                return (_state.Where(variable, stored.WhenTrue, stored.WhenFalse), _state.Where(variable, stored.WhenFalse, stored.WhenTrue));

            case BoundTypeTestExpression { Operand: var tested } test:
                return WhetherPresent(
                    VisitNullable(tested), mayBeFalseIfPresent: test.TestedType != TypeSymbol.Any && test.TestedType != tested.Type.NonNullable);

            case BoundBlockExpression { Value: { } value } block:
                var blockEnd = EnterBlock(block.Syntax);
                VisitSequence(block.Statements, block.Syntax, block);
                var (blockTrue, blockFalse) = VisitCondition(value);
                return (blockTrue.Leave(blockEnd), blockFalse.Leave(blockEnd));

            case BoundIfExpression { Else: { } @else } conditional:
                var (whenTrue, whenFalse) = VisitCondition(conditional.Condition);
                EnterBranch(conditional, conditional.Then, whenTrue);
                var then = VisitCondition(conditional.Then);
                EnterBranch(conditional, @else, whenFalse);
                var otherwise = VisitCondition(@else);
                return (State.Join(then.WhenTrue, otherwise.WhenTrue), State.Join(then.WhenFalse, otherwise.WhenFalse));

            case BoundTryExpression attempt:
                return FollowTry(attempt, VisitCondition);

            default:
                Visit(condition);
                return (_state, _state.Clone());
        }
    }

    /// <summary>
    /// Follows <paramref name="equality"/>, of which one operand is never null, and returns the states where the operands are equal, so
    /// that the other one is not null either, and where they are not.
    /// </summary>
    private (State WhenTrue, State WhenFalse) VisitEqualityWithPresent(BoundBinaryExpression equality)
    {
        RecordEquality(equality);
        if (ExcludesNull(equality.Left))
        {
            Visit(equality.Left);
            return WhetherPresent(VisitNullable(equality.Right), mayBeFalseIfPresent: true);
        }

        if (VisitNullable(equality.Left) is not var (whenNull, whenPresent))
        {
            Visit(equality.Right);
            return (_state, _state.Clone());
        }

        var left = StoreOperand(equality.Left, whenNull, whenPresent);
        Visit(equality.Right);
        return (_state.Where(left, whenPresent, whenNull), _state);
    }

    /// <summary>
    /// Goes on after <paramref name="operand"/>, which ends in <paramref name="whenNull"/> or <paramref name="whenPresent"/>, and
    /// returns the local that stands for it, with which <see cref="State.Where"/> tells the two apart after the code that follows.
    /// </summary>
    private VariableSymbol StoreOperand(BoundExpression operand, State whenNull, State whenPresent)
    {
        if (!_operands.TryGetValue(operand, out var stored))
            _operands.Add(operand, stored = new VariableSymbol("<operand>", operand.Type));
        _state = State.JoinOutcomes(stored, whenNull, whenPresent);
        return stored;
    }

    /// <summary>
    /// Gets whether <paramref name="operand"/> of an equality rules null out for the other one (rule 6.7.1). One that the program casts to a
    /// type that may be null, or to a reference type, does not. The conversion of an operand for the operator has the syntax of the operand.
    /// </summary>
    private static bool ExcludesNull(BoundExpression operand)
    {
        for (var value = operand; value is BoundConversionExpression { Operand: var converted } conversion; value = converted)
        {
            if (conversion.Syntax is AsExpression && conversion.Syntax != converted.Syntax)
                return false;
        }

        return IsNeverNull(operand);
    }

    /// <summary>
    /// Gets whether <paramref name="value"/> is known not to be null: it is a literal, of a value type, or the local of a <c>??</c>, which
    /// holds the left operand once that is not null.
    /// </summary>
    private static bool IsNeverNull(BoundExpression value) => value switch
    {
        BoundConversionExpression { Operand: var operand } => IsNeverNull(operand),
        BoundVariableExpression { Variable.IsCopyOfNullable: true } or BoundLiteralExpression => true,
        _ => value.Type is { IsValueType: true } and not NullableTypeSymbol,
    };

    /// <summary>
    /// Follows <paramref name="expression"/> and returns the states where its value is null and where it is not, or
    /// <see langword="null"/> if they do not differ. Then <see cref="_state"/> is the state after it.
    /// </summary>
    private (State WhenNull, State WhenPresent)? VisitNullable(BoundExpression expression)
    {
        switch (expression)
        {
            case BoundTypedConstantExpression { Value: null, Type: NullableTypeSymbol }:
                return (_state, State.Impossible(_state));

            case BoundConversionExpression conversion:
                return VisitNullable(conversion.Operand);

            // A cast gives null for null, and 'as?' also for a value of another type.
            case BoundCastExpression cast:
                return VisitNullable(cast.Operand) is not var (isNull, isPresent) ? null
                    : (cast.Kind == CastKind.Safe ? State.Join(isNull, isPresent) : isNull, isPresent);

            case BoundVariableExpression { Variable: var variable } when _storedOutcomes.TryGetValue(variable, out var stored):
                return (_state.Where(variable, stored.WhenNull, stored.WhenPresent), _state.Where(variable, stored.WhenPresent, stored.WhenNull));

            case BoundBlockExpression { Value: { } value } block:
                var blockEnd = EnterBlock(block.Syntax);
                VisitSequence(block.Statements, block.Syntax, block);
                var endsOfBlock = VisitNullable(value);
                _state = _state.Leave(blockEnd);
                return endsOfBlock is var (blockNull, blockPresent) ? (blockNull.Leave(blockEnd), blockPresent.Leave(blockEnd)) : null;

            case BoundIfExpression { Else: { } @else } conditional:
                var condition = VisitCondition(conditional.Condition);
                EnterBranch(conditional, conditional.Then, condition.WhenTrue);
                var then = VisitBranch(conditional.Then);
                var afterThen = _state;
                EnterBranch(conditional, @else, condition.WhenFalse);
                var otherwise = VisitBranch(@else);
                if (then is null && otherwise is null)
                {
                    _state = State.Join(afterThen, _state);
                    return null;
                }

                var (thenNull, thenPresent) = then ?? (afterThen, afterThen);
                var (otherNull, otherPresent) = otherwise ?? (_state, _state);
                return (State.Join(thenNull, otherNull), State.Join(thenPresent, otherPresent));

            case BoundTryExpression attempt:
                var differ = false;
                var ends = FollowTry(attempt, block =>
                {
                    var outcomes = VisitBranch(block);
                    differ |= outcomes is not null;
                    return Split(outcomes);
                });
                _state = ends.First;
                return differ ? ends : null;

            default:
                Visit(expression);
                return null;
        }

        // .NET code may leave a null where the type has no '?', but not in a value type.
        (State WhenNull, State WhenPresent)? VisitBranch(BoundExpression branch)
        {
            var outcomes = VisitNullable(branch);
            return IsNeverNull(branch) ? (State.Impossible(_state), outcomes?.WhenPresent ?? _state) : outcomes;
        }
    }

    /// <summary>
    /// Follows <paramref name="operand"/>, which the lowerer stores in <paramref name="variable"/> to test it for null, and
    /// remembers what is assigned in either case for the tests.
    /// </summary>
    private void Store(VariableSymbol variable, BoundExpression operand)
    {
        if (VisitNullable(operand) is var (whenNull, whenPresent))
        {
            _state = State.JoinOutcomes(variable, whenNull, whenPresent);
            _storedOutcomes[variable] = (whenNull, whenPresent);
        }
        else
        {
            _storedOutcomes.Remove(variable);
        }

        _initialized.Add(variable);
    }

    /// <summary>
    /// Follows <paramref name="call"/>, whose result the lowerer stores in <paramref name="variable"/> because more code runs before it is
    /// used, and remembers what is assigned for each result.
    /// </summary>
    private void StoreResult(VariableSymbol variable, BoundCallExpression call)
    {
        if (VisitCall(call) is var (whenTrue, whenFalse))
        {
            _state = State.JoinOutcomes(variable, whenTrue, whenFalse);
            _storedResults[variable] = (whenTrue, whenFalse);
        }
        else
        {
            _storedResults.Remove(variable);
        }

        _initialized.Add(variable);
    }

    private static bool MayBeNull(BoundExpression expression)
        => expression.Type is NullableTypeSymbol || expression is BoundConversionExpression { Operand: var operand } && MayBeNull(operand);

    /// <summary>
    /// Returns the states after a condition that is always <paramref name="value"/>.
    /// </summary>
    private (State WhenTrue, State WhenFalse) ConstantCondition(bool value)
        => NegateUnless(value, (_state, State.Impossible(_state)));

    private static (State WhenTrue, State WhenFalse) Negate((State WhenTrue, State WhenFalse) condition)
        => (condition.WhenFalse, condition.WhenTrue);

    private static (State WhenTrue, State WhenFalse) NegateUnless(bool keep, (State WhenTrue, State WhenFalse) condition)
        => keep ? condition : Negate(condition);

    /// <summary>
    /// Returns the states after <c>&amp;&amp;</c>, or after <c>||</c> unless <paramref name="isAnd"/>, from those after its
    /// operands. The right one is followed from where the left one does not decide the result.
    /// </summary>
    private static (State WhenTrue, State WhenFalse) ShortCircuit(
        bool isAnd, (State WhenTrue, State WhenFalse) left, (State WhenTrue, State WhenFalse) right)
        => isAnd
            ? (right.WhenTrue, State.Join(left.WhenFalse, right.WhenFalse))
            : (State.Join(left.WhenTrue, right.WhenTrue), right.WhenFalse);

    /// <summary>
    /// Returns the states after a test for a value that is not null, from the <paramref name="outcomes"/> of the value. The test
    /// may also ask for more, and so be false for one that is not null.
    /// </summary>
    private (State WhenTrue, State WhenFalse) WhetherPresent((State WhenNull, State WhenPresent)? outcomes, bool mayBeFalseIfPresent = false)
    {
        var (whenNull, whenPresent) = Split(outcomes);
        return (whenPresent, mayBeFalseIfPresent ? State.Join(whenNull, whenPresent) : whenNull);
    }

    /// <summary>
    /// Returns <paramref name="outcomes"/>, or the current state for both where they do not differ.
    /// </summary>
    private (State WhenNull, State WhenPresent) Split((State WhenNull, State WhenPresent)? outcomes)
        => outcomes ?? (_state.Clone(), _state);

    private void VisitOptional(BoundNode? node)
    {
        if (node is not null)
            Visit(node);
    }

    // ---- Locals and properties ----

    /// <summary>
    /// Checks that <paramref name="value"/>, a local, or a property of the object that the code
    /// creates, is assigned where it is read.
    /// </summary>
    private void Read(ValueSymbol value, TextSpan span)
    {
        // A variable that starts with a value counts as assigned, and so does a property of an object that exists.
        if (!_state.IsReachable || _state.IsAssigned(value))
            return;

        Report(
            value is PropertySymbol ? DiagnosticDescriptors.Binder.PropertyUsedBeforeAssigned : DiagnosticDescriptors.Binder.UnassignedVariable,
            span,
            value.Name);
        if (_reporting)
        {
            _reportedUses.Add(span);
            if (value is PropertySymbol property)
                _unassigned.Add(property);
        }

        // Report each one once per path.
        _state.AssumeAssigned(value);
    }

    /// <summary>
    /// Records that <paramref name="value"/>, a local, or a property of the object that the code
    /// creates, is assigned, and checks that a <c>let</c> is not assigned again.
    /// </summary>
    private void Assign(ValueSymbol value, TextSpan span)
    {
        var isMutable = value is VariableSymbol { IsMutable: true } or PropertySymbol { IsMutable: true };
        if (_state.IsReachable && !isMutable && (_state.MayBeAssigned(value) || _initialized.Contains(value)))
        {
            // Every other assignment of it may be the one to leave out.
            Report(DiagnosticDescriptors.Binder.LetAlreadyAssigned, span, value.Name,
                _isAfterDelegation && value is PropertySymbol ? "; declare it with 'var' to allow changes" : "");
        }

        _state.Assign(value);
        _assignedInTry?.Add(value);
    }

    /// <summary>
    /// Records that <c>self(...)</c> has run, which leaves every property assigned (rule 4.6.3).
    /// </summary>
    private void AssignEveryProperty()
    {
        foreach (var property in _properties)
            _state.Assign(property);
    }

    /// <summary>
    /// Checks that every property of <c>self</c> is assigned where <paramref name="syntax"/> uses it in
    /// a way that may need all of them, or reports the first one that is not.
    /// </summary>
    private void UseObject(SyntaxNode syntax)
    {
        if (UnassignedProperties().FirstOrDefault() is not { } property)
            return;

        var (name, span) = NameOf(syntax);
        if (_reporting && _reportedUses.Add(span))
            Report(DiagnosticDescriptors.Binder.UsedBeforeObjectAssigned, span, name, property.Name);
    }

    /// <summary>
    /// Checks that every property is assigned where a constructor ends.
    /// </summary>
    /// <param name="end">The <c>return</c>, or <see langword="null"/> at the end of the body.</param>
    private void CheckEveryPropertyIsAssigned(SyntaxNode? end)
    {
        foreach (var property in UnassignedProperties())
        {
            if (_reporting)
                _unassigned.Add(property);

            if (_constructor?.Syntax is { } constructor)
                Report(DiagnosticDescriptors.Binder.ConstructorLeavesPropertyUnassigned, end?.Span ?? constructor.InitKeyword.Span, property.Name);
            else
                Report(DiagnosticDescriptors.Binder.PropertyNotInitialized, property.DeclaredAt, property.Name, AdviceFor(property));
        }
    }

    // One that is assigned on some paths is meant to have a value.
    private string AdviceFor(PropertySymbol property)
        => !_state.MayBeAssigned(property) && ModifierAdvice.ToMarkAbstract(property) is { } advice ? $", or {advice}" : "";

    private IEnumerable<PropertySymbol> UnassignedProperties()
        => _state.IsReachable ? _properties.Where(property => !_state.IsAssigned(property)) : [];

    /// <summary>
    /// Gets the function or member, or the <c>self</c>, that <paramref name="syntax"/> uses, and where it is named.
    /// </summary>
    internal static (string Name, TextSpan Span) NameOf(SyntaxNode syntax) => syntax switch
    {
        AssignmentStatement assignment => NameOf(assignment.Target),
        UnaryExpression increment => NameOf(increment.Operand),
        CallExpression call => NameOf(call.Callee),
        ParenthesizedExpression parenthesized => NameOf(parenthesized.Expression),
        MemberAccessExpression member => (member.Name, member.MemberName.Span),
        IdentifierExpression identifier => (identifier.Name, identifier.Identifier.Span),
        _ => ("self", syntax.Span),
    };

    private void Report(DiagnosticDescriptor descriptor, TextSpan span, params ReadOnlySpan<object> arguments)
    {
        if (_reporting)
            _diagnostics.Report(descriptor, span, arguments);
    }

    /// <summary>
    /// Where a path ends, at an expression or a loop that never completes. Every state that no path gets to because of it shares the
    /// object, so once a statement has been reported for one of them, none is for another. The code after a block that can be entered,
    /// and the body of each constructor, gets an end of its own, so that it is reported as well.
    /// </summary>
    private sealed class PathEnd
    {
        /// <summary>
        /// Gets or sets whether a statement has been reported because it can't be reached after this end.
        /// </summary>
        public bool IsReported { get; set; }
    }

    /// <summary>
    /// What is known at one point of the body: whether it can be reached, or else where the paths to it end, and which
    /// locals and properties are not assigned on some path to it, or are assigned on at
    /// least one.
    /// </summary>
    private sealed class State
    {
        // The first holds only what was declared without a value, and the second also what is not.
        private readonly HashSet<ValueSymbol> _maybeUnassigned;
        private readonly HashSet<ValueSymbol> _maybeAssigned;

        // The values that may be assigned only where a local that the lowerer has stored an operand in is null, or only where it
        // is not, each with that local. Once a value is assigned after the local, that says nothing about it any longer.
        private ImmutableHashSet<(VariableSymbol Stored, ValueSymbol Value)> _assignedInOneOutcome;

        // Where the paths that would get here end, or none if one gets here.
        private readonly ImmutableHashSet<PathEnd> _ends;

        private State(
            ImmutableHashSet<PathEnd> ends, HashSet<ValueSymbol> maybeUnassigned, HashSet<ValueSymbol> maybeAssigned,
            ImmutableHashSet<(VariableSymbol Stored, ValueSymbol Value)>? assignedInOneOutcome = null)
        {
            _assignedInOneOutcome = assignedInOneOutcome ?? [];
            _ends = ends;
            _maybeUnassigned = maybeUnassigned;
            _maybeAssigned = maybeAssigned;
        }

        public bool IsReachable => _ends.IsEmpty;

        /// <summary>
        /// Gets whether no path gets here, and a statement has been reported for that. If several paths end, one that has is enough.
        /// </summary>
        public bool IsEndReported => _ends.Any(static end => end.IsReported);

        /// <summary>
        /// The state where code starts that assigns <paramref name="properties"/>.
        /// </summary>
        public static State Start(ImmutableArray<PropertySymbol> properties) => new([], [.. properties], []);

        /// <summary>
        /// The state that no path gets to because of the <paramref name="ends"/>. It joins as the identity with one that can be reached.
        /// </summary>
        private static State Unreachable(ImmutableHashSet<PathEnd> ends) => new(ends, [], []);

        /// <summary>
        /// The state after an expression or a loop here that never completes. If no path gets here, they have ended before.
        /// </summary>
        public State End() => Unreachable(IsReachable ? [new PathEnd()] : _ends);

        /// <summary>
        /// The state after a block that ends here, for which <see cref="EnterBlock"/> has returned <paramref name="blockEnd"/>.
        /// </summary>
        public State Leave(PathEnd? blockEnd) => IsReachable || blockEnd is null ? this : Unreachable([blockEnd]);

        /// <summary>
        /// Records that a statement has been reported because no path gets here. Where one does, there is nothing to record.
        /// </summary>
        public void MarkEndReported()
        {
            foreach (var end in _ends)
                end.IsReported = true;
        }

        /// <summary>
        /// The state where a constant condition has the other value than it always has after <paramref name="state"/>. No path gets
        /// there, so everything is assigned on each, and nothing on any. The code there still counts as reachable: only
        /// loops tell constant conditions apart (rule 6.28).
        /// </summary>
        public static State Impossible(State state) => new(state._ends, [], [], state._assignedInOneOutcome);

        public State Clone() => Clone(_ends);

        /// <summary>
        /// A copy for one of several pieces of code that all come next. If no path gets here, what is reported for that from here on in
        /// one of them does not count for the others.
        /// </summary>
        public State CloneForOtherCode() => Clone(IsReachable ? _ends : [new PathEnd { IsReported = IsEndReported }]);

        private State Clone(ImmutableHashSet<PathEnd> ends) => new(ends, new(_maybeUnassigned), new(_maybeAssigned), _assignedInOneOutcome);

        /// <summary>
        /// The state where the paths of <paramref name="a"/> and <paramref name="b"/> meet.
        /// </summary>
        public static State Join(State a, State b)
        {
            if (!a.IsReachable && !b.IsReachable)
            {
                // A 'when' joins the ends of all its entries one by one, so the few are added to the many.
                return Unreachable(a._ends.Count < b._ends.Count ? b._ends.Union(a._ends) : a._ends.Union(b._ends));
            }

            if (!a.IsReachable)
                return b.Clone();
            if (!b.IsReachable)
                return a.Clone();

            var joined = a.Clone();
            joined._maybeUnassigned.UnionWith(b._maybeUnassigned);
            joined._maybeAssigned.UnionWith(b._maybeAssigned);
            joined._assignedInOneOutcome = a._assignedInOneOutcome.Intersect(b._assignedInOneOutcome);
            return joined;
        }

        /// <summary>
        /// The state after an operand is stored in <paramref name="stored"/>, where the paths on which it is null and those on
        /// which it is not meet. <see cref="Where"/> tells them apart again.
        /// </summary>
        public static State JoinOutcomes(VariableSymbol stored, State whenNull, State whenPresent)
        {
            var joined = Join(whenNull, whenPresent);
            if (whenNull.IsReachable && whenPresent.IsReachable)
            {
                joined._assignedInOneOutcome = joined._assignedInOneOutcome.Union(
                    joined._maybeAssigned.Where(value => !whenNull.MayBeAssigned(value) || !whenPresent.MayBeAssigned(value)).Select(value => (stored, value)));
            }

            return joined;
        }

        /// <summary>
        /// The state after <paramref name="path"/> has gone through a <c>finally</c> block, whose end is reached in <paramref name="end"/> and
        /// which assigns <paramref name="assigned"/> anywhere. If the block does not complete, neither does the path.
        /// </summary>
        public static State Through(State path, State end, HashSet<ValueSymbol> assigned)
        {
            if (!path.IsReachable)
                return path.End();
            if (!end.IsReachable)
                return end.End();

            // The block starts with everything unassigned that was before the 'try'.
            var through = path.Clone();
            through._maybeUnassigned.IntersectWith(end._maybeUnassigned);
            foreach (var value in assigned)
                through.MayAssign(value);
            return through;
        }

        /// <summary>
        /// Gets whether <paramref name="value"/> is assigned on every path. One that was not declared without a value is.
        /// </summary>
        public bool IsAssigned(ValueSymbol value) => !_maybeUnassigned.Contains(value);

        /// <summary>
        /// Gets whether <paramref name="value"/>, a <c>let</c> or a property, is assigned on at least one path.
        /// </summary>
        public bool MayBeAssigned(ValueSymbol value) => _maybeAssigned.Contains(value);

        /// <summary>
        /// Starts tracking a local at its declaration without a value. A declaration inside a loop
        /// runs again on each iteration, so any earlier assignment is forgotten.
        /// </summary>
        public void Declare(ValueSymbol variable)
        {
            _maybeUnassigned.Add(variable);
            _maybeAssigned.Remove(variable);
        }

        /// <summary>
        /// Records an assignment of <paramref name="value"/>.
        /// </summary>
        public void Assign(ValueSymbol value)
        {
            AssumeAssigned(value);
            MayAssign(value);
        }

        /// <summary>
        /// Records that <paramref name="value"/> may have been assigned, or not.
        /// </summary>
        public void MayAssign(ValueSymbol value)
        {
            // It makes no difference for a local that may be assigned again.
            if (value is VariableSymbol { IsMutable: true })
                return;

            _maybeAssigned.Add(value);
            _assignedInOneOutcome = _assignedInOneOutcome.Except(_assignedInOneOutcome.Where(pair => pair.Value == value));
        }

        /// <summary>
        /// Makes <paramref name="value"/> count as assigned from here on, after an error.
        /// </summary>
        public void AssumeAssigned(ValueSymbol value) => _maybeUnassigned.Remove(value);

        /// <summary>
        /// Gets the state here for only the paths that came through <paramref name="outcome"/>, one of the two that
        /// <paramref name="stored"/> had when it was stored, and not through <paramref name="other"/>: what differs between them
        /// is as in the first, unless it was assigned since.
        /// </summary>
        public State Where(VariableSymbol stored, State outcome, State other)
        {
            if (!IsReachable || !outcome.IsReachable)
                return (IsReachable ? outcome : this).Clone();

            var state = Clone();
            state._maybeUnassigned.RemoveWhere(value => other._maybeUnassigned.Contains(value) && !outcome._maybeUnassigned.Contains(value));
            state._maybeAssigned.RemoveWhere(value => _assignedInOneOutcome.Contains((stored, value)) && !outcome.MayBeAssigned(value));
            return state;
        }

        public bool IsSameAs(State other)
            => IsReachable == other.IsReachable
                && _maybeUnassigned.SetEquals(other._maybeUnassigned) && _maybeAssigned.SetEquals(other._maybeAssigned)
                && _assignedInOneOutcome.SetEquals(other._assignedInOneOutcome);
    }
}

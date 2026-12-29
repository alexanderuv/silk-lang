using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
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
/// <para>
/// A statement the parser abandoned ends its path with an unknown outcome: no path goes
/// on from it, so after it nothing reads as unassigned and the function's end is not
/// reached through it; unlike after a jump, the code after it, or after a loop it may
/// have broken out of, is not reported unreachable. So does the path where a <c>when</c> over a
/// value of an unknown type matches no entry, which may not exist, except that it leaves no loop.
/// The <c>else</c> that a conditional needs and does not have goes on instead, with everything assigned.
/// </para>
/// <para>
/// A path goes on after a call that names something that does not exist, as after other rejected calls, so the call does not make the
/// code after it unreachable. But an error that is there only because of that is left out (see <see cref="Analyze(LoweredProgram)"/>).
/// </para>
/// <para>
/// Code that can't be reached only because of another mistake is not reported either. So the outcome is unknown after a <c>return</c>
/// that lacks its value, a jump with more text after it on its line, and a call of a function that returns <c>Nothing</c> but can complete.
/// It is also unknown whether a loop ends at a name that does not exist, which may be a misspelled <c>break</c>, or at a <c>break</c> that
/// was not bound or whose label is not that of one loop.
/// </para>
/// </remarks>
internal sealed class FlowAnalysis : LoweredTreeVisitor
{
    private readonly DiagnosticBag _diagnostics;
    private State _state;

    // The mistakes that make it unknown where a path goes on.
    private readonly Mistakes _mistakes;

    // The places of the names that end the path at a rejected call that has one in what it calls. There are none in the walk where
    // the path goes on after such a call.
    private readonly IReadOnlySet<TextSpan> _namesThatEndPaths;

    // The calls found so far that have one of those names in what they call.
    private readonly HashSet<SyntaxNode> _endingCalls = [];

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

    // Whether the next statement of the source that no path gets to is the first after the last path ended, so that it is
    // reported. A body behind a condition that never ends shares this with the code after it, which is then not reported again.
    private bool _mayReportUnreachable = true;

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

    // Whether the statement being walked has a 'throw' that took the jump after it as its operand (rule 6.23).
    private bool _hasLostStatement;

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

    // Where the initializers at the top level are recorded, while they are walked.
    private EarlyReads? _initializers;

    // Where what the walked code uses is recorded, or null if that is not needed.
    private EarlyReads.Code? _code;

    // Whether the code is that of a function that returns 'Nothing', where a rejected call may be meant as the one that never returns.
    private bool _neverCompletes;

    private FlowAnalysis(DiagnosticBag diagnostics, Mistakes mistakes, ImmutableArray<PropertySymbol> properties)
    {
        _diagnostics = diagnostics;
        _mistakes = mistakes;
        _namesThatEndPaths = mistakes.EndPaths ? mistakes.NonexistentNames : FrozenSet<TextSpan>.Empty;
        _properties = properties;
        _state = State.Start(properties);
    }

    /// <summary>
    /// Creates the analysis of code that creates the objects of <paramref name="type"/>.
    /// </summary>
    private FlowAnalysis(DiagnosticBag diagnostics, Mistakes mistakes, BoundDeclaredType type)
        : this(diagnostics, mistakes, type.PropertiesToAssign)
        => _mayRunOverrides = type.Symbol is ClassSymbol { CanBeExtended: true };

    /// <summary>
    /// Analyzes the parameter defaults and the body of every constructor and function of
    /// <paramref name="program"/>, and the initializers of its types and of its top-level properties.
    /// The program may have bound with errors: its flow diagnostics are reported with the binder's.
    /// </summary>
    /// <remarks>
    /// A call that names a function, or anything before the dot, that does not exist may be meant to never return, so an error that needs the
    /// path to go on after one is left out. A second walk, in which no path does, finds the errors that do not need that. All else is as in
    /// the first walk, where such a call is like any other that is rejected. Code that can't be reached there can't be reached either if the
    /// call never returns.
    /// </remarks>
    public static FlowAnalysisResult Analyze(LoweredProgram program)
    {
        var mistakes = new Mistakes(program.NonexistentNames, EndPaths: false, FrozenSet<FunctionSymbol>.Empty);
        mistakes = mistakes with { CompletingFunctions = FindCompletingFunctions(program, mistakes) };
        var result = Analyze(program, mistakes);
        if (program.NonexistentNames.Count == 0 || !result.Diagnostics.Any(NeedsPath))
            return result;

        var certain = Analyze(program, mistakes with { EndPaths = true }).Diagnostics.Select(KeyOf).ToHashSet();
        result.Diagnostics.Remove(result.Diagnostics.Where(error => NeedsPath(error) && !certain.Contains(KeyOf(error))).ToHashSet());
        return result;

        static bool NeedsPath(Diagnostic diagnostic)
            => diagnostic.Severity == DiagnosticSeverity.Error && diagnostic.Descriptor != DiagnosticDescriptors.Binder.UnreachableCode;

        // The two walks may name another property in the same error. Only a constructor has one error for each property in the same place.
        static (DiagnosticDescriptor Descriptor, TextSpan Span, string? Message) KeyOf(Diagnostic diagnostic)
            => (diagnostic.Descriptor, diagnostic.Span, diagnostic.Descriptor == DiagnosticDescriptors.Binder.ConstructorLeavesPropertyUnassigned ? diagnostic.Message : null);
    }

    /// <summary>
    /// Finds the functions of <paramref name="program"/> that return <c>Nothing</c> but whose end can be reached, which is reported.
    /// </summary>
    private static HashSet<FunctionSymbol> FindCompletingFunctions(LoweredProgram program, Mistakes mistakes)
        => program.Functions
            .Where(function => function is { Symbol.ReturnType: var type, Body: { } body } && type == TypeSymbol.Nothing
                && Analyze(body, new DiagnosticBag(), mistakes, code: null, neverCompletes: true))
            .Select(static function => function.Symbol)
            .ToHashSet();

    private static FlowAnalysisResult Analyze(LoweredProgram program, Mistakes mistakes)
    {
        var diagnostics = new DiagnosticBag();
        HashSet<BoundCallExpression> firstAssignments = [];
        HashSet<PropertySymbol> unassigned = [];
        var earlyReads = program.Properties.Symbols.IsEmpty ? null : new EarlyReads();
        var constructors = program.Types.SelectMany(static type => type.Constructors);
        foreach (var (parameter, value) in constructors.Concat<BoundCallable>(program.Functions).SelectMany(static callable => callable.Parameters.Zip(callable.Defaults)))
        {
            if (value is not null)
                new FlowAnalysis(diagnostics, mistakes, properties: []) { _code = earlyReads?.CodeOf(parameter) }.Visit(value);
        }

        // An initializer that names a top-level property too early is reported by the binder (rule 4.22.7).
        new FlowAnalysis(diagnostics, mistakes, properties: []) { _initializers = earlyReads }.Visit(program.Properties.Initializers);

        foreach (var type in program.Types)
        {
            var construction = AnalyzeConstruction(type, diagnostics, mistakes, earlyReads);
            firstAssignments.UnionWith(construction._firstAssignments);
            unassigned.UnionWith(construction._unassigned);
        }

        foreach (var function in program.Functions)
        {
            // A function that returns a value or 'Nothing' must not be able to fall off its end.
            var symbol = function.Symbol;
            var returnType = symbol.ReturnType;
            if (function.Body is { } body && Analyze(body, diagnostics, mistakes, earlyReads?.CodeOf(symbol), neverCompletes: returnType == TypeSymbol.Nothing) && returnType != TypeSymbol.Unit && returnType != TypeSymbol.Error)
            {
                ImmutableArray<DiagnosticNote> notes = function.MissingReturn is { } value ? [new(value, "write 'return' here to return this value")] : [];
                if (symbol is AccessorSymbol { Property.Name: var property, Syntax: { } accessor })
                {
                    diagnostics.Report(DiagnosticDescriptors.Binder.MissingValueOfGetter, accessor.Keyword.Span, notes, property, returnType.Name);
                    continue;
                }

                var declaration = symbol.Declaration
                    ?? throw new UnreachableException($"Function '{symbol.Name}' has no declaration.");
                if (returnType == TypeSymbol.Nothing)
                {
                    diagnostics.Report(DiagnosticDescriptors.Binder.FunctionMustNeverComplete, declaration.Name.Span, symbol.DisplayName);
                    continue;
                }

                diagnostics.Report(DiagnosticDescriptors.Binder.MissingReturnValue, declaration.Name.Span, notes, symbol.DisplayName, returnType.Name);
            }
        }

        earlyReads?.Report(diagnostics);
        return new FlowAnalysisResult(diagnostics, firstAssignments, unassigned, earlyReads);
    }

    /// <summary>
    /// Analyzes a lowered <paramref name="body"/>, reporting into <paramref name="diagnostics"/> and
    /// recording what it uses in <paramref name="code"/>, and returns whether its end is reachable:
    /// the end of the block, or the <see cref="BoundUnreachableStatement"/> that the lowerer ends a
    /// function that returns a value with. The <c>return</c> that the lowerer ends a <c>Unit</c>
    /// function with makes the end of its body unreachable.
    /// </summary>
    private static bool Analyze(
        BoundBlockStatement body, DiagnosticBag diagnostics, Mistakes mistakes, EarlyReads.Code? code, bool neverCompletes)
    {
        var analysis = new FlowAnalysis(diagnostics, mistakes, properties: []) { _code = code, _neverCompletes = neverCompletes };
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
    private static FlowAnalysis AnalyzeConstruction(
        BoundDeclaredType type, DiagnosticBag diagnostics, Mistakes mistakes, EarlyReads? earlyReads)
    {
        var analysis = new FlowAnalysis(diagnostics, mistakes, type);
        foreach (var property in type.Symbol.PrimaryConstructor?.Properties ?? [])
        {
            if (property is not null)
                analysis._state.Assign(property);
        }

        // The base class has no properties of the type, so its constructor assigns none.
        var start = analysis._state;
        Dictionary<BoundConstructor, (State End, bool MayReportUnreachable)> baseCalls = [];
        foreach (var constructor in type.Constructors)
        {
            if (constructor.Delegates)
                continue;

            analysis._state = start.Clone();
            analysis._mayReportUnreachable = true;
            if (earlyReads is not null)
            {
                analysis._code = earlyReads.CodeOf(constructor.Symbol);
                analysis._code.Runs.Add(earlyReads.CodeOf(type.Symbol));
            }

            analysis.VisitOptional(constructor.Call);
            baseCalls.Add(constructor, (analysis._state, analysis._mayReportUnreachable));
        }

        // Where every constructor delegates, which is an error, the initializers are walked all the same.
        analysis._state = baseCalls.Count == 0 ? start : baseCalls.Values.Select(static call => call.End).Aggregate(State.Join);

        // If no base call ends, that is reported in the constructors.
        analysis._mayReportUnreachable = analysis._state.IsReachable;
        analysis._code = earlyReads?.CodeOf(type.Symbol);
        var isReported = analysis.VisitSequence(type.Initializers.Statements, type.Initializers.Syntax);
        var initialized = analysis._state;
        foreach (var constructor in type.Constructors)
        {
            if (!baseCalls.TryGetValue(constructor, out var called))
            {
                // Every property counts as assigned from the start, so a 'self(...)' that is missing or
                // failed, or a 'self.init(...)' in its place, causes no further errors. A 'let' counts as
                // already assigned only once the call has run.
                var delegating = new FlowAnalysis(diagnostics, mistakes, type) { _code = earlyReads?.CodeOf(constructor.Symbol), _isAfterDelegation = true };
                delegating._state.AssumeAssigned(static _ => true);
                delegating.VisitOptional(constructor.Call);
                delegating.Visit(constructor.Body);
                continue;
            }

            // The initializers only run in this constructor if its own call of the base constructor ends.
            analysis._constructor = constructor.Symbol;
            analysis._code = earlyReads?.CodeOf(constructor.Symbol);
            // If the initializers never end, that is reported in the body of each constructor, unless the one that does not end has
            // a statement that is reported for it (rule 6.28).
            analysis._state = called.End.IsReachable ? initialized.Clone() : called.End;
            analysis._mayReportUnreachable = called.End.IsReachable ? !isReported : called.MayReportUnreachable;
            analysis.Visit(constructor.Body);
            analysis.CheckEveryPropertyIsAssigned(end: null);
        }

        return analysis;
    }

    // ---- Statements ----

    /// <summary>
    /// Visits the statements of a block, or of code that the lowerer has made a block, with <paramref name="syntax"/>. The first one
    /// that can't be reached is reported once, if the source wrote it, and so is the value of <paramref name="block"/>, the
    /// block expression that they are in, if any. The caller visits the value, and then calls <see cref="LeaveBlock"/>.
    /// </summary>
    /// <returns>
    /// Whether the first of the statements that never ends has a statement in it that is reported for that, as an <c>if</c> whose
    /// condition never ends may have.
    /// </returns>
    private bool VisitSequence(IReadOnlyList<BoundStatement> statements, SyntaxNode? syntax, BoundBlockExpression? block = null)
    {
        var isEndReported = false;
        var isReached = false;
        var previous = (syntax as Block)?.OpenBrace?.Span;
        SyntaxNode? ended = null;
        foreach (var statement in statements)
        {
            // The text on the line of a jump, which has been reported, may be meant as a part of it, as in 'break outer'.
            if (isReached && !_state.IsReachable && statement.Syntax is ExpressionStatement { Expression: ErrorExpression { FollowsStatement: true, StartsStatement: true } })
            {
                if (ended is ExpressionStatement { Expression: BreakExpression })
                    MayLeaveLoops(_enclosingLoops);
                LosePath();
            }

            ReportIfUnreachable(statement.Syntax, StartsAfter(statement.Syntax, previous));
            isReached = _state.IsReachable;
            var around = _hasLostStatement;
            _hasLostStatement = false;

            // A local that the lowerer stores an operand in has the syntax of the construct that the block stands for. The
            // block of a 'when' only stores its subject.
            if (statement is BoundVariableDeclaration { Initializer: { } operand } stored && (stored.Syntax == block?.Syntax || block?.Syntax is WhenExpression) && MayBeNull(operand))
                Store(stored.Variable, operand);
            else if (statement is BoundVariableDeclaration { Variable: var returned, Initializer: BoundCallExpression call, Syntax: CallExpression callSyntax } && callSyntax == block?.Syntax)
                StoreResult(returned, call);
            else
                Visit(statement);

            // A subject of type 'Nothing' has been reported, so the entries are not reported as well. Nor is the code after a 'return' or
            // 'throw' of a 'try' without its 'catch', because that code may be the 'catch'.
            if (isReached && !_state.IsReachable
                && ((block?.Syntax is WhenExpression && statement is BoundVariableDeclaration { Initializer: { } subject } && subject.Type == TypeSymbol.Nothing)
                    || (statement.Syntax is Statement source && Parser.LastOperandOf(source) is TryExpression { HasHandler: false })))
            {
                LosePath();
            }

            // A safe call on a receiver whose type is not nullable always runs (rule 6.7.1).
            if (statement is BoundVariableDeclaration { Variable: { IsCopyOfNullable: true } receiver, Initializer: { } value } && !MayBeNull(value))
                _storedOutcomes[receiver] = (State.Impossible(_state), _state.Clone());
            FollowLostStatement(around);
            if (isReached)
                isEndReported = IsReportedUnreachable(_state);
            previous = statement.Syntax?.Span ?? previous;
            ended = statement.Syntax;
        }

        // The value of a block is its last statement, and that of a 'when' may be the body of its last entry.
        if (block?.Value is not { } result)
            return isEndReported;
        if (syntax is Block { Statements: [.., var last] })
            ReportIfUnreachable(last, isInSource: true);
        else
            ReportBranchIfUnreachable(result.Syntax, syntax is WhenEntry || StartsAfter(result.Syntax, previous));
        FollowMisspelledBreak(result);
        return isEndReported;

        // Code that the lowerer adds for a construct has the construct's span, so code it adds before or after the code it
        // keeps does not start after the code before it. Statements the source wrote do.
        static bool StartsAfter(SyntaxNode? code, TextSpan? previous) => code?.Span.Start >= previous?.End;
    }

    /// <summary>
    /// Leaves the block with <paramref name="syntax"/>. After one that could be entered, the first statement that can't be reached
    /// is reported even if one in the block has been (rule 6.28).
    /// </summary>
    private void LeaveBlock(SyntaxNode? syntax, bool wasEntered)
        => _mayReportUnreachable |= wasEntered && syntax is Block;

    /// <summary>
    /// Makes the outcome unknown where the statement or block just walked has a <c>throw</c> that took the jump after it as its operand.
    /// That has been reported. The jump was probably meant to be the next statement, as in <c>let x = s ?? throw</c> with <c>return 5</c>
    /// on the next line, and would have ended the path. The code around, walked so far, has another such <c>throw</c> if
    /// <paramref name="around"/> says so.
    /// </summary>
    private void FollowLostStatement(bool around)
    {
        if (_hasLostStatement && _state.IsReachable)
            _state = State.Unknown();
        _hasLostStatement = around;
    }

    /// <summary>
    /// Reports the statement <paramref name="syntax"/> if it is the first one that can't be reached. Code that the lowerer adds,
    /// which is not <paramref name="isInSource"/>, is not reported.
    /// </summary>
    private void ReportIfUnreachable(SyntaxNode? syntax, bool isInSource)
    {
        if (_state.IsReachable)
        {
            _mayReportUnreachable = true;
            return;
        }

        // The walks of a loop that do not report leave the statement to the one that does.
        if (!_mayReportUnreachable || !_reporting || !IsCode(syntax))
            return;

        // Past an abandoned statement or an unmatched 'when', whether the code runs is unknown.
        if (_state.IsUnknown)
        {
            _mayReportUnreachable = false;
        }
        else if (isInSource && syntax is not null)
        {
            Report(DiagnosticDescriptors.Binder.UnreachableCode, syntax.Span);
            _mayReportUnreachable = false;
        }
    }

    /// <summary>
    /// Reports <paramref name="syntax"/>, the body of an entry of a <c>when</c> or the <c>if</c> after an <c>else</c>, like
    /// <see cref="ReportIfUnreachable"/>. The statements of a block are reported when it is visited, and so are the bodies of the
    /// entries that a <c>when</c> goes on with.
    /// </summary>
    private void ReportBranchIfUnreachable(SyntaxNode? syntax, bool isInSource)
    {
        if (syntax is not (Block or WhenEntry))
            ReportIfUnreachable(syntax, isInSource);
    }

    /// <summary>
    /// Goes on from <paramref name="state"/> in <paramref name="branch"/>, one of the two of <paramref name="conditional"/>. The
    /// branches of a ternary, and those that the lowerer adds, which have the syntax of the conditional, are no statements.
    /// </summary>
    private void EnterBranch(BoundIfExpression conditional, BoundExpression? branch, State state)
    {
        _state = state;
        FollowMisspelledBreak(branch);
        if (conditional.Syntax is not (IfExpression or WhenEntry)
            || branch is null or BoundErrorExpression { Kind: BoundErrorKind.MissingElse }
            || branch.Syntax == conditional.Syntax)
        {
            return;
        }

        ReportBranchIfUnreachable(conditional.Syntax is WhenEntry entry && branch == conditional.Then ? entry.Body : branch.Syntax, isInSource: true);
    }

    /// <summary>
    /// Gets whether no path gets to <paramref name="state"/>, which is at or before the current point, and a statement has been
    /// reported for that.
    /// </summary>
    private bool IsReportedUnreachable(State state) => state is { IsReachable: false, IsUnknown: false } && !_mayReportUnreachable;

    /// <summary>
    /// Ends the path at an expression that never completes. The first statement after it can't be reached.
    /// </summary>
    private void EndPath()
    {
        _mayReportUnreachable |= _state.IsReachable;
        _state = State.Unreachable();
    }

    /// <summary>
    /// Makes the outcome unknown at a mistake that has been reported, so that no statement after it is reported as unreachable.
    /// </summary>
    private void LosePath()
    {
        _mayReportUnreachable = false;
        _state = State.Unknown();
    }

    /// <summary>
    /// Whether <paramref name="syntax"/> is code, and not text that the parser skipped and that cannot
    /// start a statement.
    /// </summary>
    private static bool IsCode(SyntaxNode? syntax)
        => (syntax is ExpressionStatement statement ? statement.Expression : syntax) is not ErrorExpression { StartsStatement: false };

    /// <inheritdoc/>
    protected internal override void VisitBlockStatement(BoundBlockStatement node)
    {
        var wasEntered = _state.IsReachable;
        VisitSequence(node.Statements, node.Syntax);
        LeaveBlock(node.Syntax, wasEntered);
    }

    /// <inheritdoc/>
    protected internal override void VisitExpressionStatement(BoundExpressionStatement node)
    {
        FollowMisspelledBreak(node.Expression);
        Visit(node.Expression);
    }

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

        // At the top level, only what stores an initializer assigns a field, and elsewhere only a setter does.
        if (node.Field is BackingFieldSymbol { IsStatic: true, Property: var stored })
        {
            _code?.Writes.Add(stored);
            var around = _code;
            _code = _initializers?.AddInitializer(stored) ?? around;
            Visit(node.Value);
            _code = around;
            return;
        }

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
        _state = JoinBreaks(loop.Target, IsConstant(loop.Condition, true) ? State.Unreachable() : condition.WhenFalse);
    }

    /// <inheritdoc/>
    protected internal override void VisitDoWhileStatement(BoundDoWhileStatement loop)
    {
        var head = FindLoopHead(loop.Target, state =>
        {
            _state = state;
            _state = VisitLoopBody(loop.Target, loop.Body);
            var repeats = VisitCondition(loop.Condition).WhenTrue;
            return IsConstant(loop.Condition, false) ? State.Unreachable() : repeats;
        });

        _state = head;
        _breaks[loop.Target] = [];
        _state = VisitLoopBody(loop.Target, loop.Body);
        var ends = VisitCondition(loop.Condition).WhenFalse;
        _state = JoinBreaks(loop.Target, IsConstant(loop.Condition, true) ? State.Unreachable() : ends);
    }

    /// <summary>
    /// Records whether the end of a function that returns a value or <c>Nothing</c>, which the lowerer
    /// marks as unreachable, can be reached. Nothing runs after it.
    /// </summary>
    protected internal override void VisitUnreachableStatement(BoundUnreachableStatement node)
    {
        _reachesUnreachable |= _state.IsReachable;
        _state = State.Unreachable();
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
        return _continues[target].Aggregate(_state, State.Join);
    }

    /// <summary>
    /// The state after a loop: where the normal exit and every <c>break</c> meet.
    /// </summary>
    private State JoinBreaks(LoopTarget target, State normalExit)
        => _breaks[target].Aggregate(normalExit, State.Join);

    /// <summary>
    /// Records the state at a jump to <paramref name="target"/>, unless no path gets to the jump;
    /// one with an unknown outcome may. Code after the jump is unreachable.
    /// </summary>
    private void Jump(Dictionary<LoopTarget, List<State>> jumps, LoopTarget target)
    {
        if (_state.IsReachable || _state.IsUnknown)
            Record(jumps, target, _state);

        EndPath();
    }

    /// <summary>
    /// Records that the path may be meant to leave each of <paramref name="loops"/> here, with a <c>break</c> that has a mistake.
    /// </summary>
    private void MayLeaveLoops(IEnumerable<LoopTarget> loops)
    {
        foreach (var loop in loops)
            Record(_breaks, loop, State.Unknown());
    }

    /// <summary>
    /// Records that <paramref name="code"/>, a statement, a branch or the value of one, may be meant as a <c>break</c> if it is only a
    /// name that does not exist, as <c>brek</c> is.
    /// </summary>
    private void FollowMisspelledBreak(BoundExpression? code)
    {
        if (code is BoundErrorExpression { Syntax: IdentifierExpression name })
            FollowMisspelledBreak(name);
    }

    private void FollowMisspelledBreak(Expression code)
    {
        if (code is IdentifierExpression { Identifier.Span: var span } && _mistakes.NonexistentNames.Contains(span) && (_state.IsReachable || _state.IsUnknown))
            MayLeaveLoops(_enclosingLoops.Take(1));
    }

    /// <summary>
    /// Records that each <c>break</c> in <paramref name="syntax"/>, code that did not bind, may leave the loops around that code, unless it is
    /// one of the <paramref name="conditionals"/>. One without a label leaves the loop that it is in, which may be a part of the code.
    /// </summary>
    private void FollowUnboundBreaks(SyntaxNode syntax, IReadOnlyDictionary<SyntaxNode, BoundExpression> conditionals, bool isInLoop = false)
    {
        if (_enclosingLoops.Count == 0 || !(_state.IsReachable || _state.IsUnknown) || conditionals.ContainsKey(syntax))
            return;

        if (syntax is BreakExpression { Label: var label })
        {
            if (label is not null || !isInLoop)
                MayLeaveLoops(label is null ? _enclosingLoops.Take(1) : _enclosingLoops);
            return;
        }

        foreach (var child in syntax.Children)
            FollowUnboundBreaks(child, conditionals, isInLoop || syntax is ForStatement or WhileStatement or DoWhileStatement);
    }

    private void Record(Dictionary<LoopTarget, List<State>> jumps, LoopTarget target, State state)
    {
        if (!jumps.TryGetValue(target, out var states))
            jumps[target] = states = [];
        _jumpsInTry?.Add((jumps, target, states.Count));
        states.Add(state);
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
            if (_state.IsReachable && node.Function is FunctionSymbol called && _mistakes.CompletingFunctions.Contains(called))
                LosePath();
            else
                EndPath();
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
            // Whether a property that is not tracked is assigned, although it is one of the class with a backing
            // field, is not known because of an error that has been reported.
            AccessorSymbol { Property: { CanBeOverridden: true } property } when !IsUnknown(property) => property.Name,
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

        bool IsUnknown(PropertySymbol property)
            => property.HasBackingField && property.DeclaringType == call.Receiver?.Type && !_properties.Contains(property);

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
        var wasEntered = _state.IsReachable;
        VisitSequence(node.Statements, node.Syntax, node);
        if (node.Syntax is not Block)
        {
            VisitOptional(node.Value);
            return;
        }

        var around = _hasLostStatement;
        _hasLostStatement = false;
        VisitOptional(node.Value);
        LeaveBlock(node.Syntax, wasEntered);
        FollowLostStatement(around);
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

        // The 'catch' that is missing or broken, which has been reported, may complete.
        if (node is { Catches.Count: 0, Finally: null } && start.IsReachable && !first.IsReachable && !second.IsReachable)
        {
            LosePath();
            return (State.Unknown(), State.Unknown());
        }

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
        // Where the exception is missing, that has been reported, and the code after it is not reported as well. That is also the operand
        // on a later line, which was meant as the next statement.
        var lacksException = node.Type == TypeSymbol.Error && _state.IsReachable;
        if (lacksException && node.Syntax is ThrowExpression { IsOperandOnLaterLine: true })
            LosePath();
        Visit(node.Exception);
        _hasLostStatement |= node.Exception.Type == TypeSymbol.Nothing;
        if (lacksException)
            LosePath();
        else
            EndPath();
    }

    /// <inheritdoc/>
    protected internal override void VisitReturnExpression(BoundReturnExpression node)
    {
        VisitOptional(node.Value);
        Return(node.Syntax);

        // The next statement may be meant as the value, or the 'return' may not be meant to be there.
        if (node.LacksValue && _state.IsReachable)
            LosePath();
        else
            EndPath();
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
    {
        // A loop further out may have the label too, which has been reported.
        if (node.Syntax is BreakExpression { Label: not null } && (_state.IsReachable || _state.IsUnknown))
            MayLeaveLoops(_enclosingLoops.Where(loop => loop != node.Target && loop.Name == node.Target.Name));
        Jump(_breaks, node.Target);
    }

    /// <inheritdoc/>
    protected internal override void VisitContinueExpression(BoundContinueExpression node)
        => Jump(_continues, node.Target);

    /// <summary>
    /// Ends the path at a statement the parser abandoned, with an unknown outcome. The
    /// outcome may be a <c>break</c> out of any enclosing loop, so each loop's exit gets
    /// the unknown outcome too. Two other paths end the same way, but cannot leave a loop: the one at
    /// an unknown condition, and the one where a <c>when</c> over a value of an unknown type matches
    /// no entry. A missing <c>else</c> may have assigned anything. Any other error leaves the path as it is, except
    /// for what the conditionals, the jumps and the <see cref="_namesThatEndPaths"/> in the rejected code do, and in a function that returns
    /// <c>Nothing</c>, where a rejected call may be meant to never return.
    /// </summary>
    protected internal override void VisitErrorExpression(BoundErrorExpression node)
    {
        _code?.HasError = true;

        // Where it is not known whether the code is reached, a jump in it may still leave a loop.
        if (node.Kind == BoundErrorKind.Rejected)
        {
            if (node.Syntax is { } syntax)
            {
                FollowUnboundBreaks(syntax, node.Conditionals);
                VisitRejected(syntax, node.Conditionals);
            }

            if (_neverCompletes && node.Syntax is CallExpression && _state.IsReachable)
                _state = State.Unknown();
            return;
        }

        if (!_state.IsReachable)
            return;

        if (node.Kind == BoundErrorKind.MissingElse)
        {
            _state.AssumeAssigned(static _ => true);
            return;
        }

        if (node.Kind == BoundErrorKind.AbandonedStatement)
        {
            foreach (var loop in _enclosingLoops)
                Record(_breaks, loop, State.Unknown());
        }

        _state = State.Unknown();
    }

    /// <summary>
    /// Follows <paramref name="syntax"/>, code that did not bind: the branches of its <paramref name="conditionals"/>, the jumps
    /// among them, and the operators that may not run their right operand. Every local and every property of <c>self</c> that is an
    /// argument outside the conditionals counts as assigned from there on: a call might have
    /// assigned it if it is marked with <c>&amp;</c> or lacks the mark, or else would itself have been
    /// reported for reading it. Only the name in <c>a</c> is known, so everything of that name counts,
    /// also what a local hides. In <c>self.a</c> it can only be a property.
    /// </summary>
    private void VisitRejected(SyntaxNode syntax, IReadOnlyDictionary<SyntaxNode, BoundExpression> conditionals)
    {
        if (conditionals.TryGetValue(syntax, out var conditional))
        {
            var before = _state;
            Visit(conditional);
            _state = AfterRejected(before, _state);
            return;
        }

        if (syntax is BinaryExpression { Operator.Kind: BinaryOperatorKind.And or BinaryOperatorKind.Or })
        {
            var (whenTrue, whenFalse) = VisitRejectedCondition(syntax, conditionals);
            _state = State.Join(whenTrue, whenFalse);
            return;
        }

        if (syntax is BinaryExpression { Operator.Kind: BinaryOperatorKind.NullCoalescing } or AsExpression || PartsOfSafeCall(syntax) is not null)
        {
            if (VisitRejectedNullable(syntax, conditionals) is var (whenNull, whenPresent))
                _state = State.Join(whenNull, whenPresent);
            return;
        }

        if (syntax is Argument { Expression: IdentifierExpression { Name: var name } })
            _state.AssumeAssigned(value => value.Name == name);
        else if (syntax is Argument { Expression: MemberAccessExpression { Name: var member, Target: var target } } && IsSelf(target))
            _state.AssumeAssigned(value => value is PropertySymbol && value.Name == member);
        else if (syntax is Argument { Expression: var argument })
        {
            // The call may be meant to say that it is not null (rule 10.1.1).
            _state = VisitRejectedPresent(argument, conditionals);
            return;
        }

        if (syntax is UnaryExpression { Kind: UnaryOperatorKind.NotNull, Operand: var operand })
        {
            _state = Split(VisitRejectedNullable(operand, conditionals)).WhenPresent;
            return;
        }

        // Hardly any operator but an equality takes null, so what may be null is meant to be tested first.
        if (syntax is BinaryExpression { Left: var left, Right: var right, Operator.Kind: var kind } && !Binder.IsEquality(kind))
        {
            _state = VisitRejectedPresent(left, conditionals);
            _state = VisitRejectedPresent(right, conditionals);
            return;
        }

        foreach (var child in syntax.Children)
            VisitRejected(child, conditionals);
        FollowEndingCall(syntax);
    }

    /// <summary>
    /// Ends the path after <paramref name="syntax"/>, code that did not bind, if it is one of the calls after which no path goes on.
    /// A <c>this(...)</c>, <c>base(...)</c> or <c>.init(...)</c> is meant as the call of a constructor, which returns.
    /// </summary>
    private void FollowEndingCall(SyntaxNode syntax)
    {
        if (syntax is not CallExpression { Callee: var callee })
            return;

        while (callee is ParenthesizedExpression parenthesized)
            callee = parenthesized.Expression;
        if (callee is IdentifierExpression { Name: "this" or "base" } or MemberExpression { MemberName.Kind: TokenKind.InitKeyword } || !HasNameThatEndsPath(callee))
            return;

        _endingCalls.Add(syntax);
        if (_state.IsReachable)
            _state = State.Unknown();
    }

    /// <summary>
    /// Gets whether <paramref name="callee"/>, what a call calls or a part that gives its value, has one of the
    /// <see cref="_namesThatEndPaths"/>. Those in an argument, a condition or a string say nothing about what is called. A call in it has been
    /// followed before, so a chain of calls is not searched again for each. The blocks of an <c>if</c>, <c>when</c> or <c>try</c> are not
    /// searched.
    /// </summary>
    private bool HasNameThatEndsPath(Expression callee) => callee switch
    {
        IdentifierExpression identifier => _namesThatEndPaths.Contains(identifier.Identifier.Span),
        MemberAccessExpression member => _namesThatEndPaths.Contains(member.MemberName.Span) || HasNameThatEndsPath(member.Target),
        MemberExpression member => _namesThatEndPaths.Contains(member.MemberName.Span),
        SelfExpression { Label.Span: var label } => _namesThatEndPaths.Contains(label),
        SuperExpression { Label.Span: var label } => _namesThatEndPaths.Contains(label),
        CallExpression call => _endingCalls.Contains(call),
        IndexExpression subscript => HasNameThatEndsPath(subscript.Target),
        UnaryExpression { Kind: UnaryOperatorKind.NotNull, Operand: var operand } => HasNameThatEndsPath(operand),
        ParenthesizedExpression parenthesized => HasNameThatEndsPath(parenthesized.Expression),
        AsExpression cast => _namesThatEndPaths.Contains(cast.Type.Span) || HasNameThatEndsPath(cast.Expression),
        BinaryExpression { Operator.Kind: BinaryOperatorKind.NullCoalescing } coalesce => HasNameThatEndsPath(coalesce.Left) || HasNameThatEndsPath(coalesce.Right),
        TernaryExpression ternary => HasNameThatEndsPath(ternary.WhenTrue) || HasNameThatEndsPath(ternary.WhenFalse),
        _ => false,
    };

    /// <summary>
    /// Returns the state after a conditional or jump in code that did not bind, which starts in <paramref name="before"/> and ends in
    /// <paramref name="state"/>. The code after one that always jumps is not reported as unreachable beside the error, unless a jump
    /// before it has made it so.
    /// </summary>
    private static State AfterRejected(State before, State state)
        => state.IsReachable || before is { IsReachable: false, IsUnknown: false } ? state : State.Unknown();

    /// <summary>
    /// Gets the parts of <paramref name="syntax"/> as <see cref="Binder.PartsOfSafeCall"/> does. Any other assignment to a member or
    /// element counts too, because it may have been rejected for lacking the <c>?</c>.
    /// </summary>
    private static (Expression Target, IEnumerable<SyntaxNode> Skippable)? PartsOfSafeCall(SyntaxNode syntax)
        => Binder.PartsOfSafeCall(syntax) ?? syntax switch
        {
            AssignmentStatement { Target: (MemberAccessExpression or IndexExpression) and var target, Value: var value } => (target, [value]),
            _ => null,
        };

    /// <summary>
    /// Follows <paramref name="syntax"/>, a condition that did not bind, like <see cref="VisitCondition"/>.
    /// </summary>
    private (State WhenTrue, State WhenFalse) VisitRejectedCondition(SyntaxNode syntax, IReadOnlyDictionary<SyntaxNode, BoundExpression> conditionals)
    {
        if (conditionals.TryGetValue(syntax, out var conditional))
        {
            var before = _state;
            var (whenTrue, whenFalse) = VisitCondition(conditional);
            return (AfterRejected(before, whenTrue), AfterRejected(before, whenFalse));
        }

        switch (syntax)
        {
            case ParenthesizedExpression parenthesized:
                return VisitRejectedCondition(parenthesized.Expression, conditionals);
            case LiteralExpression { Value: bool value }:
                return ConstantCondition(value);
            case UnaryExpression { Kind: UnaryOperatorKind.Not } not:
                return Negate(VisitRejectedCondition(not.Operand, conditionals));

            case BinaryExpression { Operator.Kind: (BinaryOperatorKind.And or BinaryOperatorKind.Or) and var kind } binary:
                var left = VisitRejectedCondition(binary.Left, conditionals);
                _state = kind == BinaryOperatorKind.And ? left.WhenTrue : left.WhenFalse;
                return ShortCircuit(kind == BinaryOperatorKind.And, left, VisitRejectedCondition(binary.Right, conditionals));

            case BinaryExpression
            {
                Operator.Kind: (BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals or BinaryOperatorKind.ReferenceEquals or BinaryOperatorKind.ReferenceNotEquals) and var kind,
            } equality:
                var isEqual = kind is BinaryOperatorKind.Equals or BinaryOperatorKind.ReferenceEquals;
                var (operand, other) = WithoutParentheses(equality.Left) is LiteralExpression
                    ? (equality.Right, equality.Left) : (equality.Left, equality.Right);
                switch (WithoutParentheses(other))
                {
                    case LiteralExpression { Kind: LiteralKind.Null }:
                        return NegateUnless(!isEqual, WhetherPresent(VisitRejectedNullable(operand, conditionals)));
                    case LiteralExpression { Value: bool expected }:
                        return NegateUnless(expected == isEqual, VisitRejectedCondition(operand, conditionals));
                    default:
                        _state = VisitRejectedPresent(operand, conditionals);
                        return Undecided(VisitRejectedPresent(other, conditionals));
                }

            case BinaryExpression { Operator.Kind: BinaryOperatorKind.NullCoalescing } coalesce:
                var (isNull, isPresent) = Split(VisitRejectedNullable(coalesce.Left, conditionals));
                _state = isNull;
                FollowMisspelledBreak(coalesce.Right);
                var otherwise = VisitRejectedCondition(coalesce.Right, conditionals);
                return (State.Join(isPresent, otherwise.WhenTrue), State.Join(isPresent, otherwise.WhenFalse));

            case IsExpression test:
                return Undecided(VisitRejectedPresent(test.Expression, conditionals));

            // It may be meant to be a test of a value that may be null.
            default:
                return Undecided(VisitRejectedPresent(syntax, conditionals));
        }

        static (State WhenTrue, State WhenFalse) Undecided(State state) => (state, state.Clone());
        static Expression WithoutParentheses(Expression expression)
            => expression is ParenthesizedExpression { Expression: var inner } ? WithoutParentheses(inner) : expression;
    }

    /// <summary>
    /// Follows <paramref name="syntax"/>, an operand of a condition that did not bind, and returns the state where its value is not
    /// null. What the condition gives for null is not known, so that path is left out rather than cause an error that the
    /// corrected code may not have. If only null gets past the operand, the outcome is unknown. In the walk with
    /// <see cref="_namesThatEndPaths"/>, which only confirms errors, the path goes on instead, since a call that ends the other one
    /// does not run.
    /// </summary>
    private State VisitRejectedPresent(SyntaxNode syntax, IReadOnlyDictionary<SyntaxNode, BoundExpression> conditionals)
    {
        var (isNull, isPresent) = Split(VisitRejectedNullable(syntax, conditionals));
        if (!isNull.IsReachable || isPresent.IsReachable)
            return isPresent;
        return _namesThatEndPaths.Count > 0 ? isNull : State.Unknown();
    }

    /// <summary>
    /// Follows <paramref name="syntax"/>, code that did not bind and whose value may be null, like <see cref="VisitNullable"/>.
    /// </summary>
    private (State WhenNull, State WhenPresent)? VisitRejectedNullable(SyntaxNode syntax, IReadOnlyDictionary<SyntaxNode, BoundExpression> conditionals)
    {
        if (conditionals.TryGetValue(syntax, out var conditional))
        {
            var before = _state;
            var outcomes = VisitNullable(conditional);
            _state = AfterRejected(before, _state);
            return outcomes is var (whenNull, whenPresent) ? (AfterRejected(before, whenNull), AfterRejected(before, whenPresent)) : null;
        }

        if (syntax is ParenthesizedExpression parenthesized)
            return VisitRejectedNullable(parenthesized.Expression, conditionals);
        if (syntax is AsExpression cast)
        {
            if (VisitRejectedNullable(cast.Expression, conditionals) is not var (castNull, castPresent))
                return null;
            if (cast.IsSafe || Binder.TakesNull(cast.Type))
                return (cast.IsSafe ? State.Join(castNull, castPresent) : castNull, castPresent);

            _state = castPresent;
            return null;
        }

        // The value for null may be null itself.
        if (syntax is BinaryExpression { Operator.Kind: BinaryOperatorKind.NullCoalescing } coalesce)
        {
            var (isNull, isPresent) = Split(VisitRejectedNullable(coalesce.Left, conditionals));
            _state = isNull;
            FollowMisspelledBreak(coalesce.Right);
            if (coalesce.Right is LiteralExpression { Kind: LiteralKind.Null })
                return (isNull, isPresent);

            var (otherIsNull, otherIsPresent) = Split(VisitRejectedNullable(coalesce.Right, conditionals));
            return (otherIsNull, State.Join(isPresent, otherIsPresent));
        }

        // What a safe call evaluates only if its receiver is not null may not be evaluated. Where an error leaves open whether
        // that may be null, it is not known whether a jump out of it is taken.
        if (PartsOfSafeCall(syntax) is var (receiver, skippable))
        {
            var outcomes = VisitRejectedNullable(receiver, conditionals);
            var (skipped, isPresent) = Split(outcomes);
            if (conditionals.TryGetValue(receiver, out var bound) && bound.Type is not NullableTypeSymbol && bound.Type != TypeSymbol.Error)
                skipped = State.Impossible(isPresent);
            _state = isPresent;
            foreach (var part in skippable)
                VisitRejected(part, conditionals);
            FollowEndingCall(syntax);

            // Whether the value of the access may be null too is not known, so no assignment in the arguments counts where it is. The walk with
            // the names that end paths goes on where the receiver is null, also if that has one of them.
            if (_namesThatEndPaths.Count > 0 || conditionals.ContainsKey(receiver) || outcomes is not null && PartsOfSafeCall(receiver) is not null)
                return (skipped, _state);
            if (skipped.IsReachable && !_state.IsReachable)
                _state = State.Unknown();
            return null;
        }

        VisitRejected(syntax, conditionals);
        return null;
    }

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
        var isReported = IsReportedUnreachable(condition.WhenTrue);

        EnterBranch(ifExpression, ifExpression.Else, condition.WhenFalse);
        VisitOptional(ifExpression.Else);
        _mayReportUnreachable &= !isReported;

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
                var wasEntered = _state.IsReachable;
                VisitSequence(block.Statements, block.Syntax, block);
                var endsOfBlock = VisitCondition(value);
                LeaveBlock(block.Syntax, wasEntered);
                return endsOfBlock;

            case BoundIfExpression { Else: { } @else } conditional:
                var (whenTrue, whenFalse) = VisitCondition(conditional.Condition);
                EnterBranch(conditional, conditional.Then, whenTrue);
                var then = VisitCondition(conditional.Then);
                var isReported = IsReportedUnreachable(whenTrue);
                EnterBranch(conditional, @else, whenFalse);
                var otherwise = VisitCondition(@else);
                _mayReportUnreachable &= !isReported;
                return (State.Join(then.WhenTrue, otherwise.WhenTrue), State.Join(then.WhenFalse, otherwise.WhenFalse));

            case BoundTryExpression attempt:
                return FollowTry(attempt, VisitCondition);

            case BoundErrorExpression { Kind: BoundErrorKind.Rejected, Syntax: { } syntax } error:
                FollowUnboundBreaks(syntax, error.Conditionals);
                return VisitRejectedCondition(syntax, error.Conditionals);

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
                var wasEntered = _state.IsReachable;
                VisitSequence(block.Statements, block.Syntax, block);
                var endsOfBlock = VisitNullable(value);
                LeaveBlock(block.Syntax, wasEntered);
                return endsOfBlock;

            case BoundIfExpression { Else: { } @else } conditional:
                var condition = VisitCondition(conditional.Condition);
                EnterBranch(conditional, conditional.Then, condition.WhenTrue);
                var then = VisitBranch(conditional.Then);
                var afterThen = _state;
                var isReported = IsReportedUnreachable(condition.WhenTrue);
                EnterBranch(conditional, @else, condition.WhenFalse);
                var otherwise = VisitBranch(@else);
                _mayReportUnreachable &= !isReported;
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

            case BoundErrorExpression { Kind: BoundErrorKind.Rejected, Syntax: { } syntax } error:
                FollowUnboundBreaks(syntax, error.Conditionals);
                return VisitRejectedNullable(syntax, error.Conditionals);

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
        // A variable that starts with a value, or is declared outside the code walked, such as an abandoned
        // top-level declaration, counts as assigned, and so does a property of an object that exists.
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
    /// The mistakes of the program that make it unknown where a path goes on. A program without errors has none.
    /// </summary>
    /// <param name="NonexistentNames">Those of <see cref="LoweredProgram.NonexistentNames"/>.</param>
    /// <param name="EndPaths">Whether a path ends at a rejected call that has one of these names in what it calls.</param>
    /// <param name="CompletingFunctions">The functions that return <c>Nothing</c> but whose end can be reached.</param>
    private sealed record Mistakes(IReadOnlySet<TextSpan> NonexistentNames, bool EndPaths, IReadOnlySet<FunctionSymbol> CompletingFunctions);

    /// <summary>
    /// What is known at one point of the body: whether it can be reached, and which
    /// locals and properties are not assigned on some path to it, or are assigned on at
    /// least one. A point no path reaches may be past code with an unknown outcome
    /// (<see cref="IsUnknown"/>).
    /// </summary>
    private sealed class State
    {
        // The first holds only what was declared without a value, and the second also what is not.
        private readonly HashSet<ValueSymbol> _maybeUnassigned;
        private readonly HashSet<ValueSymbol> _maybeAssigned;

        // The values that may be assigned only where a local that the lowerer has stored an operand in is null, or only where it
        // is not, each with that local. Once a value is assigned after the local, that says nothing about it any longer.
        private ImmutableHashSet<(VariableSymbol Stored, ValueSymbol Value)> _assignedInOneOutcome;

        private State(
            bool isReachable, HashSet<ValueSymbol> maybeUnassigned, HashSet<ValueSymbol> maybeAssigned, bool isUnknown = false,
            ImmutableHashSet<(VariableSymbol Stored, ValueSymbol Value)>? assignedInOneOutcome = null)
        {
            _assignedInOneOutcome = assignedInOneOutcome ?? [];
            IsReachable = isReachable;
            IsUnknown = isUnknown;
            _maybeUnassigned = maybeUnassigned;
            _maybeAssigned = maybeAssigned;
        }

        public bool IsReachable { get; }

        /// <summary>
        /// Gets whether no path reaches this point because a path ended at code whose
        /// outcome is unknown (see <see cref="VisitErrorExpression"/>), so the code here is not reported unreachable.
        /// </summary>
        public bool IsUnknown { get; }

        /// <summary>
        /// The state where code starts that assigns <paramref name="properties"/>.
        /// </summary>
        public static State Start(ImmutableArray<PropertySymbol> properties) => new(true, [.. properties], []);

        /// <summary>
        /// The state after a jump. It joins as the identity: no path arrives from it.
        /// </summary>
        public static State Unreachable() => new(false, [], []);

        /// <summary>
        /// The state after code whose outcome is unknown. It joins as the identity, like the state
        /// after a jump, but the code after it is not reported unreachable.
        /// </summary>
        public static State Unknown() => new(false, [], [], isUnknown: true);

        /// <summary>
        /// The state where a constant condition has the other value than it always has after <paramref name="state"/>. No path gets
        /// there, so everything is assigned on each, and nothing on any. The code there still counts as reachable: only
        /// loops tell constant conditions apart (rule 6.28).
        /// </summary>
        public static State Impossible(State state) => new(state.IsReachable, [], [], state.IsUnknown, state._assignedInOneOutcome);

        public State Clone() => new(IsReachable, new(_maybeUnassigned), new(_maybeAssigned), IsUnknown, _assignedInOneOutcome);

        /// <summary>
        /// The state where the paths of <paramref name="a"/> and <paramref name="b"/> meet.
        /// Where neither arrives, the outcome is unknown if either path's is.
        /// </summary>
        public static State Join(State a, State b)
        {
            if (!a.IsReachable && !b.IsReachable)
                return a.IsUnknown || b.IsUnknown ? Unknown() : Unreachable();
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
            if (!path.IsReachable && !path.IsUnknown)
                return path;
            if (!path.IsReachable || !end.IsReachable)
                return end.IsReachable || end.IsUnknown ? Unknown() : end;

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
        /// Makes what <paramref name="matches"/> count as assigned from here on, after an error.
        /// </summary>
        public void AssumeAssigned(Predicate<ValueSymbol> matches) => _maybeUnassigned.RemoveWhere(matches);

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
            => IsReachable == other.IsReachable && IsUnknown == other.IsUnknown
                && _maybeUnassigned.SetEquals(other._maybeUnassigned) && _maybeAssigned.SetEquals(other._maybeAssigned)
                && _assignedInOneOutcome.SetEquals(other._assignedInOneOutcome);
    }
}

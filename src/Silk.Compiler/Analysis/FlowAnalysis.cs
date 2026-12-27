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
/// <item>unreachable statements, as a warning (rule 6.28);</item>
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
/// join it again afterwards. A loop can be left through its condition or a <c>break</c>,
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
/// </remarks>
internal sealed class FlowAnalysis : LoweredTreeVisitor
{
    private readonly DiagnosticBag _diagnostics;
    private State _state = State.Start();

    // Whether the point the lowerer marked unreachable can be reached.
    private bool _reachesUnreachable;

    // The locals declared without a value in the code walked so far, and the properties below: all that is tracked.
    private readonly HashSet<ValueSymbol> _tracked;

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

    // Off while a loop body is walked to find the state at the loop's head.
    private bool _reporting = true;

    // The states at the jumps to each loop's exit and to its continue point.
    private readonly Dictionary<LoopTarget, List<State>> _breaks = new();
    private readonly Dictionary<LoopTarget, List<State>> _continues = new();

    // The state last found at the head of each loop.
    private readonly Dictionary<LoopTarget, State> _heads = new();

    // The loops whose bodies enclose the code being walked, innermost on top.
    private readonly Stack<LoopTarget> _enclosingLoops = new();

    private FlowAnalysis(DiagnosticBag diagnostics, ImmutableArray<PropertySymbol> properties)
    {
        _diagnostics = diagnostics;
        _properties = properties;
        _tracked = [.. properties];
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
    /// The program may have bound with errors: its flow diagnostics are reported with the binder's.
    /// </summary>
    public static FlowAnalysisResult Analyze(LoweredProgram program)
    {
        var diagnostics = new DiagnosticBag();
        HashSet<BoundCallExpression> firstAssignments = [];
        HashSet<PropertySymbol> unassigned = [];
        var constructors = program.Types.SelectMany(static type => type.Constructors);
        foreach (var value in constructors.Concat<BoundCallable>(program.Functions).SelectMany(static callable => callable.Defaults))
        {
            if (value is not null)
                new FlowAnalysis(diagnostics, properties: []).Visit(value);
        }

        // An initializer that names a top-level property too early is reported by the binder (rule 4.22.7).
        new FlowAnalysis(diagnostics, properties: []).Visit(program.Properties.Initializers);

        foreach (var type in program.Types)
        {
            var construction = AnalyzeConstruction(type, diagnostics);
            firstAssignments.UnionWith(construction._firstAssignments);
            unassigned.UnionWith(construction._unassigned);
        }

        foreach (var function in program.Functions)
        {
            // A function that returns a value must not be able to fall off its end.
            var symbol = function.Symbol;
            var returnType = symbol.ReturnType;
            if (function.Body is { } body && Analyze(body, diagnostics) && returnType != TypeSymbol.Unit && returnType != TypeSymbol.Error)
            {
                if (symbol is AccessorSymbol { Property.Name: var property, Syntax: { } accessor })
                {
                    diagnostics.Report(DiagnosticDescriptors.Binder.MissingValueOfGetter, accessor.Keyword.Span, property, returnType.Name);
                    continue;
                }

                var declaration = symbol.Declaration
                    ?? throw new UnreachableException($"Function '{symbol.Name}' has no declaration.");
                diagnostics.Report(DiagnosticDescriptors.Binder.MissingReturnValue, declaration.Name.Span, symbol.DisplayName, returnType.Name);
            }
        }

        return new FlowAnalysisResult(diagnostics, firstAssignments, unassigned);
    }

    /// <summary>
    /// Analyzes a lowered <paramref name="body"/>, reporting into <paramref name="diagnostics"/>,
    /// and returns whether its end is reachable: the end of the block, or the
    /// <see cref="BoundUnreachableStatement"/> that the lowerer ends a function that
    /// returns a value with. The <c>return</c> that the lowerer ends a <c>Unit</c>
    /// function with makes the end of its body unreachable.
    /// </summary>
    private static bool Analyze(BoundBlockStatement body, DiagnosticBag diagnostics)
    {
        var analysis = new FlowAnalysis(diagnostics, properties: []);
        analysis.Visit(body);
        return analysis._reachesUnreachable || analysis._state.IsReachable;
    }

    /// <summary>
    /// Analyzes the code that creates the objects of <paramref name="type"/>. The initializers run in
    /// every constructor that does not delegate, after its call of the base constructor, so they are walked
    /// once, and the body of each of these constructors goes on from where they end. In one that delegates,
    /// the other constructor has assigned every property.
    /// </summary>
    /// <returns>
    /// The analysis, which has those of <see cref="FlowAnalysisResult.FirstAssignments"/> and
    /// <see cref="FlowAnalysisResult.UnassignedProperties"/> that the code has.
    /// </returns>
    private static FlowAnalysis AnalyzeConstruction(BoundDeclaredType type, DiagnosticBag diagnostics)
    {
        var analysis = new FlowAnalysis(diagnostics, type);
        foreach (var property in type.Symbol.PrimaryConstructor?.Properties ?? [])
        {
            if (property is not null)
                analysis._state.Declare(property, assigned: true);
        }

        // The base class has no properties of the type, so its constructor assigns none.
        var start = analysis._state;
        Dictionary<BoundConstructor, State> baseCalls = [];
        foreach (var constructor in type.Constructors)
        {
            if (constructor.Delegates)
                continue;

            analysis._state = start.Clone();
            analysis.VisitOptional(constructor.Call);
            baseCalls.Add(constructor, analysis._state);
        }

        // Where every constructor delegates, which is an error, the initializers are walked all the same.
        analysis._state = baseCalls.Count == 0 ? start : baseCalls.Values.Aggregate(State.Join);
        analysis.Visit(type.Initializers);
        var initialized = analysis._state;
        foreach (var constructor in type.Constructors)
        {
            if (!baseCalls.TryGetValue(constructor, out var called))
            {
                // Every property counts as assigned from the start, so a 'self(...)' that is missing or
                // failed, or a 'self.init(...)' in its place, causes no further errors. A 'let' counts as
                // already assigned only once the call has run.
                var delegating = new FlowAnalysis(diagnostics, type);
                delegating._state.Assigned.UnionWith(type.PropertiesToAssign);
                delegating.VisitOptional(constructor.Call);
                delegating.VisitBody(constructor);
                continue;
            }

            // The initializers only run in this constructor if its own call of the base constructor ends.
            analysis._constructor = constructor.Symbol;
            analysis._state = called.IsReachable ? initialized.Clone() : called;
            analysis.VisitBody(constructor);
            analysis.CheckEveryPropertyIsAssigned(end: null);
        }

        return analysis;
    }

    /// <summary>
    /// Visits the body of <paramref name="constructor"/>, which runs after everything else that it does.
    /// </summary>
    private void VisitBody(BoundConstructor constructor)
    {
        // The walk only reports unreachable code in a block that can be entered, so a body that is never
        // got to is reported here (rule 6.28).
        if (_state is { IsReachable: false, IsUnknown: false }
            && constructor.Symbol.Syntax?.Body.Statements.FirstOrDefault(IsCode) is { } first)
        {
            Report(DiagnosticDescriptors.Binder.UnreachableCode, first.Span);
        }

        Visit(constructor.Body);
    }

    // ---- Statements ----

    /// <summary>
    /// Visits a block's statements and, for a block expression, its trailing value.
    /// The first statement that can't be reached in a block that could be entered is
    /// reported once, if the source wrote it.
    /// </summary>
    private void VisitSequence(IReadOnlyList<BoundStatement> statements, BoundExpression? value)
    {
        var mayReport = _state.IsReachable;
        TextSpan? previous = null;
        foreach (var statement in statements)
        {
            mayReport = ReportIfUnreachable(statement.Syntax, previous, mayReport);
            Visit(statement);
            previous = statement.Syntax?.Span ?? previous;
        }

        if (value is not null)
        {
            ReportIfUnreachable(value.Syntax, previous, mayReport);
            Visit(value);
        }
    }

    /// <summary>
    /// Reports the code of <paramref name="syntax"/> if it is the first of its block that
    /// can't be reached, and returns whether a later one may still be reported.
    /// </summary>
    /// <remarks>
    /// Code that the lowerer adds for a construct has the construct's span, so code it
    /// adds before or after the code it keeps does not start after the code before it.
    /// Statements the source wrote do, so only those are reported.
    /// </remarks>
    private bool ReportIfUnreachable(SyntaxNode? syntax, TextSpan? previous, bool mayReport)
    {
        if (!mayReport || _state.IsReachable || !IsCode(syntax))
            return mayReport;

        // Past an abandoned statement or an unmatched 'when', whether the code runs is unknown.
        if (!_state.IsUnknown && syntax?.Span is { } current && previous is { } before && current.Start >= before.End)
            Report(DiagnosticDescriptors.Binder.UnreachableCode, current);
        return false;
    }

    /// <summary>
    /// Whether <paramref name="syntax"/> is code, and not text that the parser skipped and that cannot
    /// start a statement.
    /// </summary>
    private static bool IsCode(SyntaxNode? syntax)
        => (syntax is ExpressionStatement statement ? statement.Expression : syntax) is not ErrorExpression { StartsStatement: false };

    /// <inheritdoc/>
    protected internal override void VisitBlockStatement(BoundBlockStatement node)
        => VisitSequence(node.Statements, value: null);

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

        _state.Declare(node.Variable, assigned: false);
        _tracked.Add(node.Variable);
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
        if (node is { Field: BackingFieldSymbol { Property: var property }, Receiver: BoundSelfExpression })
        {
            Visit(node.Value);
            Assign(property, node.Syntax is AssignmentStatement assignment ? NameOf(assignment).Span : node.Syntax.Span);
            return;
        }

        // The field of an unassigned struct does not assign the struct, so its variable is read. The other
        // fields of 'self' are inherited ones, which the base constructor has left assigned.
        if (node.Receiver is not BoundSelfExpression)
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
            Visit(loop.Condition);
            return VisitLoopBody(loop.Target, loop.Body);
        });

        _state = head;
        _breaks[loop.Target] = [];
        Visit(loop.Condition);

        // `while true` only ends through a break.
        var conditionFalse = IsConstant(loop.Condition, true) ? State.Unreachable() : _state.Clone();
        VisitLoopBody(loop.Target, loop.Body);
        _state = JoinBreaks(loop.Target, conditionFalse);
    }

    /// <inheritdoc/>
    protected internal override void VisitDoWhileStatement(BoundDoWhileStatement loop)
    {
        var head = FindLoopHead(loop.Target, state =>
        {
            _state = state;
            _state = VisitLoopBody(loop.Target, loop.Body);
            Visit(loop.Condition);
            return IsConstant(loop.Condition, false) ? State.Unreachable() : _state;
        });

        _state = head;
        _breaks[loop.Target] = [];
        _state = VisitLoopBody(loop.Target, loop.Body);
        Visit(loop.Condition);

        var conditionFalse = IsConstant(loop.Condition, true) ? State.Unreachable() : _state;
        _state = JoinBreaks(loop.Target, conditionFalse);
    }

    /// <summary>
    /// Records whether the end of a function that returns a value, which the lowerer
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

        _state = State.Unreachable();
    }

    private static void Record(Dictionary<LoopTarget, List<State>> jumps, LoopTarget target, State state)
    {
        if (!jumps.TryGetValue(target, out var states))
            jumps[target] = states = [];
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

    /// <inheritdoc/>
    protected internal override void VisitFieldExpression(BoundFieldExpression node)
    {
        if (node is { Field: BackingFieldSymbol { Property: var property }, Receiver: BoundSelfExpression })
            Read(property, NameOf(node.Syntax).Span);
        else if (node.Receiver is not BoundSelfExpression)
            VisitOptional(node.Receiver);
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
    protected internal override void VisitCallExpression(BoundCallExpression node)
    {
        // What a member of 'self' needs is checked when the call runs, after the arguments.
        if (node.Receiver is not BoundSelfExpression)
            VisitOptional(node.Receiver);

        // Of a local passed to a `ref` or `out` parameter, an argument takes only the address. The
        // call itself, which runs after every argument, reads the first kind and overwrites the
        // second (rule 4.19.2). Of a field or an element, what holds it is read in its turn.
        List<(BoundVariableExpression Local, bool IsRead)>? references = null;
        for (var i = 0; i < node.Arguments.Count; i++)
        {
            if (node.ParameterOf(i) is { TakesVariable: true } parameter && node.Arguments[i] is BoundVariableExpression local)
                (references ??= []).Add((local, parameter.IsRef));
            else
                Visit(node.Arguments[i]);
        }

        foreach (var (local, _) in references?.Where(static reference => reference.IsRead) ?? [])
            Read(local.Variable, local.Syntax.Span);
        foreach (var (local, _) in references?.Where(static reference => !reference.IsRead) ?? [])
            Assign(local.Variable, local.Syntax.Span);

        if (node.IsDelegation)
            AssignEveryProperty();
        else if (node.Receiver is BoundSelfExpression self && !node.InitializesReceiver)
        {
            var isFirstAssignment = !ReadsInheritedProperty(node, self.Type) && CallMemberOfObject(node);
            if (!isFirstAssignment)
                WarnIfOverridable(node);
        }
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
            => property.HasBackingField && property.DeclaringType == call.Receiver?.Type && !_tracked.Contains(property);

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
                && _tracked.Contains(property)
                && !(_state.Assigned.Contains(property) && _state.MaybeAssigned.Contains(property));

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
        => Visit(node.Operand);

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
        => VisitSequence(node.Statements, node.Value);

    /// <inheritdoc/>
    protected internal override void VisitReturnExpression(BoundReturnExpression node)
    {
        VisitOptional(node.Value);
        if (_constructor is not null)
            CheckEveryPropertyIsAssigned(end: node.Syntax);
        _state = State.Unreachable();
    }

    /// <inheritdoc/>
    protected internal override void VisitBreakExpression(BoundBreakExpression node)
        => Jump(_breaks, node.Target);

    /// <inheritdoc/>
    protected internal override void VisitContinueExpression(BoundContinueExpression node)
        => Jump(_continues, node.Target);

    /// <summary>
    /// Ends the path at a statement the parser abandoned, with an unknown outcome. The
    /// outcome may be a <c>break</c> out of any enclosing loop, so each loop's exit gets
    /// the unknown outcome too. Two other paths end the same way, but cannot leave a loop: the one at
    /// an unknown condition, and the one where a <c>when</c> over a value of an unknown type matches
    /// no entry. A missing <c>else</c> may have assigned anything. Any other error leaves the path as it is, except
    /// for what the conditionals in the rejected code do.
    /// </summary>
    protected internal override void VisitErrorExpression(BoundErrorExpression node)
    {
        // Where it is not known whether the code is reached, a jump in it may still leave a loop.
        if (node.Kind == BoundErrorKind.Rejected)
        {
            if (node.Syntax is { } syntax)
                VisitRejected(syntax, node.Conditionals);
            return;
        }

        if (!_state.IsReachable)
            return;

        if (node.Kind == BoundErrorKind.MissingElse)
        {
            _state.Assigned.UnionWith(_tracked);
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
    /// Follows <paramref name="syntax"/>, code that did not bind: the branches of its <paramref name="conditionals"/>, and
    /// the operators that may not run their right operand. Every local and every property of <c>self</c> that is an
    /// argument outside the conditionals counts as assigned from there on: a call might have
    /// assigned it if it is marked with <c>&amp;</c> or lacks the mark, or else would itself have been
    /// reported for reading it. Only the name in <c>a</c> is known, so everything of that name counts,
    /// also what a local hides. In <c>self.a</c> it can only be a property.
    /// </summary>
    private void VisitRejected(SyntaxNode syntax, IReadOnlyDictionary<SyntaxNode, BoundExpression> conditionals)
    {
        if (conditionals.TryGetValue(syntax, out var conditional))
        {
            Visit(conditional);
            return;
        }

        if (syntax is BinaryExpression { Operator.Kind: BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.NullCoalescing } binary)
        {
            VisitRejected(binary.Left, conditionals);
            var skipped = _state.Clone();
            VisitRejected(binary.Right, conditionals);
            _state = State.Join(skipped, _state);
            return;
        }

        // What a safe call evaluates only if its receiver is not null may not be evaluated. Where an error leaves open whether
        // that may be null, it is not known whether a jump out of it is taken.
        if (PartsOfSafeCall(syntax) is var (receiver, skippable))
        {
            VisitRejected(receiver, conditionals);
            var skipped = _state.Clone();
            foreach (var part in skippable)
                VisitRejected(part, conditionals);
            if (conditionals.ContainsKey(receiver))
                _state = State.Join(skipped, _state);
            else if (skipped.IsReachable && !_state.IsReachable)
                _state = State.Unknown();
            return;
        }

        if (syntax is Argument { Expression: IdentifierExpression { Name: var name } })
            _state.Assigned.UnionWith(_tracked.Where(value => value.Name == name));
        else if (syntax is Argument { Expression: MemberAccessExpression { Name: var member, Target: var target } } && IsSelf(target))
            _state.Assigned.UnionWith(_properties.Where(property => property.Name == member));

        foreach (var child in syntax.Children)
            VisitRejected(child, conditionals);
    }

    /// <summary>
    /// Gets the receiver of <paramref name="syntax"/>, if it is a safe call that has arguments or an assignment to a safe call,
    /// and what is evaluated only if that is not null: the arguments, and then the value to assign. Any other assignment to a
    /// member or element counts too, because it may have been rejected for lacking the <c>?</c>.
    /// </summary>
    private static (Expression Target, IEnumerable<SyntaxNode> Skippable)? PartsOfSafeCall(SyntaxNode syntax) => syntax switch
    {
        CallExpression { Callee: MemberAccessExpression { IsSafeNavigation: true, Target: var target }, Arguments: var arguments } => (target, arguments),
        IndexExpression { IsSafeNavigation: true, Target: var target, Arguments: var arguments } => (target, arguments),
        AssignmentStatement { Target: MemberAccessExpression { IsSafeNavigation: true, Target: var target }, Value: var value } => (target, [value]),
        AssignmentStatement { Target: IndexExpression { IsSafeNavigation: true, Target: var target, Arguments: var arguments }, Value: var value } => (target, [.. arguments, value]),
        AssignmentStatement { Target: (MemberAccessExpression or IndexExpression) and var target, Value: var value } => (target, [value]),
        _ => null,
    };

    private static bool IsSelf(Expression expression)
        => expression is SelfExpression || expression is ParenthesizedExpression parenthesized && IsSelf(parenthesized.Expression);

    /// <inheritdoc/>
    protected internal override void VisitBinaryExpression(BoundBinaryExpression binary)
    {
        Visit(binary.Left);

        // The right operand of && and || only runs on some paths.
        if (binary.Operator.Kind is not (BoundBinaryOperatorKind.LogicalAnd or BoundBinaryOperatorKind.LogicalOr))
        {
            Visit(binary.Right);
            return;
        }

        var skipped = _state.Clone();
        Visit(binary.Right);
        _state = State.Join(skipped, _state);
    }

    /// <inheritdoc/>
    protected internal override void VisitIfExpression(BoundIfExpression ifExpression)
    {
        Visit(ifExpression.Condition);
        var conditionFalse = _state.Clone();

        Visit(ifExpression.Then);
        var afterThen = _state;

        _state = conditionFalse;
        VisitOptional(ifExpression.Else);

        _state = State.Join(afterThen, _state);
    }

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
        // top-level declaration, is not tracked, and neither is a property of an object that exists.
        if (!_state.IsReachable || !_tracked.Contains(value) || _state.Assigned.Contains(value))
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
        _state.Assigned.Add(value);
    }

    /// <summary>
    /// Records that <paramref name="value"/>, a local, or a property of the object that the code
    /// creates, is assigned, and checks that a <c>let</c> is not assigned again.
    /// </summary>
    private void Assign(ValueSymbol value, TextSpan span)
    {
        var isMutable = value is VariableSymbol { IsMutable: true } or PropertySymbol { IsMutable: true };
        if (_state.IsReachable && !isMutable && (_state.MaybeAssigned.Contains(value) || _initialized.Contains(value)))
            Report(DiagnosticDescriptors.Binder.LetAlreadyAssigned, span, value.Name);

        _state.Assigned.Add(value);
        _state.MaybeAssigned.Add(value);
    }

    /// <summary>
    /// Records that <c>self(...)</c> has run, which leaves every property assigned (rule 4.6.3).
    /// </summary>
    private void AssignEveryProperty()
    {
        _state.Assigned.UnionWith(_properties);
        _state.MaybeAssigned.UnionWith(_properties);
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
        => property.CanBeMarkedAbstract && !_state.MaybeAssigned.Contains(property) ? ", or be marked 'abstract'" : "";

    private IEnumerable<PropertySymbol> UnassignedProperties()
        => _state.IsReachable ? _properties.Where(property => !_state.Assigned.Contains(property)) : [];

    /// <summary>
    /// Gets the member of <c>self</c>, or the <c>self</c>, that <paramref name="syntax"/> uses, and
    /// where it is named.
    /// </summary>
    private static (string Name, TextSpan Span) NameOf(SyntaxNode syntax) => syntax switch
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
    /// What is known at one point of the body: whether it can be reached, and which
    /// locals and properties are assigned on every path to it (<see cref="Assigned"/>) or on at
    /// least one (<see cref="MaybeAssigned"/>). A point no path reaches may be past
    /// code with an unknown outcome (<see cref="IsUnknown"/>).
    /// </summary>
    private sealed class State(bool isReachable, HashSet<ValueSymbol> assigned, HashSet<ValueSymbol> maybeAssigned, bool isUnknown = false)
    {
        public bool IsReachable { get; } = isReachable;

        public HashSet<ValueSymbol> Assigned { get; } = assigned;

        public HashSet<ValueSymbol> MaybeAssigned { get; } = maybeAssigned;

        /// <summary>
        /// Gets whether no path reaches this point because a path ended at code whose
        /// outcome is unknown (see <see cref="VisitErrorExpression"/>), so the code here is not reported unreachable.
        /// </summary>
        public bool IsUnknown { get; } = isUnknown;

        public static State Start() => new(true, [], []);

        /// <summary>
        /// The state after a jump. It joins as the identity: no path arrives from it.
        /// </summary>
        public static State Unreachable() => new(false, [], []);

        /// <summary>
        /// The state after code whose outcome is unknown. It joins as the identity, like the state
        /// after a jump, but the code after it is not reported unreachable.
        /// </summary>
        public static State Unknown() => new(false, [], [], isUnknown: true);

        public State Clone() => new(IsReachable, new(Assigned), new(MaybeAssigned), IsUnknown);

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

            var assigned = new HashSet<ValueSymbol>(a.Assigned);
            assigned.IntersectWith(b.Assigned);
            var maybeAssigned = new HashSet<ValueSymbol>(a.MaybeAssigned);
            maybeAssigned.UnionWith(b.MaybeAssigned);
            return new State(true, assigned, maybeAssigned);
        }

        /// <summary>
        /// Starts tracking a local at its declaration, or a property. A declaration inside a loop
        /// runs again on each iteration, so any earlier assignment is forgotten.
        /// </summary>
        public void Declare(ValueSymbol variable, bool assigned)
        {
            if (assigned)
            {
                Assigned.Add(variable);
                MaybeAssigned.Add(variable);
            }
            else
            {
                Assigned.Remove(variable);
                MaybeAssigned.Remove(variable);
            }
        }

        public bool IsSameAs(State other)
            => IsReachable == other.IsReachable && IsUnknown == other.IsUnknown
                && Assigned.SetEquals(other.Assigned) && MaybeAssigned.SetEquals(other.MaybeAssigned);
    }
}

using System.Diagnostics;
using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lowering;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Analysis;

/// <summary>
/// Follows every path through a lowered function body to find out which code is
/// reachable and which locals are assigned at each point. It reports:
/// <list type="bullet">
/// <item>reading a local that is not assigned on every path to the read (rules 6.3, 6.7);</item>
/// <item>assigning a <c>let</c> that may already have been assigned (rule 6.2);</item>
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
/// and then once more to report.
/// </para>
/// </remarks>
internal sealed class FlowAnalysis : LoweredTreeVisitor
{
    private readonly DiagnosticBag _diagnostics;
    private State _state = State.Start();

    // Whether the point the lowerer marked unreachable can be reached.
    private bool _reachesUnreachable;

    // Whether the code walked holds a statement the parser abandoned.
    private bool _hasAbandonedStatement;

    // The locals declared in the code walked so far.
    private readonly HashSet<VariableSymbol> _declared = [];

    // Off while a loop body is walked to find the state at the loop's head.
    private bool _reporting = true;

    // The states at the jumps to each loop's exit and to its continue point.
    private readonly Dictionary<LoopTarget, List<State>> _breaks = new();
    private readonly Dictionary<LoopTarget, List<State>> _continues = new();

    private FlowAnalysis(DiagnosticBag diagnostics)
    {
        _diagnostics = diagnostics;
    }

    /// <summary>
    /// Analyzes the parameter defaults and the body of every function of
    /// <paramref name="program"/>, and returns what it reports. The program may have
    /// bound with errors: its flow diagnostics are reported with the binder's. What a
    /// statement the parser abandoned would have assigned or returned is unknown, so
    /// after one every local declared so far counts as assigned, and its function is
    /// not reported for a missing return.
    /// </summary>
    public static DiagnosticBag Analyze(LoweredProgram program)
    {
        var diagnostics = new DiagnosticBag();
        foreach (var function in program.Functions)
        {
            foreach (var value in function.Defaults)
            {
                if (value is not null)
                    new FlowAnalysis(diagnostics).Visit(value);
            }

            var body = new FlowAnalysis(diagnostics);
            body.Visit(function.Body);

            // A function that returns a value must not be able to fall off its end.
            var symbol = function.Symbol;
            var returnType = symbol.ReturnType;
            if (body.IsEndReachable && !body._hasAbandonedStatement && returnType != TypeSymbol.Unit && returnType != TypeSymbol.Error)
            {
                var declaration = symbol.Declaration
                    ?? throw new UnreachableException($"Function '{symbol.Name}' has no declaration.");
                diagnostics.Report(DiagnosticDescriptors.Binder.MissingReturnValue, declaration.Name.Span, symbol.Name, returnType.Name);
            }
        }

        return diagnostics;
    }

    /// <summary>
    /// Whether the end of the lowered body walked is reachable: the end of the block, or
    /// the <see cref="BoundUnreachableStatement"/> that the lowerer ends a function that
    /// returns a value with. The <c>return</c> that the lowerer ends a <c>Unit</c>
    /// function with makes the end of its body unreachable.
    /// </summary>
    private bool IsEndReachable => _reachesUnreachable || _state.IsReachable;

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
            mayReport = ReportIfUnreachable(statement.Syntax?.Span, previous, mayReport);
            Visit(statement);
            previous = statement.Syntax?.Span ?? previous;
        }

        if (value is not null)
        {
            ReportIfUnreachable(value.Syntax?.Span, previous, mayReport);
            Visit(value);
        }
    }

    /// <summary>
    /// Reports the code at <paramref name="span"/> if it is the first of its block that
    /// can't be reached, and returns whether a later one may still be reported.
    /// </summary>
    /// <remarks>
    /// Code that the lowerer adds for a construct has the construct's span, so code it
    /// adds before or after the code it keeps does not start after the code before it.
    /// Statements the source wrote do, so only those are reported.
    /// </remarks>
    private bool ReportIfUnreachable(TextSpan? span, TextSpan? previous, bool mayReport)
    {
        if (!mayReport || _state.IsReachable)
            return mayReport;

        if (span is { } current && previous is { } before && current.Start >= before.End)
            Report(DiagnosticDescriptors.Binder.UnreachableCode, current);
        return false;
    }

    /// <inheritdoc/>
    protected internal override void VisitBlockStatement(BoundBlockStatement node)
        => VisitSequence(node.Statements, value: null);

    /// <inheritdoc/>
    protected internal override void VisitExpressionStatement(BoundExpressionStatement node)
        => Visit(node.Expression);

    /// <inheritdoc/>
    protected internal override void VisitVariableDeclaration(BoundVariableDeclaration node)
    {
        VisitOptional(node.Initializer);
        _state.Declare(node.Variable, assigned: node.Initializer is not null);
        _declared.Add(node.Variable);
    }

    /// <inheritdoc/>
    protected internal override void VisitAssignmentStatement(BoundAssignmentStatement node)
    {
        Visit(node.Value);
        Assign(node.Variable, node.Syntax is AssignmentStatement a ? a.Target.Span : node.Syntax.Span);
    }

    /// <inheritdoc/>
    protected internal override void VisitWhileStatement(BoundWhileStatement loop)
    {
        var head = FindLoopHead(state =>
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
        var head = FindLoopHead(state =>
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
        Visit(body);
        return _continues[target].Aggregate(_state, State.Join);
    }

    /// <summary>
    /// The state after a loop: where the normal exit and every <c>break</c> meet.
    /// </summary>
    private State JoinBreaks(LoopTarget target, State normalExit)
        => _breaks[target].Aggregate(normalExit, State.Join);

    /// <summary>
    /// Records the state at a jump to <paramref name="target"/>; code after the jump
    /// is unreachable.
    /// </summary>
    private void Jump(Dictionary<LoopTarget, List<State>> jumps, LoopTarget target)
    {
        if (_state.IsReachable)
        {
            if (!jumps.TryGetValue(target, out var states))
                jumps[target] = states = [];
            states.Add(_state);
        }

        _state = State.Unreachable();
    }

    /// <summary>
    /// Finds the state at the head of a loop: the join of the state on entry and the
    /// states on every path back to the head. <paramref name="iterate"/> walks one
    /// iteration from a head state and returns the state it branches back with.
    /// Nothing is reported while iterating.
    /// </summary>
    private State FindLoopHead(Func<State, State> iterate)
    {
        var entry = _state;
        var head = entry.Clone();
        var wasReporting = _reporting;
        _reporting = false;

        while (true)
        {
            var next = State.Join(entry, iterate(head.Clone()));
            if (next.IsSameAs(head))
                break;
            head = next;
        }

        _reporting = wasReporting;
        return head;
    }

    private static bool IsConstant(BoundExpression condition, bool value)
        => condition is BoundLiteralExpression { Value.Type: SpecialType.Bool } literal && literal.Value.BooleanValue == value;

    // ---- Expressions ----

    /// <inheritdoc/>
    protected internal override void VisitLiteralExpression(BoundLiteralExpression node) { }

    /// <inheritdoc/>
    protected internal override void VisitVariableExpression(BoundVariableExpression node)
        => Read(node.Variable, node.Syntax.Span);

    /// <inheritdoc/>
    protected internal override void VisitParameterExpression(BoundParameterExpression node) { }

    /// <inheritdoc/>
    protected internal override void VisitCallExpression(BoundCallExpression node)
    {
        foreach (var argument in node.Arguments)
            Visit(argument);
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
    protected internal override void VisitConvertToStringExpression(BoundConvertToStringExpression node)
        => Visit(node.Operand);

    /// <inheritdoc/>
    protected internal override void VisitBlockExpression(BoundBlockExpression node)
        => VisitSequence(node.Statements, node.Value);

    /// <inheritdoc/>
    protected internal override void VisitReturnExpression(BoundReturnExpression node)
    {
        VisitOptional(node.Value);
        _state = State.Unreachable();
    }

    /// <inheritdoc/>
    protected internal override void VisitBreakExpression(BoundBreakExpression node)
        => Jump(_breaks, node.Target);

    /// <inheritdoc/>
    protected internal override void VisitContinueExpression(BoundContinueExpression node)
        => Jump(_continues, node.Target);

    /// <summary>
    /// Records a statement the parser abandoned, after which every local declared so far
    /// counts as assigned: the statement may have assigned it. It does not count as
    /// possibly assigned, so a later assignment of a <c>let</c> is not reported either.
    /// Any other error was reported by the binder and leaves the flow as it is.
    /// </summary>
    protected internal override void VisitErrorExpression(BoundErrorExpression node)
    {
        if (!node.IsAbandonedStatement)
            return;

        _hasAbandonedStatement = true;
        if (_state.IsReachable)
            _state.Assigned.UnionWith(_declared);
    }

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

    // ---- Variables ----

    private void Read(VariableSymbol variable, TextSpan span)
    {
        if (!_state.IsReachable || _state.Assigned.Contains(variable))
            return;

        Report(DiagnosticDescriptors.Binder.UnassignedVariable, span, variable.Name);

        // Report each variable once per path.
        _state.Assigned.Add(variable);
    }

    private void Assign(VariableSymbol variable, TextSpan span)
    {
        if (_state.IsReachable && !variable.IsMutable && _state.MaybeAssigned.Contains(variable))
            Report(DiagnosticDescriptors.Binder.LetAlreadyAssigned, span, variable.Name);

        _state.Assigned.Add(variable);
        _state.MaybeAssigned.Add(variable);
    }

    private void Report(DiagnosticDescriptor descriptor, TextSpan span, params ReadOnlySpan<object> arguments)
    {
        if (_reporting)
            _diagnostics.Report(descriptor, span, arguments);
    }

    /// <summary>
    /// What is known at one point of the body: whether it can be reached, and which
    /// locals are assigned on every path to it (<see cref="Assigned"/>) or on at
    /// least one (<see cref="MaybeAssigned"/>).
    /// </summary>
    private sealed class State(bool isReachable, HashSet<VariableSymbol> assigned, HashSet<VariableSymbol> maybeAssigned)
    {
        public bool IsReachable { get; } = isReachable;

        public HashSet<VariableSymbol> Assigned { get; } = assigned;

        public HashSet<VariableSymbol> MaybeAssigned { get; } = maybeAssigned;

        public static State Start() => new(true, [], []);

        /// <summary>
        /// The state after a jump. It joins as the identity: no path arrives from it.
        /// </summary>
        public static State Unreachable() => new(false, [], []);

        public State Clone() => new(IsReachable, new(Assigned), new(MaybeAssigned));

        /// <summary>
        /// The state where the paths of <paramref name="a"/> and <paramref name="b"/> meet.
        /// </summary>
        public static State Join(State a, State b)
        {
            if (!a.IsReachable)
                return b.Clone();
            if (!b.IsReachable)
                return a.Clone();

            var assigned = new HashSet<VariableSymbol>(a.Assigned);
            assigned.IntersectWith(b.Assigned);
            var maybeAssigned = new HashSet<VariableSymbol>(a.MaybeAssigned);
            maybeAssigned.UnionWith(b.MaybeAssigned);
            return new State(true, assigned, maybeAssigned);
        }

        /// <summary>
        /// Starts tracking a local at its declaration. A declaration inside a loop
        /// runs again on each iteration, so any earlier assignment is forgotten.
        /// </summary>
        public void Declare(VariableSymbol variable, bool assigned)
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
            => IsReachable == other.IsReachable && Assigned.SetEquals(other.Assigned) && MaybeAssigned.SetEquals(other.MaybeAssigned);
    }
}

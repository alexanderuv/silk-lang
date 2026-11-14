using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// Follows every path through a bound function body to find out which code is
/// reachable and which locals are assigned at each point. It reports:
/// <list type="bullet">
/// <item>reading a local that is not assigned on every path to the read (rules 6.3, 6.7);</item>
/// <item>assigning a <c>let</c> that may already have been assigned (rule 6.2);</item>
/// <item>unreachable statements, as a warning (rule 6.28).</item>
/// </list>
/// It also tells the binder whether the end of the body is reachable, which decides
/// whether a non-<c>Unit</c> function is missing a return.
/// </summary>
/// <remarks>
/// The analysis walks the structured bound tree with an abstract <see cref="State"/>.
/// Branches split the state and join it again afterwards. A loop can be left through
/// its condition or a <c>break</c>, and its head is reached from its entry, the end of
/// its body, or a <c>continue</c>; it is walked repeatedly, without reporting, until
/// the state at its head stops changing, and then once more to report. Nodes that
/// neither read, assign nor jump are walked by <see cref="BoundTreeWalker"/>.
/// </remarks>
internal sealed class FlowAnalysis : BoundTreeWalker
{
    private readonly DiagnosticBag _diagnostics;
    private State _state = State.Start();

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
    /// Analyzes <paramref name="body"/>, reporting into <paramref name="diagnostics"/>,
    /// and returns whether its end is reachable.
    /// </summary>
    public static bool Analyze(BoundBlockStatement body, DiagnosticBag diagnostics)
    {
        var analysis = new FlowAnalysis(diagnostics);
        analysis.Visit(body);
        return analysis._state.IsReachable;
    }

    // ---- Statements ----

    /// <summary>
    /// Visits a block's statements and, for a block expression, its trailing value.
    /// The first statement that can't be reached in a block that could be entered is
    /// reported once.
    /// </summary>
    private void VisitSequence(IReadOnlyList<BoundStatement> statements, BoundExpression? value)
    {
        var mayReport = _state.IsReachable;
        foreach (var statement in statements)
        {
            mayReport = ReportIfUnreachable(statement.Syntax?.Span, mayReport);
            Visit(statement);
        }

        if (value is not null)
        {
            ReportIfUnreachable(value.Syntax?.Span, mayReport);
            Visit(value);
        }
    }

    private bool ReportIfUnreachable(TextSpan? span, bool mayReport)
    {
        if (!mayReport || _state.IsReachable || span is null)
            return mayReport;

        Report(DiagnosticDescriptors.Binder.UnreachableCode, span.Value);
        return false;
    }

    protected internal override object? VisitBlockStatement(BoundBlockStatement node)
    {
        VisitSequence(node.Statements, value: null);
        return null;
    }

    protected internal override object? VisitVariableDeclaration(BoundVariableDeclaration node)
    {
        base.VisitVariableDeclaration(node);
        _state.Declare(node.Variable, assigned: node.Initializer is not null);
        return null;
    }

    protected internal override object? VisitAssignmentStatement(BoundAssignmentStatement node)
    {
        base.VisitAssignmentStatement(node);
        Assign(node.Variable, node.Syntax is AssignmentExpression a ? a.Target.Span : node.Syntax.Span);
        return null;
    }

    protected internal override object? VisitWhileStatement(BoundWhileStatement loop)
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
        return null;
    }

    protected internal override object? VisitDoWhileStatement(BoundDoWhileStatement loop)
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
        return null;
    }

    protected internal override object? VisitForRangeStatement(BoundForRangeStatement loop)
    {
        Visit(loop.Lower);
        Visit(loop.Upper);

        var head = FindLoopHead(state =>
        {
            _state = state;
            _state.Declare(loop.Variable, assigned: true);
            return VisitLoopBody(loop.Target, loop.Body);
        });

        _state = head.Clone();
        _breaks[loop.Target] = [];
        _state.Declare(loop.Variable, assigned: true);
        VisitLoopBody(loop.Target, loop.Body);

        // The range may be empty, so the body may not run at all.
        _state = JoinBreaks(loop.Target, head);
        return null;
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
        => condition is BoundLiteralExpression { Value: bool b } && b == value;

    // ---- Expressions ----

    protected internal override object? VisitVariableExpression(BoundVariableExpression node)
    {
        Read(node.Variable, node.Syntax.Span);
        return null;
    }

    protected internal override object? VisitIncrementExpression(BoundIncrementExpression node)
    {
        Read(node.Variable, node.Syntax.Span);
        return null;
    }

    protected internal override object? VisitBlockExpression(BoundBlockExpression node)
    {
        VisitSequence(node.Statements, node.Value);
        return null;
    }

    protected internal override object? VisitReturnExpression(BoundReturnExpression node)
    {
        base.VisitReturnExpression(node);
        _state = State.Unreachable();
        return null;
    }

    protected internal override object? VisitBreakExpression(BoundBreakExpression node)
    {
        Jump(_breaks, node.Target);
        return null;
    }

    protected internal override object? VisitContinueExpression(BoundContinueExpression node)
    {
        Jump(_continues, node.Target);
        return null;
    }

    protected internal override object? VisitBinaryExpression(BoundBinaryExpression binary)
    {
        // The right operand of && and || only runs on some paths.
        if (binary.Operator.Kind is not (BoundBinaryOperatorKind.LogicalAnd or BoundBinaryOperatorKind.LogicalOr))
            return base.VisitBinaryExpression(binary);

        Visit(binary.Left);
        var skipped = _state.Clone();
        Visit(binary.Right);
        _state = State.Join(skipped, _state);
        return null;
    }

    protected internal override object? VisitIfExpression(BoundIfExpression ifExpression)
    {
        Visit(ifExpression.Condition);
        var conditionFalse = _state.Clone();

        Visit(ifExpression.Then);
        var afterThen = _state;

        _state = conditionFalse;
        if (ifExpression.Else is not null)
            Visit(ifExpression.Else);

        _state = State.Join(afterThen, _state);
        return null;
    }

    /// <summary>
    /// Visits a <c>when</c> as the chain of <c>if</c>s it runs as. The subject is stored
    /// first. Then each entry's conditions are tested in turn, its body runs from the
    /// state after them, and the next entry is tried from that same state. The last
    /// entry of an exhaustive <c>when</c> is its <c>else</c>, whose conditions are not tested.
    /// </summary>
    protected internal override object? VisitWhenExpression(BoundWhenExpression node)
    {
        var tested = node.IsExhaustive ? node.Entries.Count - 1 : node.Entries.Count;
        var elseBody = node.IsExhaustive ? node.Entries[^1].Body : node.Else;

        if (node.Subject is { } subject)
        {
            var subjectVariable = node.SubjectVariable ?? throw new UnreachableException("A subject has a local.");
            var mayReport = _state.IsReachable;
            Visit(subject);
            _state.Declare(subjectVariable, assigned: true);

            // Nothing after a subject that never completes runs.
            var rest = tested > 0 ? node.Entries[0].Syntax : elseBody is null ? node.Syntax : elseBody.Syntax;
            ReportIfUnreachable(rest?.Span, mayReport);
        }

        var afterBodies = State.Unreachable();
        for (var i = 0; i < tested; i++)
        {
            VisitAlternatives(node.Entries[i].Conditions);
            var noMatch = _state.Clone();
            Visit(node.Entries[i].Body);
            afterBodies = State.Join(afterBodies, _state);
            _state = noMatch;
        }

        if (elseBody is not null)
            Visit(elseBody);

        _state = State.Join(afterBodies, _state);
        return null;
    }

    /// <summary>
    /// Visits conditions tested in order until one holds, like the operands of <c>||</c>:
    /// each one after the first only runs on some paths.
    /// </summary>
    private void VisitAlternatives(IReadOnlyList<BoundExpression> conditions)
    {
        Visit(conditions[0]);
        foreach (var condition in conditions.Skip(1))
        {
            var skipped = _state.Clone();
            Visit(condition);
            _state = State.Join(skipped, _state);
        }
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

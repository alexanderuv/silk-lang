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
/// the state at its head stops changing, and then once more to report.
/// </remarks>
internal sealed class FlowAnalysis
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
        analysis.VisitSequence(body.Statements, value: null);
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
            VisitStatement(statement);
        }

        if (value != null)
        {
            ReportIfUnreachable(value.Syntax?.Span, mayReport);
            VisitExpression(value);
        }
    }

    private bool ReportIfUnreachable(TextSpan? span, bool mayReport)
    {
        if (!mayReport || _state.IsReachable || span is null)
            return mayReport;

        Report(DiagnosticDescriptors.Binder.UnreachableCode, span.Value);
        return false;
    }

    private void VisitStatement(BoundStatement statement)
    {
        switch (statement)
        {
            case BoundExpressionStatement s:
                VisitExpression(s.Expression);
                break;
            case BoundVariableDeclaration s:
                if (s.Initializer != null)
                    VisitExpression(s.Initializer);
                _state.Declare(s.Variable, assigned: s.Initializer != null);
                break;
            case BoundAssignmentStatement s:
                VisitExpression(s.Value);
                Assign(s.Variable, s.Syntax is AssignmentExpression a ? a.Target.Span : s.Syntax!.Span);
                break;
            case BoundBlockStatement s:
                VisitSequence(s.Statements, value: null);
                break;
            case BoundWhileStatement s:
                VisitWhile(s);
                break;
            case BoundDoWhileStatement s:
                VisitDoWhile(s);
                break;
            case BoundForRangeStatement s:
                VisitFor(s);
                break;
            default:
                throw new InvalidOperationException($"Unknown bound statement '{statement.GetType().Name}'.");
        }
    }

    private void VisitWhile(BoundWhileStatement loop)
    {
        var head = FindLoopHead(state =>
        {
            _state = state;
            VisitExpression(loop.Condition);
            return VisitLoopBody(loop.Target, loop.Body);
        });

        _state = head;
        _breaks[loop.Target] = new List<State>();
        VisitExpression(loop.Condition);

        // `while true` only ends through a break.
        var conditionFalse = IsConstant(loop.Condition, true) ? State.Unreachable() : _state.Clone();
        VisitLoopBody(loop.Target, loop.Body);
        _state = JoinBreaks(loop.Target, conditionFalse);
    }

    private void VisitDoWhile(BoundDoWhileStatement loop)
    {
        var head = FindLoopHead(state =>
        {
            _state = state;
            _state = VisitLoopBody(loop.Target, loop.Body);
            VisitExpression(loop.Condition);
            return IsConstant(loop.Condition, false) ? State.Unreachable() : _state;
        });

        _state = head;
        _breaks[loop.Target] = new List<State>();
        _state = VisitLoopBody(loop.Target, loop.Body);
        VisitExpression(loop.Condition);

        var conditionFalse = IsConstant(loop.Condition, true) ? State.Unreachable() : _state;
        _state = JoinBreaks(loop.Target, conditionFalse);
    }

    private void VisitFor(BoundForRangeStatement loop)
    {
        VisitExpression(loop.Lower);
        VisitExpression(loop.Upper);

        var head = FindLoopHead(state =>
        {
            _state = state;
            _state.Declare(loop.Variable, assigned: true);
            return VisitLoopBody(loop.Target, loop.Body);
        });

        _state = head.Clone();
        _breaks[loop.Target] = new List<State>();
        _state.Declare(loop.Variable, assigned: true);
        VisitLoopBody(loop.Target, loop.Body);

        // The range may be empty, so the body may not run at all.
        _state = JoinBreaks(loop.Target, head);
    }

    /// <summary>
    /// Visits a loop body and returns the state at the loop's continue point, where
    /// the end of the body and every <c>continue</c> meet.
    /// </summary>
    private State VisitLoopBody(LoopTarget target, BoundStatement body)
    {
        _continues[target] = new List<State>();
        VisitStatement(body);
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
                jumps[target] = states = new List<State>();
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

    private void VisitExpression(BoundExpression expression)
    {
        switch (expression)
        {
            case BoundLiteralExpression or BoundParameterExpression or BoundErrorExpression:
                break;
            case BoundVariableExpression e:
                Read(e.Variable, e.Syntax!.Span);
                break;
            case BoundIncrementExpression e:
                Read(e.Variable, e.Syntax!.Span);
                break;
            case BoundUnaryExpression e:
                VisitExpression(e.Operand);
                break;
            case BoundConversionExpression e:
                VisitExpression(e.Operand);
                break;
            case BoundBinaryExpression e:
                VisitBinary(e);
                break;
            case BoundCallExpression e:
                foreach (var argument in e.Arguments)
                    VisitExpression(argument);
                break;
            case BoundStringTemplateExpression e:
                foreach (var part in e.Parts)
                    VisitExpression(part);
                break;
            case BoundRangeTestExpression e:
                VisitExpression(e.Value);
                VisitExpression(e.Lower);
                VisitExpression(e.Upper);
                break;
            case BoundIfExpression e:
                VisitIf(e);
                break;
            case BoundBlockExpression e:
                VisitSequence(e.Statements, e.Value);
                break;
            case BoundReturnExpression e:
                if (e.Value != null)
                    VisitExpression(e.Value);
                _state = State.Unreachable();
                break;
            case BoundBreakExpression e:
                Jump(_breaks, e.Target);
                break;
            case BoundContinueExpression e:
                Jump(_continues, e.Target);
                break;
            default:
                throw new InvalidOperationException($"Unknown bound expression '{expression.GetType().Name}'.");
        }
    }

    private void VisitBinary(BoundBinaryExpression binary)
    {
        VisitExpression(binary.Left);

        // The right operand of && and || only runs on some paths.
        if (binary.Operator.Kind is BoundBinaryOperatorKind.LogicalAnd or BoundBinaryOperatorKind.LogicalOr)
        {
            var skipped = _state.Clone();
            VisitExpression(binary.Right);
            _state = State.Join(skipped, _state);
            return;
        }

        VisitExpression(binary.Right);
    }

    private void VisitIf(BoundIfExpression ifExpression)
    {
        VisitExpression(ifExpression.Condition);
        var conditionFalse = _state.Clone();

        VisitExpression(ifExpression.Then);
        var afterThen = _state;

        _state = conditionFalse;
        if (ifExpression.Else != null)
            VisitExpression(ifExpression.Else);

        _state = State.Join(afterThen, _state);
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

    private void Report(DiagnosticDescriptor descriptor, TextSpan span, params object[] arguments)
    {
        if (_reporting)
            _diagnostics.Report(descriptor, span, arguments);
    }

    /// <summary>
    /// What is known at one point of the body: whether it can be reached, and which
    /// locals are assigned on every path to it (<see cref="Assigned"/>) or on at
    /// least one (<see cref="MaybeAssigned"/>).
    /// </summary>
    private sealed class State
    {
        private State(bool isReachable, HashSet<VariableSymbol> assigned, HashSet<VariableSymbol> maybeAssigned)
        {
            IsReachable = isReachable;
            Assigned = assigned;
            MaybeAssigned = maybeAssigned;
        }

        public bool IsReachable { get; }

        public HashSet<VariableSymbol> Assigned { get; }

        public HashSet<VariableSymbol> MaybeAssigned { get; }

        public static State Start() => new(true, new(), new());

        /// <summary>
        /// The state after a jump. It joins as the identity: no path arrives from it.
        /// </summary>
        public static State Unreachable() => new(false, new(), new());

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

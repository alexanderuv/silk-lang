using System.Diagnostics;
using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lowering;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Analysis;

/// <summary>
/// Follows every path through a lowered function body to find out which code is
/// reachable and which locals are assigned at each point. It reports:
/// <list type="bullet">
/// <item>reading a local, or passing it to a <c>ref</c> parameter, where it is not assigned on every path (rules 6.3, 6.7);</item>
/// <item>assigning a <c>let</c>, or passing it to an <c>out</c> parameter, where it may already have been assigned (rule 6.2);</item>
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
/// have broken out of, is not reported unreachable.
/// </para>
/// </remarks>
internal sealed class FlowAnalysis : LoweredTreeVisitor
{
    private readonly DiagnosticBag _diagnostics;
    private State _state = State.Start();

    // Whether the point the lowerer marked unreachable can be reached.
    private bool _reachesUnreachable;

    // The locals declared in the code walked so far, the only variables tracked.
    private readonly HashSet<VariableSymbol> _locals = [];

    // Off while a loop body is walked to find the state at the loop's head.
    private bool _reporting = true;

    // The states at the jumps to each loop's exit and to its continue point.
    private readonly Dictionary<LoopTarget, List<State>> _breaks = new();
    private readonly Dictionary<LoopTarget, List<State>> _continues = new();

    // The state last found at the head of each loop.
    private readonly Dictionary<LoopTarget, State> _heads = new();

    // The loops whose bodies enclose the code being walked, innermost on top.
    private readonly Stack<LoopTarget> _enclosingLoops = new();

    private FlowAnalysis(DiagnosticBag diagnostics)
    {
        _diagnostics = diagnostics;
    }

    /// <summary>
    /// Analyzes the parameter defaults and the body of every constructor and function of
    /// <paramref name="program"/>, and returns what it reports.
    /// The program may have bound with errors: its flow diagnostics are reported with the binder's.
    /// </summary>
    public static DiagnosticBag Analyze(LoweredProgram program)
    {
        var diagnostics = new DiagnosticBag();
        foreach (var value in program.Constructors.Concat<BoundCallable>(program.Functions).SelectMany(static callable => callable.Defaults))
        {
            if (value is not null)
                new FlowAnalysis(diagnostics).Visit(value);
        }

        foreach (var constructor in program.Constructors)
            Analyze(constructor.Body, diagnostics);

        foreach (var function in program.Functions)
        {
            // A function that returns a value must not be able to fall off its end.
            var symbol = function.Symbol;
            var returnType = symbol.ReturnType;
            if (Analyze(function.Body, diagnostics) && returnType != TypeSymbol.Unit && returnType != TypeSymbol.Error)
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

        return diagnostics;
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
        var analysis = new FlowAnalysis(diagnostics);
        analysis.Visit(body);
        return analysis._reachesUnreachable || analysis._state.IsReachable;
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

        // Past an abandoned statement, whether the code runs is unknown.
        if (!_state.IsUnknown && span is { } current && previous is { } before && current.Start >= before.End)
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
        _locals.Add(node.Variable);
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
        // The field of an unassigned struct does not assign the struct, so its variable is read.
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
    /// Records the state at a jump to <paramref name="target"/>; code after the jump
    /// is unreachable.
    /// </summary>
    private void Jump(Dictionary<LoopTarget, List<State>> jumps, LoopTarget target)
    {
        if (_state.IsReachable)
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

    /// <inheritdoc/>
    protected internal override void VisitSelfExpression(BoundSelfExpression node) { }

    /// <inheritdoc/>
    protected internal override void VisitFieldExpression(BoundFieldExpression node) => VisitOptional(node.Receiver);

    /// <inheritdoc/>
    protected internal override void VisitElementExpression(BoundElementExpression node)
    {
        Visit(node.Array);
        Visit(node.Index);
    }

    /// <inheritdoc/>
    protected internal override void VisitCallExpression(BoundCallExpression node)
    {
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

        if (references is null)
            return;

        foreach (var (local, _) in references.Where(static reference => reference.IsRead))
            Read(local.Variable, local.Syntax.Span);
        foreach (var (local, _) in references.Where(static reference => !reference.IsRead))
            Assign(local.Variable, local.Syntax.Span);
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
    /// the unknown outcome too. Any other error leaves the path as it is.
    /// </summary>
    protected internal override void VisitErrorExpression(BoundErrorExpression node)
    {
        if (!_state.IsReachable)
            return;

        if (!node.IsAbandonedStatement)
        {
            AssumeArgumentsAssigned(node.Syntax);
            return;
        }

        foreach (var loop in _enclosingLoops)
            Record(_breaks, loop, State.Unknown());
        _state = State.Unknown();
    }

    /// <summary>
    /// Takes every local that is an argument in <paramref name="syntax"/>, code that did not bind,
    /// as assigned from here on: a call might have assigned it if it is marked with <c>&amp;</c> or
    /// lacks the mark, or else would itself have been reported for reading it. Only its name is
    /// known, so a local of the same name that it hides counts too.
    /// </summary>
    private void AssumeArgumentsAssigned(SyntaxNode? syntax)
    {
        if (syntax is null)
            return;

        if (syntax is Argument { Expression: IdentifierExpression { Name: var name } })
            _state.Assigned.UnionWith(_locals.Where(local => local.Name == name));
        foreach (var child in syntax.Children)
            AssumeArgumentsAssigned(child);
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
        // Only the locals the code walked declares are tracked; a variable declared
        // elsewhere, such as an abandoned top-level declaration, is not.
        if (!_state.IsReachable || !_locals.Contains(variable) || _state.Assigned.Contains(variable))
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
    /// least one (<see cref="MaybeAssigned"/>). A point no path reaches may be past an
    /// abandoned statement on every path to it (<see cref="IsUnknown"/>).
    /// </summary>
    private sealed class State(bool isReachable, HashSet<VariableSymbol> assigned, HashSet<VariableSymbol> maybeAssigned, bool isUnknown = false)
    {
        public bool IsReachable { get; } = isReachable;

        public HashSet<VariableSymbol> Assigned { get; } = assigned;

        public HashSet<VariableSymbol> MaybeAssigned { get; } = maybeAssigned;

        /// <summary>
        /// Gets whether no path reaches this point because a path ended at an abandoned
        /// statement, whose outcome is unknown, so the code here is not reported unreachable.
        /// </summary>
        public bool IsUnknown { get; } = isUnknown;

        public static State Start() => new(true, [], []);

        /// <summary>
        /// The state after a jump. It joins as the identity: no path arrives from it.
        /// </summary>
        public static State Unreachable() => new(false, [], []);

        /// <summary>
        /// The state after an abandoned statement. It joins as the identity, like the state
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
            => IsReachable == other.IsReachable && IsUnknown == other.IsUnknown
                && Assigned.SetEquals(other.Assigned) && MaybeAssigned.SetEquals(other.MaybeAssigned);
    }
}

using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// The state of the body that is being bound.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// What is known about one body or initializer while it is bound, and is of no use afterwards.
    /// </summary>
    /// <remarks>
    /// Code can be bound more than once, first in trials. What is recorded about code is what its latest binding found: the binding of a
    /// statement or expression begins with <see cref="Begin"/>, and that of a block, or of a target, operand or callee that is bound as
    /// something else than a value, with <see cref="Forget"/>. <see cref="Try"/> takes back all that is recorded about code in it: these are
    /// the collections of the <see cref="UndoLog"/>. The others keep what a trial has recorded.
    /// </remarks>
    /// <param name="diagnostics">Where what is wrong with the body is reported.</param>
    /// <param name="nestingDepth">
    /// How many statements and expressions enclose the body: those around the use that a type is being inferred for.
    /// </param>
    /// <param name="facts">Takes back what a trial has recorded.</param>
    private sealed class BodyState(DiagnosticBag diagnostics, int nestingDepth, UndoLog facts)
    {
        // The trial that is being bound, or null outside one.
        private OpenTrial? _trial;

        // The trials of arguments whose facts are still recorded.
        private readonly UndoLog.Map<(Argument Argument, ExpressionUse Use, Expression? Assumed), Trial<TriedArgument>> _triedArguments = new(facts);

        // How code ends: each jump, conditional, block and loop, and each expression that has an error or proves something. Any other
        // expression proves nothing.
        private readonly UndoLog.Map<SyntaxNode, PathEnd> _ends = new(facts);

        // How it ends for each value of an expression, if that makes a difference: other code has run where it is null than where it is not.
        private readonly UndoLog.Map<SyntaxNode, ValueEnds> _valueEnds = new(facts);

        // What holds after each condition that tests a value or is a literal. It is kept by the syntax, so that a test still counts where
        // another part of the condition has an error.
        private readonly UndoLog.Map<SyntaxNode, ConditionOutcomes> _outcomes = new(facts);

        // The arguments that a call proves something for, until it is recorded how the call ends.
        private readonly UndoLog.Map<SyntaxNode, List<TestedArgument>> _testedArguments = new(facts);

        // The values read where a test holds to which smart casts do not apply.
        private readonly UndoLog.Map<SyntaxNode, (BoundExpression Read, BindingContext Context)> _testedReads = new(facts);

        private readonly UndoLog.Sequence<BoundExpression> _unknownReads = new(facts);

        // The '||' whose right operand runs where another one, which is its left operand or a part of that, is false.
        private readonly UndoLog.Map<BinaryExpression, BinaryExpression> _followingOrs = new(facts);

        // The number of exits before each loop, and how the path to each jump in it ends.
        private readonly UndoLog.Map<LoopTarget, int> _exitsBefore = new(facts);
        private readonly UndoLog.Map<(LoopTarget Loop, JumpKind Kind), UndoLog.Map<SyntaxNode, PathEnd>> _jumps = new(facts);

        // The jumps in the 'try' and 'catch' blocks of each 'try' with a 'finally', without those in another one inside it that is not bound yet.
        private readonly UndoLog.Map<TryExpression, UndoLog.Set<Jump>> _jumpsInTry = new(facts);

        private readonly UndoLog.Sequence<(BoundExpression? Value, Diagnostic? Error)> _returnsWithoutType = new(facts);
        private readonly UndoLog.Set<IdentifierExpression> _ordinaryNames = new(facts);

        // What is recorded about a variable stays after a trial, because only the binding that declares the variable uses it, and the value of
        // the trial may contain it. First, what locals stand for that the program does not write: the subject of a 'when', and the receiver of a
        // safe call where it is not null.
        private readonly Dictionary<VariableSymbol, StableValue> _stableSubjects = [];
        private readonly Dictionary<VariableSymbol, BoundExpression> _subjects = [];
        private readonly Dictionary<VariableSymbol, BoundExpression> _nullableReceivers = [];

        private readonly Dictionary<VariableSymbol, BoundExpression> _initialNumbers = [];

        // The rest only saves work, and stays too, since it is the same whoever found it. First, what each read that was looked at reads, so
        // that the parts of a long one are not looked at again, and the names of the parts of these values, so that an assignment to any other
        // name is known to change none of them.
        private readonly Dictionary<BoundExpression, (ChangeableValue Value, string? Reason)?> _changeableValues = new(ReferenceEqualityComparer.Instance);
        private readonly HashSet<string> _namesOfChangeable = [];

        // The changes of variables and members in the code that was searched for them last.
        private (TextSpan Code, Dictionary<string, List<int>> Positions) _foundChanges = (default, []);

        private int _provedTypes = ProvedType.TestedOnOnePath;

        /// <summary>
        /// Gets where errors are reported now: about the body, or about the trial that is being bound.
        /// </summary>
        public DiagnosticBag Diagnostics => _trial?.Diagnostics ?? diagnostics;

        /// <summary>
        /// Gets whether a trial is being bound. The code is then bound again if the result is used, and what is reported is only asked for.
        /// </summary>
        public bool IsTrial => _trial is not null;

        /// <summary>
        /// Gets whether nobody can read what is reported now, because it is about a trial whose errors are not reported.
        /// </summary>
        public bool AreErrorsLost => _trial is { AreErrorsLost: true };

        /// <summary>
        /// Gets how many statements and expressions enclose the binding in progress, those outside the body included.
        /// </summary>
        public int NestingDepth { get; private set; } = nestingDepth;

        /// <summary>
        /// Gets whether the body is that of a setter that changes its struct and is not <c>mutating</c>.
        /// </summary>
        public bool LacksMutating { get; private set; }

        /// <summary>
        /// Gets the reads bound so far of values whose types are not known, each with the declared type.
        /// </summary>
        public IReadOnlyList<BoundExpression> UnknownReads => _unknownReads.Values;

        /// <summary>
        /// Gets whether any read is recorded with <see cref="RecordTestedRead"/>.
        /// </summary>
        public bool HasTestedReads => _testedReads.Count > 0;

        /// <summary>
        /// Gets what a function without a return type returns, with the error of a value, or <see langword="null"/> for a <c>return</c> alone.
        /// </summary>
        public IReadOnlyList<(BoundExpression? Value, Diagnostic? Error)> ReturnsWithoutType => _returnsWithoutType.Values;

        /// <summary>
        /// Runs <paramref name="bind"/> to see what it finds. Nothing is reported, and what it records about code in this state is taken back.
        /// What it records about the program stays, such as where code is not known: that only keeps errors from being reported.
        /// If <paramref name="mayReport"/>, the caller may report an error of the trial itself.
        /// </summary>
        public Trial<T> Try<T>(Func<T> bind, bool mayReport = false) => facts.RunAndUndo(() => Run(bind, mayReport));

        /// <summary>
        /// Runs <paramref name="bind"/>, which binds <paramref name="argument"/> as <paramref name="use"/> says, where <paramref name="assumed"/>
        /// is taken for not null, unless that has been tried: an argument binds the same wherever it is bound from, because those before it
        /// prove the same in a trial, where one may have no type yet, as in the binding that is kept. So calls in calls don't repeat their
        /// trials for every trial of those around them.
        /// </summary>
        /// <remarks>
        /// What it records is kept, because the arguments after it, and a later use of the trial, need it: it is taken back only with a
        /// <see cref="Try"/> around it, and so is the trial itself. A <see cref="Try"/> that is the first to bind the arguments of a call would
        /// therefore bind them again for every trial around it.
        /// </remarks>
        public Trial<TriedArgument> TryArgument(Argument argument, ExpressionUse use, Expression? assumed, Func<TriedArgument> bind)
        {
            if (!_triedArguments.TryGetValue((argument, use, assumed), out var trial))
                _triedArguments.Set((argument, use, assumed), trial = Run(bind));
            return trial;
        }

        /// <summary>
        /// Gets the trial of <see cref="TryArgument"/> as the binding of <paramref name="argument"/> in the trial that is being bound, which then
        /// has its errors too, or <see langword="null"/> outside a trial.
        /// </summary>
        public TriedArgument? BindArgumentInTrial(Argument argument, ExpressionUse use, Expression? assumed, Func<TriedArgument> bind)
        {
            if (_trial is not { } around)
                return null;

            var trial = TryArgument(argument, use, assumed, bind);
            around.HasErrorsInArguments |= trial.HasErrorsInArguments || trial.Diagnostics.HasErrors;
            return trial.Value;
        }

        /// <summary>
        /// Records that the binding of <paramref name="syntax"/>, a statement or an expression in <paramref name="context"/>, begins.
        /// </summary>
        public void Begin(SyntaxNode syntax, BindingContext context)
        {
            NestingDepth++;
            Forget(syntax, context);
        }

        /// <summary>
        /// Records that the binding of the statement or expression ends that began last.
        /// </summary>
        public void End() => NestingDepth--;

        /// <summary>
        /// Forgets what an earlier binding of <paramref name="syntax"/>, code in <paramref name="context"/>, has found: that may have been a
        /// trial, where less is known.
        /// </summary>
        public void Forget(SyntaxNode syntax, BindingContext context)
        {
            _ends.Remove(syntax);
            _valueEnds.Remove(syntax);
            _outcomes.Remove(syntax);
            _testedArguments.Remove(syntax);
            _testedReads.Remove(syntax);

            // Only an error can make other code a possible jump, and that is recorded for the innermost loop. A jump without a valid target
            // is recorded for all loops, but it is one in every binding.
            if (!context.Loops.IsEmpty && _jumps.TryGetValue((context.Loops.Peek(), JumpKind.Unknown), out var unknown))
                unknown.Remove(syntax);
        }

        /// <summary>
        /// Gets how <paramref name="syntax"/> ends, or <see langword="null"/> if that is not recorded.
        /// </summary>
        public PathEnd? FindEnd(SyntaxNode syntax) => _ends.TryGetValue(syntax, out var end) ? end : null;

        /// <summary>
        /// Gets how <paramref name="syntax"/> ends for each value, or <see langword="null"/> if it is not recorded that this makes a difference.
        /// </summary>
        public ValueEnds? FindValueEnds(SyntaxNode syntax) => _valueEnds.TryGetValue(syntax, out var ends) ? ends : null;

        /// <summary>
        /// Records that <paramref name="syntax"/> ends in <paramref name="end"/>.
        /// </summary>
        public void RecordEnd(SyntaxNode syntax, PathEnd end) => _ends.Set(syntax, end);

        /// <summary>
        /// Records that <paramref name="syntax"/> ends in <paramref name="ends"/> for each value, if that makes a difference.
        /// </summary>
        public void RecordValueEnds(SyntaxNode syntax, ValueEnds ends)
        {
            if (ends.Differ)
                _valueEnds.Set(syntax, ends);
            else
                _valueEnds.Remove(syntax);
        }

        /// <summary>
        /// Gets what holds after the condition <paramref name="syntax"/>, or <see langword="null"/> if it is not recorded that this depends on
        /// its result.
        /// </summary>
        public ConditionOutcomes? FindOutcomes(SyntaxNode syntax) => _outcomes.TryGetValue(syntax, out var outcomes) ? outcomes : null;

        /// <summary>
        /// Records that <paramref name="outcomes"/> hold after the condition <paramref name="syntax"/>.
        /// </summary>
        public void RecordOutcomes(SyntaxNode syntax, ConditionOutcomes outcomes) => _outcomes.Set(syntax, outcomes);

        /// <summary>
        /// Gets the arguments that <paramref name="call"/> proves something for, or <see langword="null"/> if there are none or it is recorded
        /// how the call ends.
        /// </summary>
        public IReadOnlyList<TestedArgument>? FindTestedArguments(SyntaxNode call) => _testedArguments.TryGetValue(call, out var arguments) ? arguments : null;

        /// <summary>
        /// Records that <paramref name="call"/> proves something for <paramref name="arguments"/>.
        /// </summary>
        public void RecordTestedArguments(SyntaxNode call, List<TestedArgument> arguments) => _testedArguments.Set(call, arguments);

        /// <summary>
        /// Gets the arguments of <see cref="FindTestedArguments"/>, for the last time: what they prove is now recorded with the end of
        /// <paramref name="call"/>.
        /// </summary>
        public IReadOnlyList<TestedArgument>? TakeTestedArguments(SyntaxNode call)
        {
            var arguments = FindTestedArguments(call);
            _testedArguments.Remove(call);
            return arguments;
        }

        /// <summary>
        /// Gets the value read by <paramref name="syntax"/> where a test holds, or <see langword="null"/> if none is recorded.
        /// </summary>
        public (BoundExpression Read, BindingContext Context)? FindTestedRead(SyntaxNode syntax) => _testedReads.TryGetValue(syntax, out var tested) ? tested : null;

        /// <summary>
        /// Records that <paramref name="syntax"/> was bound to <paramref name="read"/> in <paramref name="context"/>, where a test holds.
        /// </summary>
        public void RecordTestedRead(Expression syntax, BoundExpression read, BindingContext context) => _testedReads.Set(syntax, (read, context));

        /// <summary>
        /// Records that the type of the value that <paramref name="read"/> reads is not known.
        /// </summary>
        public void RecordUnknownRead(BoundExpression read) => _unknownReads.Add(read);

        /// <summary>
        /// Gets the closest <c>||</c> whose right operand runs where <paramref name="or"/> is false, or <see langword="null"/> if none does.
        /// </summary>
        public BinaryExpression? FindFollowingOr(BinaryExpression or) => _followingOrs.TryGetValue(or, out var following) ? following : null;

        /// <summary>
        /// Records that <paramref name="following"/> is the <see cref="FindFollowingOr"/> of <paramref name="or"/>.
        /// </summary>
        public void RecordFollowingOr(BinaryExpression or, BinaryExpression following) => _followingOrs.Set(or, following);

        /// <summary>
        /// Records that <paramref name="loop"/> begins after <paramref name="exitsBefore"/> exits (see <see cref="BindingContext.ExitsBefore"/>).
        /// </summary>
        public void BeginLoop(LoopTarget loop, int exitsBefore) => _exitsBefore.Set(loop, exitsBefore);

        /// <summary>
        /// Records that <paramref name="attempt"/>, which has a <c>finally</c>, begins.
        /// </summary>
        public void BeginTry(TryExpression attempt) => _jumpsInTry.Set(attempt, new(facts));

        /// <summary>
        /// Records <paramref name="jump"/> in <paramref name="context"/>, whose path is of <paramref name="kind"/>, unless the code between the
        /// start of the loop and the jump always leaves. Whether the loop itself may run makes no difference.
        /// </summary>
        public void RecordJump(Jump jump, PathEndKind kind, BindingContext context)
        {
            JumpsOf(jump.Loop, jump.Kind).Set(jump.Syntax, new(context.SmartCasts, context.ExitsBefore == _exitsBefore[jump.Loop] ? kind : PathEndKind.Leaves));
            if (context.TryWithFinally is { } around)
                _jumpsInTry[around].Add(jump);
        }

        /// <summary>
        /// Gets how the path to each jump of <paramref name="kind"/> in <paramref name="loop"/> ends.
        /// </summary>
        public IEnumerable<PathEnd> EndsOfJumps(LoopTarget loop, JumpKind kind) => _jumps.TryGetValue((loop, kind), out var jumps) ? jumps.Values : [];

        /// <summary>
        /// Records that the <c>finally</c> of <paramref name="attempt"/> in <paramref name="context"/> runs before each jump out of the blocks
        /// before it, which makes <paramref name="change"/> of the path to the jump.
        /// </summary>
        public void RecordFinally(TryExpression attempt, BindingContext context, Func<PathEnd, PathEnd> change)
        {
            foreach (var jump in _jumpsInTry[attempt].Values.Where(jump => context.Loops.Contains(jump.Loop)))
            {
                // One that only a trial found is forgotten.
                var jumps = JumpsOf(jump.Loop, jump.Kind);
                if (jumps.TryGetValue(jump.Syntax, out var path))
                    jumps.Set(jump.Syntax, change(path));
                if (context.TryWithFinally is { } around)
                    _jumpsInTry[around].Add(jump);
            }
        }

        /// <summary>
        /// Records that <paramref name="subject"/>, the local for the subject of a <c>when</c>, holds <paramref name="value"/>. That is
        /// <paramref name="stable"/> if it cannot change: a test of the one is a test of the other then.
        /// </summary>
        public void RecordSubject(VariableSymbol subject, BoundExpression value, StableValue? stable)
        {
            _subjects.Add(subject, value);
            if (stable is not null)
                _stableSubjects.Add(subject, stable);
        }

        /// <summary>
        /// Records that <paramref name="present"/>, the local for the receiver of a safe call, stands for <paramref name="receiver"/> in
        /// <see cref="FindSubject"/>.
        /// </summary>
        public void RecordPresentSubject(VariableSymbol present, BoundExpression receiver) => _subjects[present] = receiver;

        /// <summary>
        /// Gets what <paramref name="variable"/> holds if it is the local for the subject of a <c>when</c>, or for the receiver of a safe call
        /// that was looked at, or <see langword="null"/>.
        /// </summary>
        public BoundExpression? FindSubject(VariableSymbol variable) => _subjects.GetValueOrDefault(variable);

        /// <summary>
        /// Gets the value that cannot change in <paramref name="variable"/>, the local for the subject of a <c>when</c>, or
        /// <see langword="null"/>.
        /// </summary>
        public StableValue? FindStableSubject(VariableSymbol variable) => _stableSubjects.GetValueOrDefault(variable);

        /// <summary>
        /// Records that <paramref name="present"/> holds the value of <paramref name="receiver"/>, that of a safe call, where it is not null.
        /// </summary>
        public void RecordNullableReceiver(VariableSymbol present, BoundExpression receiver) => _nullableReceivers.Add(present, receiver);

        /// <summary>
        /// Gets the receiver, which may be null, of the safe call that has <paramref name="present"/> as its local, or <see langword="null"/> if
        /// it is no such local.
        /// </summary>
        public BoundExpression? FindNullableReceiver(VariableSymbol present) => _nullableReceivers.GetValueOrDefault(present);

        /// <summary>
        /// Records that <paramref name="variable"/>, a <c>var</c> of a numeric type, is initialized with <paramref name="number"/>, before that
        /// is converted.
        /// </summary>
        public void RecordInitialNumber(VariableSymbol variable, BoundExpression number) => _initialNumbers.Add(variable, number);

        /// <summary>
        /// Gets the number of <see cref="RecordInitialNumber"/> for <paramref name="variable"/>, or <see langword="null"/> if there is none.
        /// </summary>
        public BoundExpression? FindInitialNumber(VariableSymbol variable) => _initialNumbers.GetValueOrDefault(variable);

        /// <summary>
        /// Records that the function, which has no return type, returns <paramref name="value"/>, and the <paramref name="error"/> of that.
        /// </summary>
        public void RecordReturnWithoutType(BoundExpression? value, Diagnostic? error) => _returnsWithoutType.Add((value, error));

        /// <summary>
        /// Records that the setter whose body this is changes its struct and is not <c>mutating</c>. A trial that finds it is enough.
        /// </summary>
        public void RecordMissingMutating() => LacksMutating = true;

        /// <summary>
        /// Records that <paramref name="name"/>, a <c>this</c> or <c>base</c> in a call, cannot be meant as <c>self</c> or <c>super</c>, because
        /// something has the name or because those would call no constructor there.
        /// </summary>
        public void RecordOrdinaryName(IdentifierExpression name) => _ordinaryNames.Add(name);

        /// <summary>
        /// Gets whether <see cref="RecordOrdinaryName"/> has been called for <paramref name="name"/>.
        /// </summary>
        public bool IsOrdinaryName(IdentifierExpression name) => _ordinaryNames.Contains(name);

        /// <summary>
        /// Gets the place among those of a value of a type that is proved now: each is higher than those before it.
        /// </summary>
        public int NextOrder() => ++_provedTypes;

        /// <summary>
        /// Gets the value that <paramref name="read"/> reads and why smart casts do not apply to it, which <paramref name="find"/> finds if
        /// the read has not been looked at.
        /// </summary>
        public (ChangeableValue Value, string? Reason)? ChangeableValueOf(BoundExpression read, Func<(ChangeableValue, string?)?> find)
        {
            if (_changeableValues.TryGetValue(read, out var known))
                return known;

            var found = find();
            _changeableValues.Add(read, found);
            if (found is var (value, _))
                _namesOfChangeable.UnionWith(value.Names);
            return found;
        }

        /// <summary>
        /// Gets whether a part of a value from <see cref="ChangeableValueOf"/> has a name that <paramref name="isChanged"/> accepts.
        /// </summary>
        public bool HasChangeable(Func<string, bool> isChanged) => _namesOfChangeable.Any(isChanged);

        /// <summary>
        /// Searches <paramref name="code"/> with <paramref name="find"/> for changes of variables and members, unless it is in the code that was
        /// searched last. The loops and the parts of a <c>try</c> in that then need no search of their own.
        /// </summary>
        public void SearchForChanges(SyntaxNode code, Func<SyntaxNode, Dictionary<string, List<int>>> find)
        {
            var span = code.Span;
            if (_foundChanges.Code.Start > span.Start || _foundChanges.Code.End < span.End)
                _foundChanges = (span, find(code));
        }

        /// <summary>
        /// Gets where <paramref name="code"/>, or code around it, changes variables and members, by their names, as <paramref name="find"/>
        /// finds it.
        /// </summary>
        public IReadOnlyDictionary<string, List<int>> ChangesAround(SyntaxNode code, Func<SyntaxNode, Dictionary<string, List<int>>> find)
        {
            SearchForChanges(code, find);
            return _foundChanges.Positions;
        }

        private Trial<T> Run<T>(Func<T> bind, bool mayReport = false)
        {
            var around = _trial;
            var trial = _trial = new OpenTrial(AreErrorsLost || !mayReport);
            var value = bind();
            _trial = around;
            return new(value, trial.Diagnostics, trial.HasErrorsInArguments);
        }

        private UndoLog.Map<SyntaxNode, PathEnd> JumpsOf(LoopTarget loop, JumpKind kind)
        {
            if (!_jumps.TryGetValue((loop, kind), out var jumps))
                _jumps.Set((loop, kind), jumps = new(facts));
            return jumps;
        }

        /// <summary>
        /// A trial that is being bound.
        /// </summary>
        private sealed class OpenTrial(bool areErrorsLost)
        {
            /// <summary>Gets whether its errors, or those of a trial around it, are not reported.</summary>
            public bool AreErrorsLost { get; } = areErrorsLost;

            /// <summary>Gets where its errors are reported.</summary>
            public DiagnosticBag Diagnostics { get; } = new();

            /// <summary>Gets or sets whether an argument in it has an error.</summary>
            public bool HasErrorsInArguments { get; set; }
        }
    }

    /// <summary>
    /// What binding code in a trial has found.
    /// </summary>
    /// <param name="Value">What the code is bound to.</param>
    /// <param name="Diagnostics">What would have been reported, without what is wrong with the arguments of calls.</param>
    /// <param name="HasErrorsInArguments">Whether an argument of a call in the code has an error.</param>
    private sealed record Trial<T>(T Value, DiagnosticBag Diagnostics, bool HasErrorsInArguments);

    /// <summary>
    /// A jump, or code with an error that may have been meant as one, to the end or the condition of a loop.
    /// </summary>
    /// <param name="Loop">The loop.</param>
    /// <param name="Kind">What the jump does.</param>
    /// <param name="Syntax">The jump, or the code.</param>
    private readonly record struct Jump(LoopTarget Loop, JumpKind Kind, SyntaxNode Syntax);

    /// <summary>
    /// What a <see cref="Jump"/> does.
    /// </summary>
    private enum JumpKind
    {
        /// <summary>It is a <c>break</c> out of the loop.</summary>
        Break,

        /// <summary>It is a <c>continue</c> of the loop.</summary>
        Continue,

        /// <summary>It is code with an error that may have been meant as either.</summary>
        Unknown,
    }
}

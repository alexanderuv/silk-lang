using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// Tests of values to which smart casts do not apply, because another read may give another value. They are
/// followed along the paths as those that prove something are, so that the error of a use that they would have made valid
/// can say why they do not.
/// </summary>
internal sealed partial class Binder
{
    // The values read where such tests hold, by their syntax.
    private readonly Dictionary<SyntaxNode, (BoundExpression Read, BindingContext Context)> _testedReads = [];

    // What each read that was looked at reads, so that the parts of a long one are not looked at again.
    private readonly Dictionary<BoundExpression, (ChangeableValue Value, string? Reason)?> _changeableValues = new(ReferenceEqualityComparer.Instance);

    // The names of the parts of these values, so that an assignment to any other name is known to change none of them.
    private readonly HashSet<string> _namesOfChangeable = [];

    // What is stored in the local for the subject of each 'when', and in that for the receiver of each safe call that was looked at.
    private readonly Dictionary<VariableSymbol, BoundExpression> _subjects = [];

    // The changes of variables and members in the code that was searched for them last.
    private (TextSpan Code, Dictionary<string, List<int>> Positions) _foundChanges = (default, []);

    // The target of the assignment, the operand of the '&' or the call, of which a part is being bound: of a call, one of the callee.
    private (Expression Syntax, UseKind Kind)? _use;

    /// <summary>How a member or element is used, if it is not read.</summary>
    private enum UseKind
    {
        /// <summary>It is called.</summary>
        Call,

        /// <summary>It is assigned.</summary>
        Assignment,

        /// <summary>It is read and then assigned, as by <c>+=</c> and <c>++</c>.</summary>
        Update,

        /// <summary>It is passed with <c>&amp;</c>, so it is a variable, which a property is not, and can be assigned.</summary>
        Reference,
    }

    /// <summary>
    /// Records that <paramref name="syntax"/> was bound to <paramref name="read"/> in <paramref name="context"/>, for an error about it.
    /// </summary>
    private void RecordRead(Expression syntax, BoundExpression read, BindingContext context)
    {
        if (!context.SmartCasts.UnusedTests.IsEmpty)
            _testedReads[syntax] = (read, context);
    }

    /// <summary>
    /// Forgets that <paramref name="syntax"/>, a comparison or an <c>x.HasValue</c> in <paramref name="context"/> that has an error, is a
    /// test: one of a copy would have the same error.
    /// </summary>
    private void ForgetUnusedTest(SyntaxNode syntax, BindingContext context)
    {
        var before = context.SmartCasts.UnusedTests;
        if (_conditionOutcomes.TryGetValue(syntax, out var outcomes))
            _conditionOutcomes[syntax] = new(outcomes.WhenTrue.WithUnusedTests(before), outcomes.WhenFalse.WithUnusedTests(before));
    }

    /// <summary>
    /// Finds the value that <paramref name="read"/> reads, and why smart casts do not apply to it, or
    /// <see langword="null"/> if they do. The reason is that of the first part from the left that prevents it, and that of a
    /// <c>self</c> that is not written comes last. A safe call is never smart-cast, whatever its parts are. There
    /// is no value if a message cannot say why, or if two reads that are written alike may be of different things.
    /// </summary>
    private (ChangeableValue Value, string? Reason)? FindChangeableValue(BoundExpression read, BindingContext context)
    {
        if (_changeableValues.TryGetValue(read, out var known))
            return known;

        var found = FindChangeableValueCore(read, context);
        if (found is var (called, _) && read.Syntax is { } syntax && PartsOfSafeCall(syntax) is not null)
            found = (called, "it is a safe call");
        _changeableValues.Add(read, found);
        if (found is var (value, _))
            _namesOfChangeable.UnionWith(value.Names);
        return found;
    }

    private (ChangeableValue Value, string? Reason)? FindChangeableValueCore(BoundExpression read, BindingContext context)
    {
        switch (read)
        {
            case BoundCastExpression { Kind: CastKind.Known, Operand: var operand }:
                return FindChangeableValue(operand, context);
            case BoundSafeCallExpression { Receiver: var receiver, Present: var present, Access: var access }:
                _subjects[present] = WithoutAssertion(receiver);
                return NullableOf(access);
            case BoundConversionExpression when FindConvertedAccess(read) is { } access:
                return NullableOf(access);
            case BoundVariableExpression { Variable: var variable } when _subjects.TryGetValue(variable, out var subject):
                return FindChangeableValue(subject, context);
            case BoundVariableExpression { Variable: { IsCopyOfNullable: false } variable }:
                return (new(variable), variable.IsMutable ? $"'{variable.Name}' is declared with 'var'" : null);
            case BoundParameterExpression { Parameter: var parameter }:
                return (new(parameter), null);
            case BoundSelfExpression self:
                return (new(self.SuperType is { } super ? super : ValueKind.Self), FindStableValue(self, context) is null ? "'self' can change here" : null);
            case BoundCallExpression { Function: AccessorSymbol { Property: var property }, Receiver: var owner }:
                return MemberOf(owner, property, WhyNotStable(property), isKnown: IsStable(property));
            // Only code in the accessors uses the field of a property that has some of its own.
            case BoundFieldExpression { Field: BackingFieldSymbol { Property: var property } field, Receiver: var owner }:
                return MemberOf(owner, property.HasCustomAccessor ? field : property, WhyNotStable(property), isKnown: IsStable(property));
            case BoundFieldExpression { Field: ValueSymbol field, Receiver: var owner }:
                return MemberOf(owner, field, $"'{field.Name}' is declared in another assembly");
            case BoundCallExpression { Property: { } property, Arguments: [], Receiver: var owner }:
                return MemberOf(owner, property, $"'{property.Name}' is declared in another assembly");
            case BoundElementExpression { Array: var array, Index: var index }:
                return CallOf(array, ValueKind.Element, [index], null, "it is an indexed value");
            case BoundCallExpression { InitializesReceiver: false } call when !call.Arguments.Index().Any(argument => call.ParameterOf(argument.Index).TakesVariable):
                return call.Property is { } indexer ? CallOf(call.Receiver, indexer, call.Arguments, call.ParameterForArgument, "it is an indexed value")
                    : CallOf(call.Receiver, call.Function, call.Arguments, call.ParameterForArgument, "it is the result of a call");
            default:
                return null;
        }

        // What has a member is not null, so it is the same value after a safe call as after any other.
        (ChangeableValue Value, string? Reason)? FindOwner(BoundExpression owner)
            => FindChangeableValue(WithoutAssertion(owner), context) is not var (value, reason) ? null
                : (value.Meaning is ValueKind.Nullable ? value.Owner! : value, reason);

        // A member that is never null itself is another value than the safe call of it.
        (ChangeableValue, string?)? NullableOf(BoundExpression access)
            => FindChangeableValue(access, context) is not var (value, reason) ? null
                : (WithoutSmartCast(access).Type is NullableTypeSymbol ? value : new(ValueKind.Nullable, value), reason);

        (ChangeableValue, string?)? MemberOf(BoundExpression? owner, ValueSymbol member, string? reason, bool isKnown = false)
        {
            if (reason is null && !isKnown)
                return null;
            if (owner is null)
                return (new(member), reason);
            if (FindOwner(owner) is not var (value, ofOwner))
                return null;

            if (FindReplaceableStruct(member, owner) is { } type)
                ofOwner ??= $"'{type.Name}' has a 'mutating' member that can replace it";

            var isWritten = WithoutSmartCast(owner) is not BoundSelfExpression { Syntax: not (SelfExpression or SuperExpression) };
            return (new(member, value), isWritten ? ofOwner ?? reason : reason ?? ofOwner);
        }

        (ChangeableValue, string?)? CallOf(BoundExpression? owner, object member, IReadOnlyList<BoundExpression> arguments, IReadOnlyList<int>? parameters, string reason)
        {
            ChangeableValue? list = null;
            foreach (var (parameter, value) in arguments.Select((argument, i) => (parameters?[i] ?? i, argument)).OrderByDescending(static argument => argument.Item1))
            {
                if (FindArgument(value, context) is not { } argument)
                    return null;
                list = new(parameter, argument, list);
            }

            if (owner is null)
                return (new(member, Owner: null, list), reason);
            if (FindOwner(owner) is not var (called, ofOwner))
                return null;

            // What a method of 'self' returns is no part of it that stays the same.
            return (new(member, called, list), owner is BoundSelfExpression ? reason : ofOwner ?? reason);
        }
    }

    /// <summary>
    /// Finds what <see cref="FindChangeableValue"/> does for <paramref name="argument"/>, which may also be a constant, or
    /// arithmetic with constants and values. Anything else, such as <c>i++</c>, may give another value for each call.
    /// </summary>
    private ChangeableValue? FindArgument(BoundExpression argument, BindingContext context) => argument switch
    {
        BoundLiteralExpression { Value: var constant } => new(constant),
        BoundConversionExpression { Operand: var operand } => FindArgument(operand, context),
        BoundUnaryExpression { Operator.Kind: var kind, Operand: var operand } when FindArgument(operand, context) is { } value => new(kind, value),
        BoundBinaryExpression { Operator.Kind: var kind, Left: var left, Right: var right }
            when FindArgument(left, context) is { } first && FindArgument(right, context) is { } second => new(kind, first, second),
        _ => FindChangeableValue(WithoutAssertion(argument), context)?.Value,
    };

    /// <summary>
    /// Gets why smart casts do not apply to <paramref name="property"/>, one of the program, as a message says it, or
    /// <see langword="null"/> if they do, or if only its declaration, which has an error, says why.
    /// </summary>
    private static string? WhyNotStable(PropertySymbol property)
    {
        if (IsStable(property))
            return null;

        var reason = property switch
        {
            { Declaration.Accessors.Getter.Body: not null } => "has a custom getter",
            { IsMutable: true } => "is declared with 'var'",
            { IsLeftOut: true } or { DeclaringType: InterfaceSymbol } => "is declared in an interface",
            { IsOpen: true } => "is 'open'",
            { IsAbstract: true } => "is 'abstract'",
            { IsOverride: true } => "is 'override'",
            _ => null,
        };
        return reason is null ? null : $"'{property.Name}' {reason}";
    }

    /// <summary>
    /// Finds the last of <paramref name="tests"/> that proves <paramref name="type"/> alone, or the last of all if only
    /// several together do, or returns <see langword="null"/> if they do not.
    /// </summary>
    private UnusedTest? FindTestThatProves(UnusedTests tests, TypeSymbol type)
        => tests.Tests.LastOrDefault(test => Proves(tests.TypesAfter(test), type)) ?? (Proves(tests.Types, type) ? tests.Tests[^1] : null);

    /// <summary>
    /// Gets the tests that hold where the code after <paramref name="left"/> or the code after <paramref name="right"/> ran: for
    /// each type that tests on both paths prove, the closest one.
    /// </summary>
    private ImmutableDictionary<ChangeableValue, UnusedTests> JoinTests(
        ImmutableDictionary<ChangeableValue, UnusedTests> left, ImmutableDictionary<ChangeableValue, UnusedTests> right)
    {
        if (left == right)
            return left;

        var joined = left;
        foreach (var (value, tests) in left)
        {
            var others = right.GetValueOrDefault(value);
            if (tests == others)
                continue;

            var shared = others is null ? [] : Join(tests.Types, others.Types)
                .Where(proved => !Proves(tests.TypesAfter(), proved.Type))
                .Select(proved => (Proved: proved, First: FindTestThatProves(tests, proved.Type)!, Second: FindTestThatProves(others, proved.Type)!))
                .Select(static found => (found.First.Syntax.Span.Start > found.Second.Syntax.Span.Start ? found.First : found.Second) with { Proved = found.Proved })
                .OrderBy(static test => test.Syntax.Span.Start)
                .ToImmutableArray();
            joined = shared.IsEmpty ? joined.Remove(value) : joined.SetItem(value, tests with { Tests = shared });
        }

        return joined;
    }

    /// <summary>
    /// Gets the tests that hold after two parts that both ran, each after what is true of <paramref name="before"/>. An
    /// assignment in one of them leaves none.
    /// </summary>
    private static ImmutableDictionary<ChangeableValue, UnusedTests> TestsAfterBoth(
        ImmutableDictionary<ChangeableValue, UnusedTests> left,
        ImmutableDictionary<ChangeableValue, UnusedTests> right,
        ImmutableDictionary<ChangeableValue, UnusedTests> before)
    {
        if (left == before || right == before)
            return left == before ? right : left;

        var both = left;
        foreach (var value in left.Keys.Union(right.Keys))
        {
            var (first, second, old) = (left.GetValueOrDefault(value), right.GetValueOrDefault(value), before.GetValueOrDefault(value));
            var tests = second == old ? first
                : first == old ? second
                : first is null || second is null ? null
                : second.Tests.Aggregate(first, static (all, test) => all.With(test));
            both = tests is null ? both.Remove(value) : both.SetItem(value, tests);
        }

        return both;
    }

    /// <summary>
    /// Records that <paramref name="syntax"/>, bound in <paramref name="context"/>, gives <paramref name="target"/> another
    /// value, so that earlier tests say nothing about it.
    /// </summary>
    private void RecordChange(SyntaxNode syntax, Expression target, BindingContext context)
    {
        var end = EndOfParts(syntax, context);
        RecordEnd(syntax, end with { SmartCasts = WithoutTestsOfChanged(target, end.SmartCasts) }, context);
    }

    /// <summary>
    /// Binds the variable after the <c>&amp;</c> of <paramref name="argument"/>, which the call can change.
    /// </summary>
    private BoundExpression BindChangedArgument(Argument argument, BindingContext context)
    {
        var variable = BindReferenceOperand(argument.Expression, context);
        RecordChange(argument, argument.Expression, context);
        return variable;
    }

    /// <summary>
    /// Gets the context at the start of each run of <paramref name="loop"/>, which begins in <paramref name="context"/>: a test
    /// before it says nothing about what the loop changes.
    /// </summary>
    private BindingContext InEachRunOf(Statement loop, BindingContext context)
    {
        var smartCasts = WithoutTestsOfChangedIn(loop, context.SmartCasts, onlyUnbound: false);
        return smartCasts == context.SmartCasts ? context : context with { SmartCasts = smartCasts };
    }

    /// <summary>
    /// Searches <paramref name="code"/> for changes, unless it is in code that has been searched. The loops and the parts of a <c>try</c> in
    /// it then need no search of their own.
    /// </summary>
    private void SearchForChanges(SyntaxNode code)
    {
        var span = code.Span;
        if (_foundChanges.Code.Start > span.Start || _foundChanges.Code.End < span.End)
            _foundChanges = (span, FindChangesIn(code, onlyUnbound: false));
    }

    /// <summary>
    /// Gets whether <paramref name="code"/> changes a variable or member of a name.
    /// </summary>
    private Func<string, bool> IsChangedIn(SyntaxNode code)
    {
        SearchForChanges(code);
        var (span, found) = (code.Span, _foundChanges.Positions);
        return name =>
        {
            if (!found.TryGetValue(name, out var positions))
                return false;

            var next = positions.BinarySearch(span.Start);
            next = next < 0 ? ~next : next;
            return next < positions.Count && positions[next] < span.End;
        };
    }

    /// <summary>
    /// Returns <paramref name="smartCasts"/> without the tests of what an assignment to <paramref name="target"/> changes.
    /// </summary>
    private SmartCasts WithoutTestsOfChanged(Expression target, SmartCasts smartCasts)
        => NameOfChanged(target) is { } name ? WithoutTestsOf(smartCasts, changed => changed == name) : smartCasts;

    /// <summary>
    /// Returns <paramref name="smartCasts"/> without the tests of what <paramref name="code"/> changes, or only of what it changes in
    /// parts that are not bound.
    /// </summary>
    private SmartCasts WithoutTestsOfChangedIn(SyntaxNode code, SmartCasts smartCasts, bool onlyUnbound = true)
        => smartCasts.UnusedTests.IsEmpty ? smartCasts : WithoutTestsOf(smartCasts, onlyUnbound ? FindChangesIn(code, onlyUnbound).ContainsKey : IsChangedIn(code));

    private SmartCasts WithoutTestsOf(SmartCasts smartCasts, Func<string, bool> isChanged)
        => smartCasts.UnusedTests.IsEmpty || !_namesOfChangeable.Any(isChanged) ? smartCasts
            : smartCasts.WithUnusedTests(smartCasts.UnusedTests.RemoveRange(smartCasts.UnusedTests.Keys.Where(value => value.HasPart(isChanged))));

    /// <summary>
    /// Finds where <paramref name="code"/> changes variables and members, in the order of the source, by their names, or only
    /// where it does so in parts that have not recorded how they end.
    /// </summary>
    private Dictionary<string, List<int>> FindChangesIn(SyntaxNode code, bool onlyUnbound)
    {
        Dictionary<string, List<int>> positions = [];
        Stack<SyntaxNode> rest = new([code]);
        while (rest.TryPop(out var part))
        {
            if (onlyUnbound && _ends.ContainsKey(part))
                continue;

            var changed = part switch
            {
                AssignmentStatement assignment => assignment.Target,
                UnaryExpression { Operand: var operand } unary when IsIncrement(unary) => operand,
                Argument { Ampersand: not null, Expression: var variable } => variable,
                _ => null,
            };
            if (changed is not null && NameOfChanged(changed) is { } name)
            {
                if (!positions.TryGetValue(name, out var found))
                    positions.Add(name, found = []);
                found.Add(part.Span.Start);
            }

            foreach (var child in part.Children)
                rest.Push(child);
        }

        foreach (var found in positions.Values)
            found.Sort();
        return positions;
    }

    /// <summary>
    /// Gets the name of the variable or member that an assignment to <paramref name="target"/> changes, or <c>self</c>.
    /// </summary>
    private static string? NameOfChanged(Expression target) => WithoutParentheses(target) switch
    {
        IdentifierExpression { Name: var name } => name,
        MemberAccessExpression { Name: var name } => name,
        IndexExpression => ChangeableValue.NameOfElement,
        SelfExpression => "self",
        _ => null,
    };

    private static bool IsIncrement(UnaryExpression syntax)
        => syntax.Kind is UnaryOperatorKind.PrefixIncrement or UnaryOperatorKind.PostfixIncrement or UnaryOperatorKind.PrefixDecrement or UnaryOperatorKind.PostfixDecrement;

    /// <summary>
    /// Adds a note to the first error after <paramref name="count"/> diagnostics, one about <paramref name="used"/>, for each of its
    /// <see cref="ResultsOf"/> if a test of that would have prevented the error, with the tests of the others and without their null.
    /// </summary>
    private void NoteUnusedTest(int count, BoundExpression used, Func<BoundExpression, bool> fits)
    {
        if (_testedReads.Count == 0 || _trialDepth > 0 || !_diagnostics.HasErrorsAfter(count))
            return;

        var ofPresent = FindConditionalOfPresent(used);
        used = ofPresent ?? used;
        foreach (var result in ResultsOf(used))
        {
            NoteUnusedTestOf(count, result, proved =>
            {
                var value = WithResults(used, other => other == result ? proved : OperatorTable.WithoutNull(AsIfSmartCast(other)));
                return fits(ofPresent is null ? value : OperatorTable.WithoutNull(value));
            });
        }
    }

    /// <summary>
    /// Adds the note of <see cref="NoteUnusedTest"/> for <paramref name="used"/>, which is no conditional, if a test of that
    /// value would have prevented the error: the value <paramref name="fits"/> with the type that the test proves, and not without.
    /// The note is at the closest such test, and says why the value is not smart-cast, and what to do if a local can be declared there.
    /// </summary>
    private void NoteUnusedTestOf(int count, BoundExpression used, Func<BoundExpression, bool> fits)
    {
        if (FindUnusedTests(used) is not { } unused || FitsQuietly(used))
            return;

        // A copy has the types of all tests together, and one of them may be the reason that the use has an error then too.
        if (!FitsQuietly(AsProvedBy(unused.Tests)))
            return;

        var test = unused.Tests.LastOrDefault(test => FitsQuietly(AsProvedBy(test))) ?? unused.Tests[^1];
        _diagnostics.AddNoteToErrorAfter(count, new(test.Syntax.Span,
            $"'{TextOf(test.Value)}' is not smart-cast because {test.Reason}{(test.CanCopy ? "; copy it into a 'let' local and check the copy" : "")}"));

        BoundExpression AsProvedBy(params IEnumerable<UnusedTest> tests) => AsIfProved(used, unused.Declared, unused.TypesAfter(tests));

        bool FitsQuietly(BoundExpression value) => Fits(fits, value);
    }

    /// <summary>
    /// Gets whether <paramref name="value"/> <paramref name="fits"/>, without reporting why it does not.
    /// </summary>
    private bool Fits(Func<BoundExpression, bool> fits, BoundExpression value)
    {
        var diagnostics = _diagnostics;
        (_diagnostics, _trialDepth) = (new DiagnosticBag(), _trialDepth + 1);
        var result = fits(value);
        (_diagnostics, _trialDepth) = (diagnostics, _trialDepth - 1);
        return result;
    }

    /// <summary>
    /// Adds the notes of <see cref="NoteUnusedTest"/> for a call that none of <paramref name="candidates"/>, or more than one, accepts with
    /// <paramref name="bound"/>, the values of <paramref name="arguments"/>.
    /// </summary>
    private void NoteUnusedTestsOfArguments(int count, SeparatedList<Argument> arguments, List<BoundExpression> bound, Candidates candidates, BindingContext context)
    {
        List<BoundExpression> tried = [.. bound.Select(AsIfSmartCast)];
        for (var i = 0; i < bound.Count; i++)
        {
            NoteUnusedTest(count, bound[i], value => AcceptsOne(candidates, arguments, [.. tried[..i], value, .. tried[(i + 1)..]], context));
        }
    }

    /// <summary>
    /// Adds to the first error after <paramref name="count"/> diagnostics, that none of <paramref name="candidates"/> accepts
    /// <paramref name="bound"/>, the values of <paramref name="arguments"/>, a note at each argument that would only have to be not null
    /// for one to be chosen, or, if that is so for no single one, at each of several that would.
    /// </summary>
    private void NoteNullArguments(int count, SeparatedList<Argument> arguments, List<BoundExpression> bound, Candidates candidates, BindingContext context)
    {
        if (_trialDepth > 0)
            return;

        // Branches that do not unify have an error of their own here, which may only follow from this one, so this one does not wait for it.
        if (BindInOrder(arguments, context, (argument, _, own) => HasNoTypeOfItsOwn(argument, own) && !EndsInImplicitMember(argument.Expression)).Contains(true))
            return;

        // The variable after a '&' can only be used as it is.
        List<int> nullable = [.. Enumerable.Range(0, bound.Count).Where(i => arguments[i].Ampersand is null && bound[i].Type is NullableTypeSymbol && bound[i].Type != TypeSymbol.Null)];
        var noted = nullable.FindAll(i => AcceptsWithoutNull([i]));
        if (noted.Count == 0 && AcceptsWithoutNull(nullable))
            noted = nullable.FindAll(i => !AcceptsWithoutNull(nullable.FindAll(other => other != i)));
        foreach (var note in noted.SelectMany(i => NotesOnNull((bound[i], bound[i].Type.Name))))
            _diagnostics.AddNoteToErrorAfter(count, note);
        if (noted.Count > 0)
            MarkCausedByNull(count, noted.Select(i => bound[i]));

        bool AcceptsWithoutNull(List<int> checkedOnes)
            => AcceptsOne(candidates, arguments, [.. bound.Select((value, i) => checkedOnes.Contains(i) ? new BoundNotNullExpression(value.Syntax!, value) : value)], context);
    }

    /// <summary>
    /// Gets whether a call with <paramref name="given"/> as the values of <paramref name="arguments"/>, whose first one is in
    /// <paramref name="context"/>, means one of <paramref name="candidates"/>, or would without the errors in the arguments, so that it has
    /// no error itself.
    /// </summary>
    private bool AcceptsOne(Candidates candidates, SeparatedList<Argument> arguments, List<BoundExpression> given, BindingContext context)
    {
        // An argument of an unknown type still says what it is a member of, also if it has an error.
        var untyped = BindInOrder(arguments, context, (argument, i, own) => HasNoTypeOfItsOwn(argument, own) || given[i].Type == TypeSymbol.Error && IsFlexible(argument) ? own : null);
        var resolution = ResolveOnEachType(candidates, onType => ResolveOverload(
            onType, arguments, given, [.. given.Select(static argument => (IReadOnlyList<TypeSymbol>)[argument.Type])],
            (i, type) => untyped[i] is { } own ? ConvertsInTrial(arguments[i], type, keepsOperands: false, own) : CanConvert(given[i], type),
            i => untyped[i] is { } own && HasNoTypeOfItsOwn(arguments[i], own)));
        return resolution is { Function: not null } or { FollowsFromErrors: true } or { DependsOnUnknownTypes: true };
    }

    /// <summary>
    /// Finds the tests that would have proved something about <paramref name="used"/>, or what it asserts with <c>!!</c>, where it is
    /// read, or returns <see langword="null"/> if there are none.
    /// </summary>
    private UnusedTests? FindUnusedTests(BoundExpression used)
    {
        var syntax = used.Syntax;
        while (syntax is Expression expression && WithoutParentheses(expression) is UnaryExpression { Kind: UnaryOperatorKind.NotNull, Operand: var asserted })
            syntax = asserted;
        return syntax is not null
            && _testedReads.TryGetValue(syntax, out var tested)
            && FindChangeableValue(tested.Read, tested.Context) is var (value, _)
                ? tested.Context.SmartCasts.UnusedTests.GetValueOrDefault(value)
                : null;
    }

    /// <summary>
    /// Returns <paramref name="value"/> as one with the types that the tests of its <see cref="ResultsOf"/> would have proved, or as it is
    /// if there are none.
    /// </summary>
    private BoundExpression AsIfSmartCast(BoundExpression value)
        => _testedReads.Count > 0 && ResultsOf(value).Any(result => FindUnusedTests(result) is not null)
            ? WithResults(value, result => FindUnusedTests(result) is { } unused ? AsIfProved(result, unused.Declared, unused.Types) : result)
            : value;

    /// <summary>
    /// Returns <paramref name="value"/>, declared with <paramref name="declared"/>, as one for which <paramref name="types"/> are proved.
    /// </summary>
    private BoundExpression AsIfProved(BoundExpression value, TypeSymbol declared, ImmutableArray<ProvedType> types)
    {
        // What a safe call uses, or an '!!' gives, is not null.
        var (read, all) = (WithoutSmartCast(value), TypesInOrder(declared, types));
        return AsOneOf(read.Type is NullableTypeSymbol ? all : [.. all.Select(static type => type.NonNullable)], value.Syntax!, read);
    }

    /// <summary>Gets how the member or element <paramref name="syntax"/> is used, or <see langword="null"/> if it is read.</summary>
    private UseKind? UseOf(Expression syntax) => PartUsed(_use) == syntax ? _use?.Kind : null;

    /// <summary>Gets the member, element or variable that <paramref name="use"/> assigns, passes or calls, if there is one.</summary>
    private static Expression? PartUsed((Expression Syntax, UseKind Kind)? use) => use switch
    {
        null => null,
        { Kind: UseKind.Call, Syntax: CallExpression { Callee: var callee } } => callee,
        var (used, _) => WithoutParentheses(used),
    };

    /// <summary>
    /// Gets the value whose member or element is used after <paramref name="written"/>, without the parentheses and the <c>!!</c>, which
    /// leave a struct in it where it is.
    /// </summary>
    private static Expression ValueBefore(Expression written)
    {
        var part = WithoutParentheses(written);
        while (part is UnaryExpression { Kind: UnaryOperatorKind.NotNull, Operand: var asserted })
            part = WithoutParentheses(asserted);
        return part;
    }

    /// <summary>
    /// Returns a <c>let</c> copy of <paramref name="original"/>, which <paramref name="syntax"/> is bound to, for which a test has proved
    /// all of its types. The copy is declared with the type of the original without a test, so a struct in it is still in its object. If
    /// the original may be null, the copy has only the first type, since it has no members then.
    /// </summary>
    private static BoundExpression CopyOf(BoundExpression original, Expression syntax)
    {
        if (original.Type is NullableTypeSymbol)
            return new BoundVariableExpression(syntax, new VariableSymbol("copy", original.Type));

        var copy = new BoundVariableExpression(syntax, new VariableSymbol("copy", WithoutSmartCast(original).Type));
        return original is BoundCastExpression { Kind: CastKind.Known, OtherTypes: var others }
            ? new BoundCastExpression(syntax, copy, original.Type) { OtherTypes = others }
            : WithTypesOf(original, copy);
    }

    /// <summary>
    /// Gets whether <paramref name="syntax"/> would find its member in a <c>let</c> copy of <paramref name="original"/>, and if it is
    /// a part of <paramref name="use"/>, the target of an assignment, the operand of an <c>&amp;</c> or a call, whether that
    /// could then be used so. What is changed in a copy of a struct is lost, so it cannot be.
    /// </summary>
    private bool CanUseMemberOfCopy(MemberAccessExpression syntax, BoundExpression original, (Expression Syntax, UseKind Kind)? use, BindingContext context)
        => CanUseMember(syntax, CopyOf(original, syntax.Target), use, isCopy: true, context);

    /// <summary>
    /// Gets whether <paramref name="syntax"/> would find its member in <paramref name="value"/>, as <see cref="CanUseMemberOfCopy"/> does
    /// if that <paramref name="isCopy"/>. A member on the way that may be null is used as if it were not, also without an
    /// <c>!!</c>. A method can be used unless it would change a struct that cannot change, itself or through a default. If the value is
    /// written with a name, that hides <paramref name="hidden"/>, if anything.
    /// </summary>
    private bool CanUseMember(
        MemberAccessExpression syntax, BoundExpression value, (Expression Syntax, UseKind Kind)? use, bool isCopy, BindingContext context, HiddenMeaning? hidden = null)
    {
        // An assignment to an element changes a struct too.
        var used = PartUsed(use);
        var assignedElement = used as IndexExpression;
        var target = assignedElement is not null ? ValueBefore(assignedElement.Target) : used;
        Stack<MemberAccessExpression> members = [];
        for (var part = target; part is MemberAccessExpression member && part != syntax; part = ValueBefore(member.Target))
            members.Push(member);
        if ((members.TryPeek(out var next) ? ValueBefore(next.Target) : target) != syntax)
            (members, use, target) = ([], null, null);

        // Neither a safe call nor what is in parentheses is a variable.
        if (use is { Kind: UseKind.Reference, Syntax: not (MemberAccessExpression { IsSafeNavigation: false } or IndexExpression { IsSafeNavigation: false }) })
            return false;

        members.Push(syntax);
        foreach (var member in members)
        {
            value = PresentIn(value, member.Target);
            // Another error on the way is another question.
            if (value.Type is NullableTypeSymbol || value.Type == TypeSymbol.Error)
                return member != syntax;

            var isCalled = use is { Kind: UseKind.Call } && member == target;
            value = WithMember(value, member.Name, context.Scope, isCalled);
            if (isCalled)
            {
                var methods = MethodsOf(NamedTypeOf(value.Type), member.Name, isStatic: false, context.Scope)
                    .SelectMany(static level => level)
                    .Where(method => !IsStatic(method) && method is not MetadataFunction { Obstacle: not null } && !IsHiddenFromCalls(method)
                        && (member.TypeArguments is null || IsGeneric(method)))
                    .ToList();
                if (methods is [MetadataMethod first, ..]
                    && methods.TrueForAll(static method => method is MetadataMethod dotNet && dotNet.UsageNotices.Any(static notice => notice.Kind == UsageNoticeKind.ObsoleteAsError)))
                {
                    ReportUsageNotices(first, member.MemberName.Span);
                }

                return methods.Count > 0 && CanCallMeant(methods, (CallExpression)use!.Value.Syntax, member, value);
            }

            var type = TypeOfMembers(new ValueMeaning(value) { Hidden = member == syntax ? hidden : null });
            if (ResolveMemberOfType(member, type, value, context) is not { } meaning)
                return member != syntax && member != target;
            if (member == target && assignedElement is null)
            {
                // That a property is no variable is reported only once the parameter is known.
                if (use is { Kind: UseKind.Reference } && meaning is not ValueMemberMeaning { Member: MetadataField })
                {
                    if (meaning is MethodMeaning)
                        _ = ReadMemberAfterDot(member, meaning, context);
                    return false;
                }

                return BindMemberTarget(member, meaning, isRead: use is { Kind: UseKind.Update }, context) is not null;
            }

            value = ReadMemberAfterDot(member, meaning, context);
            if (member == target)
            {
                value = PresentIn(value, assignedElement!.Target);
                if (HasIndexer(value, context.Scope))
                    return HasIndexer(value, assignedElement, use!.Value.Kind, context);
            }
        }

        return value.Type != TypeSymbol.Error;

        // Gets whether the one of the methods that the call means can be called, as far as the number and names of the arguments tell. To bind
        // the arguments would leave traces of code that is not bound again. If only their types tell, one that can be called may be meant,
        // but a copy must have no 'mutating' one that cannot. If none can, for different reasons, it is not known which one to report.
        bool CanCallMeant(List<FunctionSymbol> methods, CallExpression call, MemberAccessExpression called, BoundExpression owner)
        {
            if (FittingByArityAndNames([.. methods], ArgumentNames(call.Arguments)) is { Count: > 0 } fitting)
                methods = fitting.ConvertAll(static fit => fit.Function);

            var count = _diagnostics.Count;
            var unusable = methods.FindAll(method => !CanCall(method, called, owner));
            var canCallAny = unusable.Count < methods.Count;
            if (!canCallAny && _diagnostics.Skip(count).DistinctBy(static reason => reason.Message).Count() <= 1)
                return false;

            _diagnostics.Truncate(count);
            return !isCopy || canCallAny && !unusable.Exists(static method => method.IsMutating);
        }

        // A method that would change a copy of a struct cannot be called, whether it is one of the struct or a default.
        bool CanCall(FunctionSymbol method, MemberAccessExpression called, BoundExpression owner)
        {
            var (name, receiver) = (called.MemberName.Span, OnObject(method, owner));
            return (!method.IsMutating || CheckCanChange(DiagnosticDescriptors.Binder.CannotCallMutatingMethod, name, called.Name, called, receiver, context))
                && CheckDefaultOnStruct(method, receiver, name, context);
        }

        // Whether a copy itself may be null is what a test of it says.
        BoundExpression PresentIn(BoundExpression part, Expression written)
            => part.Type is NullableTypeSymbol && !(isCopy && written == syntax.Target) ? PresentOf(part, written) : part;
    }
}

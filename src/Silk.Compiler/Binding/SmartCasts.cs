using System.Collections.Immutable;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// What tests have proved, at one position in a function body, about the types of values that cannot change (section 7.3).
/// It belongs to the values, not to their names, so a variable that hides another starts without any.
/// </summary>
internal sealed class SmartCasts
{
    /// <summary>
    /// Where nothing has been tested.
    /// </summary>
    public static readonly SmartCasts None = new(ImmutableDictionary<StableValue, ImmutableArray<ProvedType>>.Empty, [], UnknownTests.None, ImmutableDictionary<ChangeableValue, UnusedTests>.Empty, literalsAgainst: 0);

    private readonly ImmutableDictionary<StableValue, ImmutableArray<ProvedType>> _types;

    private SmartCasts(
        ImmutableDictionary<StableValue, ImmutableArray<ProvedType>> types,
        ImmutableHashSet<string> unknownNames,
        UnknownTests unknownTests,
        ImmutableDictionary<ChangeableValue, UnusedTests> unusedTests,
        int literalsAgainst)
        => (_types, UnknownNames, UnknownTests, UnusedTests, LiteralsAgainst) = (types, unknownNames, unknownTests, unusedTests, literalsAgainst);

    /// <summary>
    /// Gets the values about which something is proved.
    /// </summary>
    public IEnumerable<StableValue> Values => _types.Keys;

    /// <summary>
    /// Gets the names of values that code may have tested which the parser skipped, so that their types are not known.
    /// </summary>
    public ImmutableHashSet<string> UnknownNames { get; }

    /// <summary>
    /// Gets the tests that lead here of which an error hides what they test. They prove nothing, but may be the reason that a value is not null.
    /// </summary>
    public UnknownTests UnknownTests { get; }

    /// <summary>
    /// Gets the tests of values to which smart casts do not apply. They prove nothing, but an error can say so.
    /// </summary>
    public ImmutableDictionary<ChangeableValue, UnusedTests> UnusedTests { get; }

    /// <summary>
    /// Gets how many <c>true</c> and <c>false</c> on the way here would need the other value: the program never gets here if there is one.
    /// The code here is checked all the same, so of two paths that meet in it, the one with more of them is the one that is never taken.
    /// </summary>
    public int LiteralsAgainst { get; }

    /// <summary>
    /// Gets the type that <paramref name="value"/> is declared with and then those proved for it. It has all of them
    /// (rule 7.12.2). There are none if nothing is proved.
    /// </summary>
    public ImmutableArray<ProvedType> TypesOf(StableValue value) => _types.GetValueOrDefault(value, []);

    /// <summary>
    /// Returns these smart casts with <paramref name="types"/>, the declared type first, for <paramref name="value"/>. Nothing
    /// is proved for it if there are no others.
    /// </summary>
    public SmartCasts With(StableValue value, ImmutableArray<ProvedType> types)
        => new(types.Length > 1 ? _types.SetItem(value, types) : _types.Remove(value), UnknownNames, UnknownTests, UnusedTests, LiteralsAgainst);

    /// <summary>
    /// Returns these smart casts without what is proved for <paramref name="value"/>.
    /// </summary>
    public SmartCasts Without(StableValue value) => _types.ContainsKey(value) ? With(value, []) : this;

    /// <summary>
    /// Returns these smart casts with <paramref name="names"/> among the <see cref="UnknownNames"/>.
    /// </summary>
    public SmartCasts WithUnknown(IEnumerable<string> names)
        => UnknownNames.Union(names) is var all && all == UnknownNames ? this : new(_types, all, UnknownTests, UnusedTests, LiteralsAgainst);

    /// <summary>
    /// Returns these smart casts with <paramref name="tests"/> as the <see cref="UnknownTests"/>.
    /// </summary>
    public SmartCasts WithUnknownTests(UnknownTests tests)
        => tests == UnknownTests ? this : new(_types, UnknownNames, tests, UnusedTests, LiteralsAgainst);

    /// <summary>
    /// Returns these smart casts with <paramref name="test"/> among the <see cref="UnknownTests"/>: one of <paramref name="value"/>, or, without
    /// that, of any that is declared before it.
    /// </summary>
    public SmartCasts WithUnknownTest(SyntaxNode test, StableValue? value = null)
        => WithUnknownTests(value is null ? UnknownTests with { OfAny = test.Span.Start }
            : UnknownTests with { OfOne = UnknownTests.OfOne.SetItem(value, test.Span.Start) });

    /// <summary>
    /// Returns these smart casts with <paramref name="test"/> of <paramref name="value"/>, which is declared with <paramref name="declared"/>.
    /// </summary>
    public SmartCasts With(ChangeableValue value, TypeSymbol declared, UnusedTest test)
        => WithUnusedTests(UnusedTests.SetItem(value, (UnusedTests.GetValueOrDefault(value) ?? new(declared, [])).With(test)));

    /// <summary>
    /// Returns these smart casts with <paramref name="tests"/> as the <see cref="UnusedTests"/>.
    /// </summary>
    public SmartCasts WithUnusedTests(ImmutableDictionary<ChangeableValue, UnusedTests> tests)
        => tests == UnusedTests ? this : new(_types, UnknownNames, UnknownTests, tests, LiteralsAgainst);

    /// <summary>
    /// Returns these smart casts with <paramref name="count"/> as the <see cref="LiteralsAgainst"/>.
    /// </summary>
    public SmartCasts WithLiteralsAgainst(int count) => count == LiteralsAgainst ? this : new(_types, UnknownNames, UnknownTests, UnusedTests, count);
}

/// <summary>
/// The tests that lead to one position in a function body and of which an error hides what they test. Of those that may have tested a value, only
/// the start of the last one is kept, so there are never more of them than values.
/// </summary>
/// <param name="OfAny">The start of the last test that may be one of any value that is declared before it, or 0 if there is none.</param>
/// <param name="OfOne">The start of the last test of each value that is the only one which a test may be of.</param>
internal sealed record UnknownTests(int OfAny, ImmutableDictionary<StableValue, int> OfOne)
{
    /// <summary>
    /// Where there is no such test.
    /// </summary>
    public static readonly UnknownTests None = new(0, ImmutableDictionary<StableValue, int>.Empty);

    /// <summary>
    /// Gets the start of the last test that may be one of <paramref name="value"/>, or 0 if there is none.
    /// </summary>
    public int LastOf(StableValue value)
    {
        var first = value;
        while (first.Owner is { } owner)
            first = owner;
        var isDeclaredBefore = first.Symbol is not VariableSymbol { DeclarationEnd: var end } || end <= OfAny;
        return Math.Max(isDeclaredBefore ? OfAny : 0, OfOne.GetValueOrDefault(value));
    }

    /// <summary>
    /// Returns these tests and <paramref name="others"/>.
    /// </summary>
    public UnknownTests With(UnknownTests others)
        => new(Math.Max(OfAny, others.OfAny), others.OfOne.Aggregate(OfOne, static (all, test) => all.SetItem(test.Key, Math.Max(test.Value, all.GetValueOrDefault(test.Key)))));
}

/// <summary>
/// A type that a value has at one position in a function body.
/// </summary>
/// <param name="Type">The type.</param>
/// <param name="Order">
/// The place of the type among those of the value. Where several offer the same member, that of the highest one is used
/// (rule 7.12.2): a later test counts more than an earlier one, any test more than the declared type, at <see cref="Declared"/>, and
/// this more than an assertion such as <c>x as T</c>, of which the first counts most.
/// </param>
internal readonly record struct ProvedType(TypeSymbol Type, int Order)
{
    /// <summary>
    /// The <see cref="Order"/> of the type that the value is declared with, unless a test names it.
    /// </summary>
    public const int Declared = 0;

    /// <summary>
    /// The <see cref="Order"/> of a type that was tested for on only one of the paths that lead to the position.
    /// </summary>
    public const int TestedOnOnePath = 1;
}

using System.Collections.Immutable;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Binding;

/// <summary>
/// The tests that would have proved something, at one position, for a value to which smart casts do not apply.
/// </summary>
/// <param name="Declared">The type that the value is declared with.</param>
/// <param name="Tests">The tests, in the order of the source.</param>
internal sealed record UnusedTests(TypeSymbol Declared, ImmutableArray<UnusedTest> Tests)
{
    /// <summary>
    /// Gets the types that the value would have if smart casts applied to it, the declared one first.
    /// </summary>
    public ImmutableArray<ProvedType> Types => TypesAfter(Tests);

    /// <summary>
    /// Gets the types that the value would have if only <paramref name="tests"/> of these were there.
    /// </summary>
    public ImmutableArray<ProvedType> TypesAfter(params IEnumerable<UnusedTest> tests)
        => [new(Declared, ProvedType.Declared), .. tests.Select(static test => test.Proved)];

    /// <summary>
    /// Returns these tests and <paramref name="test"/>, which replaces one that proves the same. An assertion leaves the
    /// type its place among the others.
    /// </summary>
    public UnusedTests With(UnusedTest test)
    {
        var known = Tests.FirstOrDefault(other => other.Proved.Type == test.Proved.Type);
        if (known is not null && known.Proved.Order > test.Proved.Order)
            test = test with { Proved = known.Proved };
        return this with { Tests = [.. Tests.Where(other => other != known), test] };
    }
}

/// <summary>
/// A test of a value to which smart casts do not apply.
/// </summary>
/// <param name="Proved">The type that the test proves.</param>
/// <param name="Syntax">The test.</param>
/// <param name="Value">The value as the program writes it.</param>
/// <param name="Reason">Why smart casts do not apply to the value, as a message says it.</param>
/// <param name="CanCopy">Whether the value can be copied into a local before the test.</param>
internal sealed record UnusedTest(ProvedType Proved, SyntaxNode Syntax, Expression Value, string Reason, bool CanCopy);

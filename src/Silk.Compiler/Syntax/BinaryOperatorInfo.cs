using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Syntax;

/// <summary>
/// Canonical metadata for a single binary operator.
/// </summary>
/// <remarks>
/// Instances are immutable. Only <see cref="BinaryOperatorTable"/> constructs them;
/// look entries up by kind via <see cref="BinaryOperatorTable.ByKind"/>.
/// </remarks>
/// <param name="Kind">The operator's kind.</param>
/// <param name="Precedence">The operator's precedence level.</param>
/// <param name="Associativity">The operator's associativity.</param>
/// <param name="Spelling">The canonical textual form of the operator.</param>
/// <param name="TokenSequence">The token kinds that spell the operator, in order.</param>
internal sealed record BinaryOperatorInfo(
    BinaryOperatorKind Kind,
    Precedence Precedence,
    Associativity Associativity,
    string Spelling,
    ImmutableArray<TokenKind> TokenSequence)
{
    /// <summary>The operator's kind, matching the AST <see cref="BinaryOperatorKind"/> tag.</summary>
    public BinaryOperatorKind Kind { get; } = Kind;

    /// <summary>The operator's precedence level.</summary>
    public Precedence Precedence { get; } = Precedence;

    /// <summary>The operator's associativity.</summary>
    public Associativity Associativity { get; } = Associativity;

    /// <summary>
    /// The canonical textual form of the operator (e.g. <c>"=="</c>, <c>"&amp;&amp;"</c>, <c>"..."</c>).
    /// Source-faithful spelling lives on <see cref="BinaryOperator.Tokens"/> in the AST.
    /// </summary>
    public string Spelling { get; } = Spelling;

    /// <summary>
    /// The sequence of <see cref="TokenKind"/> values that the parser must see, in order, to recognize this operator.
    /// Internal because token kinds are a parser-implementation detail.
    /// </summary>
    internal ImmutableArray<TokenKind> TokenSequence { get; } = TokenSequence;
}

using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Syntax;

/// <summary>
/// Canonical metadata for a single binary operator.
/// </summary>
/// <remarks>
/// Instances are immutable. Look entries up by kind via
/// <see cref="BinaryOperatorTable.ByKind"/>.
/// </remarks>
internal sealed record BinaryOperatorInfo
{
    /// <summary>
    /// Constructs an entry. Used internally by <see cref="BinaryOperatorTable"/>;
    /// consumers obtain instances from the table rather than constructing them directly.
    /// </summary>
    internal BinaryOperatorInfo(
        BinaryOperatorKind kind,
        Precedence precedence,
        Associativity associativity,
        string spelling,
        ImmutableArray<TokenKind> tokenSequence)
    {
        Kind = kind;
        Precedence = precedence;
        Associativity = associativity;
        Spelling = spelling;
        TokenSequence = tokenSequence;
    }

    /// <summary>The operator's kind, matching the AST <see cref="BinaryOperatorKind"/> tag.</summary>
    public BinaryOperatorKind Kind { get; }

    /// <summary>The operator's precedence level.</summary>
    public Precedence Precedence { get; }

    /// <summary>The operator's associativity.</summary>
    public Associativity Associativity { get; }

    /// <summary>
    /// The canonical textual form of the operator (e.g. <c>"=="</c>, <c>"&amp;&amp;"</c>, <c>"..."</c>).
    /// Source-faithful spelling lives on <see cref="BinaryOperator.Tokens"/> in the AST.
    /// </summary>
    public string Spelling { get; }

    /// <summary>
    /// The sequence of <see cref="TokenKind"/> values that the parser must see, in order, to recognize this operator.
    /// Internal because token kinds are a parser-implementation detail.
    /// </summary>
    internal ImmutableArray<TokenKind> TokenSequence { get; }
}

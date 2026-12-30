using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Syntax;

internal sealed record BinaryOperatorInfo(
    BinaryOperatorKind Kind,
    Precedence Precedence,
    Associativity Associativity,
    string Spelling,
    ImmutableArray<TokenKind> TokenSequence)
{
    public BinaryOperatorKind Kind { get; } = Kind;

    public Precedence Precedence { get; } = Precedence;

    public Associativity Associativity { get; } = Associativity;

    public string Spelling { get; } = Spelling;

    internal ImmutableArray<TokenKind> TokenSequence { get; } = TokenSequence;
}

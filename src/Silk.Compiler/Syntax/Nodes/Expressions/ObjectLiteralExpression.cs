using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

internal sealed class ObjectLiteralExpression(
    Token objectKeyword,
    Token? colon,
    SeparatedList<TypeSyntax> baseTypes,
    Token openBrace,
    ImmutableArray<SyntaxNode> members,
    ImmutableArray<Token> semicolons,
    Token closeBrace) : Expression
{
    public Token ObjectKeyword { get; } = objectKeyword;
    public Token? Colon { get; } = colon;
    public SeparatedList<TypeSyntax> BaseTypes { get; } = baseTypes;
    public Token OpenBrace { get; } = openBrace;
    public ImmutableArray<SyntaxNode> Members { get; } = members;

    public ImmutableArray<Token> Semicolons { get; } = semicolons;

    public Token CloseBrace { get; } = closeBrace;

    public override TextSpan Span => TextSpan.FromBounds(ObjectKeyword.Span.Start, CloseBrace.Span.End);

    public override string Description => "object literal";
}

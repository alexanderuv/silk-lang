using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Represents an abandoned declaration or type member, or a run of tokens that starts none.
/// </summary>
internal sealed class ErrorNode(
    TextSpan span,
    string message,
    ImmutableArray<Token> skippedTokens,
    bool isAfterVar = false,
    bool isAtType = false) : SyntaxNode
{
    // Read only once, because each creation of a type asks it of all broken members of the type.
    private readonly (TokenKind Keyword, string? LastName)? _declared = AbandonedDeclaration.FromErrorNode(skippedTokens) is { } declaration
        ? (declaration.Keyword, declaration.Names is [.., var last] ? last.Token.Value as string : null)
        : null;

    public override TextSpan Span { get; } = span;
    public string Message { get; } = message;

    /// <summary>
    /// Gets the tokens the abandoned construct consumed and skipped.
    /// </summary>
    public ImmutableArray<Token> SkippedTokens { get; } = skippedTokens;

    /// <summary>
    /// Gets whether the construct follows a <c>var</c> that was abandoned because it has no name, as the
    /// <c>let X</c> of <c>var let X</c> does.
    /// </summary>
    public bool IsAfterVar { get; } = isAfterVar;

    /// <summary>
    /// Gets whether the construct starts where a type is due on the line of another one, as the <c>class Int = 1</c>
    /// of <c>let A: class Int = 1</c> does. It declares a type only if its name is not that of one.
    /// </summary>
    public bool IsAtType { get; } = isAtType;

    /// <summary>
    /// Gets the declaration the abandoned construct started, if it started one. After a <c>var</c>, an
    /// assignment to it may be right, whatever its own keyword is.
    /// </summary>
    public AbandonedDeclaration? Declaration => AbandonedDeclaration.FromErrorNode(SkippedTokens) is { } declaration
        ? declaration with { IsAssignable = declaration.IsAssignable || IsAfterVar }
        : null;

    /// <summary>
    /// Gets whether the construct starts with modifiers, and <c>private</c> is one of them.
    /// </summary>
    public bool IsPrivate => SkippedTokens.TakeWhile(static token => Parser.IsModifier(token.Kind)).Any(static token => token.Kind == TokenKind.PrivateKeyword);

    /// <summary>
    /// Gets whether the tokens end inside a body that they opened, whose <c>}</c> is missing. A <c>{</c>
    /// in an interpolation opens none after the end of the interpolation.
    /// </summary>
    public bool EndsInUnclosedBody
    {
        get
        {
            var depth = 0;
            Stack<int> outerDepths = [];
            foreach (var token in SkippedTokens)
            {
                switch (token.Kind)
                {
                    case TokenKind.OpenBrace:
                        depth++;
                        break;
                    case TokenKind.CloseBrace when depth > 0:
                        depth--;
                        break;
                    case TokenKind.InterpolationStart:
                        outerDepths.Push(depth);
                        break;
                    case TokenKind.InterpolationEnd when outerDepths.TryPop(out var outer):
                        depth = outer;
                        break;
                }
            }

            return depth > 0;
        }
    }

    /// <summary>
    /// Gets whether the tokens may declare a constructor, for <see cref="TokenKind.InitKeyword"/>, or a
    /// subscript, for <see cref="TokenKind.SubscriptKeyword"/>: they start with the keyword, or have it
    /// later outside any braces, as in <c>func init()</c> or <c>func F init()</c>. With a <c>:</c> or
    /// <c>=</c> after it, a later one is a name.
    /// </summary>
    public bool MayDeclare(TokenKind keyword)
    {
        if (_declared?.Keyword == keyword)
            return true;

        var depth = 0;
        for (var i = 0; i < SkippedTokens.Length; i++)
        {
            var kind = SkippedTokens[i].Kind;
            if (kind == TokenKind.OpenBrace)
                depth++;
            else if (kind == TokenKind.CloseBrace)
                depth--;
            else if (kind == keyword && depth == 0
                && (i + 1 == SkippedTokens.Length || SkippedTokens[i + 1].Kind is not (TokenKind.Colon or TokenKind.Equals)))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Gets whether the tokens, those of a member of the type <paramref name="typeName"/>, may declare a
    /// constructor: they may have an <c>init</c> (<see cref="MayDeclare"/>), or they are written like a function
    /// with the name of the type, as in <c>public A(n: Int) { }</c>. In <c>public A Create()</c> that name is
    /// the return type.
    /// </summary>
    public bool MayDeclareConstructorOf(string typeName)
        => _declared == (TokenKind.FuncKeyword, typeName) || MayDeclare(TokenKind.InitKeyword);

    public override string Description => "invalid syntax";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitErrorNode(this);
}

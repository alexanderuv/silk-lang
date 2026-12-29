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
    /// Gets the declaration the abandoned construct started, if it started one.
    /// </summary>
    public AbandonedDeclaration? Declaration => AbandonedDeclaration.FromErrorNode(SkippedTokens);

    /// <summary>
    /// Gets what the construct declares in the body of a type or at the top level (<see cref="AbandonedDeclaration.MembersIn"/>).
    /// After a <c>var</c>, an assignment to one may be right, whatever its own keyword is. They are read only once, because
    /// each creation of a type asks for those of all its broken members.
    /// </summary>
    public ImmutableArray<AbandonedDeclaration> Members => field.IsDefault
        ? field = [.. AbandonedDeclaration.MembersIn(SkippedTokens, isInParameters: IsAtType).Select(member => member with { IsAssignable = member.IsAssignable || IsAfterVar })]
        : field;

    /// <summary>
    /// Gets whether the tokens end inside a body that they opened, whose <c>}</c> is missing. A <c>{</c>
    /// in an interpolation opens none after the end of the interpolation.
    /// </summary>
    public bool EndsInUnclosedBody => CountBraces().Unclosed > 0;

    /// <summary>
    /// Gets whether the construct is a declaration with an error in it, in the body of a type or at the top level, and not text that may
    /// belong to the code around it, as a <c>}</c> that closes nothing and an <c>init</c> outside a type do.
    /// </summary>
    public bool IsDeclaration(bool inType)
        => !CountBraces().HasStrayClose
            && (Members.Any(member => inType || member.Keyword is not (TokenKind.InitKeyword or TokenKind.SubscriptKeyword))
                || AbandonedDeclaration.DeclaresName(SkippedTokens, inType));

    /// <summary>
    /// Gets whether the construct, a declaration (<see cref="IsDeclaration"/>), declares a property, possibly after another member. One
    /// that has only a name, as in <c>private Y</c>, does too.
    /// </summary>
    public bool DeclaresProperty => Members.IsEmpty
        ? AbandonedDeclaration.FromAfterText(SkippedTokens) is null or { IsProperty: true }
        : Members.Any(static member => member.IsProperty);

    /// <summary>
    /// Gets whether <paramref name="position"/>, one in the construct or after it, is in the accessors of the only property that it
    /// declares.
    /// </summary>
    public bool HasAccessorAt(int position)
        => Members is [{ AccessorsStart: { } start }, .. var others] && start <= position && !others.Any(static member => member.IsProperty);

    private (int Unclosed, bool HasStrayClose) CountBraces()
    {
        var (depth, hasStrayClose) = (0, false);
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
                case TokenKind.CloseBrace:
                    hasStrayClose = true;
                    break;
                case TokenKind.InterpolationStart:
                    outerDepths.Push(depth);
                    break;
                case TokenKind.InterpolationEnd when outerDepths.TryPop(out var outer):
                    depth = outer;
                    break;
            }
        }

        return (depth, hasStrayClose);
    }

    /// <summary>
    /// Gets whether the tokens, those of a member of a type, may declare a constructor, for
    /// <see cref="TokenKind.InitKeyword"/>, or a subscript, for <see cref="TokenKind.SubscriptKeyword"/>: one of
    /// the <see cref="Members"/> has the keyword, or they have it later outside any braces, as in <c>func init()</c> or
    /// <c>func F init()</c>. With a <c>:</c> or <c>=</c> after it, a later one is a name.
    /// </summary>
    public bool MayDeclare(TokenKind keyword)
    {
        if (Members.Any(member => member.Keyword == keyword))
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
    /// with the name of the type, as in <c>public A(n: Int) { }</c>, or the word <c>constructor</c>. In
    /// <c>public A Create()</c> that name is the return type.
    /// </summary>
    public bool MayDeclareConstructorOf(string typeName)
        => MayDeclare(TokenKind.InitKeyword)
            || Members.Any(member => member is { Keyword: TokenKind.FuncKeyword, Names: [.., { Token.Value: string name }] }
                && (name == typeName || name == AbandonedDeclaration.ConstructorWord));

    public override string Description => "invalid syntax";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitErrorNode(this);
}

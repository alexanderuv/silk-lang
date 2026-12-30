using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

internal sealed partial class Parser
{
    private Token Current => _tokens.Current;
    private bool IsAtEnd => _tokens.IsAtEnd;

    private Token Peek(int offset) => _tokens.Peek(offset);

    private Token Advance() => _tokens.Advance();

    private bool Check(TokenKind kind) => Current.Kind == kind;

    private bool IsAtStartOfLine(int offset = 0) => _tokens.IsAtStartOfLine(offset);

    private bool IsAttachedToPrevious(int offset = 0) => _tokens.IsAttachedToPrevious(offset);

    /// <summary>Whether a newline ends the expression before the current token.</summary>
    private bool CurrentIsSoftTerminator(in ExpressionContext ctx) =>
        !ctx.IsSoftTerminatorSuppressed && IsAtStartOfLine();

    private Token Expect(TokenKind kind)
    {
        if (Check(kind))
            return Advance();

        throw Expected(DiagnosticDescriptors.Parser.ExpectedToken, TokenSpelling.Of(kind));
    }

    private Token ExpectAfter(TokenKind kind, string construct)
    {
        if (Check(kind))
            return Advance();

        throw Expected(DiagnosticDescriptors.Parser.ExpectedTokenAfter, TokenSpelling.Of(kind), construct);
    }

    /// <summary>
    /// Whether the body ends here: at a <c>}</c>, at the end of the interpolation it is in, or at the end of the file.
    /// </summary>
    private bool IsAtBodyEnd => IsBodyEnd(Current.Kind);

    private static bool IsBodyEnd(TokenKind kind) => kind is TokenKind.CloseBrace or TokenKind.InterpolationEnd or TokenKind.EndOfFile;

    /// <summary>
    /// Expects the <c>}</c> of a body. Without one, the error names <paramref name="construct"/>, if it is given.
    /// </summary>
    private Token ExpectCloseBrace(string? construct = null)
        => construct is null ? Expect(TokenKind.CloseBrace) : ExpectAfter(TokenKind.CloseBrace, construct);

    private string DescribeCurrent() => TokenSpelling.Of(Current, _source);

    /// <summary>Whether a token can be a name. A soft keyword is one outside its own context.</summary>
    internal static bool IsIdentifier(TokenKind kind) =>
        kind == TokenKind.Identifier || Keywords.IsSoft(kind);

    /// <summary>
    /// Whether the token is a name. An <c>infix</c> or <c>extension</c> that starts a declaration is none, so that
    /// after an unfinished <c>import System.</c> the declaration on the next line stays whole.
    /// </summary>
    private bool IsAtIdentifier(int offset = 0) => Peek(offset).Kind switch
    {
        TokenKind.InfixKeyword => !IsAtInfixOnDeclarationLine(offset),
        // A type named 'extension' may start a line, with the 'by' of its delegation after it.
        TokenKind.ExtensionKeyword => !(IsAtStartOfLine(offset) && ExtendedTypeOffset(offset) is { } typeOffset && Peek(typeOffset).Kind != TokenKind.ByKeyword),
        var kind => IsIdentifier(kind),
    };

    private Token ExpectIdentifier(DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
    {
        if (IsAtIdentifier())
            return Advance();

        throw Expected(descriptor, args);
    }

    /// <summary>
    /// Expects a name after a <c>.</c>, which may be a keyword on the same line. One on a later line starts something
    /// else.
    /// </summary>
    private Token ExpectMemberName(DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
    {
        if (IsAtStartOfLine() ? IsAtIdentifier() : IsIdentifier(Current.Kind) || Keywords.IsHard(Current.Kind))
            return Advance();

        throw Expected(descriptor, args);
    }

    private SeparatedList<T> ParseSeparatedList<T>(
        Func<T> parseItem,
        TokenKind separator,
        params ReadOnlySpan<TokenKind> endTokens)
        where T : SyntaxNode
    {
        if (endTokens.Contains(Current.Kind))
            return SeparatedList<T>.Empty;

        var items = ImmutableArray.CreateBuilder<T>();
        var separators = ImmutableArray.CreateBuilder<Token>();

        items.Add(parseItem());

        while (Check(separator))
        {
            separators.Add(Advance());
            if (endTokens.Contains(Current.Kind))
                break;
            items.Add(parseItem());
        }

        return new SeparatedList<T>(items.ToImmutable(), separators.ToImmutable());
    }
}

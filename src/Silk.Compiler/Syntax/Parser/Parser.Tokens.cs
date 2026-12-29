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

    /// <summary>
    /// True if the current token acts as a soft statement terminator: it begins a
    /// new line and the surrounding expression context does not suppress the rule
    /// (e.g. inside <c>(</c> or <c>[</c> so multi-line argument lists / array
    /// literals work).
    /// </summary>
    private bool CurrentIsSoftTerminator(in ExpressionContext ctx) =>
        !ctx.IsSoftTerminatorSuppressed && IsAtStartOfLine();

    private Token Expect(TokenKind kind)
    {
        if (Check(kind))
            return Advance();

        throw Expected(DiagnosticDescriptors.Parser.ExpectedToken, TokenSpelling.Of(kind));
    }

    /// <summary>
    /// Expects <paramref name="kind"/> to follow <paramref name="construct"/>, reporting
    /// <see cref="DiagnosticDescriptors.Parser.ExpectedTokenAfter"/> with the token's spelling otherwise.
    /// </summary>
    private Token ExpectAfter(TokenKind kind, string construct)
    {
        if (Check(kind))
            return Advance();

        throw Expected(DiagnosticDescriptors.Parser.ExpectedTokenAfter, TokenSpelling.Of(kind), construct);
    }

    /// <summary>
    /// Whether the body a <c>{</c> opened ends at the current token: at a <c>}</c>, at the
    /// end of the interpolation the body is in, or at the end of the file.
    /// </summary>
    private bool IsAtBodyEnd => IsBodyEnd(Current.Kind);

    private static bool IsBodyEnd(TokenKind kind) => kind is TokenKind.CloseBrace or TokenKind.InterpolationEnd or TokenKind.EndOfFile;

    /// <summary>
    /// Expects the <c>}</c> that closes a body, which is reported as missing after <paramref name="construct"/> when that is given.
    /// </summary>
    private Token ExpectCloseBrace(string? construct = null)
        => construct is null ? Expect(TokenKind.CloseBrace) : ExpectAfter(TokenKind.CloseBrace, construct);

    /// <summary>
    /// Describes the current token for a diagnostic, as
    /// <see cref="TokenSpelling.Of(Token, Text.SourceText)"/> spells a found token.
    /// </summary>
    private string DescribeCurrent() => TokenSpelling.Of(Current, _source);

    /// <summary>
    /// Whether a token can be an <c>IDENTIFIER</c> of the grammar: a name, in backticks or
    /// not, or a soft keyword, which is an ordinary name outside its own context.
    /// </summary>
    internal static bool IsIdentifier(TokenKind kind) =>
        kind == TokenKind.Identifier || Keywords.IsSoft(kind);

    /// <summary>
    /// Whether the token <paramref name="offset"/> places after the current one is an identifier. An <c>infix</c> or <c>extension</c> that
    /// starts a declaration is none, even where a name is due: after an incomplete line,
    /// such as <c>import System.</c>, the declaration on the next one stays whole. A base type
    /// or a property's type named <c>extension</c> may start a line, with the <c>by</c> of its
    /// delegation after it.
    /// </summary>
    private bool IsAtIdentifier(int offset = 0) => Peek(offset).Kind switch
    {
        TokenKind.InfixKeyword => !IsAtInfixOnDeclarationLine(offset),
        TokenKind.ExtensionKeyword => !(IsAtStartOfLine(offset) && ExtendedTypeOffset(offset) is { } typeOffset && Peek(typeOffset).Kind != TokenKind.ByKeyword),
        var kind => IsIdentifier(kind),
    };

    /// <summary>
    /// Expects an identifier (see <see cref="IsAtIdentifier"/>).
    /// </summary>
    private Token ExpectIdentifier(DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
    {
        if (IsAtIdentifier())
            return Advance();

        throw Expected(descriptor, args);
    }

    /// <summary>
    /// Expects a member name after <c>.</c> or <c>?.</c>: an identifier, or any keyword on the line of the
    /// operator. A keyword on a later line starts something else, which the unfinished line leaves
    /// whole.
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

using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

internal sealed partial class Parser
{
    private Token Current => Peek(0);
    private bool IsAtEnd => Current.Kind == TokenKind.EndOfFile;

    private Token Peek(int offset)
    {
        var index = _position + offset;
        if (index < 0 || _tokens.Count == 0)
            return new Token(TokenKind.EndOfFile, new TextSpan(0, 0), null, [], []);
        if (index >= _tokens.Count)
            return _tokens[^1]; // Return EOF
        return _tokens[index];
    }

    private Token Advance()
    {
        var token = Current;
        if (!IsAtEnd)
            _position++;
        return token;
    }

    private bool Check(TokenKind kind) => Current.Kind == kind;

    /// <summary>
    /// True if there is a newline between the token <paramref name="offset"/> places after
    /// the current one and the token before it.
    /// </summary>
    private bool IsAtStartOfLine(int offset = 0) => Peek(offset - 1).IsLastOnLineBefore(Peek(offset));

    /// <summary>
    /// True if the token <paramref name="offset"/> places after the current one, and those between them, are on
    /// the line of the current token.
    /// </summary>
    private bool IsOnLineUpTo(int offset) => !Enumerable.Range(1, offset).Any(IsAtStartOfLine);

    /// <summary>
    /// True if the current token acts as a soft statement terminator: it begins a
    /// new line and the surrounding expression context does not suppress the rule
    /// (e.g. inside <c>(</c> or <c>[</c> so multi-line argument lists / array
    /// literals work).
    /// </summary>
    private bool CurrentIsSoftTerminator(in ExpressionContext ctx) =>
        !ctx.IsSoftTerminatorSuppressed && IsAtStartOfLine();

    /// <summary>
    /// True if the token <paramref name="offset"/> places after the current one is written
    /// against the token before it, with no whitespace or comment between them.
    /// </summary>
    private bool IsAttachedToPrevious(int offset = 0) =>
        _position + offset > 0 && Peek(offset - 1).IsJoinedTo(Peek(offset));

    /// <summary>
    /// True if the tokens from the one <paramref name="offset"/> places after the current
    /// one spell <paramref name="kinds"/> and are written against each other, so they form
    /// one multi-token operator.
    /// </summary>
    private bool CheckSequence(ReadOnlySpan<TokenKind> kinds, int offset = 0)
    {
        for (var i = 0; i < kinds.Length; i++)
        {
            if (Peek(offset + i).Kind != kinds[i] || (i > 0 && !Peek(offset + i - 1).IsJoinedTo(Peek(offset + i))))
                return false;
        }
        return true;
    }

    private Token Expect(TokenKind kind)
    {
        if (Check(kind))
            return Advance();

        throw MissingToken(kind);
    }

    /// <summary>
    /// Reports that <paramref name="kind"/> is due at the current token, and returns the exception to throw.
    /// </summary>
    private AbandonedSyntaxException MissingToken(TokenKind kind)
    {
        if (kind == TokenKind.OpenBrace)
            MissOpenBrace(_position);
        return Error(DiagnosticDescriptors.Parser.ExpectedToken, TokenSpelling.Of(kind), DescribeCurrent());
    }

    private Token Expect(TokenKind kind, DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
    {
        if (Check(kind))
            return Advance();

        throw Error(descriptor, args);
    }

    /// <summary>
    /// Expects <paramref name="kind"/> to follow <paramref name="construct"/>, reporting
    /// <see cref="DiagnosticDescriptors.Parser.ExpectedTokenAfter"/> with the token's spelling otherwise.
    /// </summary>
    private Token ExpectAfter(TokenKind kind, string construct)
    {
        if (Check(kind))
            return Advance();

        if (kind == TokenKind.OpenBrace)
            MissOpenBrace(_position);
        throw Error(DiagnosticDescriptors.Parser.ExpectedTokenAfter, TokenSpelling.Of(kind), construct);
    }

    /// <summary>
    /// Whether the body a <c>{</c> opened ends at the current token: at a <c>}</c>, at the
    /// end of the interpolation the body is in, or at the end of the file.
    /// </summary>
    private bool IsAtBodyEnd => IsAtEnd || Current.Kind is TokenKind.CloseBrace or TokenKind.InterpolationEnd;

    /// <summary>
    /// Expects the <c>}</c> that closes a body. An interpolation ends before a <c>}</c>
    /// opened inside it only where the lexer cut off its string, and reported that one or
    /// one inside it, so the missing <c>}</c> abandons the construct with no error of its
    /// own. Elsewhere it is reported, as missing after <paramref name="construct"/> when
    /// that is given.
    /// </summary>
    private Token ExpectCloseBrace(string? construct = null)
    {
        if (Check(TokenKind.InterpolationEnd))
        {
            Debug.Assert(Current.Span.Length == 0, "A written '}' closed an interpolation with a body open in it.");
            _lastErrorStart = Current.Span.Start;
        }

        return construct is null ? Expect(TokenKind.CloseBrace) : ExpectAfter(TokenKind.CloseBrace, construct);
    }

    /// <summary>
    /// Describes the current token for a diagnostic, as
    /// <see cref="TokenSpelling.Of(Token, Text.SourceText)"/> spells a found token.
    /// </summary>
    private string DescribeCurrent() => TokenSpelling.Of(Current, _lexer.Source);

    /// <summary>
    /// Whether a token can be an <c>IDENTIFIER</c> of the grammar: a name, in backticks or
    /// not, or a soft keyword, which is an ordinary name outside its own context.
    /// </summary>
    internal static bool IsIdentifier(TokenKind kind) =>
        kind is TokenKind.Identifier or (>= TokenKind.ByKeyword and <= TokenKind.VarargKeyword);

    /// <summary>
    /// Whether the current token is an identifier. An <c>infix</c> or <c>extension</c> that
    /// starts a declaration is none, even where a name is due: after an incomplete line,
    /// such as <c>import System.</c>, the declaration on the next one stays whole. A base type
    /// or a property's type named <c>extension</c> may start a line, with the <c>by</c> of its
    /// delegation after it.
    /// </summary>
    private bool IsAtIdentifier() => Current.Kind switch
    {
        TokenKind.InfixKeyword => !IsAtInfixOnDeclarationLine(),
        TokenKind.ExtensionKeyword => !(IsAtStartOfLine() && ExtendedTypeOffset() is { } offset && Peek(offset).Kind != TokenKind.ByKeyword),
        var kind => IsIdentifier(kind),
    };

    internal static bool IsHardKeyword(TokenKind kind) =>
        kind is >= TokenKind.AbstractKeyword and <= TokenKind.WhileKeyword;

    /// <summary>
    /// Expects an identifier (see <see cref="IsAtIdentifier"/>). A hard keyword that is meant as the name, because one
    /// of <paramref name="next"/> follows it (see <see cref="IsAtKeywordForName"/>), is reported and taken for it.
    /// </summary>
    private Token ExpectIdentifier(ReadOnlySpan<TokenKind> next, DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
    {
        if (IsAtKeywordForName(next))
            DeclareKeyword();

        if (IsAtIdentifier())
            return Advance();

        throw Error(descriptor, args);
    }

    /// <summary>
    /// Expects a member name after <c>.</c> or <c>?.</c>: an identifier, or any keyword on the line of the
    /// operator (rule 5.5.8). A keyword on a later line starts something else, which the unfinished line leaves
    /// whole.
    /// </summary>
    private Token ExpectMemberName(DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
    {
        if (IsAtStartOfLine() ? IsAtIdentifier() : IsIdentifier(Current.Kind) || IsHardKeyword(Current.Kind))
            return Advance();

        throw Error(descriptor, args);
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

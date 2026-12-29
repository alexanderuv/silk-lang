using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

// Nothing calls this code any more. It is deleted from its callers down, so until then it has fields that nobody sets and comments
// that name deleted methods.
#pragma warning disable CS0169, CS0414, CS0419, CS0649, CS1574

namespace Silk.Compiler.Syntax;

/// <summary>
/// The body of an <c>if</c>, a loop or a <c>try</c> without its <c>{</c>. It is an error, but the statement stays
/// whole, with the rest of its line or the lines after it as the body.
/// </summary>
internal sealed partial class Parser
{
    /// <summary>
    /// How deep bodies without braces are parsed in each other. Skipping what is deeper keeps broken code from
    /// taking more time or stack than its size.
    /// </summary>
    private const int MaxUnbracedDepth = 32;

    /// <summary>
    /// The error of the last body without its <c>{</c> in the statement being parsed, or <see langword="null"/>
    /// if it has none. Those in the braces of a block or lambda in it do not count.
    /// </summary>
    private string? _unbracedBodyError;

    /// <summary>
    /// Whether the rest of a header's line that is being tried as its body (<see cref="ParseRestOfHeaderLine"/>) has
    /// a body without braces on the next lines, as in <c>if a if b</c>.
    /// </summary>
    private bool _isHeaderLineLeft;

    /// <summary>
    /// Reports that the <c>{</c> of a body is due at the current token, unless that of another header on its line
    /// was already missing in the same statement, as in <c>if a if b Print(1)</c>.
    /// </summary>
    /// <returns>The exception that abandons the statement.</returns>
    private AbandonedSyntaxException MissingBody()
    {
        var previous = _missingOpenBrace;
        if (previous < _topLevelStart || previous >= _position || IsAtStartOfLine(previous - _position) || !IsSameLineAndStatement())
            return MissingToken(TokenKind.OpenBrace);

        MissOpenBrace(_position);
        return new AbandonedSyntaxException(new Diagnostic(
            DiagnosticDescriptors.Parser.ExpectedToken, Current.Span, [], TokenSpelling.Of(TokenKind.OpenBrace), DescribeCurrent()).Message);

        bool IsSameLineAndStatement()
        {
            var depth = 0;
            for (var offset = previous - _position; offset < 0; offset++)
            {
                var kind = Peek(offset).Kind;
                depth += kind == TokenKind.OpenBrace ? 1 : kind == TokenKind.CloseBrace ? -1 : 0;
                if (kind == TokenKind.Semicolon || depth < 0 || IsAtStartOfLine(offset + 1))
                    return false;
            }

            return true;
        }
    }

    /// <summary>
    /// Whether the statement from token <paramref name="start"/> up to the current token, on the line of
    /// <paramref name="owner"/>, is the whole body of <paramref name="owner"/>. It is not when other text follows it
    /// on the line, or when a <c>{</c> starts the line right after it, which is then the one that is due, unless a header
    /// in the statement has its body on later lines (<see cref="_isHeaderLineLeft"/>). A call with a trailing lambda is
    /// no body after a condition, as in <c>if a Foo() { }</c>, because its <c>{</c> may be the one that is due. When
    /// <paramref name="owner"/> <paramref name="isInOther"/> body on that line, the clause that follows may be of the
    /// other one.
    /// </summary>
    private bool IsAtEndOfRestOfLine(Token owner, int start, bool isInOther)
    {
        var first = _tokens[start].Kind;
        var isPlainExpression = !IsHardKeyword(first) || first is TokenKind.SelfKeyword or TokenKind.SuperKeyword;
        if (HasHeader(owner) && isPlainExpression && Peek(-1).Kind == TokenKind.CloseBrace)
            return false;
        if (Check(TokenKind.OpenBrace) && IsAtStartOfLine() && !_isHeaderLineLeft)
            return false;

        return Check(TokenKind.Semicolon)
            || IsAtBodyEnd
            || IsAtStartOfLine()
            || IsAfterUnbracedBody(owner)
            || (isInOther && Current.Kind is TokenKind.ElseKeyword or TokenKind.CatchKeyword or TokenKind.FinallyKeyword
                or TokenKind.WhileKeyword);
    }

    /// <summary>
    /// Whether the current token, where the body of <paramref name="owner"/> is due on its line, is a word that Silk does
    /// not have there and starts no body: a name alone on the rest of the line, as in <c>if a then</c>, a name with
    /// another operand after it, as in <c>if a and (b)</c> or <c>if a then -1</c>, or a <c>do</c> after a condition, as
    /// in <c>while a do F()</c>. If that <c>do</c> were a loop, a <c>while</c> on the next line would be taken for its end.
    /// </summary>
    private bool IsAtStrayWord(Token owner)
    {
        if (Check(TokenKind.DoKeyword))
            return HasHeader(owner);
        if (!IsIdentifier(Current.Kind))
            return false;

        if (IsAtStartOfLine(1))
        {
            _position++;
            var isAlone = !IsAtLineContinuation();
            _position--;
            return isAlone;
        }

        return HasHeader(owner) && !IsAttachedToPrevious(1) && Peek(1).Kind switch
        {
            TokenKind.OpenParen or TokenKind.OpenBracket => true,
            TokenKind.Plus or TokenKind.Minus or TokenKind.Dot => IsAttachedToPrevious(2) && Peek(2).Kind != TokenKind.Equals,
            _ => false,
        };
    }

    /// <summary>
    /// Whether a condition or other text comes between <paramref name="owner"/> and its body. After an <c>else</c>, one
    /// may be meant whose <c>if</c> is missing.
    /// </summary>
    private static bool HasHeader(Token owner)
        => owner.Kind is not (TokenKind.DoKeyword or TokenKind.TryKeyword or TokenKind.FinallyKeyword);

    /// <summary>
    /// Whether the current token, right after a statement on its line, can follow the body without braces of
    /// <paramref name="owner"/>: it is the next clause, or goes on with the brackets that the whole statement is in.
    /// </summary>
    private bool IsAfterUnbracedBody(Token owner)
        => IsAtNextClause(owner)
            || (Current.Kind is TokenKind.CloseParen or TokenKind.CloseBracket or TokenKind.Comma && IsInBracketsOfStatement);

    /// <summary>
    /// Whether brackets are open here that the statement or member around the current token opened.
    /// </summary>
    private bool IsInBracketsOfStatement => BracketDepth > Brackets.DepthAt(_body.Construct);

    /// <summary>
    /// Whether the current token starts what follows the body of <paramref name="owner"/> in its statement: the
    /// <c>else</c> of an <c>if</c>, a <c>catch</c> or <c>finally</c>, or the <c>while</c> of a <c>do</c>.
    /// </summary>
    private bool IsAtNextClause(Token owner) => owner.Kind switch
    {
        TokenKind.IfKeyword => Check(TokenKind.ElseKeyword) && !IsArrowNext(offset: 1),
        TokenKind.TryKeyword or TokenKind.CatchKeyword => Current.Kind is TokenKind.CatchKeyword or TokenKind.FinallyKeyword,
        TokenKind.DoKeyword => Check(TokenKind.WhileKeyword) && !IsAtLoopInDo(owner),
        _ => false,
    };

    /// <summary>
    /// Whether the <c>while</c> at the current token is a loop in the body without braces of <paramref name="owner"/>, a
    /// <c>do</c>, and does not end it: it starts a line in the body, and has a body of its own, in braces or on
    /// a line that is indented deeper.
    /// </summary>
    private bool IsAtLoopInDo(Token owner)
    {
        if (!IsAtStartOfLine() || !IsIndentedUnder(owner))
            return false;

        var offset = 1;
        while (!IsAtStartOfLine(offset) && Peek(offset).Kind is not (TokenKind.OpenBrace or TokenKind.EndOfFile))
            offset++;
        return Peek(offset).Kind == TokenKind.OpenBrace
            || (Peek(offset).Kind != TokenKind.EndOfFile && IndentationOf(Peek(offset)) > IndentationOf(Current));
    }

    /// <summary>
    /// Whether the current token starts another statement of the body without braces of <paramref name="owner"/>, on a
    /// new line or after a <c>;</c> (<see cref="IsInLinesOfBody"/>). A <c>{</c> may be the one that is due. Among the
    /// members of a type, no declaration does so, except a <c>let</c> or <c>var</c>.
    /// </summary>
    /// <param name="owner">The keyword that the body belongs to.</param>
    /// <param name="indentation">The indentation of the first line of the body, if it has one.</param>
    private bool IsAtLineOfBody(Token owner, int? indentation)
        => IsInLinesOfBody(owner, indentation)
            && CanStartStatement()
            && !Check(TokenKind.OpenBrace)
            && !(_body.Kind == BodyKind.Members
                && Current.Kind is not (TokenKind.LetKeyword or TokenKind.VarKeyword)
                && IsAtDeclarationStart())
            && !IsAtNextClause(owner)
            && !IsAtNextEntry();

    /// <summary>
    /// Whether a statement at the current token is in the body without braces of <paramref name="owner"/>:
    /// <list type="bullet">
    /// <item>on a line that is indented deeper than that of <paramref name="owner"/>, also after a <c>;</c></item>
    /// <item>in the body of a <c>do</c> up to its <c>while</c>, after a <c>;</c> or on lines that are not indented</item>
    /// <item>
    /// where nothing else can be, in brackets, in an entry of a <c>when</c>, or after a <c>;</c> on the line of a member.
    /// It is in the outermost body without braces there.
    /// </item>
    /// </list>
    /// </summary>
    private bool IsInLinesOfBody(Token owner, int? indentation)
    {
        var isDo = owner.Kind == TokenKind.DoKeyword;
        var isOutermost = _body.UnbracedDepth == _body.OuterUnbracedDepth + 1;
        var isAlone = isOutermost && (IsInBracketsOfStatement || _body.Kind == BodyKind.WhenEntries);
        if (IsAtStartOfLine())
            return IsIndentedUnder(owner) || isAlone || (isDo && indentation <= IndentationOf(owner));

        return Peek(-1).Kind == TokenKind.Semicolon
            && (indentation > IndentationOf(owner)
                || isDo
                || isAlone
                || (isOutermost && _body.Kind == BodyKind.Members && !IsAtDeclarationStart()));
    }

    /// <summary>
    /// Whether the current token starts the next entry of the <c>when</c> whose entry is being parsed.
    /// </summary>
    private bool IsAtNextEntry()
        => _entryBodyDepth is { } depth && depth == BracketDepth && !IsAtDeclarationStart() && LeadsToArrow(_position);

    private bool IsIndentedUnder(Token owner) => IndentationOf(Current) > IndentationOf(owner);
}

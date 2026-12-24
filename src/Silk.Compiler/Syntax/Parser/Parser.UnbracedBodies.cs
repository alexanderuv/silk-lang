using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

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
    /// Parses the condition, or the expression that a loop iterates over, and the body of the statement that has
    /// <paramref name="owner"/>, its keyword. When text that is no body follows the expression, as in
    /// <c>if a = 1</c>, that text may be the rest of it, so it is unknown.
    /// </summary>
    private (Expression Condition, Block Body) ParseConditionAndBody(Token owner)
    {
        var start = _position;
        var condition = ParseConditionExpression();
        var end = _position;
        var body = ParseBody(owner);
        if (body is { OpenBrace: null, Statements: [ExpressionStatement { Expression: ErrorExpression text }, ..] }
            && text.Span.Start == _tokens[end].Span.Start
            && !IsAtStartOfLine(end - _position))
        {
            var span = TextSpan.FromBounds(_tokens[start].Span.Start, _tokens[end - 1].Span.End);
            condition = new ErrorExpression(span, text.Message, [.. _tokens.GetRange(start, end - start)]);
        }

        return (condition, body);
    }

    /// <summary>
    /// Parses the body of the statement or clause that has <paramref name="owner"/>, its keyword. Without a
    /// <c>{</c>, which is reported, it is the statement on the rest of the line, or else on the next one, with the
    /// lines after it that are indented deeper than the line of <paramref name="owner"/> (<see cref="IsInLinesOfBody"/>).
    /// Those lines are no part of it after a jump on the line of <paramref name="owner"/>, as in <c>if a return</c>,
    /// because they would never run. When neither can be a body, the statement is abandoned.
    /// </summary>
    private Block ParseBody(Token owner)
    {
        if (Check(TokenKind.OpenBrace))
            return ParseBlock(owner);

        var error = MissingBody();
        if (_body.UnbracedDepth == MaxUnbracedDepth)
            throw error;

        var outer = _body;
        _body = _body with { UnbracedDepth = _body.UnbracedDepth + 1 };
        List<BrokenStatement> broken = [];
        var statements = ImmutableArray.CreateBuilder<Statement>();
        var semicolons = ImmutableArray.CreateBuilder<Token>();

        int? indentation = null;
        var isOnNextLine = IsAtStartOfLine();
        if (isOnNextLine ? !IsAtBodyOnNextLine(owner) : !ParseRestOfHeaderLine(owner, error.Message, statements))
            throw error;

        // An error in the lines is recovered from in them. A member or declaration has no statements around it to
        // do that, so there it abandons the whole of it.
        if (_body.Kind != BodyKind.Members)
            _body = _body with { IsOnHeaderLine = false };
        var hasNoJump = isOnNextLine || statements[^1] is not ExpressionStatement
        {
            Expression: ReturnExpression or ThrowExpression or BreakExpression or ContinueExpression,
        };
        TakeSemicolonOfBody(owner, indentation, semicolons);
        while (isOnNextLine || (hasNoJump && IsAtLineOfBody(owner, indentation)))
        {
            if (IsAtStartOfLine())
            {
                // Errors on the next lines are reported, so those lines are not read again as something else.
                _isHeaderLineLeft |= outer.IsOnHeaderLine;
                indentation ??= IndentationOf(Current);
            }

            isOnNextLine = false;
            if (_body.Kind == BodyKind.Members)
                statements.Add(ParseStatement());
            else
                ParseStatementOf(statements, broken, owner);

            // A '}' as deep as the lines belongs to one of their statements.
            while (Check(TokenKind.CloseBrace) && IsAtStartOfLine() && IsIndentedUnder(owner)
                && TakeCloseBraceOf(broken, statements, semicolons))
            {
            }

            TakeSemicolonOfBody(owner, indentation, semicolons);
        }

        AddBodies(broken, statements);
        _body = outer with { IsOnHeaderLine = outer.IsOnHeaderLine && !_isHeaderLineLeft };
        _unbracedBodyError = error.Message;

        // The '}' of an interpolation may be meant as that of this body, or the string that it is in is cut off here.
        if (Check(TokenKind.InterpolationEnd))
            throw error;

        if (Check(TokenKind.CloseBrace) && IsExtraCloseBrace(IndentationOfOwner(_body)))
        {
            // It belongs to this statement or one around it, and the braces of a type or a 'when' would take it for
            // their own. In a block, the statements take it (TakeCloseBraceOf), and it is no error before that.
            if (_body.Kind != BodyKind.Statements)
                throw error;
            _lastErrorStart = Current.Span.Start;
        }

        return new Block(null, statements.ToImmutable(), semicolons.ToImmutable(), null);
    }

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
    /// Parses the rest of the line of <paramref name="owner"/>, where its <c>{</c> is due, as its body. When it is no
    /// whole statement (<see cref="IsAtEndOfRestOfLine"/>), as the <c>then</c> of <c>if a then</c>, it is an error
    /// statement with <paramref name="message"/>, if the body or the next clause follows on the next line. No line but
    /// that of <paramref name="owner"/> is parsed twice, so that the time stays linear.
    /// </summary>
    /// <returns>Whether the statement goes on after it. If not, nothing was taken.</returns>
    private bool ParseRestOfHeaderLine(Token owner, string message, ImmutableArray<Statement>.Builder statements)
    {
        var start = _position;

        // One in the rest of another's line leaves the error to that one, so that each line is tried only once.
        if (_body.IsOnHeaderLine)
            return ParseStatementOnLine(isInOther: true);

        var (body, nesting, errors, taken, wasLineLeft) = (_body, _nesting, _diagnostics.Count, _takenCloseBraces.Count, _isHeaderLineLeft);
        _body = _body with { IsOnHeaderLine = true };
        _isHeaderLineLeft = false;
        try
        {
            // What follows on a later line is reported after the statement.
            if (ParseStatementOnLine(isInOther: false) || _isHeaderLineLeft)
            {
                _body = body;
                return true;
            }
        }
        catch (AbandonedSyntaxException abandoned) when (!_isHeaderLineLeft && RecoversFrom(abandoned, RecoveryScope.Statement))
        {
        }
        finally
        {
            _isHeaderLineLeft = wasLineLeft;
        }

        // The errors in it may only come from the '{', so none of them is reported.
        _diagnostics.Truncate(errors);
        (_body, _nesting, _lastErrorStart) = (body, nesting, _tokens[start].Span.Start);
        statements.Clear();
        for (var offset = start + 1 - _position; offset < 0; offset++)
        {
            // It goes on in brackets or after an operator. All of it is skipped with the statement.
            if (IsAtStartOfLine(offset))
                return false;
        }

        _position = start;
        if (_takenCloseBraces.Count > taken)
            _takenCloseBraces.RemoveWhere(position => position >= start);
        return SkipRestOfHeaderLine(owner, message, statements);

        bool ParseStatementOnLine(bool isInOther)
        {
            if (!CanStartStatement() || IsAtStrayWord(owner))
                return false;

            statements.Add(ParseStatement());
            return IsAtEndOfRestOfLine(owner, start, isInOther);
        }
    }

    /// <summary>
    /// Whether the statement from token <paramref name="start"/> up to the current token, on the line of
    /// <paramref name="owner"/>, is the whole body of <paramref name="owner"/>. It is not when other text follows it
    /// on the line. A call with a trailing lambda is no body after a condition, as in <c>if a Foo() { }</c>, because
    /// its <c>{</c> may be the one that is due. When <paramref name="owner"/> <paramref name="isInOther"/> body on that
    /// line, the clause that follows may be of the other one.
    /// </summary>
    private bool IsAtEndOfRestOfLine(Token owner, int start, bool isInOther)
    {
        var first = _tokens[start].Kind;
        var isPlainExpression = !IsHardKeyword(first) || first is TokenKind.SelfKeyword or TokenKind.SuperKeyword;
        if (HasHeader(owner) && isPlainExpression && Peek(-1).Kind == TokenKind.CloseBrace)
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
    /// another operand after it, as in <c>if a and (b)</c> or <c>if a then -1</c>, or a <c>do</c> alone or before a
    /// <c>{</c>, as in <c>while a do { }</c>.
    /// </summary>
    private bool IsAtStrayWord(Token owner)
    {
        if (Check(TokenKind.DoKeyword))
            return owner.Kind is TokenKind.IfKeyword or TokenKind.WhileKeyword or TokenKind.ForKeyword
                && (IsAtStartOfLine(1) || Peek(1).Kind == TokenKind.OpenBrace);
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
    private bool IsInBracketsOfStatement => BracketDepth > BracketDepthAt(_body.Construct);

    /// <summary>
    /// Skips the rest of the line of <paramref name="owner"/> as an error statement, when it has no braces and the
    /// next line goes on with the body or the next clause.
    /// </summary>
    /// <returns>Whether it was skipped.</returns>
    private bool SkipRestOfHeaderLine(Token owner, string message, ImmutableArray<Statement>.Builder statements)
    {
        if (IsAtBodyEnd)
            return false;

        var start = _position;
        do
        {
            Advance();
        }
        while (!IsAtStartOfLine() && !IsAtBodyEnd
            && Current.Kind is not (TokenKind.OpenBrace or TokenKind.Semicolon or TokenKind.InterpolationStart));

        if (IsAtStartOfLine() && BracketDepth == BracketDepthAt(start)
            && (IsAtNextClause(owner) || IsAtLineOfBody(owner, indentation: null)))
        {
            statements.Add(new ExpressionStatement(new ErrorExpression(SpanFrom(start), message, TokensFrom(start)), null));
            return true;
        }

        _position = start;
        return false;
    }

    /// <summary>
    /// Takes the <c>;</c> at the current token into the body without braces of <paramref name="owner"/>, when the
    /// statement goes on after it, as in <c>if a Print(1); else Print(2)</c>.
    /// </summary>
    private void TakeSemicolonOfBody(Token owner, int? indentation, ImmutableArray<Token>.Builder semicolons)
    {
        if (!Check(TokenKind.Semicolon))
            return;

        var semicolon = Advance();
        if (IsAtNextClause(owner) || IsAtLineOfBody(owner, indentation))
            semicolons.Add(semicolon);
        else
            _position--;
    }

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
    /// Whether the current token, at the start of the line after the header of <paramref name="owner"/>, starts its
    /// body. A declaration does so only when it is indented deeper: as the only statement of a body, it is of no use.
    /// </summary>
    private bool IsAtBodyOnNextLine(Token owner)
        => IsAtLineOfBody(owner, indentation: null)
            || (_body.Kind != BodyKind.Members
                && CanStartStatement()
                && !IsAtDeclarationStart()
                && !IsAtNextClause(owner)
                && !IsAtNextEntry());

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
            return IsIndentedUnder(owner)
                || (isDo && indentation <= IndentationOf(owner))
                || (isAlone && !IsAtDeclarationStart());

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

    private bool CanStartStatement() => CanStartExpression() || IsAtDeclarationStart();

    private bool IsIndentedUnder(Token owner) => IndentationOf(Current) > IndentationOf(owner);
}

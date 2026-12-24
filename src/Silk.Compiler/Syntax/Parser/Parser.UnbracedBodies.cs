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
    /// <c>{</c>, which is reported, it is the rest of the line, or the statement on the next one, with the lines
    /// after it that are indented deeper than the line of <paramref name="owner"/>. When neither can be a body,
    /// the statement is abandoned.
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

        var isIndented = false;
        var isOnNextLine = IsAtStartOfLine();
        if (isOnNextLine ? !IsAtBodyOnNextLine(owner) : !ParseRestOfHeaderLine(owner, error.Message, statements))
            throw error;

        // An error in the lines is recovered from in them. A member or declaration has no statements around it to
        // do that, so there it abandons the whole of it.
        if (_body.Kind != BodyKind.Members)
            _body = _body with { IsOnHeaderLine = false };
        var mayGoOn = isOnNextLine || statements[^1] is not ExpressionStatement
        {
            Expression: ReturnExpression or ThrowExpression or BreakExpression or ContinueExpression,
        };
        TakeSemicolonOfBody(owner, isIndented, semicolons);
        while (isOnNextLine || (mayGoOn && IsAtLineOfBody(owner, isIndented)))
        {
            isIndented |= IsIndentedUnder(owner);
            isOnNextLine = false;
            if (_body.Kind == BodyKind.Members)
                statements.Add(ParseStatement());
            else
                ParseStatementOf(statements, broken, owner);

            // A '}' as deep as the lines belongs to one of their statements.
            while (isIndented && Check(TokenKind.CloseBrace) && IsAtStartOfLine() && IsIndentedUnder(owner)
                && TakeCloseBraceOf(broken, statements, semicolons))
            {
            }

            TakeSemicolonOfBody(owner, isIndented, semicolons);
        }

        AddBodies(broken, statements);
        _body = outer;
        _unbracedBodyError = error.Message;

        // The rest of the statement is cut off with the string that it is in, which is already reported.
        if (Check(TokenKind.InterpolationEnd) && Current.Span.Length == 0)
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
    /// Reports that the <c>{</c> of a body is due at the current token, unless one was already missing before it
    /// on its line in the same statement, as in <c>if a if b Print(1)</c>.
    /// </summary>
    /// <returns>The exception that abandons the statement.</returns>
    private AbandonedSyntaxException MissingBody()
    {
        var previous = _missingOpenBrace;
        if (previous < _topLevelStart || previous >= _position || !IsSameLineAndStatement())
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
    /// statement with <paramref name="message"/>, if the body or the next clause follows on the next line.
    /// </summary>
    /// <returns>Whether the statement goes on after it. If not, nothing was taken.</returns>
    private bool ParseRestOfHeaderLine(Token owner, string message, ImmutableArray<Statement>.Builder statements)
    {
        var start = _position;

        // One in the rest of another's line leaves the error to that one, so that each line is tried only once.
        if (_body.IsOnHeaderLine)
            return ParseStatementOnLine(isInOther: true);

        var (body, nesting, errors, taken) = (_body, _nesting, _diagnostics.Count, _takenCloseBraces.Count);
        _body = _body with { IsOnHeaderLine = true };
        try
        {
            if (ParseStatementOnLine(isInOther: false))
            {
                _body = body;
                return true;
            }
        }
        catch (AbandonedSyntaxException abandoned) when (RecoversFrom(abandoned, RecoveryScope.Statement))
        {
        }

        // The errors in it may only come from the '{', so none of them is reported.
        _diagnostics.Truncate(errors);
        (_position, _body, _nesting, _lastErrorStart) = (start, body, nesting, _tokens[start].Span.Start);
        if (_takenCloseBraces.Count > taken)
            _takenCloseBraces.RemoveWhere(position => position >= start);
        statements.Clear();
        return SkipRestOfHeaderLine(owner, message, statements);

        bool ParseStatementOnLine(bool isInOther)
        {
            if (!CanStartStatement())
                return false;

            statements.Add(ParseStatement());
            return IsAtEndOfRestOfLine(owner, start, isInOther);
        }
    }

    /// <summary>
    /// Whether the current token ends the statement from token <paramref name="start"/> on, on the line of
    /// <paramref name="owner"/>, and that statement can be its body. A name alone on the rest of the line is none,
    /// but a word such as <c>then</c>. Neither is a call with a trailing lambda, as in <c>if a then { }</c>,
    /// after a header, because its <c>{</c> may be the one that is due. When the statement of <paramref name="owner"/>
    /// <paramref name="isInOther"/> body on that line, the next clause may be of the other one.
    /// </summary>
    private bool IsAtEndOfRestOfLine(Token owner, int start, bool isInOther)
    {
        var first = _tokens[start].Kind;
        if (_position == start + 1 && IsIdentifier(first) && IsAtStartOfLine())
            return false;

        var hasHeader = owner.Kind is not (TokenKind.DoKeyword or TokenKind.TryKeyword or TokenKind.FinallyKeyword);
        var isPlainExpression = !IsHardKeyword(first) || first is TokenKind.SelfKeyword or TokenKind.SuperKeyword;
        if (hasHeader && isPlainExpression && Peek(-1).Kind == TokenKind.CloseBrace)
            return false;

        return Check(TokenKind.Semicolon)
            || IsAtBodyEnd
            || IsAtStartOfLine()
            || IsAfterUnbracedBody(owner)
            || (isInOther && Current.Kind is TokenKind.ElseKeyword or TokenKind.CatchKeyword or TokenKind.FinallyKeyword
                or TokenKind.WhileKeyword);
    }

    /// <summary>
    /// Whether the current token, right after a statement on its line, can follow the body without braces of
    /// <paramref name="owner"/>: it is the next clause, or goes on with the brackets that the whole statement is in.
    /// </summary>
    private bool IsAfterUnbracedBody(Token owner)
        => IsAtNextClause(owner)
            || (Current.Kind is TokenKind.CloseParen or TokenKind.CloseBracket or TokenKind.Comma && IsInBracketsOfStatement);

    /// <summary>
    /// Whether brackets are open here that a statement or member around the current token opened.
    /// </summary>
    private bool IsInBracketsOfStatement => BracketDepth > BracketDepthAt(_body.First);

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
            && (IsAtNextClause(owner) || IsAtLineOfBody(owner, isIndented: false)))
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
    private void TakeSemicolonOfBody(Token owner, bool isIndented, ImmutableArray<Token>.Builder semicolons)
    {
        if (!Check(TokenKind.Semicolon))
            return;

        var semicolon = Advance();
        if (IsAtNextClause(owner) || IsAtLineOfBody(owner, isIndented))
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
        => IsAtLineOfBody(owner, isIndented: false)
            || (_body.Kind != BodyKind.Members
                && CanStartStatement()
                && !IsAtDeclarationStart()
                && !IsAtDeclarationWithoutKeyword()
                && !IsAtNextClause(owner)
                && !IsAtNextEntry());

    /// <summary>
    /// Whether the current token starts another statement of the body without braces of <paramref name="owner"/>: it is
    /// on a line that is indented deeper than that of <paramref name="owner"/>, at the start or, if the body
    /// <paramref name="isIndented"/> so, after a <c>;</c>. In brackets, nothing else can be on such a line, so any
    /// indentation will do, unless the line may be of another body without braces around this one. A <c>{</c> there
    /// may be the one that is due. Among the members of a type, neither an accessor nor a declaration other than a
    /// <c>let</c> or <c>var</c> does so.
    /// </summary>
    private bool IsAtLineOfBody(Token owner, bool isIndented)
        => (IsAtStartOfLine()
                ? IsIndentedUnder(owner)
                    || (IsInBracketsOfStatement && _body.UnbracedDepth == _body.OuterUnbracedDepth + 1 && !IsAtDeclarationStart())
                : isIndented && Peek(-1).Kind == TokenKind.Semicolon)
            && CanStartStatement()
            && !Check(TokenKind.OpenBrace)
            && !(_body.Kind == BodyKind.Members
                && Current.Kind is not (TokenKind.LetKeyword or TokenKind.VarKeyword)
                && (IsAtDeclarationStart() || IsAtDeclarationWithoutKeyword() || IsAtAccessor()))
            && !IsAtNextClause(owner)
            && !IsAtNextEntry();

    /// <summary>
    /// Whether the current token starts the next entry of the <c>when</c> whose entry is being parsed.
    /// </summary>
    private bool IsAtNextEntry()
        => _entryBodyDepth is { } depth && depth == BracketDepth && !IsAtDeclarationStart() && LeadsToArrow(_position);

    /// <summary>
    /// Whether the current token can start a statement. A member after a missing <c>}</c> is none.
    /// </summary>
    private bool CanStartStatement() => (CanStartExpression() || IsAtDeclarationStart()) && !IsAtMemberAfterMissingCloseBrace();

    private bool IsIndentedUnder(Token owner) => IndentationOf(Current) > IndentationOf(owner);
}

using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;

namespace Silk.Compiler.Lexer;

internal sealed class Lexer(SourceText source)
{
    private int _position;

    private enum LexerMode { Normal, InInterpolatedString, InInterpolatedRawString, InExpression }
    private readonly Stack<LexerMode> _modeStack = new([LexerMode.Normal]);
    private readonly Stack<Interpolation> _interpolations = new();
    private readonly Queue<Token> _pendingTokens = new();

    /// <summary>Where the last unterminated string was cut off, or -1 before there is one.</summary>
    private int _lastCutOff = -1;

    /// <summary>An open <c>${ … }</c>.</summary>
    /// <param name="BraceDepth">How many braces are open in it, its own included.</param>
    /// <param name="InRawString">Whether its string is raw, and so may span lines.</param>
    private readonly record struct Interpolation(int BraceDepth, bool InRawString);

    public SourceText Source { get; } = source;

    public DiagnosticBag Diagnostics { get; } = new();

    private char Current => _position < Source.Length ? Source[_position] : '\0';
    private char Peek(int offset = 1) => _position + offset < Source.Length ? Source[_position + offset] : '\0';
    private bool IsAtEnd => _position >= Source.Length;
    private LexerMode CurrentMode => _modeStack.TryPeek(out var mode) ? mode : LexerMode.Normal;

    /// <summary>Whether a line break ends the interpolation here together with its string.</summary>
    private bool InSingleLineInterpolation
        => CurrentMode == LexerMode.InExpression && !_interpolations.Peek().InRawString;

    public IEnumerable<Token> Tokenize()
    {
        Token token;
        do
        {
            token = NextToken();
            yield return token;
        } while (token.Kind != TokenKind.EndOfFile);
    }

    public Token NextToken()
    {
        if (_pendingTokens.Count > 0)
            return _pendingTokens.Dequeue();

        var leadingTrivia = CurrentMode == LexerMode.Normal ? ScanTrivia(leading: true) : [];

        var tokenStart = _position;
        var kind = TokenKind.Invalid;
        object? value = null;

        // A string or interpolation still open at the end of the file is ended by its own scanner.
        if (CurrentMode is LexerMode.InInterpolatedString or LexerMode.InInterpolatedRawString)
        {
            return ScanInterpolatedStringContent(raw: CurrentMode == LexerMode.InInterpolatedRawString);
        }
        else if (CurrentMode == LexerMode.InExpression)
        {
            return ScanExpressionToken();
        }
        else if (IsAtEnd)
        {
            kind = TokenKind.EndOfFile;
        }
        else if (IsIdentifierStart(Current))
        {
            (kind, value) = ScanIdentifierOrKeyword();
        }
        else if (Current == '`')
        {
            (kind, value) = ScanEscapedIdentifier();
        }
        else if (char.IsDigit(Current))
        {
            (kind, value) = ScanNumber();
        }
        else if (Current == '"')
        {
            return ScanStringOrInterpolatedString();
        }
        else if (Current == '\'')
        {
            (kind, value) = ScanCharacter();
        }
        else if (Current == '/' && Peek() == '*')
        {
            kind = ScanUnterminatedBlockComment();
        }
        else
        {
            kind = ScanOperatorOrPunctuation();
            if (kind == TokenKind.Invalid)
                SkipInvalidCharacter();
        }

        var tokenSpan = new TextSpan(tokenStart, _position - tokenStart);
        var trailingTrivia = CurrentMode == LexerMode.Normal ? ScanTrivia(leading: false) : [];

        return new Token(kind, tokenSpan, value, leadingTrivia, trailingTrivia);
    }

    private Token ScanStringOrInterpolatedString(ImmutableArray<SyntaxTrivia> leadingTrivia = default)
    {
        if (leadingTrivia.IsDefault)
            leadingTrivia = [];

        var start = _position;

        // A raw string is one token, unless something is interpolated in it.
        if (Peek() == '"' && Peek(2) == '"')
        {
            if (RawStringHasInterpolation(start + 3))
            {
                _position += 3;
                _modeStack.Push(LexerMode.InInterpolatedRawString);
                return new Token(TokenKind.StringStart, new TextSpan(start, 3), null, leadingTrivia, []);
            }

            _position++; // Skip the first "
            var (kind, value) = ScanRawString(start);
            var span = new TextSpan(start, _position - start);
            var trailingTrivia = ScanTrivia(leading: false);
            return new Token(kind, span, value, leadingTrivia, trailingTrivia);
        }

        _position++; // Skip opening "
        _modeStack.Push(LexerMode.InInterpolatedString);
        var startSpan = new TextSpan(start, 1);
        return new Token(TokenKind.StringStart, startSpan, null, leadingTrivia, []);
    }

    /// <summary>
    /// Whether something is interpolated in a raw string. That always starts before any <c>"""</c> nested in it, so the
    /// search ends at the first one.
    /// </summary>
    private bool RawStringHasInterpolation(int contentStart)
    {
        for (var i = contentStart; i < Source.Length; i++)
        {
            var c = Source[i];
            if (c == '"' && i + 2 < Source.Length && Source[i + 1] == '"' && Source[i + 2] == '"')
                return false;

            if (c == '$' && i + 1 < Source.Length && (Source[i + 1] == '{' || InterpolatedNameAt(i + 1) is not null))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Finds the name after a <c>$</c> in a string, or <see langword="null"/> if there is none. Only <c>${ … }</c>
    /// takes a name in backticks, so a hard keyword other than <c>self</c> is none here.
    /// </summary>
    private string? InterpolatedNameAt(int position)
    {
        if (position >= Source.Length || !IsIdentifierStart(Source[position]))
            return null;

        var end = position + 1;
        while (end < Source.Length && IsIdentifierPart(Source[end]))
            end++;

        var name = Source.Text[position..end];
        return name != "self" && Keywords.IsHard(name) ? null : name;
    }

    private bool AtStringEnd(bool raw)
        => Current == '"' && (!raw || (Peek() == '"' && Peek(2) == '"'));

    /// <summary>Scans the content of a string up to the next interpolation or the end of the string.</summary>
    private Token ScanInterpolatedStringContent(bool raw)
    {
        var start = _position;
        var sb = new StringBuilder();

        while (!IsAtEnd && !AtStringEnd(raw) && (raw || Current != '\n'))
        {
            if (Current == '\\' && !raw)
            {
                if (ScanEscapeSequence() is { } escaped)
                    sb.Append(escaped);
            }
            else if (Current == '$')
            {
                if (InterpolatedNameAt(_position + 1) is { } name)
                {
                    var nameSpan = new TextSpan(_position, name.Length + 1); // The $ and the name

                    if (sb.Length > 0)
                    {
                        var contentSpan = new TextSpan(start, _position - start);
                        var contentToken = new Token(TokenKind.StringContent, contentSpan, sb.ToString(), [], []);

                        _position = nameSpan.End;
                        _pendingTokens.Enqueue(new Token(TokenKind.InterpolatedIdentifier, nameSpan, name, [], []));

                        return contentToken;
                    }
                    else
                    {
                        _position = nameSpan.End;
                        return new Token(TokenKind.InterpolatedIdentifier, nameSpan, name, [], []);
                    }
                }
                else if (Peek() == '{')
                {
                    if (sb.Length > 0)
                    {
                        var contentSpan = new TextSpan(start, _position - start);
                        var contentToken = new Token(TokenKind.StringContent, contentSpan, sb.ToString(), [], []);

                        var interpStart = _position;
                        _position += 2; // Skip ${
                        _pendingTokens.Enqueue(new Token(TokenKind.InterpolationStart, new TextSpan(interpStart, 2), null, [], []));
                        EnterInterpolation(raw);

                        return contentToken;
                    }
                    else
                    {
                        var interpStart = _position;
                        _position += 2; // Skip ${
                        EnterInterpolation(raw);
                        return new Token(TokenKind.InterpolationStart, new TextSpan(interpStart, 2), null, [], []);
                    }
                }
                else
                {
                    // A '$' with neither a name nor a brace after it is text.
                    sb.Append(Current);
                    _position++;
                }
            }
            else
            {
                sb.Append(Current);
                _position++;
            }
        }

        var lastContentSpan = new TextSpan(start, _position - start);
        var stringEnd = ScanStringEnd(raw, lastContentSpan);
        if (sb.Length == 0)
            return stringEnd;

        _pendingTokens.Enqueue(stringEnd);
        return new Token(TokenKind.StringContent, lastContentSpan, sb.ToString(), [], []);
    }

    /// <summary>
    /// Scans the end of the string. One that is cut off by the end of its line or of the file gets an empty end there,
    /// so that the next line is read as usual.
    /// </summary>
    private Token ScanStringEnd(bool raw, TextSpan contentSpan)
    {
        var endStart = _position;
        if (AtStringEnd(raw))
            _position += raw ? 3 : 1;
        else
            ReportUnterminatedString(contentSpan);

        var endSpan = new TextSpan(endStart, _position - endStart);
        _modeStack.Pop(); // Back to the enclosing mode
        var trailingTrivia = ScanTrivia(leading: false);
        return new Token(TokenKind.StringEnd, endSpan, null, [], trailingTrivia);
    }

    private Token ScanExpressionToken()
    {
        var leadingTrivia = ScanTrivia(leading: true);
        var tokenStart = _position;
        TokenKind kind;
        object? value = null;

        if (IsAtEnd || (Current == '\n' && InSingleLineInterpolation))
        {
            // An interpolation still open here ends in an empty '}', and its string ends right after it. The string is
            // reported as unterminated, so the missing '}' is not.
            ExitInterpolation();
            return new Token(TokenKind.InterpolationEnd, new TextSpan(_position, 0), null, leadingTrivia, []);
        }

        if (Current == '}')
        {
            var interpolation = _interpolations.Pop();
            _position++;
            if (interpolation.BraceDepth == 1)
            {
                _modeStack.Pop(); // Back to the string
                return new Token(TokenKind.InterpolationEnd, new TextSpan(tokenStart, 1), null,
                    leadingTrivia, []);
            }

            _interpolations.Push(interpolation with { BraceDepth = interpolation.BraceDepth - 1 });
            return new Token(TokenKind.CloseBrace, new TextSpan(tokenStart, 1), null,
                leadingTrivia, ScanTrivia(leading: false));
        }

        if (Current == '{')
        {
            var interpolation = _interpolations.Pop();
            _interpolations.Push(interpolation with { BraceDepth = interpolation.BraceDepth + 1 });
            _position++;
            return new Token(TokenKind.OpenBrace, new TextSpan(tokenStart, 1), null,
                leadingTrivia, ScanTrivia(leading: false));
        }

        if (IsIdentifierStart(Current))
        {
            (kind, value) = ScanIdentifierOrKeyword();
        }
        else if (Current == '`')
        {
            (kind, value) = ScanEscapedIdentifier();
        }
        else if (char.IsDigit(Current))
        {
            (kind, value) = ScanNumber();
        }
        else if (Current == '"')
        {
            return ScanStringOrInterpolatedString(leadingTrivia);
        }
        else if (Current == '\'')
        {
            (kind, value) = ScanCharacter();
        }
        else if (Current == '/' && Peek() == '*')
        {
            kind = ScanUnterminatedBlockComment();
        }
        else
        {
            kind = ScanOperatorOrPunctuation();
            if (kind == TokenKind.Invalid)
                SkipInvalidCharacter();
        }

        var tokenSpan = new TextSpan(tokenStart, _position - tokenStart);
        var trailingTrivia = ScanTrivia(leading: false);
        return new Token(kind, tokenSpan, value, leadingTrivia, trailingTrivia);
    }

    private void EnterInterpolation(bool raw)
    {
        _modeStack.Push(LexerMode.InExpression);
        _interpolations.Push(new Interpolation(BraceDepth: 1, InRawString: raw));
    }

    private void ExitInterpolation()
    {
        _modeStack.Pop();
        _interpolations.Pop();
    }

    /// <summary>
    /// Scans trivia. In an interpolation that a line break ends, it stops before that break, so that
    /// <see cref="ScanExpressionToken"/> sees it.
    /// </summary>
    private ImmutableArray<SyntaxTrivia> ScanTrivia(bool leading)
    {
        var trivia = ImmutableArray.CreateBuilder<SyntaxTrivia>();

        while (!IsAtEnd)
        {
            var start = _position;

            if (Current is ' ' or '\t')
            {
                while (Current is ' ' or '\t')
                    _position++;
                trivia.Add(new SyntaxTrivia(SyntaxTriviaKind.Whitespace, new TextSpan(start, _position - start)));
            }
            else if (Current == '\n')
            {
                if (InSingleLineInterpolation)
                    break;

                _position++;
                trivia.Add(new SyntaxTrivia(SyntaxTriviaKind.EndOfLine, new TextSpan(start, 1)));

                if (!leading)
                    break; // Trailing trivia ends at newline
            }
            else if (Current == '/' && Peek() == '/')
            {
                ScanLineComment(trivia);
            }
            else if (!(Current == '/' && Peek() == '*' && TryScanBlockComment(trivia)))
            {
                break;
            }
        }

        return trivia.ToImmutable();
    }

    private void ScanLineComment(ImmutableArray<SyntaxTrivia>.Builder trivia)
    {
        var start = _position;
        _position += 2; // Skip //

        while (!IsAtEnd && Current != '\n')
            _position++;

        trivia.Add(new SyntaxTrivia(SyntaxTriviaKind.SingleLineComment, new TextSpan(start, _position - start)));
    }

    /// <summary>
    /// Scans a block comment. One that is not closed hides the rest of the file, so it is left to become a token, which
    /// the parser can't miss.
    /// </summary>
    private bool TryScanBlockComment(ImmutableArray<SyntaxTrivia>.Builder trivia)
    {
        var start = _position;
        _position += 2; // Skip /*
        var depth = 1;

        // A line break ends the comment together with the string around it. Only the string is reported then, because
        // the comment may well close on a later line.
        var singleLine = InSingleLineInterpolation;

        while (depth > 0 && !IsAtEnd && !(singleLine && Current == '\n'))
        {
            if (Current == '/' && Peek() == '*')
            {
                depth++;
                _position += 2;
            }
            else if (Current == '*' && Peek() == '/')
            {
                depth--;
                _position += 2;
            }
            else
            {
                _position++;
            }
        }

        if (depth > 0 && IsAtEnd)
        {
            _position = start;
            return false;
        }

        trivia.Add(new SyntaxTrivia(SyntaxTriviaKind.MultiLineComment, new TextSpan(start, _position - start)));
        return true;
    }

    private TokenKind ScanUnterminatedBlockComment()
    {
        Diagnostics.Report(DiagnosticDescriptors.Lexer.UnterminatedBlockComment, TextSpan.FromBounds(_position, Source.Length));
        _position = Source.Length;
        return TokenKind.Invalid;
    }

    private (TokenKind Kind, object? Value) ScanIdentifierOrKeyword()
    {
        var start = _position;

        while (IsIdentifierPart(Current))
            _position++;

        var text = Source.Text[start.._position];

        return (Keywords.KindOf(text) ?? TokenKind.Identifier, text);
    }

    /// <summary>
    /// Scans a name in backticks. A malformed one is reported and still becomes a name, so that the parser reports
    /// nothing more. Its value is then the text with the backticks, which equals no real name.
    /// </summary>
    private (TokenKind Kind, object? Value) ScanEscapedIdentifier()
    {
        var start = _position;
        _position++; // Skip opening `

        var nameStart = _position;
        while (IsIdentifierPart(Current))
            _position++;

        var name = Source.Text[nameStart.._position];
        var isName = name.Length > 0 && IsIdentifierStart(name[0]);

        if (FindClosingBacktick(_position) is { } close)
        {
            isName &= close == _position;
            _position = close + 1;
            if (!isName)
                Diagnostics.Report(DiagnosticDescriptors.Lexer.InvalidEscapedIdentifier, new TextSpan(start, _position - start));
        }
        else
        {
            Diagnostics.Report(DiagnosticDescriptors.Lexer.UnterminatedEscapedIdentifier, new TextSpan(start, _position - start));
        }

        return (TokenKind.Identifier, isName ? name : Source.Text[start.._position]);
    }

    /// <summary>
    /// Finds the backtick that closes a name on this line, or <see langword="null"/> if there is none. It only has to
    /// end a malformed name well, so it reads the literals and comments after it approximately.
    /// </summary>
    private int? FindClosingBacktick(int position)
    {
        for (var i = position; i < Source.Length && Source[i] != '\n'; i++)
        {
            switch (Source[i])
            {
                case '`':
                    return i > position && i + 1 < Source.Length && IsIdentifierPart(Source[i + 1]) ? null : i;

                case '}' when CurrentMode == LexerMode.InExpression:
                    return null;

                case '\'' when Source.Text.AsSpan(i).StartsWith("'`'"):
                    i += 2;
                    break;

                // A '//' or '/*' written against text, as in http://x, starts no comment.
                case '/' when Source[i - 1] is ' ' or '\t' && i + 1 < Source.Length && Source[i + 1] is '/' or '*':
                    return null;

                // A quote written against a name, as in a"b, opens no string.
                case '"' when !IsIdentifierPart(Source[i - 1]) && FindClosingQuote(i) is { } quote:
                    i = quote;
                    break;
            }
        }

        return null;
    }

    /// <summary>
    /// Finds the quote that closes a string on the same line. A string nested in an interpolation ends it at once.
    /// </summary>
    private int? FindClosingQuote(int open)
    {
        for (var i = open + 1; i < Source.Length && Source[i] != '\n'; i++)
        {
            if (Source[i] == '"')
                return i;
            if (Source[i] == '\\')
                i++;
        }

        return null;
    }

    /// <summary>
    /// Scans a number. An integer without a suffix is an <see cref="int"/> if it fits and otherwise a
    /// <see cref="long"/>, and the binder gives it a type.
    /// </summary>
    private (TokenKind Kind, object? Value) ScanNumber()
    {
        var start = _position;

        if (Current == '0' && Peek() is 'x' or 'X')
            return ScanRadixInteger(start, radix: 16, IsHexDigit);

        if (Current == '0' && Peek() is 'b' or 'B')
            return ScanRadixInteger(start, radix: 2, static c => c is '0' or '1');

        ScanDigits(char.IsDigit);

        var isFloat = false;

        if (Current == '.' && char.IsDigit(Peek()))
        {
            isFloat = true;
            _position++; // Skip .
            ScanDigits(char.IsDigit);
        }

        if (Current is 'e' or 'E')
        {
            isFloat = true;
            _position++;
            if (Current is '+' or '-')
                _position++;
            ScanDigits(char.IsDigit);
        }

        var isExplicitFloat = Current is 'f' or 'F';
        var isLong = !isExplicitFloat && Current is 'L' or 'l';
        var digitsEnd = _position;
        if (isExplicitFloat || isLong)
            _position++;

        var text = Source.Text[start.._position];
        var digits = Source.Text[start..digitsEnd].Replace("_", "", StringComparison.Ordinal);

        if (isFloat && isLong)
        {
            // 'L' applies only to integers.
            ReportInvalidNumericLiteral(new TextSpan(start, _position - start), text);
            return (TokenKind.DoubleLiteral, 0d);
        }

        if (isFloat || isExplicitFloat)
            return ScanFloatValue(start, text, digits, isExplicitFloat);

        return IntegerLiteral(start, text, ulong.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var magnitude) ? magnitude : null, isLong);
    }

    private (TokenKind Kind, object? Value) ScanFloatValue(int start, string text, string digits, bool isFloat)
    {
        var span = new TextSpan(start, _position - start);

        // Each type is parsed directly, because going through double would round twice. A number that is too large
        // becomes infinity.
        if (isFloat)
        {
            if (!float.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out var floatValue))
                return InvalidFloatingPointLiteral(span, text, TokenKind.FloatLiteral, 0f);
            if (float.IsInfinity(floatValue))
                return FloatingPointLiteralOutOfRange(span, text, "Float", TokenKind.FloatLiteral, 0f);
            return (TokenKind.FloatLiteral, floatValue);
        }

        if (!double.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out var doubleValue))
            return InvalidFloatingPointLiteral(span, text, TokenKind.DoubleLiteral, 0d);
        if (double.IsInfinity(doubleValue))
            return FloatingPointLiteralOutOfRange(span, text, "Double", TokenKind.DoubleLiteral, 0d);
        return (TokenKind.DoubleLiteral, doubleValue);
    }

    private (TokenKind Kind, object? Value) InvalidFloatingPointLiteral(TextSpan span, string text, TokenKind kind, object placeholder)
    {
        ReportInvalidNumericLiteral(span, text);
        return (kind, placeholder);
    }

    private (TokenKind Kind, object? Value) FloatingPointLiteralOutOfRange(TextSpan span, string text, string typeName, TokenKind kind, object placeholder)
    {
        ReportNumericOverflow(span, text, typeName);
        return (kind, placeholder);
    }

    /// <summary>
    /// Scans the digits after a <c>0x</c> or <c>0b</c>. They never make a number negative: <c>0xFFFFFFFF</c> is
    /// 4294967295.
    /// </summary>
    private (TokenKind Kind, object? Value) ScanRadixInteger(int start, int radix, Func<char, bool> isDigit)
    {
        _position += 2; // Skip 0x / 0b
        var digitsStart = _position;
        ScanDigits(isDigit);
        var digits = Source.Text[digitsStart.._position].Replace("_", "", StringComparison.Ordinal);

        var isLong = Current is 'L' or 'l';
        if (isLong)
            _position++;

        var text = Source.Text[start.._position];
        if (digits.Length == 0)
        {
            ReportInvalidNumericLiteral(new TextSpan(start, _position - start), text);
            return (TokenKind.Invalid, null);
        }

        return IntegerLiteral(start, text, ParseMagnitude(digits, radix), isLong);
    }

    /// <summary>
    /// Creates an integer literal, whose magnitude is <see langword="null"/> if it doesn't fit in 64 bits. One above
    /// <see cref="long.MaxValue"/> stays a <see cref="ulong"/>, because the binder accepts it only as part of
    /// <see cref="long.MinValue"/>.
    /// </summary>
    private (TokenKind Kind, object? Value) IntegerLiteral(int start, string text, ulong? magnitude, bool isLong)
    {
        var kind = isLong ? TokenKind.LongLiteral : TokenKind.IntegerLiteral;

        if (magnitude is not { } value)
        {
            ReportNumericOverflow(new TextSpan(start, _position - start), text, "Long");
            return (kind, isLong ? (object)0L : (object)0);
        }

        if (value > long.MaxValue)
            return (kind, value);

        if (isLong)
            return (TokenKind.LongLiteral, (long)value);

        // Boxed explicitly, because a conditional would turn both into long.
        object boxed = value <= int.MaxValue ? (object)(int)value : (object)(long)value;
        return (TokenKind.IntegerLiteral, boxed);
    }

    /// <summary>
    /// Moves past digits with <c>_</c> between them. In <c>1_</c>, the underscore is no part of the number.
    /// </summary>
    private void ScanDigits(Func<char, bool> isDigit)
    {
        while (true)
        {
            if (isDigit(Current))
            {
                _position++;
                continue;
            }

            var lookahead = 0;
            while (Peek(lookahead) == '_')
                lookahead++;

            if (lookahead == 0 || !isDigit(Peek(lookahead)))
                return;

            _position += lookahead;
        }
    }

    private static ulong? ParseMagnitude(string digits, int radix)
    {
        ulong value = 0;
        foreach (var c in digits)
        {
            var digit = (ulong)HexValue(c);
            if (value > (ulong.MaxValue - digit) / (ulong)radix)
                return null;
            value = value * (ulong)radix + digit;
        }

        return value;
    }

    private (TokenKind Kind, object? Value) ScanRawString(int start)
    {
        _position += 2; // Skip remaining ""

        var sb = new StringBuilder();

        while (!IsAtEnd)
        {
            if (Current == '"' && Peek() == '"' && Peek(2) == '"')
            {
                _position += 3; // Skip closing """
                return (TokenKind.RawStringLiteral, sb.ToString());
            }

            sb.Append(Current);
            _position++;
        }

        ReportUnterminatedString(new TextSpan(start, _position - start));
        return (TokenKind.Invalid, sb.ToString());
    }

    /// <summary>
    /// Scans a character literal. A malformed one is reported and still becomes a character, so that the parser reports
    /// nothing more.
    /// </summary>
    private (TokenKind Kind, object? Value) ScanCharacter()
    {
        var start = _position;
        _position++; // Skip opening '

        char? value;
        if (Current == '\\')
        {
            // A malformed escape has already been reported, so the literal is reported only if it isn't closed either.
            value = ScanEscapeSequence();
            if (value is null)
            {
                if (!SkipToClosingQuote())
                    ReportInvalidCharacterLiteral(new TextSpan(start, _position - start));
                return (TokenKind.CharacterLiteral, '\0');
            }
        }
        else if (!IsAtEnd && Current is not ('\'' or '\n'))
        {
            value = Current;
            _position++;
        }
        else
        {
            value = null;
        }

        if (value is { } character && Current == '\'')
        {
            _position++; // Skip closing '
            return (TokenKind.CharacterLiteral, character);
        }

        SkipToClosingQuote();
        ReportInvalidCharacterLiteral(new TextSpan(start, _position - start));
        return (TokenKind.CharacterLiteral, '\0');
    }

    /// <summary>
    /// Moves past the closing <c>'</c> of a malformed literal, and returns whether there is one on this line.
    /// </summary>
    private bool SkipToClosingQuote()
    {
        while (!IsAtEnd && Current is not ('\'' or '\n'))
            _position++;

        if (Current != '\'')
            return false;

        _position++;
        return true;
    }

    private char? ScanEscapeSequence()
    {
        _position++; // Skip backslash

        // A backslash at the end of a line escapes nothing. The line break is left to the literal, which then reports
        // that it isn't closed.
        if (IsAtEnd || Current == '\n')
        {
            Diagnostics.Report(DiagnosticDescriptors.Lexer.InvalidEscapeSequence, new TextSpan(_position - 1, 1), string.Empty);
            return null;
        }

        if (Current == 'u')
            return ScanUnicodeEscape();

        char? escaped = Current switch
        {
            '\\' => '\\',
            '"' => '"',
            '\'' => '\'',
            'n' => '\n',
            'r' => '\r',
            't' => '\t',
            '0' => '\0',
            'b' => '\b',
            'f' => '\f',
            '$' => '$', // Allow escaped $
            _ => null,
        };

        if (escaped is null)
            SkipInvalidEscapedCharacter();
        else
            _position++;

        return escaped;
    }

    private char? ScanUnicodeEscape()
    {
        var start = _position - 1; // The backslash
        _position++; // Skip u

        var digits = 0;
        var value = 0;
        while (digits < 4 && IsHexDigit(Current))
        {
            value = value * 16 + HexValue(Current);
            _position++;
            digits++;
        }

        if (digits == 4)
            return (char)value;

        var span = new TextSpan(start, _position - start);
        Diagnostics.Report(DiagnosticDescriptors.Lexer.InvalidUnicodeEscape, span, Source.GetText(span));
        return null;
    }

    private TokenKind ScanOperatorOrPunctuation()
    {
        var c = Current;

        if (c == '?' && Peek() is '.' or '?' or '[')
        {
            var compound = Peek() switch
            {
                '.' => TokenKind.QuestionDot,
                '?' => TokenKind.QuestionQuestion,
                _ => TokenKind.QuestionOpenBracket,
            };
            _position += 2;
            return compound;
        }

        var kind = c switch
        {
            '+' => TokenKind.Plus,
            '-' => TokenKind.Minus,
            '*' => TokenKind.Star,
            '/' => TokenKind.Slash,
            '%' => TokenKind.Percent,
            '=' => TokenKind.Equals,
            '<' => TokenKind.LessThan,
            '>' => TokenKind.GreaterThan,
            '&' => TokenKind.Ampersand,
            '|' => TokenKind.Pipe,
            '!' => TokenKind.Bang,
            '?' => TokenKind.Question,
            '.' => TokenKind.Dot,
            '\\' => TokenKind.Backslash,
            '~' => TokenKind.Tilde,
            '^' => TokenKind.Caret,
            '(' => TokenKind.OpenParen,
            ')' => TokenKind.CloseParen,
            '{' => TokenKind.OpenBrace,
            '}' => TokenKind.CloseBrace,
            '[' => TokenKind.OpenBracket,
            ']' => TokenKind.CloseBracket,
            ',' => TokenKind.Comma,
            ':' => TokenKind.Colon,
            ';' => TokenKind.Semicolon,
            '@' => TokenKind.At,
            _ => TokenKind.Invalid
        };

        if (kind != TokenKind.Invalid)
            _position++;

        return kind;
    }

    private static bool IsIdentifierStart(char c) => char.IsLetter(c) || c == '_';

    private static bool IsIdentifierPart(char c) => char.IsLetterOrDigit(c) || c == '_';

    private static int HexValue(char c) => c <= '9' ? c - '0' : (c | 0x20) - 'a' + 10;

    private static bool IsHexDigit(char c) =>
        char.IsDigit(c) || c is (>= 'a' and <= 'f') or (>= 'A' and <= 'F');

    /// <summary>The span of the current character. Two halves of a surrogate pair are one character.</summary>
    private TextSpan CurrentCharacterSpan => new(_position, char.IsSurrogatePair(Current, Peek()) ? 2 : 1);

    private void SkipInvalidCharacter()
    {
        var span = CurrentCharacterSpan;
        Diagnostics.Report(DiagnosticDescriptors.Lexer.InvalidCharacter, span, Source.GetText(span));
        _position = span.End;
    }

    private void SkipInvalidEscapedCharacter()
    {
        var character = CurrentCharacterSpan;
        var span = new TextSpan(character.Start - 1, character.Length + 1);
        Diagnostics.Report(DiagnosticDescriptors.Lexer.InvalidEscapeSequence, span, Source.GetText(character));
        _position = span.End;
    }

    /// <summary>
    /// Reports a string that is cut off here, unless a string in it was cut off here too and caused it.
    /// </summary>
    private void ReportUnterminatedString(TextSpan span)
    {
        if (_lastCutOff == _position)
            return;

        _lastCutOff = _position;
        Diagnostics.Report(DiagnosticDescriptors.Lexer.UnterminatedString, span);
    }

    private void ReportNumericOverflow(TextSpan span, string text, string typeName)
    {
        Diagnostics.Report(DiagnosticDescriptors.Lexer.NumericOverflow, span, text, typeName);
    }

    private void ReportInvalidNumericLiteral(TextSpan span, string text)
    {
        Diagnostics.Report(DiagnosticDescriptors.Lexer.InvalidNumericLiteral, span, text);
    }

    private void ReportInvalidCharacterLiteral(TextSpan span)
    {
        Diagnostics.Report(DiagnosticDescriptors.Lexer.InvalidCharacterLiteral, span);
    }
}

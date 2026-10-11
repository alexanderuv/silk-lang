using System.Collections.Immutable;
using System.Globalization;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;

namespace Silk.Compiler.Lexer;

/// <summary>
/// Tokenizes Silk source code into a stream of tokens.
/// </summary>
public sealed class Lexer
{
    private readonly SourceText _source;
    private readonly DiagnosticBag _diagnostics = new();
    private int _position;

    // Interpolation state
    private enum LexerMode { Normal, InInterpolatedString, InInterpolatedRawString, InExpression }
    private readonly Stack<LexerMode> _modeStack = new();
    private readonly Stack<int> _braceDepthStack = new();
    private readonly Queue<Token> _pendingTokens = new();

    private static readonly Dictionary<string, TokenKind> HardKeywords = new()
    {
        ["abstract"] = TokenKind.AbstractKeyword,
        ["as"] = TokenKind.AsKeyword,
        ["break"] = TokenKind.BreakKeyword,
        ["catch"] = TokenKind.CatchKeyword,
        ["class"] = TokenKind.ClassKeyword,
        ["const"] = TokenKind.ConstKeyword,
        ["continue"] = TokenKind.ContinueKeyword,
        ["deinit"] = TokenKind.DeinitKeyword,
        ["do"] = TokenKind.DoKeyword,
        ["else"] = TokenKind.ElseKeyword,
        ["enum"] = TokenKind.EnumKeyword,
        ["false"] = TokenKind.FalseKeyword,
        ["final"] = TokenKind.FinalKeyword,
        ["finally"] = TokenKind.FinallyKeyword,
        ["for"] = TokenKind.ForKeyword,
        ["func"] = TokenKind.FuncKeyword,
        ["get"] = TokenKind.GetKeyword,
        ["if"] = TokenKind.IfKeyword,
        ["import"] = TokenKind.ImportKeyword,
        ["in"] = TokenKind.InKeyword,
        ["init"] = TokenKind.InitKeyword,
        ["interface"] = TokenKind.InterfaceKeyword,
        ["internal"] = TokenKind.InternalKeyword,
        ["is"] = TokenKind.IsKeyword,
        ["let"] = TokenKind.LetKeyword,
        ["local"] = TokenKind.LocalKeyword,
        ["mutating"] = TokenKind.MutatingKeyword,
        ["namespace"] = TokenKind.NamespaceKeyword,
        ["null"] = TokenKind.NullKeyword,
        ["object"] = TokenKind.ObjectKeyword,
        ["open"] = TokenKind.OpenKeyword,
        ["operator"] = TokenKind.OperatorKeyword,
        ["out"] = TokenKind.OutKeyword,
        ["override"] = TokenKind.OverrideKeyword,
        ["private"] = TokenKind.PrivateKeyword,
        ["protected"] = TokenKind.ProtectedKeyword,
        ["public"] = TokenKind.PublicKeyword,
        ["ref"] = TokenKind.RefKeyword,
        ["return"] = TokenKind.ReturnKeyword,
        ["sealed"] = TokenKind.SealedKeyword,
        ["self"] = TokenKind.SelfKeyword,
        ["set"] = TokenKind.SetKeyword,
        ["stackalloc"] = TokenKind.StackallocKeyword,
        ["struct"] = TokenKind.StructKeyword,
        ["subscript"] = TokenKind.SubscriptKeyword,
        ["super"] = TokenKind.SuperKeyword,
        ["throw"] = TokenKind.ThrowKeyword,
        ["true"] = TokenKind.TrueKeyword,
        ["try"] = TokenKind.TryKeyword,
        ["var"] = TokenKind.VarKeyword,
        ["when"] = TokenKind.WhenKeyword,
        ["where"] = TokenKind.WhereKeyword,
        ["while"] = TokenKind.WhileKeyword,
    };

    private static readonly Dictionary<string, TokenKind> SoftKeywords = new()
    {
        ["by"] = TokenKind.ByKeyword,
        ["extension"] = TokenKind.ExtensionKeyword,
        ["field"] = TokenKind.FieldKeyword,
        ["infix"] = TokenKind.InfixKeyword,
        ["it"] = TokenKind.ItKeyword,
        ["vararg"] = TokenKind.VarargKeyword,
    };

    /// <summary>
    /// Creates a new lexer for the given source text.
    /// </summary>
    public Lexer(SourceText source)
    {
        _source = source;
        _modeStack.Push(LexerMode.Normal);
    }

    /// <summary>
    /// Gets the source text being lexed.
    /// </summary>
    public SourceText Source => _source;

    /// <summary>
    /// Gets the diagnostics collected during lexing.
    /// </summary>
    public DiagnosticBag Diagnostics => _diagnostics;

    private char Current => _position < _source.Length ? _source[_position] : '\0';
    private char Peek(int offset = 1) => _position + offset < _source.Length ? _source[_position + offset] : '\0';
    private bool IsAtEnd => _position >= _source.Length;
    private LexerMode CurrentMode => _modeStack.Count > 0 ? _modeStack.Peek() : LexerMode.Normal;

    /// <summary>
    /// Tokenizes the entire source text.
    /// </summary>
    public IEnumerable<Token> Tokenize()
    {
        Token token;
        do
        {
            token = NextToken();
            yield return token;
        } while (token.Kind != TokenKind.EndOfFile);
    }

    /// <summary>
    /// Reads the next token from the source.
    /// </summary>
    public Token NextToken()
    {
        // Return pending tokens first (from interpolation)
        if (_pendingTokens.Count > 0)
            return _pendingTokens.Dequeue();

        var leadingTrivia = CurrentMode == LexerMode.Normal ? ScanTrivia(leading: true) : ImmutableArray<SyntaxTrivia>.Empty;

        var tokenStart = _position;
        var kind = TokenKind.Invalid;
        object? value = null;

        if (IsAtEnd)
        {
            kind = TokenKind.EndOfFile;
        }
        else if (CurrentMode is LexerMode.InInterpolatedString or LexerMode.InInterpolatedRawString)
        {
            return ScanInterpolatedStringContent(raw: CurrentMode == LexerMode.InInterpolatedRawString);
        }
        else if (CurrentMode == LexerMode.InExpression)
        {
            return ScanExpressionToken();
        }
        else if (IsIdentifierStart(Current))
        {
            (kind, value) = ScanIdentifierOrKeyword();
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
        else
        {
            kind = ScanOperatorOrPunctuation();
            if (kind == TokenKind.Invalid)
            {
                ReportInvalidCharacter();
                _position++;
            }
        }

        var tokenSpan = new TextSpan(tokenStart, _position - tokenStart);
        var trailingTrivia = CurrentMode == LexerMode.Normal ? ScanTrivia(leading: false) : ImmutableArray<SyntaxTrivia>.Empty;

        return new Token(kind, tokenSpan, value, leadingTrivia, trailingTrivia);
    }

    private Token ScanStringOrInterpolatedString(ImmutableArray<SyntaxTrivia> leadingTrivia = default)
    {
        if (leadingTrivia.IsDefault)
            leadingTrivia = ImmutableArray<SyntaxTrivia>.Empty;

        var start = _position;

        // Raw string """...""": a single token unless it contains a template, in which
        // case it uses the same multi-token format as a regular string.
        if (Peek() == '"' && Peek(2) == '"')
        {
            if (RawStringHasInterpolation(start + 3))
            {
                _position += 3;
                _modeStack.Push(LexerMode.InInterpolatedRawString);
                return new Token(TokenKind.StringStart, new TextSpan(start, 3), null, leadingTrivia, ImmutableArray<SyntaxTrivia>.Empty);
            }

            _position++; // Skip the first "
            var (kind, value) = ScanRawString(start);
            var span = new TextSpan(start, _position - start);
            var trailingTrivia = ScanTrivia(leading: false);
            return new Token(kind, span, value, leadingTrivia, trailingTrivia);
        }

        // All strings use uniform multi-token format: StringStart, StringContent*, StringEnd
        _position++; // Skip opening "
        _modeStack.Push(LexerMode.InInterpolatedString);
        var startSpan = new TextSpan(start, 1);
        return new Token(TokenKind.StringStart, startSpan, null, leadingTrivia, ImmutableArray<SyntaxTrivia>.Empty);
    }

    /// <summary>
    /// Whether the raw string whose content starts at <paramref name="contentStart"/>
    /// contains a template (<c>$identifier</c> or <c>${</c>) before its closing <c>"""</c>.
    /// A template always starts before any <c>"""</c> nested inside it, so stopping at
    /// the first <c>"""</c> is exact.
    /// </summary>
    private bool RawStringHasInterpolation(int contentStart)
    {
        for (var i = contentStart; i < _source.Length; i++)
        {
            var c = _source[i];
            if (c == '"' && i + 2 < _source.Length && _source[i + 1] == '"' && _source[i + 2] == '"')
                return false;

            if (c == '$' && i + 1 < _source.Length && (IsIdentifierStart(_source[i + 1]) || _source[i + 1] == '{'))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether the current position is at the closing delimiter of the string being
    /// scanned: <c>"</c>, or <c>"""</c> for a raw string.
    /// </summary>
    private bool AtStringEnd(bool raw)
        => Current == '"' && (!raw || (Peek() == '"' && Peek(2) == '"'));

    /// <summary>
    /// Scans the content of a string template up to the next interpolation or the
    /// closing delimiter. Raw strings may span lines and process no escapes.
    /// </summary>
    private Token ScanInterpolatedStringContent(bool raw)
    {
        var start = _position;
        var sb = new System.Text.StringBuilder();
        var delimiterLength = raw ? 3 : 1;

        while (!IsAtEnd && !AtStringEnd(raw) && (raw || Current != '\n'))
        {
            if (Current == '\\' && !raw)
            {
                var escaped = ScanEscapeSequence();
                if (escaped.HasValue)
                    sb.Append(escaped.Value);
            }
            else if (Current == '$')
            {
                // Check for interpolation
                if (IsIdentifierStart(Peek()))
                {
                    // $identifier - emit content first if any
                    if (sb.Length > 0)
                    {
                        var contentSpan = new TextSpan(start, _position - start);
                        var contentToken = new Token(TokenKind.StringContent, contentSpan, sb.ToString(),
                            ImmutableArray<SyntaxTrivia>.Empty, ImmutableArray<SyntaxTrivia>.Empty);

                        // Queue the identifier token
                        _position++; // Skip $
                        var idStart = _position;
                        while (IsIdentifierPart(Current))
                            _position++;
                        var idText = _source.Text.Substring(idStart, _position - idStart);
                        var idSpan = new TextSpan(idStart - 1, _position - idStart + 1);
                        _pendingTokens.Enqueue(new Token(TokenKind.InterpolatedIdentifier, idSpan, idText,
                            ImmutableArray<SyntaxTrivia>.Empty, ImmutableArray<SyntaxTrivia>.Empty));

                        return contentToken;
                    }
                    else
                    {
                        // No content, just the identifier
                        _position++; // Skip $
                        var idStart = _position;
                        while (IsIdentifierPart(Current))
                            _position++;
                        var idText = _source.Text.Substring(idStart, _position - idStart);
                        var idSpan = new TextSpan(idStart - 1, _position - idStart + 1);
                        return new Token(TokenKind.InterpolatedIdentifier, idSpan, idText,
                            ImmutableArray<SyntaxTrivia>.Empty, ImmutableArray<SyntaxTrivia>.Empty);
                    }
                }
                else if (Peek() == '{')
                {
                    // ${expression} - emit content first if any
                    if (sb.Length > 0)
                    {
                        var contentSpan = new TextSpan(start, _position - start);
                        var contentToken = new Token(TokenKind.StringContent, contentSpan, sb.ToString(),
                            ImmutableArray<SyntaxTrivia>.Empty, ImmutableArray<SyntaxTrivia>.Empty);

                        // Queue the InterpolationStart token and switch to expression mode
                        var interpStart = _position;
                        _position += 2; // Skip ${
                        _pendingTokens.Enqueue(new Token(TokenKind.InterpolationStart, new TextSpan(interpStart, 2), null,
                            ImmutableArray<SyntaxTrivia>.Empty, ImmutableArray<SyntaxTrivia>.Empty));

                        _modeStack.Push(LexerMode.InExpression);
                        _braceDepthStack.Push(1);

                        return contentToken;
                    }
                    else
                    {
                        // No content, just the interpolation start
                        var interpStart = _position;
                        _position += 2; // Skip ${
                        _modeStack.Push(LexerMode.InExpression);
                        _braceDepthStack.Push(1);
                        return new Token(TokenKind.InterpolationStart, new TextSpan(interpStart, 2), null,
                            ImmutableArray<SyntaxTrivia>.Empty, ImmutableArray<SyntaxTrivia>.Empty);
                    }
                }
                else
                {
                    // $ followed by non-identifier, non-brace - treat as literal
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

        // End of string content
        if (sb.Length > 0)
        {
            var contentSpan = new TextSpan(start, _position - start);
            var contentToken = new Token(TokenKind.StringContent, contentSpan, sb.ToString(),
                ImmutableArray<SyntaxTrivia>.Empty, ImmutableArray<SyntaxTrivia>.Empty);

            // Queue the StringEnd token
            if (AtStringEnd(raw))
            {
                var endStart = _position;
                _position += delimiterLength;
                _modeStack.Pop(); // Back to normal mode
                var trailingTrivia = ScanTrivia(leading: false);
                _pendingTokens.Enqueue(new Token(TokenKind.StringEnd, new TextSpan(endStart, delimiterLength), null,
                    ImmutableArray<SyntaxTrivia>.Empty, trailingTrivia));
            }
            else
            {
                ReportUnterminatedString(new TextSpan(start, _position - start));
                _modeStack.Pop();
            }

            return contentToken;
        }
        else
        {
            // No content, just StringEnd
            if (AtStringEnd(raw))
            {
                var endStart = _position;
                _position += delimiterLength;
                _modeStack.Pop(); // Back to normal mode
                var trailingTrivia = ScanTrivia(leading: false);
                return new Token(TokenKind.StringEnd, new TextSpan(endStart, delimiterLength), null,
                    ImmutableArray<SyntaxTrivia>.Empty, trailingTrivia);
            }
            else
            {
                ReportUnterminatedString(new TextSpan(start, _position - start));
                _modeStack.Pop();
                return new Token(TokenKind.Invalid, new TextSpan(start, 0), null,
                    ImmutableArray<SyntaxTrivia>.Empty, ImmutableArray<SyntaxTrivia>.Empty);
            }
        }
    }

    private Token ScanExpressionToken()
    {
        var leadingTrivia = ScanTrivia(leading: true);
        var tokenStart = _position;
        TokenKind kind;
        object? value = null;

        if (IsAtEnd)
        {
            // Unexpected end in expression
            _modeStack.Pop();
            if (_braceDepthStack.Count > 0) _braceDepthStack.Pop();
            return new Token(TokenKind.EndOfFile, new TextSpan(_position, 0), null, leadingTrivia, ImmutableArray<SyntaxTrivia>.Empty);
        }

        if (Current == '}')
        {
            var depth = _braceDepthStack.Count > 0 ? _braceDepthStack.Pop() : 1;
            depth--;
            if (depth == 0)
            {
                // End of expression
                _position++;
                _modeStack.Pop(); // Back to InInterpolatedString
                return new Token(TokenKind.InterpolationEnd, new TextSpan(tokenStart, 1), null,
                    leadingTrivia, ImmutableArray<SyntaxTrivia>.Empty);
            }
            else
            {
                _braceDepthStack.Push(depth);
                _position++;
                return new Token(TokenKind.CloseBrace, new TextSpan(tokenStart, 1), null,
                    leadingTrivia, ScanTrivia(leading: false));
            }
        }

        if (Current == '{')
        {
            if (_braceDepthStack.Count > 0)
            {
                var depth = _braceDepthStack.Pop();
                _braceDepthStack.Push(depth + 1);
            }
            _position++;
            return new Token(TokenKind.OpenBrace, new TextSpan(tokenStart, 1), null,
                leadingTrivia, ScanTrivia(leading: false));
        }

        // Normal token scanning within expression
        if (IsIdentifierStart(Current))
        {
            (kind, value) = ScanIdentifierOrKeyword();
        }
        else if (char.IsDigit(Current))
        {
            (kind, value) = ScanNumber();
        }
        else if (Current == '"')
        {
            // Nested string (regular or raw) within an interpolation
            return ScanStringOrInterpolatedString(leadingTrivia);
        }
        else if (Current == '\'')
        {
            (kind, value) = ScanCharacter();
        }
        else
        {
            kind = ScanOperatorOrPunctuation();
            if (kind == TokenKind.Invalid)
            {
                ReportInvalidCharacter();
                _position++;
            }
        }

        var tokenSpan = new TextSpan(tokenStart, _position - tokenStart);
        var trailingTrivia = ScanTrivia(leading: false);
        return new Token(kind, tokenSpan, value, leadingTrivia, trailingTrivia);
    }

    private ImmutableArray<SyntaxTrivia> ScanTrivia(bool leading)
    {
        var trivia = ImmutableArray.CreateBuilder<SyntaxTrivia>();

        while (!IsAtEnd)
        {
            var start = _position;

            if (Current == ' ' || Current == '\t')
            {
                while (Current == ' ' || Current == '\t')
                    _position++;
                trivia.Add(new SyntaxTrivia(SyntaxTriviaKind.Whitespace, new TextSpan(start, _position - start)));
            }
            else if (Current == '\n')
            {
                _position++;
                trivia.Add(new SyntaxTrivia(SyntaxTriviaKind.EndOfLine, new TextSpan(start, 1)));

                if (!leading)
                    break; // Trailing trivia ends at newline
            }
            else if (Current == '/' && Peek() == '/')
            {
                ScanLineComment(trivia);
            }
            else if (Current == '/' && Peek() == '*')
            {
                ScanBlockComment(trivia);
            }
            else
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

    private void ScanBlockComment(ImmutableArray<SyntaxTrivia>.Builder trivia)
    {
        var start = _position;
        _position += 2; // Skip /*
        var depth = 1;

        while (depth > 0 && !IsAtEnd)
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

        if (depth > 0)
        {
            ReportUnterminatedBlockComment(new TextSpan(start, _position - start));
        }

        trivia.Add(new SyntaxTrivia(SyntaxTriviaKind.MultiLineComment, new TextSpan(start, _position - start)));
    }

    private (TokenKind Kind, object? Value) ScanIdentifierOrKeyword()
    {
        var start = _position;

        while (IsIdentifierPart(Current))
            _position++;

        var text = _source.Text.Substring(start, _position - start);

        if (HardKeywords.TryGetValue(text, out var hardKind))
            return (hardKind, null);

        if (SoftKeywords.TryGetValue(text, out var softKind))
            return (softKind, null);

        return (TokenKind.Identifier, text);
    }

    /// <summary>
    /// Scans a numeric literal. An unsuffixed integer literal produces an
    /// <see cref="TokenKind.IntegerLiteral"/> whose value is an <see cref="int"/> when
    /// it fits and a <see cref="long"/> otherwise (the binder types it, rule 5.1); an
    /// <c>L</c> suffix produces a <see cref="TokenKind.LongLiteral"/>.
    /// </summary>
    private (TokenKind Kind, object? Value) ScanNumber()
    {
        var start = _position;

        if (Current == '0' && (Peek() == 'x' || Peek() == 'X'))
            return ScanRadixInteger(start, radix: 16, IsHexDigit);

        if (Current == '0' && (Peek() == 'b' || Peek() == 'B'))
            return ScanRadixInteger(start, radix: 2, c => c is '0' or '1');

        // Decimal integer or floating point
        ScanDigits(char.IsDigit);

        var isFloat = false;

        // Check for decimal point
        if (Current == '.' && char.IsDigit(Peek()))
        {
            isFloat = true;
            _position++; // Skip .
            ScanDigits(char.IsDigit);
        }

        // Check for exponent
        if (Current == 'e' || Current == 'E')
        {
            isFloat = true;
            _position++;
            if (Current == '+' || Current == '-')
                _position++;
            ScanDigits(char.IsDigit);
        }

        // Check for suffix
        var isExplicitFloat = Current == 'f' || Current == 'F';
        var isLong = !isExplicitFloat && (Current == 'L' || Current == 'l');
        var digitsEnd = _position;
        if (isExplicitFloat || isLong)
            _position++;

        var text = _source.Text.Substring(start, _position - start);
        var digits = _source.Text.Substring(start, digitsEnd - start).Replace("_", "");

        if (isFloat && isLong)
        {
            // `L` applies only to integer literals.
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

        // Parse straight to the literal's own type: going through double first would
        // round twice. Parsing never fails on overflow; it rounds to infinity instead.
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
    /// Scans a hexadecimal or binary integer literal after its <c>0x</c>/<c>0b</c> prefix.
    /// The digits denote the value's magnitude, so <c>0xFFFFFFFF</c> is 4294967295.
    /// </summary>
    private (TokenKind Kind, object? Value) ScanRadixInteger(int start, int radix, Func<char, bool> isDigit)
    {
        _position += 2; // Skip 0x / 0b
        var digitsStart = _position;
        ScanDigits(isDigit);
        var digits = _source.Text.Substring(digitsStart, _position - digitsStart).Replace("_", "");

        var isLong = Current == 'L' || Current == 'l';
        if (isLong)
            _position++;

        var text = _source.Text.Substring(start, _position - start);
        if (digits.Length == 0)
        {
            ReportInvalidNumericLiteral(new TextSpan(start, _position - start), text);
            return (TokenKind.Invalid, null);
        }

        return IntegerLiteral(start, text, ParseMagnitude(digits, radix), isLong);
    }

    /// <summary>
    /// Builds the token for an integer literal with the given magnitude
    /// (<see langword="null"/> if it does not even fit in 64 bits). A magnitude above
    /// <see cref="long.MaxValue"/> is kept as a <see cref="ulong"/> for the binder,
    /// which reports it unless it is negated into <see cref="long.MinValue"/>.
    /// </summary>
    private (TokenKind Kind, object? Value) IntegerLiteral(int start, string text, ulong? magnitude, bool isLong)
    {
        var kind = isLong ? TokenKind.LongLiteral : TokenKind.IntegerLiteral;

        if (magnitude is not { } value)
        {
            // Integer literals are signed: there are no unsigned suffixes.
            ReportNumericOverflow(new TextSpan(start, _position - start), text, "Long");
            return (kind, isLong ? (object)0L : (object)0);
        }

        if (value > long.MaxValue)
            return (kind, value);

        if (isLong)
            return (TokenKind.LongLiteral, (long)value);

        // Box explicitly: a conditional would unify both values to long.
        object boxed = value <= int.MaxValue ? (object)(int)value : (object)(long)value;
        return (TokenKind.IntegerLiteral, boxed);
    }

    /// <summary>
    /// Advances over digits, allowing <c>_</c> separators between them (but not
    /// trailing, so <c>1_</c> stops before the underscore).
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

        var sb = new System.Text.StringBuilder();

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
    /// Scans a character literal. A malformed one reports a single error, skips to
    /// its closing quote on the same line, and still yields a character token so
    /// that the parser does not report follow-on errors.
    /// </summary>
    private (TokenKind Kind, object? Value) ScanCharacter()
    {
        var start = _position;
        _position++; // Skip opening '

        char? value;
        if (Current == '\\')
        {
            // A malformed escape has already been reported.
            value = ScanEscapeSequence();
            if (value is null)
            {
                SkipToClosingQuote();
                return (TokenKind.CharacterLiteral, '\0');
            }
        }
        else if (Current != '\'' && Current != '\n' && !IsAtEnd)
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
    /// Advances past the closing <c>'</c> of a malformed character literal, stopping
    /// at the end of the line if there is none.
    /// </summary>
    private void SkipToClosingQuote()
    {
        while (!IsAtEnd && Current != '\'' && Current != '\n')
            _position++;

        if (Current == '\'')
            _position++;
    }

    private char? ScanEscapeSequence()
    {
        _position++; // Skip backslash

        if (IsAtEnd)
            return null;

        char escaped;
        switch (Current)
        {
            case '\\': escaped = '\\'; break;
            case '"': escaped = '"'; break;
            case '\'': escaped = '\''; break;
            case 'n': escaped = '\n'; break;
            case 'r': escaped = '\r'; break;
            case 't': escaped = '\t'; break;
            case '0': escaped = '\0'; break;
            case 'b': escaped = '\b'; break;
            case 'f': escaped = '\f'; break;
            case '$': escaped = '$'; break; // Allow escaped $
            case 'u': return ScanUnicodeEscape();
            default:
                ReportInvalidEscapeSequence(Current);
                _position++;
                return null;
        }

        _position++;
        return escaped;
    }

    /// <summary>
    /// Scans the <c>XXXX</c> of a <c>\uXXXX</c> escape (the backslash has been consumed
    /// and <see cref="Current"/> is the <c>u</c>): exactly four hexadecimal digits.
    /// </summary>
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
        _diagnostics.Report(InvalidUnicodeEscapeDescriptor, span, _source.Text.Substring(start, span.Length));
        return null;
    }

    private TokenKind ScanOperatorOrPunctuation()
    {
        var c = Current;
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

    /// <summary>
    /// The value of a hexadecimal (or binary or decimal) digit character.
    /// </summary>
    private static int HexValue(char c) => c <= '9' ? c - '0' : (c | 0x20) - 'a' + 10;

    private static bool IsHexDigit(char c) =>
        char.IsDigit(c) || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');

    // Diagnostic reporting helpers
    private static readonly DiagnosticDescriptor InvalidCharacterDescriptor = new(
        "SILK0001", "Invalid character", "Invalid character '{0}'", DiagnosticSeverity.Error);

    private static readonly DiagnosticDescriptor UnterminatedStringDescriptor = new(
        "SILK0002", "Unterminated string", "Unterminated string literal", DiagnosticSeverity.Error);

    private static readonly DiagnosticDescriptor UnterminatedBlockCommentDescriptor = new(
        "SILK0003", "Unterminated comment", "Unterminated block comment", DiagnosticSeverity.Error);

    private static readonly DiagnosticDescriptor NumericOverflowDescriptor = new(
        "SILK0004", "Numeric literal out of range", "Numeric literal '{0}' is out of range for type '{1}'", DiagnosticSeverity.Error);

    private static readonly DiagnosticDescriptor InvalidEscapeSequenceDescriptor = new(
        "SILK0005", "Invalid escape", "Invalid escape sequence '\\{0}'", DiagnosticSeverity.Error);

    private static readonly DiagnosticDescriptor InvalidCharacterLiteralDescriptor = new(
        "SILK0006", "Invalid character literal", "Invalid character literal", DiagnosticSeverity.Error);

    private static readonly DiagnosticDescriptor InvalidUnicodeEscapeDescriptor = new(
        "SILK0008", "Invalid Unicode escape", "Invalid Unicode escape sequence '{0}'; expected exactly four hexadecimal digits", DiagnosticSeverity.Error);

    private static readonly DiagnosticDescriptor InvalidNumericLiteralDescriptor = new(
        "SILK0007", "Invalid numeric literal", "Invalid numeric literal '{0}'", DiagnosticSeverity.Error);

    private void ReportInvalidCharacter()
    {
        _diagnostics.Report(InvalidCharacterDescriptor, new TextSpan(_position, 1), Current);
    }

    private void ReportUnterminatedString(TextSpan span)
    {
        _diagnostics.Report(UnterminatedStringDescriptor, span);
    }

    private void ReportUnterminatedBlockComment(TextSpan span)
    {
        _diagnostics.Report(UnterminatedBlockCommentDescriptor, span);
    }

    private void ReportNumericOverflow(TextSpan span, string text, string typeName)
    {
        _diagnostics.Report(NumericOverflowDescriptor, span, text, typeName);
    }

    private void ReportInvalidNumericLiteral(TextSpan span, string text)
    {
        _diagnostics.Report(InvalidNumericLiteralDescriptor, span, text);
    }

    private void ReportInvalidEscapeSequence(char c)
    {
        _diagnostics.Report(InvalidEscapeSequenceDescriptor, new TextSpan(_position - 1, 2), c);
    }

    private void ReportInvalidCharacterLiteral(TextSpan span)
    {
        _diagnostics.Report(InvalidCharacterLiteralDescriptor, span);
    }
}

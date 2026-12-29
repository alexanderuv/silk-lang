using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;

namespace Silk.Compiler.Lexer;

/// <summary>
/// Tokenizes Silk source code into a stream of tokens.
/// </summary>
/// <param name="source">The source text to tokenize.</param>
internal sealed class Lexer(SourceText source)
{
    private int _position;

    // Interpolation state
    private enum LexerMode { Normal, InInterpolatedString, InInterpolatedRawString, InExpression }
    private readonly Stack<LexerMode> _modeStack = new([LexerMode.Normal]);
    private readonly Stack<Interpolation> _interpolations = new();
    private readonly Queue<Token> _pendingTokens = new();

    /// <summary>
    /// Where the last unterminated string was cut off, or -1 before there is one.
    /// </summary>
    private int _lastCutOff = -1;

    /// <summary>
    /// An open <c>${ … }</c>, one per <see cref="LexerMode.InExpression"/> on the mode
    /// stack: the number of braces open in it, its own included, and whether its string
    /// is raw, and so may span lines.
    /// </summary>
    private readonly record struct Interpolation(int BraceDepth, bool InRawString);

    private static readonly FrozenDictionary<string, TokenKind> HardKeywords = new Dictionary<string, TokenKind>(StringComparer.Ordinal)
    {
        ["abstract"] = TokenKind.AbstractKeyword,
        ["as"] = TokenKind.AsKeyword,
        ["break"] = TokenKind.BreakKeyword,
        ["catch"] = TokenKind.CatchKeyword,
        ["class"] = TokenKind.ClassKeyword,
        ["const"] = TokenKind.ConstKeyword,
        ["continue"] = TokenKind.ContinueKeyword,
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
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly FrozenDictionary<string, TokenKind> SoftKeywords = new Dictionary<string, TokenKind>(StringComparer.Ordinal)
    {
        ["by"] = TokenKind.ByKeyword,
        ["extension"] = TokenKind.ExtensionKeyword,
        ["field"] = TokenKind.FieldKeyword,
        ["infix"] = TokenKind.InfixKeyword,
        ["it"] = TokenKind.ItKeyword,
        ["vararg"] = TokenKind.VarargKeyword,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>
    /// Gets whether <paramref name="name"/> is a hard keyword, which is a name only in backticks.
    /// </summary>
    public static bool IsHardKeyword(string name) => HardKeywords.ContainsKey(name);

    /// <summary>
    /// Gets the source text being lexed.
    /// </summary>
    public SourceText Source { get; } = source;

    /// <summary>
    /// Gets the diagnostics collected during lexing.
    /// </summary>
    public DiagnosticBag Diagnostics { get; } = new();

    private char Current => _position < Source.Length ? Source[_position] : '\0';
    private char Peek(int offset = 1) => _position + offset < Source.Length ? Source[_position + offset] : '\0';
    private bool IsAtEnd => _position >= Source.Length;
    private LexerMode CurrentMode => _modeStack.TryPeek(out var mode) ? mode : LexerMode.Normal;

    /// <summary>
    /// Whether the lexer is inside an interpolation of a non-raw string, which a line
    /// break ends together with its string.
    /// </summary>
    private bool InSingleLineInterpolation
        => CurrentMode == LexerMode.InExpression && !_interpolations.Peek().InRawString;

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

        var leadingTrivia = CurrentMode == LexerMode.Normal ? ScanTrivia(leading: true) : [];

        var tokenStart = _position;
        var kind = TokenKind.Invalid;
        object? value = null;

        // A string or interpolation still open at the end of the file is ended by its
        // own scanner.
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

        // Raw string """...""": a single token unless it contains a template, in which
        // case it uses the same multi-token format as a regular string.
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

        // All strings use uniform multi-token format: StringStart, StringContent*, StringEnd
        _position++; // Skip opening "
        _modeStack.Push(LexerMode.InInterpolatedString);
        var startSpan = new TextSpan(start, 1);
        return new Token(TokenKind.StringStart, startSpan, null, leadingTrivia, []);
    }

    /// <summary>
    /// Whether the raw string whose content starts at <paramref name="contentStart"/>
    /// contains a template (<c>$name</c> or <c>${</c>) before its closing <c>"""</c>.
    /// A template always starts before any <c>"""</c> nested inside it, so stopping at
    /// the first <c>"""</c> is exact.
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
    /// The name at <paramref name="position"/>, just after a <c>$</c> in a string, that the
    /// <c>$</c> interpolates, or <see langword="null"/> if there is none: a hard keyword other
    /// than <c>self</c> is no name without backticks, which only <c>${ … }</c> takes.
    /// </summary>
    private string? InterpolatedNameAt(int position)
    {
        if (position >= Source.Length || !IsIdentifierStart(Source[position]))
            return null;

        var end = position + 1;
        while (end < Source.Length && IsIdentifierPart(Source[end]))
            end++;

        var name = Source.Text[position..end];
        return name != "self" && IsHardKeyword(name) ? null : name;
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
                // Check for interpolation
                if (InterpolatedNameAt(_position + 1) is { } name)
                {
                    var nameSpan = new TextSpan(_position, name.Length + 1); // The $ and the name

                    // $name - emit content first if any
                    if (sb.Length > 0)
                    {
                        var contentSpan = new TextSpan(start, _position - start);
                        var contentToken = new Token(TokenKind.StringContent, contentSpan, sb.ToString(), [], []);

                        // Queue the identifier token
                        _position = nameSpan.End;
                        _pendingTokens.Enqueue(new Token(TokenKind.InterpolatedIdentifier, nameSpan, name, [], []));

                        return contentToken;
                    }
                    else
                    {
                        // No content, just the identifier
                        _position = nameSpan.End;
                        return new Token(TokenKind.InterpolatedIdentifier, nameSpan, name, [], []);
                    }
                }
                else if (Peek() == '{')
                {
                    // ${expression} - emit content first if any
                    if (sb.Length > 0)
                    {
                        var contentSpan = new TextSpan(start, _position - start);
                        var contentToken = new Token(TokenKind.StringContent, contentSpan, sb.ToString(), [], []);

                        // Queue the InterpolationStart token and switch to expression mode
                        var interpStart = _position;
                        _position += 2; // Skip ${
                        _pendingTokens.Enqueue(new Token(TokenKind.InterpolationStart, new TextSpan(interpStart, 2), null, [], []));
                        EnterInterpolation(raw);

                        return contentToken;
                    }
                    else
                    {
                        // No content, just the interpolation start
                        var interpStart = _position;
                        _position += 2; // Skip ${
                        EnterInterpolation(raw);
                        return new Token(TokenKind.InterpolationStart, new TextSpan(interpStart, 2), null, [], []);
                    }
                }
                else
                {
                    // $ followed by neither a name nor a brace - treat as literal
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

        // End of string content: the content, if any, then the end of the string.
        var lastContentSpan = new TextSpan(start, _position - start);
        var stringEnd = ScanStringEnd(raw, lastContentSpan);
        if (sb.Length == 0)
            return stringEnd;

        _pendingTokens.Enqueue(stringEnd);
        return new Token(TokenKind.StringContent, lastContentSpan, sb.ToString(), [], []);
    }

    /// <summary>
    /// Scans the closing delimiter of the string being scanned and returns to the
    /// enclosing mode. An unterminated string, one that reaches the end of its line
    /// or of the file, is reported against its last content
    /// (<paramref name="contentSpan"/>), unless a string inside it already was at the same
    /// place, and ends in a zero-length <see cref="TokenKind.StringEnd"/>, so that the
    /// parser closes it there and the next line is read as usual.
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
            // An interpolation still open at the end of the file, or at the end of the
            // line in a non-raw string, ends there in a zero-length '}'. Its string's
            // content scanner then ends the string at the same place, and it or one inside
            // it is reported unterminated, so the missing '}' is not reported as well.
            ExitInterpolation();
            return new Token(TokenKind.InterpolationEnd, new TextSpan(_position, 0), null, leadingTrivia, []);
        }

        if (Current == '}')
        {
            var interpolation = _interpolations.Pop();
            _position++;
            if (interpolation.BraceDepth == 1)
            {
                // End of expression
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

        // Normal token scanning within expression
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
            // Nested string (regular or raw) within an interpolation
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

    /// <summary>
    /// Enters the expression of a <c>${ … }</c> whose <c>${</c> has just been scanned.
    /// </summary>
    private void EnterInterpolation(bool raw)
    {
        _modeStack.Push(LexerMode.InExpression);
        _interpolations.Push(new Interpolation(BraceDepth: 1, InRawString: raw));
    }

    /// <summary>
    /// Leaves the current <c>${ … }</c> for its string, whatever braces are open in it.
    /// </summary>
    private void ExitInterpolation()
    {
        _modeStack.Pop();
        _interpolations.Pop();
    }

    /// <summary>
    /// Scans trivia. Trailing trivia ends after the first line break; inside an
    /// interpolation of a non-raw string, all trivia ends before it, so that
    /// <see cref="ScanExpressionToken"/> ends the string there.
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
    /// Scans a block comment. One that the file ends in is left where it is: it hides the rest of the file, so it is
    /// a token (<see cref="ScanUnterminatedBlockComment"/>), which the parser cannot miss.
    /// </summary>
    private bool TryScanBlockComment(ImmutableArray<SyntaxTrivia>.Builder trivia)
    {
        var start = _position;
        _position += 2; // Skip /*
        var depth = 1;

        // Inside an interpolation of a non-raw string, a comment ends at its line break
        // as the string does, so that it cannot carry the string onto the next line.
        // Only the string is reported then: the comment may well close on a later line.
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

        if (HardKeywords.TryGetValue(text, out var hardKind))
            return (hardKind, text);

        if (SoftKeywords.TryGetValue(text, out var softKind))
            return (softKind, text);

        return (TokenKind.Identifier, text);
    }

    /// <summary>
    /// Scans a name in backticks: an identifier or keyword, never read as a keyword. Its
    /// value is the name without the backticks. A malformed one is reported and still
    /// yields an identifier, so that the parser does not report follow-on errors:
    /// <list type="bullet">
    /// <item>without a closing backtick, it ends after its name characters, and the rest
    /// of the line is read as usual;</item>
    /// <item>one that holds no name, or text that is not one, ends at its closing
    /// backtick.</item>
    /// </list>
    /// Where there is no name to give, the value is the text as written, backticks
    /// included, which equals no real name.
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
    /// Finds the backtick that closes an escaped identifier: the next one from
    /// <paramref name="position"/> on the same line. One that belongs to the code after
    /// an identifier left open does not count: one inside a string or character literal or
    /// a comment, one after the end of the interpolation, or one that opens another name.
    /// The scan only has to end a malformed name well, so it reads literals and comments
    /// approximately: see <see cref="FindClosingQuote"/> and the cases below.
    /// </summary>
    /// <returns>The backtick's position, or <see langword="null"/> if there is none.</returns>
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

                // A quote written against a name, as in a"b, opens no string literal.
                case '"' when !IsIdentifierPart(Source[i - 1]) && FindClosingQuote(i) is { } quote:
                    i = quote;
                    break;
            }
        }

        return null;
    }

    /// <summary>
    /// Finds the quote that closes the string literal opened at <paramref name="open"/>
    /// on the same line. It does not look inside interpolations: a string nested in one
    /// ends the literal at its own opening quote.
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
    /// Scans a numeric literal. An unsuffixed integer literal produces an
    /// <see cref="TokenKind.IntegerLiteral"/> whose value is an <see cref="int"/> when
    /// it fits and a <see cref="long"/> otherwise (the binder types it); an
    /// <c>L</c> suffix produces a <see cref="TokenKind.LongLiteral"/>.
    /// </summary>
    private (TokenKind Kind, object? Value) ScanNumber()
    {
        var start = _position;

        if (Current == '0' && Peek() is 'x' or 'X')
            return ScanRadixInteger(start, radix: 16, IsHexDigit);

        if (Current == '0' && Peek() is 'b' or 'B')
            return ScanRadixInteger(start, radix: 2, static c => c is '0' or '1');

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
        if (Current is 'e' or 'E')
        {
            isFloat = true;
            _position++;
            if (Current is '+' or '-')
                _position++;
            ScanDigits(char.IsDigit);
        }

        // Check for suffix
        var isExplicitFloat = Current is 'f' or 'F';
        var isLong = !isExplicitFloat && Current is 'L' or 'l';
        var digitsEnd = _position;
        if (isExplicitFloat || isLong)
            _position++;

        var text = Source.Text[start.._position];
        var digits = Source.Text[start..digitsEnd].Replace("_", "", StringComparison.Ordinal);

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
    /// Scans a character literal. A malformed one reports its error (a malformed
    /// escape, and the literal itself when it has no closing quote), skips to its
    /// closing quote on the same line, and still yields a character token so
    /// that the parser does not report follow-on errors.
    /// </summary>
    private (TokenKind Kind, object? Value) ScanCharacter()
    {
        var start = _position;
        _position++; // Skip opening '

        char? value;
        if (Current == '\\')
        {
            // A malformed escape has already been reported; the literal itself is
            // reported only when it is also unterminated.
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
    /// Advances past the closing <c>'</c> of a malformed character literal, stopping
    /// at the end of the line if there is none.
    /// </summary>
    /// <returns>Whether the literal has a closing <c>'</c>.</returns>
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

        // A backslash at the end of a line or of the file escapes nothing: the line
        // break is left to the enclosing literal, which then reports itself
        // unterminated. SourceText has already normalized line endings to '\n'.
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
        Diagnostics.Report(DiagnosticDescriptors.Lexer.InvalidUnicodeEscape, span, Source.GetText(span));
        return null;
    }

    private TokenKind ScanOperatorOrPunctuation()
    {
        var c = Current;

        // '?.', '??' and '?[' are single tokens, formed by maximal munch.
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

    /// <summary>
    /// The value of a hexadecimal (or binary or decimal) digit character.
    /// </summary>
    private static int HexValue(char c) => c <= '9' ? c - '0' : (c | 0x20) - 'a' + 10;

    private static bool IsHexDigit(char c) =>
        char.IsDigit(c) || c is (>= 'a' and <= 'f') or (>= 'A' and <= 'F');

    /// <summary>
    /// The span of the character at the current position. The two halves of a surrogate pair are
    /// one character; half of one alone is a character of its own.
    /// </summary>
    private TextSpan CurrentCharacterSpan => new(_position, char.IsSurrogatePair(Current, Peek()) ? 2 : 1);

    /// <summary>
    /// Reports the character at the current position as invalid and advances past it.
    /// </summary>
    private void SkipInvalidCharacter()
    {
        var span = CurrentCharacterSpan;
        Diagnostics.Report(DiagnosticDescriptors.Lexer.InvalidCharacter, span, Source.GetText(span));
        _position = span.End;
    }

    /// <summary>
    /// Reports the escape sequence of the character at the current position, which follows its
    /// backslash, as invalid and advances past it.
    /// </summary>
    private void SkipInvalidEscapedCharacter()
    {
        var character = CurrentCharacterSpan;
        var span = new TextSpan(character.Start - 1, character.Length + 1);
        Diagnostics.Report(DiagnosticDescriptors.Lexer.InvalidEscapeSequence, span, Source.GetText(character));
        _position = span.End;
    }

    // Diagnostic reporting helpers
    /// <summary>
    /// Reports the string cut off at the current position, unless a string inside it was
    /// cut off there too: the inner one ends first, and the outer one is cut off only
    /// because of it.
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

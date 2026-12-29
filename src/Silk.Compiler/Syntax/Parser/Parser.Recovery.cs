using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

/// <summary>
/// Error recovery. Recovery is coarse: the parser recovers only at statements and at
/// declarations or type members. Any error inside one, in an expression, a list, a type
/// or a string, is reported once and abandons the statement or declaration it is in
/// (<see cref="Error"/>). The abandoned construct becomes one error node holding the
/// tokens it consumed and the tokens skipped after them (<see cref="SkipAbandoned"/>).
/// Two errors abandon the whole top-level declaration instead (<see cref="RecoversFrom"/>): code that
/// nests too deeply, and an error at the end of the file. One error may abandon nothing: a statement without the
/// <c>{</c> of its body is parsed with the body that it has (<see cref="ParseBody"/>).
/// </summary>
internal sealed partial class Parser
{
    /// <summary>
    /// Where the parser recovers, which decides where skipping stops.
    /// </summary>
    private enum RecoveryScope
    {
        /// <summary>A statement in a block: up to a <c>;</c> or a new line that does not continue it, or the block's <c>}</c>.</summary>
        Statement,

        /// <summary>A member in a type body: up to the next member, or the body's <c>}</c>.</summary>
        TypeMember,

        /// <summary>A declaration, namespace directive or import: up to the next one of them.</summary>
        TopLevel,
    }

    /// <summary>
    /// Abandons the construct being parsed, after its one error is reported, up to the recovery
    /// point that takes it (<see cref="RecoversFrom"/>).
    /// </summary>
    private class AbandonedSyntaxException(string message) : Exception(message);

    /// <summary>
    /// The start of the last error the parser reported, or left to the lexer's own error
    /// (<see cref="_lexerErrorStarts"/>, <see cref="ExpectCloseBrace"/>), so that a construct abandoned
    /// where an inner one already failed (an unclosed block at the end of the file
    /// inside another) reports nothing more there. The recovery points also read it, to keep the
    /// token an error was reported at in the construct that failed.
    /// </summary>
    private int _lastErrorStart = -1;

    /// <summary>
    /// Where the errors of the lexer start. The parser recovers from its own errors there as from any other,
    /// but does not report them.
    /// </summary>
    private readonly HashSet<int> _lexerErrorStarts = [];

    /// <summary>
    /// The position of the last keyword, or modifier before one, that an error was reported at where it does
    /// not belong, as in <c>let var X</c>, and that has a name after it. After the header of a type, as in
    /// <c>class A private Int X</c>, the modifier needs no keyword. What it starts is abandoned with nothing
    /// more reported.
    /// </summary>
    private int _misplacedKeyword = -1;

    /// <summary>
    /// The positions of the first and last of the keywords that <see cref="OffsetOfLastKeyword"/> last looked at.
    /// </summary>
    private (int Start, int Last) _keywordRun = (-1, -1);

    /// <summary>
    /// The position after the last <c>return</c> or <c>throw</c> without a value. Unexpected text there, on the line of
    /// the jump, is its broken value.
    /// </summary>
    private int _bareJumpEnd = -1;

    /// <summary>
    /// The position of the last token that an error was reported at because a <c>{</c> was due there, or that
    /// follows the header of a local function or type on its line, where one could be.
    /// </summary>
    private int _missingOpenBrace = -1;

    /// <summary>
    /// Each position since <see cref="_topLevelStart"/> that <see cref="_missingOpenBrace"/> had.
    /// </summary>
    private readonly HashSet<int> _missingOpenBraces = [];

    /// <summary>
    /// The name of the class or struct whose members are being parsed, or <see langword="null"/> in any other
    /// body. Only an error that abandons the whole top-level declaration leaves it set.
    /// </summary>
    private string? _constructedTypeName;

    /// <summary>
    /// The start of the member that <see cref="IsMeantAsConstructor"/> last looked at, and its answer.
    /// </summary>
    private (int Start, bool IsMeant) _meantAsConstructor = (-1, false);

    /// <summary>
    /// How far <see cref="IsAtBody"/> has read the abandoned statement that it last looked at.
    /// </summary>
    private BodyScan? _bodyScan;

    /// <summary>
    /// The position that the top-level declaration being parsed started at, where no braces are open.
    /// </summary>
    private int _topLevelStart;

    /// <summary>
    /// The positions of each <c>}</c> since <see cref="_topLevelStart"/> that was taken into a broken member
    /// or statement whose <c>{</c> is missing (<see cref="TakeCloseBrace"/>). They close nothing else.
    /// </summary>
    private readonly HashSet<int> _takenCloseBraces = [];

    /// <summary>
    /// The braces of the file, counted when the first broken member or statement ends at a <c>}</c>, or when a
    /// member or declaration is where only a missing <c>}</c> allows it (<see cref="IsInUnclosedDeclaration"/>).
    /// </summary>
    private BraceBalance? _braceBalance;

    /// <summary>
    /// Reports <paramref name="descriptor"/> at the current token and returns the exception
    /// that abandons the statement or declaration around it. Call sites throw it.
    /// </summary>
    private AbandonedSyntaxException Error(DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
        => new(Report(descriptor, Current.Span, args));

    /// <summary>
    /// Reports a parser diagnostic at <paramref name="span"/>, unless the parser or the lexer already
    /// reported one at its start, and returns its formatted message.
    /// </summary>
    private string Report(DiagnosticDescriptor descriptor, TextSpan span, params ReadOnlySpan<object> args)
    {
        var isReported = span.Start == _lastErrorStart || _lexerErrorStarts.Contains(span.Start);
        _lastErrorStart = span.Start;
        if (isReported)
            return new Diagnostic(descriptor, span, [], args).Message;

        return _diagnostics.Report(descriptor, span, args).Message;
    }

    /// <summary>
    /// Reports the text from token <paramref name="start"/> up to the current one, or that token alone, which follows one of the
    /// <paramref name="items"/> on its line. No separator helps before a <c>catch</c> or <c>finally</c> without a <c>try</c>, so that is
    /// what is unexpected.
    /// </summary>
    /// <returns>The formatted message.</returns>
    private string ReportMissingSeparator(int start, string items)
    {
        var first = _tokens[start];
        return first.Kind is TokenKind.CatchKeyword or TokenKind.FinallyKeyword
            ? Report(DiagnosticDescriptors.Parser.UnexpectedToken, first.Span, TokenSpelling.Of(first.Kind))
            : Report(DiagnosticDescriptors.Parser.MissingSeparator, start == _position ? first.Span : SpanFrom(start), items);
    }

    /// <summary>
    /// Parses a statement, or abandons it on its first error and skips to its end. A type that is abandoned
    /// because of the declaration after it (<see cref="IsAtDeclarationAfterHeader"/>) ends before that one.
    /// </summary>
    private Statement ParseStatementOrRecover()
    {
        var (start, nesting, body) = (_position, _nesting, _body);
        try
        {
            var statement = ParseStatement();
            if (!(statement is DeclarationStatement { Declaration: var type } && IsAtDeclarationAfterHeader(type)))
                return statement;

            _nesting = nesting;
            MissOpenBrace(_position);
            var message = ReportDeclarationAfterHeader(RecoveryScope.Statement);
            return new ExpressionStatement(new ErrorExpression(SpanFrom(start), message, TokensFrom(start)), null);
        }
        catch (AbandonedSyntaxException abandoned) when (RecoversFrom(abandoned, RecoveryScope.Statement))
        {
            (_nesting, _body) = (nesting, body);
            SkipAbandoned(start, RecoveryScope.Statement);
            return new ExpressionStatement(
                new ErrorExpression(SpanFrom(start), abandoned.Message, TokensFrom(start)), null);
        }
    }

    /// <summary>
    /// Parses a declaration or type member with <paramref name="parse"/>, or abandons it on
    /// its first error and skips to the next one. One that starts at a misplaced keyword
    /// (<see cref="_misplacedKeyword"/>) belongs to that error, and is abandoned at once: it only
    /// declares its name. So does one after the header of a type, on its line, which abandons the type
    /// (<see cref="IsAtDeclarationAfterHeader"/>).
    /// </summary>
    private SyntaxNode ParseDeclarationOrRecover(Func<SyntaxNode> parse, RecoveryScope scope, TokenKind? owner = null)
    {
        var (start, nesting, body) = (_position, _nesting, _body);
        string message;
        if (start == _misplacedKeyword)
        {
            message = Report(DiagnosticDescriptors.Parser.UnexpectedToken, Current.Span, DescribeCurrent());
            var (isAfterVar, isAtType) = (Peek(-1).Kind == TokenKind.VarKeyword, IsAfterStartOfType());
            _position += OffsetPastModifiers() + 1;

            // Any other keyword before the name, as in 'var let let X', belongs to the same error.
            while (!IsAtStartOfLine() && (IsModifier(Current.Kind) || IsDeclarationKeyword(Current.Kind)))
                Advance();
            SkipAbandoned(start, scope);

            // So does the keyword before another type, as in 'func F(x: class Int): class Int { }'.
            if (isAtType && IsAfterStartOfType()
                && PeekPastModifiers() is TokenKind.ClassKeyword or TokenKind.StructKeyword or TokenKind.InterfaceKeyword or TokenKind.ObjectKeyword or TokenKind.EnumKeyword)
                (_misplacedKeyword, _lastErrorStart) = (_position, Current.Span.Start);

            return new ErrorNode(SpanFrom(start), message, TokensFrom(start), isAfterVar, isAtType);
        }

        var isDeclarationNext = false;
        try
        {
            var declaration = parse();
            if (!IsAtDeclarationAfterHeader(declaration))
                return declaration;

            message = ReportDeclarationAfterHeader(scope, owner);
            var keyword = OffsetPastModifiers();
            isDeclarationNext = IsOnLineUpTo(keyword)
                && (IsKeywordAsDeclaredName(keyword + 1)
                    || AbandonedDeclaration.StartsWithoutKeyword(CollectionsMarshal.AsSpan(_tokens), _position));
        }
        catch (AbandonedSyntaxException abandoned) when (RecoversFrom(abandoned, scope))
        {
            message = abandoned.Message;
        }

        // On the line of other code, skipping does not stop at a declaration without a keyword or with one as its name.
        (_nesting, _body) = (nesting, body);
        if (!isDeclarationNext)
            SkipAbandoned(start, scope);
        if (Current.Span.Start == _lastErrorStart && !IsAtStartOfLine() && Current.Kind is not (TokenKind.NamespaceKeyword or TokenKind.ImportKeyword))
            _misplacedKeyword = _position;
        return new ErrorNode(SpanFrom(start), message, TokensFrom(start));
    }

    /// <summary>
    /// Whether the token before the current one, on its line, is one that a type may follow, as the <c>:</c> in
    /// <c>let A: class Int</c>.
    /// </summary>
    private bool IsAfterStartOfType() => !IsAtStartOfLine() && Peek(-1).Kind switch
    {
        TokenKind.Colon or TokenKind.LessThan or TokenKind.OpenParen or TokenKind.Comma or TokenKind.Ampersand
            or TokenKind.AsKeyword or TokenKind.IsKeyword or TokenKind.RefKeyword or TokenKind.ExtensionKeyword => true,
        TokenKind.GreaterThan => Peek(-2).Kind == TokenKind.Minus,
        TokenKind.Question => Peek(-2).Kind == TokenKind.AsKeyword,
        _ => false,
    };

    /// <summary>
    /// Whether <paramref name="declaration"/>, which was just parsed, is a type that ended with its header, and
    /// the current token is a modifier or a keyword that starts a declaration or a member, on the same line. It
    /// abandons the type, also when it is a modifier with no declaration after it.
    /// </summary>
    private bool IsAtDeclarationAfterHeader(SyntaxNode declaration)
        => IsTypeWithoutBody(declaration)
            && !IsAtStartOfLine()
            && (IsModifier(Current.Kind) || IsMemberKeyword(Current.Kind));

    /// <summary>
    /// Reports the current token, which abandons the type before it (<see cref="IsAtDeclarationAfterHeader"/>):
    /// the separator is missing when a declaration that may be there has its keyword on that line
    /// (<see cref="MayStartIn"/>), and the token is unexpected otherwise, as in <c>class A private Int X</c>.
    /// </summary>
    /// <returns>The formatted message.</returns>
    private string ReportDeclarationAfterHeader(RecoveryScope scope, TokenKind? owner = null)
    {
        var keyword = OffsetPastModifiers();
        return MayStartIn(scope, Peek(keyword).Kind, owner) && IsOnLineUpTo(keyword)
            ? Report(DiagnosticDescriptors.Parser.MissingSeparator, Current.Span, NounOf(scope))
            : Report(DiagnosticDescriptors.Parser.UnexpectedToken, Current.Span, DescribeCurrent());
    }

    /// <summary>
    /// Whether the recovery point of a construct in <paramref name="scope"/> takes
    /// <paramref name="abandoned"/>. A statement or member leaves an error at the end of the file
    /// to the top-level declaration, because the body it is in has no <c>}</c> either.
    /// </summary>
    private bool RecoversFrom(AbandonedSyntaxException abandoned, RecoveryScope scope)
        => scope == RecoveryScope.TopLevel || (!IsAtEnd && abandoned is not NestingTooDeepException);

    /// <summary>
    /// Skips a run of tokens that starts no declaration or member, as one error node with
    /// one diagnostic over the run.
    /// </summary>
    private ErrorNode SkipRun(RecoveryScope scope, DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
    {
        var start = _position;
        SkipAbandoned(start, scope);
        var span = SpanFrom(start);
        return new ErrorNode(span, Report(descriptor, span, args), TokensFrom(start));
    }

    /// <summary>
    /// Ends the header of a type that has no body. Parameters without their <c>(</c> on its line
    /// (<see cref="FindEndOfUnopenedParameters"/>) abandon the type, and belong to it with the body after them.
    /// </summary>
    private void EndTypeHeader()
    {
        if (IsAtStartOfLine() || FindEndOfUnopenedParameters() is not { } end)
            return;

        var error = Error(DiagnosticDescriptors.Parser.UnexpectedToken, DescribeCurrent());
        _position = end;
        throw error;
    }

    /// <summary>
    /// Expects the <c>{</c> of a type that must have a body. Parameters where it is due
    /// (<see cref="FindEndOfUnopenedParameters"/>) belong to the abandoned type.
    /// </summary>
    private Token ExpectTypeBody()
    {
        if (Check(TokenKind.OpenBrace) || IsAtStartOfLine() || FindEndOfUnopenedParameters() is not { } end)
            return Expect(TokenKind.OpenBrace);

        var error = MissingToken(TokenKind.OpenBrace);
        _position = end;
        throw error;
    }

    /// <summary>
    /// The index of the token after the parameters that start at the current token, after the header of a type,
    /// and whose <c>(</c> is missing, as in <c>class A let N: Int) { }</c>. They end after their <c>)</c>. Without
    /// one, they end at a <c>;</c>, at the end of the enclosing body, at any declaration but a <c>let</c> or
    /// <c>var</c>, at one of those after braces, and at a new line, unless it starts with a <c>,</c>, a <c>)</c>, a
    /// <c>{</c> or the <c>></c> of type arguments, or the line before it is unfinished: it ends in a <c>,</c>, or
    /// in a token such as <c>+</c> or <c>.</c> and no <c>let</c>, <c>var</c> or modifier follows.
    /// </summary>
    /// <returns>
    /// The index, or <see langword="null"/> when no <c>)</c> or <c>,</c> outside brackets and type arguments shows
    /// that the text is parameters: it may be a declaration of its own. Parameters without a <c>let</c>,
    /// <c>var</c> or modifier give <see langword="null"/> too. Skipping does not stop in them, so they are left to
    /// be reported like any other text that starts no declaration (<see cref="AddDeclaration"/>).
    /// </returns>
    private int? FindEndOfUnopenedParameters()
    {
        var awaited = new AwaitedClosers();
        var (hasKeyword, hasComma) = (false, false);

        // The number of '<' that may have opened type arguments, and whether a ',' came after the first one. It
        // separates parameters only if they are no type arguments.
        var (typeArguments, hasCommaInThem) = (0, false);
        var offset = 0;
        for (; !IsAtEndOfParameters(); offset++)
        {
            var kind = Peek(offset).Kind;
            if (awaited.Count == 0)
            {
                if (kind == TokenKind.CloseParen)
                    return hasKeyword ? _position + offset + 1 : null;

                hasKeyword |= kind is TokenKind.LetKeyword or TokenKind.VarKeyword || IsModifier(kind);
                if (kind == TokenKind.LessThan)
                {
                    typeArguments++;
                }
                else if (typeArguments == 0)
                {
                    hasComma |= kind == TokenKind.Comma;
                }
                else if (kind == TokenKind.Comma)
                {
                    hasCommaInThem = true;
                }
                else if (kind == TokenKind.GreaterThan)
                {
                    if (Peek(offset - 1).Kind != TokenKind.Minus && --typeArguments == 0)
                        hasCommaInThem = false;
                }
                else if (!AbandonedDeclaration.MayBeInTypeArguments(kind))
                {
                    hasComma |= hasCommaInThem;
                    (typeArguments, hasCommaInThem) = (0, false);
                }
            }

            awaited.Track(kind);
        }

        return hasKeyword && (hasComma || hasCommaInThem) ? _position + offset : null;

        bool IsAtEndOfParameters()
        {
            var (previous, kind) = (Peek(offset - 1).Kind, Peek(offset).Kind);
            if (kind == TokenKind.EndOfFile)
                return true;

            var startsLine = offset > 0 && IsAtStartOfLine(offset);
            var startsParameter = kind is TokenKind.LetKeyword or TokenKind.VarKeyword || IsModifier(kind);
            if (awaited.Count > 0)
                return startsLine && StartsOtherDeclaration() && !awaited.Contains(TokenKind.CloseBrace) && !awaited.Contains(TokenKind.StringEnd);

            return kind is TokenKind.Semicolon or TokenKind.CloseBrace or TokenKind.InterpolationEnd
                || (startsLine && previous != TokenKind.Comma
                    && kind is not (TokenKind.CloseParen or TokenKind.Comma or TokenKind.OpenBrace)
                    && !(kind == TokenKind.GreaterThan && typeArguments > 0)
                    && (startsParameter || IsModifier(previous) || MayEndHeaderPart(offset - 1)))
                || (previous == TokenKind.CloseBrace && startsParameter)
                || StartsOtherDeclaration();
        }

        // One with no name after it is a parameter's name or starts a default value. The modifiers before it are
        // looked past only from the first one, so that the time stays linear.
        bool StartsOtherDeclaration()
        {
            var keyword = IsModifier(Peek(offset).Kind) && !IsModifier(Peek(offset - 1).Kind) ? OffsetPastModifiers(offset) : offset;
            return IsMemberKeyword(Peek(keyword).Kind)
                && Peek(keyword).Kind is not (TokenKind.LetKeyword or TokenKind.VarKeyword)
                && (IsIdentifier(Peek(keyword + 1).Kind) || Peek(keyword + 1).Kind == TokenKind.OpenParen);
        }
    }

    /// <summary>
    /// Takes each <c>}</c> at the current token into <paramref name="member"/>, a broken member that started at
    /// token <paramref name="start"/>, while it does not close the type around the member
    /// (<see cref="TakeCloseBrace"/>). It may be the member's own when the member opened no body. Braces are no body
    /// in a member that an error found without its <c>{</c>, or in text that starts no member: there they
    /// belong to statements. In any other member, <see cref="HasOwnBody"/> tells. Text after the <c>}</c> on
    /// its line that starts no member belongs to the same broken member, with what follows it up to the next
    /// member. So does an accessor after that of a property, which may lack its <c>{</c> too.
    /// </summary>
    private ErrorNode TakeCloseBraces(ErrorNode member, int start, int? typeIndentation)
    {
        if (!Check(TokenKind.CloseBrace))
            return member;

        var declaration = member.Declaration;
        var isProperty = declaration is { Keyword: TokenKind.LetKeyword or TokenKind.VarKeyword };
        if (declaration is not null && _missingOpenBrace < start && HasOwnBody(start, isProperty))
            return member;

        var end = _position;
        while (TakeCloseBrace(typeIndentation))
        {
            if ((!IsAtStartOfLine() && !IsAtMemberStart())
                || (isProperty && IsAtAccessor()))
                SkipAbandoned(_position, RecoveryScope.TypeMember);
        }

        return _position == end ? member : new ErrorNode(SpanFrom(start), member.Message, TokensFrom(start), member.IsAfterVar, member.IsAtType);
    }

    /// <summary>
    /// What a <c>{</c> at some token of a broken member belongs to, unless something right before it tells more.
    /// </summary>
    private enum BraceOwner
    {
        /// <summary>The member: the <c>{</c> opens its body.</summary>
        Member,

        /// <summary>The keyword before it, such as an <c>if</c> or a <c>for</c>, whose braces are due.</summary>
        Keyword,

        /// <summary>A statement, or a default value that started with a keyword.</summary>
        Statement,
    }

    /// <summary>
    /// Whether the broken member from token <paramref name="start"/> to the current one opened a body: it has a
    /// <c>{</c> that belongs to no statement and to no default value, and is in no string and in no brackets
    /// that close. Braces that closed before the last error, which abandoned the member, were parsed as part of
    /// its header, or as the body of an accessor. In a property, only the last accessor counts, because each has
    /// a body of its own. One that is the last token has none, and then the one before it counts.
    /// </summary>
    private bool HasOwnBody(int start, bool isProperty)
    {
        var (hasBody, owner, isAccessorHeader) = (false, BraceOwner.Member, false);
        Stack<(TokenKind Closer, bool HasBody, BraceOwner Owner)> brackets = [];
        for (var i = start + 1; i < _position; i++)
        {
            var offset = i - _position;
            var (previous, kind) = (Peek(offset - 1).Kind, _tokens[i].Kind);
            if (HasBracesAfter(offset))
                owner = BraceOwner.Keyword;
            else if (owner == BraceOwner.Member && IsFromLastError(i) && StartsStatementLine(offset, brackets.Count > 0))
                owner = BraceOwner.Statement;

            switch (kind)
            {
                case TokenKind.StringStart:
                    i = EndOfString(i);
                    break;
                case TokenKind.OpenBrace:
                    i = EndOfBraces(i);
                    var next = i + 1 < _position ? _tokens[i + 1].Kind : TokenKind.EndOfFile;
                    var isDefaultValue = brackets.Count > 0 && (previous == TokenKind.Equals || next == TokenKind.Comma);
                    if (!IsFromLastError(i))
                    {
                        hasBody |= isAccessorHeader && brackets.Count == 0;
                        owner = BraceOwner.Member;
                        break;
                    }

                    // Only a body can come right after other braces.
                    hasBody |= owner == BraceOwner.Member && !isDefaultValue;
                    owner = owner == BraceOwner.Member || next == TokenKind.OpenBrace ? BraceOwner.Member : BraceOwner.Statement;
                    break;
                case TokenKind.OpenParen or TokenKind.OpenBracket or TokenKind.QuestionOpenBracket:
                    brackets.Push((CloserOf(kind)!.Value, hasBody, owner));
                    break;
                case TokenKind.CloseParen or TokenKind.CloseBracket:
                    if (brackets.TryPeek(out var bracket) && bracket.Closer == kind)
                        (_, hasBody, owner) = brackets.Pop();
                    else if (kind == TokenKind.CloseParen && brackets.Count == 0 && owner == BraceOwner.Statement)
                        owner = BraceOwner.Member; // It closes a list whose '(' is missing.
                    break;
                case TokenKind.Equals when brackets.Count == 0:
                    isAccessorHeader = false;
                    break;

                // The next parameter, or the type after a list without its ')'.
                case TokenKind.Comma or TokenKind.Colon when brackets.Count > 0 && owner == BraceOwner.Statement:
                    owner = BraceOwner.Member;
                    break;
                case TokenKind.GetKeyword or TokenKind.SetKeyword when isProperty && i + 1 < _position
                    && (previous is not (TokenKind.Dot or TokenKind.QuestionDot) || IsAtStartOfLine(offset))
                    && (owner == BraceOwner.Member || IsModifier(previous) || IsAtStartOfLine(offset) || MayEndHeaderPart(offset - 1)):
                    (hasBody, owner, isAccessorHeader) = (false, BraceOwner.Member, true);
                    brackets.Clear();
                    break;
            }
        }

        return hasBody;

        bool IsFromLastError(int index) => index >= _position || _tokens[index].Span.Start >= _lastErrorStart;

        int EndOfString(int open)
        {
            var depth = 0;
            for (var i = open; i < _position; i++)
            {
                if (_tokens[i].Kind == TokenKind.StringStart)
                    depth++;
                else if (_tokens[i].Kind == TokenKind.StringEnd && --depth == 0)
                    return i;
            }

            return _position;
        }

        int EndOfBraces(int open)
        {
            var depth = 0;
            for (var i = open; i < _position; i++)
            {
                if (_tokens[i].Kind == TokenKind.StringStart)
                    i = EndOfString(i);
                else if (_tokens[i].Kind == TokenKind.OpenBrace)
                    depth++;
                else if (_tokens[i].Kind == TokenKind.CloseBrace && !_takenCloseBraces.Contains(i) && --depth == 0)
                    return i;
            }

            return _position;
        }
    }

    /// <summary>
    /// Whether the token <paramref name="offset"/> places after the current one, in a broken member, is a
    /// keyword of a statement or an expression that has braces after it, and not a keyword used as a name. It is
    /// a name when it is written against a <c>.</c>, where a declaration's name is due (<see cref="IsNameInHeader"/>),
    /// and before a token that cannot follow the keyword, as in <c>Foo&lt;if></c>, or a <c>.</c> written against
    /// it, as in <c>if.Foo</c>. An <c>object</c> counts only
    /// as a value, because it can be a parameter's name too.
    /// </summary>
    private bool HasBracesAfter(int offset)
    {
        var (previous, kind, next) = (Peek(offset - 1).Kind, Peek(offset).Kind, Peek(offset + 1).Kind);
        if (kind == TokenKind.ObjectKeyword)
            return previous == TokenKind.Equals;

        return (kind is TokenKind.IfKeyword or TokenKind.ElseKeyword or TokenKind.WhenKeyword or TokenKind.TryKeyword
                or TokenKind.CatchKeyword or TokenKind.FinallyKeyword || IsLoopKeyword(kind))
            && (IsIdentifier(next) || IsExpressionStart(next) || next is TokenKind.LetKeyword or TokenKind.VarKeyword)
            && !(previous is (TokenKind.Dot or TokenKind.QuestionDot) && IsAttachedToPrevious(offset))
            && !(next == TokenKind.Dot && IsAttachedToPrevious(offset + 1))
            && !(IsDeclarationKeyword(previous) && !IsAtStartOfLine(offset) && IsNameInHeader(previous, offset));
    }

    /// <summary>
    /// Whether the token <paramref name="offset"/> places after the current one, in a broken member, starts a
    /// line that is more likely a statement than more of the header: it starts an expression, after a token
    /// that a header can end with, or after a <c>.</c>, if it is no name (rule 5.5.8). These continue the
    /// header: a <c>(</c>, a <c>.</c>, a <c>by</c>, a <c>+</c> or <c>-</c>, also that of a <c>-></c>, a name with a
    /// <c>{</c>, <c>?</c>, <c>,</c> or <c>></c> after it, which may be a type, and a parameter, which is a name
    /// with a <c>:</c> after it or, <paramref name="inBrackets"/>, with another name.
    /// </summary>
    private bool StartsStatementLine(int offset, bool inBrackets)
    {
        var (kind, next) = (Peek(offset).Kind, Peek(offset + 1).Kind);
        return IsAtStartOfLine(offset)
            && (MayEndHeaderPart(offset - 1) || (Peek(offset - 1).Kind is TokenKind.Dot or TokenKind.QuestionDot && !IsIdentifier(kind)))
            && (IsIdentifier(kind)
                ? kind != TokenKind.ByKeyword
                    && next is not (TokenKind.Colon or TokenKind.OpenBrace or TokenKind.Question or TokenKind.Comma or TokenKind.GreaterThan)
                    && !(inBrackets && IsIdentifier(next))
                : IsExpressionStart(kind)
                    && kind is not (TokenKind.OpenParen or TokenKind.OpenBrace or TokenKind.Plus or TokenKind.Minus or TokenKind.Dot));
    }

    /// <summary>
    /// Whether a part of a header, or an expression, may end with the token <paramref name="offset"/> places
    /// after the current one, so that what follows it is not the name or the type that is due after it.
    /// </summary>
    private bool MayEndHeaderPart(int offset)
        => _position + offset is >= 0 and var index && index < _tokens.Count && MayEndHeaderPart(CollectionsMarshal.AsSpan(_tokens), index);

    /// <summary>
    /// Whether a part of a header, or an expression, may end with the one of <paramref name="tokens"/> at <paramref name="index"/>.
    /// </summary>
    internal static bool MayEndHeaderPart(ReadOnlySpan<Token> tokens, int index) => tokens[index].Kind switch
    {
        TokenKind.ByKeyword or TokenKind.ExtensionKeyword => false,
        TokenKind.GreaterThan => index == 0 || tokens[index - 1].Kind != TokenKind.Minus, // Not the '->' of a function type.
        TokenKind.QuestionQuestion => index > 0 && tokens[index - 1].IsJoinedTo(tokens[index]), // Meant as part of a type, as in 'Int??'.
        TokenKind.CloseParen or TokenKind.CloseBracket or TokenKind.CloseBrace or TokenKind.Question
            or TokenKind.InitKeyword or TokenKind.SubscriptKeyword or TokenKind.GetKeyword or TokenKind.SetKeyword
            or TokenKind.TrueKeyword or TokenKind.FalseKeyword or TokenKind.NullKeyword or TokenKind.SelfKeyword
            or TokenKind.StringEnd or (>= TokenKind.IntegerLiteral and <= TokenKind.RawStringLiteral) => true,
        var kind => IsIdentifier(kind),
    };

    /// <summary>
    /// Whether the keyword <paramref name="offset"/> places after the current token, right after the
    /// <paramref name="declaration"/> keyword, is used as the declared name, as in <c>func if(x: Int)</c>:
    /// a parameter list or the body of a type follows it. The body of a type is empty or
    /// starts with a member, which in an enum is a name with a <c>,</c>, a <c>=</c> or the <c>}</c> after it.
    /// </summary>
    private bool IsNameInHeader(TokenKind declaration, int offset)
    {
        var (first, second) = (Peek(offset + 2).Kind, Peek(offset + 3).Kind);
        return Peek(offset + 1).Kind switch
        {
            TokenKind.OpenParen => second == TokenKind.Colon || (IsIdentifier(first) && IsIdentifier(second)) || IsModifier(first)
                || first is TokenKind.CloseParen or TokenKind.LetKeyword or TokenKind.VarKeyword or TokenKind.VarargKeyword,
            TokenKind.OpenBrace => declaration switch
            {
                TokenKind.FuncKeyword or TokenKind.LetKeyword or TokenKind.VarKeyword => false,
                _ when first == TokenKind.CloseBrace => true,
                TokenKind.EnumKeyword => IsIdentifier(first) && second is (TokenKind.Comma or TokenKind.Equals or TokenKind.CloseBrace),
                _ => IsModifier(first) || IsMemberKeyword(first),
            },
            _ => false,
        };
    }

    /// <summary>
    /// Whether the lines show that the <c>}</c> at the current token closes the body whose owner is indented by
    /// <paramref name="ownerIndentation"/> (<see cref="IndentationOfOwner(Token, int)"/>) and not the broken member or statement
    /// before it, so that the extra <c>}</c> of the file is a later one. They do when the <c>}</c> starts a line
    /// that is indented no deeper than the owner, or when the next token, after a <c>;</c> if there is
    /// one, starts one. A <c>}</c> there must be less deep than the owner, because at the same depth it may be the
    /// one that closes the body.
    /// </summary>
    private bool IsLinedUpWithOwner(int? ownerIndentation)
    {
        if (IsAtStartOfLine() && IndentationOf(Current) <= ownerIndentation)
            return true;

        var offset = Peek(1).Kind == TokenKind.Semicolon && !IsAtStartOfLine(1) ? 2 : 1;
        return IsAtStartOfLine(offset)
            && IndentationOf(Peek(offset)) is var next
            && (Peek(offset).Kind == TokenKind.CloseBrace ? next < ownerIndentation : next <= ownerIndentation);
    }

    /// <summary>
    /// The indentation of the owner of a body, a type or a construct with statements, that has
    /// <paramref name="keyword"/> and whose first member or statement is at token <paramref name="first"/>, or
    /// <see langword="null"/> when that one starts a line that is indented no deeper, so that the lines show nothing.
    /// </summary>
    private int? IndentationOfOwner(Token keyword, int first)
        => IndentationOf(keyword) is var owner && IsAtStartOfLine(first - _position) && IndentationOf(_tokens[first]) <= owner ? null : owner;

    private int? IndentationOfOwner(EnclosingBody body) => body.Owner is { } owner ? IndentationOfOwner(owner, body.First) : null;

    /// <summary>
    /// The number of spaces and tabs that the line of <paramref name="token"/> starts with. A tab counts as
    /// one, so lines that mix them differently are not compared correctly.
    /// </summary>
    private int IndentationOf(Token token)
    {
        var position = token.Span.Start;
        var line = _lexer.Source.Text.AsSpan(position - _lexer.Source.GetLineAndColumn(position).Column + 1);
        return line.IndexOfAnyExcept(' ', '\t') is var length and >= 0 ? length : line.Length;
    }

    /// <summary>
    /// Adds <paramref name="node"/>, which was just parsed, to the declarations or members before it.
    /// An error node that starts no declaration, on the line that the declaration before it ends on,
    /// abandons that declaration when it may be the rest of it (<see cref="MayContinue"/>). Any other one after
    /// a property that may be an accessor of it (<see cref="MayBeAccessor"/>) leaves unknown which it has, and so does
    /// a function <c>get()</c> whose name was reported as a keyword (<see cref="IsFunctionLikeGetter"/>).
    /// The rest of a function or property after its <c>;</c>, as in <c>func F(); { }</c>, abandons it too
    /// (<see cref="IsRestAfterSemicolon"/>), with that <c>;</c>, the last of <paramref name="semicolons"/>.
    /// A declaration right after an error node that ends in a name, on its line, has an unknown modifier
    /// (<see cref="Declaration.HasUnknownModifier"/>).
    /// </summary>
    /// <param name="declarations">The declarations or members before it.</param>
    /// <param name="semicolons">The <c>;</c> after them.</param>
    /// <param name="node">The declaration, member or error node.</param>
    /// <param name="firstToken">The index of its first token.</param>
    /// <param name="scope">Where it is.</param>
    private void AddDeclaration(
        ImmutableArray<SyntaxNode>.Builder declarations, ImmutableArray<Token>.Builder semicolons, SyntaxNode node, int firstToken, RecoveryScope scope)
    {
        if (node is Declaration declaration
            && declarations is [.., ErrorNode]
            && IsIdentifier(_tokens[firstToken - 1].Kind)
            && !_tokens[firstToken - 1].IsLastOnLineBefore(_tokens[firstToken]))
            declaration.HasUnknownModifier = true;
        if (node is not ErrorNode)
            _isAccessorDue = node is PropertyDeclaration { Initializer: null, DelegateTarget: null, Accessors: null };

        if (node is ErrorNode { SkippedTokens: [_, ..] skipped } error
            && declarations is [.., var previous]
            && IsRestOf(previous, skipped, scope))
        {
            var start = _tokens.FindLastIndex(_position - 1, token => token.Span.Start == previous.Span.Start);
            declarations.RemoveAt(declarations.Count - 1);
            if (Peek(-skipped.Length - 1).Kind == TokenKind.Semicolon)
                semicolons.RemoveAt(semicolons.Count - 1);
            node = new ErrorNode(SpanFrom(start), error.Message, TokensFrom(start));
        }
        else if (node is ErrorNode { SkippedTokens: [_, ..] } broken ? MayBeAccessor(broken, scope) : IsFunctionLikeGetter(node))
        {
            var start = _tokens[firstToken];

            // Text on its line before it, or annotations above it, may be an error node of its own.
            var last = declarations.Count - 1;
            while (last >= 0
                && declarations[last] is ErrorNode { SkippedTokens: [.., var end] text }
                && (!end.IsLastOnLineBefore(start) || AbandonedDeclaration.AreAnnotations(text))
                && !AbandonedDeclaration.DeclaresName(text, scope == RecoveryScope.TypeMember))
            {
                start = text[0];
                last--;
            }

            if (last >= 0 && declarations[last] is PropertyDeclaration { HasUnknownAccessors: false } property)
                declarations[last] = property.WithUnknownAccessors();
        }

        declarations.Add(node);
    }

    /// <summary>
    /// Whether <paramref name="skipped"/>, the tokens of an error that ends before the current token, may be the
    /// rest of <paramref name="previous"/>, the declaration before it: text on the line that it ends on, or
    /// after its <c>;</c> (<see cref="IsRestAfterSemicolon"/>).
    /// </summary>
    private bool IsRestOf(SyntaxNode previous, ImmutableArray<Token> skipped, RecoveryScope scope)
    {
        var last = Peek(-skipped.Length - 1);
        if (last.Kind == TokenKind.Semicolon)
            return Peek(-skipped.Length - 2).Span.End == previous.Span.End && IsRestAfterSemicolon(previous, skipped);

        return StartsNoDeclaration(skipped, scope)
            && MayContinue(previous, skipped[0].Kind)
            && last.Span.End == previous.Span.End
            && !IsAtStartOfLine(-skipped.Length);
    }

    /// <summary>
    /// Whether <paramref name="skipped"/>, unexpected text after the <c>;</c> of <paramref name="declaration"/>, can
    /// only be the rest of it, also after more <c>;</c>: a return type, constraints or the body of a function that
    /// has no body, or the type or initializer of a property that has neither.
    /// </summary>
    private static bool IsRestAfterSemicolon(SyntaxNode declaration, ImmutableArray<Token> skipped)
    {
        var text = skipped.AsSpan();
        while (text is [{ Kind: TokenKind.Semicolon }, ..])
            text = text[1..];

        return declaration switch
        {
            FunctionDeclaration { Body: null } => text is [{ Kind: TokenKind.OpenBrace or TokenKind.Equals or TokenKind.Colon or TokenKind.WhereKeyword }, ..]
                or [{ Kind: TokenKind.Minus }, { Kind: TokenKind.GreaterThan }, ..],
            PropertyDeclaration { Type: null, Initializer: null } => text is [{ Kind: TokenKind.Colon or TokenKind.Equals }, ..],
            _ => false,
        };
    }

    /// <summary>
    /// Whether <paramref name="broken"/>, which ends before the current token, may be an accessor of the property
    /// before it: it has a <c>get</c> or <c>set</c> where a name is due, or declares no name. Text without
    /// either belongs to the declaration after it on its line, if there is one and no <c>;</c> before it, as in
    /// <c>[A] let X: Int</c>, and annotations also to one on a later line. A <c>;</c> alone is no accessor.
    /// </summary>
    private bool MayBeAccessor(ErrorNode broken, RecoveryScope scope)
        => AbandonedDeclaration.StartsAccessor(broken.SkippedTokens)
            || ((IsAtEnd || Check(TokenKind.CloseBrace) || broken.SkippedTokens[^1].Kind == TokenKind.Semicolon
                    || (IsAtStartOfLine() && !AbandonedDeclaration.AreAnnotations(broken.SkippedTokens)))
                && broken.SkippedTokens.Any(static token => token.Kind != TokenKind.Semicolon)
                && !AbandonedDeclaration.DeclaresName(broken.SkippedTokens, scope == RecoveryScope.TypeMember));

    /// <summary>
    /// Whether <paramref name="skipped"/>, the tokens of an error in <paramref name="scope"/>, start no
    /// declaration on the line of other code. An <c>init</c> or a <c>subscript</c> starts one only in a type. A
    /// name before the modifiers starts none there, because it more likely belongs to the code before it, as the
    /// <c>readonly</c> in <c>let static readonly private Int X</c>.
    /// </summary>
    private static bool StartsNoDeclaration(ImmutableArray<Token> skipped, RecoveryScope scope)
        => skipped[0].Kind is TokenKind.Identifier or TokenKind.ByKeyword or TokenKind.FieldKeyword or TokenKind.ItKeyword
            || AbandonedDeclaration.From(skipped) is not { Keyword: var keyword }
            || (scope != RecoveryScope.TypeMember && keyword is TokenKind.InitKeyword or TokenKind.SubscriptKeyword);

    /// <summary>
    /// Whether unexpected text that starts with <paramref name="text"/> may be the rest of
    /// <paramref name="declaration"/>, which it follows on its line. It may not after the <c>}</c> of
    /// the declaration's body, and a <c>}</c> ends the header of a type. After a property
    /// or a function, it may still have an accessor or the body after it.
    /// </summary>
    private static bool MayContinue(SyntaxNode declaration, TokenKind text) => declaration switch
    {
        PropertyDeclaration or LocalDeclarationStatement or FunctionDeclaration { Body: not BlockFunctionBody } => true,
        DeclarationStatement statement => MayContinue(statement.Declaration, text),
        _ => IsTypeWithoutBody(declaration) && text != TokenKind.CloseBrace,
    };

    /// <summary>
    /// Whether <paramref name="statement"/> ends in a name alone, and <paramref name="text"/>, which follows it on its line, starts
    /// another expression, as in <c>return a F()</c>. Which of the two is wrong is unknown, so nothing else is reported about the name.
    /// </summary>
    private static bool IsNameBeforeExpression(Statement statement, TokenKind text)
        => LastOperandOf(statement) is IdentifierExpression { TypeArguments: null } && (IsIdentifier(text) || IsExpressionStart(text));

    /// <summary>
    /// Gets the operand that <paramref name="statement"/> ends in, as the <c>c</c> in <c>x = a ?? throw c</c>, or
    /// <see langword="null"/> for a loop or a declaration without a value.
    /// </summary>
    internal static Expression? LastOperandOf(Statement statement)
    {
        var last = statement switch
        {
            ExpressionStatement { Expression: var expression } => expression,
            AssignmentStatement { Value: var value } => value,
            LocalDeclarationStatement { Initializer: var initializer } => initializer,
            _ => null,
        };
        while (true)
        {
            var operand = last switch
            {
                ReturnExpression { Value: var value } => value,
                ThrowExpression { Expression: var thrown } => thrown,
                BinaryExpression { Right: var right } => right,
                UnaryExpression { IsPostfix: false, Operand: var negated } => negated,
                TernaryExpression { WhenFalse: var whenFalse } => whenFalse,
                _ => null,
            };
            if (operand is null)
                return last;
            last = operand;
        }
    }

    private static bool IsTypeWithoutBody(SyntaxNode declaration) => declaration is TypeDeclaration { OpenBrace: null }
        or ObjectDeclaration { OpenBrace: null };

    /// <summary>
    /// Skips what follows the last of <paramref name="statements"/>, which started at token
    /// <paramref name="start"/>, on its line, as one error statement with one diagnostic over the skipped
    /// tokens. When they start no declaration and may be the rest of the one before them
    /// (<see cref="MayContinue"/>), are the broken value of a <c>return</c> or <c>throw</c>
    /// (<see cref="_bareJumpEnd"/>), or are a declaration together with the word before them, as in <c>val x = 1</c>
    /// (<see cref="AbandonedDeclaration.FromStatement"/>), or start another expression after a statement that ends in a name
    /// (<see cref="IsNameBeforeExpression"/>), the error statement holds the statement before them too. A body on the
    /// next line belongs to it when either statement is the broken header of the body (<see cref="IsAtBody"/>).
    /// A declaration after stray tokens (<see cref="IsAtDeclarationAfterStrays"/>) is not skipped, except after
    /// the header of a function or type.
    /// </summary>
    private void SkipAfterStatement(ImmutableArray<Statement>.Builder statements, int start)
    {
        var textStart = _position;
        SkipAbandoned(textStart, RecoveryScope.Statement);
        var message = ReportMissingSeparator(textStart, NounOf(RecoveryScope.Statement));
        var text = TokensFrom(textStart);
        var isDeclarationAfterWord = statements[^1] is ExpressionStatement { Expression: not ErrorExpression }
            && AbandonedDeclaration.FromStatement(TokensFrom(start)) is not null;
        var isRest = textStart == _bareJumpEnd
            || isDeclarationAfterWord
            || IsNameBeforeExpression(statements[^1], text[0].Kind)
            || (StartsNoDeclaration(text, RecoveryScope.Statement) && MayContinue(statements[^1], text[0].Kind));

        // The body of a function or type is due before the text, so no braces from there on are it.
        var isAfterHeader = isRest && statements[^1] is DeclarationStatement;
        if (isAfterHeader)
            MissOpenBrace(textStart);

        // An error statement that ends on its line is a type that the declaration in the text abandoned, or a member
        // that is read as a statement, which has no body after the text. A declaration after a word that Silk does not have,
        // as in 'int f()', was skipped from its name only, so its body on the next line is looked for from the word on.
        if (isAfterHeader || isDeclarationAfterWord || statements[^1] is ExpressionStatement { Expression: ErrorExpression { Declaration.IsType: true } })
            SkipAbandoned(start, RecoveryScope.Statement);
        if (isRest)
            statements.RemoveAt(statements.Count - 1);

        var errorStart = isRest ? start : textStart;
        statements.Add(new ExpressionStatement(new ErrorExpression(SpanFrom(errorStart), message, TokensFrom(errorStart)), null));
    }

    /// <summary>
    /// Skips from the current token to the end of the construct that started at token
    /// <paramref name="start"/>. Brackets, strings and interpolations opened while skipping
    /// are skipped whole, and so are the strings and interpolations the construct opened
    /// before its error, the brackets a statement did, and the parentheses of a primary
    /// constructor (<see cref="FindOpenConstructor"/>), unless their <c>)</c> is missing
    /// (<see cref="IsConstructorUnclosed"/>, <see cref="IsAfterBraces"/>). Any other brackets that a member or declaration
    /// opened before its error are skipped whole when they close
    /// (<see cref="SkipOpenBrackets"/>). A closer that nothing open awaits is skipped as a
    /// stray. Outside all of these, skipping stops at the <paramref name="scope"/>'s recovery point,
    /// never at the construct's first token. In a member or declaration, a <c>(</c> or <c>[</c>
    /// opened while skipping that never closes hides no recovery point that starts a line after
    /// it, outside any braces and strings. Neither does a stray one hide the recovery point after it on its line, as
    /// in <c>( var X: Int</c>, and then it does not close after the next one that has only stray tokens before it
    /// (<see cref="IsAfterStrayTokens"/>). No bracket closes after a second recovery point with modifiers before a stray
    /// token (<see cref="IsAtModifiersBeforeStray"/>). Skipping also stops before a <c>}</c> that closes the
    /// enclosing block or type body, or the end of the interpolation the construct is in, but not one that
    /// belongs to a statement whose <c>{</c> is missing (<see cref="TakeCloseBraceOf(DueBodies, RecoveryScope, AwaitedClosers)"/>). A
    /// declaration that opened its body stops just after the <c>}</c> that closes it.
    /// </summary>
    /// <param name="start">The first token of the construct, or the <c>}</c> that a statement goes on after.</param>
    /// <param name="scope">Where the construct is.</param>
    /// <param name="bodies">What was read of a statement whose <c>}</c> is at <paramref name="start"/>, if it is one.</param>
    private void SkipAbandoned(int start, RecoveryScope scope, DueBodies? bodies = null)
    {
        bodies ??= new DueBodies(start);

        // Whether only stray tokens come before the current one: in a statement, all since its start.
        var isAfterStrays = scope == RecoveryScope.Statement;
        var awaited = new AwaitedClosers();
        var openConstructor = scope == RecoveryScope.Statement ? null : FindOpenConstructor(start);
        if (scope != RecoveryScope.Statement && openConstructor is null)
            SkipOpenBrackets(start, scope);

        for (var i = start; i < _position; i++)
        {
            var consumed = _tokens[i].Kind;
            isAfterStrays &= IsStrayToken(consumed);
            if (_takenCloseBraces.Contains(i))
                continue;
            if (scope == RecoveryScope.Statement || i >= openConstructor || consumed is TokenKind.OpenBrace or TokenKind.CloseBrace
                    or TokenKind.StringStart or TokenKind.StringEnd
                    or TokenKind.InterpolationStart or TokenKind.InterpolationEnd)
                awaited.Track(consumed);
        }

        var inConstructor = openConstructor is not null;
        var bodyOpened = scope != RecoveryScope.Statement && !inConstructor && awaited.Contains(TokenKind.CloseBrace);

        // The first recovery point inside brackets that have not closed yet, and how many are open
        // there. One inside a string is none: the parser could not get past the string's end from it.
        (int Position, int Depth)? unclosed = null;

        // Each '}' taken since then. The tokens after that point are read again, so none of these stays taken.
        List<int> takenSinceUnclosed = [];

        // The last ')' found to come after braces in the primary constructor. Up to it, none are the type's
        // body, so each part of the list is searched only once.
        var constructorEnd = start;

        // Whether the outermost open bracket is a stray token itself, and whether the first recovery point in it
        // is on its line.
        var (isStrayBracket, isUnclosedOnItsLine) = (false, false);

        while (!IsAtEnd)
        {
            isAfterStrays = scope == RecoveryScope.Statement
                ? isAfterStrays && (_position == start || IsStrayToken(Peek(-1).Kind))
                : IsAfterStrayTokens(isAfterStrays);

            if (inConstructor && _position > constructorEnd && IsAfterBraces(awaited))
            {
                if (FindConstructorEnd(start, scope) is { } end)
                {
                    constructorEnd = end;
                }
                else
                {
                    // The braces were the body of the type, so nothing after them is a parameter.
                    inConstructor = false;
                    awaited = new AwaitedClosers();
                }
            }

            var isInBracesOrString = awaited.Contains(TokenKind.CloseBrace) || awaited.Contains(TokenKind.StringEnd);
            var isAfterStrayBracket = isStrayBracket && isAfterStrays && awaited.Count > 0 && !isInBracesOrString;
            if ((awaited.Count == 0 || isAfterStrayBracket) && _position > start && SkipInitOfBrokenConstructor(start, scope))
                continue;

            var kind = Current.Kind;
            if ((inConstructor || awaited.Count == 0) && _position > start && IsAtRecoveryPoint(start, scope, isAfterStrays)
                && (!inConstructor || IsConstructorUnclosed(awaited))
                && !(scope == RecoveryScope.Statement && IsAtMoreOf(bodies)))
                return;
            if (kind == TokenKind.CloseBrace && TakeCloseBraceOf(bodies, scope, awaited))
            {
                if (unclosed is not null)
                    takenSinceUnclosed.Add(_position - 1);
                continue;
            }

            if (!awaited.Contains(TokenKind.InterpolationEnd)
                && (kind == TokenKind.InterpolationEnd
                    || (kind == TokenKind.CloseBrace && (scope is RecoveryScope.Statement or RecoveryScope.TypeMember)
                        && !awaited.Contains(TokenKind.CloseBrace))))
                break;

            if (scope != RecoveryScope.Statement && !inConstructor && awaited.Count > 0 && !isInBracesOrString
                && ((unclosed is null && IsAtStartOfLine()) || (isAfterStrayBracket && (unclosed is null || isUnclosedOnItsLine))
                    || IsAtModifiersBeforeStray())
                && IsAtRecoveryPoint(start, scope, isAfterStrays))
            {
                if (unclosed is not null)
                    break;
                (unclosed, isUnclosedOnItsLine) = ((_position, awaited.Count), !IsAtStartOfLine());
            }

            var inBraces = awaited.Contains(TokenKind.CloseBrace);
            if (awaited.Count == 0)
                isStrayBracket = isAfterStrays;
            awaited.Track(kind);
            if (awaited.Count < unclosed?.Depth)
            {
                // A ')' or ']' in braces opened since then is a stray there, and closes nothing before them.
                if (inBraces)
                    break;
                unclosed = null;
                takenSinceUnclosed.Clear();
            }

            inConstructor &= awaited.Count > 0;
            Advance();

            if (bodyOpened && kind == TokenKind.CloseBrace && awaited.Count == 0)
                return;
        }

        if (unclosed is null)
            return;

        _position = unclosed.Value.Position;
        _takenCloseBraces.ExceptWith(takenSinceUnclosed);
    }

    /// <summary>
    /// Whether only stray tokens, or none, come before the current token on its line, or since the last <c>;</c>,
    /// <c>{</c> or <c>}</c> there: no name, keyword or <c>,</c>. A <c>,</c> may go on with a list, also on the next line.
    /// </summary>
    /// <param name="wasPreviousAfterStrays">
    /// The answer for the token before the current one, or <see langword="false"/> when that one was not asked about.
    /// </param>
    private bool IsAfterStrayTokens(bool wasPreviousAfterStrays)
    {
        if (_position == 0)
            return true;

        var previous = Peek(-1).Kind;
        return previous != TokenKind.Comma
            && (IsAtStartOfLine()
                || previous is TokenKind.Semicolon or TokenKind.OpenBrace or TokenKind.CloseBrace
                || (wasPreviousAfterStrays && IsStrayToken(previous)));
    }

    /// <summary>
    /// Whether a token of <paramref name="kind"/> is a stray one when only such tokens come before it: it is no
    /// name, keyword or <c>,</c>.
    /// </summary>
    private static bool IsStrayToken(TokenKind kind) => kind != TokenKind.Comma && !IsIdentifier(kind) && !IsHardKeyword(kind);

    /// <summary>
    /// Whether the current token starts a declaration on the line of <paramref name="previous"/>, the statement
    /// before it, which has nothing but stray tokens, as in <c>) let x = 1</c>. It is a statement of its own then.
    /// </summary>
    private bool IsAtDeclarationAfterStrays(Statement previous)
        => previous is ExpressionStatement { Expression: ErrorExpression error }
            && !IsAtStartOfLine()
            && IsAtDeclarationStart()
            && error.SkippedTokens.All(static token => IsStrayToken(token.Kind));

    /// <summary>
    /// Skips to the end of the brackets that the member or declaration started at token
    /// <paramref name="start"/> opened before its error, so that a <c>let</c>, <c>var</c>
    /// or modifier on a parameter, or a keyword as its name, starts no member. Skips nothing when the error is in braces or a
    /// string, or when the closers are missing: the body or file ends first, or another member or
    /// declaration starts, outside any braces and strings opened since. One without a keyword, as in
    /// <c>private x: Int</c>, may be a parameter, and so may a <c>let</c> or <c>var</c> after a <c>(</c> that is no
    /// stray token (<see cref="IsAfterStrayTokens"/>).
    /// </summary>
    private void SkipOpenBrackets(int start, RecoveryScope scope)
    {
        var awaited = new AwaitedClosers();
        for (var i = start; i < _position; i++)
        {
            if (!_takenCloseBraces.Contains(i))
                awaited.Track(_tokens[i].Kind);
        }

        if (awaited.Contains(TokenKind.CloseBrace) || awaited.Contains(TokenKind.StringEnd))
            return;

        var error = _position;
        var isAfterStrays = false;
        while (awaited.Count > 0)
        {
            isAfterStrays = IsAfterStrayTokens(isAfterStrays);
            var isAfterStrayOnLine = isAfterStrays && !IsAtStartOfLine();
            var kind = Current.Kind;
            var inBraces = awaited.Contains(TokenKind.CloseBrace);
            var isOutside = !inBraces && !awaited.Contains(TokenKind.StringEnd);
            if (isOutside && SkipInitOfBrokenConstructor(start, scope))
                continue;
            awaited.Track(kind);

            // A ')' or ']' that closes a bracket from before the braces it is in is a stray there.
            if (IsAtEnd
                || (isOutside && (kind is TokenKind.CloseBrace or TokenKind.InterpolationEnd
                    || (IsAtRecoveryPoint(start, scope, isAfterStrays) && (isAfterStrayOnLine || !IsAtParameterStart())
                        && !IsAtDeclarationWithoutKeyword())))
                || (inBraces && kind != TokenKind.CloseBrace && !awaited.Contains(TokenKind.CloseBrace)))
            {
                _position = error;
                return;
            }

            Advance();
        }
    }

    /// <summary>
    /// Whether the current token, which may start a declaration, starts a parameter instead: it is a
    /// <c>let</c>, a <c>var</c>, a modifier, or a keyword with a <c>:</c> after it, and it comes after a
    /// <c>(</c>, a <c>,</c> or another modifier.
    /// </summary>
    private bool IsAtParameterStart()
        => (Current.Kind is TokenKind.LetKeyword or TokenKind.VarKeyword || IsModifier(Current.Kind) || Peek(1).Kind == TokenKind.Colon)
            && (Peek(-1).Kind is TokenKind.OpenParen or TokenKind.Comma or TokenKind.VarargKeyword || IsModifier(Peek(-1).Kind));

    /// <summary>
    /// The index of the <c>(</c> of the primary constructor that the class or struct started at
    /// token <paramref name="start"/> was abandoned in, or <see langword="null"/> when it was
    /// abandoned elsewhere.
    /// </summary>
    private int? FindOpenConstructor(int start)
    {
        var keyword = start;
        while (keyword < _position && IsModifier(_tokens[keyword].Kind))
            keyword++;
        if (keyword == _position || _tokens[keyword].Kind is not (TokenKind.ClassKeyword or TokenKind.StructKeyword))
            return null;

        // Before it, a header has only a name and type parameters.
        var open = _tokens.FindIndex(keyword, _position - keyword, static token =>
            token.Kind is TokenKind.OpenParen or TokenKind.Colon or TokenKind.WhereKeyword or TokenKind.OpenBrace);
        if (open < 0 || _tokens[open].Kind != TokenKind.OpenParen)
            return null;

        var awaited = new AwaitedClosers();
        for (var i = open; i < _position; i++)
        {
            if (!_takenCloseBraces.Contains(i))
                awaited.Track(_tokens[i].Kind);
            if (awaited.Count == 0)
                return null;
        }

        return open;
    }

    /// <summary>
    /// Whether the declaration that the current token starts shows that the <c>)</c> of the primary
    /// constructor before it is missing. It does when it has a name, starts a line and is in no
    /// braces or string opened in the constructor. A <c>let</c> or <c>var</c> does not, because it
    /// may be a parameter, and neither does one without a keyword, as in <c>private x: Int</c>. A keyword with
    /// no name after it stands where a parameter's name is due, or starts an <c>object</c> expression.
    /// </summary>
    private bool IsConstructorUnclosed(AwaitedClosers awaited)
    {
        var keyword = OffsetPastModifiers();
        return IsAtStartOfLine()
            && !IsAtDeclarationWithoutKeyword()
            && Peek(keyword).Kind is not (TokenKind.LetKeyword or TokenKind.VarKeyword)
            && IsIdentifier(Peek(keyword + 1).Kind)
            && !awaited.Contains(TokenKind.CloseBrace)
            && !awaited.Contains(TokenKind.StringEnd);
    }

    /// <summary>
    /// Whether the current token follows a <c>{ ... }</c> in an abandoned primary constructor that may be the
    /// body of the type. It is one when the <c>)</c> of the list is missing (<see cref="FindConstructorEnd"/>).
    /// Braces with a <c>,</c> after them are a default value.
    /// </summary>
    private bool IsAfterBraces(AwaitedClosers awaited)
        => Peek(-1).Kind == TokenKind.CloseBrace
            && !awaited.Contains(TokenKind.CloseBrace)
            && !awaited.Contains(TokenKind.StringEnd)
            && !Check(TokenKind.Comma);

    /// <summary>
    /// The index of the next <c>)</c> that closes nothing opened from the current token on, or
    /// <see langword="null"/> when the enclosing body or the file ends first, or a declaration that is no
    /// parameter starts (<see cref="IsConstructorUnclosed"/>).
    /// </summary>
    private int? FindConstructorEnd(int start, RecoveryScope scope)
    {
        var awaited = new AwaitedClosers();
        var current = _position;
        int? end = null;
        while (!IsAtEnd)
        {
            var kind = Current.Kind;
            if (!awaited.Contains(TokenKind.CloseBrace) && !awaited.Contains(TokenKind.StringEnd))
            {
                if (kind == TokenKind.CloseParen && !awaited.Contains(TokenKind.CloseParen))
                {
                    end = _position;
                    break;
                }

                if (kind is TokenKind.CloseBrace or TokenKind.InterpolationEnd
                    || (IsAtRecoveryPoint(start, scope) && IsConstructorUnclosed(awaited)))
                    break;
            }

            awaited.Track(kind);
            Advance();
        }

        _position = current;
        return end;
    }

    /// <summary>
    /// Whether skipping the construct that started at token <paramref name="start"/> stops at
    /// the current token. A statement ends at a <c>;</c>, which its
    /// block takes as a separator, or at a new line that does not continue it. It keeps the
    /// token its error was reported at when that token starts a new line but starts no
    /// statement and no declaration, not even one without its keyword, so the next statement does
    /// not fail at it again with no diagnostic of its own; a <c>;</c> is never kept. It also ends at a declaration
    /// that only stray tokens come before in it, as in <c>) let x = 1</c>. A function or type keeps its
    /// body (<see cref="IsAtBody"/>). A declaration or member ends where the next one starts, which
    /// is not at a keyword used as a name (<see cref="IsAtKeywordAsName"/>) or at an <c>object</c>
    /// expression (<see cref="IsAtObjectExpression"/>). An <c>init</c> that belongs to a broken constructor
    /// is already skipped (<see cref="SkipInitOfBrokenConstructor"/>). With <paramref name="isAfterStrays"/>,
    /// only stray tokens (<see cref="IsAfterStrayTokens"/>), among them maybe a <c>.</c>, come before the current one,
    /// in a statement from its start on. A member or declaration also ends before a broken one with a stray token after
    /// its modifiers (<see cref="IsAtModifiersBeforeStray"/>).
    /// </summary>
    private bool IsAtRecoveryPoint(int start, RecoveryScope scope, bool isAfterStrays = false) => scope switch
    {
        RecoveryScope.Statement => Check(TokenKind.Semicolon)
            || (isAfterStrays && IsAtDeclarationStart() && !IsAtKeywordAsName(isAfterStrays) && !IsAtObjectExpression())
            || (IsAtStartOfLine() && !IsAtStatementContinuation() && !IsAtBody(start)
                && (Current.Span.Start != _lastErrorStart || CanStartExpression()
                    || IsAtDeclarationStart() || IsAtDeclarationWithoutKeyword())),
        RecoveryScope.TypeMember => (IsAtMemberStart() && !IsAtKeywordAsName(isAfterStrays)) || IsAtModifiersBeforeStray(),
        _ => IsAtModifiersBeforeStray() || (IsAtTopLevelDeclarationStart() && !IsAtKeywordAsName(isAfterStrays) && !IsAtObjectExpression()) || IsAtDirectiveStart(start),
    };

    /// <summary>
    /// Whether the current token starts a line with modifiers, a stray bracket or dot, and the keyword of a declaration
    /// or member, as in <c>private ( var X: Int</c>. After a <c>(</c> or a <c>,</c>, it starts a parameter.
    /// </summary>
    private bool IsAtModifiersBeforeStray()
    {
        if (!IsModifier(Current.Kind) || !IsAtStartOfLine() || IsAtParameterStart())
            return false;

        var hasStray = false;
        for (var offset = 1; !IsAtStartOfLine(offset); offset++)
        {
            var kind = Peek(offset).Kind;
            if (AbandonedDeclaration.IsOpenBracketOrDot(kind))
                hasStray = true;
            else if (!IsModifier(kind))
                return hasStray && IsMemberKeyword(kind);
        }

        return false;
    }

    /// <summary>
    /// Whether the current token, at the start of a line, is the <c>{</c> of the function or type that the
    /// abandoned statement started at token <paramref name="start"/> declares: no other braces came before it,
    /// and no value after the <c>=</c> or <c>=></c> of a function, except those of a default value, which are in
    /// brackets or have a <c>,</c> or the <c>)</c> of the parameters after them. Every <c>{</c> that starts a line
    /// asks this, so the statement is read on from the last one (<see cref="_bodyScan"/>).
    /// </summary>
    private bool IsAtBody(int start)
    {
        if (!Check(TokenKind.OpenBrace))
            return false;

        if (_bodyScan is not { } scan || scan.Start != start || scan.Position > _position)
            _bodyScan = scan = new BodyScan(start, AbandonedDeclaration.FromStatement(TokensFrom(start)));
        if (!scan.IsFunction && !scan.IsType)
            return false;

        for (; scan.Position < _position; scan.Position++)
        {
            var kind = _tokens[scan.Position].Kind;
            if (scan.Awaited.Count == 0)
            {
                scan.HasBody = kind == TokenKind.OpenBrace
                    || (scan.IsFunction && kind == TokenKind.Equals && HasValueAfter(scan.Position))
                    || (scan.HasBody && kind is not (TokenKind.Comma or TokenKind.CloseParen));
            }

            scan.Awaited.Track(kind);
        }

        return !scan.HasBody;

        bool HasValueAfter(int equals)
        {
            var value = _tokens[equals + 1].Kind == TokenKind.GreaterThan ? equals + 2 : equals + 1;
            return value < _position;
        }
    }

    /// <summary>
    /// What <see cref="IsAtBody"/> knows of the abandoned statement started at token <paramref name="start"/>,
    /// which starts <paramref name="declaration"/>, from its tokens before <see cref="Position"/>.
    /// </summary>
    private sealed class BodyScan(int start, AbandonedDeclaration? declaration)
    {
        public int Start { get; } = start;

        public bool IsFunction { get; } = declaration is { Keyword: TokenKind.FuncKeyword };

        public bool IsType { get; } = declaration is { IsType: true };

        public int Position { get; set; } = start;

        public bool HasBody { get; set; }

        public AwaitedClosers Awaited { get; } = new();
    }

    /// <summary>
    /// Whether the current token, on the line of other code, is the <c>object</c> of an expression, as in
    /// <c>let X = object { }</c>: it has no name after it.
    /// </summary>
    private bool IsAtObjectExpression()
        => Check(TokenKind.ObjectKeyword) && !IsAtStartOfLine() && !IsIdentifier(Peek(1).Kind);

    /// <summary>
    /// Whether the current token, which could start a declaration, is taken for a name instead. A keyword
    /// after a <c>.</c> is the name of a member, as in <c>.init(1)</c>, unless the <c>.</c> is a stray token
    /// (<paramref name="isAfterStrays"/>) and the declaration has its name on the line, as in <c>. var X: Int</c>.
    /// An <c>init</c> or a <c>subscript</c> has none.
    /// </summary>
    private bool IsAtKeywordAsName(bool isAfterStrays)
    {
        return (IsAfterDot() && !(isAfterStrays && HasNameOnLine(OffsetPastModifiers())))
            || IsKeywordAsDeclaredName(0)
            || IsInBrokenDeclaration();

        bool HasNameOnLine(int keyword)
            => Peek(keyword).Kind is not (TokenKind.InitKeyword or TokenKind.SubscriptKeyword)
                && IsIdentifier(Peek(keyword + 1).Kind)
                && !IsAtStartOfLine(keyword + 1);
    }

    /// <summary>
    /// Whether the token <paramref name="offset"/> places after the current one is a keyword written where the
    /// name of a declaration is due, right after the declaration's own keyword on its line, as in
    /// <c>let class: Int</c>. Unless it is an <c>init</c> or a <c>subscript</c>, it may start a declaration
    /// there when a name, a modifier or another declaration keyword follows it on the line, as in
    /// <c>let class B</c>.
    /// </summary>
    private bool IsKeywordAsDeclaredName(int offset)
    {
        var (kind, next) = (Peek(offset).Kind, Peek(offset + 1).Kind);
        return IsHardKeyword(kind)
            && IsDeclarationKeyword(Peek(offset - 1).Kind)
            && !IsAtStartOfLine(offset)
            && (kind is TokenKind.InitKeyword or TokenKind.SubscriptKeyword
                || IsAtStartOfLine(offset + 1)
                || !(IsIdentifier(next) || IsModifier(next) || IsDeclarationKeyword(next)));
    }

    /// <summary>
    /// Whether the current token follows a <c>.</c> or <c>?.</c> on its line, with nothing but modifiers
    /// between them. The keyword after the dot is a member name (rule 5.5.8), as in <c>a.init(1)</c>, and
    /// what follows a modifier there, as in <c>a.private let X</c>, belongs to the same broken text. On the
    /// line after a dot, as after the incomplete <c>import System.</c>, a hard keyword is no member name by the
    /// same rule, and may start a declaration.
    /// </summary>
    private bool IsAfterDot()
    {
        for (var offset = 0; !IsAtStartOfLine(offset); offset--)
        {
            var previous = Peek(offset - 1).Kind;
            if (previous is TokenKind.Dot or TokenKind.QuestionDot)
                return true;
            if (!IsModifier(previous))
                return false;
        }

        return false;
    }

    /// <summary>
    /// Skips the <c>init</c> that the current token starts, with any modifiers before it, when it belongs to the
    /// abandoned member started at token <paramref name="start"/>, as in <c>init(s: String): init(1) { }</c>.
    /// It is skipped in one step, so that the time stays linear in the modifiers. It belongs to the member in two
    /// cases:
    /// <list type="bullet">
    /// <item>It follows the <c>:</c> after the parameters of any member, on its line, where only a type can be.</item>
    /// <item>The member is a constructor, or was meant as one (<see cref="IsMeantAsConstructor"/>), and the
    /// <c>init</c> is on the line of the last error, but not right after a <c>;</c> or a <c>}</c>.</item>
    /// </list>
    /// </summary>
    /// <returns>Whether it skipped anything.</returns>
    private bool SkipInitOfBrokenConstructor(int start, RecoveryScope scope)
    {
        if (scope != RecoveryScope.TypeMember || IsAtStartOfLine() || !(Check(TokenKind.InitKeyword) || IsModifier(Current.Kind)))
            return false;

        var init = OffsetPastModifiers();
        if (Peek(init).Kind != TokenKind.InitKeyword)
            return false;

        var belongsToMember = Peek(-1).Kind == TokenKind.Colon && Peek(-2).Kind == TokenKind.CloseParen
            ? IsOnLineUpTo(init)
            : Peek(-1).Kind is not (TokenKind.Semicolon or TokenKind.CloseBrace)
                && LineOf(Peek(init).Span.Start) == LineOf(_lastErrorStart)
                && IsMeantAsConstructor(start);
        if (belongsToMember)
            _position += init + 1;
        return belongsToMember;

        int LineOf(int position) => _lexer.Source.GetLineAndColumn(position).Line;
    }

    /// <summary>
    /// Whether the member started at token <paramref name="start"/> is a constructor or was meant as one: it is
    /// an <c>init</c>, also after a <c>func</c>, or is written like a function with the name of its class or
    /// struct, as in <c>public A(s: String)</c>. Unlike <see cref="ErrorNode.MayDeclareConstructorOf"/>, it
    /// looks only past plain words before the name, and past no type with a <c>?</c> or type arguments.
    /// Every <c>init</c> on the member's line asks this, so the answer is found only once
    /// (<see cref="_meantAsConstructor"/>).
    /// </summary>
    private bool IsMeantAsConstructor(int start)
    {
        if (_meantAsConstructor.Start != start)
            _meantAsConstructor = (start, IsMeant());
        return _meantAsConstructor.IsMeant;

        bool IsMeant()
        {
            var first = _tokens.FindIndex(start, static token => !IsModifier(token.Kind) && token.Kind != TokenKind.FuncKeyword);
            if (_tokens[first].Kind == TokenKind.InitKeyword)
                return true;

            var end = _tokens.FindIndex(first, static token => !IsModifier(token.Kind) && !IsIdentifier(token.Kind));
            return _tokens[end].Kind is TokenKind.OpenParen or TokenKind.LessThan
                && end - 1 > start
                && _constructedTypeName is { } name
                && name.Equals(_tokens[end - 1].Value);
        }
    }

    /// <summary>
    /// Whether the current token, which could start a declaration, belongs to the one that the last error
    /// was reported in: it is the token of that error, or follows it after nothing but modifiers, on the line
    /// of the code before the error. It is then a keyword used as a name, as in <c>func init() { }</c>,
    /// unless it has a name after it, or other keywords and then a name (<see cref="_misplacedKeyword"/>).
    /// Modifiers with their keyword on a later line are not part of the declaration there.
    /// </summary>
    private bool IsInBrokenDeclaration()
    {
        var keyword = OffsetOfLastKeyword();
        if (IsIdentifier(Peek(keyword + 1).Kind) && IsOnLineUpTo(keyword))
            return false;

        for (var offset = 0; !IsAtStartOfLine(offset); offset--)
        {
            if (Peek(offset).Span.Start == _lastErrorStart)
                return true;
            if (!IsModifier(Peek(offset - 1).Kind))
                return false;
        }

        return false;
    }

    /// <summary>
    /// The offset of the keyword that the current token starts a declaration with, after any modifiers, or of
    /// the last one when declaration keywords and modifiers follow it on its line, as in <c>var let let X</c>.
    /// Every keyword among them has the same last one, so it is found only once (<see cref="_keywordRun"/>).
    /// </summary>
    private int OffsetOfLastKeyword()
    {
        if (_position < _keywordRun.Start || _position > _keywordRun.Last)
        {
            var last = OffsetPastModifiers();
            while (!IsIdentifier(Peek(last + 1).Kind)
                && OffsetPastModifiers(last + 1) is var next
                && IsDeclarationKeyword(Peek(next).Kind)
                && !Enumerable.Range(last + 1, next - last).Any(IsAtStartOfLine))
                last = next;
            _keywordRun = (_position, _position + last);
        }

        return _keywordRun.Last - _position;
    }

    /// <summary>
    /// Whether the current token starts a namespace directive or import: its keyword at the
    /// start of a line, after a <c>;</c>, or after nothing but modifiers in the construct that
    /// started at token <paramref name="start"/>. Elsewhere it is more likely a name that
    /// needs backticks, or a member's name.
    /// </summary>
    private bool IsAtDirectiveStart(int start)
        => Current.Kind is TokenKind.NamespaceKeyword or TokenKind.ImportKeyword
            && (IsAtStartOfLine()
                || Peek(-1).Kind == TokenKind.Semicolon
                || _tokens[start.._position].TrueForAll(static token => IsModifier(token.Kind)));

    /// <summary>
    /// Whether the current token, at the start of a line, continues the statement before it
    /// (rule 6.27): it continues an expression, or is the <c>:</c> of a ternary or the next
    /// part of an <c>if</c> or <c>try</c>.
    /// </summary>
    private bool IsAtStatementContinuation() => IsAtLineContinuation() || Current.Kind is
        TokenKind.Colon or TokenKind.ElseKeyword or TokenKind.CatchKeyword or TokenKind.FinallyKeyword;

    /// <summary>
    /// The closers that the brackets, strings and interpolations open at some token await,
    /// innermost on top. Each kind is counted, because the stack is as deep as the program nests:
    /// it is walked only for a closer that something open awaits.
    /// </summary>
    private sealed class AwaitedClosers
    {
        private readonly Stack<TokenKind> _closers = new();
        private readonly Dictionary<TokenKind, int> _counts = [];

        public int Count => _closers.Count;

        public bool Contains(TokenKind closer) => _counts.GetValueOrDefault(closer) > 0;

        /// <summary>
        /// Pushes the closer an opening token awaits, or pops back to the opener a closing
        /// token closes. A closer nothing open awaits leaves the stack as it is, and so does one
        /// inside an interpolation for an opener outside it.
        /// </summary>
        public void Track(TokenKind kind)
        {
            if (CloserOf(kind) is { } closer)
            {
                _closers.Push(closer);
                _counts[closer] = _counts.GetValueOrDefault(closer) + 1;
            }
            else if (Contains(kind) && _closers.TakeWhile(closer => closer != TokenKind.InterpolationEnd || kind == closer).Contains(kind))
            {
                TokenKind popped;
                do
                {
                    popped = _closers.Pop();
                    _counts[popped]--;
                }
                while (popped != kind);
            }
        }

        /// <summary>
        /// Pops up to <paramref name="count"/> of the innermost closers, while they are of parentheses or brackets.
        /// </summary>
        public void CloseBrackets(int count)
        {
            for (; count > 0 && _closers.TryPeek(out var closer) && closer is TokenKind.CloseParen or TokenKind.CloseBracket; count--)
                _counts[_closers.Pop()]--;
        }
    }

    /// <summary>
    /// How the braces of a file balance from each token on. It is counted once, so that the time stays linear.
    /// Those in an interpolation are left out: the interpolation ends at the first <c>}</c> that closes
    /// nothing in it, so none there is an extra one.
    /// </summary>
    private sealed class BraceBalance
    {
        // The number of braces open before each token, below zero after an extra '}'.
        private readonly int[] _open;

        // The lowest number open after each token or a later one. In an interpolation it is the highest int, so
        // that no '}' there is taken for an extra one.
        private readonly int[] _lowest;

        public BraceBalance(List<Token> tokens)
        {
            _open = new int[tokens.Count + 1];
            _lowest = new int[tokens.Count];
            var interpolations = 0;
            for (var i = 0; i < tokens.Count; i++)
            {
                var kind = tokens[i].Kind;
                if (kind == TokenKind.InterpolationStart)
                    interpolations++;
                else if (kind == TokenKind.InterpolationEnd)
                    interpolations--;

                _lowest[i] = interpolations > 0 ? int.MaxValue : int.MinValue;
                _open[i + 1] = _open[i] + (interpolations > 0 ? 0 : kind switch
                {
                    TokenKind.OpenBrace => 1,
                    TokenKind.CloseBrace => -1,
                    _ => 0,
                });
            }

            var lowest = int.MaxValue;
            for (var i = tokens.Count - 1; i >= 0; i--)
            {
                lowest = Math.Min(lowest, _open[i + 1]);
                _lowest[i] = Math.Max(_lowest[i], lowest);
            }
        }

        /// <summary>
        /// Whether the file closes more braces from token <paramref name="position"/> on than are open there.
        /// None are open at token <paramref name="topLevelStart"/>, and <paramref name="takenCloseBraces"/>
        /// of the <c>}</c> since then belong to members or statements that opened none.
        /// </summary>
        public bool ClosesMoreThanIsOpen(int position, int topLevelStart, int takenCloseBraces)
            => _lowest[position] < _open[topLevelStart] - takenCloseBraces;

        /// <summary>
        /// Whether the file has no <c>}</c>, from token <paramref name="position"/> on, that closes the outermost
        /// braces opened since token <paramref name="topLevelStart"/>, where none are open. A <c>}</c> is taken into
        /// a broken member or statement only when there is one (<see cref="ClosesMoreThanIsOpen"/>), so those taken
        /// do not matter. It is unknown in an interpolation, and then the answer is <see langword="false"/>.
        /// </summary>
        public bool NeverCloses(int position, int topLevelStart)
            => _lowest[position] is not int.MaxValue and var lowest && lowest > _open[topLevelStart];
    }

    internal static TokenKind? CloserOf(TokenKind kind) => kind switch
    {
        TokenKind.OpenParen => TokenKind.CloseParen,
        TokenKind.OpenBracket or TokenKind.QuestionOpenBracket => TokenKind.CloseBracket,
        TokenKind.OpenBrace => TokenKind.CloseBrace,
        TokenKind.StringStart => TokenKind.StringEnd,
        TokenKind.InterpolationStart => TokenKind.InterpolationEnd,
        _ => null,
    };

    /// <summary>
    /// The span of the tokens from token <paramref name="start"/> to the current one, or an
    /// empty span at the current token when there are none.
    /// </summary>
    private TextSpan SpanFrom(int start) => _position > start
        ? TextSpan.FromBounds(_tokens[start].Span.Start, _tokens[_position - 1].Span.End)
        : new TextSpan(Current.Span.Start, 0);

    private ImmutableArray<Token> TokensFrom(int start) => [.. _tokens.GetRange(start, _position - start)];
}

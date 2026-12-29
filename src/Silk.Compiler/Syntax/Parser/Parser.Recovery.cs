using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

// Nothing calls this code any more. It is deleted from its callers down, so until then it has fields that nobody sets and comments
// that name deleted methods.
#pragma warning disable CS0169, CS0414, CS0419, CS0649, CS1574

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
    /// The positions of the first and last of the keywords that <see cref="OffsetOfLastKeyword"/> last looked at.
    /// </summary>
    private (int Start, int Last) _keywordRun = (-1, -1);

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
    /// Whether the recovery point of a construct in <paramref name="scope"/> takes
    /// <paramref name="abandoned"/>. A statement or member leaves an error at the end of the file
    /// to the top-level declaration, because the body it is in has no <c>}</c> either.
    /// </summary>
    private bool RecoversFrom(AbandonedSyntaxException abandoned, RecoveryScope scope)
        => scope == RecoveryScope.TopLevel || (!IsAtEnd && abandoned is not NestingTooDeepException);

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
    /// between them. The keyword after the dot is a member name, as in <c>a.init(1)</c>, and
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
    /// Whether the current token, at the start of a line, continues the statement before it:
    /// it continues an expression, or is the <c>:</c> of a ternary or the next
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
            if (BracketPairs.CloserOf(kind) is { } closer)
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
}

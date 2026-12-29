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
    /// Whether the current token, which may start a declaration, starts a parameter instead: it is a
    /// <c>let</c>, a <c>var</c>, a modifier, or a keyword with a <c>:</c> after it, and it comes after a
    /// <c>(</c>, a <c>,</c> or another modifier.
    /// </summary>
    private bool IsAtParameterStart()
        => (Current.Kind is TokenKind.LetKeyword or TokenKind.VarKeyword || IsModifier(Current.Kind) || Peek(1).Kind == TokenKind.Colon)
            && (Peek(-1).Kind is TokenKind.OpenParen or TokenKind.Comma or TokenKind.VarargKeyword || IsModifier(Peek(-1).Kind));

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

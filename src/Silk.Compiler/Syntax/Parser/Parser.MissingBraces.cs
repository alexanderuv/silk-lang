using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

// Nothing calls this code any more. It is deleted from its callers down, so until then it has fields that nobody sets and comments
// that name deleted methods.
#pragma warning disable CS0169, CS0414, CS0419, CS0649, CS1574

namespace Silk.Compiler.Syntax;

/// <summary>
/// Statements whose <c>{</c> is missing, and members after a missing <c>}</c>. The <c>}</c> of such a statement must
/// not close the body around it, and such a member is read as a statement of the body that is still open.
/// </summary>
internal sealed partial class Parser
{
    /// <summary>
    /// What is being parsed in some <see cref="EnclosingBody"/>.
    /// </summary>
    private enum BodyKind
    {
        /// <summary>The members of a type, or the declarations of the file.</summary>
        Members,

        /// <summary>The statements of a block or lambda.</summary>
        Statements,

        /// <summary>The entries of a <c>when</c>.</summary>
        WhenEntries,
    }

    /// <summary>
    /// A body whose contents are being parsed.
    /// </summary>
    /// <param name="Kind">What it holds.</param>
    /// <param name="Owner">
    /// The keyword of the construct that it belongs to, or the <c>{</c> of a lambda, a <c>when</c> or an entry of
    /// one. The declarations of the file have none.
    /// </param>
    /// <param name="First">The position of the first token in it.</param>
    /// <param name="Construct">The start of the statement, member, declaration or entry in it that is being parsed.</param>
    /// <param name="IsOnHeaderLine">
    /// Whether the rest of the line of a header without its <c>{</c> is being tried as its body
    /// (<see cref="ParseRestOfHeaderLine"/>).
    /// </param>
    /// <param name="UnbracedDepth">How many bodies without braces (<see cref="ParseBody"/>) are around the current token.</param>
    /// <param name="OuterUnbracedDepth">How many of those are around this body.</param>
    private readonly record struct EnclosingBody(
        BodyKind Kind, Token? Owner, int First, int Construct, bool IsOnHeaderLine = false, int UnbracedDepth = 0, int OuterUnbracedDepth = 0)
    {
        /// <summary>
        /// Gets the body of <paramref name="owner"/> that starts at token <paramref name="first"/> in this one.
        /// </summary>
        public EnclosingBody Enter(BodyKind kind, Token owner, int first)
            => new(kind, owner, first, first, UnbracedDepth: UnbracedDepth, OuterUnbracedDepth: UnbracedDepth);
    }

    /// <summary>
    /// The innermost body around the current token. An abandoned construct leaves no trace: the recovery
    /// points restore it.
    /// </summary>
    private EnclosingBody _body;

    /// <summary>
    /// Keeps that a <c>{</c> is missing at token <paramref name="position"/>.
    /// </summary>
    private void MissOpenBrace(int position)
    {
        _missingOpenBrace = position;
        _missingOpenBraces.Add(position);
    }

    /// <summary>
    /// Whether a member that is read as a statement is being parsed (<see cref="ParseMemberAsStatement"/>).
    /// </summary>
    private bool _isInMemberAsStatement;

    /// <summary>
    /// Takes the <c>}</c> at the current token into a broken statement or member, unless it closes the body around
    /// that one, whose owner is indented by <paramref name="ownerIndentation"/>. It does not when the rest of the
    /// file closes more braces than are open here, and the lines do not show that it closes the body
    /// (<see cref="IsLinedUpWithOwner"/>).
    /// </summary>
    /// <returns>Whether it was taken.</returns>
    private bool TakeCloseBrace(int? ownerIndentation)
    {
        if (!Check(TokenKind.CloseBrace) || !IsExtraCloseBrace(ownerIndentation))
            return false;

        _takenCloseBraces.Add(_position);
        Advance();
        return true;
    }

    /// <summary>
    /// Whether the <c>}</c> at the current token does not close the body whose owner is indented by
    /// <paramref name="ownerIndentation"/> (<see cref="TakeCloseBrace"/>).
    /// </summary>
    private bool IsExtraCloseBrace(int? ownerIndentation)
    {
        _braceBalance ??= new BraceBalance(_tokens);
        return _braceBalance.ClosesMoreThanIsOpen(_position, _topLevelStart, _takenCloseBraces.Count) && !IsLinedUpWithOwner(ownerIndentation);
    }

    /// <summary>
    /// Takes the <c>}</c> at the current token into the construct being skipped, when a body is due in its
    /// <paramref name="bodies"/>, unless it closes the body around that one. In a declaration or member, it only
    /// does so in braces that it opened, as in <c>func F(): Int = when a { 1 -> if b 2 } else { 3 } }</c>. Outside
    /// them, <see cref="TakeCloseBraces"/> does. The brackets of the body that are still in <paramref name="awaited"/>
    /// end with it.
    /// </summary>
    /// <returns>Whether it was taken.</returns>
    private bool TakeCloseBraceOf(DueBodies bodies, RecoveryScope scope, AwaitedClosers awaited)
    {
        ReadBodies(bodies, _position);
        if (!bodies.IsAnyDue(out var openBrace) || (openBrace is null && scope != RecoveryScope.Statement))
            return false;

        if (!TakeCloseBrace(openBrace is { } brace ? IndentationOfOwner(_tokens[brace], brace + 1) : IndentationOfOwner(_body)))
            return false;

        var openBefore = bodies.OpenCount;
        ReadBodies(bodies, _position);
        awaited.CloseBrackets(openBefore - bodies.OpenCount);
        return true;
    }

    /// <summary>
    /// Keeps the last of <paramref name="statements"/>, which ends before the current token, in
    /// <paramref name="broken"/> if a body in it has no <c>{</c>: it is broken, or has a body without braces
    /// (<see cref="_unbracedBodyError"/>) and starts at token <paramref name="start"/>. More of the body may be on
    /// the lines after it.
    /// </summary>
    private void KeepIfBodyIsDue(ImmutableArray<Statement>.Builder statements, List<BrokenStatement> broken, int start)
    {
        if (statements[^1] is not ExpressionStatement { Expression: ErrorExpression error })
        {
            // Its tokens are read only when a '}' may belong to it, so that the time stays linear.
            if (_unbracedBodyError is { } message)
                broken.Add(new BrokenStatement(statements.Count - 1, new DueBodies(start), message, _position));
            return;
        }

        var bodies = new DueBodies(_position - error.SkippedTokens.Length);
        ReadBodies(bodies, _position);
        if (bodies.IsAnyDue(out _))
            broken.Add(new BrokenStatement(statements.Count - 1, bodies, error.Message, _position));
    }

    /// <summary>
    /// Takes the <c>}</c> at the current token, where the statements before it would end, into one of
    /// <paramref name="broken"/> whose <c>{</c> is missing. The statements between them were its body, and
    /// belong to it too. It is the last one that is indented no deeper than a <c>}</c> that starts a line.
    /// </summary>
    /// <returns>Whether it was taken.</returns>
    private bool TakeCloseBraceOf(
        List<BrokenStatement> broken, ImmutableArray<Statement>.Builder statements, ImmutableArray<Token>.Builder semicolons)
    {
        if (broken.Count == 0 || !Check(TokenKind.CloseBrace) || !IsExtraCloseBrace(IndentationOfOwner(_body)))
            return false;

        int? indentation = IsAtStartOfLine() ? IndentationOf(Current) : null;
        var owner = -1;
        for (var i = broken.Count - 1; i >= 0; i--)
        {
            ReadBodies(broken[i].Bodies, broken[i].HeaderEnd);
            if (!broken[i].Bodies.IsAnyDue(out _))
                continue;

            owner = i;
            if (!(IndentationOf(_tokens[broken[i].Bodies.Start]) > indentation))
                break;
        }

        var closeBrace = _position;
        if (owner < 0 || !TakeCloseBrace(IndentationOfOwner(_body)))
            return false;

        var statement = broken[owner];
        statement.Bodies.Position = closeBrace;
        SkipAbandoned(closeBrace, RecoveryScope.Statement, statement.Bodies);
        ReadBodies(statement.Bodies, _position);
        statement.End = _position;

        broken.RemoveRange(owner + 1, broken.Count - owner - 1);
        statements.Count = statement.Index + 1;
        while (semicolons is [.., var last] && last.Span.Start > _tokens[statement.Bodies.Start].Span.Start)
            semicolons.Count--;
        return true;
    }

    /// <summary>
    /// Gives each of <paramref name="broken"/> that took its body the tokens of it. This is done only when no
    /// other one can take it in, so that the time stays linear.
    /// </summary>
    private void AddBodies(List<BrokenStatement> broken, ImmutableArray<Statement>.Builder statements)
    {
        foreach (var statement in broken)
        {
            if (statement.End is not { } end)
                continue;

            var start = statement.Bodies.Start;
            var tokens = _tokens.GetRange(start, end - start);
            var span = TextSpan.FromBounds(tokens[0].Span.Start, tokens[^1].Span.End);
            statements[statement.Index] = new ExpressionStatement(new ErrorExpression(span, statement.Message, [.. tokens]), null);
        }
    }

    /// <summary>
    /// Whether the current token, where the abandoned statement with <paramref name="bodies"/> would end, belongs to
    /// it because of a body that is due in it: it is the <c>{</c> of that body, starts an entry of the <c>when</c> whose
    /// <c>{</c> is missing, or the body of one, is the <c>;</c> before one, or is the <c>while</c> after the body of a
    /// <c>do</c>.
    /// </summary>
    private bool IsAtMoreOf(DueBodies bodies)
    {
        ReadBodies(bodies, _position);
        if (Check(TokenKind.OpenBrace) && bodies.IsBodyNext)
            return true;
        if (!bodies.IsWhenUnopened)
            return Check(TokenKind.WhileKeyword) && bodies.IsAtEndOfDo;
        if (IsArrowNext(-ArrowOperator.Tokens.Length))
            return true;

        // A declaration may have the '->' of a function type.
        var current = _position;
        if (Check(TokenKind.Semicolon))
            _position++;
        var isAtEntry = !IsAtDeclarationStart() && !IsAtDeclarationWithoutKeyword() && LeadsToArrow(_position);
        _position = current;
        return isAtEntry;
    }

    /// <summary>
    /// Reads the statement with <paramref name="bodies"/> on up to token <paramref name="end"/>.
    /// </summary>
    private void ReadBodies(DueBodies bodies, int end)
    {
        for (; bodies.Position < end; bodies.Position++)
        {
            var (i, offset) = (bodies.Position, bodies.Position - _position);
            var kind = _tokens[i].Kind;
            if (_missingOpenBraces.Contains(i))
                bodies.Miss(i);

            if (_takenCloseBraces.Contains(i))
            {
                bodies.TakeCloseBrace();
                continue;
            }

            var isHeader = i == bodies.Header;
            if (isHeader && IsModifier(kind))
                bodies.Header++;
            else if (IsKeywordWithBody(offset)
                || (isHeader && IsDeclarationKeyword(kind) && kind is not (TokenKind.LetKeyword or TokenKind.VarKeyword)))
                bodies.Add(kind);

            bodies.Track(i, kind);
        }

        // The token that the error was reported at may start the next statement.
        if (bodies.Position == end && _missingOpenBraces.Contains(end))
            bodies.Miss(end);
    }

    /// <summary>
    /// Whether the current token, where a statement starts, starts a member that is no statement: an <c>init</c>, a
    /// <c>subscript</c>, a <c>get</c> or a <c>set</c>, after any modifiers. It counts only when a <c>}</c> is missing
    /// (<see cref="IsInUnclosedDeclaration"/>).
    /// </summary>
    private bool IsAtMemberAfterMissingCloseBrace()
        => PeekPastModifiers() is TokenKind.InitKeyword or TokenKind.SubscriptKeyword or TokenKind.GetKeyword or TokenKind.SetKeyword
            && IsInUnclosedDeclaration();

    /// <summary>
    /// Whether the file never closes the top-level declaration around the current token. The missing <c>}</c> may be
    /// that of a body that should have ended before the token then, and is reported at the end of the file, unless an
    /// error that is already reported left a <c>{</c> unmatched.
    /// </summary>
    private bool IsInUnclosedDeclaration()
    {
        _braceBalance ??= new BraceBalance(_tokens);
        return _braceBalance.NeverCloses(_position, _topLevelStart);
    }

    /// <summary>
    /// Parses the member at the current token (<see cref="IsAtMemberAfterMissingCloseBrace"/>), so that the errors in
    /// it are reported, but not the member itself. The broken statement that is returned for it holds its tokens. One
    /// inside another such member holds none, because the outer one does, and copying them at each level would take
    /// quadratic time.
    /// </summary>
    private ExpressionStatement ParseMemberAsStatement()
    {
        var (start, isInOther) = (_position, _isInMemberAsStatement);
        _isInMemberAsStatement = true;
        try
        {
            if (IsAtAccessor())
                ParseAccessor();
            else
                ParseTypeMember(TokenKind.ClassKeyword);
        }
        finally
        {
            _isInMemberAsStatement = isInOther;
        }

        return new ExpressionStatement(new ErrorExpression(SpanFrom(start), "Misplaced member", isInOther ? [] : TokensFrom(start)), null);
    }

    /// <summary>
    /// Whether the token <paramref name="offset"/> places after the current one, in a broken statement, is a
    /// keyword that needs a body: not one used as a name, nor the <c>else</c> of an <c>else if</c> or of an
    /// entry of a <c>when</c>.
    /// </summary>
    private bool IsKeywordWithBody(int offset)
    {
        var kind = Peek(offset).Kind;
        var needsBody = kind switch
        {
            TokenKind.ElseKeyword => Peek(offset + 1).Kind != TokenKind.IfKeyword && !IsArrowNext(offset + 1),
            TokenKind.ObjectKeyword => Peek(offset - 1).Kind == TokenKind.Equals,
            TokenKind.IfKeyword or TokenKind.WhenKeyword or TokenKind.TryKeyword or TokenKind.CatchKeyword or TokenKind.FinallyKeyword => true,
            _ => IsLoopKeyword(kind),
        };
        return needsBody
            && !(Peek(offset - 1).Kind is TokenKind.Dot or TokenKind.QuestionDot && !IsAtStartOfLine(offset))
            && !IsKeywordAsDeclaredName(offset);
    }

    /// <summary>
    /// A broken statement of a body, at <paramref name="index"/> among the statements, that a <c>}</c> after it may
    /// belong to.
    /// </summary>
    private sealed class BrokenStatement(int index, DueBodies bodies, string message, int headerEnd)
    {
        public int Index { get; } = index;

        public DueBodies Bodies { get; } = bodies;

        public string Message { get; } = message;

        /// <summary>
        /// Gets the position after its last token before it took any in.
        /// </summary>
        public int HeaderEnd { get; } = headerEnd;

        /// <summary>
        /// Gets or sets the position after the last token that it took in, if it took in any.
        /// </summary>
        public int? End { get; set; }
    }

    /// <summary>
    /// The bodies that are due in a broken statement that starts at token <paramref name="start"/>, from its
    /// tokens before <see cref="Position"/> (<see cref="ReadBodies"/>). Each keyword of an <c>if</c>, a loop or
    /// such makes one due, and so does the header of a local function or type. A <c>{</c> after it opens it.
    /// </summary>
    private sealed class DueBodies(int start)
    {
        private readonly AwaitedClosers _awaited = new();
        private readonly Stack<Scope> _scopes = new([new Scope(null, isBracket: false)]);
        private int _missedAt = start;

        public int Start { get; } = start;

        public int Position { get; set; } = start;

        /// <summary>
        /// Gets or sets the position of the first token that is not a modifier.
        /// </summary>
        public int Header { get; set; } = start;

        /// <summary>
        /// Gets whether the <c>{</c> that the error found missing is that of a <c>when</c>.
        /// </summary>
        public bool IsWhenUnopened { get; private set; }

        /// <summary>
        /// Gets how many brackets, braces and strings are open, with one more for the statement itself.
        /// </summary>
        public int OpenCount => _scopes.Count;

        /// <summary>
        /// Gets whether a <c>while</c> here ends a <c>do</c>.
        /// </summary>
        public bool IsAtEndOfDo => _scopes.Peek() is { UnfinishedDos: > 0, Due: 0, Missing: 0 };

        /// <summary>
        /// Gets whether a <c>{</c> that starts a line here opens a body of the statement: one is due, also where an error
        /// found its <c>{</c> missing, if no braces, and no <c>=</c> of a function, came after that error.
        /// </summary>
        public bool IsBodyNext => _scopes.Peek() is { Due: > 0 } or { IsMissedBodyNext: true };

        /// <summary>
        /// Makes a body due after the keyword <paramref name="kind"/>.
        /// </summary>
        public void Add(TokenKind kind)
        {
            var scope = _scopes.Peek();
            if (kind == TokenKind.WhileKeyword && IsAtEndOfDo)
            {
                scope.UnfinishedDos--;
                return;
            }

            if (kind == TokenKind.DoKeyword)
                scope.UnfinishedDos++;
            scope.Due++;
            scope.LastKeyword = kind;
        }

        /// <summary>
        /// Keeps that an error found a <c>{</c> missing at token <paramref name="position"/>. The body that is due stays
        /// missing whatever braces follow, so a <c>}</c> may be taken for it. The first <c>{</c> from there on is still
        /// read as that of the body when it starts a line (<see cref="IsBodyNext"/>).
        /// </summary>
        public void Miss(int position)
        {
            if (position == _missedAt)
                return;

            _missedAt = position;
            var scope = _scopes.Peek();
            IsWhenUnopened = scope is { Due: > 0, LastKeyword: TokenKind.WhenKeyword };
            scope.IsMissedBodyNext = scope.Due > 0;
            scope.Missing += Math.Max(scope.Due, 1);
            scope.Due = 0;
        }

        /// <summary>
        /// Ends the innermost body that is due, at a <c>}</c> that was taken into the statement, and the brackets
        /// that are open in it.
        /// </summary>
        public void TakeCloseBrace()
        {
            if (!IsAnyDue(out _))
                return;

            var openCount = _scopes.Count;
            while (!_scopes.Peek().IsAnyDue)
                _scopes.Pop();
            _awaited.CloseBrackets(openCount - _scopes.Count);

            var scope = _scopes.Peek();
            IsWhenUnopened = false;
            if (scope.Missing > 0)
                scope.Missing--;
            else
                scope.Due--;
        }

        /// <summary>
        /// Reads the token at <paramref name="position"/>, which may open or close brackets.
        /// </summary>
        public void Track(int position, TokenKind kind)
        {
            var scope = _scopes.Peek();
            if (kind == TokenKind.OpenBrace || (kind == TokenKind.Equals && scope.LastKeyword == TokenKind.FuncKeyword))
            {
                scope.IsMissedBodyNext = false;
                if (scope.Due > 0)
                    scope.Due--;
            }

            _awaited.Track(kind);
            if (_awaited.Count == _scopes.Count)
            {
                var isBracket = kind is TokenKind.OpenParen or TokenKind.OpenBracket or TokenKind.QuestionOpenBracket;
                _scopes.Push(new Scope(isBracket ? scope.OpenBrace : position, isBracket));
            }

            // What is due in brackets stays so after them, as in 'F(if a b) }'.
            var due = 0;
            while (_awaited.Count < _scopes.Count - 1)
            {
                var closed = _scopes.Pop();
                due = closed.IsBracket ? due + closed.Due + closed.Missing : 0;
            }

            _scopes.Peek().Missing += due;
        }

        /// <summary>
        /// Whether a body is due here, outside any braces that are closed. <paramref name="openBrace"/> is the
        /// position of the <c>{</c> of the statement that the body is in, if any.
        /// </summary>
        public bool IsAnyDue(out int? openBrace)
        {
            openBrace = _scopes.Peek().OpenBrace;
            foreach (var scope in _scopes)
            {
                if (scope.IsAnyDue)
                    return true;
                if (!scope.IsBracket)
                    return false;
            }

            return false;
        }

        /// <summary>
        /// What is due in the statement, or in brackets, braces or a string opened in it.
        /// </summary>
        private sealed class Scope(int? openBrace, bool isBracket)
        {
            /// <summary>Gets the position of the innermost <c>{</c>, string or interpolation around it.</summary>
            public int? OpenBrace { get; } = openBrace;

            /// <summary>Gets whether it is in parentheses or brackets.</summary>
            public bool IsBracket { get; } = isBracket;

            /// <summary>Gets or sets the number of bodies that a <c>{</c> may still open.</summary>
            public int Due { get; set; }

            /// <summary>Gets or sets the number of bodies whose <c>{</c> is missing.</summary>
            public int Missing { get; set; }

            /// <summary>
            /// Gets or sets whether a body is among <see cref="Missing"/> and neither its <c>{</c> nor the <c>=</c> of a
            /// function came after the error.
            /// </summary>
            public bool IsMissedBodyNext { get; set; }

            /// <summary>Gets or sets the number of <c>do</c> that have no <c>while</c> yet.</summary>
            public int UnfinishedDos { get; set; }

            /// <summary>Gets or sets the last keyword that made a body due.</summary>
            public TokenKind LastKeyword { get; set; }

            public bool IsAnyDue => Due + Missing > 0;
        }
    }
}

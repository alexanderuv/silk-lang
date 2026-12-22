using Silk.Compiler.Lexer;

namespace Silk.Compiler.Syntax;

internal sealed partial class Parser
{
    /// <summary>
    /// The position of the token after the type arguments that start at each <c>&lt;</c> looked at
    /// so far, or <see langword="null"/> where none do.
    /// </summary>
    private readonly Dictionary<int, int?> _typeArgumentEnds = [];

    /// <summary>
    /// The offset of the token after the type arguments whose <c>&lt;</c> is the current token, or
    /// <see langword="null"/> when no complete list of types is there.
    /// </summary>
    private int? PeekPastTypeArguments()
    {
        // Each '<' of 'a<b<c<d' starts a look through those that follow it, so what one finds is kept.
        if (!_typeArgumentEnds.ContainsKey(_position))
            new TypeArgumentLookahead(this).Run();

        return _typeArgumentEnds[_position] - _position;
    }

    /// <summary>
    /// Looks past the type arguments at the current token without parsing them. It accepts the types
    /// of the grammar (<c>type</c> in <c>silk.ebnf</c>), all of which <see cref="ParseFullTypeSyntax"/>
    /// parses.
    /// </summary>
    /// <remarks>
    /// It keeps the lists it is in on a stack of its own and does not recurse, because what it looks
    /// through may be no type at all: the arguments of <c>F(a&lt;b, a&lt;b)</c> do not nest, but look
    /// here as if each were a type argument of the one before it.
    /// </remarks>
    private sealed class TypeArgumentLookahead(Parser parser)
    {
        private enum ListKind
        {
            /// <summary>Type arguments, which <c>&gt;</c> ends.</summary>
            Arguments,

            /// <summary>The parameters of a function type, or a type in parentheses, which <c>)</c> ends.</summary>
            Parentheses,

            /// <summary>The return type of a function type, which is one type without an end of its own.</summary>
            Return,
        }

        /// <summary>
        /// A list of types that has started and not ended.
        /// </summary>
        /// <param name="Kind">What kind of list it is.</param>
        /// <param name="Start">The offset of its first token.</param>
        /// <param name="Count">The number of types started in it.</param>
        /// <param name="IsFirstName">Whether the name that type arguments follow is the first of its type.</param>
        /// <param name="HasReceiver">Whether the function type has a receiver.</param>
        private readonly record struct TypeList(ListKind Kind, int Start, int Count, bool IsFirstName = false, bool HasReceiver = false);

        private readonly Stack<TypeList> _open = new();

        /// <summary>
        /// What the next token is looked at for.
        /// </summary>
        private enum Step
        {
            /// <summary>The start of a type.</summary>
            Type,

            /// <summary>A name after a <c>.</c> in a type.</summary>
            LaterName,

            /// <summary>What follows a type that has ended.</summary>
            AfterType,
        }

        // The offset of the next token, and what it is looked at for.
        private int _next;
        private Step _step;

        /// <summary>
        /// Records in <see cref="_typeArgumentEnds"/> where the type arguments at the current token end,
        /// and the same for those looked at on the way.
        /// </summary>
        public void Run()
        {
            Open(new TypeList(ListKind.Arguments, Start: 0, Count: 1), typeOffset: 1);
            while (_open.Count > 0)
            {
                var isTypeSoFar = _step switch
                {
                    Step.Type => LookAtType(),
                    Step.LaterName => LookPastName(isFirst: false),
                    _ => LookAfterType(),
                };
                if (isTypeSoFar)
                    continue;

                // The lists that are open need the type that is not there.
                foreach (var list in _open.Where(static list => list.Kind == ListKind.Arguments))
                    parser._typeArgumentEnds[parser._position + list.Start] = null;
                return;
            }
        }

        private void Open(TypeList list, int typeOffset)
        {
            _open.Push(list);
            _next = typeOffset;
            _step = Step.Type;
        }

        /// <summary>
        /// Looks past the start of a type: up to the first list in it, or to its end if it has none.
        /// </summary>
        /// <returns>Whether a type can start there.</returns>
        private bool LookAtType()
        {
            if (parser.Peek(_next).Kind != TokenKind.OpenParen)
                return LookPastName(isFirst: true);

            OpenParentheses(hasReceiver: false);
            return true;
        }

        private void OpenParentheses(bool hasReceiver)
        {
            var isEmpty = parser.Peek(_next + 1).Kind == TokenKind.CloseParen;
            Open(new TypeList(ListKind.Parentheses, _next, Count: isEmpty ? 0 : 1, HasReceiver: hasReceiver), _next + 1);
            if (isEmpty)
                _step = Step.AfterType;
        }

        /// <summary>
        /// Looks past a name in a type, up to the type arguments after it or, if it has none, to what
        /// follows it.
        /// </summary>
        private bool LookPastName(bool isFirst)
        {
            if (!IsIdentifier(parser.Peek(_next).Kind))
                return false;

            _next++;
            if (parser.Peek(_next).Kind != TokenKind.LessThan)
            {
                LookAfterName(isFirst);
                return true;
            }

            if (!parser._typeArgumentEnds.TryGetValue(parser._position + _next, out var end))
            {
                Open(new TypeList(ListKind.Arguments, _next, Count: 1, IsFirstName: isFirst), _next + 1);
                return true;
            }

            if (end is not { } known)
                return false;

            _next = known - parser._position;
            LookAfterName(isFirst);
            return true;
        }

        /// <summary>
        /// Looks at what follows a name and its type arguments: the parameters of a function type of
        /// which it is the receiver, another name, or the end of the type.
        /// </summary>
        private void LookAfterName(bool isFirst)
        {
            var kind = parser.Peek(_next).Kind;
            if (isFirst && parser.Peek(_next + 1).Kind == TokenKind.OpenParen
                && (kind == TokenKind.Dot || (kind == TokenKind.QuestionDot && parser.IsAttachedToPrevious(_next))))
            {
                _next++;
                OpenParentheses(hasReceiver: true);
            }
            else if (kind == TokenKind.Dot)
            {
                _next++;
                _step = Step.LaterName;
            }
            else
            {
                EndNullableType();
            }
        }

        private void EndNullableType()
        {
            if (parser.Peek(_next).Kind == TokenKind.Question && parser.IsAttachedToPrevious(_next))
                _next++;
            _step = Step.AfterType;
        }

        /// <summary>
        /// Looks past what follows a type: a comma, or the end of the list that the type is in.
        /// </summary>
        /// <returns>Whether either is there.</returns>
        private bool LookAfterType()
        {
            var list = _open.Pop();
            var kind = parser.Peek(_next).Kind;
            switch (list.Kind)
            {
                case ListKind.Return:
                    // The '?' after a function type with a receiver belongs to its return type.
                    if (!list.HasReceiver)
                        EndNullableType();
                    return true;

                case ListKind.Arguments or ListKind.Parentheses when kind == TokenKind.Comma:
                    Open(list with { Count = list.Count + 1 }, _next + 1);
                    return true;

                case ListKind.Arguments when kind == TokenKind.GreaterThan:
                    _next++;
                    parser._typeArgumentEnds[parser._position + list.Start] = parser._position + _next;
                    LookAfterName(list.IsFirstName);
                    return true;

                case ListKind.Parentheses when kind == TokenKind.CloseParen:
                    _next++;
                    if (parser.IsArrowNext(_next))
                    {
                        Open(list with { Kind = ListKind.Return }, _next + ArrowOperator.Tokens.Length);
                        return true;
                    }

                    EndNullableType();
                    return !list.HasReceiver && list.Count == 1;

                default:
                    // The list stays open, so that it is recorded as having no end.
                    _open.Push(list);
                    return false;
            }
        }
    }
}

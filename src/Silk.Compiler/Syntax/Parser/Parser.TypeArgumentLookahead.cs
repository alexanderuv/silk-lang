using Silk.Compiler.Lexer;

namespace Silk.Compiler.Syntax;

internal sealed partial class Parser
{
    /// <summary>
    /// Where the type arguments end that start at each <c>&lt;</c> looked at so far, or <see langword="null"/> where
    /// none do.
    /// </summary>
    private readonly Dictionary<int, int?> _typeArgumentEnds = [];

    /// <summary>
    /// Finds the offset after the type arguments that start at <paramref name="offset"/>, or <see langword="null"/> if
    /// no complete list of types is there.
    /// </summary>
    private int? PeekPastTypeArguments(int offset = 0)
    {
        // Each '<' of 'a<b<c<d' starts a look through those that follow it, so what one finds is kept.
        var start = _tokens.Position + offset;
        if (!_typeArgumentEnds.TryGetValue(start, out var end))
        {
            new TypeArgumentLookahead(this).Run(offset);
            end = _typeArgumentEnds[start];
        }

        return end - _tokens.Position;
    }

    /// <summary>
    /// Looks past type arguments without parsing them. It does not recurse, because in <c>F(a&lt;b, a&lt;b)</c> every
    /// comparison looks like a type argument of the one before it, however many there are.
    /// </summary>
    private sealed class TypeArgumentLookahead(Parser parser)
    {
        private readonly Parser _parser = parser;

        private enum ListKind
        {
            Arguments,

            /// <summary>The parameters of a function type, or a type in parentheses.</summary>
            Parentheses,

            /// <summary>The return type of a function type, which is one type without an end of its own.</summary>
            Return,
        }

        /// <summary>A list of types that has started and not ended.</summary>
        /// <param name="Count">How many types have started in it.</param>
        /// <param name="IsFirstName">Whether the name that type arguments follow is the first of its type.</param>
        /// <param name="HasReceiver">Whether the function type has a receiver.</param>
        private readonly record struct TypeList(ListKind Kind, int Start, int Count, bool IsFirstName = false, bool HasReceiver = false);

        private readonly Stack<TypeList> _open = new();

        private enum Step
        {
            Type,

            /// <summary>A name after a <c>.</c> in a type.</summary>
            LaterName,

            AfterType,
        }

        // The offset of the next token, and what it is looked at for.
        private int _next;
        private Step _step;

        /// <summary>
        /// Records where the type arguments at <paramref name="offset"/> end, and the same for those met on the way.
        /// </summary>
        public void Run(int offset)
        {
            Open(new TypeList(ListKind.Arguments, offset, Count: 1), offset + 1);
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
                    _parser._typeArgumentEnds[_parser._tokens.Position + list.Start] = null;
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
        /// Looks past the start of a type, and returns whether one can start there. The types must be those that
        /// <see cref="ParseFullTypeSyntax"/> parses.
        /// </summary>
        private bool LookAtType()
        {
            if (_parser.Peek(_next).Kind != TokenKind.OpenParen)
                return LookPastName(isFirst: true);

            OpenParentheses(hasReceiver: false);
            return true;
        }

        private void OpenParentheses(bool hasReceiver)
        {
            var isEmpty = _parser.Peek(_next + 1).Kind == TokenKind.CloseParen;
            Open(new TypeList(ListKind.Parentheses, _next, Count: isEmpty ? 0 : 1, HasReceiver: hasReceiver), _next + 1);
            if (isEmpty)
                _step = Step.AfterType;
        }

        private bool LookPastName(bool isFirst)
        {
            if (!IsIdentifier(_parser.Peek(_next).Kind))
                return false;

            _next++;
            if (_parser.Peek(_next).Kind != TokenKind.LessThan)
            {
                LookAfterName(isFirst);
                return true;
            }

            Open(new TypeList(ListKind.Arguments, _next, Count: 1, IsFirstName: isFirst), _next + 1);
            return true;
        }

        /// <summary>
        /// Looks at what follows a name and its type arguments: the parameters of a function type with this receiver,
        /// another name, or the end of the type.
        /// </summary>
        private void LookAfterName(bool isFirst)
        {
            var kind = _parser.Peek(_next).Kind;
            if (isFirst && _parser.Peek(_next + 1).Kind == TokenKind.OpenParen
                && (kind == TokenKind.Dot || (kind == TokenKind.QuestionDot && _parser.IsAttachedToPrevious(_next))))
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
            if (_parser.Peek(_next).Kind == TokenKind.Question && _parser.IsAttachedToPrevious(_next))
                _next++;
            _step = Step.AfterType;
        }

        /// <summary>Looks past a comma or the end of the list, and returns whether either is there.</summary>
        private bool LookAfterType()
        {
            var list = _open.Pop();
            var kind = _parser.Peek(_next).Kind;
            switch (list.Kind)
            {
                case ListKind.Return:
                    return true;

                case ListKind.Arguments or ListKind.Parentheses when kind == TokenKind.Comma:
                    Open(list with { Count = list.Count + 1 }, _next + 1);
                    return true;

                case ListKind.Arguments when kind == TokenKind.GreaterThan:
                    _next++;
                    _parser._typeArgumentEnds[_parser._tokens.Position + list.Start] = _parser._tokens.Position + _next;
                    LookAfterName(list.IsFirstName);
                    return true;

                case ListKind.Parentheses when kind == TokenKind.CloseParen:
                    _next++;
                    if (_parser.IsArrowNext(_next))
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

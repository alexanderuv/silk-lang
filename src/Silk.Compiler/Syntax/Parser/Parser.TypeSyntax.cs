using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

internal sealed partial class Parser
{
    /// <summary>
    /// Whether the parentheses that open at each token looked at so far can be the parameters of a function type, with
    /// an arrow after them.
    /// </summary>
    private readonly Dictionary<int, bool> _arrowAfterParenthesesAt = [];

    /// <summary>
    /// Parses a type. A <c>?</c> belongs to it only when written against it, so in <c>x is T ? a : b</c> it starts a
    /// ternary.
    /// </summary>
    private TypeSyntax ParseType()
    {
        var outer = EnterNested("type");
        var start = _tokens.Position;
        var type = ParsePrimaryTypeSyntax();

        // A '.' after parentheses is no part of the type: 'x as (A).B' is '(x as (A)).B'.
        if (type is SimpleTypeSyntax)
        {
            while (IsAtDotAndIdentifier())
            {
                NestParsed("type", start);
                var dot = Advance();
                var rightName = Advance();
                var typeArgs = Check(TokenKind.LessThan) ? ParseTypeArgumentList() : null;
                var right = new SimpleTypeSyntax(rightName, typeArgs);
                type = new QualifiedTypeSyntax(type, dot, right);
            }

            RejectDotAtEndOfLine();
        }

        if (Check(TokenKind.Question) && IsAttachedToPrevious())
        {
            var questionToken = Advance();
            type = new NullableTypeSyntax(type, questionToken);
        }

        LeaveNested(outer);
        return type;
    }

    private bool IsAtDotAndIdentifier() => Check(TokenKind.Dot) && !IsAtEntryWithLeadingDot() && IsAtIdentifier(1);

    /// <summary>
    /// Reports a <c>.</c> that ends the line of a type without a name after it. On its own line, what follows the dot
    /// may belong to something else.
    /// </summary>
    private void RejectDotAtEndOfLine()
    {
        if (!Check(TokenKind.Dot) || !(IsAtStartOfLine(1) || Peek(1).Kind == TokenKind.EndOfFile))
            return;

        Advance(); // .
        throw Expected(DiagnosticDescriptors.Parser.ExpectedIdentifierAfterDot);
    }

    private TypeSyntax ParsePrimaryTypeSyntax()
    {
        if (Check(TokenKind.OpenParen))
        {
            return ParseFunctionTypeSyntax(null, null);
        }

        if (IsAtIdentifier())
        {
            var name = Advance();
            var typeArgs = Check(TokenKind.LessThan) ? ParseTypeArgumentList() : null;
            var simpleType = new SimpleTypeSyntax(name, typeArgs);

            if (Check(TokenKind.Dot) && AreReceiversParametersNext())
            {
                return ParseFunctionTypeSyntax(simpleType, Advance());
            }

            // The lexer reads the '?.' of 'Type?.() -> Return' as one token, which here is the '?' of the receiver and
            // a '.'.
            if (Check(TokenKind.QuestionDot) && IsAttachedToPrevious() && AreReceiversParametersNext())
            {
                var questionDot = Advance();
                var question = new Token(TokenKind.Question, new TextSpan(questionDot.Span.Start, 1), null, questionDot.LeadingTrivia, []);
                var dot = new Token(TokenKind.Dot, new TextSpan(questionDot.Span.Start + 1, 1), null, [], questionDot.TrailingTrivia);
                return ParseFunctionTypeSyntax(new NullableTypeSyntax(simpleType, question), dot);
            }

            return simpleType;
        }

        throw Expected(DiagnosticDescriptors.Parser.ExpectedType);
    }

    /// <summary>
    /// Whether the <c>.</c> or <c>?.</c> makes the type before it the receiver of a function type. A <c>(</c> on a
    /// later line more likely starts a statement, so it needs an arrow after it.
    /// </summary>
    private bool AreReceiversParametersNext()
    {
        if (Peek(1).Kind != TokenKind.OpenParen)
            return false;
        if (!IsAtStartOfLine(1))
            return true;

        if (!_arrowAfterParenthesesAt.TryGetValue(_tokens.Position + 1, out var hasArrow))
        {
            LookPastParentheses(1);
            hasArrow = _arrowAfterParenthesesAt[_tokens.Position + 1];
        }

        return hasArrow;
    }

    /// <summary>
    /// Records in <see cref="_arrowAfterParenthesesAt"/> the parentheses at <paramref name="offset"/> and all in them,
    /// so that nested ones are looked at only once.
    /// </summary>
    private void LookPastParentheses(int offset)
    {
        Stack<int> open = [];
        do
        {
            var kind = Peek(offset).Kind;
            if (kind == TokenKind.OpenParen)
            {
                open.Push(_tokens.Position + offset);
            }
            else if (kind == TokenKind.CloseParen)
            {
                _arrowAfterParenthesesAt[open.Pop()] = IsArrowNext(offset + 1);
            }
            else if (!IsIdentifier(kind)
                && kind is not (TokenKind.LessThan or TokenKind.GreaterThan or TokenKind.Minus or TokenKind.Comma
                    or TokenKind.Dot or TokenKind.Question or TokenKind.QuestionDot
                    or TokenKind.QuestionQuestion)) // 'Int??' is no type, but is meant as one.
            {
                // All that are still open hold this token.
                foreach (var position in open)
                    _arrowAfterParenthesesAt[position] = false;
                return;
            }

            offset++;
        }
        while (open.Count > 0);
    }

    private TypeSyntax ParseFunctionTypeSyntax(TypeSyntax? receiverType, Token? receiverDot)
    {
        var openParen = Advance();
        var paramTypes = ImmutableArray.CreateBuilder<TypeSyntax>();
        var separators = ImmutableArray.CreateBuilder<Token>();

        if (!Check(TokenKind.CloseParen))
        {
            paramTypes.Add(ParseType());
            while (Check(TokenKind.Comma))
            {
                separators.Add(Advance());
                paramTypes.Add(ParseType());
            }
        }

        var closeParen = Expect(TokenKind.CloseParen);

        if (!IsArrowNext())
        {
            if (paramTypes.Count == 1 && receiverType is null)
            {
                return new ParenthesizedTypeSyntax(openParen, paramTypes[0], closeParen);
            }
            throw Expected(DiagnosticDescriptors.Parser.ExpectedFunctionTypeArrow);
        }

        var arrowTokens = ExpectArrow();
        var returnType = ParseType();
        var paramList = new SeparatedList<TypeSyntax>(paramTypes.ToImmutable(), separators.ToImmutable());
        return new FunctionTypeSyntax(receiverType, receiverDot, openParen, paramList, closeParen, arrowTokens, returnType);
    }

    private TypeArgumentList ParseTypeArgumentList()
    {
        var lessThan = Advance();
        var args = WithEntryBody(null, () => ParseSeparatedList(
            ParseType,
            TokenKind.Comma,
            TokenKind.GreaterThan));
        var greaterThan = Expect(TokenKind.GreaterThan);

        return new TypeArgumentList(lessThan, args, greaterThan);
    }

    /// <summary>
    /// Whether a <c>&lt;</c> starts type arguments and is no comparison. It touches the name before it, and a call, a
    /// member access or a trailing lambda follows the <c>&gt;</c>.
    /// </summary>
    private bool IsAtTypeArguments(in ExpressionContext ctx)
    {
        if (!Check(TokenKind.LessThan) || !IsAttachedToPrevious() || PeekPastTypeArguments() is not { } next)
            return false;

        return Peek(next).Kind switch
        {
            TokenKind.OpenParen => IsAttachedToPrevious(next),
            TokenKind.Dot => IsAttachedToPrevious(next) && !_tokens.IsAtSequence([TokenKind.Dot, TokenKind.Dot], next),
            TokenKind.OpenBrace => !ctx.IsTrailingLambdaSuppressed,
            _ => false,
        };
    }

    /// <summary>Parses a type that is only a name, or several separated by dots.</summary>
    private TypeSyntax ParseNamedType()
    {
        var outer = EnterNested("type");
        var start = _tokens.Position;
        TypeSyntax type = ParseSimpleTypeName();
        while (IsAtDotAndIdentifier())
        {
            NestParsed("type", start);
            type = new QualifiedTypeSyntax(type, Advance(), ParseSimpleTypeName());
        }

        RejectDotAtEndOfLine();
        LeaveNested(outer);
        return type;
    }

    private SimpleTypeSyntax ParseSimpleTypeName()
    {
        return IsAtIdentifier()
            ? new SimpleTypeSyntax(Advance(), null)
            : throw Expected(DiagnosticDescriptors.Parser.ExpectedType);
    }

    private SeparatedList<TypeSyntax> ParseSeparatedTypeList()
    {
        var types = ImmutableArray.CreateBuilder<TypeSyntax>();
        var separators = ImmutableArray.CreateBuilder<Token>();

        types.Add(ParseNamedType());

        while (Check(TokenKind.Comma))
        {
            separators.Add(Advance());
            types.Add(ParseNamedType());
        }

        return new SeparatedList<TypeSyntax>(types.ToImmutable(), separators.ToImmutable());
    }
}

using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

internal sealed partial class Parser
{
    private TypeSyntax ParseFullTypeSyntax()
    {
        var outer = EnterNested("type");
        var start = _position;
        var type = ParsePrimaryTypeSyntax();

        // Handle qualified types (A.B.C)
        while (IsAtDotAndIdentifier())
        {
            NestParsed("type", start);
            var dot = Advance();
            var rightName = Advance();
            var typeArgs = Check(TokenKind.LessThan) ? ParseTypeArgumentList() : null;
            var right = new SimpleTypeSyntax(rightName, typeArgs);
            type = new QualifiedTypeSyntax(type, dot, right);
        }

        // Handle nullable types (T?): the '?' is written against the type.
        if (Check(TokenKind.Question) && IsAttachedToPrevious())
        {
            var questionToken = Advance();
            type = new NullableTypeSyntax(type, questionToken);
        }

        LeaveNested(outer);
        return type;
    }

    private bool IsAtDotAndIdentifier()
    {
        if (!Check(TokenKind.Dot))
            return false;

        _position++;
        var isIdentifier = IsAtIdentifier();
        _position--;
        return isIdentifier;
    }

    private TypeSyntax ParsePrimaryTypeSyntax()
    {
        // Function type: (params) -> return OR receiver.(params) -> return
        if (Check(TokenKind.OpenParen))
        {
            return ParseFunctionTypeSyntax(null, null);
        }

        // Simple type with optional type arguments
        if (IsAtIdentifier())
        {
            var name = Advance();
            var typeArgs = Check(TokenKind.LessThan) ? ParseTypeArgumentList() : null;
            var simpleType = new SimpleTypeSyntax(name, typeArgs);

            // Check for function type with receiver: Type.() -> Return
            if (Check(TokenKind.Dot) && Peek(1).Kind == TokenKind.OpenParen)
            {
                return ParseFunctionTypeSyntax(simpleType, Advance());
            }

            // A nullable receiver, Type?.() -> Return: maximal munch reads '?.' as one
            // token, which here is the receiver's '?' followed by the receiver's '.'.
            if (Check(TokenKind.QuestionDot) && Peek(1).Kind == TokenKind.OpenParen && IsAttachedToPrevious())
            {
                var questionDot = Advance();
                var question = new Token(TokenKind.Question, new TextSpan(questionDot.Span.Start, 1), null, questionDot.LeadingTrivia, []);
                var dot = new Token(TokenKind.Dot, new TextSpan(questionDot.Span.Start + 1, 1), null, [], questionDot.TrailingTrivia);
                return ParseFunctionTypeSyntax(new NullableTypeSyntax(simpleType, question), dot);
            }

            return simpleType;
        }

        throw Error(DiagnosticDescriptors.Parser.ExpectedType, DescribeCurrent());
    }

    private TypeSyntax ParseFunctionTypeSyntax(TypeSyntax? receiverType, Token? receiverDot)
    {
        var openParen = Advance(); // (
        var paramTypes = ImmutableArray.CreateBuilder<TypeSyntax>();
        var separators = ImmutableArray.CreateBuilder<Token>();

        if (!Check(TokenKind.CloseParen))
        {
            paramTypes.Add(ParseFullTypeSyntax());
            while (Check(TokenKind.Comma))
            {
                separators.Add(Advance());
                paramTypes.Add(ParseFullTypeSyntax());
            }
        }

        var closeParen = Expect(TokenKind.CloseParen);

        // Expect ->
        if (!IsArrowNext())
        {
            // It's a parenthesized type, not a function type
            if (paramTypes.Count == 1 && receiverType is null)
            {
                return new ParenthesizedTypeSyntax(openParen, paramTypes[0], closeParen);
            }
            throw Error(DiagnosticDescriptors.Parser.ExpectedFunctionTypeArrow);
        }

        var arrowTokens = ExpectArrow();
        var returnType = ParseFullTypeSyntax();
        var paramList = new SeparatedList<TypeSyntax>(paramTypes.ToImmutable(), separators.ToImmutable());
        return new FunctionTypeSyntax(receiverType, receiverDot, openParen, paramList, closeParen, arrowTokens, returnType);
    }

    private TypeArgumentList ParseTypeArgumentList()
    {
        var lessThan = Advance(); // <
        var args = ParseSeparatedList(
            ParseFullTypeSyntax,
            TokenKind.Comma,
            TokenKind.GreaterThan);
        var greaterThan = Expect(TokenKind.GreaterThan);

        return new TypeArgumentList(lessThan, args, greaterThan);
    }

    /// <summary>
    /// Whether the current token starts the type arguments of the name before it, in an
    /// expression (rule 5.5.12): a <c>&lt;</c> that touches the name, with a complete list of
    /// types after it, whose <c>&gt;</c> is touched by <c>(</c> or the <c>.</c> of a member
    /// access, or is followed by a trailing lambda. Any other <c>&lt;</c> is a comparison.
    /// </summary>
    private bool IsAtTypeArguments(in ExpressionContext ctx)
    {
        if (!Check(TokenKind.LessThan) || !IsAttachedToPrevious() || PeekPastTypeArguments(0) is not { } next)
            return false;

        return Peek(next).Kind switch
        {
            TokenKind.OpenParen => IsAttachedToPrevious(next),
            TokenKind.Dot => IsAttachedToPrevious(next) && !CheckSequence([TokenKind.Dot, TokenKind.Dot], next),
            TokenKind.OpenBrace => !ctx.IsTrailingLambdaSuppressed,
            _ => false,
        };
    }

    /// <summary>
    /// The position of the token after the type arguments that start at each <c>&lt;</c> looked at
    /// so far, or <see langword="null"/> where none do.
    /// </summary>
    private readonly Dictionary<int, int?> _typeArgumentEnds = [];

    /// <summary>
    /// The offset of the token after the type arguments whose <c>&lt;</c> is at
    /// <paramref name="offset"/>, or <see langword="null"/> when no complete list of types is
    /// there. It and the methods it uses accept the types of the grammar (<c>type</c> in
    /// <c>silk.ebnf</c>), all of which <see cref="ParseFullTypeSyntax"/> parses.
    /// </summary>
    private int? PeekPastTypeArguments(int offset)
    {
        // Each '<' of 'a<b<c<d' starts a look through all that follow it, so what was found is kept.
        if (!_typeArgumentEnds.TryGetValue(_position + offset, out var end))
        {
            end = PeekPastTypes(offset + 1) is { } close && Peek(close).Kind == TokenKind.GreaterThan ? _position + close + 1 : null;
            _typeArgumentEnds.Add(_position + offset, end);
        }

        return end - _position;
    }

    /// <summary>
    /// The offset of the token after one or more types separated by commas, the first of which
    /// is at <paramref name="offset"/>, or <see langword="null"/> when they are not there.
    /// </summary>
    private int? PeekPastTypes(int offset)
    {
        var end = PeekPastType(offset);
        while (end is { } comma && Peek(comma).Kind == TokenKind.Comma)
            end = PeekPastType(comma + 1);
        return end;
    }

    private int? PeekPastType(int offset)
    {
        // Nothing is parsed here, so only a type that nests too deeply counts.
        var outer = EnterNested("type");
        var end = PeekPastTypeCore(offset);
        _nesting = outer;
        return end;
    }

    private int? PeekPastTypeCore(int offset)
    {
        if (Peek(offset).Kind == TokenKind.OpenParen)
            return PeekPastNullableMark(PeekPastTypeInParentheses(offset, hasReceiver: false));

        var end = PeekPastSimpleType(offset);
        if (end is { } dot && Peek(dot + 1).Kind == TokenKind.OpenParen
            && (Peek(dot).Kind == TokenKind.Dot || (Peek(dot).Kind == TokenKind.QuestionDot && IsAttachedToPrevious(dot))))
        {
            return PeekPastTypeInParentheses(dot + 1, hasReceiver: true);
        }

        while (end is { } next && Peek(next).Kind == TokenKind.Dot)
            end = PeekPastSimpleType(next + 1);
        return PeekPastNullableMark(end);
    }

    private int? PeekPastNullableMark(int? offset)
        => offset is { } mark && Peek(mark).Kind == TokenKind.Question && IsAttachedToPrevious(mark) ? mark + 1 : offset;

    private int? PeekPastSimpleType(int offset)
        => !IsIdentifier(Peek(offset).Kind) ? null
            : Peek(offset + 1).Kind == TokenKind.LessThan ? PeekPastTypeArguments(offset + 1)
            : offset + 1;

    /// <summary>
    /// The offset of the token after the function type, or the type in parentheses, whose
    /// <c>(</c> is at <paramref name="offset"/>, or <see langword="null"/> when neither is
    /// there. After a receiver, only a function type can be.
    /// </summary>
    private int? PeekPastTypeInParentheses(int offset, bool hasReceiver)
    {
        var isEmpty = Peek(offset + 1).Kind == TokenKind.CloseParen;
        var first = isEmpty ? offset + 1 : PeekPastType(offset + 1);
        var last = first is { } comma && Peek(comma).Kind == TokenKind.Comma ? PeekPastTypes(comma + 1) : first;
        if (last is not { } close || Peek(close).Kind != TokenKind.CloseParen)
            return null;
        if (IsArrowNext(close + 1))
            return PeekPastType(close + 1 + ArrowOperator.Tokens.Length);
        return !hasReceiver && !isEmpty && last == first ? close + 1 : null;
    }

    /// <summary>
    /// Parses the type operand of <c>is</c> or <c>as</c>, or of a <c>when</c> entry's
    /// <c>is</c> condition. As in any type, a <c>?</c> written against the type makes it
    /// nullable (<c>x as Int?</c>); a <c>?</c> with whitespace before it is left to start
    /// a ternary (<c>x as Int ? a : b</c>), which a <c>when</c> entry's <c>is</c>
    /// condition cannot hold.
    /// </summary>
    private TypeSyntax ParseOperandType()
    {
        var type = ParseTypeSyntax();
        if (Check(TokenKind.Question) && IsAttachedToPrevious())
            type = new NullableTypeSyntax(type, Advance());

        return type;
    }

    /// <summary>
    /// Parses a type that is only a name, or several separated by dots (<c>System.Text.Rune</c>).
    /// </summary>
    private TypeSyntax ParseTypeSyntax()
    {
        var outer = EnterNested("type");
        var start = _position;
        TypeSyntax type = ParseSimpleTypeName();
        while (IsAtDotAndIdentifier())
        {
            NestParsed("type", start);
            type = new QualifiedTypeSyntax(type, Advance(), ParseSimpleTypeName());
        }

        LeaveNested(outer);
        return type;
    }

    private SimpleTypeSyntax ParseSimpleTypeName()
        => IsAtIdentifier()
            ? new SimpleTypeSyntax(Advance(), null)
            : throw Error(DiagnosticDescriptors.Parser.ExpectedType, DescribeCurrent());

    private SeparatedList<TypeSyntax> ParseSeparatedTypeList()
    {
        var types = ImmutableArray.CreateBuilder<TypeSyntax>();
        var separators = ImmutableArray.CreateBuilder<Token>();

        types.Add(ParseTypeSyntax());

        while (Check(TokenKind.Comma))
        {
            separators.Add(Advance()); // ,
            types.Add(ParseTypeSyntax());
        }

        return new SeparatedList<TypeSyntax>(types.ToImmutable(), separators.ToImmutable());
    }
}

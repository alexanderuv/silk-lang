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

        RejectDotAtEndOfLine();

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

    /// <summary>
    /// Reports a <c>.</c> that ends the line of a type and has no name after it on a later one. On its own line,
    /// what follows the dot may belong to something else, as the member in <c>x as T.class</c>.
    /// </summary>
    private void RejectDotAtEndOfLine()
    {
        if (!Check(TokenKind.Dot) || !(IsAtStartOfLine(1) || Peek(1).Kind == TokenKind.EndOfFile))
            return;

        Advance(); // .
        throw Error(DiagnosticDescriptors.Parser.ExpectedIdentifierAfterDot);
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
            if (Check(TokenKind.Dot) && AreReceiversParametersNext())
            {
                return ParseFunctionTypeSyntax(simpleType, Advance());
            }

            // A nullable receiver, Type?.() -> Return: maximal munch reads '?.' as one
            // token, which here is the receiver's '?' followed by the receiver's '.'.
            if (Check(TokenKind.QuestionDot) && IsAttachedToPrevious() && AreReceiversParametersNext())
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

    /// <summary>
    /// Whether the parameters of a function type follow the current <c>.</c> or <c>?.</c>, which makes the type
    /// before it the receiver: a <c>(</c>. On a later line, it more likely starts a statement, as in
    /// <c>(a as B).F()</c>, unless only what a type may have is in the parentheses and a <c>-></c> follows them.
    /// </summary>
    private bool AreReceiversParametersNext()
    {
        if (Peek(1).Kind != TokenKind.OpenParen)
            return false;
        if (!IsAtStartOfLine(1))
            return true;

        var depth = 1;
        for (var offset = 2; ; offset++)
        {
            switch (Peek(offset).Kind)
            {
                case TokenKind.OpenParen:
                    depth++;
                    break;
                case TokenKind.CloseParen when --depth == 0:
                    return IsArrowNext(offset + 1);
                case TokenKind.CloseParen or TokenKind.LessThan or TokenKind.GreaterThan or TokenKind.Minus or TokenKind.Comma
                    or TokenKind.Dot or TokenKind.Question or TokenKind.QuestionDot:
                case var kind when IsIdentifier(kind):
                    break;
                default:
                    return false;
            }
        }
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
        if (!Check(TokenKind.LessThan) || !IsAttachedToPrevious() || PeekPastTypeArguments() is not { } next)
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

        RejectDotAtEndOfLine();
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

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
        var type = ParsePrimaryTypeSyntax();

        // Handle qualified types (A.B.C)
        while (Check(TokenKind.Dot) && Peek(1).Kind == TokenKind.Identifier)
        {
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

        return type;
    }

    private TypeSyntax ParsePrimaryTypeSyntax()
    {
        // Function type: (params) -> return OR receiver.(params) -> return
        if (Check(TokenKind.OpenParen))
        {
            return ParseFunctionTypeSyntax(null, null);
        }

        // Simple type with optional type arguments
        if (Check(TokenKind.Identifier))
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

        return MissingType();
    }

    private TypeSyntax ParseFunctionTypeSyntax(TypeSyntax? receiverType, Token? receiverDot)
    {
        var openParen = OpenDelimiter(TokenKind.CloseParen);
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

        var skipped = SkipToCloser(openParen, TokenKind.CloseParen);
        var closeParen = ExpectCloser(openParen, TokenKind.CloseParen);

        // One type in parentheses with no '->' after it is a parenthesized type. With tokens
        // skipped after it, it is kept as a function type's parameter list, which holds them.
        if (!IsArrowNext() && paramTypes.Count == 1 && receiverType is null && skipped is null)
            return new ParenthesizedTypeSyntax(openParen, paramTypes[0], closeParen);

        // Otherwise it is a function type, whose missing '->' leaves its return type missing too.
        Token arrow;
        TypeSyntax returnType;
        if (IsArrowNext())
        {
            arrow = AdvanceArrow();
            returnType = ParseFullTypeSyntax();
        }
        else
        {
            var message = ReportMissing(DiagnosticDescriptors.Parser.ExpectedFunctionTypeArrow);
            arrow = Token.Missing(TokenKind.Minus, PreviousTokenEnd);
            returnType = new ErrorTypeSyntax(arrow.Span, message, []);
        }

        var paramList = new SeparatedList<TypeSyntax>(paramTypes.ToImmutable(), separators.ToImmutable(), skipped);
        return new FunctionTypeSyntax(receiverType, receiverDot, openParen, paramList, closeParen, arrow, returnType);
    }

    /// <summary>
    /// Reports that no type starts at the current token, and returns a zero-width error type
    /// in its place, leaving the token to the construct around it.
    /// </summary>
    private ErrorTypeSyntax MissingType()
    {
        var message = ReportError(DiagnosticDescriptors.Parser.ExpectedType, DescribeCurrent());
        return new ErrorTypeSyntax(new TextSpan(Current.Span.Start, 0), message, []);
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
    /// Parses the type operand of <c>is</c> or <c>as</c>. As in any type, a <c>?</c>
    /// written against the type makes it nullable (<c>x as Int?</c>); a <c>?</c> with
    /// whitespace before it is left to start a ternary (<c>x as Int ? a : b</c>).
    /// </summary>
    private TypeSyntax ParseOperandType()
    {
        var type = ParseTypeSyntax();
        if (Check(TokenKind.Question) && IsAttachedToPrevious())
            type = new NullableTypeSyntax(type, Advance());

        return type;
    }

    private TypeSyntax ParseTypeSyntax()
    {
        // Simple type parsing for now
        if (Check(TokenKind.Identifier))
        {
            var name = Advance();
            return new SimpleTypeSyntax(name, null);
        }

        return MissingType();
    }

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

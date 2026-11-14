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

        // Handle nullable types (T?)
        if (Check(TokenKind.Question))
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
            return ParseFunctionTypeSyntax(null);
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
                return ParseFunctionTypeSyntax(simpleType);
            }

            return simpleType;
        }

        var message = ReportError(DiagnosticDescriptors.Parser.ExpectedType, Current.Kind);
        return new ErrorTypeSyntax(Current.Span, message, []);
    }

    private TypeSyntax ParseFunctionTypeSyntax(TypeSyntax? receiverType)
    {
        // Skip dot if receiver type
        Token? receiverDot = null;
        if (receiverType is not null && Check(TokenKind.Dot))
            receiverDot = Advance();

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
        if (!CheckSequence(TokenKind.Minus, TokenKind.GreaterThan))
        {
            // It's a parenthesized type, not a function type
            if (paramTypes.Count == 1 && receiverType is null)
            {
                return new ParenthesizedTypeSyntax(openParen, paramTypes[0], closeParen);
            }
            var message = ReportError(DiagnosticDescriptors.Parser.ExpectedFunctionTypeArrow);
            // Return error type
            return new ErrorTypeSyntax(
                TextSpan.FromBounds(openParen.Span.Start, closeParen.Span.End),
                message,
                []);
        }

        var arrowMinus = Advance(); // -
        Advance(); // >
        // Use the minus token as the arrow representative (the span covers just '-' but that's acceptable)

        var returnType = ParseFullTypeSyntax();
        var paramList = new SeparatedList<TypeSyntax>(paramTypes.ToImmutable(), separators.ToImmutable());
        return new FunctionTypeSyntax(receiverType, receiverDot, openParen, paramList, closeParen, arrowMinus, returnType);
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
    /// Parses the type operand of <c>is</c> or <c>as</c>. A <c>?</c> after the type
    /// always makes it nullable (<c>x as Int?</c>), so a ternary on the result needs
    /// parentheses: <c>(x as Int) ? a : b</c>. When the <c>?</c> is followed by what
    /// can only be ternary branches (<c>x as Int ? a : b</c>), that is reported once
    /// and the <c>?</c> is left to start the ternary, so parsing recovers.
    /// </summary>
    /// <param name="operatorText">The operator, for the diagnostic: <c>as</c>, <c>as?</c>, <c>is</c> or <c>!is</c>.</param>
    private TypeSyntax ParseOperandType(string operatorText)
    {
        var type = ParseTypeSyntax();
        if (!Check(TokenKind.Question))
            return type;

        if (QuestionIsFollowedByTernaryBranches())
        {
            ReportError(DiagnosticDescriptors.Parser.NullableMarkerBeforeTernary, operatorText);
            return type;
        }

        return new NullableTypeSyntax(type, Advance());
    }

    /// <summary>
    /// True if the <c>?</c> at the current position is followed, on the same line, by a
    /// token that can start an expression but not continue one, and then by a <c>:</c>
    /// outside any brackets: text that cannot parse after a nullable type and reads as
    /// the branches of a ternary.
    /// </summary>
    private bool QuestionIsFollowedByTernaryBranches()
    {
        var next = Peek(1);
        if (IsTokenAtStartOfLine(_position + 1)
            || !CanStartExpression(next.Kind)
            || next.Kind is TokenKind.OpenBrace or TokenKind.OpenParen
                or TokenKind.Plus or TokenKind.Minus or TokenKind.Bang)
        {
            return false;
        }

        var depth = 0;
        for (var index = _position + 1; index < _tokens.Count; index++)
        {
            if (index > _position + 1 && IsTokenAtStartOfLine(index))
                return false;

            switch (_tokens[index].Kind)
            {
                case TokenKind.Colon when depth == 0:
                    return true;
                case TokenKind.OpenParen or TokenKind.OpenBracket or TokenKind.QuestionOpenBracket or TokenKind.OpenBrace:
                    depth++;
                    break;
                case TokenKind.CloseParen or TokenKind.CloseBracket or TokenKind.CloseBrace:
                    if (--depth < 0)
                        return false;
                    break;
                case TokenKind.Comma or TokenKind.Semicolon or TokenKind.Question or TokenKind.EndOfFile when depth == 0:
                    return false;
            }
        }

        return false;
    }

    private TypeSyntax ParseTypeSyntax()
    {
        // Simple type parsing for now
        if (Check(TokenKind.Identifier))
        {
            var name = Advance();
            return new SimpleTypeSyntax(name, null);
        }

        var message = ReportError(DiagnosticDescriptors.Parser.ExpectedType, Current.Kind);
        return new ErrorTypeSyntax(Current.Span, message, []);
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

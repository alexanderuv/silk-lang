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
    /// True if the <c>?</c> at the current position is followed by what can only be the
    /// branches of a ternary: a token that starts an expression and cannot continue
    /// the nullable-typed <c>is</c>/<c>as</c> expression, then a <c>:</c> outside any
    /// brackets, on the same line or on a following line that starts with it. The
    /// result of <c>is</c> or <c>as T?</c> takes no arithmetic, negation or call, and
    /// the statements that may start the next line with a <c>:</c> outside brackets
    /// (a <c>for</c> loop with a typed variable, labelled or not, an object literal
    /// with a supertype, and a <c>try</c> whose <c>catch</c> names a typed variable)
    /// are excluded, so this does not match a valid program.
    /// </summary>
    private bool QuestionIsFollowedByTernaryBranches()
    {
        var next = Peek(1);
        if (!CanStartExpression(next.Kind)
            || next.Kind is TokenKind.OpenBrace or TokenKind.ForKeyword or TokenKind.ObjectKeyword
            || next.Kind == TokenKind.Identifier && Peek(2).Kind == TokenKind.At)
        {
            return false;
        }

        // What may validly follow a nullable type operand: '->' (a 'when' entry),
        // '!=', '!!', '!is' and '!in'.
        var after = Peek(2).Kind;
        if (next.Kind == TokenKind.Minus && after == TokenKind.GreaterThan)
            return false;
        if (next.Kind == TokenKind.Bang && after is TokenKind.Equals or TokenKind.Bang or TokenKind.IsKeyword or TokenKind.InKeyword)
            return false;

        var depth = 0;
        for (var index = _position + 1; index < _tokens.Count; index++)
        {
            var kind = _tokens[index].Kind;
            if (index > _position + 1 && IsTokenAtStartOfLine(index) && kind != TokenKind.Colon)
                return false;

            switch (kind)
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
                case TokenKind.Comma or TokenKind.Semicolon or TokenKind.Question
                    or TokenKind.CatchKeyword or TokenKind.EndOfFile when depth == 0:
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

using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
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
    /// parentheses: <c>(x as Int) ? a : b</c>. When what follows the <c>?</c> parses as
    /// ternary branches (<c>x as Int ? a : b</c>), that is reported once and the
    /// <c>?</c> is left to start the ternary, so parsing recovers.
    /// </summary>
    /// <param name="operatorText">The operator, for the diagnostic: <c>as</c>, <c>as?</c>, <c>is</c> or <c>!is</c>.</param>
    /// <param name="ctx">The context of the enclosing expression.</param>
    private TypeSyntax ParseOperandType(string operatorText, in ExpressionContext ctx)
    {
        var type = ParseTypeSyntax();
        if (!Check(TokenKind.Question))
            return type;

        if (QuestionStartsTernaryBranches(ctx))
        {
            ReportError(DiagnosticDescriptors.Parser.NullableMarkerBeforeTernary, operatorText);
            return type;
        }

        return new NullableTypeSyntax(type, Advance());
    }

    /// <summary>
    /// True if the <c>?</c> at the current position, with what follows it, parses as a
    /// complete ternary (<c>? whenTrue : whenFalse</c>) whose only errors are further
    /// <see cref="DiagnosticDescriptors.Parser.NullableMarkerBeforeTernary"/> hints, and,
    /// inside an enclosing ternary's first branch, is followed by that ternary's
    /// <c>:</c>. Otherwise the <c>?</c> is read as the nullable marker, so in
    /// <c>c ? o as String? + "!" : "none"</c> the <c>:</c> stays the enclosing
    /// ternary's. The parse is undone either way, and its result is remembered for
    /// the position and context, so nested operands are not re-parsed exponentially.
    /// </summary>
    private bool QuestionStartsTernaryBranches(in ExpressionContext ctx)
    {
        var key = (_position, ctx.BracketDepth, ctx.IsConditionPosition, ctx.IsTernaryFirstBranch);
        if (_ternaryBranchSpeculations.TryGetValue(key, out var known))
            return known;

        var position = _position;
        var diagnosticCount = _diagnostics.Count;

        var placeholder = new ErrorExpression(new TextSpan(Current.Span.Start, 0), "", []);
        ParseTernaryExpression(placeholder, ctx);
        var parsed = _diagnostics.Skip(diagnosticCount)
                .All(d => d.Descriptor == DiagnosticDescriptors.Parser.NullableMarkerBeforeTernary)
            && (!ctx.IsTernaryFirstBranch || Check(TokenKind.Colon));

        _position = position;
        _diagnostics.Truncate(diagnosticCount);
        _ternaryBranchSpeculations[key] = parsed;
        return parsed;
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

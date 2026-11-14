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
    /// parentheses: <c>(x as Int) ? a : b</c>. When the text after the <c>?</c> cannot be
    /// read with a nullable type but reads as ternary branches (<c>x as Int ? a : b</c>),
    /// that is reported once and the <c>?</c> is left to start the ternary, so parsing
    /// recovers. See <see cref="QuestionCannotBeNullableMarker"/>.
    /// </summary>
    /// <param name="operatorText">The operator, for the diagnostic: <c>as</c>, <c>as?</c>, <c>is</c> or <c>!is</c>.</param>
    /// <param name="ctx">The context of the enclosing expression.</param>
    private TypeSyntax ParseOperandType(string operatorText, in ExpressionContext ctx)
    {
        var type = ParseTypeSyntax();
        if (!Check(TokenKind.Question))
            return type;

        if (QuestionCannotBeNullableMarker(ctx))
        {
            ReportError(DiagnosticDescriptors.Parser.NullableMarkerBeforeTernary, operatorText);
            return type;
        }

        return new NullableTypeSyntax(type, Advance());
    }

    /// <summary>
    /// True if the <c>?</c> at the current position, after the type of <c>is</c> or
    /// <c>as</c>, cannot be the nullable marker of a valid program and starts ternary
    /// branches instead:
    /// <list type="bullet">
    ///   <item>The next token, on the same line, starts an expression but cannot continue
    ///   one (<c>x is Int ? 1 : 2</c>): a nullable type followed by it is never valid.</item>
    ///   <item>The next token could also continue the nullable-typed expression or starts
    ///   the next line (<c>x is Int ? -1 : 2</c>): the text is parsed speculatively as
    ///   <c>? whenTrue : whenFalse</c>, followed by a <c>:</c> and second branch for each
    ///   enclosing ternary whose first branch the operand is in, and reported if that
    ///   parses with no errors other than nested hints. The nullable reading closes the
    ///   enclosing first branches with the same <c>:</c> tokens, so it would leave one
    ///   <c>:</c> that belongs to no construct: <c>c ? x as Int? - 1 : 0</c> keeps the
    ///   marker, while <c>c ? x is Int ? -1 : 2 : 3</c> is reported.</item>
    /// </list>
    /// A <c>{</c> that opens the body of an <c>if</c>, <c>while</c>, <c>for</c> or
    /// <c>when</c>, a <c>-&gt;</c> (a <c>when</c> entry) or an assignment operator after
    /// the <c>?</c>, or a token that cannot start an expression, keeps the nullable marker.
    /// </summary>
    private bool QuestionCannotBeNullableMarker(in ExpressionContext ctx)
    {
        var next = Peek(1);
        if (!CanStartExpression(next.Kind)
            || next.Kind == TokenKind.OpenBrace && ctx.IsTrailingLambdaSuppressed
            || next.Kind == TokenKind.Minus && Peek(2).Kind == TokenKind.GreaterThan)
        {
            return false;
        }

        _position++;
        var isAssignment = IsAssignmentOperator();
        var cannotContinue = !IsAtStartOfLine() && GetInfixPrecedence(ctx) == 0;
        _position--;

        if (isAssignment)
            return false;

        if (cannotContinue)
            return true;

        return QuestionStartsTernaryBranches(ctx);
    }

    /// <summary>
    /// True if the <c>?</c> at the current position, with what follows it, parses as a
    /// complete ternary (<c>? whenTrue : whenFalse</c>), followed by a <c>:</c> and a
    /// second branch for each of <see cref="ExpressionContext.OpenTernaryFirstBranches"/>,
    /// with no errors other than nested
    /// <see cref="DiagnosticDescriptors.Parser.NullableMarkerBeforeTernary"/> hints. The
    /// parse is undone either way, and its result is remembered for the position and
    /// context, so a nested operand is not speculated on again by each enclosing one.
    /// </summary>
    private bool QuestionStartsTernaryBranches(in ExpressionContext ctx)
    {
        var key = (_position, ctx.BracketDepth, ctx.IsConditionPosition, ctx.OpenTernaryFirstBranches);
        if (_ternaryBranchSpeculations.TryGetValue(key, out var known))
            return known;

        var position = _position;
        var diagnosticCount = _diagnostics.Count;

        var placeholder = new ErrorExpression(new TextSpan(Current.Span.Start, 0), "", []);
        ParseTernaryExpression(placeholder, ctx);
        var enclosing = ctx;
        while (enclosing.IsTernaryFirstBranch)
        {
            enclosing = enclosing.LeavingTernaryFirstBranch();
            if (!Check(TokenKind.Colon))
            {
                ReportError(DiagnosticDescriptors.Parser.ExpectedTokenAfter, ":", "the first branch of a ternary");
                break;
            }

            var colonToken = Advance();
            ParseTernaryBranch(colonToken, (int)Precedence.Ternary - 1, enclosing);
        }

        var parsed = _diagnostics.OnlySince(diagnosticCount, DiagnosticDescriptors.Parser.NullableMarkerBeforeTernary);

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

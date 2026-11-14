using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;

namespace Silk.Compiler.Syntax;

public sealed partial class Parser
{
    private Block ParseBlock()
    {
        var openBrace = Expect(TokenKind.OpenBrace);
        var statements = ImmutableArray.CreateBuilder<SyntaxNode>();

        while (!Check(TokenKind.CloseBrace) && !IsAtEnd)
        {
            var positionBefore = _position;
            var statement = ParseStatement();
            if (statement != null)
                statements.Add(statement);

            // Statement terminator: explicit ';', a newline before the next token,
            // or end of block. Two statements on one line without ';' is an error.
            if (Check(TokenKind.Semicolon))
            {
                Advance();
            }
            else if (!Check(TokenKind.CloseBrace) && !IsAtEnd && !IsAtStartOfLine())
            {
                ReportError(ParserDiagnostics.MissingSeparator, "statements");
            }

            // Defensive: if ParseStatement made no progress, advance to avoid an
            // infinite loop on malformed input.
            if (_position == positionBefore && !IsAtEnd)
                Advance();
        }

        var closeBrace = Expect(TokenKind.CloseBrace);
        return new Block(openBrace, statements.ToImmutable(), closeBrace);
    }

    private SyntaxNode? ParseStatement()
    {
        // Check for declarations (let, var, func, class, struct, etc.)
        if (IsAtDeclarationStart())
        {
            return ParseDeclaration();
        }

        // Check for loop statements
        if (Check(TokenKind.ForKeyword))
            return ParseForStatement(null, null);
        if (Check(TokenKind.WhileKeyword))
            return ParseWhileStatement(null, null);
        if (Check(TokenKind.DoKeyword))
            return ParseDoWhileStatement(null, null);

        // Parse the expression (could be target of assignment)
        var expr = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);

        // Check for assignment (assignments are statements, not expressions)
        if (IsAssignmentOperator())
        {
            return ParseAssignmentStatement(expr);
        }

        return new ExpressionStatement(expr, null);
    }

    private bool IsAssignmentOperator()
    {
        var kind = Current.Kind;
        if (kind == TokenKind.Equals && !CheckSequence(TokenKind.Equals, TokenKind.Equals))
            return true; // = but not == or ===
        if (kind == TokenKind.Plus && CheckSequence(TokenKind.Plus, TokenKind.Equals))
            return true; // +=
        if (kind == TokenKind.Minus && CheckSequence(TokenKind.Minus, TokenKind.Equals))
            return true; // -=
        if (kind == TokenKind.Star && CheckSequence(TokenKind.Star, TokenKind.Equals))
            return true; // *=
        if (kind == TokenKind.Slash && CheckSequence(TokenKind.Slash, TokenKind.Equals))
            return true; // /=
        if (kind == TokenKind.Percent && CheckSequence(TokenKind.Percent, TokenKind.Equals))
            return true; // %=
        return false;
    }

    private ExpressionStatement ParseAssignmentStatement(Expression target)
    {
        var kind = Current.Kind;
        AssignmentOperatorKind opKind;
        int tokenCount;

        if (kind == TokenKind.Equals)
        {
            opKind = AssignmentOperatorKind.Assign;
            tokenCount = 1;
        }
        else if (kind == TokenKind.Plus)
        {
            opKind = AssignmentOperatorKind.AddAssign;
            tokenCount = 2;
        }
        else if (kind == TokenKind.Minus)
        {
            opKind = AssignmentOperatorKind.SubtractAssign;
            tokenCount = 2;
        }
        else if (kind == TokenKind.Star)
        {
            opKind = AssignmentOperatorKind.MultiplyAssign;
            tokenCount = 2;
        }
        else if (kind == TokenKind.Slash)
        {
            opKind = AssignmentOperatorKind.DivideAssign;
            tokenCount = 2;
        }
        else // Percent
        {
            opKind = AssignmentOperatorKind.ModuloAssign;
            tokenCount = 2;
        }

        var tokens = ImmutableArray.CreateBuilder<Token>(tokenCount);
        for (var i = 0; i < tokenCount; i++)
            tokens.Add(Advance());

        // Parse the value (assignments are NOT expressions, so value cannot be another assignment)
        var value = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);

        var assignment = new AssignmentExpression(target, tokens.ToImmutable(), opKind, value);
        return new ExpressionStatement(assignment, null);
    }

    private bool IsAtDeclarationStart()
    {
        var kind = Current.Kind;

        // Direct declaration keywords
        if (kind is TokenKind.LetKeyword or TokenKind.VarKeyword or TokenKind.FuncKeyword
            or TokenKind.ClassKeyword or TokenKind.StructKeyword or TokenKind.InterfaceKeyword
            or TokenKind.ObjectKeyword or TokenKind.ExtensionKeyword or TokenKind.EnumKeyword)
        {
            return true;
        }

        // Check for modifier followed by declaration
        if (IsModifierKeyword(kind))
        {
            // Look ahead to see if this leads to a declaration
            var pos = _position;
            while (pos < _tokens.Count && IsModifierKeyword(_tokens[pos].Kind))
                pos++;
            if (pos < _tokens.Count)
            {
                var afterModifiers = _tokens[pos].Kind;
                return afterModifiers is TokenKind.LetKeyword or TokenKind.VarKeyword
                    or TokenKind.FuncKeyword or TokenKind.ClassKeyword or TokenKind.StructKeyword
                    or TokenKind.InterfaceKeyword or TokenKind.ObjectKeyword
                    or TokenKind.ExtensionKeyword or TokenKind.EnumKeyword;
            }
        }

        return false;
    }

    private bool IsModifierKeyword(TokenKind kind)
    {
        return kind is TokenKind.PublicKeyword or TokenKind.PrivateKeyword
            or TokenKind.ProtectedKeyword or TokenKind.InternalKeyword
            or TokenKind.OpenKeyword or TokenKind.FinalKeyword
            or TokenKind.AbstractKeyword or TokenKind.OverrideKeyword
            or TokenKind.SealedKeyword or TokenKind.ConstKeyword
            or TokenKind.OperatorKeyword or TokenKind.InfixKeyword
            or TokenKind.MutatingKeyword or TokenKind.VarargKeyword
            or TokenKind.LocalKeyword;
    }

    private Expression ParseLabeledStatement()
    {
        var label = Advance(); // identifier
        var atToken = Advance(); // @

        return Current.Kind switch
        {
            TokenKind.ForKeyword => ParseForStatement(label, atToken),
            TokenKind.WhileKeyword => ParseWhileStatement(label, atToken),
            TokenKind.DoKeyword => ParseDoWhileStatement(label, atToken),
            _ => CreateErrorExpression(ParserDiagnostics.ExpectedLoopAfterLabel, Current.Kind)
        };
    }

    private ForStatement ParseForStatement(Token? label, Token? atToken)
    {
        var forKeyword = Advance(); // for

        // for (a, b) in ...
        if (Check(TokenKind.OpenParen))
        {
            var pattern = ParseDestructuringPattern();
            var patternIn = Expect(TokenKind.InKeyword, ParserDiagnostics.ExpectedTokenAfter, "in", "variable");
            var patternIterable = ParseConditionExpression();
            var patternBody = ParseBlock();
            return new ForStatement(label, atToken, forKeyword, null, pattern.Names[0], pattern,
                null, null, patternIn, patternIterable, patternBody);
        }

        // for name [: Type] in ... (a `let` or `var` is kept for the binder to reject)
        Token? bindingKeyword = Check(TokenKind.LetKeyword) || Check(TokenKind.VarKeyword) ? Advance() : null;
        var variableName = Expect(TokenKind.Identifier, ParserDiagnostics.ExpectedName, "variable");

        Token? colon = null;
        TypeSyntax? variableType = null;
        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            variableType = ParseFullTypeSyntax();
        }

        var inKeyword = Expect(TokenKind.InKeyword, ParserDiagnostics.ExpectedTokenAfter, "in", "variable");
        var iterable = ParseConditionExpression();
        var body = ParseBlock();

        return new ForStatement(label, atToken, forKeyword, bindingKeyword, variableName, null,
            colon, variableType, inKeyword, iterable, body);
    }

    private DestructuringPattern ParseDestructuringPattern()
    {
        var openParen = Advance(); // (
        var names = ImmutableArray.CreateBuilder<Token>();
        names.Add(Expect(TokenKind.Identifier, ParserDiagnostics.ExpectedName, "variable"));
        while (Check(TokenKind.Comma))
        {
            Advance(); // ,
            names.Add(Expect(TokenKind.Identifier, ParserDiagnostics.ExpectedName, "variable"));
        }

        var closeParen = Expect(TokenKind.CloseParen, ParserDiagnostics.ExpectedTokenAfter, ")", "destructured names");
        return new DestructuringPattern(openParen, names.ToImmutable(), closeParen);
    }

    private WhileStatement ParseWhileStatement(Token? label, Token? atToken)
    {
        var whileKeyword = Advance(); // while
        var condition = ParseConditionExpression();
        var body = ParseBlock();

        return new WhileStatement(label, atToken, whileKeyword, condition, body);
    }

    private DoWhileStatement ParseDoWhileStatement(Token? label, Token? atToken)
    {
        var doKeyword = Advance(); // do
        var body = ParseBlock();
        var whileKeyword = Expect(TokenKind.WhileKeyword, ParserDiagnostics.ExpectedTokenAfter, "while", "do block");
        var condition = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);

        return new DoWhileStatement(label, atToken, doKeyword, body, whileKeyword, condition);
    }
}

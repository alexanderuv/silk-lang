using System.Diagnostics;
using System.Globalization;
using System.Text;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;

namespace Silk.Compiler.Tests.Helpers;

/// <summary>
/// Pretty-prints AST nodes back to valid Silk source code.
/// Produces minimal parentheses based on operator precedence. Each visit writes its node
/// to the output and returns nothing.
/// </summary>
internal sealed class PrettyPrinter : SyntaxNodeVisitor<object>
{
    private readonly StringBuilder _output = new();
    private int _indentLevel;
    private const string IndentString = "    ";

    /// <summary>
    /// Prints an AST node to a string.
    /// </summary>
    public static string Print(SyntaxNode node)
    {
        var printer = new PrettyPrinter();
        node.Accept(printer);
        return printer._output.ToString();
    }

    private void Append(string text) => _output.Append(text);

    private void AppendLine()
    {
        _output.AppendLine();
        for (int i = 0; i < _indentLevel; i++)
            _output.Append(IndentString);
    }

    private void AppendLine(string text)
    {
        Append(text);
        AppendLine();
    }

    private void Indent() => _indentLevel++;
    private void Dedent() => _indentLevel--;

    // ========== Expressions ==========

    public override object? VisitLiteralExpression(LiteralExpression node)
    {
        Append((node.Kind, node.Value) switch
        {
            (LiteralKind.Integer or LiteralKind.Long or LiteralKind.Float or LiteralKind.Double, _)
                => node.Token.Value is null ? "0" : string.Create(CultureInfo.InvariantCulture, $"{node.Token.Value}"),
            (LiteralKind.Character, char c) => $"'{EscapeChar(c)}'",
            (LiteralKind.String or LiteralKind.RawString, string s) => $"\"{EscapeString(s)}\"",
            (LiteralKind.True, _) => "true",
            (LiteralKind.False, _) => "false",
            (LiteralKind.Null, _) => "null",
            _ => throw new UnreachableException($"Literal of kind {node.Kind} has value '{node.Value}'."),
        });

        return null;
    }

    private static string EscapeChar(char c) => c switch
    {
        '\n' => "\\n",
        '\r' => "\\r",
        '\t' => "\\t",
        '\\' => "\\\\",
        '\'' => "\\'",
        _ => c.ToString()
    };

    private static string EscapeString(string s)
    {
        var sb = new StringBuilder();
        foreach (var c in s)
        {
            sb.Append(c switch
            {
                '\n' => "\\n",
                '\r' => "\\r",
                '\t' => "\\t",
                '\\' => "\\\\",
                '"' => "\\\"",
                _ => c.ToString()
            });
        }
        return sb.ToString();
    }

    public override object? VisitIdentifierExpression(IdentifierExpression node)
    {
        Append(node.Name);
        node.TypeArguments?.Accept(this);

        return null;
    }

    public override object? VisitBinaryExpression(BinaryExpression node)
    {
        var info = BinaryOperatorTable.ByKind[node.Operator.Kind];

        // Print left operand
        PrintWithParensIfNeeded(node.Left, info.Precedence, isLeftChild: true, node.Operator.Kind);

        // Print operator
        Append(" ");
        Append(info.Spelling);
        Append(" ");

        // Print right operand
        PrintWithParensIfNeeded(node.Right, info.Precedence, isLeftChild: false, node.Operator.Kind);

        return null;
    }

    public override object? VisitTernaryExpression(TernaryExpression node)
    {
        // The ternary binds looser than every binary operator and is right-associative,
        // so only a ternary in condition position needs parentheses.
        if (node.Condition is TernaryExpression)
        {
            Append("(");
            node.Condition.Accept(this);
            Append(")");
        }
        else
        {
            node.Condition.Accept(this);
        }

        Append(" ? ");
        node.WhenTrue.Accept(this);
        Append(" : ");
        node.WhenFalse.Accept(this);

        return null;
    }

    private void PrintWithParensIfNeeded(Expression expr, Precedence parentPrecedence, bool isLeftChild, BinaryOperatorKind parentOp)
    {
        var needsParens = false;

        if (expr is TernaryExpression)
        {
            // Every binary operator, and a ternary's condition, binds tighter.
            needsParens = true;
        }
        else if (expr is BinaryExpression binary)
        {
            var childPrecedence = BinaryOperatorTable.ByKind[binary.Operator.Kind].Precedence;

            // Lower precedence needs parens
            if (childPrecedence < parentPrecedence)
            {
                needsParens = true;
            }
            // Same precedence: check associativity
            else if (childPrecedence == parentPrecedence)
            {
                // Right-associative operators (e.g. ??) don't need parens on right
                var isRightAssociative = BinaryOperatorTable.ByKind[parentOp].Associativity == Associativity.Right;
                if (!isLeftChild && !isRightAssociative)
                {
                    // Left-associative, right child at same precedence needs parens
                    needsParens = true;
                }
            }
        }
        else if (expr is ParenthesizedExpression { Expression: BinaryExpression innerBinary })
        {
            // The user explicitly wrote parens - check if they're semantically necessary
            var childPrecedence = BinaryOperatorTable.ByKind[innerBinary.Operator.Kind].Precedence;
            if (childPrecedence < parentPrecedence)
            {
                // Keep the parens as they're semantically necessary
                needsParens = true;
                expr = innerBinary;
            }
            // Otherwise, parens might be redundant but we should preserve explicit user parens
        }

        if (needsParens)
        {
            Append("(");
            expr.Accept(this);
            Append(")");
        }
        else
        {
            expr.Accept(this);
        }
    }

    public override object? VisitUnaryExpression(UnaryExpression node)
    {
        if (node.IsPrefix)
        {
            Append(GetUnaryOperatorText(node.Kind));
            node.Operand.Accept(this);
        }
        else
        {
            node.Operand.Accept(this);
            Append(GetUnaryOperatorText(node.Kind));
        }

        return null;
    }

    private static string GetUnaryOperatorText(UnaryOperatorKind kind) => kind switch
    {
        UnaryOperatorKind.Plus => "+",
        UnaryOperatorKind.Minus => "-",
        UnaryOperatorKind.Not => "!",
        UnaryOperatorKind.PrefixIncrement => "++",
        UnaryOperatorKind.PrefixDecrement => "--",
        UnaryOperatorKind.PostfixIncrement => "++",
        UnaryOperatorKind.PostfixDecrement => "--",
        UnaryOperatorKind.NotNull => "!!",
        _ => "?"
    };

    public override object? VisitParenthesizedExpression(ParenthesizedExpression node)
    {
        Append("(");
        node.Expression.Accept(this);
        Append(")");

        return null;
    }

    public override object? VisitAssignmentStatement(AssignmentStatement node)
    {
        node.Target.Accept(this);
        Append(" ");
        Append(GetAssignmentOperatorText(node.Kind));
        Append(" ");
        node.Value.Accept(this);

        return null;
    }

    private static string GetAssignmentOperatorText(AssignmentOperatorKind kind) => kind switch
    {
        AssignmentOperatorKind.Assign => "=",
        AssignmentOperatorKind.AddAssign => "+=",
        AssignmentOperatorKind.SubtractAssign => "-=",
        AssignmentOperatorKind.MultiplyAssign => "*=",
        AssignmentOperatorKind.DivideAssign => "/=",
        AssignmentOperatorKind.ModuloAssign => "%=",
        _ => "="
    };

    public override object? VisitMemberAccessExpression(MemberAccessExpression node)
    {
        node.Target.Accept(this);
        Append(node.IsSafeNavigation ? "?." : ".");
        Append(node.Name);
        node.TypeArguments?.Accept(this);

        return null;
    }

    public override object? VisitImplicitMemberExpression(ImplicitMemberExpression node)
    {
        Append(".");
        Append(node.Name);
        node.TypeArguments?.Accept(this);

        return null;
    }

    public override object? VisitCallExpression(CallExpression node)
    {
        node.Callee.Accept(this);
        Append("(");
        PrintSeparatedList(node.Arguments, ", ");
        Append(")");
        if (node.TrailingLambda is not null)
        {
            Append(" ");
            node.TrailingLambda.Accept(this);
        }

        return null;
    }

    public override object? VisitArgument(Argument node)
    {
        if (node.Name.HasValue)
        {
            Append(node.Name.Value.Value?.ToString() ?? "");
            Append(": ");
        }
        if (node.Ampersand.HasValue)
            Append("&");
        node.Expression.Accept(this);

        return null;
    }

    public override object? VisitIndexExpression(IndexExpression node)
    {
        node.Target.Accept(this);
        if (node.IsSafeNavigation)
            Append("?");
        Append("[");
        PrintSeparatedList(node.Arguments, ", ");
        Append("]");

        return null;
    }

    public override object? VisitRangeExpression(RangeExpression node)
    {
        node.Start.Accept(this);
        Append(node.IsExclusive ? " ..< " : " ... ");
        node.End.Accept(this);

        return null;
    }

    public override object? VisitAsExpression(AsExpression node)
    {
        node.Expression.Accept(this);
        Append(node.IsSafe ? " as? " : " as ");
        node.Type.Accept(this);

        return null;
    }

    public override object? VisitIsExpression(IsExpression node)
    {
        node.Expression.Accept(this);
        Append(node.IsNegated ? " !is " : " is ");
        node.Type.Accept(this);

        return null;
    }

    public override object? VisitInExpression(InExpression node)
    {
        node.Element.Accept(this);
        Append(node.IsNegated ? " !in " : " in ");
        node.Container.Accept(this);

        return null;
    }

    public override object? VisitIfExpression(IfExpression node)
    {
        Append("if ");
        node.Condition.Accept(this);
        Append(" ");
        node.ThenBranch.Accept(this);
        if (node.ElseBranch is not null)
        {
            Append(" else ");
            node.ElseBranch.Accept(this);
        }

        return null;
    }

    public override object? VisitWhenExpression(WhenExpression node)
    {
        Append("when");
        if (node.Subject is not null)
        {
            Append(" ");
            node.Subject.Accept(this);
        }
        Append(" { ");
        for (int i = 0; i < node.Entries.Length; i++)
        {
            if (i > 0) Append("; ");
            node.Entries[i].Accept(this);
        }
        Append(" }");

        return null;
    }

    public override object? VisitWhenEntry(WhenEntry node)
    {
        if (node.IsElse)
        {
            Append("else");
        }
        else
        {
            PrintSeparatedList(node.Conditions, ", ");
        }
        Append(" -> ");
        node.Body.Accept(this);

        return null;
    }

    public override object? VisitExpressionWhenCondition(ExpressionWhenCondition node)
    {
        node.Expression.Accept(this);

        return null;
    }

    public override object? VisitInWhenCondition(InWhenCondition node)
    {
        Append(node.IsNegated ? "!in " : "in ");
        node.Range.Accept(this);

        return null;
    }

    public override object? VisitIsWhenCondition(IsWhenCondition node)
    {
        Append(node.IsNegated ? "!is " : "is ");
        node.Type.Accept(this);

        return null;
    }

    public override object? VisitTryExpression(TryExpression node)
    {
        Append("try ");
        node.Body.Accept(this);
        foreach (var catchClause in node.CatchClauses)
        {
            Append(" ");
            catchClause.Accept(this);
        }
        if (node.FinallyClause is not null)
        {
            Append(" ");
            node.FinallyClause.Accept(this);
        }

        return null;
    }

    public override object? VisitCatchClause(CatchClause node)
    {
        Append("catch");
        if (node.Name.HasValue)
        {
            Append(" ");
            Append(node.Name.Value.Value?.ToString() ?? "");
            if (node.ExceptionType is not null)
            {
                Append(": ");
                node.ExceptionType.Accept(this);
            }
        }
        Append(" ");
        node.Body.Accept(this);

        return null;
    }

    public override object? VisitFinallyClause(FinallyClause node)
    {
        Append("finally ");
        node.Body.Accept(this);

        return null;
    }

    public override object? VisitLambdaExpression(LambdaExpression node)
    {
        Append("{ ");
        if (node.Parameters.Count > 0)
        {
            PrintSeparatedList(node.Parameters, ", ");
            Append(" -> ");
        }
        PrintSeparatedList(node.Statements, "; ");
        Append(" }");

        return null;
    }

    public override object? VisitLambdaParameter(LambdaParameter node)
    {
        Append(node.Name.Value?.ToString() ?? "");
        if (node.Type is not null)
        {
            Append(": ");
            node.Type.Accept(this);
        }

        return null;
    }

    public override object? VisitReturnExpression(ReturnExpression node)
    {
        Append("return");
        if (node.Label.HasValue)
        {
            Append("@");
            Append(node.Label.Value.Value?.ToString() ?? "");
        }
        if (node.Value is not null)
        {
            Append(" ");
            node.Value.Accept(this);
        }

        return null;
    }

    public override object? VisitBreakExpression(BreakExpression node)
    {
        Append("break");
        if (node.Label.HasValue)
        {
            Append("@");
            Append(node.Label.Value.Value?.ToString() ?? "");
        }

        return null;
    }

    public override object? VisitContinueExpression(ContinueExpression node)
    {
        Append("continue");
        if (node.Label.HasValue)
        {
            Append("@");
            Append(node.Label.Value.Value?.ToString() ?? "");
        }

        return null;
    }

    public override object? VisitThrowExpression(ThrowExpression node)
    {
        Append("throw");
        if (node.Expression is not null)
        {
            Append(" ");
            node.Expression.Accept(this);
        }

        return null;
    }

    public override object? VisitSelfExpression(SelfExpression node)
    {
        Append("self");
        if (node.Label.HasValue)
        {
            Append("@");
            Append(node.Label.Value.Value?.ToString() ?? "");
        }

        return null;
    }

    public override object? VisitSuperExpression(SuperExpression node)
    {
        Append("super");
        if (node.BaseType is { } baseType)
        {
            Append("<");
            baseType.Accept(this);
            Append(">");
        }

        if (node.Label.HasValue)
        {
            Append("@");
            Append(node.Label.Value.Value?.ToString() ?? "");
        }

        return null;
    }

    public override object? VisitObjectLiteralExpression(ObjectLiteralExpression node)
    {
        Append("object");
        if (node.BaseTypes.Count > 0)
        {
            Append(": ");
            PrintSeparatedList(node.BaseTypes, ", ");
        }
        Append(" { ");
        for (int i = 0; i < node.Members.Length; i++)
        {
            if (i > 0) Append("; ");
            node.Members[i].Accept(this);
        }
        Append(" }");

        return null;
    }

    public override object? VisitStackallocExpression(StackallocExpression node)
    {
        Append("stackalloc ");
        node.Type.Accept(this);
        Append("[");
        node.Size.Accept(this);
        Append("]");

        return null;
    }

    public override object? VisitInterpolatedStringExpression(InterpolatedStringExpression node)
    {
        Append("\"");
        foreach (var part in node.Parts)
        {
            part.Accept(this);
        }
        Append("\"");

        return null;
    }

    public override object? VisitInterpolatedStringText(InterpolatedStringText node)
    {
        Append(EscapeString(node.Text));

        return null;
    }

    public override object? VisitInterpolatedStringInterpolation(InterpolatedStringInterpolation node)
    {
        if (node.Expression is IdentifierExpression ident)
        {
            Append("$");
            Append(ident.Name);
        }
        else
        {
            Append("${");
            node.Expression.Accept(this);
            Append("}");
        }

        return null;
    }

    public override object? VisitKeyPathExpression(KeyPathExpression node)
    {
        Append("\\");
        if (node.Type is not null)
        {
            node.Type.Accept(this);
        }
        foreach (var component in node.Components)
        {
            component.Accept(this);
        }

        return null;
    }

    public override object? VisitKeyPathComponent(KeyPathComponent node)
    {
        Append(".");
        Append(node.Member.Value?.ToString() ?? "");

        return null;
    }

    // ========== Statements ==========

    public override object? VisitExpressionStatement(ExpressionStatement node)
    {
        node.Expression.Accept(this);

        return null;
    }

    public override object? VisitLocalDeclarationStatement(LocalDeclarationStatement node)
    {
        PrintModifiers(node.Modifiers);
        Append(node.IsLet ? "let " : "var ");
        Append(node.Name.Value?.ToString() ?? "");
        if (node.Type is not null)
        {
            Append(": ");
            node.Type.Accept(this);
        }
        if (node.Initializer is not null)
        {
            Append(" = ");
            node.Initializer.Accept(this);
        }
        if (node.DelegateTarget is not null)
        {
            Append(" by ");
            node.DelegateTarget.Accept(this);
        }
        if (node.Accessors is not null)
        {
            Append(" ");
            node.Accessors.Accept(this);
        }

        return null;
    }

    public override object? VisitDeclarationStatement(DeclarationStatement node)
    {
        node.Declaration.Accept(this);

        return null;
    }

    public override object? VisitBlock(Block node)
    {
        if (node.Statements.IsEmpty)
        {
            Append("{ }");
            return null;
        }

        Append("{ ");
        for (int i = 0; i < node.Statements.Length; i++)
        {
            if (i > 0) Append("; ");
            node.Statements[i].Accept(this);
        }
        Append(" }");

        return null;
    }

    public override object? VisitForStatement(ForStatement node)
    {
        if (node.Label.HasValue)
        {
            Append(node.Label.Value.Value?.ToString() ?? "");
            Append("@ ");
        }
        Append("for ");
        if (node.BindingKeyword.HasValue)
            Append(node.BindingKeyword.Value.Kind == Silk.Compiler.Lexer.TokenKind.VarKeyword ? "var " : "let ");
        if (node.Destructuring is not null)
            Append("(" + string.Join(", ", node.Destructuring.Names.Select(n => n.Value?.ToString())) + ")");
        else
            Append(node.Variable.Value?.ToString() ?? "");
        if (node.VariableType is not null)
        {
            Append(": ");
            node.VariableType.Accept(this);
        }
        Append(" in ");
        node.Iterable.Accept(this);
        Append(" ");
        node.Body.Accept(this);

        return null;
    }

    public override object? VisitWhileStatement(WhileStatement node)
    {
        if (node.Label.HasValue)
        {
            Append(node.Label.Value.Value?.ToString() ?? "");
            Append("@ ");
        }
        Append("while ");
        node.Condition.Accept(this);
        Append(" ");
        node.Body.Accept(this);

        return null;
    }

    public override object? VisitDoWhileStatement(DoWhileStatement node)
    {
        if (node.Label.HasValue)
        {
            Append(node.Label.Value.Value?.ToString() ?? "");
            Append("@ ");
        }
        Append("do ");
        node.Body.Accept(this);
        Append(" while ");
        node.Condition.Accept(this);

        return null;
    }

    // ========== Declarations ==========

    public override object? VisitFunctionDeclaration(FunctionDeclaration node)
    {
        PrintModifiers(node.Modifiers);
        Append("func ");
        node.ExplicitInterface?.Accept(this);
        Append(node.Name.Value?.ToString() ?? "");
        if (node.TypeParameters is not null)
        {
            node.TypeParameters.Accept(this);
        }
        Append("(");
        PrintSeparatedList(node.Parameters, ", ");
        Append(")");
        if (node.ReturnType is not null)
        {
            Append(": ");
            node.ReturnType.Accept(this);
        }
        foreach (var constraint in node.Constraints)
        {
            Append(" ");
            constraint.Accept(this);
        }
        if (node.Body is not null)
        {
            Append(" ");
            node.Body.Accept(this);
        }

        return null;
    }

    public override object? VisitBlockFunctionBody(BlockFunctionBody node)
    {
        node.Block.Accept(this);

        return null;
    }

    public override object? VisitExpressionFunctionBody(ExpressionFunctionBody node)
    {
        Append("= ");
        node.Expression.Accept(this);

        return null;
    }

    public override object? VisitPropertyDeclaration(PropertyDeclaration node)
    {
        PrintModifiers(node.Modifiers);
        Append(node.IsLet ? "let " : "var ");
        node.ExplicitInterface?.Accept(this);
        Append(node.Name.Value?.ToString() ?? "");
        if (node.Type is not null)
        {
            Append(": ");
            node.Type.Accept(this);
        }
        if (node.Initializer is not null)
        {
            Append(" = ");
            node.Initializer.Accept(this);
        }
        if (node.DelegateTarget is not null)
        {
            Append(" by ");
            node.DelegateTarget.Accept(this);
        }
        if (node.Accessors is not null)
        {
            Append(" ");
            node.Accessors.Accept(this);
        }

        return null;
    }

    public override object? VisitExplicitInterface(ExplicitInterface node)
    {
        node.Type.Accept(this);
        Append(".");
        return null;
    }

    public override object? VisitPropertyAccessors(PropertyAccessors node)
    {
        if (node.OpenBrace is not null) Append("{ ");
        for (var i = 0; i < node.Accessors.Length; i++)
        {
            if (i > 0) Append(" ");
            node.Accessors[i].Accept(this);
        }
        if (node.CloseBrace is not null) Append(" }");

        return null;
    }

    public override object? VisitPropertyAccessor(PropertyAccessor node)
    {
        PrintModifiers(node.Modifiers);
        Append(node.IsGetter ? "get" : "set");
        if (node.OpenParen is not null)
        {
            Append("(");
            node.Parameter?.Accept(this);
            Append(")");
        }
        if (node.Body is not null)
        {
            Append(" ");
            node.Body.Accept(this);
        }

        return null;
    }

    public override object? VisitSetterParameter(SetterParameter node)
    {
        Append(node.Name.Value?.ToString() ?? "");
        if (node.Type is not null)
        {
            Append(": ");
            node.Type.Accept(this);
        }

        return null;
    }

    public override object? VisitClassDeclaration(ClassDeclaration node)
    {
        PrintModifiers(node.Modifiers);
        Append("class ");
        Append(node.Name.Value?.ToString() ?? "");
        if (node.TypeParameters is not null)
        {
            node.TypeParameters.Accept(this);
        }
        if (node.PrimaryConstructor is not null)
        {
            node.PrimaryConstructor.Accept(this);
        }
        if (node.DelegationSpecifiers.Count > 0)
        {
            Append(": ");
            PrintSeparatedList(node.DelegationSpecifiers, ", ");
        }
        foreach (var constraint in node.Constraints)
        {
            Append(" ");
            constraint.Accept(this);
        }
        if (node.OpenBrace.HasValue)
        {
            Append(" { ");
            for (int i = 0; i < node.Members.Length; i++)
            {
                if (i > 0) Append("; ");
                node.Members[i].Accept(this);
            }
            Append(" }");
        }

        return null;
    }

    public override object? VisitStructDeclaration(StructDeclaration node)
    {
        PrintModifiers(node.Modifiers);
        Append("struct ");
        Append(node.Name.Value?.ToString() ?? "");
        if (node.TypeParameters is not null)
        {
            node.TypeParameters.Accept(this);
        }
        if (node.PrimaryConstructor is not null)
        {
            node.PrimaryConstructor.Accept(this);
        }
        if (node.DelegationSpecifiers.Count > 0)
        {
            Append(": ");
            PrintSeparatedList(node.DelegationSpecifiers, ", ");
        }
        foreach (var constraint in node.Constraints)
        {
            Append(" ");
            constraint.Accept(this);
        }
        if (node.OpenBrace.HasValue)
        {
            Append(" { ");
            for (int i = 0; i < node.Members.Length; i++)
            {
                if (i > 0) Append("; ");
                node.Members[i].Accept(this);
            }
            Append(" }");
        }

        return null;
    }

    public override object? VisitInterfaceDeclaration(InterfaceDeclaration node)
    {
        PrintModifiers(node.Modifiers);
        Append("interface ");
        Append(node.Name.Value?.ToString() ?? "");
        if (node.TypeParameters is not null)
        {
            node.TypeParameters.Accept(this);
        }
        if (node.PrimaryConstructor is not null)
        {
            node.PrimaryConstructor.Accept(this);
        }
        if (node.DelegationSpecifiers.Count > 0)
        {
            Append(": ");
            PrintSeparatedList(node.DelegationSpecifiers, ", ");
        }
        foreach (var constraint in node.Constraints)
        {
            Append(" ");
            constraint.Accept(this);
        }
        if (node.OpenBrace.HasValue)
        {
            Append(" { ");
            for (int i = 0; i < node.Members.Length; i++)
            {
                if (i > 0) Append("; ");
                node.Members[i].Accept(this);
            }
            Append(" }");
        }

        return null;
    }

    public override object? VisitObjectDeclaration(ObjectDeclaration node)
    {
        PrintModifiers(node.Modifiers);
        Append("object ");
        Append(node.Name.Value?.ToString() ?? "");
        if (node.DelegationSpecifiers.Count > 0)
        {
            Append(": ");
            PrintSeparatedList(node.DelegationSpecifiers, ", ");
        }
        if (node.OpenBrace.HasValue)
        {
            Append(" { ");
            for (int i = 0; i < node.Members.Length; i++)
            {
                if (i > 0) Append("; ");
                node.Members[i].Accept(this);
            }
            Append(" }");
        }

        return null;
    }

    public override object? VisitExtensionDeclaration(ExtensionDeclaration node)
    {
        PrintModifiers(node.Modifiers);
        Append("extension ");
        node.ExtendedType.Accept(this);
        if (node.Conformances.Count > 0)
        {
            Append(": ");
            PrintSeparatedList(node.Conformances, ", ");
        }
        foreach (var constraint in node.Constraints)
        {
            Append(" ");
            constraint.Accept(this);
        }
        Append(" { ");
        for (int i = 0; i < node.Members.Length; i++)
        {
            if (i > 0) Append("; ");
            node.Members[i].Accept(this);
        }
        Append(" }");

        return null;
    }

    public override object? VisitEnumDeclaration(EnumDeclaration node)
    {
        PrintModifiers(node.Modifiers);
        Append("enum ");
        Append(node.Name.Value?.ToString() ?? "");
        if (node.UnderlyingType is not null)
        {
            Append(": ");
            node.UnderlyingType.Accept(this);
        }
        Append(" { ");
        PrintSeparatedList(node.Members, ", ");
        Append(" }");

        return null;
    }

    public override object? VisitEnumMember(EnumMember node)
    {
        Append(node.Name.Value?.ToString() ?? "");
        if (node.Value is not null)
        {
            Append(" = ");
            node.Value.Accept(this);
        }

        return null;
    }

    public override object? VisitInitializerBlock(InitializerBlock node)
    {
        PrintModifiers(node.Modifiers);
        Append("init ");
        node.Body.Accept(this);

        return null;
    }

    public override object? VisitConstructorDeclaration(ConstructorDeclaration node)
    {
        PrintModifiers(node.Modifiers);
        Append("init(");
        PrintSeparatedList(node.Parameters, ", ");
        Append(")");
        if (node.Call is not null)
        {
            Append(" : ");
            node.Call.Accept(this);
        }

        Append(" ");
        node.Body.Accept(this);

        return null;
    }

    public override object? VisitSubscriptDeclaration(SubscriptDeclaration node)
    {
        PrintModifiers(node.Modifiers);
        Append("subscript(");
        PrintSeparatedList(node.Parameters, ", ");
        Append("): ");
        node.ReturnType.Accept(this);
        if (node.Accessors is not null)
        {
            Append(" ");
            node.Accessors.Accept(this);
        }

        return null;
    }

    // ========== Types ==========

    public override object? VisitSimpleTypeSyntax(SimpleTypeSyntax node)
    {
        Append(node.Name.Value?.ToString() ?? "");
        if (node.TypeArguments is not null)
        {
            node.TypeArguments.Accept(this);
        }

        return null;
    }

    public override object? VisitQualifiedTypeSyntax(QualifiedTypeSyntax node)
    {
        node.Left.Accept(this);
        Append(".");
        node.Right.Accept(this);

        return null;
    }

    public override object? VisitNullableTypeSyntax(NullableTypeSyntax node)
    {
        node.ElementType.Accept(this);
        Append("?");

        return null;
    }

    public override object? VisitFunctionTypeSyntax(FunctionTypeSyntax node)
    {
        if (node.ReceiverType is not null)
        {
            node.ReceiverType.Accept(this);
            Append(".");
        }
        Append("(");
        PrintSeparatedList(node.ParameterTypes, ", ");
        Append(") -> ");
        node.ReturnType.Accept(this);

        return null;
    }

    public override object? VisitParenthesizedTypeSyntax(ParenthesizedTypeSyntax node)
    {
        Append("(");
        node.InnerType.Accept(this);
        Append(")");

        return null;
    }

    // ========== Other ==========

    public override object? VisitCompilationUnit(CompilationUnit node)
    {
        if (node.NamespaceDirective is not null)
        {
            node.NamespaceDirective.Accept(this);
            AppendLine();
        }
        foreach (var import in node.Imports)
        {
            import.Accept(this);
            AppendLine();
        }
        for (int i = 0; i < node.Declarations.Length; i++)
        {
            if (i > 0 || node.Imports.Length > 0 || node.NamespaceDirective is not null) AppendLine();
            node.Declarations[i].Accept(this);
        }

        return null;
    }

    public override object? VisitNamespaceDirective(NamespaceDirective node)
    {
        Append("namespace ");
        node.Name.Accept(this);

        return null;
    }

    public override object? VisitImportDirective(ImportDirective node)
    {
        Append("import ");
        node.Name.Accept(this);
        if (node.Alias is { } alias)
            Append($" as {alias.Value}");

        return null;
    }

    public override object? VisitQualifiedName(QualifiedName node)
    {
        for (int i = 0; i < node.Parts.Length; i++)
        {
            if (i > 0) Append(".");
            Append(node.Parts[i].Value?.ToString() ?? "");
        }

        return null;
    }

    public override object? VisitParameter(Parameter node)
    {
        PrintModifier(node.VarargModifier);
        Append(node.Name.Value?.ToString() ?? "");
        Append(": ");
        PrintModifier(node.RefModifier);
        node.Type.Accept(this);
        if (node.DefaultValue is not null)
        {
            Append(" = ");
            node.DefaultValue.Accept(this);
        }

        return null;
    }

    public override object? VisitTypeParameter(TypeParameter node)
    {
        if (node.IsContravariant) Append("in ");
        if (node.IsCovariant) Append("out ");
        Append(node.Name.Value?.ToString() ?? "");

        return null;
    }

    public override object? VisitTypeParameterList(TypeParameterList node)
    {
        Append("<");
        PrintSeparatedList(node.Parameters, ", ");
        Append(">");

        return null;
    }

    public override object? VisitTypeArgumentList(TypeArgumentList node)
    {
        Append("<");
        PrintSeparatedList(node.Arguments, ", ");
        Append(">");

        return null;
    }

    public override object? VisitTypeConstraintClause(TypeConstraintClause node)
    {
        Append("where ");
        PrintSeparatedList(node.Constraints, ", ");

        return null;
    }

    public override object? VisitTypeConstraint(TypeConstraint node)
    {
        Append(node.TypeParameter.Value?.ToString() ?? "");
        Append(": ");

        if (node.IsClassConstraint)
        {
            Append("class");
        }
        else if (node.IsStructConstraint)
        {
            Append("struct");
        }
        else
        {
            for (int i = 0; i < node.TypeBounds.Length; i++)
            {
                if (i > 0)
                    Append(" & ");
                node.TypeBounds[i].Accept(this);
            }
        }

        return null;
    }

    public override object? VisitModifier(Modifier node)
    {
        Append(GetModifierText(node.Kind));

        return null;
    }

    private static string GetModifierText(ModifierKind kind) => kind switch
    {
        ModifierKind.Public => "public",
        ModifierKind.Private => "private",
        ModifierKind.Protected => "protected",
        ModifierKind.Internal => "internal",
        ModifierKind.Abstract => "abstract",
        ModifierKind.Final => "final",
        ModifierKind.Open => "open",
        ModifierKind.Sealed => "sealed",
        ModifierKind.Override => "override",
        ModifierKind.Const => "const",
        ModifierKind.Mutating => "mutating",
        ModifierKind.Local => "local",
        ModifierKind.Operator => "operator",
        ModifierKind.Infix => "infix",
        ModifierKind.Ref => "ref",
        ModifierKind.Vararg => "vararg",
        _ => ""
    };

    public override object? VisitPrimaryConstructor(PrimaryConstructor node)
    {
        Append("(");
        PrintSeparatedList(node.Parameters, ", ");
        Append(")");

        return null;
    }

    public override object? VisitPrimaryConstructorParameter(PrimaryConstructorParameter node)
    {
        PrintModifiers(node.Modifiers);
        PrintModifier(node.VarargModifier);
        if (node.LetOrVar.HasValue)
        {
            Append(node.IsLet ? "let " : "var ");
        }
        node.ExplicitInterface?.Accept(this);
        Append(node.Name.Value?.ToString() ?? "");
        Append(": ");
        node.Type.Accept(this);
        if (node.DefaultValue is not null)
        {
            Append(" = ");
            node.DefaultValue.Accept(this);
        }

        return null;
    }

    public override object? VisitConstructorCall(ConstructorCall node)
    {
        Append(node.IsDelegation ? "self(" : "super(");
        PrintSeparatedList(node.Arguments, ", ");
        Append(")");

        return null;
    }

    public override object? VisitConstructorDelegation(ConstructorDelegation node)
    {
        node.Type.Accept(this);
        Append("(");
        PrintSeparatedList(node.Arguments, ", ");
        Append(")");

        return null;
    }

    public override object? VisitInterfaceDelegation(InterfaceDelegation node)
    {
        node.Type.Accept(this);
        if (node.DelegateTarget is not null)
        {
            Append(" by ");
            node.DelegateTarget.Accept(this);
        }

        return null;
    }

    public override object? VisitErrorNode(ErrorNode node)
    {
        Append("/* error */");

        return null;
    }

    public override object? VisitErrorExpression(ErrorExpression node)
    {
        Append("/* error */");

        return null;
    }

    // ========== Helpers ==========

    private void PrintModifiers(IEnumerable<Modifier> modifiers)
    {
        foreach (var mod in modifiers)
            PrintModifier(mod);
    }

    private void PrintModifier(Modifier? modifier)
    {
        if (modifier is null)
            return;

        modifier.Accept(this);
        Append(" ");
    }

    private void PrintSeparatedList<T>(SeparatedList<T> list, string separator) where T : SyntaxNode
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (i > 0) Append(separator);
            list[i].Accept(this);
        }
    }

    private void PrintSeparatedList<T>(IEnumerable<T> list, string separator) where T : SyntaxNode
    {
        bool first = true;
        foreach (var item in list)
        {
            if (!first) Append(separator);
            first = false;
            item.Accept(this);
        }
    }
}

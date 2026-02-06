using System.Text;
using Silk.Compiler.Syntax.Internal;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;

namespace Silk.Compiler.Syntax;

/// <summary>
/// Pretty-prints AST nodes back to valid Silk source code.
/// Produces minimal parentheses based on operator precedence.
/// </summary>
public sealed class PrettyPrinter : SyntaxNodeVisitor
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

    public override void VisitLiteralExpression(LiteralExpression node)
    {
        switch (node.Kind)
        {
            case LiteralKind.Integer:
            case LiteralKind.Long:
            case LiteralKind.Float:
            case LiteralKind.Double:
                Append(node.Token.Value?.ToString() ?? "0");
                break;
            case LiteralKind.Character:
                Append($"'{EscapeChar((char)node.Value!)}'");
                break;
            case LiteralKind.String:
            case LiteralKind.RawString:
                Append($"\"{EscapeString((string)node.Value!)}\"");
                break;
            case LiteralKind.True:
                Append("true");
                break;
            case LiteralKind.False:
                Append("false");
                break;
            case LiteralKind.Null:
                Append("null");
                break;
        }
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

    public override void VisitIdentifierExpression(IdentifierExpression node)
    {
        Append(node.Name);
    }

    public override void VisitBinaryExpression(BinaryExpression node)
    {
        var parentPrecedence = GetBinaryPrecedence(node.Operator.Kind);

        // Print left operand
        PrintWithParensIfNeeded(node.Left, parentPrecedence, isLeftChild: true, node.Operator.Kind);

        // Print operator
        Append(" ");
        Append(GetBinaryOperatorText(node.Operator.Kind));
        Append(" ");

        // Print right operand
        PrintWithParensIfNeeded(node.Right, parentPrecedence, isLeftChild: false, node.Operator.Kind);
    }

    private void PrintWithParensIfNeeded(Expression expr, Precedence parentPrecedence, bool isLeftChild, BinaryOperatorKind parentOp)
    {
        var needsParens = false;

        if (expr is BinaryExpression binary)
        {
            var childPrecedence = GetBinaryPrecedence(binary.Operator.Kind);

            // Lower precedence needs parens
            if (childPrecedence < parentPrecedence)
            {
                needsParens = true;
            }
            // Same precedence: check associativity
            else if (childPrecedence == parentPrecedence)
            {
                // Right-associative operators (assignment, elvis) don't need parens on right
                var isRightAssociative = parentOp == BinaryOperatorKind.Elvis;
                if (!isLeftChild && !isRightAssociative)
                {
                    // Left-associative, right child at same precedence needs parens
                    needsParens = true;
                }
            }
        }
        else if (expr is ParenthesizedExpression paren && paren.Expression is BinaryExpression innerBinary)
        {
            // The user explicitly wrote parens - check if they're semantically necessary
            var childPrecedence = GetBinaryPrecedence(innerBinary.Operator.Kind);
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

    private static Precedence GetBinaryPrecedence(BinaryOperatorKind kind) => kind switch
    {
        BinaryOperatorKind.Or => Precedence.Disjunction,
        BinaryOperatorKind.And => Precedence.Conjunction,
        BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals or
        BinaryOperatorKind.ReferenceEquals or BinaryOperatorKind.ReferenceNotEquals => Precedence.Equality,
        BinaryOperatorKind.LessThan or BinaryOperatorKind.LessThanOrEqual or
        BinaryOperatorKind.GreaterThan or BinaryOperatorKind.GreaterThanOrEqual => Precedence.Comparison,
        BinaryOperatorKind.Add or BinaryOperatorKind.Subtract => Precedence.Additive,
        BinaryOperatorKind.Multiply or BinaryOperatorKind.Divide or BinaryOperatorKind.Modulo => Precedence.Multiplicative,
        BinaryOperatorKind.RangeInclusive or BinaryOperatorKind.RangeExclusive => Precedence.Range,
        BinaryOperatorKind.Elvis => Precedence.Elvis,
        _ => Precedence.None
    };

    private static string GetBinaryOperatorText(BinaryOperatorKind kind) => kind switch
    {
        BinaryOperatorKind.Add => "+",
        BinaryOperatorKind.Subtract => "-",
        BinaryOperatorKind.Multiply => "*",
        BinaryOperatorKind.Divide => "/",
        BinaryOperatorKind.Modulo => "%",
        BinaryOperatorKind.LessThan => "<",
        BinaryOperatorKind.LessThanOrEqual => "<=",
        BinaryOperatorKind.GreaterThan => ">",
        BinaryOperatorKind.GreaterThanOrEqual => ">=",
        BinaryOperatorKind.Equals => "==",
        BinaryOperatorKind.NotEquals => "!=",
        BinaryOperatorKind.ReferenceEquals => "===",
        BinaryOperatorKind.ReferenceNotEquals => "!==",
        BinaryOperatorKind.And => "&&",
        BinaryOperatorKind.Or => "||",
        BinaryOperatorKind.RangeInclusive => "...",
        BinaryOperatorKind.RangeExclusive => "..<",
        BinaryOperatorKind.Elvis => "?:",
        _ => "?"
    };

    public override void VisitUnaryExpression(UnaryExpression node)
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

    public override void VisitParenthesizedExpression(ParenthesizedExpression node)
    {
        Append("(");
        node.Expression.Accept(this);
        Append(")");
    }

    public override void VisitAssignmentExpression(AssignmentExpression node)
    {
        node.Target.Accept(this);
        Append(" ");
        Append(GetAssignmentOperatorText(node.Kind));
        Append(" ");
        node.Value.Accept(this);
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

    public override void VisitMemberAccessExpression(MemberAccessExpression node)
    {
        node.Target.Accept(this);
        Append(node.IsSafeNavigation ? "?." : ".");
        Append(node.Name);
    }

    public override void VisitCallExpression(CallExpression node)
    {
        node.Callee.Accept(this);
        Append("(");
        PrintSeparatedList(node.Arguments, ", ");
        Append(")");
        if (node.TrailingLambda != null)
        {
            Append(" ");
            node.TrailingLambda.Accept(this);
        }
    }

    public override void VisitArgument(Argument node)
    {
        if (node.Label.HasValue)
        {
            Append(node.Label.Value.Value?.ToString() ?? "");
            Append(": ");
        }
        node.Expression.Accept(this);
    }

    public override void VisitIndexExpression(IndexExpression node)
    {
        node.Target.Accept(this);
        if (node.IsSafeNavigation)
            Append("?");
        Append("[");
        PrintSeparatedList(node.Arguments, ", ");
        Append("]");
    }

    public override void VisitRangeExpression(RangeExpression node)
    {
        node.Start.Accept(this);
        Append(node.IsExclusive ? "..<" : "...");
        node.End.Accept(this);
    }

    public override void VisitAsExpression(AsExpression node)
    {
        node.Expression.Accept(this);
        Append(node.IsSafe ? " as? " : " as ");
        node.Type.Accept(this);
    }

    public override void VisitIsExpression(IsExpression node)
    {
        node.Expression.Accept(this);
        Append(node.IsNegated ? " !is " : " is ");
        node.Type.Accept(this);
    }

    public override void VisitInExpression(InExpression node)
    {
        node.Element.Accept(this);
        Append(node.IsNegated ? " !in " : " in ");
        node.Container.Accept(this);
    }

    public override void VisitIfExpression(IfExpression node)
    {
        Append("if ");
        node.Condition.Accept(this);
        Append(" ");
        node.ThenBranch.Accept(this);
        if (node.ElseBranch != null)
        {
            Append(" else ");
            node.ElseBranch.Accept(this);
        }
    }

    public override void VisitWhenExpression(WhenExpression node)
    {
        Append("when");
        if (node.Subject != null)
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
    }

    public override void VisitWhenEntry(WhenEntry node)
    {
        if (node.IsElse)
        {
            Append("else");
        }
        else
        {
            for (int i = 0; i < node.Conditions.Length; i++)
            {
                if (i > 0) Append(", ");
                node.Conditions[i].Accept(this);
            }
        }
        Append(" -> ");
        node.Body.Accept(this);
    }

    public override void VisitExpressionWhenCondition(ExpressionWhenCondition node)
    {
        node.Expression.Accept(this);
    }

    public override void VisitInWhenCondition(InWhenCondition node)
    {
        Append(node.IsNegated ? "!in " : "in ");
        node.Range.Accept(this);
    }

    public override void VisitIsWhenCondition(IsWhenCondition node)
    {
        Append(node.IsNegated ? "!is " : "is ");
        node.Type.Accept(this);
    }

    public override void VisitTryExpression(TryExpression node)
    {
        Append("try ");
        node.Body.Accept(this);
        foreach (var catchClause in node.CatchClauses)
        {
            Append(" ");
            catchClause.Accept(this);
        }
        if (node.FinallyClause != null)
        {
            Append(" ");
            node.FinallyClause.Accept(this);
        }
    }

    public override void VisitCatchClause(CatchClause node)
    {
        Append("catch");
        if (node.Name.HasValue)
        {
            Append(" ");
            Append(node.Name.Value.Value?.ToString() ?? "");
            if (node.ExceptionType != null)
            {
                Append(": ");
                node.ExceptionType.Accept(this);
            }
        }
        Append(" ");
        node.Body.Accept(this);
    }

    public override void VisitFinallyClause(FinallyClause node)
    {
        Append("finally ");
        node.Body.Accept(this);
    }

    public override void VisitLambdaExpression(LambdaExpression node)
    {
        Append("{ ");
        if (node.Parameters.Length > 0)
        {
            for (int i = 0; i < node.Parameters.Length; i++)
            {
                if (i > 0) Append(", ");
                node.Parameters[i].Accept(this);
            }
            Append(" -> ");
        }
        // The body is typically a Block, but we don't want nested braces
        // Print the block contents directly instead
        if (node.Body is Block block)
        {
            for (int i = 0; i < block.Statements.Length; i++)
            {
                if (i > 0) Append("; ");
                block.Statements[i].Accept(this);
            }
        }
        else
        {
            node.Body.Accept(this);
        }
        Append(" }");
    }

    public override void VisitLambdaParameter(LambdaParameter node)
    {
        Append(node.Name.Value?.ToString() ?? "");
        if (node.Type != null)
        {
            Append(": ");
            node.Type.Accept(this);
        }
    }

    public override void VisitReturnExpression(ReturnExpression node)
    {
        Append("return");
        if (node.Value != null)
        {
            Append(" ");
            node.Value.Accept(this);
        }
    }

    public override void VisitBreakExpression(BreakExpression node)
    {
        Append("break");
        if (node.Label.HasValue)
        {
            Append("@");
            Append(node.Label.Value.Value?.ToString() ?? "");
        }
    }

    public override void VisitContinueExpression(ContinueExpression node)
    {
        Append("continue");
        if (node.Label.HasValue)
        {
            Append("@");
            Append(node.Label.Value.Value?.ToString() ?? "");
        }
    }

    public override void VisitThrowExpression(ThrowExpression node)
    {
        Append("throw ");
        node.Expression.Accept(this);
    }

    public override void VisitSelfExpression(SelfExpression node)
    {
        Append("self");
    }

    public override void VisitSuperExpression(SuperExpression node)
    {
        Append("super");
    }

    public override void VisitObjectLiteralExpression(ObjectLiteralExpression node)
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
    }

    public override void VisitStackallocExpression(StackallocExpression node)
    {
        Append("stackalloc ");
        node.Type.Accept(this);
        Append("[");
        node.Size.Accept(this);
        Append("]");
    }

    public override void VisitInterpolatedStringExpression(InterpolatedStringExpression node)
    {
        Append("\"");
        foreach (var part in node.Parts)
        {
            part.Accept(this);
        }
        Append("\"");
    }

    public override void VisitInterpolatedStringText(InterpolatedStringText node)
    {
        Append(EscapeString(node.Text));
    }

    public override void VisitInterpolatedStringInterpolation(InterpolatedStringInterpolation node)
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
    }

    public override void VisitKeyPathExpression(KeyPathExpression node)
    {
        Append("\\");
        if (node.Type != null)
        {
            node.Type.Accept(this);
        }
        foreach (var component in node.Components)
        {
            component.Accept(this);
        }
    }

    public override void VisitKeyPathComponent(KeyPathComponent node)
    {
        Append(".");
        Append(node.Member.Value?.ToString() ?? "");
    }

    // ========== Statements ==========

    public override void VisitExpressionStatement(ExpressionStatement node)
    {
        node.Expression.Accept(this);
    }

    public override void VisitBlock(Block node)
    {
        Append("{ ");
        for (int i = 0; i < node.Statements.Length; i++)
        {
            if (i > 0) Append("; ");
            node.Statements[i].Accept(this);
        }
        Append(" }");
    }

    public override void VisitForStatement(ForStatement node)
    {
        if (node.Label.HasValue)
        {
            Append(node.Label.Value.Value?.ToString() ?? "");
            Append("@ ");
        }
        Append("for ");
        Append(node.Variable.Value?.ToString() ?? "");
        if (node.VariableType != null)
        {
            Append(": ");
            node.VariableType.Accept(this);
        }
        Append(" in ");
        node.Iterable.Accept(this);
        Append(" ");
        node.Body.Accept(this);
    }

    public override void VisitWhileStatement(WhileStatement node)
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
    }

    public override void VisitDoWhileStatement(DoWhileStatement node)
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
    }

    // ========== Declarations ==========

    public override void VisitFunctionDeclaration(FunctionDeclaration node)
    {
        PrintModifiers(node.Modifiers);
        Append("func ");
        Append(node.Name.Value?.ToString() ?? "");
        if (node.TypeParameters != null)
        {
            node.TypeParameters.Accept(this);
        }
        Append("(");
        PrintSeparatedList(node.Parameters, ", ");
        Append(")");
        if (node.ReturnType != null)
        {
            Append(": ");
            node.ReturnType.Accept(this);
        }
        foreach (var constraint in node.Constraints)
        {
            Append(" ");
            constraint.Accept(this);
        }
        if (node.Body != null)
        {
            Append(" ");
            node.Body.Accept(this);
        }
    }

    public override void VisitBlockFunctionBody(BlockFunctionBody node)
    {
        node.Block.Accept(this);
    }

    public override void VisitExpressionFunctionBody(ExpressionFunctionBody node)
    {
        Append("= ");
        node.Expression.Accept(this);
    }

    public override void VisitPropertyDeclaration(PropertyDeclaration node)
    {
        PrintModifiers(node.Modifiers);
        Append(node.IsLet ? "let " : "var ");
        Append(node.Name.Value?.ToString() ?? "");
        if (node.Type != null)
        {
            Append(": ");
            node.Type.Accept(this);
        }
        if (node.Initializer != null)
        {
            Append(" = ");
            node.Initializer.Accept(this);
        }
        if (node.Accessors != null)
        {
            Append(" ");
            node.Accessors.Accept(this);
        }
    }

    public override void VisitPropertyAccessors(PropertyAccessors node)
    {
        Append("{ ");
        if (node.Getter != null)
        {
            node.Getter.Accept(this);
        }
        if (node.Setter != null)
        {
            if (node.Getter != null) Append("; ");
            node.Setter.Accept(this);
        }
        Append(" }");
    }

    public override void VisitPropertyAccessor(PropertyAccessor node)
    {
        PrintModifiers(node.Modifiers);
        Append(node.IsGetter ? "get" : "set");
        if (node.Body != null)
        {
            Append(" ");
            node.Body.Accept(this);
        }
    }

    public override void VisitClassDeclaration(ClassDeclaration node)
    {
        PrintModifiers(node.Modifiers);
        Append("class ");
        Append(node.Name.Value?.ToString() ?? "");
        if (node.TypeParameters != null)
        {
            node.TypeParameters.Accept(this);
        }
        if (node.PrimaryConstructor != null)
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
    }

    public override void VisitStructDeclaration(StructDeclaration node)
    {
        PrintModifiers(node.Modifiers);
        Append("struct ");
        Append(node.Name.Value?.ToString() ?? "");
        if (node.TypeParameters != null)
        {
            node.TypeParameters.Accept(this);
        }
        if (node.PrimaryConstructor != null)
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
    }

    public override void VisitInterfaceDeclaration(InterfaceDeclaration node)
    {
        PrintModifiers(node.Modifiers);
        Append("interface ");
        Append(node.Name.Value?.ToString() ?? "");
        if (node.TypeParameters != null)
        {
            node.TypeParameters.Accept(this);
        }
        if (node.BaseInterfaces.Count > 0)
        {
            Append(": ");
            PrintSeparatedList(node.BaseInterfaces, ", ");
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
    }

    public override void VisitObjectDeclaration(ObjectDeclaration node)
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
    }

    public override void VisitExtensionDeclaration(ExtensionDeclaration node)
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
    }

    public override void VisitEnumDeclaration(EnumDeclaration node)
    {
        PrintModifiers(node.Modifiers);
        Append("enum ");
        Append(node.Name.Value?.ToString() ?? "");
        if (node.UnderlyingType != null)
        {
            Append(": ");
            node.UnderlyingType.Accept(this);
        }
        Append(" { ");
        PrintSeparatedList(node.Members, ", ");
        Append(" }");
    }

    public override void VisitEnumMember(EnumMember node)
    {
        Append(node.Name.Value?.ToString() ?? "");
        if (node.Value != null)
        {
            Append(" = ");
            node.Value.Accept(this);
        }
    }

    public override void VisitInitializerDeclaration(InitializerDeclaration node)
    {
        PrintModifiers(node.Modifiers);
        Append("init(");
        PrintSeparatedList(node.Parameters, ", ");
        Append(")");
        if (node.Delegation != null)
        {
            Append(": ");
            node.Delegation.Accept(this);
        }
        if (node.Body != null)
        {
            Append(" ");
            node.Body.Accept(this);
        }
    }

    public override void VisitInitializerDelegation(InitializerDelegation node)
    {
        Append(node.IsSelf ? "self(" : "super(");
        PrintSeparatedList(node.Arguments, ", ");
        Append(")");
    }

    public override void VisitDeinitializerDeclaration(DeinitializerDeclaration node)
    {
        Append("deinit ");
        node.Body.Accept(this);
    }

    public override void VisitSubscriptDeclaration(SubscriptDeclaration node)
    {
        PrintModifiers(node.Modifiers);
        Append("subscript(");
        PrintSeparatedList(node.Parameters, ", ");
        Append("): ");
        node.ReturnType.Accept(this);
        if (node.Accessors != null)
        {
            Append(" ");
            node.Accessors.Accept(this);
        }
    }

    // ========== Types ==========

    public override void VisitSimpleTypeSyntax(SimpleTypeSyntax node)
    {
        Append(node.Name.Value?.ToString() ?? "");
        if (node.TypeArguments != null)
        {
            node.TypeArguments.Accept(this);
        }
    }

    public override void VisitQualifiedTypeSyntax(QualifiedTypeSyntax node)
    {
        node.Left.Accept(this);
        Append(".");
        node.Right.Accept(this);
    }

    public override void VisitNullableTypeSyntax(NullableTypeSyntax node)
    {
        node.ElementType.Accept(this);
        Append("?");
    }

    public override void VisitFunctionTypeSyntax(FunctionTypeSyntax node)
    {
        if (node.ReceiverType != null)
        {
            node.ReceiverType.Accept(this);
            Append(".");
        }
        Append("(");
        PrintSeparatedList(node.ParameterTypes, ", ");
        Append(") -> ");
        node.ReturnType.Accept(this);
    }

    public override void VisitParenthesizedTypeSyntax(ParenthesizedTypeSyntax node)
    {
        Append("(");
        node.InnerType.Accept(this);
        Append(")");
    }

    public override void VisitErrorTypeSyntax(ErrorTypeSyntax node)
    {
        Append("/* error */");
    }

    // ========== Other ==========

    public override void VisitCompilationUnit(CompilationUnit node)
    {
        if (node.NamespaceDirective != null)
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
            if (i > 0 || node.Imports.Length > 0 || node.NamespaceDirective != null) AppendLine();
            node.Declarations[i].Accept(this);
        }
    }

    public override void VisitNamespaceDirective(NamespaceDirective node)
    {
        Append("namespace ");
        node.Name.Accept(this);
    }

    public override void VisitImportDirective(ImportDirective node)
    {
        Append("import ");
        node.Name.Accept(this);
    }

    public override void VisitQualifiedName(QualifiedName node)
    {
        for (int i = 0; i < node.Parts.Length; i++)
        {
            if (i > 0) Append(".");
            Append(node.Parts[i].Value?.ToString() ?? "");
        }
    }

    public override void VisitParameter(Parameter node)
    {
        PrintModifiers(node.Modifiers);
        if (node.Label.HasValue)
        {
            Append(node.Label.Value.Value?.ToString() ?? "");
            Append(" ");
        }
        Append(node.Name.Value?.ToString() ?? "");
        Append(": ");
        node.Type.Accept(this);
        if (node.DefaultValue != null)
        {
            Append(" = ");
            node.DefaultValue.Accept(this);
        }
    }

    public override void VisitTypeParameter(TypeParameter node)
    {
        if (node.IsContravariant) Append("in ");
        if (node.IsCovariant) Append("out ");
        Append(node.Name.Value?.ToString() ?? "");
    }

    public override void VisitTypeParameterList(TypeParameterList node)
    {
        Append("<");
        PrintSeparatedList(node.Parameters, ", ");
        Append(">");
    }

    public override void VisitTypeArgumentList(TypeArgumentList node)
    {
        Append("<");
        PrintSeparatedList(node.Arguments, ", ");
        Append(">");
    }

    public override void VisitTypeConstraintClause(TypeConstraintClause node)
    {
        Append("where ");
        PrintSeparatedList(node.Constraints, ", ");
    }

    public override void VisitTypeConstraint(TypeConstraint node)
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
    }

    public override void VisitModifier(Modifier node)
    {
        Append(GetModifierText(node.Kind));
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

    public override void VisitPrimaryConstructor(PrimaryConstructor node)
    {
        Append("(");
        PrintSeparatedList(node.Parameters, ", ");
        Append(")");
    }

    public override void VisitPrimaryConstructorParameter(PrimaryConstructorParameter node)
    {
        PrintModifiers(node.Modifiers);
        if (node.LetOrVar.HasValue)
        {
            Append(node.IsLet ? "let " : "var ");
        }
        Append(node.Name.Value?.ToString() ?? "");
        Append(": ");
        node.Type.Accept(this);
        if (node.DefaultValue != null)
        {
            Append(" = ");
            node.DefaultValue.Accept(this);
        }
    }

    public override void VisitConstructorDelegation(ConstructorDelegation node)
    {
        node.Type.Accept(this);
        Append("(");
        PrintSeparatedList(node.Arguments, ", ");
        Append(")");
    }

    public override void VisitInterfaceDelegation(InterfaceDelegation node)
    {
        node.Type.Accept(this);
        if (node.DelegateTarget != null)
        {
            Append(" by ");
            node.DelegateTarget.Accept(this);
        }
    }

    public override void VisitErrorNode(ErrorNode node)
    {
        Append("/* error */");
    }

    public override void VisitErrorExpression(ErrorExpression node)
    {
        Append("/* error */");
    }

    // ========== Helpers ==========

    private void PrintModifiers(IEnumerable<Modifier> modifiers)
    {
        foreach (var mod in modifiers)
        {
            mod.Accept(this);
            Append(" ");
        }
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

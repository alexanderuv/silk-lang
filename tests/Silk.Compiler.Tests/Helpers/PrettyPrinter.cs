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
/// to the output.
/// </summary>
internal sealed class PrettyPrinter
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
        printer.Visit(node);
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

    /// <summary>
    /// Writes <paramref name="node"/>, or nothing if it is an optional child that is not there.
    /// </summary>
    private void Visit(SyntaxNode? node)
    {
        switch (node)
        {
            case null: break;
            case LiteralExpression each: VisitLiteralExpression(each); break;
            case IdentifierExpression each: VisitIdentifierExpression(each); break;
            case BinaryExpression each: VisitBinaryExpression(each); break;
            case TernaryExpression each: VisitTernaryExpression(each); break;
            case UnaryExpression each: VisitUnaryExpression(each); break;
            case ParenthesizedExpression each: VisitParenthesizedExpression(each); break;
            case AssignmentStatement each: VisitAssignmentStatement(each); break;
            case MemberAccessExpression each: VisitMemberAccessExpression(each); break;
            case ImplicitMemberExpression each: VisitImplicitMemberExpression(each); break;
            case CallExpression each: VisitCallExpression(each); break;
            case Argument each: VisitArgument(each); break;
            case IndexExpression each: VisitIndexExpression(each); break;
            case RangeExpression each: VisitRangeExpression(each); break;
            case AsExpression each: VisitAsExpression(each); break;
            case IsExpression each: VisitIsExpression(each); break;
            case InExpression each: VisitInExpression(each); break;
            case IfExpression each: VisitIfExpression(each); break;
            case WhenExpression each: VisitWhenExpression(each); break;
            case WhenEntry each: VisitWhenEntry(each); break;
            case ExpressionWhenCondition each: VisitExpressionWhenCondition(each); break;
            case InWhenCondition each: VisitInWhenCondition(each); break;
            case IsWhenCondition each: VisitIsWhenCondition(each); break;
            case TryExpression each: VisitTryExpression(each); break;
            case CatchClause each: VisitCatchClause(each); break;
            case FinallyClause each: VisitFinallyClause(each); break;
            case LambdaExpression each: VisitLambdaExpression(each); break;
            case LambdaParameter each: VisitLambdaParameter(each); break;
            case ReturnExpression each: VisitReturnExpression(each); break;
            case BreakExpression each: VisitBreakExpression(each); break;
            case ContinueExpression each: VisitContinueExpression(each); break;
            case ThrowExpression each: VisitThrowExpression(each); break;
            case SelfExpression each: VisitSelfExpression(each); break;
            case SuperExpression each: VisitSuperExpression(each); break;
            case ObjectLiteralExpression each: VisitObjectLiteralExpression(each); break;
            case StackallocExpression each: VisitStackallocExpression(each); break;
            case InterpolatedStringExpression each: VisitInterpolatedStringExpression(each); break;
            case InterpolatedStringText each: VisitInterpolatedStringText(each); break;
            case InterpolatedStringInterpolation each: VisitInterpolatedStringInterpolation(each); break;
            case KeyPathExpression each: VisitKeyPathExpression(each); break;
            case KeyPathComponent each: VisitKeyPathComponent(each); break;
            case ExpressionStatement each: VisitExpressionStatement(each); break;
            case LocalDeclarationStatement each: VisitLocalDeclarationStatement(each); break;
            case DeclarationStatement each: VisitDeclarationStatement(each); break;
            case Block each: VisitBlock(each); break;
            case ForStatement each: VisitForStatement(each); break;
            case WhileStatement each: VisitWhileStatement(each); break;
            case DoWhileStatement each: VisitDoWhileStatement(each); break;
            case FunctionDeclaration each: VisitFunctionDeclaration(each); break;
            case BlockFunctionBody each: VisitBlockFunctionBody(each); break;
            case ExpressionFunctionBody each: VisitExpressionFunctionBody(each); break;
            case PropertyDeclaration each: VisitPropertyDeclaration(each); break;
            case ExplicitInterface each: VisitExplicitInterface(each); break;
            case PropertyAccessors each: VisitPropertyAccessors(each); break;
            case PropertyAccessor each: VisitPropertyAccessor(each); break;
            case SetterParameter each: VisitSetterParameter(each); break;
            case ClassDeclaration each: VisitClassDeclaration(each); break;
            case StructDeclaration each: VisitStructDeclaration(each); break;
            case InterfaceDeclaration each: VisitInterfaceDeclaration(each); break;
            case ObjectDeclaration each: VisitObjectDeclaration(each); break;
            case ExtensionDeclaration each: VisitExtensionDeclaration(each); break;
            case EnumDeclaration each: VisitEnumDeclaration(each); break;
            case EnumMember each: VisitEnumMember(each); break;
            case InitializerBlock each: VisitInitializerBlock(each); break;
            case ConstructorDeclaration each: VisitConstructorDeclaration(each); break;
            case SubscriptDeclaration each: VisitSubscriptDeclaration(each); break;
            case SimpleTypeSyntax each: VisitSimpleTypeSyntax(each); break;
            case QualifiedTypeSyntax each: VisitQualifiedTypeSyntax(each); break;
            case NullableTypeSyntax each: VisitNullableTypeSyntax(each); break;
            case FunctionTypeSyntax each: VisitFunctionTypeSyntax(each); break;
            case ParenthesizedTypeSyntax each: VisitParenthesizedTypeSyntax(each); break;
            case CompilationUnit each: VisitCompilationUnit(each); break;
            case NamespaceDirective each: VisitNamespaceDirective(each); break;
            case ImportDirective each: VisitImportDirective(each); break;
            case QualifiedName each: VisitQualifiedName(each); break;
            case Parameter each: VisitParameter(each); break;
            case TypeParameter each: VisitTypeParameter(each); break;
            case TypeParameterList each: VisitTypeParameterList(each); break;
            case TypeArgumentList each: VisitTypeArgumentList(each); break;
            case TypeConstraintClause each: VisitTypeConstraintClause(each); break;
            case TypeConstraint each: VisitTypeConstraint(each); break;
            case Modifier each: VisitModifier(each); break;
            case PrimaryConstructor each: VisitPrimaryConstructor(each); break;
            case PrimaryConstructorParameter each: VisitPrimaryConstructorParameter(each); break;
            case ConstructorCall each: VisitConstructorCall(each); break;
            case ConstructorDelegation each: VisitConstructorDelegation(each); break;
            case InterfaceDelegation each: VisitInterfaceDelegation(each); break;
            case ErrorNode each: VisitErrorNode(each); break;
            case ErrorExpression each: VisitErrorExpression(each); break;
            default: throw new UnreachableException($"{node.GetType().Name} has no case.");
        }
    }

    // ========== Expressions ==========

    private void VisitLiteralExpression(LiteralExpression node)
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

    private void VisitIdentifierExpression(IdentifierExpression node)
    {
        Append(node.Name);
        Visit(node.TypeArguments);
    }

    private void VisitBinaryExpression(BinaryExpression node)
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
    }

    private void VisitTernaryExpression(TernaryExpression node)
    {
        // The ternary binds looser than every binary operator and is right-associative,
        // so only a ternary in condition position needs parentheses.
        if (node.Condition is TernaryExpression)
        {
            Append("(");
            Visit(node.Condition);
            Append(")");
        }
        else
        {
            Visit(node.Condition);
        }

        Append(" ? ");
        Visit(node.WhenTrue);
        Append(" : ");
        Visit(node.WhenFalse);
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
            Visit(expr);
            Append(")");
        }
        else
        {
            Visit(expr);
        }
    }

    private void VisitUnaryExpression(UnaryExpression node)
    {
        if (node.IsPrefix)
        {
            Append(GetUnaryOperatorText(node.Kind));
            Visit(node.Operand);
        }
        else
        {
            Visit(node.Operand);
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

    private void VisitParenthesizedExpression(ParenthesizedExpression node)
    {
        Append("(");
        Visit(node.Expression);
        Append(")");
    }

    private void VisitAssignmentStatement(AssignmentStatement node)
    {
        Visit(node.Target);
        Append(" ");
        Append(GetAssignmentOperatorText(node.Kind));
        Append(" ");
        Visit(node.Value);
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

    private void VisitMemberAccessExpression(MemberAccessExpression node)
    {
        Visit(node.Target);
        Append(node.IsSafeNavigation ? "?." : ".");
        Append(node.Name);
        Visit(node.TypeArguments);
    }

    private void VisitImplicitMemberExpression(ImplicitMemberExpression node)
    {
        Append(".");
        Append(node.Name);
        Visit(node.TypeArguments);
    }

    private void VisitCallExpression(CallExpression node)
    {
        Visit(node.Callee);
        Append("(");
        PrintSeparatedList(node.Arguments, ", ");
        Append(")");
        if (node.TrailingLambda is not null)
        {
            Append(" ");
            Visit(node.TrailingLambda);
        }
    }

    private void VisitArgument(Argument node)
    {
        if (node.Name.HasValue)
        {
            Append(node.Name.Value.Value?.ToString() ?? "");
            Append(": ");
        }
        if (node.Ampersand.HasValue)
            Append("&");
        Visit(node.Expression);
    }

    private void VisitIndexExpression(IndexExpression node)
    {
        Visit(node.Target);
        if (node.IsSafeNavigation)
            Append("?");
        Append("[");
        PrintSeparatedList(node.Arguments, ", ");
        Append("]");
    }

    private void VisitRangeExpression(RangeExpression node)
    {
        Visit(node.Start);
        Append(node.IsExclusive ? " ..< " : " ... ");
        Visit(node.End);
    }

    private void VisitAsExpression(AsExpression node)
    {
        Visit(node.Expression);
        Append(node.IsSafe ? " as? " : " as ");
        Visit(node.Type);
    }

    private void VisitIsExpression(IsExpression node)
    {
        Visit(node.Expression);
        Append(node.IsNegated ? " !is " : " is ");
        Visit(node.Type);
    }

    private void VisitInExpression(InExpression node)
    {
        Visit(node.Element);
        Append(node.IsNegated ? " !in " : " in ");
        Visit(node.Container);
    }

    private void VisitIfExpression(IfExpression node)
    {
        Append("if ");
        Visit(node.Condition);
        Append(" ");
        Visit(node.ThenBranch);
        if (node.ElseBranch is not null)
        {
            Append(" else ");
            Visit(node.ElseBranch);
        }
    }

    private void VisitWhenExpression(WhenExpression node)
    {
        Append("when");
        if (node.Subject is not null)
        {
            Append(" ");
            Visit(node.Subject);
        }
        Append(" { ");
        for (int i = 0; i < node.Entries.Length; i++)
        {
            if (i > 0) Append("; ");
            Visit(node.Entries[i]);
        }
        Append(" }");
    }

    private void VisitWhenEntry(WhenEntry node)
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
        Visit(node.Body);
    }

    private void VisitExpressionWhenCondition(ExpressionWhenCondition node)
    {
        Visit(node.Expression);
    }

    private void VisitInWhenCondition(InWhenCondition node)
    {
        Append(node.IsNegated ? "!in " : "in ");
        Visit(node.Range);
    }

    private void VisitIsWhenCondition(IsWhenCondition node)
    {
        Append(node.IsNegated ? "!is " : "is ");
        Visit(node.Type);
    }

    private void VisitTryExpression(TryExpression node)
    {
        Append("try ");
        Visit(node.Body);
        foreach (var catchClause in node.CatchClauses)
        {
            Append(" ");
            Visit(catchClause);
        }
        if (node.FinallyClause is not null)
        {
            Append(" ");
            Visit(node.FinallyClause);
        }
    }

    private void VisitCatchClause(CatchClause node)
    {
        Append("catch");
        if (node.Name.HasValue)
        {
            Append(" ");
            Append(node.Name.Value.Value?.ToString() ?? "");
            if (node.ExceptionType is not null)
            {
                Append(": ");
                Visit(node.ExceptionType);
            }
        }
        Append(" ");
        Visit(node.Body);
    }

    private void VisitFinallyClause(FinallyClause node)
    {
        Append("finally ");
        Visit(node.Body);
    }

    private void VisitLambdaExpression(LambdaExpression node)
    {
        Append("{ ");
        if (node.Parameters.Count > 0)
        {
            PrintSeparatedList(node.Parameters, ", ");
            Append(" -> ");
        }
        PrintSeparatedList(node.Statements, "; ");
        Append(" }");
    }

    private void VisitLambdaParameter(LambdaParameter node)
    {
        Append(node.Name.Value?.ToString() ?? "");
        if (node.Type is not null)
        {
            Append(": ");
            Visit(node.Type);
        }
    }

    private void VisitReturnExpression(ReturnExpression node)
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
            Visit(node.Value);
        }
    }

    private void VisitBreakExpression(BreakExpression node)
    {
        Append("break");
        if (node.Label.HasValue)
        {
            Append("@");
            Append(node.Label.Value.Value?.ToString() ?? "");
        }
    }

    private void VisitContinueExpression(ContinueExpression node)
    {
        Append("continue");
        if (node.Label.HasValue)
        {
            Append("@");
            Append(node.Label.Value.Value?.ToString() ?? "");
        }
    }

    private void VisitThrowExpression(ThrowExpression node)
    {
        Append("throw");
        if (node.Expression is not null)
        {
            Append(" ");
            Visit(node.Expression);
        }
    }

    private void VisitSelfExpression(SelfExpression node)
    {
        Append("self");
        if (node.Label.HasValue)
        {
            Append("@");
            Append(node.Label.Value.Value?.ToString() ?? "");
        }
    }

    private void VisitSuperExpression(SuperExpression node)
    {
        Append("super");
        if (node.BaseType is { } baseType)
        {
            Append("<");
            Visit(baseType);
            Append(">");
        }

        if (node.Label.HasValue)
        {
            Append("@");
            Append(node.Label.Value.Value?.ToString() ?? "");
        }
    }

    private void VisitObjectLiteralExpression(ObjectLiteralExpression node)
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
            Visit(node.Members[i]);
        }
        Append(" }");
    }

    private void VisitStackallocExpression(StackallocExpression node)
    {
        Append("stackalloc ");
        Visit(node.Type);
        Append("[");
        Visit(node.Size);
        Append("]");
    }

    private void VisitInterpolatedStringExpression(InterpolatedStringExpression node)
    {
        Append("\"");
        foreach (var part in node.Parts)
        {
            Visit(part);
        }
        Append("\"");
    }

    private void VisitInterpolatedStringText(InterpolatedStringText node)
    {
        Append(EscapeString(node.Text));
    }

    private void VisitInterpolatedStringInterpolation(InterpolatedStringInterpolation node)
    {
        if (node.Expression is IdentifierExpression ident)
        {
            Append("$");
            Append(ident.Name);
        }
        else
        {
            Append("${");
            Visit(node.Expression);
            Append("}");
        }
    }

    private void VisitKeyPathExpression(KeyPathExpression node)
    {
        Append("\\");
        if (node.Type is not null)
        {
            Visit(node.Type);
        }
        foreach (var component in node.Components)
        {
            Visit(component);
        }
    }

    private void VisitKeyPathComponent(KeyPathComponent node)
    {
        Append(".");
        Append(node.Member.Value?.ToString() ?? "");
    }

    // ========== Statements ==========

    private void VisitExpressionStatement(ExpressionStatement node)
    {
        Visit(node.Expression);
    }

    private void VisitLocalDeclarationStatement(LocalDeclarationStatement node)
    {
        PrintModifiers(node.Modifiers);
        Append(node.IsLet ? "let " : "var ");
        Append(node.Name.Value?.ToString() ?? "");
        if (node.Type is not null)
        {
            Append(": ");
            Visit(node.Type);
        }
        if (node.Initializer is not null)
        {
            Append(" = ");
            Visit(node.Initializer);
        }
        if (node.DelegateTarget is not null)
        {
            Append(" by ");
            Visit(node.DelegateTarget);
        }
        if (node.Accessors is not null)
        {
            Append(" ");
            Visit(node.Accessors);
        }
    }

    private void VisitDeclarationStatement(DeclarationStatement node)
    {
        Visit(node.Declaration);
    }

    private void VisitBlock(Block node)
    {
        if (node.Statements.IsEmpty)
        {
            Append("{ }");
            return;
        }

        Append("{ ");
        for (int i = 0; i < node.Statements.Length; i++)
        {
            if (i > 0) Append("; ");
            Visit(node.Statements[i]);
        }
        Append(" }");
    }

    private void VisitForStatement(ForStatement node)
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
            Visit(node.VariableType);
        }
        Append(" in ");
        Visit(node.Iterable);
        Append(" ");
        Visit(node.Body);
    }

    private void VisitWhileStatement(WhileStatement node)
    {
        if (node.Label.HasValue)
        {
            Append(node.Label.Value.Value?.ToString() ?? "");
            Append("@ ");
        }
        Append("while ");
        Visit(node.Condition);
        Append(" ");
        Visit(node.Body);
    }

    private void VisitDoWhileStatement(DoWhileStatement node)
    {
        if (node.Label.HasValue)
        {
            Append(node.Label.Value.Value?.ToString() ?? "");
            Append("@ ");
        }
        Append("do ");
        Visit(node.Body);
        Append(" while ");
        Visit(node.Condition);
    }

    // ========== Declarations ==========

    private void VisitFunctionDeclaration(FunctionDeclaration node)
    {
        PrintModifiers(node.Modifiers);
        Append("func ");
        Visit(node.ExplicitInterface);
        Append(node.Name.Value?.ToString() ?? "");
        if (node.TypeParameters is not null)
        {
            Visit(node.TypeParameters);
        }
        Append("(");
        PrintSeparatedList(node.Parameters, ", ");
        Append(")");
        if (node.ReturnType is not null)
        {
            Append(": ");
            Visit(node.ReturnType);
        }
        foreach (var constraint in node.Constraints)
        {
            Append(" ");
            Visit(constraint);
        }
        if (node.Body is not null)
        {
            Append(" ");
            Visit(node.Body);
        }
    }

    private void VisitBlockFunctionBody(BlockFunctionBody node)
    {
        Visit(node.Block);
    }

    private void VisitExpressionFunctionBody(ExpressionFunctionBody node)
    {
        Append("= ");
        Visit(node.Expression);
    }

    private void VisitPropertyDeclaration(PropertyDeclaration node)
    {
        PrintModifiers(node.Modifiers);
        Append(node.IsLet ? "let " : "var ");
        Visit(node.ExplicitInterface);
        Append(node.Name.Value?.ToString() ?? "");
        if (node.Type is not null)
        {
            Append(": ");
            Visit(node.Type);
        }
        if (node.Initializer is not null)
        {
            Append(" = ");
            Visit(node.Initializer);
        }
        if (node.DelegateTarget is not null)
        {
            Append(" by ");
            Visit(node.DelegateTarget);
        }
        if (node.Accessors is not null)
        {
            Append(" ");
            Visit(node.Accessors);
        }
    }

    private void VisitExplicitInterface(ExplicitInterface node)
    {
        Visit(node.Type);
        Append(".");
    }

    private void VisitPropertyAccessors(PropertyAccessors node)
    {
        if (node.OpenBrace is not null) Append("{ ");
        for (var i = 0; i < node.Accessors.Length; i++)
        {
            if (i > 0) Append(" ");
            Visit(node.Accessors[i]);
        }
        if (node.CloseBrace is not null) Append(" }");
    }

    private void VisitPropertyAccessor(PropertyAccessor node)
    {
        PrintModifiers(node.Modifiers);
        Append(node.IsGetter ? "get" : "set");
        if (node.OpenParen is not null)
        {
            Append("(");
            Visit(node.Parameter);
            Append(")");
        }
        if (node.Body is not null)
        {
            Append(" ");
            Visit(node.Body);
        }
    }

    private void VisitSetterParameter(SetterParameter node)
    {
        Append(node.Name.Value?.ToString() ?? "");
        if (node.Type is not null)
        {
            Append(": ");
            Visit(node.Type);
        }
    }

    private void VisitClassDeclaration(ClassDeclaration node)
    {
        PrintModifiers(node.Modifiers);
        Append("class ");
        Append(node.Name.Value?.ToString() ?? "");
        if (node.TypeParameters is not null)
        {
            Visit(node.TypeParameters);
        }
        if (node.PrimaryConstructor is not null)
        {
            Visit(node.PrimaryConstructor);
        }
        if (node.DelegationSpecifiers.Count > 0)
        {
            Append(": ");
            PrintSeparatedList(node.DelegationSpecifiers, ", ");
        }
        foreach (var constraint in node.Constraints)
        {
            Append(" ");
            Visit(constraint);
        }
        if (node.OpenBrace.HasValue)
        {
            Append(" { ");
            for (int i = 0; i < node.Members.Length; i++)
            {
                if (i > 0) Append("; ");
                Visit(node.Members[i]);
            }
            Append(" }");
        }
    }

    private void VisitStructDeclaration(StructDeclaration node)
    {
        PrintModifiers(node.Modifiers);
        Append("struct ");
        Append(node.Name.Value?.ToString() ?? "");
        if (node.TypeParameters is not null)
        {
            Visit(node.TypeParameters);
        }
        if (node.PrimaryConstructor is not null)
        {
            Visit(node.PrimaryConstructor);
        }
        if (node.DelegationSpecifiers.Count > 0)
        {
            Append(": ");
            PrintSeparatedList(node.DelegationSpecifiers, ", ");
        }
        foreach (var constraint in node.Constraints)
        {
            Append(" ");
            Visit(constraint);
        }
        if (node.OpenBrace.HasValue)
        {
            Append(" { ");
            for (int i = 0; i < node.Members.Length; i++)
            {
                if (i > 0) Append("; ");
                Visit(node.Members[i]);
            }
            Append(" }");
        }
    }

    private void VisitInterfaceDeclaration(InterfaceDeclaration node)
    {
        PrintModifiers(node.Modifiers);
        Append("interface ");
        Append(node.Name.Value?.ToString() ?? "");
        if (node.TypeParameters is not null)
        {
            Visit(node.TypeParameters);
        }
        if (node.PrimaryConstructor is not null)
        {
            Visit(node.PrimaryConstructor);
        }
        if (node.DelegationSpecifiers.Count > 0)
        {
            Append(": ");
            PrintSeparatedList(node.DelegationSpecifiers, ", ");
        }
        foreach (var constraint in node.Constraints)
        {
            Append(" ");
            Visit(constraint);
        }
        if (node.OpenBrace.HasValue)
        {
            Append(" { ");
            for (int i = 0; i < node.Members.Length; i++)
            {
                if (i > 0) Append("; ");
                Visit(node.Members[i]);
            }
            Append(" }");
        }
    }

    private void VisitObjectDeclaration(ObjectDeclaration node)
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
                Visit(node.Members[i]);
            }
            Append(" }");
        }
    }

    private void VisitExtensionDeclaration(ExtensionDeclaration node)
    {
        PrintModifiers(node.Modifiers);
        Append("extension ");
        Visit(node.ExtendedType);
        if (node.Conformances.Count > 0)
        {
            Append(": ");
            PrintSeparatedList(node.Conformances, ", ");
        }
        foreach (var constraint in node.Constraints)
        {
            Append(" ");
            Visit(constraint);
        }
        Append(" { ");
        for (int i = 0; i < node.Members.Length; i++)
        {
            if (i > 0) Append("; ");
            Visit(node.Members[i]);
        }
        Append(" }");
    }

    private void VisitEnumDeclaration(EnumDeclaration node)
    {
        PrintModifiers(node.Modifiers);
        Append("enum ");
        Append(node.Name.Value?.ToString() ?? "");
        if (node.UnderlyingType is not null)
        {
            Append(": ");
            Visit(node.UnderlyingType);
        }
        Append(" { ");
        PrintSeparatedList(node.Members, ", ");
        Append(" }");
    }

    private void VisitEnumMember(EnumMember node)
    {
        Append(node.Name.Value?.ToString() ?? "");
        if (node.Value is not null)
        {
            Append(" = ");
            Visit(node.Value);
        }
    }

    private void VisitInitializerBlock(InitializerBlock node)
    {
        PrintModifiers(node.Modifiers);
        Append("init ");
        Visit(node.Body);
    }

    private void VisitConstructorDeclaration(ConstructorDeclaration node)
    {
        PrintModifiers(node.Modifiers);
        Append("init(");
        PrintSeparatedList(node.Parameters, ", ");
        Append(")");
        if (node.Call is not null)
        {
            Append(" : ");
            Visit(node.Call);
        }

        Append(" ");
        Visit(node.Body);
    }

    private void VisitSubscriptDeclaration(SubscriptDeclaration node)
    {
        PrintModifiers(node.Modifiers);
        Append("subscript(");
        PrintSeparatedList(node.Parameters, ", ");
        Append("): ");
        Visit(node.ReturnType);
        if (node.Accessors is not null)
        {
            Append(" ");
            Visit(node.Accessors);
        }
    }

    // ========== Types ==========

    private void VisitSimpleTypeSyntax(SimpleTypeSyntax node)
    {
        Append(node.Name.Value?.ToString() ?? "");
        if (node.TypeArguments is not null)
        {
            Visit(node.TypeArguments);
        }
    }

    private void VisitQualifiedTypeSyntax(QualifiedTypeSyntax node)
    {
        Visit(node.Left);
        Append(".");
        Visit(node.Right);
    }

    private void VisitNullableTypeSyntax(NullableTypeSyntax node)
    {
        Visit(node.ElementType);
        Append("?");
    }

    private void VisitFunctionTypeSyntax(FunctionTypeSyntax node)
    {
        if (node.ReceiverType is not null)
        {
            Visit(node.ReceiverType);
            Append(".");
        }
        Append("(");
        PrintSeparatedList(node.ParameterTypes, ", ");
        Append(") -> ");
        Visit(node.ReturnType);
    }

    private void VisitParenthesizedTypeSyntax(ParenthesizedTypeSyntax node)
    {
        Append("(");
        Visit(node.InnerType);
        Append(")");
    }

    // ========== Other ==========

    private void VisitCompilationUnit(CompilationUnit node)
    {
        if (node.NamespaceDirective is not null)
        {
            Visit(node.NamespaceDirective);
            AppendLine();
        }
        foreach (var import in node.Imports)
        {
            Visit(import);
            AppendLine();
        }
        for (int i = 0; i < node.Declarations.Length; i++)
        {
            if (i > 0 || node.Imports.Length > 0 || node.NamespaceDirective is not null) AppendLine();
            Visit(node.Declarations[i]);
        }
    }

    private void VisitNamespaceDirective(NamespaceDirective node)
    {
        Append("namespace ");
        Visit(node.Name);
    }

    private void VisitImportDirective(ImportDirective node)
    {
        Append("import ");
        Visit(node.Name);
        if (node.Alias is { } alias)
            Append($" as {alias.Value}");
    }

    private void VisitQualifiedName(QualifiedName node)
    {
        for (int i = 0; i < node.Parts.Length; i++)
        {
            if (i > 0) Append(".");
            Append(node.Parts[i].Value?.ToString() ?? "");
        }
    }

    private void VisitParameter(Parameter node)
    {
        PrintModifier(node.VarargModifier);
        Append(node.Name.Value?.ToString() ?? "");
        Append(": ");
        PrintModifier(node.RefModifier);
        Visit(node.Type);
        if (node.DefaultValue is not null)
        {
            Append(" = ");
            Visit(node.DefaultValue);
        }
    }

    private void VisitTypeParameter(TypeParameter node)
    {
        if (node.IsContravariant) Append("in ");
        if (node.IsCovariant) Append("out ");
        Append(node.Name.Value?.ToString() ?? "");
    }

    private void VisitTypeParameterList(TypeParameterList node)
    {
        Append("<");
        PrintSeparatedList(node.Parameters, ", ");
        Append(">");
    }

    private void VisitTypeArgumentList(TypeArgumentList node)
    {
        Append("<");
        PrintSeparatedList(node.Arguments, ", ");
        Append(">");
    }

    private void VisitTypeConstraintClause(TypeConstraintClause node)
    {
        Append("where ");
        PrintSeparatedList(node.Constraints, ", ");
    }

    private void VisitTypeConstraint(TypeConstraint node)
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
                Visit(node.TypeBounds[i]);
            }
        }
    }

    private void VisitModifier(Modifier node)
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

    private void VisitPrimaryConstructor(PrimaryConstructor node)
    {
        Append("(");
        PrintSeparatedList(node.Parameters, ", ");
        Append(")");
    }

    private void VisitPrimaryConstructorParameter(PrimaryConstructorParameter node)
    {
        PrintModifiers(node.Modifiers);
        PrintModifier(node.VarargModifier);
        if (node.LetOrVar.HasValue)
        {
            Append(node.IsLet ? "let " : "var ");
        }
        Visit(node.ExplicitInterface);
        Append(node.Name.Value?.ToString() ?? "");
        Append(": ");
        Visit(node.Type);
        if (node.DefaultValue is not null)
        {
            Append(" = ");
            Visit(node.DefaultValue);
        }
    }

    private void VisitConstructorCall(ConstructorCall node)
    {
        Append(node.IsDelegation ? "self(" : "super(");
        PrintSeparatedList(node.Arguments, ", ");
        Append(")");
    }

    private void VisitConstructorDelegation(ConstructorDelegation node)
    {
        Visit(node.Type);
        Append("(");
        PrintSeparatedList(node.Arguments, ", ");
        Append(")");
    }

    private void VisitInterfaceDelegation(InterfaceDelegation node)
    {
        Visit(node.Type);
        if (node.DelegateTarget is not null)
        {
            Append(" by ");
            Visit(node.DelegateTarget);
        }
    }

    private void VisitErrorNode(ErrorNode node)
    {
        Append("/* error */");
    }

    private void VisitErrorExpression(ErrorExpression node)
    {
        Append("/* error */");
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

        Visit(modifier);
        Append(" ");
    }

    private void PrintSeparatedList<T>(SeparatedList<T> list, string separator) where T : SyntaxNode
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (i > 0) Append(separator);
            Visit(list[i]);
        }
    }

    private void PrintSeparatedList<T>(IEnumerable<T> list, string separator) where T : SyntaxNode
    {
        bool first = true;
        foreach (var item in list)
        {
            if (!first) Append(separator);
            first = false;
            Visit(item);
        }
    }
}

namespace Silk.Compiler.Binding;

/// <summary>
/// Abstract visitor for bound tree nodes.
/// </summary>
public abstract class BoundNodeVisitor
{
    public virtual void Visit(BoundNode node)
    {
        switch (node)
        {
            case BoundLiteralExpression n:
                VisitBoundLiteralExpression(n);
                break;
            case BoundVariableExpression n:
                VisitBoundVariableExpression(n);
                break;
            case BoundParameterExpression n:
                VisitBoundParameterExpression(n);
                break;
            case BoundCallExpression n:
                VisitBoundCallExpression(n);
                break;
            case BoundAssignmentExpression n:
                VisitBoundAssignmentExpression(n);
                break;
            case BoundErrorExpression n:
                VisitBoundErrorExpression(n);
                break;
            case BoundExpressionStatement n:
                VisitBoundExpressionStatement(n);
                break;
            case BoundVariableDeclaration n:
                VisitBoundVariableDeclaration(n);
                break;
            case BoundBlockStatement n:
                VisitBoundBlockStatement(n);
                break;
            case BoundReturnStatement n:
                VisitBoundReturnStatement(n);
                break;
            default:
                throw new ArgumentException($"Unknown bound node type: {node.GetType().Name}");
        }
    }

    protected virtual void VisitBoundLiteralExpression(BoundLiteralExpression node) { }
    protected virtual void VisitBoundVariableExpression(BoundVariableExpression node) { }
    protected virtual void VisitBoundParameterExpression(BoundParameterExpression node) { }
    protected virtual void VisitBoundCallExpression(BoundCallExpression node) { }
    protected virtual void VisitBoundAssignmentExpression(BoundAssignmentExpression node) { }
    protected virtual void VisitBoundErrorExpression(BoundErrorExpression node) { }
    protected virtual void VisitBoundExpressionStatement(BoundExpressionStatement node) { }
    protected virtual void VisitBoundVariableDeclaration(BoundVariableDeclaration node) { }
    protected virtual void VisitBoundBlockStatement(BoundBlockStatement node) { }
    protected virtual void VisitBoundReturnStatement(BoundReturnStatement node) { }
}

/// <summary>
/// Abstract visitor for bound tree nodes that returns a value.
/// </summary>
public abstract class BoundNodeVisitor<T>
{
    public virtual T Visit(BoundNode node)
    {
        return node switch
        {
            BoundLiteralExpression n => VisitBoundLiteralExpression(n),
            BoundVariableExpression n => VisitBoundVariableExpression(n),
            BoundParameterExpression n => VisitBoundParameterExpression(n),
            BoundCallExpression n => VisitBoundCallExpression(n),
            BoundAssignmentExpression n => VisitBoundAssignmentExpression(n),
            BoundErrorExpression n => VisitBoundErrorExpression(n),
            BoundExpressionStatement n => VisitBoundExpressionStatement(n),
            BoundVariableDeclaration n => VisitBoundVariableDeclaration(n),
            BoundBlockStatement n => VisitBoundBlockStatement(n),
            BoundReturnStatement n => VisitBoundReturnStatement(n),
            _ => throw new ArgumentException($"Unknown bound node type: {node.GetType().Name}")
        };
    }

    protected abstract T VisitBoundLiteralExpression(BoundLiteralExpression node);
    protected abstract T VisitBoundVariableExpression(BoundVariableExpression node);
    protected abstract T VisitBoundParameterExpression(BoundParameterExpression node);
    protected abstract T VisitBoundCallExpression(BoundCallExpression node);
    protected abstract T VisitBoundAssignmentExpression(BoundAssignmentExpression node);
    protected abstract T VisitBoundErrorExpression(BoundErrorExpression node);
    protected abstract T VisitBoundExpressionStatement(BoundExpressionStatement node);
    protected abstract T VisitBoundVariableDeclaration(BoundVariableDeclaration node);
    protected abstract T VisitBoundBlockStatement(BoundBlockStatement node);
    protected abstract T VisitBoundReturnStatement(BoundReturnStatement node);
}

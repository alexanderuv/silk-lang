using System.Diagnostics;
using System.Reflection;
using Silk.Compiler.Binding;
using Silk.Compiler.Emit;
using Silk.Compiler.Tests.Helpers;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Lowering;

/// <summary>
/// <see cref="LoweredTreeVisitor{TResult}"/> admits only the lowered node set and errors,
/// and the emitter handles nothing else.
/// </summary>
public sealed class LoweredTreeVisitorTests
{
    [Fact]
    public void Visitor_HasAMethodForEachLoweredNodeTypeAndNoOther()
    {
        var lowered = typeof(BoundNode).Assembly.GetTypes()
            .Where(type => type.IsSubclassOf(typeof(BoundNode)) && !type.IsAbstract && type.IsAssignableTo(typeof(ILoweredNode)));

        Assert.True(LoweredTree.LoweredNodeTypes.SetEquals(lowered),
            $"Lowered node types: {string.Join(", ", lowered.Select(type => type.Name).Order())}");
    }

    [Theory]
    [InlineData(typeof(BoundWhenExpression))]
    [InlineData(typeof(BoundWhenEntry))]
    [InlineData(typeof(BoundForRangeStatement))]
    [InlineData(typeof(BoundRangeTestExpression))]
    [InlineData(typeof(BoundStringTemplateExpression))]
    public void Visitor_HasNoMethodForAKindThatIsNotEmitted(Type nodeType)
    {
        Assert.DoesNotContain(nodeType, LoweredTree.LoweredNodeTypes);
        Assert.False(nodeType.IsAssignableTo(typeof(ILoweredNode)));
    }

    [Fact]
    public void MethodBodyEmitter_HasNoMethodThatTakesAHighLevelNode()
    {
        var parameterTypes = typeof(MethodBodyEmitter)
            .GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            .SelectMany(method => method.GetParameters())
            .Select(parameter => parameter.ParameterType)
            .Where(type => type.IsSubclassOf(typeof(BoundNode)) && !type.IsAbstract)
            .Distinct()
            .ToList();

        Assert.NotEmpty(parameterTypes);
        Assert.All(parameterTypes, type => Assert.Contains(type, LoweredTree.LoweredNodeTypes));
    }

    [Fact]
    public void Visit_OfANodeTheLowererRewrites_Throws()
    {
        var body = MainOf(AssertNoDiagnostics("""
            func Main() {
                for i in 1...3 { }
            }
            """)).Body;

        var exception = Assert.Throws<UnreachableException>(() => new NodeCounter().Visit(body));
        Assert.Equal($"'{nameof(BoundForRangeStatement)}' is not expected after lowering.", exception.Message);
    }

    [Fact]
    public void Visit_OfANodeTheLowererRewrites_WithAVisitorThatReturnsNothing_Throws()
    {
        var body = MainOf(AssertNoDiagnostics("""
            func Main() {
                for i in 1...3 { }
            }
            """)).Body;

        var exception = Assert.Throws<UnreachableException>(() => new StatementWalker().Visit(body));
        Assert.Equal($"'{nameof(BoundForRangeStatement)}' is not expected after lowering.", exception.Message);
    }

    /// <summary>
    /// Counts the nodes of a lowered tree.
    /// </summary>
    private sealed class NodeCounter : LoweredTreeVisitor<int>
    {
        private int VisitAll(IEnumerable<BoundNode?> nodes) => 1 + nodes.Sum(node => node is null ? 0 : Visit(node));

        protected internal override int VisitBlockStatement(BoundBlockStatement node) => VisitAll(node.Statements);

        protected internal override int VisitExpressionStatement(BoundExpressionStatement node) => VisitAll([node.Expression]);

        protected internal override int VisitVariableDeclaration(BoundVariableDeclaration node) => VisitAll([node.Initializer]);

        protected internal override int VisitAssignmentStatement(BoundAssignmentStatement node) => VisitAll([node.Value]);

        protected internal override int VisitWhileStatement(BoundWhileStatement node) => VisitAll([node.Condition, node.Body]);

        protected internal override int VisitDoWhileStatement(BoundDoWhileStatement node) => VisitAll([node.Body, node.Condition]);

        protected internal override int VisitUnreachableStatement(BoundUnreachableStatement node) => 1;

        protected internal override int VisitLiteralExpression(BoundLiteralExpression node) => 1;

        protected internal override int VisitVariableExpression(BoundVariableExpression node) => 1;

        protected internal override int VisitParameterExpression(BoundParameterExpression node) => 1;

        protected internal override int VisitCallExpression(BoundCallExpression node) => VisitAll(node.Arguments);

        protected internal override int VisitUnaryExpression(BoundUnaryExpression node) => VisitAll([node.Operand]);

        protected internal override int VisitBinaryExpression(BoundBinaryExpression node) => VisitAll([node.Left, node.Right]);

        protected internal override int VisitIncrementExpression(BoundIncrementExpression node) => 1;

        protected internal override int VisitConversionExpression(BoundConversionExpression node) => VisitAll([node.Operand]);

        protected internal override int VisitConcatenationExpression(BoundConcatenationExpression node) => VisitAll(node.Operands);

        protected internal override int VisitConvertToStringExpression(BoundConvertToStringExpression node) => VisitAll([node.Operand]);

        protected internal override int VisitIfExpression(BoundIfExpression node) => VisitAll([node.Condition, node.Then, node.Else]);

        protected internal override int VisitBlockExpression(BoundBlockExpression node) => VisitAll([.. node.Statements, node.Value]);

        protected internal override int VisitReturnExpression(BoundReturnExpression node) => VisitAll([node.Value]);

        protected internal override int VisitBreakExpression(BoundBreakExpression node) => 1;

        protected internal override int VisitContinueExpression(BoundContinueExpression node) => 1;

        protected internal override int VisitErrorExpression(BoundErrorExpression node) => 1;
    }

    /// <summary>
    /// Visits the statements of blocks and nothing else.
    /// </summary>
    private sealed class StatementWalker : LoweredTreeVisitor
    {
        protected internal override void VisitBlockStatement(BoundBlockStatement node)
        {
            foreach (var statement in node.Statements)
                Visit(statement);
        }

        protected internal override void VisitExpressionStatement(BoundExpressionStatement node) { }

        protected internal override void VisitVariableDeclaration(BoundVariableDeclaration node) { }

        protected internal override void VisitAssignmentStatement(BoundAssignmentStatement node) { }

        protected internal override void VisitWhileStatement(BoundWhileStatement node) { }

        protected internal override void VisitDoWhileStatement(BoundDoWhileStatement node) { }

        protected internal override void VisitUnreachableStatement(BoundUnreachableStatement node) { }

        protected internal override void VisitLiteralExpression(BoundLiteralExpression node) { }

        protected internal override void VisitVariableExpression(BoundVariableExpression node) { }

        protected internal override void VisitParameterExpression(BoundParameterExpression node) { }

        protected internal override void VisitCallExpression(BoundCallExpression node) { }

        protected internal override void VisitUnaryExpression(BoundUnaryExpression node) { }

        protected internal override void VisitBinaryExpression(BoundBinaryExpression node) { }

        protected internal override void VisitIncrementExpression(BoundIncrementExpression node) { }

        protected internal override void VisitConversionExpression(BoundConversionExpression node) { }

        protected internal override void VisitConcatenationExpression(BoundConcatenationExpression node) { }

        protected internal override void VisitConvertToStringExpression(BoundConvertToStringExpression node) { }

        protected internal override void VisitIfExpression(BoundIfExpression node) { }

        protected internal override void VisitBlockExpression(BoundBlockExpression node) { }

        protected internal override void VisitReturnExpression(BoundReturnExpression node) { }

        protected internal override void VisitBreakExpression(BoundBreakExpression node) { }

        protected internal override void VisitContinueExpression(BoundContinueExpression node) { }

        protected internal override void VisitErrorExpression(BoundErrorExpression node) { }
    }
}

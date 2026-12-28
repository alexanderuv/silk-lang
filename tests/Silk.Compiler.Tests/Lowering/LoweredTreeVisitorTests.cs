using System.Diagnostics;
using System.Reflection;
using Silk.Compiler.Binding;
using Silk.Compiler.Emit;
using Silk.Testing;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Lowering;

/// <summary>
/// <see cref="LoweredTreeVisitor"/> admits only the lowered node set and errors,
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
            """)).Block;

        var exception = Assert.Throws<UnreachableException>(() => new StatementWalker().Visit(body));
        Assert.Equal($"'{nameof(BoundForRangeStatement)}' is not expected after lowering.", exception.Message);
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

        protected internal override void VisitFieldAssignmentStatement(BoundFieldAssignmentStatement node) { }

        protected internal override void VisitSelfAssignmentStatement(BoundSelfAssignmentStatement node) { }

        protected internal override void VisitElementAssignmentStatement(BoundElementAssignmentStatement node) { }

        protected internal override void VisitWhileStatement(BoundWhileStatement node) { }

        protected internal override void VisitDoWhileStatement(BoundDoWhileStatement node) { }

        protected internal override void VisitUnreachableStatement(BoundUnreachableStatement node) { }

        protected internal override void VisitLiteralExpression(BoundLiteralExpression node) { }

        protected internal override void VisitTypedConstantExpression(BoundTypedConstantExpression node) { }

        protected internal override void VisitVariableExpression(BoundVariableExpression node) { }

        protected internal override void VisitParameterExpression(BoundParameterExpression node) { }

        protected internal override void VisitSelfExpression(BoundSelfExpression node) { }

        protected internal override void VisitCallExpression(BoundCallExpression node) { }

        protected internal override void VisitUnaryExpression(BoundUnaryExpression node) { }

        protected internal override void VisitBinaryExpression(BoundBinaryExpression node) { }

        protected internal override void VisitIncrementExpression(BoundIncrementExpression node) { }

        protected internal override void VisitFieldExpression(BoundFieldExpression node) { }

        protected internal override void VisitArrayCreationExpression(BoundArrayCreationExpression node) { }

        protected internal override void VisitElementExpression(BoundElementExpression node) { }

        protected internal override void VisitConversionExpression(BoundConversionExpression node) { }

        protected internal override void VisitConcatenationExpression(BoundConcatenationExpression node) { }

        protected internal override void VisitTypeTestExpression(BoundTypeTestExpression node) { }

        protected internal override void VisitCastExpression(BoundCastExpression node) { }

        protected internal override void VisitNotNullExpression(BoundNotNullExpression node) { }

        protected internal override void VisitCoalesceExpression(BoundCoalesceExpression node) { }

        protected internal override void VisitIfExpression(BoundIfExpression node) { }

        protected internal override void VisitBlockExpression(BoundBlockExpression node) { }

        protected internal override void VisitTryExpression(BoundTryExpression node) { }

        protected internal override void VisitCatchClause(BoundCatchClause node) { }

        protected internal override void VisitThrowExpression(BoundThrowExpression node) { }

        protected internal override void VisitReturnExpression(BoundReturnExpression node) { }

        protected internal override void VisitBreakExpression(BoundBreakExpression node) { }

        protected internal override void VisitContinueExpression(BoundContinueExpression node) { }

        protected internal override void VisitErrorExpression(BoundErrorExpression node) { }
    }
}

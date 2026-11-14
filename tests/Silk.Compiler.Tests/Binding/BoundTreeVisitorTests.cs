using System.Collections;
using System.Reflection;
using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// <see cref="BoundTreeWalker"/> and <see cref="BoundTreeRewriter"/> over bound programs.
/// </summary>
public class BoundTreeVisitorTests
{
    /// <summary>
    /// A program whose bound tree holds every concrete bound node type except
    /// <see cref="BoundErrorExpression"/>.
    /// </summary>
    private const string EveryNodeProgram = """
        func Twice(n: Int): Int {
            return -n * 2
        }
        func Main() {
            var x = 0
            let y: Long = x
            x = Twice(x)
            while x < 3 { x++ }
            do { x = x + 1 } while false
            for i in 1...3 {
                if i == 2 { continue }
                if i == 3 { break }
            }
            let label = when x {
                in 1...3 -> "small $x"
                else -> "other"
            }
            Print(label)
            Print(y)
        }
        """;

    [Fact]
    public void Walker_VisitsEveryNodeOfAProgram()
    {
        var program = AssertNoDiagnostics(EveryNodeProgram);

        foreach (var function in program.Functions)
        {
            var walker = new RecordingWalker();
            walker.Visit(function.Body);

            Assert.Equal(Descendants(function.Body), walker.Visited);
        }
    }

    [Fact]
    public void Walker_ReachesEveryNodeType()
    {
        var program = AssertNoDiagnostics(EveryNodeProgram);
        var walker = new RecordingWalker();
        foreach (var function in program.Functions)
            walker.Visit(function.Body);

        var expected = ConcreteNodeTypes().Where(t => t != typeof(BoundErrorExpression));
        Assert.Equal(
            expected.Select(t => t.Name).Order(),
            walker.Visited.Select(n => n.GetType().Name).Distinct().Order());
    }

    [Fact]
    public void Walker_VisitsErrorExpressions()
    {
        var (program, _) = Bind("""
            func Main() {
                let a = missing + 1
            }
            """);
        var walker = new RecordingWalker();
        walker.Visit(program.MainFunction!.Body);

        Assert.Contains(walker.Visited, n => n is BoundErrorExpression);
    }

    [Fact]
    public void Rewriter_ThatChangesNothing_ReturnsTheSameInstance()
    {
        var program = AssertNoDiagnostics(EveryNodeProgram);

        foreach (var function in program.Functions)
            Assert.Same(function.Body, new IdentityRewriter().Visit(function.Body));
    }

    [Fact]
    public void Rewriter_ThatReplacesOneLiteral_RebuildsOnlyThePathToIt()
    {
        var body = AssertNoDiagnostics("""
            func Main() {
                let a = 1
                let b = 2 + 3
                Print(a + b)
            }
            """).MainFunction!.Body;
        var first = Assert.IsType<BoundVariableDeclaration>(body.Statements[0]);
        var second = Assert.IsType<BoundVariableDeclaration>(body.Statements[1]);
        var sum = Assert.IsType<BoundBinaryExpression>(second.Initializer);
        var three = Assert.IsType<BoundLiteralExpression>(sum.Right);

        var rewriter = new LiteralReplacer(three);
        var rewritten = Assert.IsType<BoundBlockStatement>(rewriter.Visit(body));

        // The path from the root to the literal is rebuilt...
        Assert.NotSame(body, rewritten);
        var newSecond = Assert.IsType<BoundVariableDeclaration>(rewritten.Statements[1]);
        Assert.NotSame(second, newSecond);
        Assert.Same(second.Variable, newSecond.Variable);
        var newSum = Assert.IsType<BoundBinaryExpression>(newSecond.Initializer);
        Assert.NotSame(sum, newSum);
        Assert.Same(sum.Operator, newSum.Operator);
        Assert.Same(rewriter.Replacement, newSum.Right);

        // ...and everything off it is shared with the original tree.
        Assert.Same(first, rewritten.Statements[0]);
        Assert.Same(body.Statements[2], rewritten.Statements[2]);
        Assert.Same(sum.Left, newSum.Left);
        Assert.Equal(body.Statements.Count, rewritten.Statements.Count);
    }

    /// <summary>
    /// Every bound node under <paramref name="root"/>, root included, in pre-order,
    /// found by reflection over the nodes' properties rather than by a visitor.
    /// </summary>
    private static List<BoundNode> Descendants(BoundNode root)
    {
        var nodes = new List<BoundNode> { root };
        foreach (var property in root.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.Name == nameof(BoundNode.Syntax))
                continue;

            switch (property.GetValue(root))
            {
                case BoundNode child:
                    nodes.AddRange(Descendants(child));
                    break;
                case IEnumerable children and not string:
                    foreach (var child in children.OfType<BoundNode>())
                        nodes.AddRange(Descendants(child));
                    break;
            }
        }

        return nodes;
    }

    private static IEnumerable<Type> ConcreteNodeTypes()
        => typeof(BoundNode).Assembly.GetTypes()
            .Where(t => t.IsSubclassOf(typeof(BoundNode)) && !t.IsAbstract);

    /// <summary>
    /// Records every node it visits, in order.
    /// </summary>
    private sealed class RecordingWalker : BoundTreeWalker
    {
        public List<BoundNode> Visited { get; } = new();

        public override object? Visit(BoundNode node)
        {
            Visited.Add(node);
            return base.Visit(node);
        }
    }

    private sealed class IdentityRewriter : BoundTreeRewriter
    {
    }

    /// <summary>
    /// Replaces one literal, by identity, with a different literal.
    /// </summary>
    private sealed class LiteralReplacer : BoundTreeRewriter
    {
        private readonly BoundLiteralExpression _target;

        public LiteralReplacer(BoundLiteralExpression target)
        {
            _target = target;
            Replacement = new BoundLiteralExpression(target.Syntax, 30, TypeSymbol.Int);
        }

        public BoundLiteralExpression Replacement { get; }

        protected internal override BoundNode VisitLiteralExpression(BoundLiteralExpression node)
            => node == _target ? Replacement : base.VisitLiteralExpression(node);
    }
}

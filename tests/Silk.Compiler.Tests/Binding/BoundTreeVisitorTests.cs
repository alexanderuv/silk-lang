using System.Collections;
using System.Reflection;
using Silk.Compiler.Binding;
using Silk.Compiler.Lowering;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// <see cref="BoundTreeWalker"/> and <see cref="BoundTreeRewriter"/> over bound and lowered programs.
/// </summary>
public sealed class BoundTreeVisitorTests
{
    /// <summary>
    /// A program whose bound and lowered trees together hold every concrete bound node
    /// type except <see cref="BoundErrorExpression"/>. Only its lowered tree holds
    /// <see cref="BoundUnreachableStatement"/>, <see cref="BoundConcatenationExpression"/>,
    /// <see cref="BoundTypeTestExpression"/>, <see cref="BoundCoalesceExpression"/>, <see cref="BoundTypedConstantExpression"/> and
    /// <see cref="BoundArrayCreationExpression"/>,
    /// which only the lowerer makes here.
    /// </summary>
    private const string EveryNodeProgram = """
        struct Counter(let Count: Int) {
            func Next(step: Int): Int = Count + step
            mutating func Reset() { self = Counter(0) }
        }
        func Twice(n: Int): Int {
            return -(n * 2)
        }
        func Sign(n: Int): Int {
            if n < 0 { return -1 } else { return 1 }
        }
        func Pair(a: Int, b: Int): Int = a - b
        func Main() {
            var x = 0
            let y: Long = x + 1
            x = Twice(x + 1)
            while x < 3 { x++ }
            do { x = x + 1 } while false
            for i in 1...3 {
                if i == 2 { continue }
                if i == 3 { break }
            }
            try {
                throw System.FormatException()
            } catch error: System.Exception {
                Print(error.Message)
            } finally {
                Print("last")
            }
            let label = when x {
                in 1...3 -> "small $x"
                else -> "other"
            }
            Print(label)
            Print(label + "!")
            Print(y)
            Print(Pair(b: 1, a: x))
            Print("a".PadLeft(3))
            Print(5.CompareTo(x))
            var v = System.Numerics.Vector2(1f, 2f)
            v.X = v.Y + 1f
            Print("abc".Length)
            let text: String? = "abc"
            let padded = text?.PadLeft(5) ?? text!!
            Print(String.Empty)
            let parts = "a b".Split(' ')
            parts[x - x] = parts[0]
            let any: Any = 5
            Print(any)
            Print((any as Any?) as Int)
            var planes = Planes(System.Numerics.Plane(1f, 2f, 3f, 4f))
            let same = planes
            var turn = System.Numerics.Quaternion.Identity
            System.Numerics.Matrix4x4.Decompose(System.Numerics.Matrix4x4.Identity, &planes.First.Normal, &turn, &same.First.Normal)
        }
        class Planes(var First: System.Numerics.Plane)
        """;

    [Fact]
    public void Walker_VisitsEveryNodeOfAProgram()
    {
        foreach (var function in BoundAndLoweredFunctions())
        {
            var walker = new RecordingWalker();
            walker.Visit(function.Block);

            Assert.Equal(Descendants(function.Block), walker.Visited);
        }
    }

    [Fact]
    public void Walker_ReachesEveryNodeType()
    {
        var walker = new RecordingWalker();
        foreach (var function in BoundAndLoweredFunctions())
            walker.Visit(function.Block);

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
        walker.Visit(MainOf(program).Block);

        Assert.Contains(walker.Visited, n => n is BoundErrorExpression);
    }

    [Fact]
    public void Rewriter_ThatChangesNothing_ReturnsTheSameInstance()
    {
        foreach (var function in BoundAndLoweredFunctions())
            Assert.Same(function.Block, new IdentityRewriter().Visit(function.Block));
    }

    [Fact]
    public void Rewriter_ThatReplacesOneLiteral_RebuildsOnlyThePathToIt()
    {
        var body = MainOf(AssertNoDiagnostics("""
            func Main() {
                let a = 1
                let b = 2 + 3
                Print(a + b)
            }
            """)).Block;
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

    [Fact]
    public void Rewriter_ThatReplacesEveryLiteral_RebuildsEachNodeAboveOneWithAllItsFields()
    {
        foreach (var function in BoundAndLoweredFunctions())
        {
            var rewritten = new LiteralCopier().Visit(function.Block);
            AssertRebuiltAboveLiterals(function.Block, rewritten);
        }
    }

    /// <summary>
    /// Asserts that <paramref name="rewritten"/> is a copy of <paramref name="original"/>
    /// with every literal replaced: a node is a new instance exactly when a literal is
    /// at or below it, and every other property, syntax included, is unchanged.
    /// Returns whether a literal is at or below <paramref name="original"/>.
    /// </summary>
    private static bool AssertRebuiltAboveLiterals(BoundNode original, BoundNode rewritten)
    {
        Assert.Equal(original.GetType(), rewritten.GetType());
        var hasLiteral = original is BoundLiteralExpression;

        foreach (var property in PropertiesInDeclarationOrder(original))
        {
            var before = property.GetValue(original);
            var after = property.GetValue(rewritten);
            switch (before)
            {
                case BoundNode child:
                    hasLiteral |= AssertRebuiltAboveLiterals(child, Assert.IsAssignableFrom<BoundNode>(after));
                    break;
                case IEnumerable<BoundNode> children:
                    var newChildren = Assert.IsAssignableFrom<IEnumerable<BoundNode>>(after).ToList();
                    Assert.Equal(children.Count(), newChildren.Count);
                    foreach (var (child, newChild) in children.Zip(newChildren))
                        hasLiteral |= AssertRebuiltAboveLiterals(child, newChild);
                    break;
                default:
                    Assert.Equal(before, after);
                    break;
            }
        }

        if (hasLiteral)
            Assert.NotSame(original, rewritten);
        else
            Assert.Same(original, rewritten);
        return hasLiteral;
    }

    /// <summary>
    /// Every bound node under <paramref name="root"/>, root included, in pre-order,
    /// found by reflection over the nodes' properties rather than by a visitor.
    /// </summary>
    private static List<BoundNode> Descendants(BoundNode root)
    {
        List<BoundNode> nodes = [root];
        foreach (var property in PropertiesInDeclarationOrder(root))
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

    /// <summary>
    /// The public instance properties of <paramref name="node"/> in declaration order,
    /// which for every bound node lists its children in evaluation order.
    /// </summary>
    private static IEnumerable<PropertyInfo> PropertiesInDeclarationOrder(BoundNode node)
        => node.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance).OrderBy(p => p.MetadataToken);

    /// <summary>
    /// The functions of <see cref="EveryNodeProgram"/> as bound, then as lowered, so a
    /// test over them also covers the node types only the lowerer makes.
    /// </summary>
    private static IEnumerable<BoundFunction> BoundAndLoweredFunctions()
    {
        var program = AssertNoDiagnostics(EveryNodeProgram);
        return program.Functions.Concat(Lowerer.Lower(program, []).Functions);
    }

    private static IEnumerable<Type> ConcreteNodeTypes()
        => typeof(BoundNode).Assembly.GetTypes()
            .Where(t => t.IsSubclassOf(typeof(BoundNode)) && !t.IsAbstract);

    /// <summary>
    /// Records every node it visits, in order.
    /// </summary>
    private sealed class RecordingWalker : BoundTreeWalker
    {
        public List<BoundNode> Visited { get; } = [];

        protected internal override object? Visit(BoundNode node)
        {
            Visited.Add(node);
            return base.Visit(node);
        }
    }

    private sealed class IdentityRewriter : BoundTreeRewriter
    {
    }

    /// <summary>
    /// Replaces every literal with a new literal of the same value and type.
    /// </summary>
    private sealed class LiteralCopier : BoundTreeRewriter
    {
        protected internal override BoundNode VisitLiteralExpression(BoundLiteralExpression node)
            => new BoundLiteralExpression(node.Syntax, node.Value, node.AdaptsToTargetType);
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
            Replacement = new BoundLiteralExpression(target.Syntax, ConstantValue.Create(30));
        }

        public BoundLiteralExpression Replacement { get; }

        protected internal override BoundNode VisitLiteralExpression(BoundLiteralExpression node)
            => node == _target ? Replacement : base.VisitLiteralExpression(node);
    }
}

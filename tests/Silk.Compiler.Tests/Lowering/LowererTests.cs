using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lowering;
using Silk.Compiler.Symbols;
using Silk.Compiler.Tests.Helpers;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Lowering;

/// <summary>
/// <see cref="Lowerer"/> rewrites <c>when</c>, <c>for</c> over ranges, range tests,
/// string templates and function ends into basic nodes.
/// </summary>
public sealed class LowererTests
{
    [Theory]
    [InlineData("when { true -> Print(1) }")]
    [InlineData("let n = 2\nwhen n { 1, 2 -> Print(1); else -> Print(2) }")]
    [InlineData("let n = 2\nlet s = when n { in 1...3 -> \"a\"; !in 0..<9 -> \"b\"; else -> \"c\" }")]
    [InlineData("let b = true\nlet s = when b { true -> 1; false -> 2 }")]
    [InlineData("for i in 1...3 { for j in i..<3 { Print(j) } }")]
    [InlineData("let n = 2\nPrint(\"n = $n, ${n + 1}\")")]
    [InlineData("for i in 1...3 { Print(when i { in 1...2 -> \"low $i\"; else -> \"high\" }) }")]
    [InlineData("Print(Pair(second: 2, first: 1))")]
    public void LoweredTree_HasNoHighLevelNodes(string body)
    {
        var bound = AssertNoDiagnostics(InMain(body));
        Assert.NotEmpty(LoweredTree.HighLevelNodes(bound));

        LoweredTree.AssertLowered(Lowerer.Lower(bound));
    }

    [Fact]
    public void Defaults_AreLowered()
    {
        var bound = AssertNoDiagnostics("""
            func F(n: Int = when { true -> 1; else -> 2 }, s: String = "x${1 + 1}", b: Bool = when 3 { in 1...5 -> true; else -> false }): Int = n
            func Main() { }
            """);
        Assert.NotEmpty(LoweredTree.HighLevelNodes(bound));

        LoweredTree.AssertLowered(Lowerer.Lower(bound));
    }

    [Fact]
    public void LoweredTree_SharesNoNode()
    {
        var lowered = Lowerer.Lower(AssertNoDiagnostics(InMain("""
            for i in 1...3 { Print(when i { in 1...2 -> "low"; !in 0..<9 -> "far"; else -> "high" }) }
            for j in 1..<3 { }
            """)));

        var nodes = LoweredTree.Nodes(lowered);
        Assert.Equal(nodes.Count, nodes.Distinct(ReferenceEqualityComparer.Instance).Count());
    }

    [Fact]
    public void Lower_KeepsTheProgramsFunctionsAndMain()
    {
        var bound = AssertNoDiagnostics("""
            func F(n: Int): Int = n
            func Main() { Print(F(1)) }
            """);
        var lowered = Lowerer.Lower(bound);

        Assert.Equal(bound.Functions.Select(f => f.Symbol), lowered.Functions.Select(f => f.Symbol));
        Assert.Equal(bound.Functions.Select(f => f.Parameters), lowered.Functions.Select(f => f.Parameters));
        Assert.Same(lowered.Functions[1], lowered.MainFunction);
    }

    // ---- when ----

    [Fact]
    public void When_LowersToAnIfChain()
    {
        var body = LowerMain("""
            let x = 3
            when {
                x < 0 -> Print("negative")
                x == 0 -> Print("zero")
                else -> Print("positive")
            }
            """);
        var first = Assert.IsType<BoundIfExpression>(Assert.IsType<BoundExpressionStatement>(body[1]).Expression);
        var second = Assert.IsType<BoundIfExpression>(first.Else);
        Assert.IsType<BoundBlockExpression>(second.Else);
        Assert.Equal(TypeSymbol.Unit, first.Type);
    }

    [Fact]
    public void WhenWithoutEntries_LowersToAnEmptyBlock()
    {
        var body = LowerMain("when { }");
        var block = Assert.IsType<BoundBlockExpression>(Assert.IsType<BoundExpressionStatement>(body[0]).Expression);
        Assert.Empty(block.Statements);
        Assert.Null(block.Value);
    }

    [Fact]
    public void SeveralConditions_AreJoinedWithOrInOrder()
    {
        var body = LowerMain("""
            let x = 3
            when {
                x == 1, x == 2, x == 3 -> Print("small")
            }
            """);
        var ifExpression = Assert.IsType<BoundIfExpression>(Assert.IsType<BoundExpressionStatement>(body[1]).Expression);
        var outer = Assert.IsType<BoundBinaryExpression>(ifExpression.Condition);
        Assert.Equal(BoundBinaryOperatorKind.LogicalOr, outer.Operator.Kind);
        var inner = Assert.IsType<BoundBinaryExpression>(outer.Left);
        Assert.Equal(BoundBinaryOperatorKind.LogicalOr, inner.Operator.Kind);

        BoundExpression[] conditions = [inner.Left, inner.Right, outer.Right];
        var values = conditions
            .Select(c => Assert.IsType<BoundLiteralExpression>(Assert.IsType<BoundBinaryExpression>(c).Right).Value);
        Assert.Equal([1, 2, 3], values);
    }

    [Fact]
    public void WhenWithSubject_StoresTheSubjectOnceBeforeTheChain()
    {
        var block = Assert.IsType<BoundBlockExpression>(LowerLastInitializer("""
            let n = 2
            let v = when n {
                1 -> "one"
                else -> "other"
            }
            """));
        var subject = Assert.IsType<BoundVariableDeclaration>(Assert.Single(block.Statements));
        var chain = Assert.IsType<BoundIfExpression>(block.Value);
        var test = Assert.IsType<BoundBinaryExpression>(chain.Condition);

        Assert.Same(subject.Variable, Assert.IsType<BoundVariableExpression>(test.Left).Variable);
        Assert.Equal(TypeSymbol.String, chain.Type);
    }

    [Fact]
    public void ExhaustiveWhen_LastEntryBecomesTheElseWithoutItsTest()
    {
        var block = Assert.IsType<BoundBlockExpression>(LowerLastInitializer("""
            let flag = true
            let v = when flag { true -> "yes"; false -> "no" }
            """));
        var chain = Assert.IsType<BoundIfExpression>(block.Value);
        Assert.Equal("yes", Assert.IsType<BoundLiteralExpression>(chain.Then).Value);
        Assert.Equal("no", Assert.IsType<BoundLiteralExpression>(chain.Else).Value);
    }

    // ---- for over a range ----

    [Theory]
    [InlineData("...", BoundBinaryOperatorKind.LessThanOrEqual)]
    [InlineData("..<", BoundBinaryOperatorKind.LessThan)]
    public void ForRange_StoresTheBoundsAndRunsADoWhileIfTheRangeIsNotEmpty(string range, Enum entryTest)
    {
        var bound = AssertNoDiagnostics(InMain($"for i in 1{range}3 {{ Print(i) }}"));
        var loop = Assert.IsType<BoundForRangeStatement>(MainOf(bound).Body.Statements[0]);

        var block = Assert.IsType<BoundBlockStatement>(MainOf(Lowerer.Lower(bound)).Body.Statements[0]);
        var variable = Assert.IsType<BoundVariableDeclaration>(block.Statements[0]);
        var end = Assert.IsType<BoundVariableDeclaration>(block.Statements[1]);
        Assert.Same(loop.Variable, variable.Variable);
        Assert.Same(loop.Lower, variable.Initializer);
        Assert.Same(loop.Upper, end.Initializer);

        var run = Assert.IsType<BoundIfExpression>(Assert.IsType<BoundExpressionStatement>(block.Statements[2]).Expression);
        Assert.Equal(entryTest, Assert.IsType<BoundBinaryExpression>(run.Condition).Operator.Kind);
        Assert.Null(run.Else);
        var doWhile = Assert.IsType<BoundDoWhileStatement>(Assert.Single(Assert.IsType<BoundBlockExpression>(run.Then).Statements));
        Assert.Same(loop.Target, doWhile.Target);
        Assert.Same(loop.Body, doWhile.Body);
    }

    [Fact]
    public void InclusiveForRange_StepsOnlyWhileTheEndIsNotReached()
    {
        var doWhile = LoweredDoWhile("for i in 1...3 { }");

        // i != end && { ++i; true }
        var condition = Assert.IsType<BoundBinaryExpression>(doWhile.Condition);
        Assert.Equal(BoundBinaryOperatorKind.LogicalAnd, condition.Operator.Kind);
        Assert.Equal(BoundBinaryOperatorKind.NotEqual, Assert.IsType<BoundBinaryExpression>(condition.Left).Operator.Kind);
        var step = Assert.IsType<BoundBlockExpression>(condition.Right);
        AssertIncrement(Assert.Single(step.Statements));
        Assert.Equal(true, Assert.IsType<BoundLiteralExpression>(step.Value).Value);
    }

    [Fact]
    public void ExclusiveForRange_StepsThenTestsTheEnd()
    {
        var doWhile = LoweredDoWhile("for i in 1..<3 { }");

        // { ++i; i < end }
        var step = Assert.IsType<BoundBlockExpression>(doWhile.Condition);
        AssertIncrement(Assert.Single(step.Statements));
        Assert.Equal(BoundBinaryOperatorKind.LessThan, Assert.IsType<BoundBinaryExpression>(step.Value).Operator.Kind);
    }

    [Fact]
    public void NarrowForRange_ComparesAsInt()
    {
        var doWhile = LoweredDoWhile("let lo: Int8 = 1\nlet hi: Int8 = 3\nfor i in lo..<hi { }");
        var test = Assert.IsType<BoundBinaryExpression>(Assert.IsType<BoundBlockExpression>(doWhile.Condition).Value);
        Assert.Equal(TypeSymbol.Int, test.Operator.LeftType);
        Assert.Equal(TypeSymbol.Int8, Assert.IsType<BoundConversionExpression>(test.Left).Operand.Type);
    }

    // ---- range tests ----

    [Theory]
    [InlineData("in 1...5", BoundBinaryOperatorKind.LogicalAnd, BoundBinaryOperatorKind.GreaterThanOrEqual, BoundBinaryOperatorKind.LessThanOrEqual)]
    [InlineData("in 1..<5", BoundBinaryOperatorKind.LogicalAnd, BoundBinaryOperatorKind.GreaterThanOrEqual, BoundBinaryOperatorKind.LessThan)]
    [InlineData("!in 1...5", BoundBinaryOperatorKind.LogicalOr, BoundBinaryOperatorKind.LessThan, BoundBinaryOperatorKind.GreaterThan)]
    [InlineData("!in 1..<5", BoundBinaryOperatorKind.LogicalOr, BoundBinaryOperatorKind.LessThan, BoundBinaryOperatorKind.GreaterThanOrEqual)]
    public void RangeTest_StoresEachOperandOnceThenComparesThem(
        string condition, Enum join, Enum lowerTest, Enum upperTest)
    {
        var block = Assert.IsType<BoundBlockExpression>(LowerLastInitializer($"let n = 3\nlet b = when n {{ {condition} -> true; else -> false }}"));
        var chain = Assert.IsType<BoundIfExpression>(block.Value);
        var test = Assert.IsType<BoundBlockExpression>(chain.Condition);

        var stored = test.Statements.Select(s => Assert.IsType<BoundVariableDeclaration>(s).Variable).ToList();
        Assert.Equal(3, stored.Count);

        // value OP lower, value OP upper
        var comparison = Assert.IsType<BoundBinaryExpression>(test.Value);
        Assert.Equal(join, comparison.Operator.Kind);
        var lower = Assert.IsType<BoundBinaryExpression>(comparison.Left);
        var upper = Assert.IsType<BoundBinaryExpression>(comparison.Right);
        Assert.Equal(lowerTest, lower.Operator.Kind);
        Assert.Equal(upperTest, upper.Operator.Kind);
        Assert.Equal([stored[0], stored[1]], [VariableOf(lower.Left), VariableOf(lower.Right)]);
        Assert.Equal([stored[0], stored[2]], [VariableOf(upper.Left), VariableOf(upper.Right)]);
    }

    // ---- string templates ----

    [Fact]
    public void Template_LowersToConcatenationLeftToRight()
    {
        // ("n = " + n) + "!"
        var concatenation = Assert.IsType<BoundBinaryExpression>(LowerLastInitializer("let n = 2\nlet s = \"n = $n!\""));
        Assert.Equal(BoundBinaryOperatorKind.StringConcatenation, concatenation.Operator.Kind);
        Assert.Equal("!", Assert.IsType<BoundLiteralExpression>(concatenation.Right).Value);

        var first = Assert.IsType<BoundBinaryExpression>(concatenation.Left);
        Assert.Equal(BoundBinaryOperatorKind.StringConcatenation, first.Operator.Kind);
        Assert.Equal("n = ", Assert.IsType<BoundLiteralExpression>(first.Left).Value);
        Assert.IsType<BoundVariableExpression>(first.Right);
    }

    [Fact]
    public void Template_StartingWithANonString_AppendsItToTheEmptyString()
    {
        var concatenation = Assert.IsType<BoundBinaryExpression>(LowerLastInitializer("let n = 2\nlet s = \"$n\""));
        Assert.Equal(BoundBinaryOperatorKind.StringConcatenation, concatenation.Operator.Kind);
        Assert.Equal("", Assert.IsType<BoundLiteralExpression>(concatenation.Left).Value);
        Assert.IsType<BoundVariableExpression>(concatenation.Right);
    }

    [Fact]
    public void Template_OfOneString_IsThatString()
    {
        var variable = Assert.IsType<BoundVariableExpression>(LowerLastInitializer("let t = \"x\"\nlet s = \"$t\""));
        Assert.Equal("t", variable.Variable.Name);
    }

    // ---- function ends ----

    [Fact]
    public void UnitFunction_EndsInAnExplicitReturn()
    {
        var body = LowerMain("Print(1)");
        Assert.Equal(2, body.Count);
        var ret = Assert.IsType<BoundReturnExpression>(Assert.IsType<BoundExpressionStatement>(body[^1]).Expression);
        Assert.Null(ret.Value);
    }

    [Fact]
    public void EmptyUnitFunction_ReturnsAtOnce()
    {
        var body = MainOf(Lowerer.Lower(AssertNoDiagnostics("func Main() { }"))).Body.Statements;
        Assert.IsType<BoundReturnExpression>(Assert.IsType<BoundExpressionStatement>(Assert.Single(body)).Expression);
    }

    [Fact]
    public void FunctionEndingInAReturn_IsUnchanged()
    {
        var bound = AssertNoDiagnostics("""
            func F(): Int {
                return 1
            }
            func Main() { }
            """);
        Assert.Same(bound.Functions[0].Body, Lowerer.Lower(bound).Functions[0].Body);
    }

    [Fact]
    public void ValueFunctionWithAnUnreachableEnd_EndsInAnUnreachableStatement()
    {
        var lowered = Lowerer.Lower(AssertNoDiagnostics("""
            func Sign(n: Int): Int {
                if n < 0 { return -1 } else { return 1 }
            }
            func Main() { }
            """));
        var body = lowered.Functions[0].Body.Statements;
        Assert.Equal(2, body.Count);
        Assert.IsType<BoundUnreachableStatement>(body[1]);
    }

    // ---- reordered named arguments ----

    private const string Calls = """
        func Three(a: Int, b: Int, c: Int): Int = a + b + c
        func X(): Int = 1
        func Y(): Int = 2
        func Z(): Int = 3

        """;

    [Fact]
    public void ReorderedCall_SpillsTheArgumentsThatWouldRunTooLate_AndPassesTheRestInPlace()
    {
        // In parameter order Y() and Z() come first, so they can run there only if X()
        // has already run: X() goes to a temporary.
        var block = LowerReorderedCall("Three(c: X(), a: Y(), b: Z())");

        var spill = Assert.IsType<BoundVariableDeclaration>(Assert.Single(block.Statements));
        Assert.Equal("X", CalleeOf(spill.Initializer));
        Assert.Equal("Int", spill.Variable.Type.Name);
        var call = Assert.IsType<BoundCallExpression>(block.Value);
        Assert.True(call.IsInParameterOrder);
        Assert.Equal("Y", CalleeOf(call.Arguments[0]));
        Assert.Equal("Z", CalleeOf(call.Arguments[1]));
        Assert.Same(spill.Variable, VariableOf(call.Arguments[2]));
    }

    [Fact]
    public void ReorderedCall_SpillsEveryArgumentBeforeOneThatMustBeSpilled()
    {
        var block = LowerReorderedCall("Three(b: X(), c: Y(), a: Z())");

        Assert.Equal(["X", "Y"], block.Statements.Select(s => CalleeOf(Assert.IsType<BoundVariableDeclaration>(s).Initializer)));
        var call = Assert.IsType<BoundCallExpression>(block.Value);
        Assert.Equal("Z", CalleeOf(call.Arguments[0]));
        Assert.Same(((BoundVariableDeclaration)block.Statements[0]).Variable, VariableOf(call.Arguments[1]));
        Assert.Same(((BoundVariableDeclaration)block.Statements[1]).Variable, VariableOf(call.Arguments[2]));
    }

    [Fact]
    public void ReorderedCall_LeavesLiteralsInPlace()
    {
        var call = Assert.IsType<BoundCallExpression>(LowerCallStatement(Calls + """
            func Main() {
                Three(c: 3, b: 2, a: X())
            }
            """));

        Assert.True(call.IsInParameterOrder);
        Assert.Equal("X", CalleeOf(call.Arguments[0]));
        Assert.Equal(2, Assert.IsType<BoundLiteralExpression>(call.Arguments[1]).Value);
        Assert.Equal(3, Assert.IsType<BoundLiteralExpression>(call.Arguments[2]).Value);
    }

    [Fact]
    public void ReorderedCall_IgnoresALiteralBetweenArgumentsInParameterOrder()
    {
        var call = Assert.IsType<BoundCallExpression>(LowerCallStatement(Calls + """
            func Main() {
                Three(a: X(), c: 3, b: Y())
            }
            """));

        Assert.True(call.IsInParameterOrder);
        Assert.Equal("X", CalleeOf(call.Arguments[0]));
        Assert.Equal("Y", CalleeOf(call.Arguments[1]));
        Assert.Equal(3, Assert.IsType<BoundLiteralExpression>(call.Arguments[2]).Value);
    }

    [Fact]
    public void ReorderedCall_SpillsInto_ATemporaryOfTheParametersType()
    {
        var block = LowerReorderedCall("Three(b: X(), a: return 0, c: 1)", returns: "Int");

        var spill = Assert.IsType<BoundVariableDeclaration>(Assert.Single(block.Statements));
        Assert.Equal("Int", spill.Variable.Type.Name);
        var call = Assert.IsType<BoundCallExpression>(block.Value);
        Assert.IsType<BoundReturnExpression>(call.Arguments[0]);
    }

    [Fact]
    public void ReorderedCall_LowersItsArguments()
    {
        var block = LowerReorderedCall("Three(b: X(), a: when { true -> 1; else -> 2 }, c: 3)");

        Assert.IsType<BoundIfExpression>(Assert.IsType<BoundCallExpression>(block.Value).Arguments[0]);
    }

    // ---- named arguments that skip defaulted parameters ----

    private const string Defaulted = """
        func Four(a: Int, b: Int = 2, c: Int = 3, d: Int = 4): Int = a + b + c + d
        func X(): Int = 1
        func Y(): Int = 2
        func Z(): Int = 3

        """;

    [Fact]
    public void CallSkippingADefault_InParameterOrder_IsLeftAsItIs()
    {
        var call = Assert.IsType<BoundCallExpression>(LowerCallStatement(Defaulted + """
            func Main() {
                Four(X(), c: Y())
            }
            """));

        Assert.Equal([0, 2], call.ParameterForArgument);
        Assert.Equal(["X", "Y"], call.Arguments.Select(CalleeOf));
    }

    [Fact]
    public void ReorderedCallSkippingADefault_PassesItsArgumentsInParameterOrder_KeepingTheGaps()
    {
        var block = Assert.IsType<BoundBlockExpression>(LowerCallStatement(Defaulted + """
            func Main() {
                Four(d: X(), a: Y(), c: Z())
            }
            """));

        var spill = Assert.IsType<BoundVariableDeclaration>(Assert.Single(block.Statements));
        Assert.Equal("X", CalleeOf(spill.Initializer));
        var call = Assert.IsType<BoundCallExpression>(block.Value);
        Assert.True(call.IsInParameterOrder);
        Assert.Equal([0, 2, 3], call.ParameterForArgument);
        Assert.Equal("Y", CalleeOf(call.Arguments[0]));
        Assert.Equal("Z", CalleeOf(call.Arguments[1]));
        Assert.Same(spill.Variable, VariableOf(call.Arguments[2]));
    }

    [Fact]
    public void ReorderedCallSkippingADefault_SpillsAnArgumentThatReturns_IntoATemporaryOfTheParametersType()
    {
        var block = Assert.IsType<BoundBlockExpression>(LowerCallStatement(Defaulted + """
            func F(): Int {
                Four(c: return 0, a: X())
            }
            func Main() { }
            """, "F"));

        var spill = Assert.IsType<BoundVariableDeclaration>(Assert.Single(block.Statements));
        Assert.IsType<BoundReturnExpression>(spill.Initializer);
        Assert.Equal("Int", spill.Variable.Type.Name);
        var call = Assert.IsType<BoundCallExpression>(block.Value);
        Assert.Equal([0, 2], call.ParameterForArgument);
        Assert.Equal("X", CalleeOf(call.Arguments[0]));
        Assert.Same(spill.Variable, VariableOf(call.Arguments[1]));
    }

    [Fact]
    public void ReorderedCall_ThatEndsUpFillingTheLeadingParameters_NeedsNoMap()
    {
        var call = Assert.IsType<BoundCallExpression>(LowerCallStatement(Defaulted + """
            func Main() {
                Four(b: 5, a: X())
            }
            """));

        Assert.Null(call.ParameterForArgument);
        Assert.Equal("X", CalleeOf(call.Arguments[0]));
        Assert.Equal(5, Assert.IsType<BoundLiteralExpression>(call.Arguments[1]).Value);
    }

    /// <summary>
    /// Lowers a function whose only statement is <paramref name="call"/>, a call to
    /// <c>Three</c> with reordered arguments, and returns the block it becomes.
    /// </summary>
    private static BoundBlockExpression LowerReorderedCall(string call, string returns = "Unit")
    {
        var source = Calls + (returns == "Unit"
            ? $$"""
                func Main() {
                    {{call}}
                }
                """
            : $$"""
                func F(): {{returns}} {
                    {{call}}
                }
                func Main() { }
                """);
        return Assert.IsType<BoundBlockExpression>(LowerCallStatement(source, returns == "Unit" ? "Main" : "F"));
    }

    private static BoundExpression LowerCallStatement(string source, string function = "Main")
    {
        var lowered = Lowerer.Lower(AssertNoDiagnostics(source));
        var body = lowered.Functions.Single(f => f.Symbol.Name == function).Body;
        return Assert.IsType<BoundExpressionStatement>(body.Statements[0]).Expression;
    }

    private static string CalleeOf(BoundExpression? expression)
        => Assert.IsType<BoundCallExpression>(expression).Function.Name;

    private static string InMain(string body) => $$"""
        func Pair(first: Int, second: Int): Int = first + second
        func Main() {
        {{body}}
        }
        """;

    private static IReadOnlyList<BoundStatement> LowerMain(string body)
        => MainOf(Lowerer.Lower(AssertNoDiagnostics(InMain(body)))).Body.Statements;

    /// <summary>
    /// Lowers <paramref name="body"/> as Main's body and returns the initializer of the
    /// declaration before the final <c>return</c>.
    /// </summary>
    private static BoundExpression LowerLastInitializer(string body)
    {
        var declaration = Assert.IsType<BoundVariableDeclaration>(LowerMain(body)[^2]);
        Assert.NotNull(declaration.Initializer);
        return declaration.Initializer;
    }

    /// <summary>
    /// Lowers <paramref name="body"/>, whose last statement is a <c>for</c>, and returns
    /// the <c>do-while</c> it becomes.
    /// </summary>
    private static BoundDoWhileStatement LoweredDoWhile(string body)
    {
        var block = Assert.IsType<BoundBlockStatement>(LowerMain(body)[^2]);
        var run = Assert.IsType<BoundIfExpression>(Assert.IsType<BoundExpressionStatement>(block.Statements[2]).Expression);
        return Assert.IsType<BoundDoWhileStatement>(Assert.Single(Assert.IsType<BoundBlockExpression>(run.Then).Statements));
    }

    // ---- Programs with binding errors ----

    [Fact]
    public void ForOverAnErrorRange_StepsAndComparesWithErrors()
    {
        var (bound, diagnostics, _) = Analyze(InMain("""for i in "a"..."b" { }"""));
        Assert.Single(diagnostics);

        var block = Assert.IsType<BoundBlockStatement>(LoweredMainOf(bound)[^2]);
        var run = Assert.IsType<BoundIfExpression>(Assert.IsType<BoundExpressionStatement>(block.Statements[2]).Expression);
        Assert.IsType<BoundErrorExpression>(run.Condition);

        var loop = Assert.IsType<BoundDoWhileStatement>(Assert.Single(Assert.IsType<BoundBlockExpression>(run.Then).Statements));
        var next = Assert.IsType<BoundBinaryExpression>(loop.Condition);
        Assert.Equal(BoundBinaryOperatorKind.LogicalAnd, next.Operator.Kind);
        Assert.IsType<BoundErrorExpression>(next.Left);
        var step = Assert.IsType<BoundBlockExpression>(next.Right);
        Assert.IsType<BoundErrorExpression>(Assert.IsType<BoundExpressionStatement>(Assert.Single(step.Statements)).Expression);
    }

    [Fact]
    public void WhenEntryWithAnErrorCondition_KeepsItsAlternatives()
    {
        var (bound, diagnostics, _) = Analyze(InMain("""when 1 { "a", 2 -> Print(1) }"""));
        Assert.Single(diagnostics);

        var block = Assert.IsType<BoundBlockExpression>(Assert.IsType<BoundExpressionStatement>(LoweredMainOf(bound)[^2]).Expression);
        var entry = Assert.IsType<BoundIfExpression>(block.Value);
        var alternatives = Assert.IsType<BoundBinaryExpression>(entry.Condition);
        Assert.Equal(BoundBinaryOperatorKind.LogicalOr, alternatives.Operator.Kind);
        Assert.IsType<BoundErrorExpression>(alternatives.Left);
        Assert.IsType<BoundBinaryExpression>(alternatives.Right);
    }

    [Theory]
    [InlineData("c, (return)", false)]
    [InlineData("(return), c", true)]
    public void WhenEntryWithAConditionThatNeverCompletes_JoinsItsAlternativesAsBools(string conditions, bool returnsFirst)
    {
        var (bound, diagnostics, _) = Analyze(InMain($$"""
            let c = true
            when { {{conditions}} -> Print(1) }
            """));
        Assert.All(diagnostics, d => Assert.Equal(DiagnosticSeverity.Warning, d.Severity));

        var entry = Assert.IsType<BoundIfExpression>(Assert.IsType<BoundExpressionStatement>(LoweredMainOf(bound)[1]).Expression);
        var alternatives = Assert.IsType<BoundBinaryExpression>(entry.Condition);
        Assert.Equal(BoundBinaryOperatorKind.LogicalOr, alternatives.Operator.Kind);
        Assert.Equal(TypeSymbol.Bool, alternatives.Operator.LeftType);
        Assert.Equal(TypeSymbol.Bool, alternatives.Operator.RightType);
        Assert.IsType<BoundReturnExpression>(returnsFirst ? alternatives.Left : alternatives.Right);
    }

    private static IReadOnlyList<BoundStatement> LoweredMainOf(BoundProgram bound)
        => MainOf(Lowerer.Lower(bound)).Body.Statements;

    private static VariableSymbol VariableOf(BoundExpression expression)
        => Assert.IsType<BoundVariableExpression>(expression).Variable;

    private static void AssertIncrement(BoundStatement statement)
    {
        var increment = Assert.IsType<BoundIncrementExpression>(Assert.IsType<BoundExpressionStatement>(statement).Expression);
        Assert.True(increment.IsPrefix);
        Assert.Equal(BoundUnaryOperatorKind.Increment, increment.Operator.Kind);
    }
}

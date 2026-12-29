using System.Reflection.Metadata.Ecma335;
using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lowering;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Testing;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Lowering;

/// <summary>
/// <see cref="Lowerer"/> rewrites <c>when</c>, <c>for</c> over ranges, range tests,
/// string templates and concatenations, the text of printed values, calls with named
/// arguments out of parameter order, values passed as read-only references, and function ends into the lowered node set.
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
    [InlineData("let s = \"a\" + 1 + true")]
    [InlineData("Print(2.5)")]
    [InlineData("var s = \"a\"\ns += 1\ns += true")]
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
    public void DefaultsOfAConstructor_AreLowered_AndKeepTheirConstants()
    {
        var bound = AssertNoDiagnostics("""
            struct S(n: Int = when { true -> 1; else -> 2 }, let T: String = "${"t"}", let L: Long = 1)
            func Main() { }
            """);
        Assert.NotEmpty(LoweredTree.HighLevelNodes(bound));

        var lowered = Lowerer.Lower(bound);

        LoweredTree.AssertLowered(lowered);
        var constructor = Assert.Single(Assert.Single(lowered.Types).Constructors);
        Assert.Same(bound.Types[0].Constructors[0].Symbol, constructor.Symbol);
        Assert.Equal("t", Assert.IsType<BoundLiteralExpression>(constructor.Defaults[1]).Value.BoxedValue);
        Assert.Equal([null, null, 1L], constructor.DefaultConstants.Select(static constant => constant?.BoxedValue));
    }

    /// <summary>
    /// Only the errors about a name that does not exist say where flow analysis may end a path.
    /// </summary>
    [Theory]
    [InlineData("Fial(1)", "Fial")]
    [InlineData("Environment.Exitt(1)", "Exitt")]
    [InlineData("Fial(1); Environment.Exitt(1)", "Fial", "Exitt")]
    [InlineData("Enviroment.Exit(1); System.Enviroment.Exit(1)", "Enviroment", "Enviroment")]
    [InlineData("Environment.Exit(true)")]
    [InlineData("Environment.Exit(1)")]
    public void NonexistentNames_AreThoseOfTheErrors(string statements, params string[] expected)
    {
        var (bound, source) = Bind(InMain(statements));

        var lowered = Lowerer.Lower(bound);

        Assert.Equal(expected, lowered.NonexistentNames.OrderBy(static name => name.Start).Select(source.GetText));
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
    public void Lower_KeepsTheBoundDefaultConstants()
    {
        var bound = AssertNoDiagnostics("""
            func F(f: String = "" + "q", g: String = "q", h: String = "${"r"}", n: Long = 1) { }
            func Main() { }
            """);

        var lowered = Lowerer.Lower(bound).Functions[0];

        Assert.Equal("q", Assert.IsType<BoundLiteralExpression>(lowered.Defaults[0]).Value.BoxedValue);
        Assert.Equal("r", Assert.IsType<BoundLiteralExpression>(lowered.Defaults[2]).Value.BoxedValue);
        Assert.Equal([null, "q", null, 1L], lowered.DefaultConstants.Select(static constant => constant?.BoxedValue));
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
            .Select(c => Assert.IsType<BoundLiteralExpression>(Assert.IsType<BoundBinaryExpression>(c).Right).Value.BoxedValue);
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
        Assert.Equal("yes", Assert.IsType<BoundLiteralExpression>(chain.Then).Value.BoxedValue);
        Assert.Equal("no", Assert.IsType<BoundLiteralExpression>(chain.Else).Value.BoxedValue);
    }

    // ---- for over a range ----

    [Theory]
    [InlineData("...", BoundBinaryOperatorKind.LessThanOrEqual)]
    [InlineData("..<", BoundBinaryOperatorKind.LessThan)]
    public void ForRange_StoresTheBoundsAndRunsADoWhileIfTheRangeIsNotEmpty(string range, Enum entryTest)
    {
        var bound = AssertNoDiagnostics(InMain($"for i in 1{range}3 {{ let x = i }}"));
        var loop = Assert.IsType<BoundForRangeStatement>(MainOf(bound).Statements[0]);

        var block = Assert.IsType<BoundBlockStatement>(MainOf(Lowerer.Lower(bound)).Statements[0]);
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
        Assert.Equal(true, Assert.IsType<BoundLiteralExpression>(step.Value).Value.BoxedValue);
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

    // ---- numeric conversion members ----

    [Theory]
    [InlineData("ToUInt8", "UInt8")]
    [InlineData("ToInt", "Int")] // The value of the variable, not the variable
    public void NumericConversionMember_IsAConversionOfItsReceiver(string member, string type)
    {
        var conversion = Assert.IsType<BoundConversionExpression>(LowerLastInitializer($"let n = 3\nlet c = (n).{member}()"));

        Assert.Equal(type, conversion.Type.Name);
        Assert.IsType<BoundVariableExpression>(conversion.Operand);
        Assert.IsType<CallExpression>(conversion.Syntax);
        Assert.Null(conversion.ConstantValue);
        Assert.False(conversion.IsPlace);
    }

    [Fact]
    public void NumericConversionMember_OfALiteral_HasNoConstantValue()
        => Assert.Null(Assert.IsType<BoundConversionExpression>(LowerLastInitializer("let c = 2.9.ToInt()")).ConstantValue);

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

    // ---- string templates, concatenation and Print ----

    [Fact]
    public void Template_LowersToOneFlatConcatenation()
    {
        var concatenation = Assert.IsType<BoundConcatenationExpression>(LowerLastInitializer("let n = 2\nlet s = \"n = $n!\""));

        Assert.Equal(3, concatenation.Operands.Length);
        Assert.Equal("n = ", Assert.IsType<BoundLiteralExpression>(concatenation.Operands[0]).Value.BoxedValue);
        Assert.Equal("n", VariableOf(ConvertedToText(concatenation.Operands[1])).Name);
        Assert.Equal("!", Assert.IsType<BoundLiteralExpression>(concatenation.Operands[2]).Value.BoxedValue);
    }

    [Fact]
    public void ChainOfStringPlus_LowersToOneFlatConcatenation()
    {
        // (("a" + 1) + "b") + t
        var concatenation = Assert.IsType<BoundConcatenationExpression>(LowerLastInitializer("let t = \"x\"\nlet s = \"a\" + 1 + \"b\" + t"));

        Assert.Collection(concatenation.Operands,
            operand => Assert.Equal("a", Assert.IsType<BoundLiteralExpression>(operand).Value.BoxedValue),
            operand => Assert.Equal(1, ConvertedToText(operand).ConstantValue?.BoxedValue),
            operand => Assert.Equal("b", Assert.IsType<BoundLiteralExpression>(operand).Value.BoxedValue),
            operand => Assert.Equal("t", VariableOf(InsteadOfNull("null", operand)).Name));
    }

    [Fact]
    public void ConcatenationNestedInAnOperand_IsSplicedInPlace()
    {
        // "a" + ("b$n" + "c"): the template and the parenthesized chain join the outer one.
        var concatenation = Assert.IsType<BoundConcatenationExpression>(LowerLastInitializer("let n = 2\nlet s = \"a\" + (\"b$n\" + \"c\")"));

        Assert.Collection(concatenation.Operands,
            operand => Assert.Equal("a", Assert.IsType<BoundLiteralExpression>(operand).Value.BoxedValue),
            operand => Assert.Equal("b", Assert.IsType<BoundLiteralExpression>(operand).Value.BoxedValue),
            operand => ConvertedToText(operand),
            operand => Assert.Equal("c", Assert.IsType<BoundLiteralExpression>(operand).Value.BoxedValue));
    }

    [Theory]
    [InlineData("let v = 2", "Int")]
    [InlineData("let v = 2.5", "Double")]
    [InlineData("let v = 'c'", "Char")]
    [InlineData("let v: Long = 2", "Long")]
    public void NonStringOperand_IsConvertedWithTheInvariantCulture(string declaration, string typeName)
    {
        var concatenation = Assert.IsType<BoundConcatenationExpression>(LowerLastInitializer($"{declaration}\nlet s = \"v=$v\""));

        Assert.Equal(typeName, ConvertedToText(concatenation.Operands[1]).Type.Name);
    }

    [Fact]
    public void BoolOperand_IsAConditionalThatYieldsItsKeyword()
    {
        var concatenation = Assert.IsType<BoundConcatenationExpression>(LowerLastInitializer("let b = true\nlet s = \"b=$b\""));

        var conditional = Assert.IsType<BoundIfExpression>(concatenation.Operands[1]);
        Assert.Equal("b", VariableOf(conditional.Condition).Name);
        Assert.Equal("true", Assert.IsType<BoundLiteralExpression>(conditional.Then).Value.BoxedValue);
        Assert.Equal("false", Assert.IsType<BoundLiteralExpression>(conditional.Else).Value.BoxedValue);
        Assert.Equal(TypeSymbol.String, conditional.Type);
    }

    [Fact]
    public void EachConversion_TakesTheSyntaxOfTheValueItConverts()
    {
        var concatenation = Assert.IsType<BoundConcatenationExpression>(LowerLastInitializer("let n = 2\nlet b = true\nlet s = \"a\" + n + b"));

        var converted = concatenation.Operands[1];
        Assert.Same(ConvertedToText(converted).Syntax, converted.Syntax);
        var conditional = Assert.IsType<BoundIfExpression>(concatenation.Operands[2]);
        Assert.Same(conditional.Condition.Syntax, conditional.Syntax);
        Assert.Same(conditional.Condition.Syntax, conditional.Then.Syntax);
        Assert.Same(conditional.Condition.Syntax, conditional.Else!.Syntax);
        Assert.NotSame(concatenation.Syntax, converted.Syntax);
    }

    [Fact]
    public void Print_BecomesACallOfConsoleWriteLine()
    {
        var call = Assert.IsType<BoundCallExpression>(Assert.IsType<BoundExpressionStatement>(LowerMain("Print(\"x\")")[0]).Expression);

        var method = Assert.IsType<MetadataMethod>(call.Function);
        Assert.Equal("Console.WriteLine", method.DisplayName);
        Assert.Equal<TypeSymbol>([TypeSymbol.String], method.ParameterTypes);
    }

    [Theory]
    [InlineData("NInt(1)", "Long")]
    [InlineData("NUInt.Zero", "UInt64")]
    public void TextOfANativeInteger_IsThatOfThe64BitInteger(string value, string expected)
    {
        var call = Assert.IsType<BoundCallExpression>(Assert.IsType<BoundExpressionStatement>(LowerMain($"Print({value})")[0]).Expression);

        Assert.Equal(expected, Assert.IsType<BoundConversionExpression>(ConvertedToText(Assert.Single(call.Arguments))).Type.Name);
    }

    [Fact]
    public void PrintArgumentConversion_TakesTheSyntaxOfTheArgument()
    {
        var call = Assert.IsType<BoundCallExpression>(Assert.IsType<BoundExpressionStatement>(LowerMain("Print(2)")[0]).Expression);

        var converted = Assert.Single(call.Arguments);
        Assert.Same(ConvertedToText(converted).Syntax, converted.Syntax);
        Assert.NotSame(call.Syntax, converted.Syntax);
    }

    [Fact]
    public void CompoundAssignment_LowersToOneFlatConcatenation()
    {
        var assignment = Assert.IsType<BoundAssignmentStatement>(LowerMain("var s = \"a\"\ns += \"b\" + 1")[^2]);

        var concatenation = Assert.IsType<BoundConcatenationExpression>(assignment.Value);
        Assert.Collection(concatenation.Operands,
            operand => Assert.Equal("s", VariableOf(InsteadOfNull("null", operand)).Name),
            operand => Assert.Equal("b", Assert.IsType<BoundLiteralExpression>(operand).Value.BoxedValue),
            operand => Assert.Equal(1, ConvertedToText(operand).ConstantValue?.BoxedValue));
        Assert.Same(assignment.Syntax, concatenation.Syntax);
    }

    [Fact]
    public void EmptyStringLiterals_AreDropped()
    {
        var concatenation = Assert.IsType<BoundConcatenationExpression>(LowerLastInitializer("let t = \"x\"\nlet s = \"\" + t + \"\" + 1"));

        Assert.Equal(2, concatenation.Operands.Length);
        Assert.Equal("t", VariableOf(InsteadOfNull("null", concatenation.Operands[0])).Name);
        ConvertedToText(concatenation.Operands[1]);
    }

    [Fact]
    public void Template_OfOneString_IsItsTextWithTheTemplatesSyntax()
    {
        var (bound, lowered) = BoundAndLoweredLastInitializer("let t = \"x\"\nlet s = \"$t\"");

        Assert.Equal("t", VariableOf(InsteadOfNull("null", lowered)).Name);
        Assert.Same(bound.Syntax, lowered.Syntax);
    }

    [Fact]
    public void ConcatenationInsideAnEmptyBlock_IsSplicedIn()
    {
        var concatenation = Assert.IsType<BoundConcatenationExpression>(
            LowerLastInitializer("let n = 2\nlet s = \"x\" + when { else -> { \"a$n\" } }"));

        Assert.Collection(concatenation.Operands,
            operand => Assert.Equal("x", Assert.IsType<BoundLiteralExpression>(operand).Value.BoxedValue),
            operand => Assert.Equal("a", Assert.IsType<BoundLiteralExpression>(operand).Value.BoxedValue),
            operand => ConvertedToText(operand));
    }

    [Fact]
    public void ConcatenationInsideNestedEmptyBlocks_IsSplicedIn()
    {
        var concatenation = Assert.IsType<BoundConcatenationExpression>(
            LowerLastInitializer("let n = 2\nlet s = \"x\" + when { else -> { when { else -> { \"a$n\" } } } }"));

        Assert.Collection(concatenation.Operands,
            operand => Assert.Equal("x", Assert.IsType<BoundLiteralExpression>(operand).Value.BoxedValue),
            operand => Assert.Equal("a", Assert.IsType<BoundLiteralExpression>(operand).Value.BoxedValue),
            operand => ConvertedToText(operand));
    }

    [Fact]
    public void EmptyStringInsideNestedEmptyBlocks_IsDropped()
    {
        var (bound, lowered) = BoundAndLoweredLastInitializer("let s = \"x\" + when { else -> { when { else -> { \"\" } } } }");

        var literal = Assert.IsType<BoundLiteralExpression>(lowered);
        Assert.Equal("x", literal.Value.BoxedValue);
        Assert.Same(bound.Syntax, literal.Syntax);
    }

    [Fact]
    public void EmptyStringInsideAnEmptyBlock_IsDropped()
    {
        var (bound, lowered) = BoundAndLoweredLastInitializer("let s = \"x\" + when { else -> { \"\" } }");

        var literal = Assert.IsType<BoundLiteralExpression>(lowered);
        Assert.Equal("x", literal.Value.BoxedValue);
        Assert.Same(bound.Syntax, literal.Syntax);
    }

    [Fact]
    public void NestedLoneString_IsAnOperandOfItsOwn()
    {
        var concatenation = Assert.IsType<BoundConcatenationExpression>(LowerLastInitializer("let t = \"x\"\nlet s = \"a\" + (\"\" + t)"));

        Assert.Collection(concatenation.Operands,
            operand => Assert.Equal("a", Assert.IsType<BoundLiteralExpression>(operand).Value.BoxedValue),
            operand => Assert.Equal("t", VariableOf(InsteadOfNull("null", operand)).Name));
    }

    [Fact]
    public void NestedLoneString_IsWrappedOnce()
    {
        var (bound, lowered) = BoundAndLoweredLastInitializer("let t = \"x\"\nlet s = \"\" + (\"\" + t)");

        var block = Assert.IsType<BoundBlockExpression>(lowered);
        Assert.Empty(block.Statements);
        Assert.Equal("t", VariableOf(InsteadOfNull("null", block.Value)).Name);
        Assert.Same(bound.Syntax, block.Syntax);
    }

    [Fact]
    public void LoneLiteralLeftAfterPruning_TakesTheExpressionsSyntax()
    {
        var (bound, lowered) = BoundAndLoweredLastInitializer("let s = \"\" + \"q\"");

        var literal = Assert.IsType<BoundLiteralExpression>(lowered);
        Assert.Equal("q", literal.Value.BoxedValue);
        Assert.Same(bound.Syntax, literal.Syntax);
    }

    [Theory]
    [InlineData("let n = 42", typeof(BoundCallExpression))]
    [InlineData("let n = true", typeof(BoundIfExpression))]
    public void LoneBlockThatIsNotAString_IsConvertedToText(string declaration, Type textType)
    {
        var (bound, text) = BoundAndLoweredLastInitializer($"{declaration}\nlet s: String = \"\" + when {{ else -> {{ n }} }}");

        Assert.IsType(textType, text);
        Assert.Equal(TypeSymbol.String, text.Type);
        Assert.Same(bound.Syntax, text.Syntax);
        if (text is BoundIfExpression conditional)
        {
            Assert.Same(bound.Syntax, conditional.Then.Syntax);
            Assert.Same(bound.Syntax, conditional.Else!.Syntax);
        }
    }

    [Fact]
    public void LoneStringThatIsNotASimpleValue_IsWrappedWhole()
    {
        var (bound, lowered) = BoundAndLoweredLastInitializer("""
            let n = 3
            let s = "" + when n { 3 -> { let z = "in"; z + "!" }; else -> "no" }
            """);

        var block = Assert.IsType<BoundBlockExpression>(lowered);
        Assert.Empty(block.Statements);
        Assert.Same(bound.Syntax, block.Syntax);
        var when = Assert.IsType<BoundBlockExpression>(block.Value);
        Assert.NotEmpty(when.Statements);
        Assert.Equal(TypeSymbol.String, when.Type);
    }

    [Fact]
    public void Template_OfOneValue_IsItsConversion()
    {
        var (bound, lowered) = BoundAndLoweredLastInitializer("let n = 2\nlet s = \"$n\"");

        Assert.Equal("n", VariableOf(ConvertedToText(lowered)).Name);
        Assert.Same(bound.Syntax, lowered.Syntax);
    }

    [Fact]
    public void ConcatenationOfEmptyStrings_IsTheEmptyString()
    {
        var (bound, lowered) = BoundAndLoweredLastInitializer("let s = \"\" + \"\"");

        var literal = Assert.IsType<BoundLiteralExpression>(lowered);
        Assert.Equal("", literal.Value.BoxedValue);
        Assert.Same(bound.Syntax, literal.Syntax);
    }

    [Theory]
    [InlineData("Print(2)", typeof(BoundCallExpression))]
    [InlineData("Print(true)", typeof(BoundIfExpression))]
    [InlineData("Print(\"x\")", typeof(BoundLiteralExpression))]
    public void PrintArgument_IsConvertedToText(string body, Type argumentType)
    {
        var call = Assert.IsType<BoundCallExpression>(Assert.IsType<BoundExpressionStatement>(LowerMain(body)[0]).Expression);

        var argument = Assert.Single(call.Arguments);
        Assert.IsType(argumentType, argument);
        Assert.Equal(TypeSymbol.String, argument.Type);
    }

    [Theory]
    // A sealed class that is not formattable has one way to become text.
    [InlineData("StringBuilder", new[] { "Any" }, new[] { "Any.ToString" })]
    // So has an object whose type says that it is formattable, unless it may be a Bool.
    [InlineData("IFormattable", new[] { "Any" }, new[] { "IFormattable.ToString" })]
    [InlineData("Enum", new[] { "Any" }, new[] { "IFormattable.ToString" })]
    [InlineData("Exception", new[] { "Any", "IFormattable" }, new[] { "IFormattable.ToString", "Any.ToString" })]
    [InlineData("Any", new[] { "Any", "Bool", "IFormattable" }, new[] { "IFormattable.ToString", "Any.ToString" })]
    [InlineData("IComparable", new[] { "Any", "Bool", "IFormattable" }, new[] { "IFormattable.ToString", "Any.ToString" })]
    [InlineData("ValueType", new[] { "Any", "Bool", "IFormattable" }, new[] { "IFormattable.ToString", "Any.ToString" })]
    public void TextOfAnObject_TestsOnlyWhatItsTypeDoesNotSay(string type, string[] tests, string[] methods)
    {
        var nodes = NodesOfF($"import System.Text\nfunc F(x: {type}) {{ Print(x) }}");

        Assert.Equal(tests, nodes.OfType<BoundTypeTestExpression>().Select(test => test.TestedType.Name));
        Assert.Equal(methods, nodes.OfType<BoundCallExpression>().Where(call => call.Receiver is not null).Select(call => call.Function.DisplayName));
        Assert.Equal("x", Assert.IsType<BoundParameterExpression>(Assert.Single(nodes.OfType<BoundVariableDeclaration>()).Initializer).Parameter.Name);
    }

    [Theory]
    [InlineData("System.Runtime", "System", "Object", new[] { "Any" })]
    // The missing base class may be formattable.
    [InlineData("Other", "Other.Space", "Missing", new[] { "Any", "IFormattable" })]
    public void TextOfASealedClass_IsFoundWithATest_IfABaseClassIsNotReferenced(string assembly, string @namespace, string baseType, string[] tests)
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.FullPath, "Lib.dll");
        File.WriteAllBytes(path, new TestAssembly("Lib")
        {
            Types = [("System", "Thing")],
            TypeReferences = [(assembly, @namespace, baseType)],
            BaseType = MetadataTokens.TypeReferenceHandle(1),
            IsSealed = true,
        }.Build());
        var core = TestReferences.LoadCore(CompilationOptions.Default with { ReferencePaths = [path] });

        var (program, _) = Bind("func F(x: Thing) { Print(x) }\nfunc Main() { }", core);

        Assert.Empty(program.Diagnostics);
        Assert.Equal(tests, LoweredTree.Nodes(Lowerer.Lower(program)).OfType<BoundTypeTestExpression>().Select(test => test.TestedType.Name));
    }

    [Theory]
    [InlineData("System.Runtime", "System", "ICloneable", new string[0], 0)]
    // The missing interface may extend IFormattable.
    [InlineData("Other", "Other.Space", "Missing", new[] { "Any", "Bool", "IFormattable" }, 1)]
    public void TextOfAStruct_IsFoundInABox_IfAnInterfaceIsNotReferenced(
        string assembly, string @namespace, string @interface, string[] tests, int boxes)
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.FullPath, "Lib.dll");
        File.WriteAllBytes(path, new TestAssembly("Lib")
        {
            Types = [("System", "Thing")],
            TypeReferences = [(assembly, @namespace, @interface), ("System.Runtime", "System", "ValueType")],
            BaseType = MetadataTokens.TypeReferenceHandle(2),
            Interface = MetadataTokens.TypeReferenceHandle(1),
            IsSealed = true,
        }.Build());
        var core = TestReferences.LoadCore(CompilationOptions.Default with { ReferencePaths = [path] });

        var (program, _) = Bind("func F(x: Thing) { Print(x) }\nfunc Main() { }", core);

        Assert.Empty(program.Diagnostics);
        var nodes = LoweredTree.Nodes(Lowerer.Lower(program));
        Assert.Equal(tests, nodes.OfType<BoundTypeTestExpression>().Select(test => test.TestedType.Name));
        Assert.Equal(boxes, nodes.Count(node => node is BoundConversionExpression conversion && conversion.Type == TypeSymbol.Any));
    }

    [Theory]
    [InlineData("func Main() { Print(5) }\nfunc F() { Print(Convert.ToString(5)) }")]
    [InlineData("func F() { Print(Convert.ToString(5)) }\nfunc Main() { Print(5) }")]
    public void ConvertToStringOfANumber_IsNotTestedForNull_WhateverWasLoweredBefore(string source)
        => Assert.DoesNotContain(LoweredTree.Nodes(Lowerer.Lower(AssertNoDiagnostics(source))), static node => node is BoundCoalesceExpression);

    [Theory]
    [InlineData("DayOfWeek", "IFormattable.ToString", 0)]
    [InlineData("Decimal", "IFormattable.ToString", 0)]
    [InlineData("System.Threading.SpinWait", "Any.ToString", 1)]
    public void TextOfAStruct_IsFoundWithoutATest_OnACopyIfItMayChange(string type, string method, int copies)
    {
        var nodes = NodesOfF($"func F(x: {type}) {{ Print(x) }}");

        Assert.Empty(nodes.OfType<BoundTypeTestExpression>());
        Assert.DoesNotContain(nodes, node => node is BoundConversionExpression conversion && conversion.Type == TypeSymbol.Any);
        Assert.Equal(method, Assert.Single(nodes.OfType<BoundCallExpression>(), call => call.Receiver is not null).Function.DisplayName);
        Assert.Equal(copies, nodes.OfType<BoundVariableDeclaration>().Count());
    }

    [Fact]
    public void DefaultFormat_IsNullWithTheInvariantCulture()
    {
        var text = NodesOfF("func F(x: Decimal) { Print(x) }").OfType<BoundCoalesceExpression>().Single();

        var call = Assert.IsType<BoundCallExpression>(InsteadOfNull("", text));
        Assert.Null(Assert.IsType<BoundTypedConstantExpression>(call.Arguments[0]).Value);
        AssertInvariantCulture(call.Arguments[1]);
    }

    [Fact]
    public void TextOfAConditional_IsFoundInEachBranch_WhereABranchIsConverted()
    {
        var call = Assert.IsType<BoundCallExpression>(
            Assert.IsType<BoundExpressionStatement>(LowerMain("let c = true\nPrint(c ? 1 : c ? \"a\" : return)")[1]).Expression);

        var outer = Assert.IsType<BoundIfExpression>(Assert.Single(call.Arguments));
        Assert.Equal(TypeSymbol.String, outer.Type);
        Assert.Equal(1, ConvertedToText(outer.Then).ConstantValue?.BoxedValue);
        var inner = Assert.IsType<BoundIfExpression>(outer.Else);
        Assert.Equal("a", Assert.IsType<BoundLiteralExpression>(inner.Then).Value.BoxedValue);
        Assert.IsType<BoundReturnExpression>(inner.Else);
    }

    private static IReadOnlyList<BoundNode> NodesOfF(string source)
        => [.. LoweredTree.Nodes(Lowerer.Lower(AssertNoDiagnostics($"{source}\nfunc Main() {{ }}")))];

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
        var body = MainOf(Lowerer.Lower(AssertNoDiagnostics("func Main() { }"))).Statements;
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
        var body = lowered.Functions[0].Statements;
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
        Assert.Equal(2, Assert.IsType<BoundLiteralExpression>(call.Arguments[1]).Value.BoxedValue);
        Assert.Equal(3, Assert.IsType<BoundLiteralExpression>(call.Arguments[2]).Value.BoxedValue);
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
        Assert.Equal(3, Assert.IsType<BoundLiteralExpression>(call.Arguments[2]).Value.BoxedValue);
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

    // ---- receivers ----

    [Fact]
    public void ReceiverTakenByAddress_IsStoredInALocal_WhenItIsNotAVariable()
    {
        var block = LowerReorderedCall("5.CompareTo(X())");

        var stored = Assert.IsType<BoundVariableDeclaration>(Assert.Single(block.Statements));
        Assert.Equal(5, Assert.IsType<BoundLiteralExpression>(stored.Initializer).Value.BoxedValue);
        var call = Assert.IsType<BoundCallExpression>(block.Value);
        Assert.False(call.NeedsReceiverCopy);
        Assert.Same(stored.Variable, VariableOf(call.Receiver));
        Assert.Equal("X", CalleeOf(call.Arguments[0]));
    }

    [Theory]
    [InlineData("var n = 1", "n.CompareTo(2)")]
    [InlineData("let n = 1", "n.CompareTo(2)")]
    [InlineData("let n = \"a\"", "n.PadLeft(2)")]
    public void ReceiverThatIsAVariable_StaysInPlace(string declaration, string call)
    {
        var lowered = Assert.IsType<BoundCallExpression>(Assert.IsType<BoundExpressionStatement>(LowerMain($"{declaration}\n{call}")[1]).Expression);

        Assert.Equal("n", VariableOf(lowered.Receiver).Name);
    }

    [Fact]
    public void ReceiverPassedByValue_IsStoredOnlyBeforeArgumentsThatAre()
    {
        var block = LowerReorderedCall("\"abc\".Trim().Substring(length: X(), startIndex: Y())");

        Assert.Equal(["<receiver>", "<length>"], block.Statements.Select(static s => Assert.IsType<BoundVariableDeclaration>(s).Variable.Name));
        var call = Assert.IsType<BoundCallExpression>(block.Value);
        Assert.True(call.IsInParameterOrder);
        Assert.Same(((BoundVariableDeclaration)block.Statements[0]).Variable, VariableOf(call.Receiver));

        var inPlace = Assert.IsType<BoundCallExpression>(LowerCallStatement(Calls + """
            func Main() {
                "abc".Trim().Substring(length: 1, startIndex: X())
            }
            """));
        Assert.Equal("Trim", CalleeOf(inPlace.Receiver));
    }

    [Fact]
    public void PropertyOfACopiedReceiver_IsKept()
    {
        var block = Assert.IsType<BoundBlockExpression>(LowerLastInitializer("let y = System.DateTime(2024, 1, 15).Year"));

        Assert.Equal("Year", Assert.IsType<BoundCallExpression>(block.Value).Property?.Name);
    }

    [Fact]
    public void ReceiverInAFieldOfAnObject_KeepsTheObject_BeforeArgumentsThatAreStored()
    {
        // No type of the target has a public field that holds a struct with a method of two parameters.
        var (program, _) = Bind(Calls + """
            func Main() {
                System.Fields().Spot.MoveTwice(second: X(), first: Y())
            }
            """, TestReferences.LoadCore(TestReferences.WithLibrary));
        Assert.Empty(program.Diagnostics);

        var statement = Assert.IsType<BoundExpressionStatement>(MainOf(Lowerer.Lower(program)).Statements[0]);
        var block = Assert.IsType<BoundBlockExpression>(statement.Expression);
        // The field is read before the arguments run, so that a null object fails first.
        Assert.Equal(["<receiver>", "Spot", "<second>"], block.Statements.Select(static s => s is BoundExpressionStatement { Expression: BoundFieldExpression read }
            ? read.Field.Name
            : Assert.IsType<BoundVariableDeclaration>(s).Variable.Name));
        var call = Assert.IsType<BoundCallExpression>(block.Value);
        Assert.False(call.NeedsReceiverCopy);
        var spot = Assert.IsType<BoundFieldExpression>(call.Receiver);
        Assert.Same(((BoundVariableDeclaration)block.Statements[0]).Variable, VariableOf(spot.Receiver));
    }

    [Fact]
    public void OmittedArgumentOfADotNetCall_StaysInPlace()
    {
        var block = LowerReorderedCall("\"a\".Split(count: X(), separator: Y().ToString())");

        // The arguments that run something are stored, and the omitted 'options' is not.
        Assert.Equal(["<count>"], block.Statements.Select(static s => Assert.IsType<BoundVariableDeclaration>(s).Variable.Name));
        Assert.IsType<BoundTypedConstantExpression>(Assert.IsType<BoundCallExpression>(block.Value).Arguments[2]);
    }

    // ---- read-only references ----

    private static BoundExpression LowerLibraryCall(string call)
    {
        var (program, _) = Bind($$"""
            func Main() {
                let n = 1
                let o = ByReadOnlyReference()
                var v = 1
                let r = ByReference()
                {{call}}
            }
            """, TestReferences.LoadCore(TestReferences.WithLibrary));
        Assert.Empty(program.Diagnostics);
        return Assert.IsType<BoundExpressionStatement>(MainOf(Lowerer.Lower(program)).Statements[4]).Expression;
    }

    [Fact]
    public void ArgumentOfAnInParameter_IsStoredInALocalUnlessItIsInAVariable()
    {
        var call = Assert.IsType<BoundCallExpression>(LowerLibraryCall("ByReadOnlyReference.Mixed(n, 2, 3)"));

        Assert.Equal("n", VariableOf(call.Arguments[0]).Name);
        Assert.IsType<BoundLiteralExpression>(call.Arguments[1]);
        var stored = Assert.IsType<BoundBlockExpression>(call.Arguments[2]);
        var declaration = Assert.IsType<BoundVariableDeclaration>(Assert.Single(stored.Statements));
        Assert.Equal("<third>", declaration.Variable.Name);
        Assert.Same(declaration.Variable, VariableOf(stored.Value));
    }

    [Fact]
    public void ReorderedArgumentOfAnInParameter_IsStillAReference()
    {
        var block = Assert.IsType<BoundBlockExpression>(LowerLibraryCall("ByReadOnlyReference.Mixed(third: o.Field, first: n, second: n)"));

        // The object is stored and its field read, so that a null object fails first.
        Assert.Equal(["<receiver>", "Field"], block.Statements.Select(static s => s is BoundExpressionStatement { Expression: BoundFieldExpression read }
            ? read.Field.Name
            : Assert.IsType<BoundVariableDeclaration>(s).Variable.Name));
        var call = Assert.IsType<BoundCallExpression>(block.Value);
        var field = Assert.IsType<BoundFieldExpression>(call.Arguments[2]);
        Assert.Same(((BoundVariableDeclaration)block.Statements[0]).Variable, VariableOf(field.Receiver));
    }

    // ---- variables passed by reference ----

    [Fact]
    public void ReorderedLocalPassedByReference_StaysInPlace()
    {
        var call = Assert.IsType<BoundCallExpression>(LowerLibraryCall("ByReference().Pair(variable: &v, value: n)"));

        Assert.True(call.IsInParameterOrder);
        Assert.Equal(["n", "v"], call.Arguments.Select(static argument => VariableOf(argument).Name));
    }

    [Fact]
    public void ReorderedVariablePassedByReference_IsStoredAsAReference()
    {
        var block = Assert.IsType<BoundBlockExpression>(LowerLibraryCall("ByReference.Mixed(text: &r.Text, middle: \"\", number: &r.Field)"));

        var declaration = Assert.IsType<BoundVariableDeclaration>(Assert.Single(block.Statements));
        Assert.Equal(("<text>", true), (declaration.Variable.Name, declaration.Variable.IsReference));
        Assert.Equal("Text", Assert.IsType<BoundFieldExpression>(declaration.Initializer).Field.Name);
        var call = Assert.IsType<BoundCallExpression>(block.Value);
        Assert.Equal("Field", Assert.IsType<BoundFieldExpression>(call.Arguments[0]).Field.Name);
        Assert.Same(declaration.Variable, VariableOf(call.Arguments[2]));
    }

    [Theory]
    // Fields of one struct are changed in one copy, and those of different ones each in its own.
    [InlineData("frame.Inner.X", "frame.Inner.Y", 1)]
    [InlineData("frame.Inner.X", "frame.Inner.Corner.X", 2)]
    [InlineData("frame.Inner.X", "other.Inner.Y", 2)]
    [InlineData("Pane.Shared.X", "Pane.Shared.Y", 1)]
    [InlineData("frames[0].Inner.X", "frames[1].Inner.Y", 2)]
    [InlineData("pane.Area.X", "pane.Area.Y", 1)]
    [InlineData("pane.Area.X", "pane.Old.X", 2)]
    public void FieldsOfPropertiesPassedByReference_AreInCopiesThatAreStoredBack(string first, string second, int copies)
        => AssertCopies(copies, LowerCallThatAssigns(first, second));

    [Theory]
    [InlineData("pane.Area.X", "same.Area.Y")]
    [InlineData("frames[0].Inner.X", "frames[n].Inner.Y")]
    public void FieldsOfWhatMayBeOneStruct_AreInCopiesThatAreFoundWhenTheProgramRuns(string first, string second)
    {
        var block = LowerCallThatAssigns(first, second);

        // The number of the owner of the second field is 0, that of the first, if they are the same.
        var owner = Assert.Single(block.Statements.OfType<BoundVariableDeclaration>(), static s => s.Variable.Name == "<owner>");
        Assert.Equal((0, 1), (IntOf(Assert.IsType<BoundIfExpression>(owner.Initializer).Then), IntOf(((BoundIfExpression)owner.Initializer).Else)));
        var copies = Assert.Single(block.Statements.OfType<BoundVariableDeclaration>(), static s => s.Variable.Name == "<copies>");
        Assert.Equal(2, Assert.IsType<BoundArrayCreationExpression>(copies.Initializer).Length);

        var call = Assert.IsType<BoundCallExpression>(Assert.Single(
            block.Statements.OfType<BoundExpressionStatement>(), static s => s.Expression is BoundCallExpression { Function.Name: "GetBoth" }).Expression);
        var elements = call.Arguments.Select(static argument => Assert.IsType<BoundElementExpression>(Assert.IsType<BoundFieldExpression>(argument).Receiver)).ToList();
        Assert.All(elements, element => Assert.Same(copies.Variable, VariableOf(element.Array)));
        Assert.Equal(0, IntOf(elements[0].Index));
        Assert.Same(owner.Variable, VariableOf(elements[1].Index));

        static object? IntOf(BoundExpression? value) => Assert.IsType<BoundLiteralExpression>(value).Value.BoxedValue;
    }

    private static BoundBlockExpression LowerCallThatAssigns(string first, string second)
    {
        var (program, _) = Bind($$"""
            func Main() {
                var frame = Frame()
                var other = Frame()
                let frames = Arrays.Frames()
                let pane = Pane("a")
                let same = pane
                let n = 0
                ByReference.GetBoth(&{{first}}, &{{second}})
            }
            """, TestReferences.LoadCore(TestReferences.WithLibrary));
        Assert.False(program.Diagnostics.HasErrors);
        var lowered = Lowerer.Lower(program);
        LoweredTree.AssertLowered(lowered);
        return Assert.IsType<BoundBlockExpression>(Assert.IsType<BoundExpressionStatement>(MainOf(lowered).Statements[6]).Expression);
    }

    /// <summary>
    /// Asserts that <paramref name="block"/> reads <paramref name="count"/> copies before a call of
    /// <c>GetBoth</c>, and stores them back after it in reverse order.
    /// </summary>
    private static void AssertCopies(int count, BoundBlockExpression block)
    {
        var statements = block.Statements.ToList();
        var call = statements.FindIndex(static s => s is BoundExpressionStatement { Expression: BoundCallExpression { Function.Name: "GetBoth" } });
        var copies = statements[..call].OfType<BoundVariableDeclaration>().Select(static s => s.Variable).Where(static variable => variable.Name == "<copy>").ToList();
        Assert.Equal(count, copies.Count);
        Assert.Equal(
            Enumerable.Reverse(copies),
            statements[(call + 1)..].Select(static s => VariableOf(Assert.IsType<BoundCallExpression>(Assert.IsType<BoundExpressionStatement>(s).Expression).Arguments[0])));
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
        Assert.Equal(5, Assert.IsType<BoundLiteralExpression>(call.Arguments[1]).Value.BoxedValue);
    }

    [Fact]
    public void ReorderedCall_KeepsEveryArgumentOfAVarargParameter_InOrder()
    {
        // vararg is not yet supported, so the program has that one error.
        var (program, _) = Bind("""
            func Sum(vararg n: Int, last: Int): Int = n
            func X(): Int = 1
            func Main() {
                Sum(X(), 2, X(), 4, last: 5)
            }
            """);
        Assert.Same(DiagnosticDescriptors.Binder.UnsupportedConstruct, Assert.Single(program.Diagnostics).Descriptor);

        var statement = Assert.IsType<BoundExpressionStatement>(MainOf(Lowerer.Lower(program)).Statements[0]);
        var block = Assert.IsType<BoundBlockExpression>(statement.Expression);

        var spill = Assert.IsType<BoundVariableDeclaration>(Assert.Single(block.Statements));
        var call = Assert.IsType<BoundCallExpression>(block.Value);
        Assert.Equal([0, 0, 0, 0, 1], call.ParameterForArgument);
        Assert.Same(spill.Variable, VariableOf(call.Arguments[0]));
        Assert.Equal(2, Assert.IsType<BoundLiteralExpression>(call.Arguments[1]).Value.BoxedValue);
        Assert.Equal("X", CalleeOf(call.Arguments[2]));
        Assert.Equal(4, Assert.IsType<BoundLiteralExpression>(call.Arguments[3]).Value.BoxedValue);
        Assert.Equal(5, Assert.IsType<BoundLiteralExpression>(call.Arguments[4]).Value.BoxedValue);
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
        var body = lowered.Functions.Single(f => f.Symbol.Name == function).Block;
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
        => MainOf(Lowerer.Lower(AssertNoDiagnostics(InMain(body)))).Statements;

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
        Assert.All(diagnostics, d => Assert.Equal(DiagnosticDescriptors.Binder.UnreachableCode, d.Descriptor));

        var entry = Assert.IsType<BoundIfExpression>(Assert.IsType<BoundExpressionStatement>(LoweredMainOf(bound)[1]).Expression);
        var alternatives = Assert.IsType<BoundBinaryExpression>(entry.Condition);
        Assert.Equal(BoundBinaryOperatorKind.LogicalOr, alternatives.Operator.Kind);
        Assert.Equal(TypeSymbol.Bool, alternatives.Operator.LeftType);
        Assert.Equal(TypeSymbol.Bool, alternatives.Operator.RightType);
        Assert.IsType<BoundReturnExpression>(returnsFirst ? alternatives.Left : alternatives.Right);
    }

    [Theory]
    [InlineData("let s = \"a$missing\" + 1")]
    [InlineData("let s = \"a\" + missing + 1")]
    [InlineData("var s = \"a\"\ns += missing")]
    [InlineData("let s = \"a${U()}\"")]
    [InlineData("let s = \"a\" + U()")]
    [InlineData("var s = \"a\"\ns += U()")]
    public void TextOfAValueWithoutText_IsAnError(string body)
    {
        var (bound, diagnostics, _) = Analyze($$"""
            func U() { }
            func Main() {
                {{body}}
            }
            """);
        Assert.Single(diagnostics);

        var lowered = Lowerer.Lower(bound);
        Assert.Contains(LoweredTree.Nodes(lowered), node => node is BoundErrorExpression);
        Assert.DoesNotContain(LoweredTree.Nodes(lowered), node => node is BoundConcatenationExpression);
    }

    [Fact]
    public void PrintOfAnError_KeepsItUnconverted()
    {
        var (bound, diagnostics, _) = Analyze(InMain("Print(missing)"));
        Assert.Single(diagnostics);

        var call = Assert.IsType<BoundCallExpression>(Assert.IsType<BoundExpressionStatement>(LoweredMainOf(bound)[0]).Expression);
        Assert.IsType<BoundErrorExpression>(Assert.Single(call.Arguments));
    }

    /// <summary>
    /// Binds <paramref name="body"/> as Main's body once, and returns the initializer of
    /// its last declaration as bound and as lowered from that same tree.
    /// </summary>
    private static (BoundExpression Bound, BoundExpression Lowered) BoundAndLoweredLastInitializer(string body)
    {
        var program = AssertNoDiagnostics(InMain(body));
        var bound = Assert.IsType<BoundVariableDeclaration>(MainOf(program).Statements[^1]).Initializer;
        var lowered = Assert.IsType<BoundVariableDeclaration>(LoweredMainOf(program)[^2]).Initializer;
        return (Assert.IsAssignableFrom<BoundExpression>(bound), Assert.IsAssignableFrom<BoundExpression>(lowered));
    }

    private static IReadOnlyList<BoundStatement> LoweredMainOf(BoundProgram bound)
        => MainOf(Lowerer.Lower(bound)).Statements;

    private static VariableSymbol VariableOf(BoundExpression? expression)
        => Assert.IsType<BoundVariableExpression>(expression).Variable;

    /// <summary>
    /// Asserts that <paramref name="text"/> is <c>Convert.ToString(value, CultureInfo.InvariantCulture)</c>,
    /// and returns the value.
    /// </summary>
    private static BoundExpression ConvertedToText(BoundExpression text)
    {
        var call = Assert.IsType<BoundCallExpression>(text);
        Assert.Equal("Convert.ToString", call.Function.DisplayName);
        Assert.Equal(TypeSymbol.String, call.Type);
        Assert.Equal(2, call.Arguments.Count);
        AssertInvariantCulture(call.Arguments[1]);
        return call.Arguments[0];
    }

    private static void AssertInvariantCulture(BoundExpression provider)
    {
        var conversion = Assert.IsType<BoundConversionExpression>(provider);
        Assert.Equal("IFormatProvider", conversion.Type.Name);
        Assert.Equal("CultureInfo.get_InvariantCulture", Assert.IsType<BoundCallExpression>(conversion.Operand).Function.DisplayName);
    }

    /// <summary>
    /// Asserts that <paramref name="text"/> is a string with <paramref name="insteadOfNull"/> in place of null,
    /// and returns the string.
    /// </summary>
    private static BoundExpression InsteadOfNull(string insteadOfNull, BoundExpression? text)
    {
        var coalesce = Assert.IsType<BoundCoalesceExpression>(text);
        Assert.Equal(insteadOfNull, Assert.IsType<BoundLiteralExpression>(coalesce.Right).Value.BoxedValue);
        return coalesce.Left;
    }

    private static void AssertIncrement(BoundStatement statement)
    {
        var increment = Assert.IsType<BoundIncrementExpression>(Assert.IsType<BoundExpressionStatement>(statement).Expression);
        Assert.True(increment.IsPrefix);
        Assert.Equal(BoundUnaryOperatorKind.Increment, increment.Operator.Kind);
    }
}

using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Binding of static members of the expected type, written with a leading dot: where
/// their type comes from, which members they reach, and the overload that they choose.
/// </summary>
public sealed class BinderImplicitMemberTests
{
    private const string Functions = """
        func Two(day: DayOfWeek) { }
        func Two(name: String) { }
        func Same(a: Int16) { }
        func Same(a: UInt16) { }
        func One(day: DayOfWeek, n: Int) { }
        func Nothing() { }

        """;

    private const string SameCandidates = "\n3:6: Candidate: Same(a: Int16)\n4:6: Candidate: Same(a: UInt16)";

    /// <summary>
    /// Asserts that <paramref name="statement"/>, on line 8 of a program after <see cref="Functions"/>, has
    /// exactly the errors <paramref name="expected"/>.
    /// </summary>
    private static void AssertStatementErrors(string statement, params string[] expected)
        => AssertErrors($"{Functions}func F(d: DayOfWeek, c: Bool, n: Int) {{\n{statement}\n}}\nfunc Main() {{ }}", expected);

    [Fact]
    public void Constant_IsThatOfTheDeclaredType()
    {
        var initializer = BindLastInitializer("let d: DayOfWeek = .Friday");

        Assert.Equal("DayOfWeek", initializer.Type.Name);
        Assert.Equal("Friday", Assert.IsType<BoundFieldExpression>(initializer).Field.Name);
    }

    [Theory]
    [InlineData("let g: Guid = .Empty")]
    [InlineData("let v: Version = .Parse(\"1.2\")")]
    [InlineData("let s: String = .Empty")]
    [InlineData("let x: Double = .NaN")]
    [InlineData("let x: NInt = .Zero")]
    [InlineData("let t: DateTime = .Now")]
    [InlineData("let t: TimeSpan = (.FromTicks(5L))")]
    public void AnyStaticMemberOfTheTypeItself_CanBeUsed(string declaration)
    {
        var initializer = BindLastInitializer(declaration);

        Assert.IsNotType<BoundErrorExpression>(initializer);
    }

    [Theory]
    [InlineData("var x: DayOfWeek = .Monday; x = .Friday")]
    [InlineData("Print(d == .Monday); Print(.Monday != d)")]
    [InlineData("Print(d == (c ? .Monday : .Friday)); Print((if c { .Monday } else { d }) == d)")]
    [InlineData("Print(n == (c ? .MaxValue : 2.5))")]
    [InlineData("let x: DayOfWeek = c ? .Monday : if c { .Friday } else { when { else -> .Sunday } }")]
    [InlineData("Print(when d { .Saturday, .Sunday -> 0; else -> 8 })")]
    [InlineData("Print(when n { in .MinValue...0 -> 1; !in 5... .MaxValue -> 2; else -> 3 })")]
    [InlineData("for i: Int in .MinValue...0 { }")]
    [InlineData("One(.Monday, .MaxValue); One(n: .MaxValue, day: c ? .Monday : d)")]
    [InlineData("Print(\"abc\"[.Parse(\"1\")])")]
    [InlineData("let s: String = .Concat(.Empty, \"b\")")]
    public void Type_ComesFromThePlace(string statements)
        => AssertStatementErrors(statements);

    [Theory]
    [InlineData("func F(): DayOfWeek { return .Monday }")]
    [InlineData("func F(): DayOfWeek = .Monday")]
    [InlineData("func F(d: DayOfWeek = .Monday) { }")]
    [InlineData("let P: DayOfWeek = .Monday")]
    [InlineData("var P: DayOfWeek get() = .Monday")]
    [InlineData("class C(let D: DayOfWeek = .Monday) { var E: DayOfWeek = .Friday\n func Set() { self.E = .Sunday } }")]
    public void Type_ComesFromTheDeclaration(string declaration)
        => AssertNoDiagnostics($"{declaration}\nfunc Main() {{ }}");

    [Theory]
    [InlineData("let x = .Monday", "8:9", "Monday")]
    [InlineData(".Monday", "8:1", "Monday")]
    [InlineData("Print(.Monday)", "8:7", "Monday")]
    [InlineData("Print(\"${.Monday}\")", "8:10", "Monday")]
    [InlineData("let x: String = .Monday.ToString()", "8:17", "Monday")]
    [InlineData("let x: Int = .Parse(\"1\").CompareTo(2)", "8:14", "Parse")]
    [InlineData("let x: Int = .MaxValue + 1", "8:14", "MaxValue")]
    [InlineData("let x: Int = -.MaxValue", "8:15", "MaxValue")]
    [InlineData("var x = 1; x += .MaxValue", "8:17", "MaxValue")]
    [InlineData("var x = .A == .B", "8:9", "A")]
    [InlineData("let x = d ?? .Monday", "8:14", "Monday")]
    [InlineData("let x = c ? d : .Monday", "8:17", "Monday")]
    [InlineData("Print(Console.Out === .Null)", "8:23", "Null")]
    [InlineData("when .Monday { else -> 1 }", "8:6", "Monday")]
    [InlineData("when { .Monday -> 1 }", "8:8", "Monday")]
    [InlineData("if .Parse(\"true\") { }", "8:4", "Parse")]
    [InlineData("for i in .MinValue...0 { }", "8:10", "MinValue")]
    [InlineData("Int.TryParse(\"1\", &.Foo)", "8:20", "Foo")]
    [InlineData(".Monday = 1", "8:1", "Monday")]
    [InlineData(".Monday++", "8:1", "Monday")]
    [InlineData("return .Monday", "8:8", "Monday")]
    public void WithoutAKnownType_ItIsAnError(string statement, string position, string name)
        => AssertStatementErrors(statement, $"SILK2183 {position}: Nothing here says which type '.{name}' is a member of; write the type before the '.'");

    [Theory]
    [InlineData("let x: DayOfWeek = .Mondy", "SILK2065 8:21: The type 'DayOfWeek' has no member named 'Mondy'\n8:21: Did you mean 'Monday'?")]
    [InlineData("let x: Any = .Monday", "SILK2065 8:15: The type 'Any' has no member named 'Monday'")]
    [InlineData("let x: Int = .init(5)", "SILK2065 8:15: The type 'Int' has no member named 'init'")]
    [InlineData("let x: Int = .self", "SILK2065 8:15: The type 'Int' has no member named 'self'")]
    [InlineData("let x: String = .Length", "SILK2067 8:18: 'String.Length' is not static; use it through a value of type 'String'")]
    [InlineData("let x: String = .ToString()", "SILK2067 8:18: 'String.ToString' is not static; use it through a value of type 'String'")]
    [InlineData("let x: Int = .MaxValue()", "SILK2058 8:15: 'MaxValue' is a constant of type 'Int' and cannot be called")]
    [InlineData("when d { .Foo -> 1 }", "SILK2065 8:11: The type 'DayOfWeek' has no member named 'Foo'")]
    [InlineData("One(.Mondy, 1)", "SILK2065 8:6: The type 'DayOfWeek' has no member named 'Mondy'\n8:6: Did you mean 'Monday'?")]
    public void MemberThatTheTypeDoesNotHave_IsAnError(string statement, string expected)
        => AssertStatementErrors(statement, expected);

    [Theory]
    [InlineData("let x: Double = .Sign(1.5)", "Double.Sign", "Int", "8:18")]
    [InlineData("let x: Double = .Sign(c ? 1.5 : 2.5)", "Double.Sign", "Int", "8:18")]
    public void MemberOfATypeThatConverts_AsksForTheType(string statement, string member, string type, string position)
        => AssertStatementErrors(statement,
            $"SILK2184 {position}: '{member}' has type '{type}', and only a member of type '{member[..member.IndexOf('.', StringComparison.Ordinal)]}' can be used here without its type; write the type before the '.'");

    [Fact]
    public void MemberThatMayBeNull_AsksForTheType() => AssertErrors(
        "import System.Reflection.Assembly\nfunc Main() { let x: Assembly? = .GetEntryAssembly() }",
        "SILK2184 2:35: 'Assembly.GetEntryAssembly' has type 'Assembly?', and only a member of type 'Assembly' can be used here without its type; write the type before the '.'");

    [Fact]
    public void MemberOfAnotherType_HasNoAdviceWhereParametersHideTheType() => AssertErrors(
        "func F(Double: Int, System: Int) { let x: Double = .Sign(1.5) }\nfunc Main() { }",
        "SILK2184 1:53: 'Double.Sign' has type 'Int', and only a member of type 'Double' can be used here without its type");

    [Theory]
    [InlineData("let x: DateTime = .DaysInMonth(2024, 2)", "Int", "DateTime", "8:20")]
    [InlineData("let x: TimeSpan = .TicksPerDay", "Long", "TimeSpan", "8:20")]
    [InlineData("let x: Bool = .TrueString", "String", "Bool", "8:16")]
    public void MemberOfATypeThatDoesNotConvert_IsAsWrongAsWithItsType(string statement, string type, string expected, string position)
        => AssertStatementErrors(statement, $"SILK2009 {position}: Cannot convert type '{type}' to '{expected}'");

    [Fact]
    public void NestedType_IsNoMemberOfTheTypeAroundIt() => AssertErrors("""
        class Outer { class Inner }
        func Main() {
            let a: Outer = .Inner
            let b: Outer = .Inner()
        }
        """,
        "SILK2064 3:21: 'Outer.Inner' is a type and cannot be used as a value",
        "SILK2009 4:21: Cannot convert type 'Inner' to 'Outer'");

    [Theory]
    [InlineData("Two(.Monday)", "DayOfWeek")]
    [InlineData("Two(.Empty)", "String")]
    [InlineData("Two(c ? .Monday : d)", "DayOfWeek")]
    [InlineData("Two(c ? \"a\" : .Empty)", "String")]
    [InlineData("Two(.Concat(\"a\", \"b\"))", "String")]
    public void Overload_FitsWhenItsParameterTypeHasTheMember(string call, string parameterType)
    {
        var program = AssertNoDiagnostics($"{Functions}func Main() {{ let c = true; let d = DayOfWeek.Friday; {call} }}");

        var statement = Assert.IsType<BoundExpressionStatement>(MainOf(program).Statements[^1]);
        var function = Assert.IsType<BoundCallExpression>(statement.Expression).Function;
        Assert.Equal(parameterType, Assert.Single(function.Parameters).Type.Name);
    }

    [Fact]
    public void Overload_WithTheMoreSpecificParameterWins()
    {
        // Int converts to Long and to Double, and not the reverse.
        var program = AssertNoDiagnostics("""
            func F(n: Double) { }
            func F(n: Long) { }
            func F(n: Int) { }
            func F(n: Any) { }
            func Main() { F(.MaxValue) }
            """);

        var statement = Assert.IsType<BoundExpressionStatement>(Assert.Single(MainOf(program).Statements));
        Assert.Equal(TypeSymbol.Int, Assert.Single(Assert.IsType<BoundCallExpression>(statement.Expression).Function.Parameters).Type);
    }

    [Fact]
    public void Overload_WithANullableTypeIsCloserThanASupertype()
        => AssertNoDiagnostics("""
            func F(b: Bool?): Int = 1
            func F(x: Any): String = ""
            func Main() { let n: Int = F(.Equals(1, 2)); let m: Int = F(n > 0 ? .Equals(1, 2) : true) }
            """);

    [Fact]
    public void CallNoOverloadFits_IsReportedOnce()
    {
        const string Candidates = "\n1:6: Candidate: Two(day: DayOfWeek)\n2:6: Candidate: Two(name: String)";
        AssertStatementErrors("Two(.Mondy)", $"SILK2055 8:1: No overload of 'Two' accepts these arguments{Candidates}");
        AssertStatementErrors("Two(c ? .Monday : 5)", $"SILK2055 8:1: No overload of 'Two' accepts these arguments{Candidates}");
        AssertStatementErrors("Two(.Monday, 1)", $"SILK2055 8:1: No overload of 'Two' accepts these arguments{Candidates}");
    }

    [Fact]
    public void CallThatSeveralOverloadsFit_IsAmbiguous() => AssertStatementErrors(
        "Same(.MaxValue)",
        $"SILK2056 8:1: The call to 'Same' is ambiguous between 2 overloads{SameCandidates}");

    [Fact]
    public void ArgumentsOfTheMemberInAnAmbiguousCall_AreReportedOnlyForTheirOwnErrors()
    {
        const string Ambiguous = $"SILK2056 8:1: The call to 'Same' is ambiguous between 2 overloads{SameCandidates}";
        AssertStatementErrors("Same(.Parse(1, 2, 3, 4, 5))", Ambiguous);
        AssertStatementErrors("Same(c ? .MaxValue : .Parse(true))", Ambiguous);
        AssertStatementErrors("Same(.Parse(missing))", Ambiguous, "SILK2001 8:13: The name 'missing' does not exist in the current context");
    }

    [Theory]
    [InlineData("Same(.Parse)")]
    [InlineData("Same(.MaxValue())")]
    public void OverloadDoesNotFit_WhenAMethodIsNotCalledOrAConstantIs(string call)
        => AssertStatementErrors(call, $"SILK2055 8:1: No overload of 'Same' accepts these arguments{SameCandidates}");

    [Theory]
    [InlineData("F(.Parse(\"1.2\"))", "Version")]
    [InlineData("F(.MaxValue)", "Int")]
    public void MethodThatNoProgramCanUse_MakesNoOverloadFit(string call, string parameterType)
    {
        // Every enum inherits the generic 'Enum.Parse'.
        var program = AssertNoDiagnostics($$"""
            func F(a: DayOfWeek) { }
            func F(a: {{parameterType}}) { }
            func Main() { {{call}} }
            """);

        var statement = Assert.IsType<BoundExpressionStatement>(Assert.Single(MainOf(program).Statements));
        Assert.Equal(parameterType, Assert.Single(Assert.IsType<BoundCallExpression>(statement.Expression).Function.Parameters).Type.Name);
    }

    [Theory]
    [InlineData("missing = .Foo(gone)", "SILK2001 8:1: The name 'missing' does not exist in the current context", "SILK2001 8:16: The name 'gone' does not exist in the current context")]
    [InlineData("missing = .Monday", "SILK2001 8:1: The name 'missing' does not exist in the current context")]
    [InlineData("let x: Unknown = .Monday", "SILK2014 8:8: The type 'Unknown' could not be found")]
    [InlineData("Print(missing == .Monday)", "SILK2001 8:7: The name 'missing' does not exist in the current context")]
    [InlineData("when missing { .Monday -> 1 }", "SILK2001 8:6: The name 'missing' does not exist in the current context")]
    [InlineData("Print(Nothing() == .Monday)", "SILK2016 8:7: An expression of type 'Unit' does not produce a value")]
    [InlineData("Print(.Monday == Nothing())", "SILK2016 8:18: An expression of type 'Unit' does not produce a value")]
    [InlineData("One(.Monday, 1, .Foo)", "SILK2006 8:17: Too many arguments for 'One': it takes 2")]
    [InlineData("for i: String in .Foo...0 { }", "SILK2037 8:8: The bounds of a range must be integers, not 'String'")]
    [InlineData("let x: Int = .Parse(missing)", "SILK2001 8:21: The name 'missing' does not exist in the current context")]
    public void EarlierError_IsTheOnlyOne(string statement, params string[] expected)
        => AssertStatementErrors(statement, expected);

    [Fact]
    public void TypeWithMembersThatAreNotKnown_ReportsNothingMore() => AssertErrors("""
        class C : Missing
        func F(c: C) { }
        func F(n: Int) { }
        func Main() {
            let a: C = .Foo
            F(.Foo)
        }
        """, "SILK2014 1:11: The type 'Missing' could not be found");

    [Fact]
    public void ValueOfAConstructorsReturn_IsNotReportedToo() => AssertErrors("""
        class C { init() { return .Foo } }
        func Main() { }
        """, "SILK2147 1:27: A constructor cannot return a value");
}

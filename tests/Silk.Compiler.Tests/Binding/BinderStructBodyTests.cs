using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Properties, <c>init</c> blocks and constructors in the body of a struct: what they may change
/// (rules 4.4 and 4.22.2), and how code uses the properties (rule 4.4.2.2).
/// </summary>
public sealed class BinderStructBodyTests
{
    private const string LetReason = "because 'l' is declared with 'let'; declare it with 'var' to allow changes";
    private const string NotMutating = "is not 'mutating'; mark it 'mutating' to allow changes";

    /// <summary>
    /// The start of a struct with properties of several kinds and a <c>mutating</c> method. What follows is on line 10.
    /// </summary>
    private const string Members = """
        struct Inner(var N: Int) { mutating func Up() { N++ } }
        struct S(var X: Int, var In: Inner) {
        var Y: Int = 1
        var Quiet: Int
        get() = X set(v) { Print(v) }
        var Loud: Int
        get() = X mutating set(v) { X = v }
        mutating func M() { X++ }

        """;

    private static StructSymbol BindStruct(string source)
        => Assert.IsType<StructSymbol>(Assert.Single(AssertNoDiagnostics($"{source}\nfunc Main() {{ }}").Types).Symbol);

    [Theory]
    [InlineData("var P: Int = 1", true)]
    [InlineData("var P: Int = 1\nprivate set", true)]
    [InlineData("var P: Int = 1\nmutating set", true)]
    [InlineData("var P: Int = 1\nget() = field", true)]
    [InlineData("var P: Int = 1\nset(v) { Print(field + v) }", false)]
    [InlineData("var P: Int = 1\nmutating set(v) { Print(field + v) }", true)]
    [InlineData("var P: Int\nget() = 1", false)]
    [InlineData("var P: Int\nget() = 1\nset(v) { }", false)]
    [InlineData("let P: Int = 1", false)]
    public void Struct_IsReadOnly_UnlessASetterIsMutating(string property, bool isMutating)
    {
        var type = BindStruct($"struct S {{\n{property}\n}}");

        var symbol = Assert.Single(type.Properties);
        Assert.Equal(isMutating, symbol.HasMutatingSetter);
        Assert.Equal(isMutating, symbol.Setter?.IsMutating ?? false);
        Assert.False(symbol.Getter.IsMutating);
        Assert.Equal(!isMutating, type.IsReadOnly);
    }

    [Theory]
    [InlineData("struct S(let X: Int)", Visibility.Public, "X")]
    [InlineData("struct S(private let X: Int, let Y: Int)", Visibility.Private, "X", "Y")]
    [InlineData("struct S(internal let X: Int, let Y: Int)", Visibility.Internal, "X", "Y")]
    [InlineData("struct S(internal let X: Int, private let Y: Int)", Visibility.Private, "X", "Y")]
    [InlineData("struct S(let X: Int, y: Int) {\nprivate let Z: Int = y }", Visibility.Public, "X")]
    [InlineData("struct S {\nprivate let X: Int = 1 }", Visibility.Public)]
    [InlineData("struct S {\nprivate init(x: Int) { X = x }\nlet X: Int }", Visibility.Public)]
    public void Copy_ReplacesThePropertiesOfThePrimaryConstructor_AndIsAsVisibleAsTheLeastVisible(
        string source, object visibility, params string[] parameters)
    {
        var copy = BindStruct(source).CopyMethod;

        Assert.Equal(visibility, copy.Visibility);
        Assert.Equal(parameters, copy.Parameters.Select(static parameter => parameter.Name));
    }

    [Fact]
    public void HiddenCopy_IsUsedInTheStruct_AndNowhereElse()
        => AssertErrors(
            """
            struct S(private let X: Int) { func Same(other: S): S = other.Copy(X: 1) }
            struct T(private let X: Int) { func Copy(n: Int, m: Int): Int = n + m }
            func F(s: S, t: T) { s.Copy(); s.Copy(X: 1); s.Copy; t.Copy(1, 2); s.Same(s) }
            func Main() { }
            """,
            "SILK2066 3:24: 'Copy' is private and cannot be used here",
            "SILK2066 3:34: 'Copy' is private and cannot be used here",
            "SILK2066 3:48: 'Copy' is private and cannot be used here");

    /// <summary>
    /// In the body of the struct a property without custom accessors is its backing field, on every
    /// value of the struct (rule 4.4.2.2).
    /// </summary>
    [Theory]
    [InlineData("Y", nameof(BackingFieldSymbol))]
    [InlineData("other.Y", nameof(BackingFieldSymbol))]
    [InlineData("Quiet", nameof(AccessorSymbol))]
    [InlineData("other.Loud", nameof(AccessorSymbol))]
    public void PropertyInTheBody_IsItsBackingField_UnlessItHasACustomAccessor(string read, string expected)
    {
        var program = AssertNoDiagnostics($"{Members}func F(other: S): Int = {read}\n}}\nfunc Main() {{ }}");

        var body = program.Functions.Single(static function => function.Symbol.Name == "F").Block;
        var value = Assert.IsType<BoundReturnExpression>(Assert.IsType<BoundExpressionStatement>(Assert.Single(body.Statements)).Expression).Value;
        Assert.Equal(expected, value switch
        {
            BoundFieldExpression { Field: var field } => field.GetType().Name,
            BoundCallExpression { Function: var function } => function.GetType().Name,
            _ => null,
        });
    }

    [Theory]
    [InlineData("X = 1", 9)]
    [InlineData("self.Y += 1", 14)]
    [InlineData("In.N = 1", 12)]
    [InlineData("In.Up()", 12)]
    [InlineData("M()", 9)]
    [InlineData("self = S(1, In)", 9)]
    [InlineData("Loud = 1", 9)]
    [InlineData("Loud++", 9)]
    [InlineData("field = 1", 9)]
    [InlineData("field += 1", 9)]
    public void ChangeInAnAccessor_IsAnErrorOfTheGetter_OrOfTheSetterWithoutMutating(string change, int column)
    {
        AssertErrors(
            $"{Members}var P: Int = 1\nget() {{ {change}; return field }} }}\nfunc Main() {{ }}",
            $"SILK2165 10:{column}: The getter of 'P' cannot change the struct");
        // It is one error for each setter, however often it changes the struct.
        AssertErrors(
            $"{Members}var P: Int = 1\n  private set(v) {{ {change}; {change} }} }}\nfunc Main() {{ }}",
            "SILK2164 10:11: The setter of 'P' changes the struct; mark it 'mutating'");
        AssertNoDiagnostics($"{Members}var P: Int = 1\nmutating set(v) {{ {change}; {change} }} }}\nfunc Main() {{ }}");
        AssertNoDiagnostics($"{Members}mutating func F() {{ {(change.StartsWith("field", StringComparison.Ordinal) ? "" : change)} }} }}\nfunc Main() {{ }}");
    }

    [Theory]
    [InlineData("field.N = 1")]
    [InlineData("field.Up()")]
    [InlineData("field.N++")]
    public void ChangeOfAStructInField_IsAChangeOfTheStruct(string change)
    {
        AssertErrors(
            $"{Members}var P: Inner = Inner(1)\nget() {{ {change}; return field }}\nset(v) {{ {change} }} }}\nfunc Main() {{ }}",
            "SILK2165 10:15: The getter of 'P' cannot change the struct",
            "SILK2164 11:1: The setter of 'P' changes the struct; mark it 'mutating'");
        AssertNoDiagnostics($"{Members}var P: Inner = Inner(1)\nmutating set(v) {{ {change} }} }}\nfunc Main() {{ }}");
    }

    [Fact]
    public void ReadsAndSettersThatChangeNothing_AreAllowedInEveryAccessor()
        => AssertNoDiagnostics($$"""
            {{Members}}var P: Int
            get() { var copy = self; copy.X = 1; copy.Loud = 2; copy.In.Up(); Quiet = 3; return copy.X }
            set(v) { var copy = In; copy.Up(); self.Quiet += v }
            func F(n: Int = P) { Quiet++; P = n } }
            func Main() { }
            """);

    [Theory]
    [InlineData("l.Loud = 1", "SILK2087 13:3: Cannot change 'Loud' because 'l' is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("p.Loud = 1", "SILK2087 13:3: Cannot change 'Loud' because 'p' is a parameter; copy it into a 'var' first")]
    [InlineData("Make().Loud++", "SILK2087 13:8: Cannot change 'Loud' because it belongs to a copy returned by a call")]
    [InlineData("l.Quiet = 1")]
    [InlineData("p.Quiet += 1")]
    [InlineData("Make().Quiet++")]
    [InlineData("(l).Quiet = 1")]
    [InlineData("var v = p; v.Loud = 1; v.Quiet = 1")]
    public void MutatingSetter_NeedsAStructThatMayChange_AndAnotherDoesNot(string statement, params string[] errors)
        => AssertErrors($"{Members}}}\nfunc Make(): S = S(1, Inner(1))\nfunc F(p: S) {{\nlet l = p\n{statement} }}\nfunc Main() {{ }}", errors);

    [Fact]
    public void PropertiesOfTheBody_FollowTheRulesOfTheConstructors()
        => AssertErrors(
            """
            struct S(var X: Int) {
            var Y: Int = 1
            let Z: Int = 2
            func F() { Y = 1; self.Y++ }
            mutating func G() { Y = 1; Z = 1 }
            }
            func F(p: S) { let l = p; l.Y = 1; var v = p; v.Y = 1; v.Z = 1 }
            func Main() { }
            """,
            $"SILK2087 4:12: Cannot change 'Y' because 'S.F' {NotMutating}",
            $"SILK2087 4:24: Cannot change 'Y' because 'S.F' {NotMutating}",
            "SILK2022 5:28: Cannot assign to 'Z' because it is declared with 'let'; declare it with 'var' to allow changes",
            $"SILK2087 7:29: Cannot change 'Y' {LetReason}",
            "SILK2022 7:58: Cannot assign to 'Z' because it is declared with 'let'; declare it with 'var' to allow changes");

    /// <summary>
    /// A copy is stored back through the setter of each property, until one that does not change its struct.
    /// </summary>
    [Fact]
    public void StructInAProperty_MayChange_WhereItsSetterCanBeUsed()
        => AssertErrors(
            """
            struct Inner(var N: Int)
            struct S(var X: Inner) {
            var Quiet: Inner
            get() = X
            set(v) { Print(v) }
            var Loud: Inner
            get() = X
            mutating set(v) { X = v }
            var Fixed: Inner
            get() = X
            }
            func F(p: S) { p.Quiet.N = 1; p.Loud.N = 1; p.Fixed.N = 1; var v = p; v.Loud.N = 1; v.Fixed.N = 1 }
            func Main() { }
            """,
            "SILK2087 12:38: Cannot change 'N' because 'p' is a parameter; copy it into a 'var' first",
            "SILK2087 12:53: Cannot change 'N' because 'p' is a parameter; copy it into a 'var' first",
            "SILK2087 12:93: Cannot change 'N' because property 'Fixed' has no setter");

    [Theory]
    [InlineData("init { self = S(1) }", "SILK2166 2:8")]
    [InlineData("init { X = 2; self = S(1) }", "SILK2166 2:15")]
    [InlineData("init { self += 1 }", "SILK2166 2:8")]
    [InlineData("init(a: String) : self(1) { self = S(2) }", "SILK2166 2:29")]
    [InlineData("let Y: Int = if true { self = S(1); 1 } else { 2 }", "SILK2166 2:24")]
    public void AssignmentOfSelf_DuringConstruction_IsAnError(string member, string error)
        => AssertErrors(
            $"struct S(var X: Int) {{\n{member} }}\nfunc Main() {{ }}",
            // 'Y' has its value from this very initializer.
            $"{error}: Cannot assign to 'self' during construction{(member.StartsWith("let", StringComparison.Ordinal) ? "" : "; assign its properties instead")}");

    [Fact]
    public void Construction_MayChangeTheStruct()
        => AssertNoDiagnostics("""
            struct Inner(var N: Int) { mutating func Up() { N++ } }
            struct S(var X: Int, var In: Inner) {
            init { X += 1; self.In.N = 2; In.Up(); Up(); Loud = 1; self.Loud++ }
            var Loud: Int
            get() = X mutating set(v) { X = v }
            init(n: Int) : self(n, Inner(n)) { X = 1; Up(); Loud = 2 }
            mutating func Up() { X++ }
            }
            func Main() { }
            """);

    [Theory]
    [InlineData("let P = \"a b\".Split(\" \")", "2:5")]
    [InlineData("private var P = \"a b\".Split(\" \")\nget() = field", "2:13")]
    public void ArrayProperty_IsNotYetSupported_AndItsUsesReportNothing(string property, string position)
        => AssertErrors(
            $"struct S {{\n{property}\nfunc F(): Int = P.Length + self.P[0] }}\nstruct T(let A: S)\nfunc Main() {{ S() == S(); Print(T(S())) }}",
            $"SILK2015 {position}: An array property in a struct body is not yet supported by the compiler");

    [Fact]
    public void ArrayProperty_OfAClass_IsNotCompared()
        => AssertErrors(
            "class C { let P = \"a b\".Split(\" \") }\nfunc F(c: C, d: C): Int { c.P == d.P; c.P != d.P; return c.P.Length }\nfunc Main() { }",
            "SILK2015 2:31: Comparing arrays with '==' is not yet supported by the compiler",
            "SILK2015 2:43: Comparing arrays with '!=' is not yet supported by the compiler");

    [Fact]
    public void StoredPropertiesOfTheBody_CanMakeAStructContainItself()
        => AssertErrors(
            """
            struct A { let P: A = A() }
            struct B(let N: Int) { let P = Make() }
            struct C { let Q: B = B(1) }
            struct D { let Computed: Int = 1
            var P: D
            get() = D() }
            func Make() = C()
            func Main() { }
            """,
            "SILK2108 1:16: Struct 'A' contains itself: A -> A; use a class for a recursive structure",
            "SILK2108 2:28: Struct 'B' contains itself: B -> C -> B; use a class for a recursive structure",
            "SILK2108 3:16: Struct 'C' contains itself: C -> B -> C; use a class for a recursive structure");

    [Theory]
    [InlineData("mutating func F() { }", "2:1")]
    [InlineData("mutating init() { }", "2:1")]
    [InlineData("mutating init { }", "2:1")]
    [InlineData("mutating var P: Int = 1", "2:1")]
    [InlineData("var P: Int = 1\nmutating set", "3:1")]
    [InlineData("var P: Int = 1\nprivate mutating set(v) { field = v }", "3:9")]
    public void Mutating_OnAMemberOfAClass_IsAnError(string member, string position)
        => AssertErrors($"class C {{\n{member} }}\nfunc Main() {{ }}", $"SILK2061 {position}: 'mutating' applies only to struct members");
}

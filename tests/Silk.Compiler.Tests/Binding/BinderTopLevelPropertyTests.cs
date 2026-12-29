using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The properties that the top level declares: their symbols, what their initializers
/// can name, and the errors about them.
/// </summary>
public sealed class BinderTopLevelPropertyTests
{
    [Fact]
    public void Property_IsStatic_AndInternalUnlessItSaysOtherwise()
    {
        var program = AssertNoDiagnostics("""
            let A = 1
            private var B: Long = 2
            public var C: Int = 3
                private set
            var D: Int
                get() = A
            func Main() { }
            """);

        Assert.Equal(
            [
                ("A", TypeSymbol.Int, Visibility.Internal, Visibility.Internal, true),
                ("B", TypeSymbol.Long, Visibility.Private, Visibility.Private, true),
                ("C", TypeSymbol.Int, Visibility.Public, Visibility.Private, true),
                ("D", TypeSymbol.Int, Visibility.Internal, Visibility.Internal, false),
            ],
            program.Properties.Symbols.Select(static property
                => (property.Name, property.Type, property.Visibility, property.SetterVisibility, property.HasBackingField)));
        Assert.All(program.Properties.Symbols, static property => Assert.True(property is { IsStatic: true, DeclaringType: null, Getter.EnclosingType: null }));
    }

    [Fact]
    public void Initializers_AreStoredInTheStaticFields_InSourceOrder()
    {
        var program = AssertNoDiagnostics("var A = 2L\nfunc F() { }\nlet B: Long = 1\nvar C: Int get() = 1\nfunc Main() { }");

        Assert.Equal(
            ["<A>k__BackingField", "<B>k__BackingField"],
            program.Properties.Initializers.Statements.Select(static statement =>
            {
                var store = Assert.IsType<BoundFieldAssignmentStatement>(statement);
                Assert.Null(store.Receiver);
                Assert.Equal(TypeSymbol.Long, store.Value.Type);
                return Assert.IsType<BackingFieldSymbol>(store.Field).Name;
            }));
    }

    [Fact]
    public void Uses_CallTheAccessorsWithoutAReceiver_AndFieldIsTheStaticField()
    {
        var program = AssertNoDiagnostics("""
            var A: Int = 1
                get() = field
            func Main() { A = 2 }
            """);

        Assert.Equal(["get_A", "Main"], program.Functions.Select(static function => function.Symbol.Name));
        var returned = Assert.IsType<BoundReturnExpression>(Assert.IsType<BoundExpressionStatement>(Assert.Single(program.Functions[0].Statements)).Expression);
        Assert.Null(Assert.IsType<BoundFieldExpression>(returned.Value).Receiver);
        var call = Assert.IsType<BoundCallExpression>(Assert.IsType<BoundExpressionStatement>(Assert.Single(MainOf(program).Statements)).Expression);
        Assert.Equal(("set_A", null), (call.Function.Name, call.Receiver));
    }

    [Theory]
    [InlineData("let P: Int", "SILK2175 1:5: Top-level property 'P' must have an initializer")]
    [InlineData("var P: Int get", "SILK2175 1:5: Top-level property 'P' must have an initializer")]
    [InlineData("var P: Int set(v) { field = v }", "SILK2175 1:5: Top-level property 'P' must have an initializer")]
    [InlineData("let P", "SILK2130 1:5: Property 'P' must have a type annotation because it has no initializer")]
    [InlineData("var P: Int = 1 get() = 2", "SILK2136 1:14: Property 'P' cannot have an initializer because it has no backing field")]
    [InlineData("let P: Int = if true { return } else { 1 }", "SILK2145 1:24: 'return' is not allowed in a property initializer")]
    [InlineData("let P: Int = 3000000000", "SILK2012 1:14: Integer literal '3000000000' is out of range for type 'Int'")]
    [InlineData("let P = Print(1)", "SILK2133 1:5: Property 'P' cannot have type 'Unit'")]
    [InlineData("let P: Int = self", "SILK2101 1:14: 'self' can be used only in a member of a type")]
    [InlineData("var P: Int by Q", "SILK2015 1:12: A delegated property ('by') is not yet supported by the compiler")]
    [InlineData("protected let P = 1", "SILK2112 1:1: 'protected' applies only to members of a class")]
    [InlineData("var P: Int = 1 protected set", "SILK2112 1:16: 'protected' applies only to members of a class")]
    [InlineData("var P: Int = 1 internal set", "SILK2161 1:16: The setter of 'P' must be less visible than the property, which is 'internal', or have no visibility of its own; remove 'internal'")]
    [InlineData("const let P = 1", "SILK2015 1:1: The modifier 'const' is not yet supported by the compiler")]
    [InlineData("mutating var P = 1", "SILK2061 1:1: 'mutating' applies only to struct members")]
    [InlineData("var P: Int = 1 mutating set", "SILK2061 1:16: 'mutating' applies only to struct members")]
    [InlineData("open let P = 1", "SILK2109 1:1: 'open' does not apply to a property")]
    [InlineData("final let P = 1", "SILK2109 1:1: 'final' does not apply to a property")]
    [InlineData("override let P = 1", "SILK2109 1:1: 'override' does not apply to a property")]
    [InlineData("abstract let P: Int", "SILK2109 1:1: 'abstract' does not apply to a property")]
    [InlineData("public private let P = 1", "SILK2162 1:8: 'public' and 'private' cannot be combined")]
    [InlineData("var P: Int = 1 private get", "SILK2109 1:16: 'private' does not apply to a getter")]
    public void InvalidForm_IsReportedOnce_AndNotAtTheUsesOfTheProperty(string property, string error)
        => AssertErrors($"{property}\nclass C {{ func F(): Int = P }}\nfunc Main() {{ let n: Int = P }}", error);

    [Theory]
    [InlineData("let P = 1\nvar P = \"\"", "SILK2003 2:5: A symbol named 'P' is already defined in this scope")]
    [InlineData("let P = 1\nfunc P() { }", "SILK2003 2:6: A symbol named 'P' is already defined in this scope")]
    [InlineData("func P() { }\nlet P = 1", "SILK2003 2:5: A symbol named 'P' is already defined in this scope")]
    [InlineData("func P() { }\nfunc P(n: Int) { }\nlet P = 1", "SILK2003 3:5: A symbol named 'P' is already defined in this scope")]
    [InlineData("class P\nfunc P(n: Int) { }\nlet P = 1", "SILK2003 3:5: A symbol named 'P' is already defined in this scope")]
    [InlineData("func get_P(): Int = 1\nlet P = 1", "SILK2103 1:6: Function 'get_P' has the same signature as an accessor of property 'P'")]
    [InlineData("var P: Int = 1\nfunc set_P(n: Int) { }", "SILK2103 2:6: Function 'set_P' has the same signature as an accessor of property 'P'")]
    [InlineData("var P = 1\nfunc set_P(n: Int) { }", "SILK2103 2:6: Function 'set_P' has the same signature as an accessor of property 'P'")]
    public void NameThatIsTaken_IsReportedAtTheSecond_AndNotAtItsUses(string declarations, string error)
        => AssertErrors($"{declarations}\nfunc Main() {{ let n = P }}", error);

    [Theory]
    [InlineData("let P = 1\nfunc P(n: Int): String = \"\"", "2:6")]
    [InlineData("func P(n: Int): String = \"\"\nlet P = 1", "2:5")]
    public void FunctionWithTheNameOfAProperty_CanStillBeCalled(string declarations, string position)
        => AssertErrors(
            $"{declarations}\nfunc Main() {{ let text: String = P(1) }}",
            $"SILK2003 {position}: A symbol named 'P' is already defined in this scope");

    [Theory]
    [InlineData("class P\nlet P = 1")]
    [InlineData("let P = 1\nstruct P(let X: Int)")]
    [InlineData("let P = 1\nfunc get_P(n: Int) { }\nfunc set_P(n: Int) { }")]
    [InlineData("var P = 1\nfunc set_P(n: String) { }")]
    [InlineData("let P = 1\nclass C { func P(): Int = 1 }")]
    [InlineData("let P = 1\nlet Print = 2")]
    public void NameThatIsFree_IsNotReported(string declarations)
        => AssertNoDiagnostics($"{declarations}\nfunc Main() {{ Print(P) }}");

    [Theory]
    [InlineData("let A: Int = A", "1:14", "A")]
    [InlineData("let A = B\nlet B = 1", "1:9", "B", "2:5")]
    [InlineData("let A = B\nlet B: Int = A", "1:9", "B")]
    [InlineData("let A = B\nlet C = A\nlet B: Int = F()\nfunc F(): Int = C", "1:9", "B")]
    [InlineData("let A = \"$B\"\nlet B = 1", "1:10", "B", "2:5")]
    [InlineData("let A = B.Length\nlet B = \"b\"", "1:9", "B", "2:5")]
    [InlineData("let A = if true { 1 } else { B }\nlet B = 1", "1:30", "B", "2:5")]
    [InlineData("let A = if true { B = 2; 1 } else { 2 }\nvar B = 1", "1:19", "B", "2:5")]
    [InlineData("let A = B\nvar B: Int = 1\nget() = field + 1", "1:9", "B", "2:5")]
    [InlineData("let A = F(B)\nfunc F(n: Int): Int = n\nfunc F(n: Long): Long = n\nlet B = 1", "1:11", "B", "4:5")]
    public void InitializerThatNamesItselfOrALaterStoredProperty_IsReportedAtTheName(string declarations, string position, string name, string? advice = null)
        => AssertErrors(
            $"{declarations}\nfunc Main() {{ let n = A }}",
            $"SILK2176 {position}: '{name}' cannot be used in this initializer because it is not initialized yet{(advice is null ? "" : $"\n{advice}: declare 'B' above 'A'")}");

    [Theory]
    [InlineData("let B = 1\nlet A = B")]
    [InlineData("let A = F()\nfunc F(): Int = B\nlet B = 1")]
    [InlineData("let A = B\nvar B: Int\nget() = C\nlet C = 1")]
    [InlineData("let A = C().N\nclass C { let N = B }\nlet B = 1")]
    [InlineData("let A = if true { let B = 2; B } else { 1 }\nlet B = 1")]
    [InlineData("let A: Int = 1\nget() = field + B\nlet B = 1")]
    public void InitializerOrOtherCode_CanReachALaterProperty_WhereItDoesNotNameOne(string declarations)
        => AssertErrorsBesideWarnings($"{declarations}\nfunc Main() {{ Print(A) }}");

    /// <summary>
    /// A property that is reported itself, and may get its value in another way than it says, is not
    /// reported again where an initializer uses it too early.
    /// </summary>
    [Theory]
    [InlineData("var B: Int by Q", "SILK2015 2:12: A delegated property ('by') is not yet supported by the compiler")]
    [InlineData("const let B = 1", "SILK2015 2:1: The modifier 'const' is not yet supported by the compiler")]
    [InlineData("let B: Int", "SILK2175 2:5: Top-level property 'B' must have an initializer")]
    [InlineData("let B", "SILK2130 2:5: Property 'B' must have a type annotation because it has no initializer")]
    public void InitializerThatNamesALaterPropertyWithAnError_IsNotReported(string later, string error)
        => AssertErrors($"let A = B\n{later}\nfunc Main() {{ }}", error);

    /// <summary>
    /// If only a member that failed to parse has the name, its uses in a nested class report nothing more.
    /// </summary>
    [Theory]
    [InlineData("func F(): String = P")]
    [InlineData("func F() { P = \"x\" }")]
    [InlineData("func F() { P.Foo() }")]
    [InlineData("func F() { P() }")]
    [InlineData("func F() { Int.TryParse(\"1\", &P) }")]
    [InlineData("let N: String = P")]
    public void NameThatOnlyAFailedMemberHas_IsNotReported(string member)
        => AssertOnlySyntaxErrors($"class O {{\nlet P = )\nclass I {{\n{member}\n}}\n}}\nfunc Main() {{ }}");

    /// <summary>
    /// What a use has whatever the name means is still reported. A function is no value.
    /// </summary>
    [Theory]
    [InlineData("P(Wrong)", "", "SILK2001 4:14: The name 'Wrong' does not exist in the current context")]
    [InlineData("P.Foo(Wrong)", "func P() { }", "SILK2001 4:18: The name 'Wrong' does not exist in the current context")]
    [InlineData("P.Foo", "func P() { }")]
    public void NameThatNoValueOrTypeButAFailedMemberHas_IsUnknown(string use, string further, params string[] errors)
        => AssertErrors(
            $"class O {{\nlet P: Nope = 1\nclass I {{\nfunc F() {{ {use} }}\n}}\n}}\n{further}\nfunc Main() {{ }}",
            [.. errors, "SILK2014 2:8: The type 'Nope' could not be found"]);

    [Fact]
    public void NameThatOnlyAnInheritedFailedMemberHas_IsUnknown()
        => AssertErrors(
            "open class B {\nlet P: Nope = 1\n}\nclass O : B() {\nclass I { func F() { P(Wrong) } }\n}\nfunc Main() { }",
            "SILK2001 5:24: The name 'Wrong' does not exist in the current context",
            "SILK2014 2:8: The type 'Nope' could not be found");

    /// <summary>
    /// A nested type cannot use the members of the type around it by their names alone, so a name passes over them, failed or not.
    /// </summary>
    [Theory]
    [InlineData("P().Foo", "func P(): Int = 4", "SILK2065 4:16: The type 'Int' has no member named 'Foo'")]
    [InlineData("P().Foo", "class P", "SILK2065 4:16: The type 'P' has no member named 'Foo'")]
    [InlineData("P.Foo", "class P", "SILK2065 4:14: The type 'P' has no member named 'Foo'")]
    [InlineData("P.X = 1", "class P", "SILK2065 4:14: The type 'P' has no member named 'X'")]
    [InlineData("P.Foo", "let P = 4", "SILK2065 4:14: The type 'Int' has no member named 'Foo'")]
    [InlineData("P()", "let P = 4", "SILK2058 4:12: 'P' is a property of type 'Int' and cannot be called")]
    [InlineData("if P { }", "let P = 4", "SILK2029 4:15: A condition must be of type 'Bool', not 'Int'")]
    public void NameInANestedType_PassesOverTheMembersAroundIt(string use, string further, string error)
    {
        AssertErrors(Program("let P: String = \"p\""), error);
        AssertErrors(Program("let P: Nope = 1"), [.. new[] { error, "SILK2014 2:8: The type 'Nope' could not be found" }.Order(StringComparer.Ordinal)]);

        string Program(string member) => $"class O {{\n{member}\nclass I {{\nfunc F() {{ {use} }}\n}}\n}}\n{further}\nfunc Main() {{ }}";
    }

    /// <summary>
    /// In a type that may inherit a member of the name, a use of the name that does not fit the property at the top level reports nothing
    /// more. What is done with its value is checked, as for the result of a function at the top level.
    /// </summary>
    [Theory]
    [InlineData("func F() { P = \"x\" }")]
    [InlineData("func F() { P() }")]
    [InlineData("func F() { Int.TryParse(\"1\", &P) }")]
    [InlineData("func F(): String = P", "SILK2009 2:20: Cannot convert type 'Int' to 'String'\n2:20: use a template to convert it, as in '\"${P}\"'")]
    [InlineData("func F(): String = Q()", "SILK2009 2:20: Cannot convert type 'Int' to 'String'\n2:20: use a template to convert it, as in '\"${Q()}\"'")]
    [InlineData("let N: String = P", "SILK2009 2:17: Cannot convert type 'Int' to 'String'\n2:17: use a template to convert it, as in '\"${P}\"'")]
    [InlineData("func F() { P.Foo() }", "SILK2065 2:14: The type 'Int' has no member named 'Foo'")]
    [InlineData("func F() { P.Foo = 3 }", "SILK2065 2:14: The type 'Int' has no member named 'Foo'")]
    [InlineData("func F() { if P { } }", "SILK2029 2:15: A condition must be of type 'Bool', not 'Int'")]
    [InlineData("func F() { P + \"x\" }", "SILK2020 2:14: Operator '+' cannot be applied to operands of type 'Int' and 'String'")]
    [InlineData("func F() { Q().Foo() }", "SILK2065 2:16: The type 'Int' has no member named 'Foo'")]
    public void NameThatMayMeanAnInheritedMember_IsTheProperty(string member, params string[] errors)
        => AssertErrors(
            $"class C : D {{\n{member}\n}}\nlet P = 4\nfunc Q(): Int = 4\nfunc Main() {{ }}",
            ["SILK2014 1:11: The type 'D' could not be found", .. errors]);

    [Fact]
    public void InferredTypesThatDependOnEachOther_AreReportedAtEach()
        => AssertErrors(
            "let A = F()\nfunc F() = B\nlet B = A\nlet C = C\nfunc Main() { Print(A + C) }",
            "SILK2131 1:5: The type of 'A' cannot be inferred because its initializer depends on it; add a type annotation\n1:9: 'A' calls 'F' here",
            "SILK2028 2:6: The return type of 'F' cannot be inferred because its body depends on it; add a return type annotation\n2:12: 'F' uses 'B' here",
            "SILK2131 3:5: The type of 'B' cannot be inferred because its initializer depends on it; add a type annotation\n3:9: 'B' uses 'A' here",
            "SILK2131 4:5: The type of 'C' cannot be inferred because its initializer depends on it; add a type annotation\n4:9: 'C' uses 'C' here");

    [Theory]
    [InlineData("P = 1", "SILK2022 7:1: Cannot assign to 'P' because it is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("Q = 1", "SILK2085 7:1: Cannot assign to 'Q' because it has no setter")]
    [InlineData("Q++", "SILK2085 7:1: Cannot assign to 'Q' because it has no setter")]
    [InlineData("P()", "SILK2058 7:1: 'P' is a property of type 'Int' and cannot be called")]
    [InlineData("S.X = 1", "SILK2087 7:3: Cannot change 'X' because 'S' is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("Int.TryParse(\"1\", &P)", "SILK2093 7:20: '&' needs a variable, and a property is not one")]
    [InlineData("P<Int>.X", "SILK2096 7:1: 'P' is a property and cannot have type arguments")]
    public void UseThatThePropertyDoesNotAllow_IsReported(string statement, string error)
        => AssertErrors($"let P = 1\nvar Q: Int\nget() = 1\nlet S = T(1)\nstruct T(var X: Int)\nfunc Main() {{\n{statement}\n}}", error);

    [Fact]
    public void PublicProperty_CannotShowALessVisibleType()
        => AssertErrors(
            "class Hidden\npublic let A = Hidden()\npublic let B: Hidden = Hidden()\nlet C = Hidden()\nfunc Main() { }",
            "SILK2160 2:12: 'A' is 'public' but shows the type 'Hidden', which is 'internal'",
            "SILK2160 3:15: 'B' is 'public' but shows the type 'Hidden', which is 'internal'");

    [Fact]
    public void PropertyNamedMain_IsNoEntryPoint()
        => AssertErrors("let Main = 1", "SILK2004 1:1: Program does not contain a 'Main' function suitable for an entry point");

    /// <summary>
    /// The body of a type sees a parameter that is no property, and the members of the class around it,
    /// not at all, so their names mean the properties at the top level.
    /// </summary>
    [Fact]
    public void NameThatMeansNoMember_MeansTheProperty()
        => AssertNoDiagnostics("""
            let x = 1
            var y = 2
            class C(x: String) {
                let y = "member"
                func F(): Int = x
                class Inner { func G(): Int { y += 1; return y } }
            }
            func Main() { }
            """);
}

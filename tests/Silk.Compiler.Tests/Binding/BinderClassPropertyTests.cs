using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using Silk.Testing;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The symbols of the properties that the body of a class declares, what <c>field</c> and the names in
/// their accessors and initializers mean, and the errors about them.
/// </summary>
public sealed class BinderClassPropertyTests
{
    private static PropertySymbol BindOnly(string property)
    {
        var program = AssertNoDiagnostics($"class C {{\n{property}\nfunc F(): Int = 1 }}\nfunc Main() {{ }}");
        return Assert.Single(Assert.Single(program.Types).Symbol.Properties);
    }

    /// <summary>
    /// A property has a backing field when one of its accessors uses <c>field</c>, as a generated one does. A <c>var</c> is
    /// read-only only if it has a getter that does not use the field, and no setter.
    /// </summary>
    [Theory]
    [InlineData("var A: Int = 0", true, true, true)]
    [InlineData("var B: Int get() = 2", true, false, false)]
    [InlineData("var C1: Int = 0 get() = field * 2", true, true, true)]
    [InlineData("var D: Int get() = 1 set(v) { }", true, true, false)]
    [InlineData("let E: Int = 1 get() = field + 1", false, false, true)]
    [InlineData("let F1: Int = 1", false, false, true)]
    [InlineData("let F1: Int = 1 get", false, false, true)]
    [InlineData("var G: Int = 0 set(v) { }", true, true, true)]
    [InlineData("var H: Int = 0 get() = 1 set", true, true, true)]
    [InlineData("var I: Int = 0 get() = 1 set(v) { field = v }", true, true, true)]
    [InlineData("var J: String = \"\" get() = \"$field\"", true, true, true)]
    [InlineData("var K: Int = 0 get() = if true { (field) } else { 1 }", true, true, true)]
    public void Property_HasTheSetterAndBackingFieldThatItsAccessorsNeed(string property, bool isMutable, bool hasSetter, bool hasBackingField)
    {
        var symbol = BindOnly(property);

        Assert.Equal((isMutable, hasSetter, hasBackingField), (symbol.IsMutable, symbol.Setter is not null, symbol.HasBackingField));
    }

    /// <summary>
    /// A call that is told the name of its caller gets that of the property, as in C#.
    /// </summary>
    [Fact]
    public void CallerMemberName_IsThePropertyInItsAccessorsAndInitializer_AndTheConstructorInAnInitBlock()
    {
        var (program, _) = Bind("""
            class C {
                var A: String = CallerInfo.Where()
                    get() { CallerInfo.Where(); return field }
                    set(v) { CallerInfo.Where() }
                init { CallerInfo.Where() }
            }
            func Main() { }
            """, TestReferences.LoadCore(TestReferences.WithLibrary));

        Assert.Empty(program.Diagnostics);
        var initializers = Assert.Single(program.Types).Initializers.Statements;
        Assert.Equal("A", CallerOf(Assert.IsType<BoundFieldAssignmentStatement>(initializers[0]).Value));
        Assert.Equal(".ctor", CallerOfFirst(Assert.IsType<BoundBlockStatement>(initializers[1])));
        Assert.Equal(["A", "A"], program.Functions.Take(2).Select(static accessor => CallerOfFirst(accessor.Block)));
    }

    /// <summary>
    /// In a member that implements one of an interface explicitly, that is the name of the interface's member.
    /// </summary>
    [Fact]
    public void CallerMemberName_InAnExplicitMember_HasNoInterfaceBeforeIt()
    {
        var (program, _) = Bind("""
            interface I { func F(); var A: String }
            class C : I {
                override var I.A: String = CallerInfo.Where()
                    get() { CallerInfo.Where(); return field }
                    set(v) { CallerInfo.Where() }
                override func I.F() { CallerInfo.Where() }
            }
            func Main() { }
            """, TestReferences.LoadCore(TestReferences.WithLibrary));

        Assert.Empty(program.Diagnostics);
        var initializer = Assert.Single(program.Types.Single(static type => type.Symbol.Name == "C").Initializers.Statements);
        Assert.Equal("A", CallerOf(Assert.IsType<BoundFieldAssignmentStatement>(initializer).Value));
        Assert.Equal(
            ["A", "A", "F"],
            program.Functions.Where(static function => function.Symbol.EnclosingType?.Name == "C").Select(static function => CallerOfFirst(function.Block)).Order());
    }

    private static string? CallerOfFirst(BoundBlockStatement block)
        => CallerOf(Assert.IsType<BoundExpressionStatement>(block.Statements[0]).Expression);

    private static string? CallerOf(BoundExpression call)
        => Assert.IsType<BoundLiteralExpression>(Assert.IsType<BoundCallExpression>(call).Arguments[0]).Value.BoxedValue as string;

    [Fact]
    public void CustomAccessors_AreBoundAsFunctions_AndTheGeneratedOnesAreNot()
    {
        var program = AssertNoDiagnostics("""
            class C {
                var A: Int = 0
                    set(v) { field = v }
                let B: Int = 1
                    get() = field
            }
            func Main() { }
            """);

        Assert.Equal(["set_A", "get_B", "Main"], program.Functions.Select(static function => function.Symbol.Name));
        var setter = Assert.IsType<AccessorSymbol>(program.Functions[0].Symbol);
        Assert.Equal((false, "v", TypeSymbol.Int), (setter.IsGenerated, setter.Parameters[0].Name, setter.Parameters[0].Type));
        var assignment = Assert.IsType<BoundFieldAssignmentStatement>(Assert.Single(program.Functions[0].Statements));
        Assert.Same(setter.Property.BackingField, assignment.Field);
        Assert.IsType<BoundSelfExpression>(assignment.Receiver);
    }

    [Fact]
    public void Initializers_AreStoredInTheBackingFields_InSourceOrder()
    {
        var program = AssertNoDiagnostics("class C(let P: Int) {\nvar A = 2L\nfunc F() { }\nlet B: Long = P\n}\nfunc Main() { }");

        var body = Assert.Single(program.Types).Initializers;
        Assert.Equal(
            ["<A>k__BackingField", "<B>k__BackingField"],
            body.Statements.Select(static statement => Assert.IsAssignableFrom<Symbol>(Assert.IsType<BoundFieldAssignmentStatement>(statement).Field).Name));
        Assert.All(body.Statements, static statement => Assert.Equal(TypeSymbol.Long, Assert.IsType<BoundFieldAssignmentStatement>(statement).Value.Type));
    }

    [Theory]
    [InlineData("const let P: Int = 1", "SILK2015 2:1: The modifier 'const' is not yet supported by the compiler")]
    [InlineData("abstract var P: Int", "SILK2193 2:1: 'P' is 'abstract', but class 'C' is not; declare the class 'abstract'")]
    [InlineData("mutating var P: Int = 1", "SILK2061 2:1: 'mutating' applies only to struct members")]
    [InlineData("sealed var P: Int = 1", "SILK2109 2:1: 'sealed' does not apply to a property")]
    [InlineData("var P: Int = 1 final set", "SILK2109 2:16: 'final' does not apply to a setter")]
    [InlineData("var P: Int = 1 private get", "SILK2109 2:16: 'private' does not apply to a getter")]
    [InlineData("var P: Int = 1 public get", "SILK2109 2:16: 'public' does not apply to a getter")]
    [InlineData("var P: Int by Q", "SILK2015 2:12: A delegated property ('by') is not yet supported by the compiler")]
    public void ModifierOrFormThatCannotBeUsed_IsReportedOnce_AndNotAtTheUsesOfTheProperty(string property, string error)
        => AssertErrors($"class C {{\n{property}\nfunc F(): Int = P }}\nfunc Main() {{ let n: Int = C().P }}", error);

    /// <summary>
    /// Each form that a property cannot have is reported once, at what is wrong with it.
    /// </summary>
    [Theory]
    [InlineData("var P get() = 1", "SILK2130 2:5: Property 'P' must have a type annotation because it has no initializer")]
    [InlineData("let P: Unit = F()", "SILK2133 2:5: Property 'P' cannot have type 'Unit'")]
    [InlineData("let P = F()", "SILK2133 2:5: Property 'P' cannot have type 'Unit'")]
    [InlineData("let P: Int get() = 1", "SILK2134 2:1: Property 'P' is computed and must be declared with 'var'")]
    [InlineData("let P: Int = 1 set(v) { }", "SILK2135 2:16: A 'let' property cannot have a setter; declare 'P' with 'var'")]
    [InlineData("let P: Int = 1 private set", "SILK2135 2:24: A 'let' property cannot have a setter; declare 'P' with 'var'")]
    [InlineData("var P: Int = 1 get() = 2", "SILK2136 2:14: Property 'P' cannot have an initializer because it has no backing field")]
    [InlineData("var P: Int = 1 get() = 2 set(v) { }", "SILK2136 2:14: Property 'P' cannot have an initializer because it has no backing field")]
    [InlineData("var P: Int set(v) { field = v }", "SILK2137 2:5: Property 'P' must have an initializer because it has a backing field and a custom setter")]
    [InlineData("var P: Int set(v) { }", "SILK2137 2:5: Property 'P' must have an initializer because it has a backing field and a custom setter")]
    [InlineData("var P: Int = 1 set(v: Long) { }", "SILK2139 2:23: The setter's parameter must have the property's type 'Int'")]
    [InlineData("var P: Long = 1 set(v: Int) { field = v }", "SILK2139 2:24: The setter's parameter must have the property's type 'Long'")]
    [InlineData("let P: Int = 1 get() { field = 2; return 1 }", "SILK2141 2:24: Cannot assign to 'field' because property 'P' is declared with 'let'")]
    [InlineData("let P: Int = 1 get() { field++; return 1 }", "SILK2141 2:24: Cannot assign to 'field' because property 'P' is declared with 'let'")]
    [InlineData("var P: Int get() { F() }", "SILK2142 2:12: The getter of 'P' must return a value of type 'Int'")]
    [InlineData("var P: Int = 1 set(v) { return v }", "SILK2009 2:32: Cannot convert type 'Int' to 'Unit'")]
    public void FormThatAPropertyCannotHave_IsReportedOnce(string property, string error)
        => AssertErrors($"class C {{\n{property}\nfunc F() {{ }} }}\nfunc Main() {{ Print(C().P) }}", error);

    [Theory]
    [InlineData("var P: Int = 1\nlet P: Long = 1", "SILK2003 3:5: A symbol named 'P' is already defined in this scope")]
    [InlineData("var P: Int = 1\nfunc P() { }", "SILK2003 3:6: A symbol named 'P' is already defined in this scope")]
    [InlineData("func P() { }\nvar P: Int = 1", "SILK2003 3:5: A symbol named 'P' is already defined in this scope")]
    [InlineData("func P() { }\nfunc P(n: Int) { }\nvar P: Int = 1", "SILK2003 4:5: A symbol named 'P' is already defined in this scope")]
    [InlineData("\nvar Q: Int = 1", "SILK2003 3:5: A symbol named 'Q' is already defined in this scope")]
    [InlineData("\nvar C: Int = 1", "SILK2102 3:5: A member cannot have the name of its type, 'C'")]
    [InlineData("\nvar ToString: Int = 1", "SILK2121 3:5: A property cannot be named 'ToString', because every class has a member with that name")]
    [InlineData("func get_P(): Int = 1\nvar P: Int = 1", "SILK2103 2:6: Method 'get_P' has the same signature as an accessor of property 'P'")]
    [InlineData("func set_P(n: Int) { }\nvar P: Int = 1", "SILK2103 2:6: Method 'set_P' has the same signature as an accessor of property 'P'")]
    [InlineData("func set_P(n: Int) { }\nvar P = 1", "SILK2103 2:6: Method 'set_P' has the same signature as an accessor of property 'P'")]
    public void NameThatIsTaken_IsReportedAtTheSecond(string members, string error)
        => AssertErrors($"class C(let Q: Int) {{\n{members}\n}}\nfunc Main() {{ }}", error);

    /// <summary>
    /// The initializer and the accessors of a property whose name is taken are still checked, like the
    /// body of a method, and so are the signatures of the methods before a property of their name.
    /// </summary>
    [Fact]
    public void MemberWhoseNameIsTaken_IsStillChecked()
        => AssertErrors(
            """
            class C {
                var P: Int = 1
                var P: Int = Missing
                var P = 1
                    get() { return "" }
                    set(v: Foo) { let field = 1 }
                func Q(n: Int): Int = 1
                func Q(n: Int): Int = 2
                func Q(): Int = ""
                var Q: Int = 1
            }
            func Main() { }
            """,
            "SILK2003 3:9: A symbol named 'P' is already defined in this scope",
            "SILK2001 3:18: The name 'Missing' does not exist in the current context",
            "SILK2003 4:9: A symbol named 'P' is already defined in this scope",
            "SILK2009 5:24: Cannot convert type 'String' to 'Int'",
            "SILK2014 6:16: The type 'Foo' could not be found",
            "SILK2140 6:27: 'field' is a keyword inside a property accessor and cannot be declared",
            "SILK2054 8:10: Function 'C.Q(Int)' is already declared; overloads must differ in parameter types\n7:10: Previous declaration of 'C.Q(n: Int)'",
            "SILK2009 9:21: Cannot convert type 'String' to 'Int'",
            "SILK2003 10:9: A symbol named 'Q' is already defined in this scope");

    [Theory]
    [InlineData("func set_P(n: Long) { }\nvar P = 1")]
    [InlineData("func set_P(n: Int) { }\nlet P = 1")]
    [InlineData("func set_P(n: Int) { }\nvar P: Int get() = 1")]
    [InlineData("func get_P(n: Int) { }\nvar P = 1")]
    [InlineData("let p: Int = p")]
    public void NameThatIsFree_IsNoError(string members)
        => AssertNoDiagnostics($"class C(p: Int) {{\n{members}\n}}\nfunc Main() {{ }}");

    [Fact]
    public void PropertyInTheDefaultOfAConstructorParameter_NeedsSelf()
        => AssertErrors(
            "class C(let A: Int = B, let D: Int = self.B, let E: Int = if true { B = 1; 2 } else { 3 }) { var B: Int = 1 }\nfunc Main() { }",
            "SILK2120 1:22: The default value of constructor parameter 'A' cannot use 'self'\n1:98: 'B' is a property, so using it by its name alone uses 'self'",
            "SILK2120 1:38: The default value of constructor parameter 'D' cannot use 'self'",
            "SILK2120 1:69: The default value of constructor parameter 'E' cannot use 'self'\n1:98: 'B' is a property, so using it by its name alone uses 'self'");

    /// <summary>
    /// A call with overloads binds its arguments in a trial first. What an initializer that is bound
    /// there reports is reported once.
    /// </summary>
    [Fact]
    public void InitializerInferredWhileAnOverloadIsChosen_ReportsItsErrorsOnce()
        => AssertErrors(
            """
            func G(n: Int): Int = n
            func G(s: String): Int = 1
            func Main() { G(C().A); G(C().B) }
            class C {
                let A = Missing
                let B = G(Other)
                let Other = "a" - 1
            }
            """,
            "SILK2001 5:13: The name 'Missing' does not exist in the current context",
            "SILK2020 7:21: Operator '-' cannot be applied to operands of type 'String' and 'Int'");

    [Fact]
    public void PropertyWithAnError_IsNotReportedAtItsUses()
        => AssertErrors(
            """
            class C {
                var A: Unknown = 1
                var B get() = 1
                var D: Int = A + B + self.A
                func F(): Int = A + self.B
            }
            func Main() { let c = C(); c.A = 1; c.A.X = 2; c.A++; c.B.X; c.B() }
            """,
            "SILK2014 2:12: The type 'Unknown' could not be found",
            "SILK2130 3:9: Property 'B' must have a type annotation because it has no initializer");

    [Theory]
    [InlineData("var a: Int = 1")]
    [InlineData("var a: Int")]
    public void AccessorsOfALocal_AreNotYetSupported_AndNotReportedAtItsUses(string local)
        => AssertErrors(
            $"func Main() {{\n{local}\nget() = 2\nPrint(a)\n}}",
            "SILK2015 3:1: A local variable with accessors is not yet supported by the compiler");

    [Theory]
    [InlineData("Int.TryParse(\"5\", &field)", "a backing field")]
    [InlineData("Int.TryParse(\"5\", &Q)", "a property")]
    public void ReferenceToAFieldOrProperty_IsAnError(string call, string description)
        => AssertErrors(
            $"class C {{\nvar P: Int = 1 get() {{\n{call}; return field }}\nvar Q: Int = 1 }}\nfunc Main() {{ }}",
            $"SILK2093 3:{call.IndexOf('&', StringComparison.Ordinal) + 2}: '&' needs a variable, and {description} is not one");

    /// <summary>
    /// The value is converted before the call, as one assigned to a local is, and a
    /// conditional takes the property's type, so its branches convert.
    /// </summary>
    [Theory]
    [InlineData("c.P = 1", "BoundLiteralExpression")]
    [InlineData("c.P = n", "BoundConversionExpression")]
    [InlineData("c.P = if true { n } else { 1 }", "BoundIfExpression")]
    public void Assignment_CallsTheSetter_WithAValueOfThePropertysType(string statement, string value)
    {
        var program = AssertNoDiagnostics($"class C {{ var P: Long = 0 }}\nfunc Main() {{ let c = C(); let n = 1; {statement} }}");

        var call = Assert.IsType<BoundCallExpression>(Assert.IsType<BoundExpressionStatement>(MainOf(program).Statements[^1]).Expression);
        Assert.Same(Assert.Single(Assert.Single(program.Types).Symbol.Properties).Setter, call.Function);
        Assert.Equal("c", Assert.IsType<BoundVariableExpression>(call.Receiver).Variable.Name);
        var assigned = Assert.Single(call.Arguments);
        Assert.Equal((value, TypeSymbol.Long), (assigned.GetType().Name, assigned.Type));
    }

    [Theory]
    [InlineData("c.L = 1", "SILK2022 5:3: Cannot assign to 'L' because it is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("c.L += 1", "SILK2022 5:3: Cannot assign to 'L' because it is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("c.L--", "SILK2022 5:3: Cannot assign to 'L' because it is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("c.R = 1", "SILK2085 5:3: Cannot assign to 'C.R' because it has no setter")]
    [InlineData("c.R += 1", "SILK2085 5:3: Cannot assign to 'C.R' because it has no setter")]
    [InlineData("++c.R", "SILK2085 5:5: Cannot assign to 'C.R' because it has no setter")]
    [InlineData("c.R = Missing", "SILK2085 5:3: Cannot assign to 'C.R' because it has no setter", "SILK2001 5:7: The name 'Missing' does not exist in the current context")]
    [InlineData("c.B += 1", "SILK2026 5:1: Cannot implicitly convert type 'Int' to 'UInt8' because the conversion could lose data; use '=' and convert the result explicitly")]
    public void AssignmentThatAPropertyDoesNotAllow_IsAnError(string statement, params string[] errors)
        => AssertErrors(
            $"class C(let L: Int, var B: Byte) {{\nvar R: Int get() = 1 }}\nfunc Main() {{\nlet c = C(1, 2)\n{statement}\n}}",
            errors);

    [Fact]
    public void Accessors_AreFollowedByFlowAnalysis()
        => AssertErrors(
            """
            class C {
                var P: Int = 1
                    get() { var n: Int; return n + field }
                    set(v) { let n: Int; n = 1; n = 2; field = v }
                let Q: Int = if true { var n: Int; n } else { 1 }
            }
            func Main() { }
            """,
            "SILK2030 3:36: Variable 'n' must be assigned before it is used",
            "SILK2030 5:40: Variable 'n' must be assigned before it is used",
            "SILK2031 4:37: Cannot assign to 'n' because it is declared with 'let' and may already have been assigned");

    [Fact]
    public void InferredTypesThatDependOnEachOther_AreReportedAtEach()
        => AssertErrors(
            "class C { let A = F()\nlet B = self.A }\nfunc F() = C().B\nfunc Main() { }",
            "SILK2131 1:15: The type of 'A' cannot be inferred because its initializer depends on it; add a type annotation\n1:19: 'A' calls 'F' here",
            "SILK2131 2:5: The type of 'B' cannot be inferred because its initializer depends on it; add a type annotation\n2:14: 'B' uses 'A' here",
            "SILK2028 3:6: The return type of 'F' cannot be inferred because its body depends on it; add a return type annotation\n3:16: 'F' uses 'B' here");
}

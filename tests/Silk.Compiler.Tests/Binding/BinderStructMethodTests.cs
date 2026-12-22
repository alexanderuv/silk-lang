using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The methods of the structs that a program declares: their symbols, what the names in them mean,
/// and the errors about them (rules 4.4.7, 4.4.9, 4.15.2, 4.17.6 and 4.17.7).
/// </summary>
public sealed class BinderStructMethodTests
{
    [Fact]
    public void Methods_AreMembersOfTheirStruct_InOrder()
    {
        var program = AssertNoDiagnostics("""
            struct S(let X: Int) {
                func A(n: Int, by: Long = 1): String = ""
                public func B() = X
            }
            func Main() { }
            """);

        var type = Assert.Single(program.Structs);
        Assert.Equal(["A", "B"], type.Methods.Select(static method => method.Name));
        Assert.All(type.Methods, method => Assert.Same(type, method.DeclaringType));
        Assert.Equal<TypeSymbol>([TypeSymbol.String, TypeSymbol.Int], type.Methods.Select(static method => method.ReturnType));
        Assert.Equal([.. type.Methods, MainOf(program).Symbol], program.Functions.Select(static function => function.Symbol));
    }

    [Theory]
    [InlineData("Get()")]
    [InlineData("self.Get()")]
    public void MethodCalledInAMethod_RunsOnSelf(string call)
    {
        var program = AssertNoDiagnostics($$"""
            struct S {
                func Get(): Int = 1
                func Use() { let n = {{call}} }
            }
            func Main() { }
            """);

        var type = program.Structs[0];
        var declaration = Assert.IsType<BoundVariableDeclaration>(Assert.Single(program.Functions[1].Body.Statements));
        var bound = Assert.IsType<BoundCallExpression>(declaration.Initializer);
        Assert.Same(type.Methods[0], bound.Function);
        Assert.Equal(ReceiverPassing.Address, bound.ReceiverPassing);
        Assert.False(bound.NeedsReceiverCopy);
        Assert.Equal<TypeSymbol>(type, Assert.IsType<BoundSelfExpression>(bound.Receiver).Type);
    }

    [Theory]
    [InlineData("ToString()", 1)]
    [InlineData("self.ToString()", 1)]
    [InlineData("S().ToString()", 1)]
    [InlineData("GetHashCode()", 0)]
    [InlineData("self.GetHashCode()", 0)]
    [InlineData("S().GetHashCode()", 0)]
    public void OwnOverload_ComesBeforeTheMethodOfAny_WhereItFits(string call, int method)
    {
        var program = AssertNoDiagnostics($$"""
            struct S {
                override func GetHashCode(): Int = 1
                func ToString(digits: Int = 2): String = ""
                func GetHashCode(seed: Int): Int = seed
                override func ToString(): String = ""
                func Use() { let n = {{call}} }
            }
            func Main() { }
            """);

        var declaration = Assert.IsType<BoundVariableDeclaration>(Assert.Single(program.Functions[4].Body.Statements));
        Assert.Same(program.Structs[0].Methods[method], Assert.IsType<BoundCallExpression>(declaration.Initializer).Function);
    }

    [Theory]
    [InlineData("ReferenceEquals(1, 2)", "ReferenceEquals")]
    [InlineData("S.ReferenceEquals(1, 2)", "ReferenceEquals")]
    [InlineData("Equals(1, 2)", "Equals")]
    [InlineData("S.Equals(1, 2)", "Equals")]
    public void StaticMethodOfAny_IsCalledWithoutAReceiver(string call, string name)
    {
        var program = AssertNoDiagnostics($$"""
            struct S { func Use() { let n = {{call}} } }
            func Main() { }
            """);

        var declaration = Assert.IsType<BoundVariableDeclaration>(Assert.Single(program.Functions[0].Body.Statements));
        var bound = Assert.IsType<BoundCallExpression>(declaration.Initializer);
        Assert.Equal($"Any.{name}", bound.Function.DisplayName);
        Assert.Null(bound.Receiver);
    }

    [Theory]
    [InlineData("MemberwiseClone()", "SILK2066 2:1: 'MemberwiseClone' is protected and cannot be used here")]
    [InlineData("self.MemberwiseClone()", "SILK2066 2:6: 'MemberwiseClone' is protected and cannot be used here")]
    [InlineData("let f = Finalize", "SILK2066 2:9: 'Finalize' is protected and cannot be used here")]
    [InlineData("Finalize = 1", "SILK2066 2:1: 'Finalize' is protected and cannot be used here")]
    [InlineData("Finalise()", "SILK2002 2:1: The function 'Finalise' does not exist")]
    [InlineData("self.ReferenceEquals(1, 1)", "SILK2072 2:6: 'S.ReferenceEquals' is static; use it through the type 'S'")]
    [InlineData("let f = ReferenceEquals", "SILK2084 2:9: 'Any.ReferenceEquals' is a method and must be called")]
    [InlineData("ReferenceEquals(1)", "SILK2050 2:18: No argument for parameter 'objB' of 'Any.ReferenceEquals'")]
    public void OtherUseOfAMemberOfAny_IsAnError(string statement, string expected)
        => AssertErrors($"struct S {{ func Use() {{\n{statement}\n}} }}\nfunc Main() {{ }}", expected);

    [Fact]
    public void ProtectedMemberOfAny_HidesNoFunction_AndIsNoneOfTheProgram()
    {
        AssertNoDiagnostics("""
            func Finalize() { }
            struct S { func Use() { Finalize() } }
            struct Own { func Finalize(n: Int) { }
                func Use() { Finalize(); Finalize(1); self.Finalize(1) } }
            func Main() { }
            """);
        AssertErrors("func Main() { Finalize() }", "SILK2002 1:15: The function 'Finalize' does not exist");
    }

    [Fact]
    public void MemberOfAny_ThatAnInterfaceOfTheStructMayHave_IsNotReported() => AssertErrors("""
        struct S : I {
            func Use() { self.ReferenceEquals(1); self.Finalize(); Finalize() }
        }
        func Main() { S().ReferenceEquals(1); S().Finalize() }
        """, "SILK2015 1:12: An interface on a struct is not yet supported by the compiler");

    [Theory]
    [InlineData("ReferenceEquals(1)", "SILK2050 2:18: No argument for parameter 'objB' of 'Any.ReferenceEquals'")]
    [InlineData("let f = ReferenceEquals", "SILK2084 2:9: 'Any.ReferenceEquals' is a method and must be called")]
    [InlineData("let f = GetType", "SILK2084 2:9: 'Any.GetType' is a method and must be called")]
    public void MethodThatEveryStructHas_IsCheckedAlsoInAStructThatListsAnInterface(string statement, string expected) => AssertErrors(
        $"struct S : I {{ func Use() {{\n{statement}\n}} }}\nfunc Main() {{ }}",
        "SILK2015 1:12: An interface on a struct is not yet supported by the compiler",
        expected);

    [Theory]
    [InlineData("Equals(self)")]
    [InlineData("Equals(1, 1)")]
    public void PropertyNamedLikeACommonMember_HidesAllMethodsOfTheName(string call) => AssertErrors(
        $"struct S(let Equals: Int) {{ func Use() {{\n{call}\n}} }}\nfunc Main() {{ }}",
        "SILK2121 1:14: A property cannot be named 'Equals', because every struct has a member with that name",
        "SILK2058 2:1: 'Equals' is a property of type 'Int' and cannot be called");

    [Theory]
    [InlineData("ReferenceEquals", "Any")]
    [InlineData("GetType", "Any")]
    [InlineData("ToString", "S")]
    public void MethodThatEveryStructHas_ComesBeforeAConstructorParameterOfTheName(string name, string type) => AssertErrors(
        $"struct S({name}: Int) {{ func Use() {{\nlet a = {name}\n{name} = 1\n}} }}\nfunc Main() {{ }}",
        $"SILK2084 2:9: '{type}.{name}' is a method and must be called",
        "SILK2024 3:1: Only a variable, field, property, subscript or array element can be assigned, incremented or decremented");

    [Theory]
    [InlineData("ToString(1, 2)", "7")]
    [InlineData("self.ToString(1, 2)", "12")]
    public void CallThatNoOverloadFits_ListsThoseOfTheStructBeforeThatOfAny(string call, string column)
        => AssertErrors(
            $"struct S {{\noverride func ToString(): String = \"\"\nfunc ToString(digits: Int): String = \"\"\nfunc Use() {{\n      {call} }} }}\nfunc Main() {{ }}",
            $"""
            SILK2055 5:{column}: No overload of 'S.ToString' accepts these arguments
            3:6: Candidate: S.ToString(digits: Int)
            2:15: Candidate: S.ToString()
            """);

    [Theory]
    [InlineData("func F(): Int = x", "2:17")]
    [InlineData("func F() { x = 1 }", "2:12")]
    [InlineData("func F() { x++ }", "2:12")]
    [InlineData("func F(): String = x.ToString()", "2:20")]
    [InlineData("func F() { Int.TryParse(\"5\", &x) }", "2:31")]
    [InlineData("func F(n: Int = x) { }", "2:17")]
    public void ParameterWithoutLetOrVar_IsNotVisibleInAMethod(string method, string position)
        => AssertErrors(
            // The function of the name can only be called.
            $"struct S(x: Int) {{\n{method} }}\nfunc x(n: Int): Int = n\nfunc Main() {{ }}",
            $"SILK2100 {position}: 'x' is only a constructor parameter; declare it with 'let' or 'var' to use it in members");

    [Fact]
    public void CallOfAParameterWithoutLetOrVar_IsAnError()
        => AssertErrors(
            "struct S(x: Int) { func F() { x() } }\nfunc Main() { }",
            "SILK2100 1:31: 'x' is only a constructor parameter; declare it with 'let' or 'var' to use it in members");

    [Fact]
    public void ParameterWithoutLetOrVar_CanHaveTheNameOfAMethodAndOfALocal()
        => AssertNoDiagnostics("struct S(x: Int) { func x(): Int { let x = 1; return x } }\nfunc Main() { S(1).x() }");

    [Theory]
    [InlineData("self", "6")]
    [InlineData("let a = self.X", "14")]
    [InlineData("self.F()", "6")]
    [InlineData("self = 1", "6")]
    [InlineData("self++", "6")]
    public void SelfOutsideAMember_IsAnError(string statement, string column)
        => AssertErrors($"func Main() {{\n     {statement}\n}}", $"SILK2101 2:{column}: 'self' can be used only in a member of a type");

    [Fact]
    public void SelfInTheDefaultValueOfATopLevelFunction_IsAnError()
        => AssertErrors("func F(n: Int = self.X) { }\nfunc Main() { }", "SILK2101 1:17: 'self' can be used only in a member of a type");

    [Theory]
    [InlineData("struct S(let S: Int)", "SILK2102 1:14: A member cannot have the name of its type, 'S'")]
    [InlineData("struct S { func S() { } }", "SILK2102 1:17: A member cannot have the name of its type, 'S'")]
    [InlineData("struct S(let X: Int, let X: Long)", "SILK2003 1:26: A symbol named 'X' is already defined in this scope")]
    [InlineData("struct S(let X: Int) { func X(): Int = 1 }", "SILK2003 1:29: A symbol named 'X' is already defined in this scope")]
    [InlineData("struct S(let X: Int) { func get_X(): Int = 1 }", "SILK2103 1:29: Method 'get_X' has the same signature as an accessor of property 'X'")]
    [InlineData("struct S(let X: Int) { func get_X(): String = \"\" }", "SILK2103 1:29: Method 'get_X' has the same signature as an accessor of property 'X'")]
    [InlineData("struct S(let X: Int) {\nfunc X(): Int = 1\nfunc X(): Int = 1 }", "SILK2003 2:6: A symbol named 'X' is already defined in this scope", "SILK2003 3:6: A symbol named 'X' is already defined in this scope")]
    [InlineData("struct S(let X: Int) {\nfunc get_X(): Int = 1\nfunc get_X(): Int = 1 }", "SILK2103 2:6: Method 'get_X' has the same signature as an accessor of property 'X'", "SILK2103 3:6: Method 'get_X' has the same signature as an accessor of property 'X'")]
    [InlineData("struct S(var X: Int) { func set_X(x: Int) { } }", "SILK2103 1:29: Method 'set_X' has the same signature as an accessor of property 'X'")]
    public void NameThatIsTaken_IsReportedOnce(string declaration, params string[] errors)
        => AssertErrors($"{declaration}\nfunc Main() {{ }}", errors);

    [Theory]
    [InlineData("struct S(let X: Int) { func get_X(n: Int): Int = n }")]
    [InlineData("struct S(let X: Int) { func set_X(x: Int) { } }")]
    [InlineData("struct S(var X: Int) { func set_X(x: Long) { } }")]
    [InlineData("struct S(X: Int) { func get_X(): Int = 1 }")]
    [InlineData("struct S { func get_X(): Int = 1\n func get_(): Int = 1 }")]
    [InlineData("struct S { func T() { } }\nstruct T { func S() { } }")]
    public void NameThatIsFree_IsAccepted(string declaration) => AssertNoDiagnostics($"{declaration}\nfunc Main() {{ }}");

    [Fact]
    public void MemberWhoseNameIsTaken_IsNotReportedAgainAtItsUses()
        => AssertErrors(
            """
            struct S(let X: Int) {
                func X(): Int = X
                func get_X(): Int = X() + self.X()
                func S(): Int = 1
                func F<T>(x: T): T = x
                func F(x: String): String = x
                func Use(): Int = get_X() + self.S() + S() + F(1) + self.F(1)
            }
            func Main() {
                let s = S(1)
                Print(s.X + s.X() + s.get_X())
                s.S()
                s.F(2)
            }
            """,
            "SILK2015 5:11: A generic method is not yet supported by the compiler",
            "SILK2003 2:10: A symbol named 'X' is already defined in this scope",
            "SILK2103 3:10: Method 'get_X' has the same signature as an accessor of property 'X'",
            "SILK2102 4:10: A member cannot have the name of its type, 'S'");

    [Fact]
    public void MethodsWithEqualParameterTypes_AreDuplicates()
        => AssertErrors(
            """
            struct S {
                func F(a: Int, b: S): Int = 1
                func F(b: Int, c: S): String = ""
                func F(a: Int): Int = 1
            }
            func F(a: Int): Int = 1
            func Main() { }
            """,
            """
            SILK2054 3:10: Function 'S.F(Int, S)' is already declared; overloads must differ in parameter types
            2:10: Previous declaration of 'S.F(a: Int, b: S)'
            """);

    [Theory]
    [InlineData("func F()", "2:6: 'F'")]
    [InlineData("func F(): Int", "2:6: 'F'")]
    [InlineData("struct S { func G(): Int }", "2:17: 'G'")]
    public void FunctionWithoutABody_IsAnError(string declaration, string error)
        => AssertErrors($"func Main() {{ }}\n{declaration}", $"SILK2104 {error} must have a body");

    [Fact]
    public void AbstractMethod_IsNotReportedForItsMissingBody()
        => AssertErrors("struct S { abstract func F(): Int }\nfunc Main() { }", "SILK2109 1:12: 'abstract' does not apply to a method");

    [Theory]
    [InlineData("ToString()", "String")]
    [InlineData("GetType()", "Type")]
    [InlineData("Copy()", "S")]
    [InlineData("Copy(1)", "S")]
    public void GeneratedMember_ComesBeforeATopLevelFunction(string call, string type)
    {
        var name = call[..call.IndexOf('(', StringComparison.Ordinal)];
        AssertNoDiagnostics(
            $"struct S(let X: Int) {{\nfunc F(): {type} = {call} }}\nfunc {name}() {{ }}\nfunc {name}(n: Any) {{ }}\nfunc Main() {{ }}");
    }

    [Theory]
    [InlineData("func P(): Int = 1", "let P: Int = 1", 3, 1, "A property in a struct body")]
    [InlineData("let P: Int = 1", "func P(): Int = 1", 2, 1, "A property in a struct body")]
    [InlineData("func P(): Int = 1", "func P<T>(x: T) { }", 3, 7, "A generic method")]
    public void FailedMemberWithTheNameOfAMethod_IsNotReportedAgainAtItsUses(string first, string second, int line, int column, string description)
        => AssertErrors(
            $$"""
            struct S {
            {{first}}
            {{second}}
            func F(): Int { P = 1; self.P = 2; self.P++; P(1); self.P(1); return P + self.P }
            }
            func Main() { S().P; S().P(1) }
            """,
            $"SILK2015 {line}:{column}: {description} is not yet supported by the compiler");

    [Theory]
    [InlineData("ToString(1)")]
    [InlineData("Equals()")]
    [InlineData("Copy(1, 2)")]
    public void CallThatAGeneratedMemberDoesNotFit_IsOneOfATopLevelFunction(string call)
    {
        var name = call[..call.IndexOf('(', StringComparison.Ordinal)];
        AssertNoDiagnostics(
            $"struct S(let X: Int) {{ func F() {{ {call} }} }}\nfunc {name}(a: Int = 1, b: Int = 2) {{ }}\nfunc Main() {{ }}");
    }

    [Fact]
    public void InferredReturnTypes_InACycleThroughMethodsAndFunctions_AreReportedAtEach()
        => AssertErrors(
            """
            struct S {
                func A() = self.B(1)
                func B(n: Int) = F()
                func B(n: String) = 1
                func C(n: Int = C()) = 1
            }
            func F() = S().A()
            func Main() { }
            """,
            """
            SILK2028 2:10: The return type of 'S.A' cannot be inferred because its body depends on it; add a return type annotation
            2:16: 'S.A' calls 'S.B(Int)' here
            """,
            """
            SILK2028 3:10: The return type of 'S.B' cannot be inferred because its body depends on it; add a return type annotation
            3:22: 'S.B(Int)' calls 'F' here
            """,
            """
            SILK2053 5:10: The return type of 'S.C' cannot be inferred because a default value depends on it; add a return type annotation
            5:21: 'S.C' calls 'S.C' here
            """,
            """
            SILK2028 7:6: The return type of 'F' cannot be inferred because its body depends on it; add a return type annotation
            7:12: 'F' calls 'S.A' here
            """);

    [Theory]
    [InlineData("F(1, 2)", "SILK2006 5:6: Too many arguments for 'S.F': it takes 1")]
    [InlineData("F()", "SILK2050 5:3: No argument for parameter 'a' of 'S.F'")]
    [InlineData("self.F(b: 1)", "SILK2047 5:8: 'S.F' has no parameter named 'b'")]
    [InlineData("F(\"\")", "SILK2007 5:3: Argument for parameter 'a' of 'S.F': cannot convert type 'String' to 'Int'")]
    [InlineData("let f = F", "SILK2084 5:9: 'S.F' is a method and must be called")]
    [InlineData("let f = Equals", "SILK2084 5:9: 'S.Equals' is a method and must be called")]
    [InlineData("let f = self.F", "SILK2084 5:14: 'S.F' is a method and must be called")]
    [InlineData("(F)()", "SILK2015 5:1: Calling a parenthesized expression is not yet supported by the compiler")]
    [InlineData("S.F(1)", "SILK2067 5:3: 'S.F' is not static; use it through a value of type 'S'")]
    [InlineData("S.F", "SILK2067 5:3: 'S.F' is not static; use it through a value of type 'S'")]
    [InlineData("X()", "SILK2058 5:1: 'X' is a property of type 'Int' and cannot be called")]
    [InlineData("X<Int>.Y", "SILK2096 5:1: 'X' is a property and cannot have type arguments")]
    [InlineData("self.F<Int>(1)", "SILK2015 5:6: A generic method is not yet supported by the compiler")]
    [InlineData("self.Missing()", "SILK2065 5:6: The type 'S' has no member named 'Missing'")]
    [InlineData("Missing()", "SILK2002 5:1: The function 'Missing' does not exist")]
    [InlineData("self()", "SILK2060 5:1: A value of type 'S' cannot be called")]
    [InlineData("Int.TryParse(\"5\", &X)", "SILK2093 5:20: '&' needs a variable, and a property is not one")]
    [InlineData("F = 1", "SILK2024 5:1: Only a variable, field, property, subscript or array element can be assigned, incremented or decremented")]
    public void InvalidUseInAMethod_IsReported(string statement, string error)
        => AssertErrors($"struct S(var X: Int) {{\nfunc F(a: Int) {{ }}\nfunc G() {{ }}\nfunc Use() {{\n{statement}\n}} }}\nfunc Main() {{ }}", error);

    [Fact]
    public void ErrorAboutATypeWithTheNameOfAProperty_NamesTheTypeInFull()
        => AssertErrors(
            "struct S(let String: Int) { func F() { \"a\".Concat(\"b\", \"c\") } }\nfunc Main() { }",
            "SILK2072 1:44: 'System.String.Concat' is static; use it through the type 'System.String'");

    [Fact]
    public void MethodThatTheParserAbandoned_IsNotReportedAtItsUses()
        => AssertOnlySyntaxErrors("struct S {\nfunc Bad(x Int) { }\nfunc F() { Bad(1); self.Bad(1) }\n}\nfunc Main() { S().Bad(1) }");

    [Fact]
    public void CallThatNoLevelFits_ListsTheMethodsFirst()
        => AssertErrors(
            """
            struct S {
                func F(a: Int) { }
                func Use() { F(true) }
            }
            func F(b: String) { }
            func Main() { }
            """,
            """
            SILK2055 3:18: No overload of 'S.F' accepts these arguments
            2:10: Candidate: S.F(a: Int)
            5:6: Candidate: F(b: String)
            """);

    [Fact]
    public void MethodNamedMain_IsNotTheEntryPoint()
        => AssertErrors(
            "struct S { func Main(n: Int): String = \"\" }",
            "SILK2004 1:1: Program does not contain a 'Main' function suitable for an entry point");
}

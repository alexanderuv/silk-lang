using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The errors about members of a struct that stand in for the generated ones, have their names, or
/// hide a member of <c>Any</c> (rules 4.4.6, 4.4.7 and 4.9.4).
/// </summary>
public sealed class BinderStructOverrideTests
{
    [Theory]
    [InlineData("func ToString(): String = \"\"", "SILK2122 2:6: 'ToString' must be marked 'override' because it overrides 'Any.ToString'")]
    [InlineData("func GetHashCode(): Int = 1", "SILK2122 2:6: 'GetHashCode' must be marked 'override' because it overrides 'Any.GetHashCode'")]
    [InlineData("mutating func ToString(): Int = 1", "SILK2122 2:15: 'ToString' must be marked 'override' because it overrides 'Any.ToString'")]
    [InlineData("func Equals(other: S): Bool = true", "SILK2123 2:6: 'Equals(S)' is defined for every struct and cannot be declared")]
    [InlineData("func Equals(other: Any): Bool = true", "SILK2125 2:6: 'Equals(Any)' overrides nothing; 'Any' declares 'Equals(Any?)'")]
    [InlineData("func Copy(a: Int, b: String): S = self", "SILK2123 2:6: 'Copy(Int, String)' is defined for every struct and cannot be declared")]
    [InlineData("override func Copy(a: Int, b: String): S = self", "SILK2123 2:15: 'Copy(Int, String)' is defined for every struct and cannot be declared")]
    [InlineData("mutating func Equals(other: S): Bool = true", "SILK2123 2:15: 'Equals(S)' is defined for every struct and cannot be declared")]
    [InlineData("func Copy(x: Int, y: String): Int = 1", "SILK2123 2:6: 'Copy(Int, String)' is defined for every struct and cannot be declared")]
    [InlineData("override func GetHashCode() = \"\"", "SILK2126 2:15: 'GetHashCode' returns 'String', but 'Any.GetHashCode' returns 'Int'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("func GetType(): Int = 1", "SILK2123 2:6: 'GetType()' is defined for every struct and cannot be declared")]
    [InlineData("override func GetType(): Int = 1", "SILK2123 2:15: 'GetType()' is defined for every struct and cannot be declared")]
    [InlineData("func op_Equality(left: S, right: S): Bool = true", "SILK2123 2:6: 'op_Equality(S, S)' is defined for every struct and cannot be declared")]
    [InlineData("func op_Inequality(a: S, b: S): Int = 1", "SILK2123 2:6: 'op_Inequality(S, S)' is defined for every struct and cannot be declared")]
    [InlineData("override func op_Equality(left: S, right: S): Bool = true", "SILK2123 2:15: 'op_Equality(S, S)' is defined for every struct and cannot be declared")]
    [InlineData("func op_Equality(left: S, right: ref S): Bool = true", "SILK2015 2:34: A 'ref' parameter is not yet supported by the compiler")]
    [InlineData("func op_Equality(left: S, vararg right: S): Bool = true", "SILK2015 2:27: A 'vararg' parameter is not yet supported by the compiler")]
    [InlineData("override func Foo(): Int = 1", "SILK2124 2:15: 'Foo' overrides nothing; no base type of 'S' has a member named 'Foo'")]
    [InlineData("override func Copy(): S = self", "SILK2124 2:15: 'Copy' overrides nothing; no base type of 'S' has a member named 'Copy'")]
    [InlineData("override func ToString(n: Int): String = \"\"", "SILK2125 2:15: 'ToString(Int)' overrides nothing; 'Any' declares 'ToString()'")]
    [InlineData("override func GetType(n: Int): Int = 1", "SILK2125 2:15: 'GetType(Int)' overrides nothing; 'Any' declares 'GetType()'")]
    [InlineData("override func GetHashCode(): Long = 1L", "SILK2126 2:30: 'GetHashCode' returns 'Long', but 'Any.GetHashCode' returns 'Int'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("override func ToString(): Any = \"\"", "SILK2126 2:27: 'ToString' returns 'Any', but 'Any.ToString' returns 'String'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("override func ToString() = Get()", "SILK2126 2:15: 'ToString' returns 'Int', but 'Any.ToString' returns 'String'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("override func ToString() { }", "SILK2126 2:15: 'ToString' returns 'Unit', but 'Any.ToString' returns 'String'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("override mutating func ToString(): String = \"\"", "SILK2127 2:10: 'ToString' cannot be 'mutating', because it is also called on values that may not change")]
    [InlineData("mutating override func GetHashCode(): Int { A = 1; return A }", "SILK2127 2:1: 'GetHashCode' cannot be 'mutating', because it is also called on values that may not change")]
    [InlineData("override func Equals(other: Any): Bool = true", "SILK2125 2:15: 'Equals(Any)' overrides nothing; 'Any' declares 'Equals(Any?)'")]
    [InlineData("override func Equals(other: Any?): Bool = true", "SILK2358 2:15: 'S' overrides 'Equals' but not 'GetHashCode'; equal values must have equal hash codes")]
    [InlineData("override func Equals(other: Any? = 1): Bool = true", "SILK2199 2:36: Parameter 'other' cannot have a default value in an override; the overridden member declares the defaults")]
    [InlineData("override func Equals(other: S): Bool = true", "SILK2123 2:15: 'Equals(S)' is defined for every struct and cannot be declared")]
    [InlineData("override func Equals(a: Any, b: Any): Bool = true", "SILK2196 2:15: Cannot override 'Any.Equals' because it is not virtual in .NET")]
    [InlineData("override func Equals(a: Any?, b: Any?): Bool = true", "SILK2196 2:15: Cannot override 'Any.Equals' because it is not virtual in .NET")]
    [InlineData("override func ReferenceEquals(a: Any, b: Any?): Bool = true", "SILK2196 2:15: Cannot override 'Any.ReferenceEquals' because it is not virtual in .NET")]
    [InlineData("override func Equals(): Bool = true", "SILK2125 2:15: 'Equals()' overrides nothing; 'Any' declares 'Equals(Any?)'")]
    [InlineData("override func Equals(other: Missing): Bool = true", "SILK2014 2:29: The type 'Missing' could not be found")]
    [InlineData("override override func ToString(): String = \"\"", "SILK2107 2:10: The modifier 'override' is repeated")]
    [InlineData("override func ToString(): Missing = \"\"", "SILK2014 2:27: The type 'Missing' could not be found")]
    [InlineData("override func ToString(n: Missing): String = \"\"", "SILK2014 2:27: The type 'Missing' could not be found")]
    [InlineData("func Copy(a: Missing, b: String): S = self", "SILK2014 2:14: The type 'Missing' could not be found")]
    public void InvalidMember_IsReportedOnce_AndNotAtItsUses(string member, string error)
        => AssertErrors(
            $$"""
            struct S(var A: Int, let B: String) {
            {{member}}
            func Get(): Int = 1
            func Use(): Int { let c: S = Copy(B: "e"); let t: String = ToString(); return GetHashCode() }
            }
            func Main() {
                let s = S(1, "b")
                Print(s)
                Print("$s ${s.Get()} ${s == s}")
                s.ToString()
                s.Equals(s)
                let text: String = s.ToString()
                let hash: Int = s.GetHashCode()
                let equal: Bool = s.Equals(s)
                let type: Type = s.GetType()
                let copy: S = s.Copy(A: 2, B: "c").Copy(B: "d").Copy()
            }
            """,
            error);

    [Fact]
    public void BodyOfAnInvalidMember_IsStillChecked()
        => AssertErrors(
            "struct S {\nfunc ToString(): String = 1\nfunc F(a: Int): Int = 1 }\nfunc Main() { F(S().ToString() ? 1 : 2) }\nfunc F(a: Int) { }",
            "SILK2122 2:6: 'ToString' must be marked 'override' because it overrides 'Any.ToString'",
            "SILK2009 2:27: Cannot convert type 'Int' to 'String'\n2:27: use a template to convert it, as in '\"${1}\"'");

    [Fact]
    public void WrongInferredReturnType_FoundWhileChoosingAnOverload_IsReportedOnce()
        => AssertErrors(
            """
            func Main() { F(true ? S().ToString() : "a"); F(false ? S().ToString() : "b") }
            func F(a: Int) { }
            func F(a: String) { }
            struct S { override func ToString() = 1 }
            """,
            "SILK2126 4:26: 'ToString' returns 'Int', but 'Any.ToString' returns 'String'; an override returns the same type or a reference type that is a subtype of it");

    [Theory]
    [InlineData("Equals")]
    [InlineData("GetHashCode")]
    [InlineData("ToString")]
    [InlineData("GetType")]
    [InlineData("Copy")]
    [InlineData("Deconstruct")]
    public void PropertyWithTheNameOfAMemberOfEveryStruct_IsAnError(string name)
        => AssertErrors(
            $"struct S({name}: Int, let A: Int)\nstruct T(let A: Int, var {name}: Int)\nfunc Main() {{ T(1, 2).{name}\nPrint(T(1, 2)) }}",
            $"SILK2121 2:26: A property cannot be named '{name}', because every struct has a member with that name");

    [Fact]
    public void PropertyAndInvalidOverrideOfOneName_AreNotReportedAtTheirUses()
        => AssertErrors(
            "struct S(let ToString: Int) {\noverride func ToString(): Int = 1 }\nfunc Main() { let s = S(1)\nPrint(s)\nPrint(s.ToString)\nPrint(s.ToString()) }",
            "SILK2121 1:14: A property cannot be named 'ToString', because every struct has a member with that name",
            "SILK2003 2:15: A symbol named 'ToString' is already defined in this scope");

    [Fact]
    public void SecondOverride_IsADuplicate()
        => AssertErrors(
            "struct S {\noverride func ToString(): String = \"\"\noverride func ToString(): String = \"\" }\nfunc Main() { Print(S()) }",
            """
            SILK2054 3:15: Function 'S.ToString()' is already declared; overloads must differ in parameter types
            2:15: Previous declaration of 'S.ToString()'
            """);

    [Fact]
    public void OverloadsOfTheMembersOfEveryStruct_AreAllowed()
        => AssertNoDiagnostics("""
            struct S(let A: Int) {
                func ToString(radix: Int): String = ToString()
                func Equals(other: Int): Bool = Equals(self)
                func GetHashCode(seed: Int): Int = GetHashCode()
                func GetType(n: Int): Int = n
                func Copy(a: String): S = Copy()
                func Deconstruct(n: Int): Int = n
                func Finalize(n: Int): Int = n
                func MemberwiseClone(deep: Bool): S = self
                func ReferenceEquals(a: S, b: S): Bool = ReferenceEquals(a, 1)
                func Equals(a: S, b: S): Bool = Equals(a, 1)
                func op_Equality(other: S): Bool = true
                func op_Equality(left: S, right: Int): Bool = true
                func op_Inequality(left: Int, right: S): Bool = op_Equality(right, left)
                func op_Addition(left: S, right: S): S = left
            }
            func Main() { }
            """);

    [Theory]
    [InlineData("func Finalize() { }", "SILK2129 2:6: 'Finalize' would hide the inherited method 'Any.Finalize'")]
    [InlineData("mutating func Finalize() { }", "SILK2129 2:15: 'Finalize' would hide the inherited method 'Any.Finalize'")]
    [InlineData("func MemberwiseClone(): Any = self", "SILK2129 2:6: 'MemberwiseClone' would hide the inherited method 'Any.MemberwiseClone'")]
    [InlineData("func ReferenceEquals(a: Any, b: Any): Bool = true", "SILK2129 2:6: 'ReferenceEquals' would hide the inherited method 'Any.ReferenceEquals'")]
    [InlineData("func Equals(a: Any, b: Any): Bool = true", "SILK2129 2:6: 'Equals' would hide the inherited method 'Any.Equals'")]
    public void MethodThatHidesOneOfAny_IsAnError(string method, string error)
        => AssertErrors($"struct S {{\n{method} }}\nfunc Main() {{ S().ToString() }}", error);

    [Fact]
    public void MethodThatHidesOneOfAny_IsNotReportedAtItsUses() => AssertErrors("""
        struct S {
            func Finalize() { }
            func ReferenceEquals(a: Any, b: Any): Int = 1
            func Use(): Int { Finalize(); self.Finalize(); return ReferenceEquals(1, 2) }
        }
        func Main() { S().Finalize(); S().ReferenceEquals(1, 2) + 1; S.ReferenceEquals(1, 2) }
        """,
        "SILK2129 2:10: 'Finalize' would hide the inherited method 'Any.Finalize'",
        "SILK2129 3:10: 'ReferenceEquals' would hide the inherited method 'Any.ReferenceEquals'");

    [Theory]
    [InlineData("class S {\noverride", "SILK2196 2:15: Cannot override 'Any.ReferenceEquals' because it is not virtual in .NET")]
    [InlineData("struct S {\noverride", "SILK2196 2:15: Cannot override 'Any.ReferenceEquals' because it is not virtual in .NET")]
    [InlineData("struct S : Missing {\noverride", "SILK2014 1:12: The type 'Missing' could not be found")]
    public void OverrideThatHidesAMethodOfAny_IsNotReportedAtItsUses_AfterAnotherError(string start, string error) => AssertErrors(
        $"{start} func ReferenceEquals(a: Any, b: Any): Int = 1 }}\nfunc Main() {{ let n: Int = S.ReferenceEquals(1, 1)\nlet m: Int = S().ReferenceEquals(1, 1) }}",
        error);

    [Theory]
    [InlineData("Finalize")]
    [InlineData("MemberwiseClone")]
    [InlineData("ReferenceEquals")]
    public void PropertyWithTheNameOfAnotherMethodOfAny_IsAnError(string name) => AssertErrors(
        $"struct S(let {name}: Int) {{ func Use(): Int = {name} + self.{name} }}\nfunc Main() {{ S(1).{name} + 1 }}",
        $"SILK2129 1:14: '{name}' would hide the inherited method 'Any.{name}'");

    [Theory]
    [InlineData("p.Copy(Z: 1)", "SILK2047 3:8: 'Point.Copy' has no parameter named 'Z'")]
    [InlineData("p.Copy(1, X: 2)", "SILK2048 3:11: Parameter 'X' of 'Point.Copy' is given more than one argument")]
    [InlineData("p.Copy(1, 2, 3)", "SILK2006 3:14: Too many arguments for 'Point.Copy': it takes 2")]
    [InlineData("p.Copy(\"a\")", "SILK2007 3:8: Argument for parameter 'X' of 'Point.Copy': cannot convert type 'String' to 'Int'")]
    [InlineData("Point.Copy()", "SILK2067 3:7: 'Point.Copy' is not static; use it through a value of type 'Point'")]
    [InlineData("let c = p.Copy", "SILK2084 3:11: 'Point.Copy' is a method and must be called")]
    [InlineData("let t = p.GetType", "SILK2084 3:11: 'Any.GetType' is a method and must be called")]
    public void InvalidUseOfAGeneratedMember_IsReported(string statement, string error)
        => AssertErrors($"struct Point(let X: Int, let Y: Int)\nfunc Main() {{ let p = Point(1, 2)\n{statement} }}", error);

    [Fact]
    public void MemberOfEveryStruct_UsedAsAValueByItsName_IsAMethod()
        => AssertErrors(
            "struct S {\nfunc F() { let t = GetType\nlet c = Copy } }\nfunc Main() { }",
            "SILK2084 2:20: 'Any.GetType' is a method and must be called",
            "SILK2084 3:9: 'S.Copy' is a method and must be called");
}

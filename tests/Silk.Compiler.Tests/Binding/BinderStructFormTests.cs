using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The forms of a struct that are invalid or come later. Each is reported once, at the construct:
/// neither the uses of a name it declares nor the other members of the struct are affected.
/// </summary>
public sealed class BinderStructFormTests
{
    [Theory]
    [InlineData("open")]
    [InlineData("abstract")]
    [InlineData("sealed")]
    [InlineData("final")]
    [InlineData("override")]
    [InlineData("operator")]
    [InlineData("infix")]
    public void ModifierWithoutAMeaning_OnAStructOrAParameter_IsAnError(string modifier)
        => AssertErrors(
            $"{modifier}\nstruct S(\n{modifier} let X: Int,\n{modifier} y: Int)\nfunc Main() {{ S(1, 2).X }}",
            $"SILK2109 1:1: '{modifier}' does not apply to a struct",
            $"SILK2109 3:1: '{modifier}' does not apply to a property",
            $"SILK2109 4:1: '{modifier}' does not apply to a constructor parameter without 'let' or 'var'");

    [Theory]
    [InlineData("open")]
    [InlineData("abstract")]
    [InlineData("sealed")]
    [InlineData("final")]
    [InlineData("const")]
    [InlineData("local")]
    public void ModifierWithoutAMeaning_OnAMethod_IsAnError(string modifier)
        => AssertErrors(
            $"struct S {{\n{modifier} func F(): Int = 1 }}\nfunc Main() {{ S().F() }}",
            $"SILK2109 2:1: '{modifier}' does not apply to a method");

    [Theory]
    [InlineData("local let X: Int", "'local' does not apply to a property")]
    // It applies to a property in a body, so the error does not say that it applies to none.
    [InlineData("const let X: Int", "'const' does not apply to a constructor parameter")]
    [InlineData("const x: Int", "'const' does not apply to a constructor parameter without 'let' or 'var'")]
    [InlineData("public x: Int", "'public' does not apply to a constructor parameter without 'let' or 'var'")]
    [InlineData("private x: Int", "'private' does not apply to a constructor parameter without 'let' or 'var'")]
    public void OtherModifierOfAParameter_IsAnError(string parameter, string error)
        => AssertErrors($"struct S({parameter})\nfunc Main() {{ S(1) }}", $"SILK2109 1:10: {error}");

    [Theory]
    [InlineData("open let P: Int = 1", "A property in a struct body", "SILK2109 2:1: 'open' does not apply to a property")]
    [InlineData("mutating let P: Int = 1", "A property in a struct body", "SILK2109 2:1: 'mutating' does not apply to a property")]
    [InlineData("override let P: Int = 1", "A property in a struct body", "SILK2109 2:1: 'override' does not apply to a property")]
    [InlineData("private let P: Int = 1", "A property in a struct body", "SILK2015 2:1: The modifier 'private' is not yet supported by the compiler")]
    [InlineData("mutating init(n: Int) { }", "An 'init' in a struct", "SILK2109 2:1: 'mutating' does not apply to an 'init'")]
    [InlineData("const subscript(i: Int): Int { get = 1 }", "A subscript", "SILK2109 2:1: 'const' does not apply to a subscript")]
    // A property may be 'const' (rule 4.5.5).
    [InlineData("const let P: Int = 1", "A property in a struct body")]
    [InlineData("public let P: Int = 1", "A property in a struct body")]
    public void ModifierOfAMemberThatIsNotYetSupported_IsNotIgnored(string member, string description, params string[] errors)
        => AssertErrors(
            $"struct S {{\n{member}\n}}\nfunc Main() {{ S() }}",
            [.. errors, $"SILK2015 2:1: {description} is not yet supported by the compiler"]);

    [Theory]
    [InlineData("private", "The modifier 'private'")]
    [InlineData("internal", "The modifier 'internal'")]
    [InlineData("operator", "An 'operator' method")]
    [InlineData("infix", "An 'infix' method")]
    public void ModifierOfAMethodThatIsNotYetSupported_IsReportedOnce(string modifier, string description)
        => AssertErrors(
            $"struct S {{\n{modifier} func F(o: S): Int = 1 }}\nfunc Main() {{ S().F(S()) }}",
            $"SILK2015 2:1: {description} is not yet supported by the compiler");

    [Fact]
    public void Protected_InAStruct_IsAnError()
        => AssertErrors(
            """
            protected struct S(
            protected let X: Int,
            protected y: Int) {
            protected func F(): Int = 1
            protected let P: Int = 1
            protected init(a: Int) { }
            protected subscript(i: Int): Int { get = 1 }
            }
            func Main() { S(1, 2).F() }
            """,
            "SILK2112 1:1: 'protected' applies only to members of a class",
            "SILK2112 2:1: 'protected' applies only to members of a class",
            "SILK2112 3:1: 'protected' applies only to members of a class",
            "SILK2112 5:1: 'protected' applies only to members of a class",
            "SILK2015 5:1: A property in a struct body is not yet supported by the compiler",
            "SILK2112 6:1: 'protected' applies only to members of a class",
            "SILK2015 6:1: An 'init' in a struct is not yet supported by the compiler",
            "SILK2112 7:1: 'protected' applies only to members of a class",
            "SILK2015 7:1: A subscript is not yet supported by the compiler",
            "SILK2112 4:1: 'protected' applies only to members of a class");

    [Fact]
    public void OverrideInAStructWithInterfaces_IsNotReported()
        => AssertErrors(
            "struct S(override let P: Int) : I {\noverride let Q: Int = 1\noverride func F() { }\noverride func ToString(n: Int): String = \"\" }\nfunc Main() { S(1).F() }",
            "SILK2015 1:33: An interface on a struct is not yet supported by the compiler",
            "SILK2015 2:1: A property in a struct body is not yet supported by the compiler");

    [Theory]
    [InlineData("struct S : Base(1)", "1:16")]
    [InlineData("struct S(let X: I) : I by X", "1:24", "SILK2014 1:17: The type 'I' could not be found")]
    public void BaseTypeThatIsNoInterface_IsReportedAtWhatSaysSo(string declaration, string position, params string[] others)
        => AssertErrors(
            $"{declaration} {{\nfunc F(): Int = \"\" }}\nfunc Main() {{ }}",
            [.. others, $"SILK2111 {position}: A struct can list only interfaces after ':'", "SILK2009 2:17: Cannot convert type 'String' to 'Int'"]);

    [Theory]
    [InlineData("class", "Inner(let N: Int)")]
    [InlineData("struct", "Inner(let N: Int)")]
    [InlineData("interface", "Inner { }")]
    [InlineData("enum", "Inner { A }")]
    public void TypeInAStruct_IsReportedOnce_AndNotAtItsUses(string keyword, string declaration)
        => AssertErrors(
            $$"""
            import S.Inner as Imported
            struct S(let First: Inner) {
            public {{keyword}} {{declaration}}
            func F(i: Inner, j: Inner<Int> = Inner<Int>(1)): Inner = Inner(1, 2)
            func G() { var i: Inner = Inner("a"); i.N = 1; Inner.A; Inner; F(i).N }
            func Wrong(): Int = ""
            }
            func F(i: S.Inner, j: S.Inner.Deep, k: Imported): S.Inner<Int> = S.Inner(1).N
            func Main() { let i: S.Inner = S.Inner(1); S.Inner; S.Inner.A; S.Inner.Deep(1); S(1).F(S.Inner<Int>(1)); Imported(1) }
            """,
            $"SILK2110 3:{"public ".Length + keyword.Length + 2}: A struct cannot contain the type 'Inner'; only classes can have nested types",
            "SILK2009 6:21: Cannot convert type 'String' to 'Int'");

    [Fact]
    public void TypeInAStruct_HidesATypeOfItsNameOnlyInTheStruct()
        => AssertErrors(
            """
            struct S { struct Inner
            func F() { Inner(1).Y } }
            struct Inner(let X: Int)
            func Main() { Inner(1).Y }
            """,
            "SILK2110 1:19: A struct cannot contain the type 'Inner'; only classes can have nested types",
            "SILK2065 4:24: The type 'Inner' has no member named 'Y'");

    [Fact]
    public void GenericStruct_IsReportedOnce_AndItsMembersAreChecked()
        => AssertErrors(
            """
            struct Box<T>(let Value: T, let Other: T = T()) where T : IDisposable {
                func Same(n: T): Box<T> = Box(n)
                func Next(): Box<Int> = Box<Int>(Value)
                func Equal(): Bool = Value == Other
                func Wrong(): Int = ""
            }
            func Main() { let b: Box<Int> = Box<Int>(1); Print(b.Value); Box(1).Same(2) }
            """,
            "SILK2015 1:11: A generic struct is not yet supported by the compiler",
            "SILK2009 5:25: Cannot convert type 'String' to 'Int'");

    [Fact]
    public void ConstraintOnAStructWithoutTypeParameters_IsReported()
        => AssertErrors(
            "struct S where T : IDisposable\nfunc Main() { }",
            "SILK2015 1:10: A constraint on a struct is not yet supported by the compiler");

    [Theory]
    [InlineData("self@S")]
    [InlineData("self@S.X")]
    [InlineData("self@S.F()")]
    [InlineData("self@S = S(1)")]
    [InlineData("self@S.X = 1")]
    public void LabeledSelf_IsReportedOnce(string statement)
        => AssertErrors(
            $"struct S(var X: Int) {{ func F() {{\n{statement} }} }}\nfunc Main() {{ }}",
            "SILK2015 2:1: A labeled 'self' is not yet supported by the compiler");

    [Theory]
    [InlineData("struct P(let X: Int)")]
    [InlineData("local struct P(let X: Int)")]
    public void StructInAFunction_IsReportedOnce_AndNotAtItsUsesInTheBlock(string declaration)
        => AssertErrors(
            $$"""
            func P(text: String) { }
            func Main() {
                let before: P = P(1)
            {{declaration}}
                Print(P(2).X)
                if true { let inner: P = P(3); inner.Y }
            }
            """,
            "SILK2015 4:1: A struct declared in a function is not yet supported by the compiler");

    [Fact]
    public void StructInABlock_IsNotDeclaredOutsideIt()
        => AssertErrors(
            "func F(Q: Int) { struct Q; Q() }\nfunc Main() { if true { struct P }\nP() }",
            "SILK2015 1:18: A struct declared in a function is not yet supported by the compiler",
            "SILK2015 2:25: A struct declared in a function is not yet supported by the compiler",
            "SILK2002 3:1: The function 'P' does not exist");

    [Theory]
    [InlineData("")]
    [InlineData("func Bad(n: Int): Int = n")]
    [InlineData("struct Bad(let X: Int)")]
    public void AbandonedStruct_IsAType_WhoseUsesReportNothing(string other)
        => AssertOnlySyntaxErrors(
            $$"""
            namespace A.B
            struct Bad(let X Int)
            {{other}}
            struct Holder(let Held: Bad) { func F(b: Bad = Bad()): Bad = b }
            func F(b: A.B.Bad): Bad = A.B.Bad(1, 2)
            func Main() {
                Bad()
                Bad("a")
                var b: Bad = Bad(1)
                b.X = 2
                b.F(b == Bad(1))
                Print(Bad.Y)
                let g: Bad<Int> = Bad<Int>(1)
                Print(Holder(b).F().Z)
            }
            """);

    [Fact]
    public void AbandonedStructInAFunction_IsAType_WhoseUsesReportNothing()
        => AssertOnlySyntaxErrors("func Main() { let b: Bad = Bad(1)\nstruct Bad(let X Int)\nBad(2).X }");

    [Theory]
    [InlineData("let x = if true { let b: Bad = Bad(1)\nstruct Bad(let X Int) } else { 1 }")]
    [InlineData("let x = when 1 { 1 -> { let b: Bad = Bad(1)\nstruct Bad(let X Int) }\nelse -> 2 }")]
    public void AbandonedStructThatEndsABlockWithAValue_IsAType_WhoseUsesReportNothing(string statement)
        => AssertOnlySyntaxErrors($"func Main() {{ {statement} }}");

    [Fact]
    public void CallThatAnInitMayAccept_ReportsNothing()
        => AssertErrors(
            """
            struct S(let X: Int) { init(a: Int, b: Int) { }
            func F(): S = S("a") }
            func S(a: Bool): Int = 1
            func Main() { S(1, 2); S("a"); S(text: "b"); S(1).Y; S(true).Y }
            """,
            "SILK2015 1:24: An 'init' in a struct is not yet supported by the compiler",
            "SILK2065 4:51: The type 'S' has no member named 'Y'",
            "SILK2065 4:62: The type 'Int' has no member named 'Y'");

    [Fact]
    public void UsesOfOperatorsAndSubscripts_ReportNothing()
        => AssertErrors(
            """
            struct S(let X: Int) { operator func Plus(o: S): S = o
            subscript(i: Int): Int { get = i } }
            func Main() { var s = S(1); s + s; 1 * s; -s; s < s; s += s; s++; s[0]; s[1] = 2; s[0] += 1
            s == 1 }
            """,
            "SILK2015 1:24: An 'operator' method is not yet supported by the compiler",
            "SILK2015 2:1: A subscript is not yet supported by the compiler",
            "SILK2020 4:3: Operator '==' cannot be applied to operands of type 'S' and 'Int'");

    [Fact]
    public void UsesOfAbandonedOperatorsInitsAndSubscripts_ReportNothing()
        => AssertOnlySyntaxErrors(
            """
            struct S(let X: Int) { operator func +(o: S): S = o
            init(a Int) { }
            subscript(i Int): Int { get = i } }
            func Main() { var s = S("a"); s + s; s[0]; s[1] = 2 }
            """);

    [Fact]
    public void UsesOfAListedInterface_ReportNothing()
        => AssertErrors(
            """
            import System
            struct S(let X: Int) : IDisposable {
            func F() { Inherited(); Inherited; Inherited = 1 }
            }
            func Close(d: IDisposable) { }
            func Main() { let d: IDisposable = S(1); Close(S(1)); S(1).Inherited(); S(1).Inherited
            let n: Int = S(1) }
            """,
            "SILK2015 2:24: An interface on a struct is not yet supported by the compiler",
            "SILK2009 7:14: Cannot convert type 'S' to 'Int'");

    [Theory]
    [InlineData("S.Inner.Deep")]
    [InlineData("Box.T")]
    public void ImportThroughATypeThatFailed_ReportsNothing(string name)
        => AssertErrors(
            $"import {name} as Imported\nstruct S {{ struct Inner }}\nstruct Box<T>\nfunc Main() {{ Imported(1) }}",
            "SILK2110 2:19: A struct cannot contain the type 'Inner'; only classes can have nested types",
            "SILK2015 3:11: A generic struct is not yet supported by the compiler");

    [Fact]
    public void ImportThroughAnAbandonedType_ReportsNothing()
        => AssertOnlySyntaxErrors("import Bad.Inner\nstruct Bad(let X Int)\nfunc Main() { Inner(1) }");

    [Fact]
    public void AbandonedMembers_DeclareTheirNames_AndTheOthersAreChecked()
        => Assert.Equal(
            ["SILK2009", "SILK2065"],
            AnalyzeWithSyntaxErrors(
                """
                struct S {
                    struct Inner(let N Int)
                    func Bad(x Int) { }
                    let P: = 1
                    func F(): Inner { Bad(1); P = self.P; return Inner(1) }
                    func G(): Int = ""
                }
                func Main() { S().Bad(); S().P; S.Inner(1).N; S().Missing }
                """).Diagnostics.Select(static diagnostic => diagnostic.Descriptor.Id));

    [Theory]
    [InlineData("let P: Int, P: Int", "SILK2003 1:22: A symbol named 'P' is already defined in this scope")]
    [InlineData("P: Int, P: Int", "SILK2003 1:18: A symbol named 'P' is already defined in this scope")]
    [InlineData("P: Int, var P: Int", "SILK2003 1:22: A symbol named 'P' is already defined in this scope")]
    [InlineData("p: Unit", "SILK2059 1:13: Parameter 'p' cannot have type 'Unit'")]
    [InlineData("p: System.Text.Json.Utf8JsonReader", "SILK2015 1:13: A 'ref struct' type is not yet supported by the compiler")]
    public void InvalidConstructorParameter_IsReported(string parameters, string error)
        => AssertErrors($"struct S({parameters})\nfunc Main() {{ }}", error);
}

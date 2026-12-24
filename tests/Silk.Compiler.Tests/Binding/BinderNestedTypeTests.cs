using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Types declared in the body of a class (rule 4.6.6): their symbols, what names mean in and around
/// them (rules 4.17.5 and 4.17.7), and the errors about both.
/// </summary>
public sealed class BinderNestedTypeTests
{
    [Fact]
    public void NestedTypes_AreMembersOfTheirClass()
    {
        var program = AssertNoDiagnostics("""
            namespace N.M
            class Outer {
                class Inner { struct Deep(let N: Int) }
                struct Value(let I: Inner)
            }
            class After
            func Main() { }
            """);

        var types = program.Types.Select(static type => type.Symbol).ToList();
        Assert.Equal(
            ["N.M.Outer", "N.M.Outer.Inner", "N.M.Outer.Inner.Deep", "N.M.Outer.Value", "N.M.After"], types.Select(static type => type.FullName));
        Assert.Equal([null, types[0], types[1], types[0], null], types.Select(static type => type.DeclaringType));
        Assert.Equal([types[1], types[3]], Assert.IsType<ClassSymbol>(types[0]).NestedTypes);
        Assert.Same(types[1], types[3].Properties[0].Type);
    }

    /// <summary>
    /// In the body of <c>Outer</c>, <c>A</c> is nested in <c>Outer</c>, <c>B</c> in <c>Middle</c>, and
    /// <c>C</c> only at the top level. Each has a property that says where it is.
    /// </summary>
    [Theory]
    [InlineData("A", "N.Outer.A")]
    [InlineData("B", "N.Outer.Middle.B")]
    [InlineData("C", "N.C")]
    [InlineData("Middle", "N.Outer.Middle")]
    [InlineData("Outer.B", "N.Outer.B")]
    [InlineData("Outer.Middle.B", "N.Outer.Middle.B")]
    [InlineData("Middle.B", "N.Outer.Middle.B")]
    [InlineData("N.A", "N.A")]
    [InlineData("N.Outer.Middle.B", "N.Outer.Middle.B")]
    public void TypeName_InANestedClass_IsLookedUpFromTheInsideOut(string name, string fullName)
    {
        var program = AssertNoDiagnostics($$"""
            namespace N
            class A
            class B
            class C
            class Outer {
                class A
                class B
                class Middle {
                    class B
                    func Take(value: {{name}}): Any = {{name}}()
                    func Local() { let value: {{name}} = {{name}}() }
                    let Property: {{name}} = {{name}}()
                    init { let value: {{name}} = {{name}}() }
                    init(value: {{name}} = {{name}}()) { let copy: {{name}} = value }
                }
            }
            func Main() { }
            """);

        var middle = program.Types.Select(static type => type.Symbol).Single(static type => type.Name == "Middle");
        Assert.Equal(fullName, Assert.IsType<ClassSymbol>(middle.Methods[0].Parameters[0].Type).FullName);
        Assert.Equal(fullName, Assert.IsType<ClassSymbol>(middle.Properties[0].Type).FullName);
        Assert.Equal(fullName, Assert.IsType<ClassSymbol>(Assert.Single(middle.Constructors).Parameters[0].Type).FullName);
    }

    [Fact]
    public void Header_IsOutsideTheBody()
        => AssertErrors(
            """
            class Outer(a: Inner, b: Any = Inner(1), let C: Outer.Inner = Outer.Inner(1)) {
                class Inner(let N: Int, let Next: Any = Other(), let Down: Deep = Deep()) { class Deep }
                class Other
            }
            func Main() { }
            """,
            "SILK2014 1:16: The type 'Inner' could not be found",
            "SILK2002 1:32: The function 'Inner' does not exist",
            "SILK2014 2:64: The type 'Deep' could not be found",
            "SILK2002 2:71: The function 'Deep' does not exist");

    [Theory]
    [InlineData("Inner(1)", "SILK2002 3:15: The function 'Inner' does not exist")]
    [InlineData("let a: Inner = Outer.Inner(1)", "SILK2014 3:22: The type 'Inner' could not be found")]
    [InlineData("Outer.Missing(1)", "SILK2065 3:21: The type 'Outer' has no member named 'Missing'")]
    [InlineData("Outer.Inner.Missing", "SILK2065 3:27: The type 'Inner' has no member named 'Missing'")]
    [InlineData("let a: Outer.Missing = 1", "SILK2014 3:22: The type 'Outer.Missing' could not be found")]
    [InlineData("Outer.Inner", "SILK2064 3:15: 'Outer.Inner' is a type and cannot be used as a value")]
    [InlineData("Outer", "SILK2064 3:15: 'Outer' is a type and cannot be used as a value")]
    [InlineData("Outer.Inner.N", "SILK2067 3:27: 'Inner.N' is not static; use it through a value of type 'Inner'")]
    [InlineData("Outer.Inner(\"\")", "SILK2007 3:27: Argument for parameter 'N' of 'Inner': cannot convert type 'String' to 'Int'")]
    [InlineData("Outer(1).Inner", "SILK2072 3:24: 'Outer.Inner' is static; use it through the type 'Outer'")]
    [InlineData("Outer(1).Inner(1)", "SILK2072 3:24: 'Outer.Inner' is static; use it through the type 'Outer'")]
    [InlineData("let a: Inner.Outer = 1", "SILK2014 3:22: The type 'Inner.Outer' could not be found")]
    public void UseThatNamesNoMember_IsAnError(string statement, string error)
        => AssertErrors($"class Outer(let P: Int) {{\nclass Inner(let N: Int) }}\nfunc Main() {{ {statement} }}", error);

    [Theory]
    [InlineData("Count", "Count")]
    [InlineData("Count = 1", "Count")]
    [InlineData("Count++", "Count")]
    [InlineData("Count.ToString()", "Count")]
    [InlineData("Body", "Body")]
    [InlineData("Show()", "Show")]
    [InlineData("Show", "Show")]
    public void InstanceMemberOfAClassAround_NeedsAnObject(string use, string member)
        => AssertErrors(
            $$"""
            class Outer(var Count: Int) {
                let Body: Int = 1
                func Show() { }
                class Middle { class Inner { func F() {
            {{use}} } } }
            }
            func Main() { }
            """,
            $"SILK2067 5:1: 'Outer.{member}' is not static; use it through a value of type 'Outer'");

    [Fact]
    public void MembersOfAClassAround_HideNothing()
    {
        var program = AssertNoDiagnostics("""
            func Show(): Int = 1
            func Size(): Int = 1
            class Outer(let Size: Int, outer: Outer) {
                func Show(): String = ""
                func Print(text: String): String = ""
                class Inner(let Around: Outer) {
                    func F(): Int = Show() + Size() + Around.Size
                    func G() { Print("") }
                }
            }
            func Main() { }
            """);

        Assert.Same(TypeSymbol.Int, Assert.Single(program.Functions, static function => function.Symbol.Name == "F").Symbol.ReturnType);
    }

    [Fact]
    public void ConstructorParameterOfAClassAround_IsUnknown()
        => AssertErrors(
            "class Outer(p: Int) { class Inner { func F(): Int = p } }\nfunc Main() { }",
            "SILK2001 1:53: The name 'p' does not exist in the current context");

    /// <summary>
    /// The call is in <c>Inner</c>, which is in <c>Outer</c>. The result says which candidate it is.
    /// </summary>
    [Theory]
    [InlineData("Make(1)", "Int8")]
    [InlineData("Make(\"\")", "Bool")]
    [InlineData("Item(1)", "Item")]
    [InlineData("Item(\"\")", "Bool")]
    [InlineData("Shared(1)", "Int8")]
    [InlineData("Own(1)", "Own")]
    [InlineData("Own(\"\")", "Bool")]
    [InlineData("Print(1)", "Int8")]
    [InlineData("Print(\"\")", "Unit")]
    [InlineData("ToString()", "String")]
    [InlineData("ToString(1)", "Bool")]
    public void UnqualifiedCall_TakesTheFirstLevelWithAFittingCandidate(string call, string result)
    {
        var program = AssertNoDiagnostics($$"""
            func Make(value: Any): Bool = true
            func Item(value: Any): Bool = true
            func Own(value: Any): Bool = true
            func ToString(value: Any): Bool = true
            class Outer {
                class Item(let N: Int)
                class Own(let Text: String)
                class Shared(let N: Int)
                class Inner {
                    class Own(let N: Int)
                    func Make(value: Int): Int8 = 1
                    func Print(value: Int): Int8 = 1
                    func Shared(value: Int): Int8 = 1
                    func Call() = {{call}}
                }
            }
            func Main() { }
            """);

        Assert.Equal(result, Assert.Single(program.Functions, static function => function.Symbol.Name == "Call").Symbol.ReturnType.Name);
    }

    [Fact]
    public void CallThatFitsNoCandidate_ListsThoseOfEveryLevel()
        => AssertErrors(
            """
            func Item(text: String) { }
            class Item(let A: Int, let B: Int)
            class Outer {
                class Item(let N: Int)
                class Inner { func F() { Item(true) } }
            }
            func Main() { }
            """,
            """
            SILK2055 5:30: No overload of 'Item' accepts these arguments
            4:11: Candidate: Item(N: Int)
            1:6: Candidate: Item(text: String)
            """);

    [Theory]
    [InlineData("class X\nstruct X", "SILK2003 3:8")]
    [InlineData("class X\nclass X", "SILK2003 3:7")]
    [InlineData("let X: Int = 1\nclass X", "SILK2003 3:7")]
    [InlineData("class X\nlet X: Int = 1", "SILK2003 3:5")]
    [InlineData("func X() { }\nstruct X", "SILK2003 3:8")]
    [InlineData("struct X\nfunc X() { }", "SILK2003 3:6")]
    [InlineData("func X() { }\nfunc X(n: Int) { }\nclass X", "SILK2003 4:7")]
    [InlineData("let X: Int = 1\nclass X\nlet X: Int = 2", "SILK2003 3:7", "SILK2003 4:5")]
    [InlineData("class X\nlet X: Int = 1\nclass X", "SILK2003 3:5", "SILK2003 4:7")]
    public void NameThatTwoMembersHave_IsReportedAtTheSecond_AndNotAtItsUses(string members, params string[] errors)
        => AssertErrors(
            $$"""
            class C(let P: Int) {
            {{members}}
            func Use(o: C, x: X) { X; X(); X(1); self.X; o.X = 1; C.X(1, 2); let y: C.X = X(3); y.Z }
            class Other { func Use() { X; X(1); let x: X = X() } }
            }
            func Main() { let c = C(1); c.X; c.X(1); C.X; C.X(); let x: C.X = c.X }
            """,
            [.. errors.Select(static error => $"{error}: A symbol named 'X' is already defined in this scope")]);

    [Fact]
    public void NestedTypeNamedLikeAPropertyOfTheConstructor_IsAnError()
        => AssertErrors(
            "class C(let X: Int) {\nstruct X\nfunc F(x: X): X = X(X) }\nfunc Main() { C(1).X; C.X(1).Y }",
            "SILK2003 2:8: A symbol named 'X' is already defined in this scope");

    [Theory]
    [InlineData("class", "C", "SILK2102 2:7: A member cannot have the name of its type, 'C'")]
    [InlineData("struct", "C", "SILK2102 2:8: A member cannot have the name of its type, 'C'")]
    [InlineData("class", "ToString", "SILK2129 2:7: 'ToString' would hide the inherited method 'Any.ToString'")]
    [InlineData("struct", "Finalize", "SILK2129 2:8: 'Finalize' would hide the inherited method 'Any.Finalize'")]
    public void NameThatNoNestedTypeCanHave_IsAnError_AndNotAtItsUses(string keyword, string name, string error)
        => AssertErrors(
            $"class C {{\n{keyword} {name}(let N: Int)\nfunc F(): C = C() }}\nfunc Main() {{ C().ToString(); C().F(); C.{name}(\"\"); C.{name}.N }}", error);

    [Theory]
    [InlineData("class X\nfunc X<T>(a: T) { }", "3:7: A generic method")]
    [InlineData("func X<T>(a: T) { }\nclass X", "2:7: A generic method")]
    [InlineData("class X\ninterface X", "3:1: A nested interface")]
    public void NameOfANestedTypeAndAMemberThatIsNotYetSupported_ReportsNothingMore(string members, string error)
        => AssertErrors(
            $"class C {{\n{members}\nfunc F(x: X) {{ X(1, 2) }} }}\nfunc Main() {{ C().X(1); C.X(1).Y }}",
            $"SILK2015 {error} is not yet supported by the compiler");

    [Fact]
    public void NamesThatOnlyTypesFurtherOutHave_AreFree()
        => AssertNoDiagnostics("class A { class B { class A { class Program }\nfunc F(): A.Program = A.Program() } }\nclass B\nfunc Main() { A.B.A() }");

    [Theory]
    [InlineData("const class A", "SILK2109 2:1: 'const' does not apply to a class")]
    [InlineData("mutating struct A", "SILK2061 2:1: 'mutating' applies only to struct members")]
    [InlineData("class A<T>(let N: T)", "SILK2015 2:8: A generic class is not yet supported by the compiler")]
    [InlineData("class A : B()", "SILK2186 2:11: Class 'B' is final and cannot be extended; declare it 'open' to allow subclasses")]
    [InlineData("struct A { class D }", "SILK2110 2:18: A struct cannot contain the type 'D'; only classes can have nested types")]
    public void WhatIsWrongWithANestedType_IsReportedOnce_AndItsMembersAreBound(string type, string error)
        => AssertErrors(
            $$"""
            class C {
            {{type}}
            class B { func F(): Int = "" }
            }
            func Main() { let a: C.A = C.A(); a.ToString(); C.B().F() + 1 }
            """,
            error,
            "SILK2009 3:27: Cannot convert type 'String' to 'Int'");

    [Fact]
    public void TypeThatAClassMayInherit_IsNotReported()
        => AssertErrors(
            """
            class Base { class Node }
            class D : Base() {
                func F(n: Node): Node = Node()
                class Inner(let N: Node) { func F(n: Node): Any { Node.X; Help(1); return Node(1) } }
            }
            class Other { class Inner : Base() }
            func Help(text: String) { }
            func Main() { let n: D.Node = D.Node(); let m: Other.Inner.Node = n }
            """,
            "SILK2186 2:11: Class 'Base' is final and cannot be extended; declare it 'open' to allow subclasses",
            "SILK2186 6:29: Class 'Base' is final and cannot be extended; declare it 'open' to allow subclasses");

    [Fact]
    public void ErrorThatAnInheritedTypeMayExplain_IsNotReported()
        => AssertErrors(
            """
            namespace N
            import N.D.Node
            import N.D.Node.Deep as Down
            class Base { class Node { class Deep } }
            class D(let Size: Int) : Base() {
                struct S { func F(n: Node, d: Down) { Help(1) } }
                class B : Base() { func F(): Int = Size }
            }
            func Help(text: String) { }
            func Main() { let n: Node = D.Node(); Node(1); Down(1) }
            """,
            "SILK2186 5:26: Class 'Base' is final and cannot be extended; declare it 'open' to allow subclasses",
            "SILK2186 7:15: Class 'Base' is final and cannot be extended; declare it 'open' to allow subclasses");

    [Fact]
    public void UnknownTypeInANamespace_IsReportedInAClassWithABaseClassToo()
        => AssertErrors(
            "class Base\nclass C : Base() { func F(s: System.Txt.StringBuilder) { } }\nfunc Main() { }",
            "SILK2186 2:11: Class 'Base' is final and cannot be extended; declare it 'open' to allow subclasses",
            "SILK2014 2:30: The type 'System.Txt.StringBuilder' could not be found");

    [Fact]
    public void ParameterOfASetter_CanNameANestedType()
        => AssertNoDiagnostics("class C {\nclass P\nvar V: P = P()\nset(v: P) { field = v } }\nfunc Main() { C().V = C.P() }");

    [Fact]
    public void TypeThatNoClassInherits_IsReported()
        => AssertErrors(
            "class Base\nclass C(n: Node) : Base()\nclass D { class E : Base()\nfunc F(n: Node) { Missing() } }\nfunc Main() { }",
            "SILK2186 2:20: Class 'Base' is final and cannot be extended; declare it 'open' to allow subclasses",
            "SILK2186 3:21: Class 'Base' is final and cannot be extended; declare it 'open' to allow subclasses",
            "SILK2014 2:12: The type 'Node' could not be found",
            "SILK2014 4:11: The type 'Node' could not be found",
            "SILK2002 4:19: The function 'Missing' does not exist");

    [Fact]
    public void Value_HidesATypeOfItsName_ExceptItsOwnType()
        => AssertErrors(
            """
            class Outer { class Inner }
            class Holder(let Outer: Outer, let Inner: Int) {
                func F() { let made: Outer.Inner = Outer.Inner(); let Holder = 1; Holder.Inner }
            }
            func Main() { let Outer = 1; Outer.Inner() }
            """,
            "SILK2065 3:78: The type 'Int' has no member named 'Inner'",
            "SILK2250 5:36: The type 'Int' has no member named 'Inner'; 'Outer' is a value here, not a type");

    [Fact]
    public void MessageAboutTypesOfOneName_GivesTheirFullNames()
        => AssertErrors(
            """
            class S
            class A { struct S(let N: B.S) }
            class B { struct S(let N: A.S) }
            func F(s: A.S) { let a: S = s }
            func Main() { }
            """,
            "SILK2108 2:24: Struct 'A.S' contains itself: A.S -> B.S -> A.S; use a class for a recursive structure",
            "SILK2108 3:24: Struct 'B.S' contains itself: B.S -> A.S -> B.S; use a class for a recursive structure",
            "SILK2009 4:29: Cannot convert type 'A.S' to 'S'");

    [Fact]
    public void ImportOfANestedType_MakesItsNameAvailable()
        => AssertErrors(
            """
            namespace N
            import N.Outer.Inner
            import N.Outer.Inner.Deep as D
            import N.Outer.Missing
            import N.Outer.Failed
            class Outer { class Inner { class Deep }
            interface Failed }
            func F(i: Inner, d: D, f: Failed): Outer.Inner = Inner()
            func Main() { F(Inner(), D(), 1); let i: D = Inner() }
            """,
            "SILK2079 4:16: Cannot import 'N.Outer.Missing': 'N.Outer.Missing' does not exist",
            "SILK2015 7:1: A nested interface is not yet supported by the compiler",
            "SILK2009 9:46: Cannot convert type 'Inner' to 'Deep'");

    [Theory]
    [InlineData("N.D.P", "2:12", "D")]
    [InlineData("N.D.Body", "2:12", "D")]
    [InlineData("N.D.F", "2:12", "D")]
    [InlineData("N.D.ToString", "2:12", "D")]
    [InlineData("N.D.Finalize", "2:12", "D")]
    [InlineData("N.S.T", "2:12", "S")]
    [InlineData("N.S.Copy", "2:12", "S")]
    [InlineData("N.S.Equals", "2:12", "S")]
    [InlineData("N.D.Inner.Q", "2:18", "Inner")]
    public void ImportOfAMemberThatIsNoType_IsAnError(string name, string position, string type)
        => AssertErrors(
            $"namespace N\nimport {name}\nclass D(let P: Int) : Base() {{\nlet Body: Int = 1\nfunc F() {{ }}\nclass Inner(let Q: Int) }}\nclass Base\nstruct S(let T: Int)\nfunc Main() {{ }}",
            $"SILK2080 {position}: Cannot import '{name}': it is a member of the type '{type}', and only types and namespaces can be imported",
            "SILK2186 3:23: Class 'Base' is final and cannot be extended; declare it 'open' to allow subclasses");

    [Theory]
    [InlineData("N.D.P.Q", "2:14: Cannot import 'N.D.P.Q': 'N.D.P.Q' does not exist")]
    [InlineData("N.D.X", "2:12: Cannot import 'N.D.X': 'N.D.X' does not exist")]
    [InlineData("N.D.X.Y", "2:12: Cannot import 'N.D.X.Y': 'N.D.X' does not exist")]
    [InlineData("N.D.Copy", "2:12: Cannot import 'N.D.Copy': 'N.D.Copy' does not exist")]
    public void ImportOfWhatAClassDoesNotHave_IsAnErrorAtTheFirstUnknownName(string name, string error)
        => AssertErrors($"namespace N\nimport {name}\nclass D(let P: Int)\nfunc Main() {{ }}", $"SILK2079 {error}");

    [Fact]
    public void ImportOfAnUnknownTypeOfAStructWithAnInterface_IsAnError_BecauseItInheritsNoTypes()
        => AssertErrors(
            "namespace N\nimport N.S.Node\nstruct S : I\nfunc Main() { }",
            "SILK2079 2:12: Cannot import 'N.S.Node': 'N.S.Node' does not exist",
            "SILK2015 3:12: An interface on a struct is not yet supported by the compiler");

    [Fact]
    public void NestedTypeWithASyntaxError_LeavesTheOthersBound()
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors("""
            class C {
                class Broken(let X Int)
                class Inner { func Broken2(x Int) { }
                    func Wrong(): Int = ""
                    func Use(b: Broken) { b.X; Broken2(1); Broken(2) } }
            }
            func Main() { C.Inner().Wrong() + 1; C.Broken(1).X }
            """);

        Assert.Equal(["Cannot convert type 'String' to 'Int'"], diagnostics.Select(static diagnostic => diagnostic.Message));
    }

    // ---- Calls of a type that may have constructors that are not known ----

    [Theory]
    [InlineData("class P(let X Int)")]
    [InlineData("struct P(let X Int)")]
    [InlineData("class P {\nlet X: Int = 1\ninit(x Int) { }\n}")]
    [InlineData("class P {\nlet X: Int = 1\nprivate init(x: String) { }\ninit(x Int) { }\n}")]
    [InlineData("enum P 5")]
    [InlineData("object P 5")]
    public void CallOfABrokenType_IsNotOneOfAFunctionFurtherOut(string type)
    {
        const string Uses = "func F(): String { let p: P = P(1); P(if true { 1 } else { 2 }).X; return P(1).X }";
        foreach (var function in (string[])["func P(n: Int): Int = n", "func P(n: Bool) { }"])
            AssertOnlySyntaxErrors($"class O {{\n{type}\n{Uses}\nclass I {{ {Uses} }}\n}}\n{function}\nfunc Main() {{ }}");

        // At the top level, a function of the name is an overload of the constructors.
        AssertOnlySyntaxErrors($"{type}\n{Uses}\nfunc P(n: Int): Int = n\nfunc Main() {{ }}");
        AssertOnlySyntaxErrors($"{type.Replace("P", "Print")}\n{Uses.Replace("P", "Print")}\nfunc Main() {{ }}");
    }

    [Theory]
    [InlineData("class P<T>(let X: Int)", "A generic class")]
    [InlineData("enum P { A, B }", "A nested enum")]
    [InlineData("object P { }", "A nested object")]
    [InlineData("interface P { }", "A nested interface")]
    public void CallOfAnUnsupportedType_IsNotOneOfAFunctionFurtherOut(string type, string subject)
    {
        const string Unsupported = "is not yet supported by the compiler";
        var (_, diagnostics, _) = Analyze($"class O {{ {type}\nfunc F(): String {{ let p = P; P<Int>(1); return P(1).X }} }}\nfunc P(n: Int): Int = n\nfunc Main() {{ }}");

        // The call with type arguments means the type too, not the function.
        Assert.Equal([$"{subject} {Unsupported}"], diagnostics.Select(static diagnostic => diagnostic.Message));
    }

    [Fact]
    public void CallOfAMethod_IsNotOneOfABrokenTypeFurtherOut()
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors("""
            class O {
                class P(let X Int)
                class I {
                    func P(n: Int): Int = n
                    func F(): String = P(1)
                    func G(): String = P("a")
                    func H() { P }
                }
                class J {
                    func P(a: Int, b: Double) { }
                    func P(a: Double, b: Int) { }
                    func F() { P(1, 1); P(if true { 1 } else { 2 }, 1) }
                }
            }
            func P(s: String): Int = 1
            func Main() { }
            """);

        // The call in 'G' may be one of the type.
        Assert.Equal(["SILK2009", "SILK2056", "SILK2056", "SILK2084"], diagnostics.Select(static diagnostic => diagnostic.Descriptor.Id).Order());
    }

    [Fact]
    public void AmbiguousMethodsFurtherInThanATypeWithABrokenConstructor_AreReported()
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors("""
            class O {
                class P {
                    init(a: Int, b: Double) { }
                    init(a: Double, b: Int) { }
                    init(a Int, b: Int) { }
                }
                class I {
                    func P(a: Int, b: Double) { }
                    func P(a: Double, b: Int) { }
                    func F() { P(1, 1) }
                }
                func F() { P(1, 1) }
            }
            func Main() { }
            """);

        // The call in 'O' may be one of the broken constructor.
        Assert.Equal(["The call to 'I.P' is ambiguous between 2 overloads"], diagnostics.Select(static diagnostic => diagnostic.Message));
    }

    [Theory]
    [InlineData("class P { init(x Int) { } }")]
    [InlineData("struct P { init(x Int) { } }")]
    public void TypeWithOnlyABrokenConstructor_IsNotTakenToHaveOneWithoutParameters(string type)
    {
        const string Other = "func P(): String = \"a\"";
        AssertOnlySyntaxErrors($"class O {{\n{type}\nfunc F(): String = P()\n}}\n{Other}\nfunc Main() {{ }}");
        AssertOnlySyntaxErrors($"{type}\n{Other}\nfunc Main() {{ let s: String = P() }}");
        AssertOnlySyntaxErrors($"{Other}\n{type}\nfunc Main() {{ let s: String = P() }}");
    }

    [Fact]
    public void TypeArgumentsBesideATypeWithABrokenConstructor_AreThoseOfTheGenericFunction()
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors("""
            class O {
                class P { init(x Int) { } }
                func F() { P<Int>(1) }
            }
            func P<T>(n: Int) { }
            func Main() { }
            """);

        // That is the error of its declaration; the call reports nothing more.
        Assert.Equal(["A generic function is not yet supported by the compiler"], diagnostics.Select(static diagnostic => diagnostic.Message));
    }

    [Fact]
    public void ArgumentsOfACallThatMayBeOneOfABrokenType_AreChecked()
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors("""
            class O {
                class P(let X Int)
                func F() { P(nope) }
            }
            func P(n: Int) { }
            func Main() { }
            """);

        Assert.Equal(["The name 'nope' does not exist in the current context"], diagnostics.Select(static diagnostic => diagnostic.Message));
    }

    [Theory]
    [InlineData("class P { init(x Int) { } }")]
    [InlineData("struct P { init(x Int) { } }")]
    [InlineData("class P { private init(x: Int) { }\ninit(x Int) { } }")]
    public void ArgumentsOfACallThatMayBeOneOfABrokenConstructor_AreChecked(string type)
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors($$"""
            {{type}}
            class O { {{type}} }
            func Main() {
                P(nope)
                P(x: nope)
                P(if true { nope } else { 1 })
                O.P(nope)
                P(1) { }
            }
            """);

        Assert.Equal(
            [
                .. Enumerable.Repeat("The name 'nope' does not exist in the current context", 4),
                "A trailing lambda is not yet supported by the compiler",
            ],
            diagnostics.Select(static diagnostic => diagnostic.Message));
    }

    [Fact]
    public void NameOfALocalObject_IsNotThatOfAMethod()
    {
        var (_, diagnostics, _) = Analyze("class O {\nfunc P(n: Int): Int = n\nfunc F() { object P { }; let z = P }\n}\nfunc Main() { }");

        Assert.Equal("SILK2015", Assert.Single(diagnostics).Descriptor.Id);
    }

    [Fact]
    public void ConditionalForAConstructorThatMayBeAnother_IsNotChecked()
        => AssertOnlySyntaxErrors("""
            class P {
                init(x: Int) { }
                init(x String) { }
            }
            class Q(x: Int) {
                init(x String) { }
                init(b: Bool, s: String) { self.init(if b { s } else { "b" }) }
            }
            func Main() { P(if true { "a" } else { "b" }) }
            """);

    [Fact]
    public void KnownConstructorOfATypeWithABrokenOne_IsStillCalled()
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors("""
            class O {
                class P { init(x: Int) { }
                init(x String) { } }
                func F() { P(1).X }
            }
            func P(n: Int): Int = n
            func Main() { }
            """);

        Assert.Equal(["The type 'P' has no member named 'X'"], diagnostics.Select(static diagnostic => diagnostic.Message));
    }
}

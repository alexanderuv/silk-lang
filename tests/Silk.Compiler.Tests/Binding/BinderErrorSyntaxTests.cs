using Silk.Compiler.Analysis;
using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lowering;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;
using Silk.Testing;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Binding after syntax errors. The parser already reported its error nodes, so binding
/// them reports nothing more. One rule decides what they contribute: an abandoned
/// construct that reached a declared name still declares it, typed <c>Error</c>;
/// everything else from it contributes nothing.
/// </summary>
public sealed class BinderErrorSyntaxTests
{
    // ---- What an abandoned construct contributes ----

    [Fact]
    public void AbandonedStatement_AddsNoDiagnostic()
    {
        AssertOnlySyntaxErrors("""
            func Main() {
                Print(1 +)
            }
            """);
    }

    [Theory]
    [InlineData("func F(: Int) { }\nfunc Main() { }")]
    [InlineData("func () { }\nfunc Main() { }")]
    [InlineData("import\nfunc Main() { }")]
    public void AbandonedTopLevelConstruct_AddsNoDiagnostic(string source)
    {
        AssertOnlySyntaxErrors(source);
    }

    [Theory]
    [InlineData("let x = )\nPrint(x)")]
    [InlineData("let x: = 1\nPrint(x + 1)")]
    [InlineData("var x = )\nx = 1\nPrint(x + 1)")]
    // A local function the parser abandoned declares its name too.
    [InlineData("func g( { }\ng(1)")]
    // So does one after a modifier that belongs only on a parameter.
    [InlineData("ref var x: Int = 1\nx = 2\nPrint(x + 1)")]
    [InlineData("vararg let x = 1\nPrint(x)")]
    [InlineData("private ref let x = 1\nPrint(x)")]
    [InlineData("ref func g() { }\ng()")]
    public void UseOfAbandonedLocal_AddsNoDiagnostic(string body)
    {
        AssertOnlySyntaxErrors($$"""
            func Main() {
            {{body}}
            }
            """);
    }

    // ---- An abandoned declaration named 'field' ----

    [Theory]
    [InlineData("let field = )\nfield = v")]
    [InlineData("let field = )\nif true { field = v }")]
    [InlineData("func field x() { }\nfield = \"a\"")]
    public void AbandonedLocalNamedFieldInAnAccessor_CanBeAssigned(string body)
    {
        // Nothing can have the name there, as for a local that is not broken.
        AssertOnlySyntaxErrors($"class A {{\nvar X: Int = 1 set(v) {{\n{body}\n}}\n}}\nfunc Main() {{ }}");
    }

    [Theory]
    [InlineData("var X: Int get() {\nlet field = )\nreturn field\n}")]
    [InlineData("var X: Int get() {\nfunc field x() { }\nreturn field\n}")]
    [InlineData("var X: Int get() {\nfor field in ) { }\nreturn field\n}")]
    [InlineData("var X: Int set(v) {\nlet field = )\nfield = v\n}")]
    public void AbandonedLocalNamedFieldInAnAccessor_LeavesUnknownHowThePropertyGetsItsValue(string property)
    {
        AssertOnlySyntaxErrors($"class A {{\n{property}\n}}\nfunc Main() {{ }}");
        AssertOnlySyntaxErrors($"{property}\nfunc Main() {{ }}");
    }

    [Theory]
    [InlineData("get() {\nlet field = )\nreturn field\n}")]
    [InlineData("get() {\nfor field in ) { }\nreturn field\n}")]
    [InlineData("get() = other set(v) {\nlet field = )\nfield = v\n}")]
    public void AbandonedLocalNamedFieldInAnAccessor_LeavesUnknownWhetherAStructHoldsTheValue(string accessors)
    {
        AssertOnlySyntaxErrors($"struct S(let A: Int) {{\nvar X: S {accessors.Replace("other", "S(1)", StringComparison.Ordinal)}\n}}\nfunc Main() {{ }}");
        AssertOnlySyntaxErrors($"struct S {{\nvar X = [1] {accessors.Replace("other", "[2]", StringComparison.Ordinal)}\n}}\nfunc Main() {{ }}");
    }

    [Fact]
    public void FieldUsedInOneAccessor_BesideAnAbandonedLocalOfThatNameInTheOther_IsTheBackingField()
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors(
            "struct S(let A: Int) {\nvar X: S get() = field set(v) {\nlet field = )\n}\n}\nfunc Main() { }");

        Assert.Same(DiagnosticDescriptors.Binder.StructContainsItself, Assert.Single(diagnostics).Descriptor);
    }

    [Theory]
    [InlineData("let field = )")]
    [InlineData("for field in ) { }")]
    [InlineData("let y = other.field )")]
    [InlineData("return field + )")]
    public void FieldOnlyInAnAbandonedStatement_LeavesUnknownWhetherThePropertyIsStored(string statement)
        => AssertOnlySyntaxErrors($$"""
            class A(let other: B) {
                var X: Int get() {
                    {{statement}}
                    return 1
                }
                func F() { X = 2 }
            }
            struct S(let other: B) {
                var X: S get() {
                    {{statement}}
                    return S(B(1))
                }
                var Items = [1] get() {
                    {{statement}}
                    return [2]
                }
            }
            class B(let field: Int)
            var Y: Int get() {
                {{statement}}
                return 1
            }
            func Main() { }
            """);

    // ---- An abandoned member with the name of a property ----

    [Theory]
    [InlineData("func Up( { }")]
    [InlineData("let Up String = \"a\"")]
    public void PropertyNamedLikeAnAbandonedMember_NeedsNoAssignment(string abandoned)
    {
        // The assignment may mean the abandoned one.
        foreach (var assignment in new[] { "Up = \"a\"", "self.Up = \"a\"", "Up = \"a\"\nF()\nPrint(Up)", "if true { (self).Up = \"a\" }" })
        {
            foreach (var keyword in new[] { "class", "struct" })
            {
                AssertOnlySyntaxErrors($"{keyword} P {{\nlet Up: String\n{abandoned}\ninit {{\n{assignment}\n}}\nfunc F() {{ }}\n}}\nfunc Main() {{ }}");
                AssertOnlySyntaxErrors($"{keyword} P {{\n{abandoned}\nvar Up: String\ninit(n: Int) {{\n{assignment}\n}}\nfunc F() {{ }}\n}}\nfunc Main() {{ }}");
            }
        }
    }

    [Fact]
    public void PropertyNamedLikeAMemberThatIsNotSupported_NeedsNoAssignment()
        => AssertErrors(
            "class P {\nlet Up: String\nfunc Up<T>(x: Int) { }\ninit { Up = \"a\" }\n}\nfunc Main() { }",
            "SILK2015 3:8: A generic method is not yet supported by the compiler");

    [Fact]
    public void AbandonedLocalWithANameInScope_DeclaresNothing()
    {
        AssertOnlySyntaxErrors("""
            func Main() {
                let x = 1
                let x = )
                Print(x + 1)
            }
            """);
    }

    [Fact]
    public void CallToAbandonedFunction_AddsNoDiagnostic()
    {
        AssertOnlySyntaxErrors("""
            func F(: Int) { }
            func Main() {
                F(1)
            }
            """);
    }

    [Fact]
    public void CallOfADeclaredFunctionNamedLikeAnAbandonedOne_AddsNoDiagnostic()
    {
        // The call may mean the abandoned one, as a call of a method does.
        AssertOnlySyntaxErrors("""
            func F(: Int) { }
            func F() { }
            func Main() {
                F(1)
            }
            """);
    }

    // ---- A local function that the parser abandoned ----

    [Theory]
    [InlineData("func G(a Int, b: Int) { }")]
    [InlineData("func G() Int { return 1 }")]
    [InlineData("func Int G() { return 1 }")]
    [InlineData("private Int G() { return 1 }")]
    [InlineData("func G(: Int) { }")]
    [InlineData("func let G(a: Int, b: Int) { }")]
    [InlineData("func var Int G() { return 1 }")]
    // Without its parameters, the name before the dot is that of the return type.
    [InlineData("func G System.Int32 { return 1 }")]
    [InlineData("func G System.Nullable<Int> { return 1 }")]
    [InlineData("func G<T> System.Int32 = 1")]
    public void AbandonedLocalFunction_HidesWhatHasItsNameFurtherOut(string function)
    {
        var uses = $$"""
            {{function}}
            G(1, 2)
            G<Int>(1, 2)
            let sum: Int = G(1, 2) + G
            G.Size
            G = 3
            if true { Print("${G(1, 2)}") }
            """;
        AssertOnlySyntaxErrors($"func Main() {{\n{uses}\n}}");
        AssertOnlySyntaxErrors($"func G(a: String) {{ }}\nfunc Main() {{\n{uses}\n}}");
        AssertOnlySyntaxErrors($"class G(a: String) {{ }}\nfunc Main() {{\n{uses}\n}}");
        AssertOnlySyntaxErrors($"class A {{\nfunc G(a: String) {{ }}\nfunc F() {{\n{uses}\n}}\n}}\nfunc Main() {{ }}");
        AssertOnlySyntaxErrors($"class A {{\nlet G: String = \"a\"\ninit {{\n{uses}\n}}\n}}\nfunc Main() {{ }}");
    }

    [Fact]
    public void CallOfAnAbandonedLocalFunctionNamedLikeABuiltIn_AddsNoDiagnostic()
        => AssertOnlySyntaxErrors("func Main() {\nfunc Print(a Int, b: Int) { }\nPrint(1, 2)\n}");

    [Theory]
    [InlineData("let G = 1\nfunc G(a Int, b: Int) { }\nG(1, 2)")]
    [InlineData("let G = )\nfunc G(a Int, b: Int) { }\nG(1, 2)")]
    // A value that cannot be called hides no function.
    [InlineData("func G(a Int, b: Int) { }\nif true {\nlet G = 1\nG(1, 2)\n}")]
    public void CallOfAnAbandonedLocalFunctionNamedLikeAVariable_AddsNoDiagnostic(string body)
        => AssertOnlySyntaxErrors($"func G(a: Int) {{ }}\nfunc Main() {{\n{body}\n}}");

    [Fact]
    public void CallInAnotherFunctionThanAnAbandonedLocalOne_IsReported()
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors("""
            func G(a: Int) { }
            func F() { func G(a Int, b: Int) { } }
            func Main() { G(1, 2) }
            """);

        Assert.Same(DiagnosticDescriptors.Binder.TooManyArguments, Assert.Single(diagnostics).Descriptor);
    }

    [Theory]
    [InlineData("func G System.Int32 { return 1 }")]
    [InlineData("func G System.Nullable<Int> { return 1 }")]
    public void AbandonedFunctionWithoutParametersBeforeADottedType_IsDeclared(string function)
    {
        AssertOnlySyntaxErrors($"{function}\nfunc Main() {{ G() }}");
        AssertOnlySyntaxErrors($"class A {{\n{function}\nfunc F() {{ G() }}\n}}\nfunc Main() {{ A().G() }}");
    }

    [Fact]
    public void AbandonedLocalFunctionNamedMain_IsNotTheEntryPoint()
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors("func F() {\nfunc Main( { }\n}");

        Assert.Same(DiagnosticDescriptors.Binder.MissingMainFunction, Assert.Single(diagnostics).Descriptor);
    }

    [Theory]
    [InlineData("func Main( { }")]
    [InlineData("public func Main( { }")]
    [InlineData("import func Main() { }")]
    [InlineData("func Main() 5")]
    public void AbandonedMain_IsDeclared(string source)
    {
        AssertOnlySyntaxErrors(source);
    }

    [Theory]
    [InlineData("class A {\n    func F() {\n        Print(1)\n}\nfunc Main() { }")]
    [InlineData("func F() {\n    Print(1)\nfunc Main() { }")]
    [InlineData("func F() {\n    let x =")]
    [InlineData("class A(x: Int {\n    func F() { }\nfunc Main() { }")]
    [InlineData("func F() {\n    Print({ 1)\n}\nfunc Main() { }")]
    [InlineData("func Main(x: Int) { }\nclass A {\nfunc Main() { }")] // The one in A may be the entry point.
    public void FileThatEndsInAnUnclosedBody_ReportsNoMissingMain(string source) => AssertOnlySyntaxErrors(source);

    /// <summary>
    /// The declarations after a missing <c>}</c> are read as part of the open body, so a use before it may mean one of them.
    /// </summary>
    [Theory]
    [InlineData("func G() { }", "G()")]
    [InlineData("func G(a: Int): Int {\n    return a\n}", "let x: Int = G(1) + 1")]
    [InlineData("private func G() = 1", "Print(G())")]
    [InlineData("private\nfunc G() = 1", "Print(G())")]
    [InlineData("func G<T>(a: T) { }", "G(1)")]
    [InlineData("func Print(a: Int, b: Int) { }", "Print(1, 2)")]
    [InlineData("let X: Int = 1", "Print(X + 1)")]
    [InlineData("let X = 1, Y = 2", "Print(X + Y)")]
    [InlineData("var X: Int = 1", "X = 2")]
    [InlineData("var X: Int\n    get() { return 1 }\n    set(v) { }", "X = 2")]
    [InlineData("class B(let X: Int) { }", "let b: B = B(1)\n    Print(b.X)")]
    [InlineData("open class B { }", "Print(B() == B())")]
    [InlineData("struct B { }", "B()")]
    [InlineData("interface B { }", "let b: B = 1")]
    [InlineData("object B { let X: Int = 1 }", "Print(B.X)")]
    [InlineData("enum B { X }", "Print(B.X)")]
    // Another declaration before it, on its line or not closed either.
    [InlineData("class C { }\nfunc H() { }; func G() { }", "G()")]
    [InlineData("func H() {\nfunc G() { }", "G()")]
    [InlineData("class C {\nlet X: Int = 1\nfunc G() { }", "G()")]
    [InlineData("func G() {", "G()")]
    // A broken one, or one in text that is skipped.
    [InlineData("func G(a Int) { }", "G(1)")]
    [InlineData("public X: Int = 1", "Print(X)")]
    [InlineData("public Int X = 1", "Print(X)")]
    [InlineData("func H( {\nfunc G() { }", "G()")]
    [InlineData("Print(1) func G() { }", "G()")]
    public void DeclarationAfterAMissingCloseBrace_IsKnownBeforeIt(string declaration, string use)
    {
        string[] unclosed =
        [
            "class A {\n    func F() {\n        Print(1)\n}",
            "class A {\n    func F() { }\n",
            "struct A {\n    let Z: Int = 1\n",
            "func F() {\n    Print(1)\n",
            "func F() {\n    if true {\n        Print(1)\n}",
            "let F = {\n    Print(1)\n",
        ];
        foreach (var body in unclosed)
            AssertOnlySyntaxErrors($"func Main() {{\n    {use}\n}}\n{body}\n{declaration}\n");
    }

    /// <summary>
    /// What such a type declares is not known, so a type that inherits from it lacks nothing.
    /// </summary>
    [Theory]
    [InlineData("class C : I { }")]
    [InlineData("struct C : I { }")]
    [InlineData("class C : B(), I { override func G() { } }")]
    [InlineData("class C : A(), I { }")]
    [InlineData("class C : A.I { }")]
    [InlineData("interface J : I { func Z() }\nclass C : J { override func Z() { } }")]
    public void TypeThatInheritsFromOneDeclaredAfterAMissingCloseBrace_AddsNoDiagnostic(string type)
    {
        var start = $"{type}\nfunc Main() {{\n    let i: I = C()\n    i.F()\n    C().F()\n}}\n";
        AssertOnlySyntaxErrors($"{start}class A {{\n    func H() {{\n}}\ninterface I {{\n    func F()\n}}\nopen class B {{ }}\n");

        // The interface itself never closes.
        AssertOnlySyntaxErrors($"{start}open class A {{ }}\nopen class B {{ open func G() {{ }} }}\ninterface I {{\n    func F()\n".Replace("A.I", "I", StringComparison.Ordinal));
    }

    /// <summary>
    /// Branches without a common type are right where an <c>Object</c> is taken, and in <c>Print</c>.
    /// </summary>
    [Theory]
    [InlineData("true ? 1 : \"a\"")]
    [InlineData("if true { 1 } else { \"a\" }")]
    [InlineData("when 1 { 1 -> 1; else -> \"b\" }")]
    [InlineData("true ? 1 : (true ? \"a\" : 'c')")]
    public void CallOfANameDeclaredAfterAMissingCloseBrace_TakesMixedBranches(string argument)
    {
        AssertOnlySyntaxErrors($"func Main() {{ Print({argument}) }}\nclass A {{ func Print() {{\n}}\n");
        AssertOnlySyntaxErrors($"func Main() {{ G({argument}); B({argument}); X({argument}); X.F({argument}) }}\nfunc F() {{\nfunc G() {{ }}\nclass B {{ }}\nlet X: Int = 1\n");
        AssertOnlySyntaxErrors($"func Main() {{ G({argument}) }}\nfunc G(a: Object $) {{ }}\n");
    }

    [Theory]
    [InlineData("import System.Text.StringBuilder", "class StringBuilder { }", "StringBuilder().Append(1)")]
    [InlineData("import B.C", "class B { class C { } }", "C()")]
    public void ImportOfANameDeclaredAfterAMissingCloseBrace_AddsNoDiagnostic(string import, string declaration, string use)
        => AssertOnlySyntaxErrors($"{import}\nfunc Main() {{ {use} }}\nclass A {{\n    func F() {{\n}}\n{declaration}\n");

    /// <summary>
    /// Which of the declarations a use means is not known, so an assignment that is right for one of them is not reported.
    /// </summary>
    [Fact]
    public void AssignmentToANameDeclaredAfterAMissingCloseBrace_AddsNoDiagnostic()
        => AssertOnlySyntaxErrors("func Main() { x = 2 }\nfunc F() {\n    let x = 1\n    if x > 1 {\n}\nvar x: Int = 0\n");

    [Theory]
    [InlineData("func Main(x: Int): Int = x")]
    [InlineData("func Main(x: Int): String = \"a\"\nfunc Main(x: String) { }")]
    [InlineData("let Main: Int = 1")]
    public void DeclarationNamedLikeAnAbandonedMain_IsNotCheckedAsTheEntryPoint(string other)
    {
        // The abandoned Main may be the entry point.
        AssertOnlySyntaxErrors($"func Main() -> Int {{ return 0 }}\n{other}");
        AssertOnlySyntaxErrors($"{other}\nfunc Main() 5");
    }

    /// <summary>
    /// A <c>;</c> before the rest of a function or property reports nothing about what the declaration lacks.
    /// </summary>
    [Theory]
    [InlineData("func X(): Int; { return 1 }")]
    [InlineData("func X(): Int; = 5")]
    [InlineData("func X(); : Int { return 1 }")]
    [InlineData("func X(); -> Int = 1")]
    [InlineData("func X();; { }")]
    public void RestOfAFunctionAfterASemicolon_ReportsNothingMore(string function)
    {
        AssertOnlySyntaxErrors($"class A {{\n{function}\n}}\nfunc Main() {{ Print(A().X()) }}");
        AssertOnlySyntaxErrors($"{function}\nfunc Main() {{ Print(X()) }}");
    }

    [Theory]
    [InlineData("var X; : Int = 1")]
    [InlineData("var X; = 1")]
    [InlineData("var X: Int; = 1")]
    [InlineData("var X: Int get() = 1; set(v) { }")]
    [InlineData("var X: Int get() = 1; private set")]
    public void RestOfAPropertyAfterASemicolon_ReportsNothingMore(string property)
    {
        AssertOnlySyntaxErrors($"class A {{\n{property}\n}}\nfunc Main() {{ Print(A().X); A().X = 2 }}");
        AssertOnlySyntaxErrors($"{property}\nfunc Main() {{ Print(X); X = 2 }}");
    }

    // ---- A broken line that may be an accessor of the property before it ----

    [Theory]
    [InlineData("static get() = 1")]
    [InlineData("public static get() = 1")]
    [InlineData("static public get() = 1")]
    [InlineData("public Int get() = 1")]
    [InlineData("public List<Int>? get() = 1")]
    [InlineData("func get() = 1")]
    [InlineData("public func get(): Int = 1")]
    [InlineData("func static get() = 1")]
    [InlineData("let get() = 1")]
    [InlineData("var set(v) { }")]
    [InlineData("subscript get() = 1")]
    [InlineData("[A] set(v) { }")]
    [InlineData("@Inline set(v) { }")]
    [InlineData("@Inline(1) set(v) { }")]
    [InlineData("@Inline\nget() = 1")]
    [InlineData("@Inline\npublic func get() = 1")]
    [InlineData("5\nprivate Y: Int")]
    [InlineData("[A] public func get() = 1")]
    [InlineData("static func get() = 1")]
    [InlineData("func get() = 1 let Q: Int = 1")]
    [InlineData("; get() = 1")]
    [InlineData("; get() = 1; let Q: Int = 1")]
    [InlineData("; getter() = 1; let Q: Int = 1")]
    [InlineData("foo; let Q: Int = 1")]
    [InlineData("; private set")]
    [InlineData(") get() = 1")]
    [InlineData("getter() = 1")]
    [InlineData("Get() = 1")]
    [InlineData("{ 1 }")]
    [InlineData("foo")]
    [InlineData("let = 5")]
    [InlineData("func () = 1")]
    [InlineData("let : Int = 5")]
    [InlineData("func -> Int { }")]
    [InlineData("let $set(v) { }")]
    [InlineData("var *set(value) { field = value }")]
    [InlineData("let $get(): Int = 1")]
    [InlineData("func $get() = 1")]
    [InlineData("func \"get\"() = 1")]
    [InlineData("var \"set\"(v) { }")]
    [InlineData("let : Int get() = 1")]
    public void BrokenLineAfterAProperty_LeavesItsAccessorsUnknown(string line)
    {
        foreach (var property in new[] { "var X: Int", "let X: Int", "var X: Int = 1" })
        {
            foreach (var keyword in new[] { "class", "struct" })
            {
                AssertOnlySyntaxErrors($$"""
                    {{keyword}} A {
                    {{property}}
                    {{line}}
                    }
                    func Main() {
                        let a = A()
                        a.X = 2
                        a.X += 1
                        Print(a.X)
                    }
                    """);
            }

            AssertOnlySyntaxErrors($$"""
                {{property}}
                {{line}}
                func Main() {
                    X = 2
                    X += 1
                    Print(X)
                }
                """);
        }
    }

    [Theory]
    [InlineData("var X: Int")]
    [InlineData("var X: Int = 1")]
    [InlineData("var X = 1")]
    [InlineData("var X: Int\nset(v) { }")]
    public void PropertyWithUnknownAccessors_HasAnUnknownType(string property)
        => AssertOnlySyntaxErrors($$"""
            class A {
            {{property}}
            static get() = 1
            }
            func Main() {
                let s: String = A().X
            }
            """);

    [Theory]
    [InlineData("class A {\nvar X: Int\nset(v) { field = v }\nstatic get() = 1\n}\nfunc Main() { A().X = 1 }")]
    [InlineData("class A {\nvar X: Int\nget() = 1\n@Inline set(v) { }\n}\nfunc Main() { A().X = 1 }")]
    [InlineData("var X: Int = 1\nget() = 1\npublic func set(v) { }\nfunc Main() { X = 1 }")]
    [InlineData("class A {\nvar X: Int\n[A]\n}\nfunc Main() { }")]
    [InlineData("class A {\nvar X: Int\n[A get() = 1\nfunc F() { }\n}\nfunc Main() { }")]
    [InlineData("struct A {\nvar X: Int\nget() = 1\n@Inline(1 set(v) { }\nfunc F() { }\n}\nfunc Main() {\nvar a = A()\na.X = 2\n}")]
    [InlineData("var X: Int\n[A set(v) { }\nfunc Main() { }")]
    [InlineData("class A {\nvar X: Int func get() = 1\n}\nfunc Main() { }")]
    [InlineData("var X: Int func get() = 1\nfunc Main() { }")]
    [InlineData("class A {\nlet X: Int\nstatic get() = 1\nfunc set_X(v: Int) { }\n}\nfunc Main() { }")]
    [InlineData("class A {\nvar X: Int\nstatic get() = 1\nfunc set_X(v: Int) { }\n}\nfunc Main() { }")]
    [InlineData("class A {\nvar X: Int\nstatic get() = 1\ninit() { Print(X) }\n}\nfunc Main() { }")]
    [InlineData("class A {\nvar X: Int\nstatic get() = 1\ninit() { F() }\nfunc F() { }\n}\nfunc Main() { }")]
    [InlineData("struct A {\nvar X: Int\n@Inline set(v) { }\nfunc F() { X = 2 }\n}\nfunc Main() { }")]
    [InlineData("struct P {\nvar N: Int = 1\n}\nstruct A {\nvar X: P\n@Inline set(v) { }\nfunc F() { X.N = 2 }\n}\nfunc Main() { }")]
    [InlineData("struct A {\nvar X: A\nstatic get() = A()\n}\nfunc Main() { }")]
    [InlineData("let A: Int = X\nlet X: Int\nstatic get() = 1\nfunc Main() { }")]
    public void PropertyWithUnknownAccessors_ReportsNothingThatDependsOnThem(string source) => AssertOnlySyntaxErrors(source);

    [Fact]
    public void FunctionNamedLikeABrokenAccessor_IsDeclared()
    {
        AssertOnlySyntaxErrors("""
            class A {
                let X: Int = 1
                func get(): Int = X
            }
            func Main() {
                Print(A().get())
            }
            """);
    }

    // ---- An error expression where a value is used ----
    // The parser abandons the whole statement on an error, so these trees are built by
    // hand: the identifier ERR in the source is replaced with an error expression.

    [Theory]
    [InlineData("Print(ERR + 1)")]
    [InlineData("Print(1 + ERR)")]
    [InlineData("Print(-ERR)")]
    [InlineData("Print(!ERR)")]
    [InlineData("Print(ERR)")]
    [InlineData("Print(ERR == \"a\")")]
    [InlineData("let x: Int = ERR")]
    [InlineData("let x: String = ERR + 1")]
    [InlineData("let x = ERR")]
    [InlineData("let x = ERR\nPrint(x + 1)")]
    [InlineData("var x = ERR\nx = 2\nPrint(x)")]
    public void ErrorExpression_AsOperandArgumentOrInitializer_AddsNoDiagnostic(string body)
    {
        var unit = WithErrorExpressions($$"""
            func Main() {
            {{body}}
            }
            """);
        DiagnosticBag syntaxDiagnostics = [];
        syntaxDiagnostics.Report(DiagnosticDescriptors.Parser.UnexpectedToken, unit.Declarations[0].Span, "ERR");
        Assert.Empty(Analyze(unit, syntaxDiagnostics).Diagnostics);
    }

    /// <summary>
    /// Parses <paramref name="source"/>, which must have no syntax errors and one function,
    /// and replaces each identifier <c>ERR</c> in its statements with an error expression.
    /// </summary>
    private static CompilationUnit WithErrorExpressions(string source)
    {
        var parser = new Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        var unit = parser.Parse();
        Assert.Empty(parser.Diagnostics);

        var function = Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
        var block = Assert.IsType<BlockFunctionBody>(function.Body).Block;
        var body = new BlockFunctionBody(new Block(block.OpenBrace, [.. block.Statements.Select(Splice)], block.Semicolons, block.CloseBrace));
        var spliced = new FunctionDeclaration(
            function.Modifiers, function.FuncKeyword, function.ExplicitInterface, function.Name, function.TypeParameters, function.OpenParen,
            function.Parameters, function.CloseParen, function.Colon, function.ReturnType, function.Constraints, body);
        return new CompilationUnit(unit.Source, unit.NamespaceDirective, unit.Imports, unit.Semicolons, [spliced], unit.EndOfFile);
    }

    private static Statement Splice(Statement statement) => statement switch
    {
        ExpressionStatement s => new ExpressionStatement(Splice(s.Expression), s.Semicolon),
        LocalDeclarationStatement s => new LocalDeclarationStatement(
            s.Modifiers, s.Keyword, s.Name, s.Colon, s.Type, s.EqualsToken,
            s.Initializer is null ? null : Splice(s.Initializer), s.ByKeyword, s.DelegateTarget, s.Accessors),
        _ => statement,
    };

    private static Expression Splice(Expression expression) => expression switch
    {
        IdentifierExpression { Name: "ERR" } e => new ErrorExpression(e.Span, "Expected expression", []),
        BinaryExpression e => new BinaryExpression(Splice(e.Left), e.Operator, Splice(e.Right)),
        UnaryExpression e => new UnaryExpression(e.Kind, Splice(e.Operand), e.OperatorTokens, e.IsPostfix),
        CallExpression e => new CallExpression(
            e.Callee,
            e.OpenParen,
            new SeparatedList<Argument>(
                [.. e.Arguments.Select(a => new Argument(a.Name, a.Colon, a.Ampersand, Splice(a.Expression)))],
                e.Arguments.Separators),
            e.CloseParen,
            e.TrailingLambda),
        _ => expression,
    };
}

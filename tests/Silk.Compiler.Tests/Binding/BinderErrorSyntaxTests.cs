using Silk.Compiler.Diagnostics;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Binding after syntax errors in a body. A body with one is not bound, so only the parser reports something about it.
/// </summary>
public sealed class BinderErrorSyntaxTests
{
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
    [InlineData("func g( { }\ng(1)")]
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

    [Fact]
    public void PropertyNamedLikeAMemberThatIsNotSupported_NeedsNoAssignment()
        => AssertErrors(
            "class P {\nlet Up: String\nfunc Up<T>(x: Int) { }\ninit { Up = \"a\" }\n}\nfunc Main() { }",
            "SILK2015 3:8: A generic method is not yet supported by the compiler");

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
}

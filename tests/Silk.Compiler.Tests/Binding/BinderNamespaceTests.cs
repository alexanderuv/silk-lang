using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Types and values live in separate namespaces: type positions look up types, and
/// expressions look up values, so one name can mean both without either hiding the other.
/// </summary>
public sealed class BinderNamespaceTests
{
    private static BoundVariableDeclaration DeclarationInMain(BoundProgram program, int statement)
        => Assert.IsType<BoundVariableDeclaration>(MainOf(program).Body.Statements[statement]);

    [Fact]
    public void Function_NamedLikeABuiltInType_IsDeclared()
    {
        var program = AssertNoDiagnostics("""
            func Int(value: Int): Int = value
            func Main() { }
            """);

        var function = Assert.Single(program.Functions, f => f.Symbol.Name == "Int").Symbol;
        Assert.Same(TypeSymbol.Int, function.Parameters[0].Type);
        Assert.Same(TypeSymbol.Int, function.ReturnType);
    }

    [Fact]
    public void Call_ToAFunctionNamedLikeABuiltInType_BindsToTheFunction()
    {
        var program = AssertNoDiagnostics("""
            func Int(): Int = 42
            func Main() {
                let answer: Int = Int()
            }
            """);

        var declaration = DeclarationInMain(program, 0);
        Assert.Same(TypeSymbol.Int, declaration.Variable.Type);
        var call = Assert.IsType<BoundCallExpression>(declaration.Initializer);
        Assert.Equal("Int", call.Function.Name);
        Assert.Equal(CallKind.ThisAssembly, call.Function.CallKind);
    }

    [Fact]
    public void Function_NamedLikeABuiltInTypeAlias_IsDeclared()
    {
        var program = AssertNoDiagnostics("""
            func Int32(): Int32 = 1
            func Main() {
                let one = Int32()
            }
            """);

        Assert.Same(TypeSymbol.Int, DeclarationInMain(program, 0).Variable.Type);
    }

    [Fact]
    public void LocalNamedLikeAType_DoesNotHideTheTypeInAnInnerAnnotation()
    {
        var program = AssertNoDiagnostics("""
            func Main() {
                let String = 1
                if (String > 0) {
                    let text: String = "positive"
                    Print(text)
                }
            }
            """);

        var ifStatement = Assert.IsType<BoundExpressionStatement>(MainOf(program).Body.Statements[1]);
        var then = Assert.IsType<BoundBlockExpression>(Assert.IsType<BoundIfExpression>(ifStatement.Expression).Then);
        var text = Assert.IsType<BoundVariableDeclaration>(then.Statements[0]);
        Assert.Same(TypeSymbol.String, text.Variable.Type);
    }

    [Fact]
    public void ParameterNamedLikeAType_DoesNotHideTheTypeInALocalAnnotation()
    {
        var program = AssertNoDiagnostics("""
            func Describe(Int: Int): String {
                let doubled: Int = Int * 2
                return "${doubled}"
            }
            func Main() { }
            """);

        var describe = Assert.Single(program.Functions, f => f.Symbol.Name == "Describe");
        var doubled = Assert.IsType<BoundVariableDeclaration>(describe.Body.Statements[0]);
        Assert.Same(TypeSymbol.Int, doubled.Variable.Type);
        Assert.IsType<BoundBinaryExpression>(doubled.Initializer);
    }

    [Fact]
    public void Identifier_NamingOnlyAType_IsATypeUsedAsAValue()
    {
        var diagnostic = AssertSingleError("""
            func Main() {
                let x = Int
            }
            """, DiagnosticDescriptors.Binder.TypeUsedAsValue, 2, 13);

        Assert.Equal("'Int' is a type and cannot be used as a value", diagnostic.Message);
    }

    [Fact]
    public void Annotation_NamingOnlyAFunction_IsAnUndefinedType()
    {
        var diagnostic = AssertSingleError("""
            func Describe(): String = "text"
            func Main() {
                let x: Describe = 1
            }
            """, DiagnosticDescriptors.Binder.UndefinedType, 3, 12);

        Assert.Contains("'Describe'", diagnostic.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("let m = Math", "Math", 13)]
    [InlineData("let p = Print", "Print", 13)]
    [InlineData("Print(Twice)", "Twice", 11)]
    [InlineData("Print(\"$Twice\")", "Twice", 12)]
    [InlineData("Twice.Length", "Twice", 5)]
    [InlineData("Twice.Call()", "Twice", 5)]
    [InlineData("let n = 1 + (Print)", "Print", 18)]
    public void Identifier_NamingAFunction_IsAFunctionThatMustBeCalled(string statement, string name, int column)
    {
        var diagnostic = AssertSingleError($$"""
            func Math(a: Int): Int = a
            func Twice(a: Int): Int = a * 2
            func Twice(a: Long): Long = a * 2
            func Main() {
                {{statement}}
            }
            """, DiagnosticDescriptors.Binder.FunctionUsedAsValue, 5, column);

        Assert.Equal($"'{name}' is a function and must be called", diagnostic.Message);
    }
}

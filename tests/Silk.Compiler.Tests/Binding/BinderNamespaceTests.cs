using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// A function can share its name with a type (rule 6.26.2): type positions look up types, and calls
/// look up both. No other value can have the name of a type (<see cref="BinderTypeNameTests"/>).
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

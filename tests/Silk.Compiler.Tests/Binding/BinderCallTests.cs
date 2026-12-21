using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;
using Silk.Testing;

namespace Silk.Compiler.Tests.Binding;

public sealed class BinderCallTests
{
    private static BoundProgram Bind(string source)
    {
        var sourceText = SourceText.From(source);
        var lexer = new Silk.Compiler.Lexer.Lexer(sourceText);
        var parser = new Parser(lexer);
        var compilationUnit = parser.Parse();
        var binder = new Binder(TestReferences.Core);
        return binder.Bind(compilationUnit);
    }

    [Fact]
    public void PrintCall_ResolvesToBuiltInFunction()
    {
        var source = """

            func Main() {
                Print("Hello, World!")
            }
            """;
        var program = Bind(source);
        var main = program.MainFunction;

        Assert.NotNull(main);
        var statement = Assert.IsType<BoundExpressionStatement>(main.Body.Statements[0]);
        var call = Assert.IsType<BoundCallExpression>(statement.Expression);

        Assert.Same(BuiltInFunctions.Print, call.Function);
        Assert.Equal(CallKind.Intrinsic, call.Function.CallKind);
        Assert.Same(TypeSymbol.Unit, call.Type);
    }

    [Fact]
    public void PrintCall_HasCorrectArguments()
    {
        var source = """

            func Main() {
                Print("Test")
            }
            """;
        var program = Bind(source);
        var main = program.MainFunction;

        Assert.NotNull(main);
        var statement = Assert.IsType<BoundExpressionStatement>(main.Body.Statements[0]);
        var call = Assert.IsType<BoundCallExpression>(statement.Expression);

        Assert.Single(call.Arguments);
        var arg = Assert.IsType<BoundLiteralExpression>(call.Arguments[0]);
        Assert.Equal("Test", arg.Value.BoxedValue);
    }

    [Fact]
    public void MainFunction_IsIdentified()
    {
        var source = """

            func Main() {
                Print("Hello")
            }
            """;
        var program = Bind(source);

        Assert.NotNull(program.MainFunction);
        Assert.Equal("Main", program.MainFunction.Symbol.Name);
    }

    [Fact]
    public void MainFunction_HasUnitReturnType()
    {
        var source = """

            func Main() {
                Print("Hello")
            }
            """;
        var program = Bind(source);

        Assert.NotNull(program.MainFunction);
        Assert.Same(TypeSymbol.Unit, program.MainFunction.Symbol.ReturnType);
    }
}

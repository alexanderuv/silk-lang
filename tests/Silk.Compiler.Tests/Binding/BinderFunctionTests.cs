using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;
using Silk.Testing;

namespace Silk.Compiler.Tests.Binding;

public sealed class BinderFunctionTests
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
    public void MultipleFunction_AreAllBound()
    {
        var source = """

            func Greet() {
                Print("Hi")
            }

            func Main() {
                Greet()
            }
            """;
        var program = Bind(source);

        Assert.Equal(2, program.Functions.Count);
        Assert.NotNull(program.MainFunction);
    }

    [Fact]
    public void UserFunction_CanBeCalledFromMain()
    {
        var source = """

            func Greet() {
                Print("Hello")
            }

            func Main() {
                Greet()
            }
            """;
        var program = Bind(source);
        var main = program.MainFunction;

        Assert.NotNull(main);
        var stmt = Assert.IsType<BoundExpressionStatement>(main.Body.Statements[0]);
        var call = Assert.IsType<BoundCallExpression>(stmt.Expression);

        Assert.Equal("Greet", call.Function.Name);
        Assert.Equal(CallKind.ThisAssembly, call.Function.CallKind);
    }

    [Fact]
    public void ForwardReference_ResolvesToFunction()
    {
        // Greet is defined AFTER Main but called from Main
        var source = """

            func Main() {
                Greet()
            }

            func Greet() {
                Print("Hi")
            }
            """;
        var program = Bind(source);
        var main = program.MainFunction;

        Assert.NotNull(main);
        var stmt = Assert.IsType<BoundExpressionStatement>(main.Body.Statements[0]);
        var call = Assert.IsType<BoundCallExpression>(stmt.Expression);

        Assert.Equal("Greet", call.Function.Name);
    }

    [Fact]
    public void FunctionWithParameters_BindsParameters()
    {
        var source = """

            func SayHello(name: String) {
                Print(name)
            }

            func Main() {
                SayHello("World")
            }
            """;
        var program = Bind(source);

        var sayHello = program.Functions.FirstOrDefault(f => f.Symbol.Name == "SayHello");
        Assert.NotNull(sayHello);
        Assert.Single(sayHello.Parameters);
        Assert.Equal("name", sayHello.Parameters[0].Name);
        Assert.Same(TypeSymbol.String, sayHello.Parameters[0].Type);
    }

    [Fact]
    public void ParameterReference_ResolvesToParameter()
    {
        var source = """

            func Greet(name: String) {
                Print(name)
            }

            func Main() {
                Greet("Test")
            }
            """;
        var program = Bind(source);

        var greet = program.Functions.FirstOrDefault(f => f.Symbol.Name == "Greet");
        Assert.NotNull(greet);

        var stmt = Assert.IsType<BoundExpressionStatement>(greet.Body.Statements[0]);
        var call = Assert.IsType<BoundCallExpression>(stmt.Expression);
        var arg = Assert.IsType<BoundParameterExpression>(call.Arguments[0]);

        Assert.Equal("name", arg.Parameter.Name);
        Assert.Same(greet.Symbol.Parameters[0], arg.Parameter);
    }
}

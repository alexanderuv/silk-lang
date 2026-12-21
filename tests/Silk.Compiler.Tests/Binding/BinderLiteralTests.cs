using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;
using Silk.Testing;

namespace Silk.Compiler.Tests.Binding;

public sealed class BinderLiteralTests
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
    public void StringLiteral_IsTypedAsString()
    {
        var source = """

            func Main() {
                Print("Hello")
            }
            """;
        var program = Bind(source);
        var main = program.MainFunction;

        Assert.NotNull(main);
        Assert.Single(main.Body.Statements);

        var statement = Assert.IsType<BoundExpressionStatement>(main.Body.Statements[0]);
        var call = Assert.IsType<BoundCallExpression>(statement.Expression);
        var arg = Assert.IsType<BoundLiteralExpression>(call.Arguments[0]);

        Assert.Equal("Hello", arg.Value.BoxedValue);
        Assert.Same(TypeSymbol.String, arg.Type);
    }

    [Fact]
    public void IntegerLiteral_IsTypedAsInt()
    {
        var source = """

            func Main() {
                Print(42)
            }
            """;
        var program = Bind(source);
        var main = program.MainFunction;

        Assert.NotNull(main);
        Assert.Single(main.Body.Statements);

        var statement = Assert.IsType<BoundExpressionStatement>(main.Body.Statements[0]);
        var call = Assert.IsType<BoundCallExpression>(statement.Expression);

        // Print expects string but we're passing int - this should still bind
        // (type checking comes later)
        var arg = Assert.IsType<BoundLiteralExpression>(call.Arguments[0]);
        Assert.Equal(42, arg.Value.BoxedValue);
        Assert.Same(TypeSymbol.Int, arg.Type);
    }
}

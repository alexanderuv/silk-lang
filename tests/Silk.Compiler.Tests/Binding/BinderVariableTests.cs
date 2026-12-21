using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;
using Silk.Testing;

namespace Silk.Compiler.Tests.Binding;

public sealed class BinderVariableTests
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
    public void LetDeclaration_CreatesVariable()
    {
        var source = """

            func Main() {
                let x = 42
                Print(x)
            }
            """;
        var program = Bind(source);
        var main = program.MainFunction;

        Assert.NotNull(main);
        Assert.Equal(2, main.Body.Statements.Count);

        var declaration = Assert.IsType<BoundVariableDeclaration>(main.Body.Statements[0]);
        Assert.Equal("x", declaration.Variable.Name);
        Assert.Same(TypeSymbol.Int, declaration.Variable.Type);

        var initializer = Assert.IsType<BoundLiteralExpression>(declaration.Initializer);
        Assert.Equal(42, initializer.Value.BoxedValue);
    }

    [Fact]
    public void VariableReference_ResolvesToDeclaredVariable()
    {
        var source = """

            func Main() {
                let msg = "Hello"
                Print(msg)
            }
            """;
        var program = Bind(source);
        var main = program.MainFunction;

        Assert.NotNull(main);
        Assert.Equal(2, main.Body.Statements.Count);

        // Check Print call references the variable
        var printStmt = Assert.IsType<BoundExpressionStatement>(main.Body.Statements[1]);
        var call = Assert.IsType<BoundCallExpression>(printStmt.Expression);
        var arg = Assert.IsType<BoundVariableExpression>(call.Arguments[0]);

        Assert.Equal("msg", arg.Variable.Name);
        Assert.Same(TypeSymbol.String, arg.Type);
    }

    [Fact]
    public void VariableDeclaration_InfersType()
    {
        var source = """

            func Main() {
                let name = "Silk"
            }
            """;
        var program = Bind(source);
        var main = program.MainFunction;

        Assert.NotNull(main);
        var declaration = Assert.IsType<BoundVariableDeclaration>(main.Body.Statements[0]);
        Assert.Same(TypeSymbol.String, declaration.Variable.Type);
    }
}

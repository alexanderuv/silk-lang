using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;
using Silk.Testing;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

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

    [Theory]
    [InlineData("let y: Unit")]
    [InlineData("var y: Unit")]
    [InlineData("let y: Void")]
    [InlineData("let y: System.Void")]
    [InlineData("let y: V")]
    [InlineData("let y: Unit = Print(1)")]
    [InlineData("let y: Unit = System.GC.Collect()")]
    [InlineData("let y: Unit = 1")]
    [InlineData("let y: Unit = if true { Print(1) } else { Print(2) }")]
    [InlineData("let y: Unit = return")]
    public void UnitVariable_ReportsOneDiagnosticAtItsTypeAnnotation(string declaration)
    {
        var d = AssertSingleError($$"""
            import System.Void as V
            func Main() {
                {{declaration}}
            }
            """, DiagnosticDescriptors.Binder.UnitVariable, 3, 12);
        Assert.Equal("Variable 'y' cannot have type 'Unit'", d.Message);
    }

    [Theory]
    [InlineData("Print(y)")]
    [InlineData("y = 1")]
    [InlineData("let z: Int = y")]
    [InlineData("Print(y.Length + 1)")]
    public void UnitVariable_WithUses_ReportsNothingMore(string use)
    {
        AssertSingleError($$"""
            func Main() {
                var y: Unit = Print(1)
                {{use}}
            }
            """, DiagnosticDescriptors.Binder.UnitVariable, 2, 12);
    }
}

using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;
using Silk.Testing;

namespace Silk.Compiler.Tests.Binding;

public sealed class BinderErrorTests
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
    public void UndefinedVariable_ReportsError()
    {
        var source = """

            func Main() {
                Print(x)
            }
            """;
        var program = Bind(source);

        Assert.True(program.Diagnostics.HasErrors);
        Assert.Contains(program.Diagnostics, d => d.Message.Contains("'x'"));
    }

    [Fact]
    public void UndefinedFunction_ReportsError()
    {
        var source = """

            func Main() {
                Unknown()
            }
            """;
        var program = Bind(source);

        Assert.True(program.Diagnostics.HasErrors);
        Assert.Contains(program.Diagnostics, d => d.Message.Contains("'Unknown'"));
    }

    [Fact]
    public void UseBeforeDeclaration_ReportsError()
    {
        var source = """

            func Main() {
                Print(x)
                let x = 42
            }
            """;
        var program = Bind(source);

        // x is used before it's declared, so should report undefined
        Assert.True(program.Diagnostics.HasErrors);
        Assert.Contains(program.Diagnostics, d => d.Message.Contains("'x'"));
    }

    [Fact]
    public void ValidProgram_NoErrors()
    {
        var source = """

            func Main() {
                let x = 42
                Print(x)
            }
            """;
        var program = Bind(source);

        Assert.False(program.Diagnostics.HasErrors);
    }
}

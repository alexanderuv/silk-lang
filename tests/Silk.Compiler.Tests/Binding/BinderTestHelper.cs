using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lowering;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Parses and binds Silk source, and asserts on the binder's diagnostics by id,
/// 1-based line:column, and message.
/// </summary>
internal static class BinderTestHelper
{
    public static (BoundProgram Program, SourceText Source) Bind(string source)
    {
        var sourceText = SourceText.From(source);
        var parser = new Parser(new Silk.Compiler.Lexer.Lexer(sourceText));
        var compilationUnit = parser.Parse();
        Assert.Empty(parser.Diagnostics);
        return (new Binder().Bind(compilationUnit), sourceText);
    }

    public static Diagnostic AssertSingleError(string source, DiagnosticDescriptor expected, int line, int column)
    {
        var (program, text) = Bind(source);
        var diagnostic = Assert.Single(program.Diagnostics);
        Assert.Equal(expected.Id, diagnostic.Descriptor.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal((line, column), text.GetLineAndColumn(diagnostic.Span.Start));
        return diagnostic;
    }

    public static BoundProgram AssertNoDiagnostics(string source)
    {
        var (program, _) = Bind(source);
        Assert.Empty(program.Diagnostics);
        return program;
    }

    /// <summary>
    /// Binds <c>func Main() { &lt;body&gt; }</c> and returns Main's bound statements.
    /// </summary>
    public static IReadOnlyList<BoundStatement> BindMainBody(string body)
    {
        var program = AssertNoDiagnostics($$"""
            func Main() {
            {{body}}
            }
            """);
        return MainOf(program).Body.Statements;
    }

    /// <summary>
    /// Returns <paramref name="program"/>'s <c>Main</c>, asserting that it has one.
    /// </summary>
    public static BoundFunction MainOf(BoundProgram program)
    {
        Assert.NotNull(program.MainFunction);
        return program.MainFunction;
    }

    /// <summary>
    /// Returns <paramref name="program"/>'s lowered <c>Main</c>, asserting that it has one.
    /// </summary>
    public static BoundFunction MainOf(LoweredProgram program)
    {
        Assert.NotNull(program.MainFunction);
        return program.MainFunction;
    }

    /// <summary>
    /// Binds <paramref name="body"/> as Main's body and returns the initializer of its
    /// last statement, which must be a variable declaration.
    /// </summary>
    public static BoundExpression BindLastInitializer(string body)
    {
        var declaration = Assert.IsType<BoundVariableDeclaration>(BindMainBody(body)[^1]);
        Assert.NotNull(declaration.Initializer);
        return declaration.Initializer;
    }
}

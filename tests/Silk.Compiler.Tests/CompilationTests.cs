using System.Collections.Immutable;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lowering;
using Silk.Compiler.Text;
using Silk.Testing;

namespace Silk.Compiler.Tests;

public sealed class CompilationTests
{
    private const string Source = """
        func Main() {
            Print("Hello")
        }
        """;

    private static Compilation CompilationThatThrows(Exception exception) =>
        new(SourceText.From(Source), CompilationOptions.Default, (_, _) => throw exception);

    [Fact]
    public void Compile_EmitsTheLoweredProgram()
    {
        const string source = """
            func Main() {
                for i in 1...3 {
                    Print(when i { in 1...2 -> "low $i"; else -> "high" })
                }
            }
            """;
        LoweredProgram? emitted = null;
        var compilation = new Compilation(SourceText.From(source), CompilationOptions.Default, (program, _) =>
        {
            emitted = program;
            return [];
        });

        Assert.Empty(compilation.Compile(new InMemoryAssemblyOutput()));

        Assert.NotNull(emitted);
        Assert.NotEmpty(emitted.Functions);
        LoweredTree.AssertLowered(emitted);
    }

    [Fact]
    public void Compile_WritesTheEmittedImageForTheTarget()
    {
        ImmutableArray<byte> image = [1, 2, 3];
        var output = new InMemoryAssemblyOutput();

        new Compilation(SourceText.From(Source), CompilationOptions.Default, (_, _) => image).Compile(output);

        Assert.True(output.IsWritten);
        Assert.Equal(image.ToArray(), output.Image.ToArray());
        Assert.Same(TargetFramework.Net10, output.Target);
    }

    [Fact]
    public async Task Compile_WithoutErrors_WritesARunnableAssembly()
    {
        var output = new InMemoryAssemblyOutput();

        var diagnostics = new Compilation(SourceText.From(Source), "program").Compile(output);

        Assert.False(diagnostics.HasErrors, string.Join(", ", diagnostics));
        Assert.True(output.IsWritten);
        using (var pe = new PEReader(output.Image))
        {
            var reader = pe.GetMetadataReader();
            Assert.Equal("program", reader.GetString(reader.GetAssemblyDefinition().Name));
        }

        var run = await ProgramRunner.RunImageAsync(output.Image);
        Assert.Null(run.Exception);
        Assert.Equal("Hello\n", run.Output);
    }

    [Fact]
    public void Compile_WithErrors_WritesNothing()
    {
        var output = new InMemoryAssemblyOutput();

        var diagnostics = new Compilation(SourceText.From("func Main() { let x: Int = \"text\" }"), "program").Compile(output);

        Assert.True(diagnostics.HasErrors);
        Assert.False(output.IsWritten);
    }

    [Fact]
    public void Compile_WithSyntaxErrors_WritesNothing()
    {
        var output = new InMemoryAssemblyOutput();
        var emitted = false;
        var compilation = new Compilation(SourceText.From("func Main() { let x = }"), CompilationOptions.Default, (_, _) =>
        {
            emitted = true;
            return [];
        });

        var diagnostics = compilation.Compile(output);

        Assert.True(diagnostics.HasErrors);
        Assert.False(emitted);
        Assert.False(output.IsWritten);
    }

    [Theory]
    [InlineData("Print(missing)", "SILK2001")]
    [InlineData("let = 1", "SILK1007")]
    [InlineData("", "SILK2351", "SILK2353")]
    public void Compile_ErrorsAboutNull_WritesNothing(string other, params string[] errors)
    {
        var output = new InMemoryAssemblyOutput();
        var source = SourceText.From($"func F(x: String?) {{\n{other}\nx.Length\nlet n: Int = null\n}}\nfunc Main() {{ }}");

        var diagnostics = new Compilation(source, "program").Compile(output);

        Assert.Equal(errors, diagnostics.Select(static diagnostic => diagnostic.Descriptor.Id));
        Assert.False(output.IsWritten);
    }

    [Fact]
    public void Compile_SyntaxErrorBeforeTypeError_ReportsBothInSourceOrder()
    {
        const string source = """
            func F() {
                let y =
            }

            func Main() {
                let x: Int = "text"
            }
            """;

        var diagnostics = new Compilation(SourceText.From(source), "program").Compile(new InMemoryAssemblyOutput());

        Assert.Equal(
            [DiagnosticDescriptors.Parser.UnexpectedToken, DiagnosticDescriptors.Binder.TypeMismatch],
            diagnostics.Select(diagnostic => diagnostic.Descriptor));
    }

    [Fact]
    public void Compile_TypeErrorBeforeSyntaxError_ReportsBothInSourceOrder()
    {
        const string source = """
            func Main() {
                let x: Int = "text"
            }

            func F() {
                let y =
            }
            """;

        var diagnostics = new Compilation(SourceText.From(source), "program").Compile(new InMemoryAssemblyOutput());

        Assert.Equal(
            [DiagnosticDescriptors.Binder.TypeMismatch, DiagnosticDescriptors.Parser.UnexpectedToken],
            diagnostics.Select(diagnostic => diagnostic.Descriptor));
    }

    [Fact]
    public void Compile_FlowErrorBeforeSyntaxAndTypeErrors_ReportsAllInSourceOrder()
    {
        // Flow analysis runs after binding, but its error comes first in the source.
        const string source = """
            func G(): Int {
            }
            func K() { let z = ) }
            func H() {
                let q: Int = "s"
            }
            func Main() { }
            """;

        var diagnostics = new Compilation(SourceText.From(source), "program").Compile(new InMemoryAssemblyOutput());

        Assert.Equal(
            [DiagnosticDescriptors.Binder.MissingReturnValue, DiagnosticDescriptors.Parser.UnexpectedToken, DiagnosticDescriptors.Binder.TypeMismatch],
            diagnostics.Select(diagnostic => diagnostic.Descriptor));
    }

    [Fact]
    public void Compile_DiagnosticsOfBodiesFirstBoundInOverloadTrials_AreReportedInSourceOrder()
    {
        // H and G are first bound while the overloads of Show are tried against the
        // conditional argument, H before G, but G's error comes first in the source.
        const string source = """
            func G() = H() + missingG
            func H() = missingH
            func Show(value: Int) { }
            func Show(value: String) { }
            func Main() {
                let c = true
                Show(if c { H() } else { mid + G() })
            }
            """;
        var text = SourceText.From(source);

        var diagnostics = new Compilation(text, "program").Compile(new InMemoryAssemblyOutput());

        Assert.Equal(
            [("missingG", 1, 18), ("missingH", 2, 12), ("mid", 7, 30)],
            diagnostics.Select(diagnostic =>
            {
                var (line, column) = text.GetLineAndColumn(diagnostic.Span.Start);
                return (source.Substring(diagnostic.Span.Start, diagnostic.Span.Length), line, column);
            }));
        Assert.All(diagnostics, diagnostic => Assert.Same(DiagnosticDescriptors.Binder.UndefinedIdentifier, diagnostic.Descriptor));
    }

    [Fact]
    public void Compile_ExceptionDuringCompilation_ReturnsInternalCompilerError()
    {
        var compilation = CompilationThatThrows(new InvalidOperationException("Unknown binary operator 'Foo'."));

        var diagnostics = compilation.Compile(new InMemoryAssemblyOutput());

        var diagnostic = Assert.Single(diagnostics);
        Assert.Same(DiagnosticDescriptors.Internal.InternalCompilerError, diagnostic.Descriptor);
        Assert.Equal("SILK9001", diagnostic.Descriptor.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal("Internal compiler error: Unknown binary operator 'Foo'.", diagnostic.Message);
    }

    [Fact]
    public void Compile_ExceptionDuringEmission_WritesNothing()
    {
        var output = new InMemoryAssemblyOutput();

        CompilationThatThrows(new InvalidOperationException("boom")).Compile(output);

        Assert.False(output.IsWritten);
    }

    [Fact]
    public void Compile_ExceptionWhileWriting_ReturnsInternalCompilerError()
    {
        var diagnostics = new Compilation(SourceText.From(Source), "program")
            .Compile(new ThrowingOutput(new IOException("The disk is full.")));

        var diagnostic = Assert.Single(diagnostics);
        Assert.Same(DiagnosticDescriptors.Internal.InternalCompilerError, diagnostic.Descriptor);
        Assert.Equal("Internal compiler error: The disk is full.", diagnostic.Message);
    }

    [Fact]
    public void Compile_Cancellation_IsNotSwallowed()
    {
        var compilation = CompilationThatThrows(new OperationCanceledException());

        Assert.Throws<OperationCanceledException>(() => compilation.Compile(new InMemoryAssemblyOutput()));
    }

    [Fact]
    public void Compile_NullOutput_Throws()
    {
        var compilation = new Compilation(SourceText.From(Source), "program");

        Assert.Throws<ArgumentNullException>("output", () => compilation.Compile(null!));
    }

    private sealed class ThrowingOutput(Exception exception) : IAssemblyOutput
    {
        public void Write(ImmutableArray<byte> image, TargetFramework target) => throw exception;
    }
}

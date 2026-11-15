using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Silk.Compiler;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;
using static Silk.Compiler.Diagnostics.DiagnosticDescriptors;

namespace Silk.Integration.Tests;

/// <summary>
/// Compiles every program under <c>fixtures/</c> as the command line does. Each fixture
/// either runs and prints the output pinned in <see cref="RunningFixtures"/>, or fails with
/// exactly the diagnostics pinned in <see cref="FailingFixtures"/>; a fixture in neither
/// table fails <see cref="EveryFixture_RunsOrFailsUnderTest"/>.
/// </summary>
public sealed class CompilationTests
{
    private static readonly string FixturesDirectory = Path.Combine(AppContext.BaseDirectory, "fixtures");

    /// <summary>
    /// Fixtures that compile, with the exact output each prints when run.
    /// </summary>
    public static TheoryData<string, string> RunningFixtures { get; } = new()
    {
        // Each range bound and `when` subject is evaluated once, in source order.
        {
            "control-flow.silk",
            """
            eval start
            eval end
            eval subject
            eval lo
            eval hi
            small 2
            eval subject
            eval lo
            eval hi
            medium
            eval subject
            eval lo
            eval hi
            odd, even, large

            """
        },
        { "functions.silk", "Hi\n" },
        { "hello-world.silk", "Hello, World!\n" },
        // More locals than the ldloc.0 to ldloc.3 opcodes reach.
        { "many-locals.silk", "e\n6\na\n" },
        // Parameters are readable at runtime; Parameters_HaveNamesInMetadata checks their names.
        { "parameters.silk", "echo\nanswer\n42\ntrue\n" },
        { "print-bool.silk", "true\nfalse\ntrue\n" },
        { "returns.silk", "7\nhello\ntrue\n5\n9\n" },
        { "variables.silk", "Silk\n" },
    };

    /// <summary>
    /// Fixtures that fail to compile, with every diagnostic each reports, in order, as
    /// <c>id line:column: message</c>.
    /// </summary>
    public static TheoryData<string, string[]> FailingFixtures { get; } = new()
    {
        // A backslash does not continue a string onto the next line, so both errors stay on that line.
        {
            "errors/backslash-at-line-end.silk",
            [
                $"{Lexer.InvalidEscapeSequence.Id} 2:15: Invalid escape sequence '\\'",
                $"{Lexer.UnterminatedString.Id} 2:14: Unterminated string literal",
            ]
        },
        { "errors/duplicate-local.silk", [$"{Binder.DuplicateSymbol.Id} 3:9: A symbol named 'x' is already defined in this scope"] },
        { "errors/int-overflow.silk", [$"{Binder.IntegerLiteralOutOfRange.Id} 2:19: Integer literal '128' is out of range for type 'Int8'"] },
        { "errors/local-type-mismatch.silk", [$"{Binder.TypeMismatch.Id} 2:18: Cannot convert type 'String' to 'Int'"] },
        { "errors/member-call.silk", [$"{Binder.UnsupportedConstruct.Id} 2:5: Calling a member is not yet supported by the compiler"] },
        // The abandoned 'let' leaves the '}' to its block: one error, no second one at the end of the file.
        { "errors/missing-initializer.silk", [$"{Parser.UnexpectedToken.Id} 3:1: Unexpected '}}'"] },
        { "errors/missing-main.silk", [$"{Binder.MissingMainFunction.Id} 1:1: Program does not contain a 'Main' function suitable for an entry point"] },
        { "errors/missing-return.silk", [$"{Binder.MissingReturnValue.Id} 1:6: Function 'F' must return a value of type 'Int'"] },
        { "errors/print-too-many-args.silk", [$"{Binder.TooManyArguments.Id} 2:16: Too many arguments for 'Print': it takes 1"] },
        // Tokens that start no member are reported once, over the whole run.
        { "errors/type-body-junk.silk", [$"{Parser.ExpectedMemberDeclaration.Id} 2:5: Expected member declaration"] },
        { "errors/undefined-function.silk", [$"{Binder.UndefinedFunction.Id} 2:5: The function 'Unknown' does not exist"] },
        // Diagnostics point at the real location of the undefined name.
        { "errors/undefined-variable.silk", [$"{Binder.UndefinedIdentifier.Id} 2:11: The name 'x' does not exist in the current context"] },
        // A local is not in scope before its declaration.
        { "errors/use-before-declaration.silk", [$"{Binder.UndefinedIdentifier.Id} 2:11: The name 'x' does not exist in the current context"] },
    };

    [Theory]
    [MemberData(nameof(RunningFixtures))]
    public Task RunningFixture_PrintsItsOutput(string fixture, string expectedOutput)
        => AssertFixtureRunsAsync(fixture, expectedOutput);

    [Theory]
    [MemberData(nameof(FailingFixtures))]
    public void FailingFixture_ReportsItsDiagnostics(string fixture, string[] expectedDiagnostics)
    {
        var sourceText = SourceText.From(File.ReadAllText(Path.Combine(FixturesDirectory, fixture)));
        var output = new InMemoryAssemblyOutput();

        var diagnostics = new Compilation(sourceText, "err").Compile(output);

        Assert.True(diagnostics.HasErrors, "Expected compilation to fail");
        Assert.False(output.IsWritten, "No assembly should be emitted when there are errors");
        Assert.Equal(expectedDiagnostics, diagnostics.Select(d =>
        {
            var (line, column) = sourceText.GetLineAndColumn(d.Span.Start);
            return $"{d.Descriptor.Id} {line}:{column}: {d.Message}";
        }));
    }

    [Fact]
    public void EveryFixture_RunsOrFailsUnderTest()
    {
        var onDisk = Directory.GetFiles(FixturesDirectory, "*.silk", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(FixturesDirectory, file).Replace('\\', '/'))
            .Order(StringComparer.Ordinal);
        var underTest = RunningFixtures.Select(row => (string)row[0])
            .Concat(FailingFixtures.Select(row => (string)row[0]))
            .Order(StringComparer.Ordinal);

        Assert.Equal(underTest, onDisk);
    }

    [Fact]
    public async Task Parameters_HaveNamesInMetadata()
    {
        await AssertFixtureRunsAsync("parameters.silk", "echo\nanswer\n42\ntrue\n", dllPath =>
        {
            using var stream = File.OpenRead(dllPath);
            using var pe = new PEReader(stream);
            var reader = pe.GetMetadataReader();

            var names = new Dictionary<string, string[]>();
            foreach (var handle in reader.MethodDefinitions)
            {
                var method = reader.GetMethodDefinition(handle);
                names[reader.GetString(method.Name)] = method.GetParameters()
                    .Select(p => reader.GetParameter(p))
                    .OrderBy(p => p.SequenceNumber)
                    .Select(p => reader.GetString(p.Name))
                    .ToArray();
            }

            Assert.Equal(["s"], names["Echo"]);
            Assert.Equal(["label", "count", "flag"], names["Describe"]);
            Assert.Empty(names["Main"]);
        });
    }

    /// <summary>
    /// Compiles <paramref name="fixture"/> to disk, as the command line does, passes the path of
    /// the assembly to <paramref name="inspectAssembly"/>, runs it and asserts on its output.
    /// </summary>
    private static async Task AssertFixtureRunsAsync(string fixture, string expectedOutput, Action<string>? inspectAssembly = null)
    {
        var sourceText = SourceText.From(File.ReadAllText(Path.Combine(FixturesDirectory, fixture)));
        var moduleName = Path.GetFileNameWithoutExtension(fixture);
        using var directory = new TemporaryDirectory();
        var outputPath = directory.Combine($"{moduleName}.dll");

        var diagnostics = new Compilation(sourceText, moduleName).Compile(new DiskAssemblyOutput(outputPath));

        Assert.False(diagnostics.HasErrors, $"Compilation failed with errors: {string.Join(", ", diagnostics)}");
        Assert.True(File.Exists(outputPath), "Output assembly was not created");

        inspectAssembly?.Invoke(outputPath);

        var (exitCode, output, error) = await ProgramRunner.RunAssemblyAsync(outputPath);

        Assert.Empty(error);
        Assert.Equal(0, exitCode);
        Assert.Equal(expectedOutput, output);
    }
}

using Silk.Compiler;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;

namespace Silk.Cli;

/// <summary>
/// The <c>silk</c> command-line driver.
/// </summary>
public static class Program
{
    /// <summary>
    /// Compiles the source file named in <paramref name="args"/>, writing to the console.
    /// </summary>
    /// <returns>The process exit code.</returns>
    public static int Main(string[] args) =>
        Run(args, Console.Out, Console.Error,
            (source, moduleName, outputPath, options) => new Compilation(source, moduleName, options).Compile(new DiskAssemblyOutput(outputPath)));

    /// <summary>
    /// Runs the command line <paramref name="args"/>, writing to <paramref name="stdout"/> and
    /// <paramref name="stderr"/>. <paramref name="compile"/> compiles a source into a module at an
    /// output path with the given options and returns its diagnostics.
    /// </summary>
    /// <returns>The process exit code.</returns>
    internal static int Run(
        string[] args,
        TextWriter stdout,
        TextWriter stderr,
        Func<SourceText, string, string, CompilationOptions, DiagnosticBag> compile)
    {
        if (args.Length == 0)
        {
            PrintUsage(stdout);
            return 1;
        }

        string? sourcePath = null;
        string? outputPath = null;
        var target = CompilationOptions.Default.TargetFramework;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "-o" or "--output":
                    if (i + 1 >= args.Length)
                    {
                        stderr.WriteLine("Error: -o/--output requires an argument");
                        return 1;
                    }
                    outputPath = args[++i];
                    break;

                case "--target":
                    if (i + 1 >= args.Length)
                    {
                        stderr.WriteLine($"Error: --target requires an argument. Valid targets: {ValidTargets}");
                        return 1;
                    }

                    var moniker = args[++i];
                    if (!TargetFramework.TryParse(moniker, out var parsed))
                    {
                        stderr.WriteLine($"Error: Unknown target '{moniker}'. Valid targets: {ValidTargets}");
                        return 1;
                    }
                    target = parsed;
                    break;

                case "-h" or "--help":
                    PrintUsage(stdout);
                    return 0;

                case var path when !path.StartsWith('-'):
                    if (sourcePath is not null)
                    {
                        stderr.WriteLine("Error: Multiple source files not supported");
                        return 1;
                    }
                    sourcePath = path;
                    break;

                case var option:
                    stderr.WriteLine($"Error: Unknown option '{option}'");
                    return 1;
            }
        }

        if (sourcePath is null)
        {
            stderr.WriteLine("Error: No source file specified");
            PrintUsage(stdout);
            return 1;
        }

        if (!File.Exists(sourcePath))
        {
            stderr.WriteLine($"Error: Source file not found: {sourcePath}");
            return 1;
        }

        // Default output path: same name as source with .dll extension
        outputPath ??= Path.ChangeExtension(sourcePath, ".dll");

        // Ensure output directory exists
        var outputDir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(outputDir))
        {
            Directory.CreateDirectory(outputDir);
        }

        var sourceText = SourceText.From(File.ReadAllText(sourcePath));
        var moduleName = Path.GetFileNameWithoutExtension(outputPath);

        var diagnostics = compile(sourceText, moduleName, outputPath, new CompilationOptions(target));

        // Format: file:line:column: severity: message, then a line for each note
        foreach (var line in diagnostics.SelectMany(diagnostic => DiagnosticFormatter.FormatLines(diagnostic, sourceText, sourcePath)))
        {
            stderr.WriteLine(line);
        }

        if (diagnostics.HasErrors)
        {
            return 1;
        }

        stdout.WriteLine($"Compilation succeeded: {outputPath}");
        return 0;
    }

    /// <summary>
    /// The monikers <c>--target</c> accepts, comma-separated.
    /// </summary>
    private static string ValidTargets => string.Join(", ", TargetFramework.All.Select(t => t.Moniker));

    private static void PrintUsage(TextWriter stdout)
    {
        var usage = $"""
            Usage: silk <source.silk> [-o <output.dll>] [--target <framework>]

            Options:
              -o, --output <path>        Specify output assembly path
              --target <framework>       Target framework: {ValidTargets} (default: {CompilationOptions.Default.TargetFramework.Moniker})
              -h, --help                 Show this help message
            """;
        stdout.WriteLine(usage.ReplaceLineEndings(stdout.NewLine));
    }
}

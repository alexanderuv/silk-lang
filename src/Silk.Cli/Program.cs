using Silk.Compiler;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;

namespace Silk.Cli;

public class Program
{
    public static int Main(string[] args) =>
        Run(args, Console.Out, Console.Error,
            (source, moduleName, outputPath, options) => new Compilation(source, moduleName, options).Compile(outputPath));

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
            var arg = args[i];

            if (arg == "-o" || arg == "--output")
            {
                if (i + 1 >= args.Length)
                {
                    stderr.WriteLine("Error: -o/--output requires an argument");
                    return 1;
                }
                outputPath = args[++i];
            }
            else if (arg == "--target")
            {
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
            }
            else if (arg == "-h" || arg == "--help")
            {
                PrintUsage(stdout);
                return 0;
            }
            else if (!arg.StartsWith("-"))
            {
                if (sourcePath != null)
                {
                    stderr.WriteLine("Error: Multiple source files not supported");
                    return 1;
                }
                sourcePath = arg;
            }
            else
            {
                stderr.WriteLine($"Error: Unknown option '{arg}'");
                return 1;
            }
        }

        if (sourcePath == null)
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
        if (outputPath == null)
        {
            outputPath = Path.ChangeExtension(sourcePath, ".dll");
        }

        // Ensure output directory exists
        var outputDir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
        {
            Directory.CreateDirectory(outputDir);
        }

        // Read source file
        var sourceText = SourceText.From(File.ReadAllText(sourcePath));

        // Get module name from output path
        var moduleName = Path.GetFileNameWithoutExtension(outputPath);

        // Compile
        var diagnostics = compile(sourceText, moduleName, outputPath, new CompilationOptions(target));

        // Report diagnostics
        if (diagnostics.Count > 0)
        {
            foreach (var diagnostic in diagnostics)
            {
                // Format: file:line:column: severity: message
                stderr.WriteLine(DiagnosticFormatter.Format(diagnostic, sourceText, sourcePath));
            }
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
        stdout.WriteLine("Usage: silk <source.silk> [-o <output.dll>] [--target <framework>]");
        stdout.WriteLine();
        stdout.WriteLine("Options:");
        stdout.WriteLine("  -o, --output <path>        Specify output assembly path");
        stdout.WriteLine($"  --target <framework>       Target framework: {ValidTargets} (default: {CompilationOptions.Default.TargetFramework.Moniker})");
        stdout.WriteLine("  -h, --help                 Show this help message");
    }
}

using Silk.Compiler;
using Silk.Compiler.Text;

namespace Silk.Cli;

public class Program
{
    public static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            PrintUsage();
            return 1;
        }

        string? sourcePath = null;
        string? outputPath = null;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];

            if (arg == "-o" || arg == "--output")
            {
                if (i + 1 >= args.Length)
                {
                    Console.Error.WriteLine("Error: -o/--output requires an argument");
                    return 1;
                }
                outputPath = args[++i];
            }
            else if (arg == "-h" || arg == "--help")
            {
                PrintUsage();
                return 0;
            }
            else if (!arg.StartsWith("-"))
            {
                if (sourcePath != null)
                {
                    Console.Error.WriteLine("Error: Multiple source files not supported");
                    return 1;
                }
                sourcePath = arg;
            }
            else
            {
                Console.Error.WriteLine($"Error: Unknown option '{arg}'");
                return 1;
            }
        }

        if (sourcePath == null)
        {
            Console.Error.WriteLine("Error: No source file specified");
            PrintUsage();
            return 1;
        }

        if (!File.Exists(sourcePath))
        {
            Console.Error.WriteLine($"Error: Source file not found: {sourcePath}");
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
        var compilation = new Compilation(sourceText, moduleName);
        var diagnostics = compilation.Compile(outputPath);

        // Report diagnostics
        if (diagnostics.Count > 0)
        {
            foreach (var diagnostic in diagnostics)
            {
                // Format: file:line:column: severity: message
                var line = 1;
                var column = 1;
                Console.Error.WriteLine($"{sourcePath}:{line}:{column}: {diagnostic.Severity.ToString().ToLower()}: {diagnostic.Message}");
            }
        }

        if (diagnostics.HasErrors)
        {
            return 1;
        }

        Console.WriteLine($"Compilation succeeded: {outputPath}");
        return 0;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("Usage: silk <source.silk> [-o <output.dll>]");
        Console.WriteLine();
        Console.WriteLine("Options:");
        Console.WriteLine("  -o, --output <path>    Specify output assembly path");
        Console.WriteLine("  -h, --help             Show this help message");
    }
}

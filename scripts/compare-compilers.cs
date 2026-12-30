#!/usr/bin/env dotnet
#:package Microsoft.CodeAnalysis.CSharp@5.0.0
#:project ../tests/Silk.TestLibrary/Silk.TestLibrary.csproj
#:property PublishAot=false
#:property TieredPGO=false
#:property ConcurrentGarbageCollection=false
#:property RootNamespace=CompareCompilers

// Compares what two builds of the compiler make of every source in the tests: the diagnostics in their order, and the
// emitted assembly. It does the same with programs that reference a Silk library: those that the tests write, and the sources that
// can be split into a library and a program. The old build compiles the library for both, so a difference comes from the program.
// It also puts mistakes into the sources and the programs, one at a time. Prints Markdown for a pull request.
//
// usage: dotnet run scripts/compare-compilers.cs -- <old> <new> [<mistakes>]
//
// <old> and <new> are commits, or folders with a built Silk.Compiler.dll. The sources are those of the current checkout.
// 20,000 mistakes are made if no number is given, spread evenly over all that are possible, and so the same in every run.
//
// This is a tool for #932 only, and goes away with it.

using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.Loader;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

if (args is ["--worker", var build])
{
    Worker.Serve(build);
    return 0;
}

if (args.Length is not (2 or 3))
{
    Console.Error.WriteLine("usage: dotnet run scripts/compare-compilers.cs -- <old> <new> [<mistakes>]");
    return 2;
}

var mistakeCount = args.Length == 3 ? int.Parse(args[2], CultureInfo.InvariantCulture) : 20_000;
var root = Commands.Run("git", "rev-parse", "--show-toplevel").Trim();
var temporary = Directory.CreateTempSubdirectory("compare-compilers-").FullName;
try
{
    string[] builds = [Commands.FindBuild(root, args[0], Path.Combine(temporary, "old")), Commands.FindBuild(root, args[1], Path.Combine(temporary, "new"))];
    var tests = Sources.ParseTests(root);
    var sources = Sources.Read(root, tests);
    List<Input> whole = [.. sources, .. await Libraries.Compile([.. TestLibraries.In(tests), .. Libraries.Split(sources)], builds[0], temporary)];
    Input[] inputs = [.. whole, .. Mistakes.In(whole, mistakeCount)];
    Console.Error.WriteLine($"{inputs.Length} inputs");

    var report = new Report();
    // Both builds compile the same input at the same time.
    await Worker.ForEach([.. inputs.Index()], builds, (item, workers) =>
    {
        var (i, input) = item;
        var (before, after) = Compile(input);
        var differences = Differences.Between(input, before, after);
        // Much in the tests of the compiler has no 'Main', and would never be emitted without one.
        if (differences.Count == 0 && after.LacksOnlyMain)
        {
            input = input with { Text = Sources.WithMain(input.Text) };
            (before, after) = Compile(input);
            differences = Differences.Between(input, before, after);
        }

        report.Add(i, input, after, differences);

        (Outcome Old, Outcome New) Compile(Input input)
        {
            var request = new Request(input.Text, "program", [.. input.Libraries.Select(library => library.Path)]);
            workers[0].Send(request);
            workers[1].Send(request);
            return (workers[0].Receive(), workers[1].Receive());
        }
    });
    report.Print(Console.Out);
    return 0;
}
finally
{
    Directory.Delete(temporary, recursive: true);
}

/// <summary>
/// A source to compile, which references <paramref name="Libraries"/>. <paramref name="Mistake"/> says what is wrong with it, if anything was put into it.
/// </summary>
internal sealed record Input(string Name, string Text, SilkLibrary[] Libraries, string? Mistake = null);

/// <summary>A Silk library that a program references, compiled to <paramref name="Path"/>.</summary>
internal sealed record SilkLibrary(string Text, string Path);

/// <summary>A program with the sources of its libraries. Each library references those before it.</summary>
internal sealed record Draft(string Name, string[] Libraries, string Program);

/// <summary>What a worker compiles. The library of the tests is always referenced, and not in <paramref name="References"/>.</summary>
internal sealed record Request(string Text, string AssemblyName, string[] References);

/// <summary>What a build says about a source at one place. The position is <c>line:column+length</c>.</summary>
internal sealed record Finding(string Id, string Position, string Severity, string Message, string Notes)
{
    public override string ToString() => $"{Id} {Position}: {Severity}: {Message}{Notes}";
}

/// <summary>What a build made of a source. <paramref name="Failure"/> says how it ended if it gave no answer.</summary>
internal sealed record Outcome(Finding[] Findings, byte[]? Image, string? Failure = null)
{
    private IEnumerable<Finding> Errors => Findings.Where(finding => finding.Severity == "Error");

    public bool HasErrors => Errors.Any();

    public bool LacksOnlyMain => Errors.Select(error => error.Id).SequenceEqual(["SILK2004"]);
}

/// <summary>One way in which two outcomes differ. Differences of one group are of the same kind. <paramref name="Methods"/> names those with other code.</summary>
internal sealed record Difference(string Group, string Details, string Methods = "");

internal static class Commands
{
    /// <summary>Returns the folder of the compiler that <paramref name="build"/> names, and builds it in <paramref name="target"/> if that is a commit.</summary>
    public static string FindBuild(string root, string build, string target)
    {
        if (File.Exists(Path.Combine(build, "Silk.Compiler.dll")))
            return Path.GetFullPath(build);

        Directory.CreateDirectory(target);
        var archive = Path.Combine(target, "src.tar");
        Run("git", "-C", root, "archive", "--output", archive, build, "src/Silk.Compiler");
        Run("tar", "-xf", archive, "-C", target);
        var output = Path.Combine(target, "build");
        Run("dotnet", "build", Path.Combine(target, "src", "Silk.Compiler"), "-c", "Release", "-o", output);
        return output;
    }

    public static string Run(string command, params string[] arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(command, arguments) { RedirectStandardOutput = true })!;
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0 ? output : throw new InvalidOperationException($"{command} {string.Join(' ', arguments)} failed: {output}");
    }
}

/// <summary>
/// A process that compiles one source after another with one build. A stack overflow ends a process, and a thread that hangs can't be stopped,
/// so neither may happen in the process that compares.
/// </summary>
internal sealed class Worker(string build) : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private const string Ready = "ready";
    private Process? _process;
    private Task<string?>? _firstError;
    private Task<string?>? _answer;
    private long _sentAt;

    /// <summary>Runs <paramref name="action"/> for each of <paramref name="items"/>, in as many lanes as fit. Each lane has a worker for each of <paramref name="builds"/>.</summary>
    public static Task ForEach<T>(IReadOnlyList<T> items, string[] builds, Action<T, Worker[]> action)
    {
        var next = -1;
        return Task.WhenAll(Enumerable.Range(0, Math.Max(1, Environment.ProcessorCount / builds.Length)).Select(_ => Task.Factory.StartNew(() =>
        {
            Worker[] workers = [.. builds.Select(build => new Worker(build))];
            try
            {
                for (int i; (i = Interlocked.Increment(ref next)) < items.Count;)
                    action(items[i], workers);
            }
            finally
            {
                Array.ForEach(workers, worker => worker.Dispose());
            }
        }, TaskCreationOptions.LongRunning)));
    }

    public Outcome Compile(Request request)
    {
        Send(request);
        return Receive();
    }

    public void Send(Request request)
    {
        if (_process is null)
        {
            _process = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, ["--worker", build])
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            })!;
            _process.StandardInput.AutoFlush = true;
            if (_process.StandardOutput.ReadLine() != Ready)
                throw new InvalidOperationException($"The compiler in {build} can't be used: {_process.StandardError.ReadToEnd()}");
            _firstError = _process.StandardError.ReadLineAsync();
        }

        _process.StandardInput.WriteLine(JsonSerializer.Serialize(request));
        _answer = _process.StandardOutput.ReadLineAsync();
        _sentAt = Stopwatch.GetTimestamp();
    }

    public Outcome Receive()
    {
        // The time counts from sending, so that both builds have the same while the lane waits for one after the other.
        var timeLeft = Timeout - Stopwatch.GetElapsedTime(_sentAt);
        // The runtime writes an error when it ends the process. After a stack overflow it goes on for long with a stack trace, so don't wait for the end.
        if (Task.WaitAny([_answer!, _firstError!], timeLeft > TimeSpan.Zero ? timeLeft : TimeSpan.Zero) == 0 && _answer!.Result is { } outcome)
            return JsonSerializer.Deserialize<Outcome>(outcome)!;

        var failure = _answer!.IsCompleted || _firstError!.IsCompleted ? $"the process ends ({_firstError!.Result})" : "no answer in time";
        Dispose();
        return new Outcome([], null, failure);
    }

    public void Dispose()
    {
        _process?.Kill();
        _process?.Dispose();
        _process = null;
    }

    /// <summary>Is the process: compiles the sources from the standard input with <paramref name="build"/>, until there are no more.</summary>
    public static void Serve(string build)
    {
        // The types are those of the build and not known here, hence 'dynamic'.
        var compiler = Assembly.LoadFrom(Path.Combine(build, "Silk.Compiler.dll"));
        Type Find(string name) => compiler.GetType($"Silk.Compiler.{name}", throwOnError: true)!;
        var sourceFrom = Find("Text.SourceText").GetMethod("From")!;
        dynamic framework = Find("TargetFramework").GetProperty("Net10")!.GetValue(null)!;
        dynamic options = Activator.CreateInstance(Find("CompilationOptions"), framework);
        var referencePaths = ((object)options).GetType().GetProperty("ReferencePaths")!;

        Console.Out.WriteLine(Ready);
        while (Console.In.ReadLine() is { } line)
        {
            var request = JsonSerializer.Deserialize<Request>(line)!;
            // The first is what the tests call 'WithLibrary'.
            referencePaths.SetValue(options, ImmutableArray.Create([typeof(Library).Assembly.Location, .. request.References]));
            dynamic source = sourceFrom.Invoke(null, [request.Text, ""])!;
            dynamic output = Activator.CreateInstance(Find("InMemoryAssemblyOutput"))!;
            dynamic compilation = Activator.CreateInstance(Find("Compilation"), source, request.AssemblyName, options);
            var findings = new List<Finding>();
            foreach (var diagnostic in (IEnumerable)compilation.Compile(output))
            {
                dynamic found = diagnostic;
                var notes = new StringBuilder();
                foreach (var note in found.Notes)
                    notes.Append($"\n    note {Position(note.Span)}: {note.Message}");
                findings.Add(new Finding(found.Descriptor.Id, Position(found.Span), found.Severity.ToString(), found.Message, notes.ToString()));
            }

            byte[]? image = output.IsWritten ? Enumerable.ToArray((IEnumerable<byte>)output.Image) : null;
            Console.Out.WriteLine(JsonSerializer.Serialize(new Outcome([.. findings], image)));

            string Position(dynamic span)
            {
                var (row, column) = ((int, int))source.GetLineAndColumn(span.Start);
                return $"{row}:{column}+{span.Length}";
            }
        }
    }
}

/// <summary>The sources of the tests.</summary>
internal static partial class Sources
{
    /// <summary>Parses the C# files of the tests. The path of each tree is that from <paramref name="root"/>.</summary>
    public static List<SyntaxTree> ParseTests(string root) => [.. Files(root, ".cs").Select(file => CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root, file)), path: file))];

    /// <summary>Reads every .silk file, and every string in <paramref name="tests"/> that looks like Silk and has no parts to fill in. Each text comes once.</summary>
    public static List<Input> Read(string root, List<SyntaxTree> tests)
    {
        var sources = Files(root, ".silk").Select(file => new Input(file, File.ReadAllText(Path.Combine(root, file)), [])).ToList();
        Console.Error.Write($"{sources.Count} files, ");
        sources.AddRange(tests.SelectMany(tree => tree.GetRoot().DescendantTokens())
            .Where(token => token.Kind() is SyntaxKind.StringLiteralToken or SyntaxKind.SingleLineRawStringLiteralToken or SyntaxKind.MultiLineRawStringLiteralToken)
            .Where(token => LooksLikeSilk(token.ValueText))
            .Select(token => new Input(Place(token), token.ValueText, [])));

        var distinct = sources.DistinctBy(source => source.Text).ToList();
        Console.Error.Write($"{distinct.Count} sources, ");
        return distinct;
    }

    public static bool LooksLikeSilk(string text) => Declaration.IsMatch(text);

    public static string WithMain(string text) => text + "\nfunc Main() { }\n";

    public static string Place(SyntaxNodeOrToken code) => $"{code.SyntaxTree!.FilePath}:{code.GetLocation()!.GetLineSpan().StartLinePosition.Line + 1}";

    private static IEnumerable<string> Files(string root, string extension)
        => Commands.Run("git", "-C", root, "ls-files", "tests").Split('\n').Where(file => file.EndsWith(extension, StringComparison.Ordinal)).Order(StringComparer.Ordinal);

    [GeneratedRegex(@"^\s*(\w+ )*(func|class|struct|interface|let|var|import|namespace) ", RegexOptions.Multiline)]
    private static partial Regex Declaration { get; }
}

/// <summary>Makes programs that reference a library.</summary>
internal static partial class Libraries
{
    /// <summary>
    /// Compiles the libraries of <paramref name="drafts"/> with <paramref name="build"/> into <paramref name="folder"/>.
    /// Returns the programs whose libraries have no errors.
    /// </summary>
    public static async Task<List<Input>> Compile(List<Draft> drafts, string build, string folder)
    {
        drafts = [.. drafts.DistinctBy(draft => string.Join('\0', [.. draft.Libraries, draft.Program]))];
        var programs = new Input?[drafts.Count];
        await Worker.ForEach([.. drafts.Index()], [build], (item, workers) =>
        {
            var (i, draft) = item;
            var target = Directory.CreateDirectory(Path.Combine(folder, "libraries", i.ToString(CultureInfo.InvariantCulture))).FullName;
            var libraries = new List<SilkLibrary>();
            foreach (var text in draft.Libraries)
            {
                var name = $"Library{libraries.Count}";
                var request = new Request(text, name, [.. libraries.Select(library => library.Path)]);
                var outcome = workers[0].Compile(request);
                if (outcome.LacksOnlyMain)
                    outcome = workers[0].Compile(request with { Text = Sources.WithMain(text) });
                // Without the program, the mistakes would be others too, and the run no longer like any other.
                if (outcome.Failure is { } failure)
                    throw new InvalidOperationException($"The old build fails for the library of {draft.Name}: {failure}");
                if (outcome.Image is not { } image)
                    return;

                var path = Path.Combine(target, $"{name}.dll");
                File.WriteAllBytes(path, image);
                libraries.Add(new SilkLibrary(text, path));
            }

            programs[i] = new Input(draft.Name, draft.Program, [.. libraries]);
        });

        List<Input> compiled = [.. programs.OfType<Input>()];
        Console.Error.Write($"{compiled.Count} of {drafts.Count} programs with a library, ");
        return compiled;
    }

    /// <summary>
    /// Splits <paramref name="sources"/>: the interfaces and open classes become a library, with every type that they name, and the rest is the
    /// program. Leaves out a source whose rest uses nothing of the library.
    /// </summary>
    public static IEnumerable<Draft> Split(List<Input> sources)
    {
        foreach (var source in sources)
        {
            int[] starts = [.. TopLevelDeclarations(source.Text)];
            var rest = starts.Zip([.. starts.Skip(1), source.Text.Length], (start, end) => source.Text[start..end]).ToList();
            var library = new List<string>();
            for (var added = rest.FindAll(IsForLibrary.IsMatch); added.Count > 0; added = rest.FindAll(part => IsNamedIn(library, part)))
            {
                library.AddRange(added);
                rest.RemoveAll(added.Contains);
            }

            if (!library.Exists(part => IsNamedIn(rest, part)))
                continue;

            // The imports, and the namespace, which both parts are in.
            var header = source.Text[..starts[0]];
            yield return new Draft(
                $"{source.Name}, split",
                [header + string.Join('\n', library.Select(part => Visibility.Replace(part, "public ", 1)))],
                header + string.Concat(rest));
        }

        static bool IsNamedIn(List<string> parts, string type)
            => TypeName.Match(type) is { Success: true, Value: var name } && parts.Exists(part => Tokens.In(part).Any(token => token.Value == name));
    }

    private static IEnumerable<int> TopLevelDeclarations(string text)
    {
        var depth = 0;
        var isAfterModifier = false;
        foreach (Match token in Tokens.In(text))
        {
            var isModifier = Modifier.IsMatch(token.Value);
            if (depth == 0 && !isAfterModifier && (isModifier || token.Value is "class" or "struct" or "interface" or "func" or "let" or "var"))
                yield return token.Index;
            isAfterModifier = isModifier;
            depth += token.Value is "{" or "(" or "[" ? 1 : token.Value is "}" or ")" or "]" ? -1 : 0;
        }
    }

    [GeneratedRegex("^(public|internal|private|protected|open|abstract|final|sealed|override|const|operator|infix|mutating|local)$")]
    private static partial Regex Modifier { get; }

    [GeneratedRegex(@"^(public )?(interface|(open|abstract) class) ")]
    private static partial Regex IsForLibrary { get; }

    [GeneratedRegex(@"^((public|internal|private) )?")]
    private static partial Regex Visibility { get; }

    [GeneratedRegex(@"(?<=^(\w+ )*(class|struct|interface) )\w+")]
    private static partial Regex TypeName { get; }
}

/// <summary>
/// Finds the programs that the tests compile with a Silk library. Reads the C# code instead of running the tests, so it knows only texts that
/// are written in place, in a constant or variable, or in the data of a theory. It doesn't see what a helper adds to its texts, and a library that a
/// test makes look like one of another language stays one of Silk here.
/// </summary>
internal static class TestLibraries
{
    public static List<Draft> In(List<SyntaxTree> tests)
    {
        var methods = tests.SelectMany(tree => tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()).ToList();
        // The helpers of the tests that compile what they get as libraries and as a program, with the places of these parameters.
        var helpers = methods.Select(method => (
                Name: method.Identifier.Text,
                Libraries: IndicesOf(method, "library", "libraries", "interfaces", "baseClass", "declarations"),
                Programs: IndicesOf(method, "program", "assert")))
            .Where(helper => helper is { Libraries: not [], Programs: not [] }).ToLookup(helper => helper.Name);
        return [.. methods.SelectMany(method => Data(method).SelectMany(data => Drafts(method, data)))];

        IEnumerable<Draft> Drafts(MethodDeclarationSyntax method, Dictionary<string, string?> data)
        {
            // One with an initializer has more than these two parts, so it is left out.
            foreach (var split in method.DescendantNodes().OfType<ObjectCreationExpressionSyntax>()
                .Where(split => split is { Type: IdentifierNameSyntax { Identifier.Text: "SplitProgram" }, Initializer: null }))
            {
                if (split.ArgumentList is { Arguments: [var library, var program] } && Text(library.Expression, data) is { } declarations && Text(program.Expression, data) is { } main)
                    yield return new Draft(Sources.Place(split), [WithImport(declarations)], WithImport(main));
            }

            foreach (var call in method.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                ExpressionSyntax[] arguments = [.. call.ArgumentList.Arguments.Select(argument => argument.Expression)];
                if (All(arguments.Select(argument => LibrariesOf(argument, data))) is not { } referenced)
                    continue;

                referenced = [.. referenced.Distinct()];
                var name = (call.Expression is MemberAccessExpressionSyntax access ? access.Name : call.Expression).ToString();
                foreach (var (_, libraries, programs) in helpers[name])
                {
                    if (arguments.Length <= Math.Max(libraries[^1], programs[^1]) || All(libraries.Select(i => Texts(arguments[i], data))) is not { } sources
                        || !sources.All(Sources.LooksLikeSilk))
                    {
                        continue;
                    }

                    foreach (var program in Programs(arguments[programs[0]], data).Where(Sources.LooksLikeSilk))
                        yield return new Draft(Sources.Place(call), [.. referenced, .. sources.Select(WithImport)], WithImport(program));
                }

                if (referenced.Length == 0 || helpers.Contains(name))
                    continue;
                foreach (var program in arguments.Select(argument => Text(argument, data)).OfType<string>().Where(Sources.LooksLikeSilk))
                    yield return new Draft(Sources.Place(call), referenced, program);
            }
        }
    }

    // Some helpers do it, and it does no harm for the others.
    private static string WithImport(string text) => $"import System\n{text}";

    private static int[] IndicesOf(MethodDeclarationSyntax method, params string[] names)
        => [.. method.ParameterList.Parameters.Index().Where(parameter => names.Contains(parameter.Item.Identifier.Text)).Select(parameter => parameter.Index)];

    /// <summary>Returns the texts of the parameters of <paramref name="method"/> in each of its runs.</summary>
    private static IEnumerable<Dictionary<string, string?>> Data(MethodDeclarationSyntax method)
    {
        var parameters = method.ParameterList.Parameters.Select(parameter => parameter.Identifier.Text);
        return method.AttributeLists.SelectMany(list => list.Attributes).Where(attribute => attribute.Name.ToString() == "InlineData")
            .Select(attribute => parameters.Zip(attribute.ArgumentList!.Arguments, (name, argument) => (name, Text(argument.Expression, []))).ToDictionary())
            .DefaultIfEmpty([]);
    }

    /// <summary>Returns the programs in <paramref name="argument"/>, a text or a lambda that compiles some.</summary>
    private static IEnumerable<string> Programs(ExpressionSyntax argument, Dictionary<string, string?> data)
    {
        if (argument is not ParenthesizedLambdaExpressionSyntax lambda)
            return Text(argument, data) is { } program ? [program] : [];

        // It gets the parts that are in no library, and here all are in one.
        var inLambda = new Dictionary<string, string?>(data);
        foreach (var parameter in lambda.ParameterList.Parameters)
            inLambda[parameter.Identifier.Text] = "";
        return lambda.DescendantNodes().OfType<ArgumentSyntax>().Select(part => Text(part.Expression, inLambda)).OfType<string>();
    }

    /// <summary>Returns the sources of the libraries that <paramref name="code"/> refers to, or <see langword="null"/> if one isn't known.</summary>
    private static string[]? LibrariesOf(SyntaxNode code, Dictionary<string, string?> data) => code switch
    {
        ObjectCreationExpressionSyntax { Type: IdentifierNameSyntax { Identifier.Text: "SilkLibrary" }, ArgumentList: { } arguments } => Library(arguments, data),
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.Text: "OfAnotherLanguage" }, ArgumentList: var arguments } => Library(arguments, data),
        ConditionalExpressionSyntax choice when Text(choice.Condition, data) is { } condition => LibrariesOf(condition == "true" ? choice.WhenTrue : choice.WhenFalse, data),
        IdentifierNameSyntax name when IsAssigned(name) => null,
        IdentifierNameSyntax name => ValueOf(name) is { } value ? LibrariesOf(value, data) : [],
        LambdaExpressionSyntax => [],
        _ => All(code.ChildNodes().Select(part => LibrariesOf(part, data))),
    };

    /// <summary>Returns the source of a library that is created with <paramref name="arguments"/>, after those of the libraries in its options.</summary>
    private static string[]? Library(ArgumentListSyntax arguments, Dictionary<string, string?> data)
        => All([.. arguments.Arguments.Skip(2).Select(options => LibrariesOf(options, data)), Texts(arguments.Arguments[1].Expression, data)]);

    private static string[]? Texts(ExpressionSyntax expression, Dictionary<string, string?> data)
        => expression is CollectionExpressionSyntax { Elements: var elements }
            ? All(elements.Select(element => element is ExpressionElementSyntax { Expression: var item } ? Texts(item, data) : null))
            : Text(expression, data) is { } text ? [text] : null;

    /// <summary>Joins <paramref name="parts"/>, or returns <see langword="null"/> if one of them isn't known.</summary>
    private static string[]? All(IEnumerable<string[]?> parts) => parts.ToList() is var known && known.Contains(null) ? null : [.. known.SelectMany(part => part!)];

    /// <summary>Returns the text that <paramref name="expression"/> stands for, or <see langword="null"/> if that isn't known.</summary>
    private static string? Text(ExpressionSyntax expression, Dictionary<string, string?> data) => expression switch
    {
        LiteralExpressionSyntax literal => literal.Token.ValueText,
        ParenthesizedExpressionSyntax { Expression: var inner } => Text(inner, data),
        BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression } sum => Join([Text(sum.Left, data), Text(sum.Right, data)]),
        InterpolatedStringExpressionSyntax text => Join(text.Contents.Select(part => part switch
        {
            // The token still has two braces for each.
            InterpolatedStringTextSyntax { TextToken.ValueText: var written } => written.Replace("{{", "{").Replace("}}", "}"),
            InterpolationSyntax { AlignmentClause: null, FormatClause: null, Expression: var value } => Text(value, data),
            _ => null,
        })),
        ConditionalExpressionSyntax choice => Text(choice.Condition, data) switch
        {
            "true" => Text(choice.WhenTrue, data),
            "false" => Text(choice.WhenFalse, data),
            _ => null,
        },
        IdentifierNameSyntax name when IsAssigned(name) => null,
        IdentifierNameSyntax name when data.TryGetValue(name.Identifier.Text, out var value) => value,
        IdentifierNameSyntax name => ValueOf(name) is { } value ? Text(value, data) : null,
        _ => null,
    };

    private static string? Join(IEnumerable<string?> parts) => parts.ToList() is var known && known.Contains(null) ? null : string.Concat(known);

    /// <summary>Says whether the method assigns to the variable or parameter that is called <paramref name="name"/>, so that its first value may not be the one used.</summary>
    private static bool IsAssigned(IdentifierNameSyntax name)
        => name.Ancestors().OfType<MethodDeclarationSyntax>().SelectMany(method => method.DescendantNodes()).OfType<AssignmentExpressionSyntax>()
            .Any(assignment => assignment is { Left: IdentifierNameSyntax left, Parent: not InitializerExpressionSyntax } && left.Identifier.Text == name.Identifier.Text);

    /// <summary>Returns the first value of the variable, constant or field that is called <paramref name="name"/>, if there is one.</summary>
    private static ExpressionSyntax? ValueOf(IdentifierNameSyntax name)
    {
        var variables = name.Ancestors().OfType<MethodDeclarationSyntax>().SelectMany(method => method.DescendantNodes()).OfType<VariableDeclaratorSyntax>()
            .Where(variable => variable.Span.End < name.SpanStart).Reverse();
        var fields = name.Ancestors().OfType<TypeDeclarationSyntax>().SelectMany(type => type.Members).OfType<FieldDeclarationSyntax>()
            .SelectMany(field => field.Declaration.Variables).Where(field => !field.Contains(name));
        return variables.Concat(fields).FirstOrDefault(variable => variable.Identifier.Text == name.Identifier.Text)?.Initializer?.Value;
    }
}

/// <summary>Puts mistakes into a source.</summary>
internal static class Mistakes
{
    /// <summary>
    /// Returns <paramref name="count"/> variants of <paramref name="sources"/> with one token deleted or one word misspelled, spread evenly over
    /// all there are.
    /// </summary>
    public static IEnumerable<Input> In(List<Input> sources, int count)
    {
        var all = sources.SelectMany(source => Tokens.In(source.Text).Where(token => !token.Value.StartsWith("//", StringComparison.Ordinal))
            .SelectMany(token => char.IsLetter(token.Value[0]) ? new[] { (source, token, ""), (source, token, token.Value + "x") } : [(source, token, "")]))
            .ToList();
        Console.Error.Write($"{all.Count} possible mistakes, ");
        count = Math.Min(count, all.Count);
        for (var i = 0; i < count; i++)
        {
            var (source, token, replacement) = all[(int)((long)i * all.Count / count)];
            var line = source.Text.AsSpan(0, token.Index).Count('\n') + 1;
            yield return source with
            {
                Text = source.Text.Remove(token.Index, token.Length).Insert(token.Index, replacement),
                Mistake = replacement == "" ? $"without '{token.Value}' in line {line}" : $"with '{replacement}' in line {line}",
            };
        }
    }
}

/// <summary>The tokens of a source.</summary>
internal static partial class Tokens
{
    public static MatchCollection In(string text) => Token.Matches(text);

    // Not the lexer of a build, so that the mistakes stay the same when the lexer changes. The parts of a string with '$' are tokens of their own.
    [GeneratedRegex("""//.*|"[^"$\\\n]*"|\w+|[-+*/%=!<>]=|=>|->|&&|\|\||\?\?=?|\?\.|\+\+|--|\S""")]
    private static partial Regex Token { get; }
}

/// <summary>Finds how two outcomes differ.</summary>
internal static class Differences
{
    /// <summary>Returns the differences between what the two builds made of <paramref name="input"/>, and a failure of both.</summary>
    public static List<Difference> Between(Input input, Outcome old, Outcome @new)
    {
        if (old.Failure != @new.Failure)
            return [new Difference($"old: {old.Failure ?? "an answer"}, new: {@new.Failure ?? "an answer"}", "")];
        if (old.Failure is { } failure)
            return [new Difference($"both: {failure}", "")];

        var differences = new List<Difference>();
        if (CompareFindings(old.Findings, @new.Findings) is { } findings)
            differences.Add(findings);
        else if (old.Findings.FirstOrDefault(finding => finding.Id == "SILK9001") is { } crash)
            differences.Add(new Difference("both: SILK9001", crash.ToString()));

        if (old.Image is { } before && @new.Image is { } after)
        {
            if (!before.AsSpan().SequenceEqual(after))
                differences.Add(Images.Compare(before, after, input.Libraries));
        }
        else if (old.Image != @new.Image && old.HasErrors == @new.HasErrors)
        {
            differences.Add(new Difference(old.Image is null ? "old: no assembly, new: an assembly" : "old: an assembly, new: no assembly", ""));
        }

        return differences;
    }

    private static Difference? CompareFindings(Finding[] old, Finding[] @new)
    {
        // For each finding of the new build, the index of the one of the old build that it is taken for, or -1.
        var partners = new int[@new.Length];
        Array.Fill(partners, -1);
        Pair((left, right) => left == right);
        Pair((left, right) => left.Id == right.Id && left.Position == right.Position);
        Pair((left, right) => left.Id == right.Id && left.Message == right.Message);
        Pair((left, right) => left.Id == right.Id);

        var gone = old.Where((_, i) => !partners.Contains(i)).ToList();
        var added = @new.Where((_, i) => partners[i] < 0).ToList();
        var changed = @new.Zip(partners).Where(pair => pair.Second >= 0 && old[pair.Second] != pair.First).Select(pair => (Old: old[pair.Second], New: pair.First)).ToList();
        // Findings come in the order of their positions, so one that moved says nothing about the order.
        var unmoved = @new.Zip(partners).Where(pair => pair.Second >= 0 && old[pair.Second].Position == pair.First.Position).Select(pair => pair.Second).ToList();
        var isReordered = !unmoved.SequenceEqual(unmoved.Order());

        var changes = new SortedSet<string>(StringComparer.Ordinal);
        changes.UnionWith(gone.Select(finding => $"{finding.Id} is gone"));
        changes.UnionWith(added.Select(finding => $"{finding.Id} is new"));
        changes.UnionWith(changed.Select(pair => $"{pair.New.Id} has another {ChangedPart(pair.Old, pair.New)}"));
        if (isReordered)
            changes.Add("another order");
        if (changes.Count == 0)
            return null;

        var details = isReordered
            ? Lines("-", old) + Lines("+", @new)
            : Lines("-", gone.Concat(changed.Select(pair => pair.Old))) + Lines("+", added.Concat(changed.Select(pair => pair.New)));
        return new Difference(string.Join(", ", changes), details);

        void Pair(Func<Finding, Finding, bool> isSame)
        {
            for (var i = 0; i < partners.Length; i++)
            {
                for (var k = 0; k < old.Length && partners[i] < 0; k++)
                {
                    if (isSame(old[k], @new[i]) && !partners.Contains(k))
                        partners[i] = k;
                }
            }
        }
    }

    private static string ChangedPart(Finding old, Finding @new)
        => old.Position != @new.Position ? "position"
        : old.Severity != @new.Severity ? "severity"
        : old.Message != @new.Message ? "message"
        : "note";

    private static string Lines(string sign, IEnumerable<Finding> findings) => string.Concat(findings.Select(finding => $"{sign} {finding}\n"));
}

/// <summary>Collects how the outcomes differ.</summary>
internal sealed class Report
{
    private const int MaxGroups = 25;
    private const int MaxPlaces = 3;
    private const int MaxLines = 20;
    private readonly ConcurrentDictionary<string, ConcurrentBag<(int Index, Input Input, Difference Difference)>> _groups = new();
    private int _sources, _programs, _mistakes, _compiled, _rejected, _different;

    public void Add(int index, Input input, Outcome @new, List<Difference> differences)
    {
        Interlocked.Increment(ref input.Mistake is not null ? ref _mistakes : ref input.Libraries.Length > 0 ? ref _programs : ref _sources);
        Interlocked.Increment(ref @new.Image is null ? ref _rejected : ref _compiled);
        if (differences.Count > 0)
            Interlocked.Increment(ref _different);
        foreach (var difference in differences)
            _groups.GetOrAdd(difference.Group, _ => []).Add((index, input, difference));
    }

    public void Print(TextWriter output)
    {
        output.WriteLine($"{_sources} sources, {_programs} programs with a library and {_mistakes} mistakes: {_compiled} compile and {_rejected} don't with the new build.");
        output.WriteLine($"{_different} differ or fail, in {_groups.Count} groups.");
        var groups = _groups.OrderByDescending(group => group.Value.Count).ThenBy(group => group.Key, StringComparer.Ordinal).ToList();
        foreach (var (group, members) in groups.Take(MaxGroups))
        {
            var ordered = members.OrderBy(member => member.Input.Text.Length).ThenBy(member => member.Input.Text, StringComparer.Ordinal).ThenBy(member => member.Index).ToList();
            output.WriteLine($"\n**{members.Count} × {group}**");
            foreach (var (_, input, difference) in ordered.Take(MaxPlaces))
                output.WriteLine(string.Join(' ', new[] { "-", input.Name, input.Mistake, difference.Methods }.Where(part => !string.IsNullOrEmpty(part))));
            foreach (var library in ordered[0].Input.Libraries)
                output.WriteLine($"Library:\n```\n{Shorten(library.Text)}\n```");
            output.WriteLine($"```\n{Shorten(ordered[0].Input.Text)}\n```");
            if (ordered[0].Difference.Details is not "" and var details)
                output.WriteLine($"```diff\n{Shorten(details)}\n```");
        }

        if (groups.Count > MaxGroups)
            output.WriteLine($"\nAnd {groups.Count - MaxGroups} groups with {groups.Skip(MaxGroups).Sum(group => group.Value.Count)} more.");
    }

    private static string Shorten(string text)
    {
        var lines = text.TrimEnd().Split('\n');
        return lines.Length <= MaxLines ? string.Join('\n', lines) : string.Join('\n', lines.Take(MaxLines)) + $"\n… {lines.Length - MaxLines} more lines";
    }
}

/// <summary>Compares two emitted assemblies that aren't the same bytes, by what their methods and tables say.</summary>
internal static class Images
{
    private static readonly FrozenDictionary<short, OpCode> OpCodesByValue = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(field => (OpCode)field.GetValue(null)!).ToFrozenDictionary(code => code.Value);

    private const int MaxNames = 3;

    public static Difference Compare(byte[] old, byte[] @new, SilkLibrary[] libraries)
    {
        try
        {
            var (before, after) = (Methods(old, libraries), Methods(@new, libraries));
            string[] names = [.. before.Keys.Union(after.Keys).Where(name => !before.GetValueOrDefault(name, []).SequenceEqual(after.GetValueOrDefault(name, [])))
                .Order(StringComparer.Ordinal)];
            if (names.Length == 0)
                return new Difference(CompareMetadata(old, @new) is { } metadata ? $"the same methods, but other metadata: {metadata}" : "the same methods and metadata, but other bytes", "");

            var details = new StringBuilder();
            var changes = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var name in names)
            {
                var (left, right) = (before.GetValueOrDefault(name, []), after.GetValueOrDefault(name, []));
                var same = left.Zip(right).TakeWhile(pair => pair.First == pair.Second).Count();
                var (gone, added) = (left.ElementAtOrDefault(same), right.ElementAtOrDefault(same));
                var (comesLater, cameLater) = (right.ElementAtOrDefault(same + 1) == gone, left.ElementAtOrDefault(same + 1) == added);
                details.Append($"  {name}\n  {left.ElementAtOrDefault(same - 1)}\n- {gone}\n+ {added}\n");
                changes.Add(left.Length == 0 ? "a new method"
                    : right.Length == 0 ? "a method is gone"
                    : comesLater && cameLater ? $"'{Subject(gone)}' and '{Subject(added)}' are swapped"
                    : comesLater ? $"'{Subject(added)}' is new"
                    : cameLater ? $"'{Subject(gone)}' is gone"
                    : Subject(gone) == Subject(added) ? $"another '{Subject(gone)}'"
                    : $"'{Subject(gone)}' is now '{Subject(added)}'");
            }

            details.Append($"  metadata: {CompareMetadata(old, @new) ?? "the same"}");
            var places = $"in {string.Join(" and ", names.Take(MaxNames))}{(names.Length > MaxNames ? $" and {names.Length - MaxNames} more" : "")}";
            return new Difference($"other code: {string.Join(", ", changes)}", details.ToString(), places);
        }
        catch (Exception exception)
        {
            // An invalid assembly, which reading can fail for in any way. That is a result too.
            return new Difference("other bytes, in an assembly that can't be read", exception.Message);
        }
    }

    /// <summary>Returns the first word of a line of <see cref="Describe"/>, which says what the line is about.</summary>
    private static string Subject(string? line) => line?.Split(' ')[0] ?? "nothing";

    /// <summary>
    /// Returns the parts of each method. The instructions come before what often changes with them, so that the first difference shows the cause.
    /// What the instructions refer to is written by name, because the numbers in the bytes change with every type or member that is added before.
    /// </summary>
    private static Dictionary<string, string[]> Methods(byte[] image, SilkLibrary[] libraries)
    {
        var context = new AssemblyLoadContext(name: null, isCollectible: true);
        context.Resolving += (_, name) => libraries.FirstOrDefault(library => Path.GetFileNameWithoutExtension(library.Path) == name.Name) is { } library
            ? context.LoadFromAssemblyPath(library.Path)
            : null;
        try
        {
            const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
            return context.LoadFromStream(new MemoryStream(image)).GetTypes()
                .SelectMany(type => type.GetMethods(All).Concat<MethodBase>(type.GetConstructors(All)))
                .ToDictionary(Name, method => Describe(method).ToArray());
        }
        finally
        {
            context.Unload();
        }
    }

    private static string Name(MemberInfo member) => member is Type ? member.ToString()! : $"{member.DeclaringType}: {member}";

    private static IEnumerable<string> Describe(MethodBase method)
    {
        yield return $"attributes {method.Attributes}, {method.MethodImplementationFlags}";
        if (method.GetMethodBody() is not { } body)
            yield break;

        Type[] typeArguments = method.DeclaringType!.GetGenericArguments();
        Type[] methodArguments = method.IsGenericMethod ? method.GetGenericArguments() : [];
        var il = body.GetILAsByteArray()!;
        var targets = new List<string>();
        for (var at = 0; at < il.Length;)
        {
            var code = OpCodesByValue[il[at] == 0xFE ? (short)(0xFE00 | il[at + 1]) : il[at]];
            at += code.Size;
            var operand = at;
            at += code.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, at),
                _ => 4,
            };
            var value = Convert.ToHexString(il, operand, at - operand);
            if (code.OperandType is OperandType.InlineBrTarget or OperandType.ShortInlineBrTarget or OperandType.InlineSwitch)
            {
                targets.Add(value);
                value = "";
            }

            yield return $"{code} " + code.OperandType switch
            {
                OperandType.InlineString => JsonSerializer.Serialize(method.Module.ResolveString(BitConverter.ToInt32(il, operand))),
                OperandType.InlineField or OperandType.InlineMethod or OperandType.InlineTok or OperandType.InlineType
                    => Name(method.Module.ResolveMember(BitConverter.ToInt32(il, operand), typeArguments, methodArguments)!),
                _ => value,
            };
        }

        yield return "(end)";
        yield return $"locals {(body.InitLocals ? "init " : "")}{string.Join(", ", body.LocalVariables)}";
        yield return $"targets {string.Join(' ', targets)}";
        foreach (var clause in body.ExceptionHandlingClauses)
            yield return $"handler {clause}";
        yield return $"stack {body.MaxStackSize}";
    }

    /// <summary>Says how many rows each table has more or less, or, if there is no such table, which tables and heaps have other content.</summary>
    /// <returns><see langword="null"/> if nothing differs.</returns>
    private static string? CompareMetadata(byte[] old, byte[] @new)
    {
        using var before = new PEReader(ImmutableArray.Create(old));
        using var after = new PEReader(ImmutableArray.Create(@new));
        var (left, right) = (before.GetMetadataReader(), after.GetMetadataReader());
        var tables = Enum.GetValues<TableIndex>();
        string[] rows = [.. tables.Select(table => (Table: table, Rows: right.GetTableRowCount(table) - left.GetTableRowCount(table)))
            .Where(change => change.Rows != 0).Select(change => $"{change.Table} {change.Rows:+0;-0}")];
        if (rows.Length > 0)
            return string.Join(", ", rows);

        var (oldBytes, newBytes) = (before.GetMetadata().GetContent(), after.GetMetadata().GetContent());
        // The GUID heap has the module version ID, a hash of everything else.
        var contents = tables.Where(table => !Table(left, oldBytes, table).SequenceEqual(Table(right, newBytes, table))).Select(table => table.ToString())
            .Concat(new[] { HeapIndex.String, HeapIndex.Blob, HeapIndex.UserString }
                .Where(heap => !Heap(left, oldBytes, heap).SequenceEqual(Heap(right, newBytes, heap))).Select(heap => $"the {heap} heap"));
        return string.Join(", ", contents) is { Length: > 0 } names ? $"other content in {names}" : null;

        static ReadOnlySpan<byte> Table(MetadataReader reader, ImmutableArray<byte> bytes, TableIndex table)
            => bytes.AsSpan().Slice(reader.GetTableMetadataOffset(table), reader.GetTableRowSize(table) * reader.GetTableRowCount(table));

        static ReadOnlySpan<byte> Heap(MetadataReader reader, ImmutableArray<byte> bytes, HeapIndex heap)
            => bytes.AsSpan().Slice(reader.GetHeapMetadataOffset(heap), reader.GetHeapSize(heap));
    }
}

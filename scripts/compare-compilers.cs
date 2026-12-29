#!/usr/bin/env dotnet
#:package Microsoft.CodeAnalysis.CSharp@5.0.0
#:project ../tests/Silk.TestLibrary/Silk.TestLibrary.csproj
#:property PublishAot=false
#:property TieredPGO=false
#:property ConcurrentGarbageCollection=false
#:property RootNamespace=CompareCompilers

// Compares what two builds of the compiler make of every source in the tests: the diagnostics in their order, and the
// emitted assembly. It does the same with mistakes put into each source, one at a time. Prints Markdown for a pull request.
//
// usage: dotnet run scripts/compare-compilers.cs -- <old> <new> [<mistakes>]
//
// <old> and <new> are commits, or folders with a built Silk.Compiler.dll. The sources are those of the current checkout.
// 20,000 mistakes are made if no number is given, spread evenly over all that are possible, and so the same in every run.
//
// This is a tool for #932 only, and goes away with it.

using System.Collections;
using System.Collections.Concurrent;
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
    var sources = Sources.Read(root);
    Input[] inputs = [.. sources, .. Mistakes.In(sources, mistakeCount)];
    Console.Error.WriteLine($"{inputs.Length} inputs");

    var report = new Report();
    var next = -1;
    // Each lane has a process for either build, and both compile the same input at the same time.
    var lanes = Enumerable.Range(0, Math.Max(1, Environment.ProcessorCount / 2)).Select(_ => Task.Factory.StartNew(() =>
    {
        using var old = new Worker(builds[0]);
        using var @new = new Worker(builds[1]);
        for (int i; (i = Interlocked.Increment(ref next)) < inputs.Length;)
        {
            var input = inputs[i];
            var (before, after) = Compile(input);
            // Much in the tests of the compiler has no 'Main', and would never be emitted without one.
            if ((before.Findings, after.Findings) is ([{ Id: "SILK2004" }], [{ Id: "SILK2004" }]))
            {
                input = input with { Text = input.Text + "\nfunc Main() { }\n" };
                (before, after) = Compile(input);
            }

            report.Add(input, before, after);
        }

        (Outcome Old, Outcome New) Compile(Input input)
        {
            old.Send(input.Text);
            @new.Send(input.Text);
            return (old.Receive(), @new.Receive());
        }
    }, TaskCreationOptions.LongRunning));
    await Task.WhenAll(lanes);
    report.Print(Console.Out);
    return 0;
}
finally
{
    Directory.Delete(temporary, recursive: true);
}

/// <summary>A source to compile. <paramref name="Mistake"/> says what is wrong with it, if anything was put into it.</summary>
internal sealed record Input(string Name, string Text, string? Mistake = null);

/// <summary>What a build says about a source at one place. The position is <c>line:column+length</c>.</summary>
internal sealed record Finding(string Id, string Position, string Message, string Notes)
{
    public override string ToString() => $"{Id} {Position}: {Message}{Notes}";
}

/// <summary>What a build made of a source. <paramref name="Failure"/> says how it ended if it gave no answer.</summary>
internal sealed record Outcome(Finding[] Findings, byte[]? Image, string? Failure = null);

/// <summary>How two outcomes differ. Differences of one group are of the same kind. <paramref name="Methods"/> names those with other code.</summary>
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

    public void Send(string source)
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

        _process.StandardInput.WriteLine(JsonSerializer.Serialize(source));
    }

    public Outcome Receive()
    {
        // The runtime writes an error when it ends the process. After a stack overflow it goes on for long with a stack trace, so don't wait for the end.
        var answer = _process!.StandardOutput.ReadLineAsync();
        if (Task.WaitAny([answer, _firstError!], Timeout) == 0 && answer.Result is { } outcome)
            return JsonSerializer.Deserialize<Outcome>(outcome)!;

        var failure = answer.IsCompleted || _firstError!.IsCompleted ? $"the process ends ({_firstError!.Result})" : "no answer in time";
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
        // What the tests call 'WithLibrary'.
        ((object)options).GetType().GetProperty("ReferencePaths")!.SetValue(options, System.Collections.Immutable.ImmutableArray.Create(typeof(Library).Assembly.Location));

        Console.Out.WriteLine(Ready);
        while (Console.In.ReadLine() is { } line)
        {
            dynamic source = sourceFrom.Invoke(null, [JsonSerializer.Deserialize<string>(line), ""])!;
            dynamic output = Activator.CreateInstance(Find("InMemoryAssemblyOutput"))!;
            dynamic compilation = Activator.CreateInstance(Find("Compilation"), source, "program", options);
            var findings = new List<Finding>();
            foreach (var diagnostic in (IEnumerable)compilation.Compile(output))
            {
                dynamic found = diagnostic;
                var notes = new StringBuilder();
                foreach (var note in found.Notes)
                    notes.Append($"\n    note {Position(note.Span)}: {note.Message}");
                findings.Add(new Finding(found.Descriptor.Id, Position(found.Span), $"{found.Severity}: {found.Message}", notes.ToString()));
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
    /// <summary>Reads every .silk file, and every string in the C# tests that looks like Silk and has no parts to fill in. Each text comes once.</summary>
    public static List<Input> Read(string root)
    {
        var files = Commands.Run("git", "-C", root, "ls-files", "tests").Split('\n').Order(StringComparer.Ordinal).ToList();
        var sources = files.Where(file => file.EndsWith(".silk", StringComparison.Ordinal))
            .Select(file => new Input(file, File.ReadAllText(Path.Combine(root, file)))).ToList();
        Console.Error.Write($"{sources.Count} files, ");
        foreach (var file in files.Where(file => file.EndsWith(".cs", StringComparison.Ordinal)))
        {
            var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root, file)));
            sources.AddRange(tree.GetRoot().DescendantTokens()
                .Where(token => token.Kind() is SyntaxKind.StringLiteralToken or SyntaxKind.SingleLineRawStringLiteralToken or SyntaxKind.MultiLineRawStringLiteralToken)
                .Where(token => Declaration.IsMatch(token.ValueText))
                .Select(token => new Input($"{file}:{tree.GetLineSpan(token.Span).StartLinePosition.Line + 1}", token.ValueText)));
        }

        var distinct = sources.DistinctBy(source => source.Text).ToList();
        Console.Error.Write($"{distinct.Count} sources, ");
        return distinct;
    }

    [GeneratedRegex(@"^\s*(\w+ )*(func|class|struct|interface|let|var|import|namespace) ", RegexOptions.Multiline)]
    private static partial Regex Declaration { get; }
}

/// <summary>Puts mistakes into a source.</summary>
internal static partial class Mistakes
{
    /// <summary>
    /// Returns <paramref name="count"/> variants of <paramref name="sources"/> with one token deleted or one word misspelled, spread evenly over
    /// all there are.
    /// </summary>
    public static IEnumerable<Input> In(List<Input> sources, int count)
    {
        var all = sources.SelectMany(source => Token.Matches(source.Text).Where(token => !token.Value.StartsWith("//", StringComparison.Ordinal))
            .SelectMany(token => char.IsLetter(token.Value[0]) ? new[] { (source, token, ""), (source, token, token.Value + "x") } : [(source, token, "")]))
            .ToList();
        Console.Error.Write($"{all.Count} possible mistakes, ");
        count = Math.Min(count, all.Count);
        for (var i = 0; i < count; i++)
        {
            var (source, token, replacement) = all[(int)((long)i * all.Count / count)];
            var line = source.Text.AsSpan(0, token.Index).Count('\n') + 1;
            yield return new Input(source.Name, source.Text.Remove(token.Index, token.Length).Insert(token.Index, replacement),
                replacement == "" ? $"without '{token.Value}' in line {line}" : $"with '{replacement}' in line {line}");
        }
    }

    // Not the lexer of a build, so that the mistakes stay the same when the lexer changes. The parts of a string with '$' are tokens of their own.
    [GeneratedRegex("""//.*|"[^"$\\\n]*"|\w+|[-+*/%=!<>]=|=>|->|&&|\|\||\?\?=?|\?\.|\+\+|--|\S""")]
    private static partial Regex Token { get; }
}

/// <summary>Collects how the outcomes differ.</summary>
internal sealed class Report
{
    private const int MaxGroups = 25;
    private const int MaxPlaces = 3;
    private const int MaxLines = 20;
    private readonly ConcurrentDictionary<string, ConcurrentBag<(Input Input, Difference Difference)>> _groups = new();
    private int _sources, _mistakes, _compiled, _rejected;

    public void Add(Input input, Outcome old, Outcome @new)
    {
        Interlocked.Increment(ref input.Mistake is null ? ref _sources : ref _mistakes);
        Interlocked.Increment(ref @new.Image is null ? ref _rejected : ref _compiled);
        if (Compare(old, @new) is { } difference)
            _groups.GetOrAdd(difference.Group, _ => []).Add((input, difference));
    }

    private static Difference? Compare(Outcome old, Outcome @new)
    {
        if (old.Failure != @new.Failure)
            return new Difference($"old: {old.Failure ?? "an answer"}, new: {@new.Failure ?? "an answer"}", "");
        if (old.Failure is { } failure)
            return new Difference($"both: {failure}", "");
        if (!old.Findings.SequenceEqual(@new.Findings))
            return CompareFindings(old.Findings, @new.Findings);
        if (old.Image is { } before && @new.Image is { } after && !before.AsSpan().SequenceEqual(after))
            return Images.Compare(before, after);
        return old.Findings.FirstOrDefault(finding => finding.Id == "SILK9001") is { } crash ? new Difference("both: SILK9001", crash.ToString()) : null;
    }

    private static Difference CompareFindings(Finding[] old, Finding[] @new)
    {
        var gone = old.ToList();
        var added = @new.Where(finding => !gone.Remove(finding)).ToList();
        if (gone.Count + added.Count == 0)
            return new Difference("another order", Lines("-", old) + Lines("+", @new));

        var details = Lines("-", gone) + Lines("+", added);
        var changes = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var finding in gone.ToList())
        {
            var match = added.Where(other => other.Id == finding.Id)
                .MaxBy(other => (other.Position == finding.Position ? 2 : 0) + (other.Message == finding.Message ? 1 : 0));
            if (match is null)
                continue;
            gone.Remove(finding);
            added.Remove(match);
            changes.Add($"{finding.Id} has another {(match.Position != finding.Position ? "position" : match.Message != finding.Message ? "message" : "note")}");
        }

        changes.UnionWith(gone.Select(finding => $"{finding.Id} is gone"));
        changes.UnionWith(added.Select(finding => $"{finding.Id} is new"));
        return new Difference(string.Join(", ", changes), details);
    }

    private static string Lines(string sign, IEnumerable<Finding> findings) => string.Concat(findings.Select(finding => $"{sign} {finding}\n"));

    public void Print(TextWriter output)
    {
        output.WriteLine($"{_sources} sources and {_mistakes} mistakes: {_compiled} compile and {_rejected} don't with the new build.");
        output.WriteLine($"{_groups.Sum(group => group.Value.Count)} differ or fail, in {_groups.Count} groups.");
        var groups = _groups.OrderByDescending(group => group.Value.Count).ThenBy(group => group.Key, StringComparer.Ordinal).ToList();
        foreach (var (group, members) in groups.Take(MaxGroups))
        {
            var ordered = members.OrderBy(member => member.Input.Text.Length).ThenBy(member => member.Input.Text, StringComparer.Ordinal).ToList();
            output.WriteLine($"\n**{members.Count} × {group}**");
            foreach (var (input, difference) in ordered.Take(MaxPlaces))
                output.WriteLine(string.Join(' ', new[] { "-", input.Name, input.Mistake, difference.Methods }.Where(part => !string.IsNullOrEmpty(part))));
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
    private static readonly Dictionary<short, OpCode> OpCodesByValue = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(field => (OpCode)field.GetValue(null)!).ToDictionary(code => code.Value);

    public static Difference Compare(byte[] old, byte[] @new)
    {
        try
        {
            var (before, after) = (Methods(old), Methods(@new));
            string[] names = [.. before.Keys.Union(after.Keys).Where(name => !before.GetValueOrDefault(name, []).SequenceEqual(after.GetValueOrDefault(name, [])))
                .Order(StringComparer.Ordinal)];
            if (names.Length == 0)
                return new Difference($"the same methods, but other metadata: {CompareTables(old, @new)}", "");

            var details = new StringBuilder();
            var changes = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var name in names)
            {
                var (left, right) = (before.GetValueOrDefault(name, []), after.GetValueOrDefault(name, []));
                var same = left.Zip(right).TakeWhile(pair => pair.First == pair.Second).Count();
                var (gone, added) = (left.ElementAtOrDefault(same), right.ElementAtOrDefault(same));
                details.Append($"  {name}\n- {gone}\n+ {added}\n");
                changes.Add(left.Length == 0 ? "a new method" : right.Length == 0 ? "a method is gone" : $"'{Subject(gone)}' is now '{Subject(added)}'");
            }

            return new Difference($"other code: {string.Join(", ", changes)}", details.ToString(), $"in {string.Join(" and ", names)}");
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
    /// Returns the instructions of each method, after its attributes, locals and handlers. What they refer to is written by name, because the
    /// numbers in the bytes change with every type or member that is added before.
    /// </summary>
    private static Dictionary<string, string[]> Methods(byte[] image)
    {
        var context = new AssemblyLoadContext(name: null, isCollectible: true);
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

        yield return $"locals {string.Join(", ", body.LocalVariables)}, stack {body.MaxStackSize}";
        foreach (var clause in body.ExceptionHandlingClauses)
            yield return $"handler {clause}";

        Type[] typeArguments = method.DeclaringType!.GetGenericArguments();
        Type[] methodArguments = method.IsGenericMethod ? method.GetGenericArguments() : [];
        var il = body.GetILAsByteArray()!;
        for (var at = 0; at < il.Length;)
        {
            var start = at;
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
            yield return $"{code} at {start:x4} " + code.OperandType switch
            {
                OperandType.InlineString => JsonSerializer.Serialize(method.Module.ResolveString(BitConverter.ToInt32(il, operand))),
                OperandType.InlineField or OperandType.InlineMethod or OperandType.InlineTok or OperandType.InlineType
                    => Name(method.Module.ResolveMember(BitConverter.ToInt32(il, operand), typeArguments, methodArguments)!),
                _ => Convert.ToHexString(il, operand, at - operand),
            };
        }
    }

    /// <summary>Says how many rows each metadata table has more or less.</summary>
    private static string CompareTables(byte[] old, byte[] @new)
    {
        using var before = new PEReader(new MemoryStream(old));
        using var after = new PEReader(new MemoryStream(@new));
        var (left, right) = (before.GetMetadataReader(), after.GetMetadataReader());
        var changes = Enum.GetValues<TableIndex>().Select(table => (Table: table, Rows: right.GetTableRowCount(table) - left.GetTableRowCount(table)))
            .Where(change => change.Rows != 0).Select(change => $"{change.Table} {change.Rows:+0;-0}").ToList();
        return changes.Count == 0 ? "as many rows in every table" : string.Join(", ", changes);
    }
}

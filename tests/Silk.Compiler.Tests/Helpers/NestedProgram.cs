using System.Collections.Frozen;
using System.Globalization;
using System.Text;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;
using Silk.Testing;

namespace Silk.Compiler.Tests.Helpers;

/// <summary>
/// A construct that holds itself: <see cref="Open"/> and <see cref="Close"/> around the next one,
/// which nest <see cref="Levels"/> deep each time, in a program between <see cref="Before"/> and
/// <see cref="After"/>. It compiles unless it has <see cref="Errors"/>, whatever its depth.
/// </summary>
internal sealed record NestedProgram(string Before, string Open, string Middle, string Close, string After, int Levels, params string[] Errors)
{
    /// <summary>
    /// The ID of the error that a program nests too deeply.
    /// </summary>
    public const string TooDeep = "SILK1021";

    /// <summary>
    /// How often a construct is repeated to nest too deeply, whatever its <see cref="Levels"/>.
    /// </summary>
    public const int TooMany = Nesting.MaxDepth + 10_000;

    /// <summary>
    /// A program for each construct that nests, by name.
    /// </summary>
    public static FrozenDictionary<string, NestedProgram> All { get; } = new Dictionary<string, NestedProgram>
    {
        // Chains, which the parser reads in a loop
        ["calls of members"] = InMain("let s = System.Text.StringBuilder()", ".Append(1)", "", "", 2),
        ["members of a namespace"] = InMain("let s = System", ".A", "", "", 1, "SILK2073"),
        ["additions"] = InMain("let s = a", " + a", "", "", 1),
        ["concatenations"] = InMain("let s = \"\"", " + a", "", "", 1),
        ["conjunctions"] = InMain("let s = b", " && b", "", "", 1),
        ["subscripts"] = InMain("let s = a", "[0]", "", "", 1, "SILK2090"),
        ["casts"] = InMain("let s = a", " as Int", "", "", 1),
        ["conditions of a 'when' entry"] = InMain("when a { 0", ", 1", " -> { }; else -> { } }", "", 1),
        ["entries of a 'when'"] = InMain("when { ", "true -> { }\n", "else -> { } }", "", 1),
        ["entries of a 'when' with a value"] = InMain("let s: Int = when { ", "true -> 1\n", "else -> 2 }", "", 1),

        // Expressions
        ["parentheses"] = InMain("let s = ", "(", "a", ")", 1),
        ["negations"] = InMain("let s = ", "!", "b", "", 1),
        ["additions in parentheses"] = InMain("let s = ", "(1 + ", "a", ")", 2),
        ["additions before parentheses"] = InMain("let s = ", "(", "a", " + 1)", 2),
        ["arguments"] = InMain("let s = ", "Id(", "a", ")", 1) with { After = "\n}\nfunc Id(value: Int): Int = value\n" },
        ["receivers in parentheses"] = InMain("let s = ", "(", "System.Text.StringBuilder()", ".Append(1))", 3),
        ["templates"] = InMain("let s = ", "\"${", "a", "}\"", 1),
        ["ternaries"] = InMain("", "b ? Print(1) : ", "Print(2)", "", 1),
        ["returns"] = new("func Main(): Int { ", "return ", "1", "", " }", 1),

        // Statements and conditionals
        ["'if's"] = InMain("", "if true {\n", "", "}\n", 2),
        ["'if's with a value"] = InMain("let s: Int = ", "if true { ", "1", " } else { 2 }", 2),
        ["'else if's"] = InMain("if b { }", " else if b { }", "", "", 1),
        ["'when's"] = InMain("", "when { true -> {\n", "", "}; else -> { } }\n", 3),
        ["'when's with a value"] = InMain("let s: Int = ", "when { true -> ", "1", "; else -> 2 }", 3),
        ["lambdas"] = InMain("let s = ", "{ ", "1", " }", 2, "SILK2005"),
        ["'try's"] = InMain("", "try {\n", "", "} catch { }\n", 2),
        ["object literals"] = InMain("let s = ", "object { let a = ", "1", " }", 2, "SILK2005"),

        // Declarations and types
        ["local functions"] = InMain("", "func F() {\n", "", "}\n", 2, "SILK2015"),
        ["classes"] = new("", "class A { class B {\n", "", "} }\n", "func Main() { }", 2),
        ["types in parentheses"] = new("func F(a: ", "(", "Int", ")", ") { }\nfunc Main() { }", 1),
        ["nullable types in parentheses"] = new("func F(a: ", "(", "Int", ")?", ") { }\nfunc Main() { }", 1),
        ["function types"] = new("func F(a: ", "(Int) -> ", "Int", "", ") { }\nfunc Main() { }", 1, "SILK2015"),
        ["type arguments"] = new("func F(a: ", "List<", "Int", ">", ") { }\nfunc Main() { }", 1, "SILK2015"),
        ["nested types"] = InMain("let s = a is A", ".A", "", "", 1, "SILK2014"),
        ["type arguments in an expression"] = InMain("let s = ", "List<", "Int", ">", 1, "SILK2002") with { After = "()\n}\n" },
        ["function types in an expression"] = InMain("let s = List<", "(Int) -> ", "Int", "", 1, "SILK2002") with { After = ">()\n}\n" },
        ["calls with type arguments"] = InMain("let s = a", ".A<Int>()", "", "", 2, "SILK2065"),
        ["comparisons like type arguments"] = InMain("let s = a", "<a", "", "", 1, "SILK2020"),

        // Bodies without an end
        ["open parentheses"] = InMain("let s = ", "(", "", "", 1, "SILK1001"),
        ["open lambdas"] = InMain("", "{\n", "", "", 2, "SILK1001") with { After = "" },
        ["open classes"] = new("func Main() { }\n", "class A {\n", "", "", "", 1, "SILK1001"),
    }.ToFrozenDictionary();

    public static TheoryData<string> Names => [.. All.Keys];

    /// <summary>
    /// The construct repeated until the program almost reaches the limit.
    /// </summary>
    public string AlmostTooDeep => Repeat((Nesting.MaxDepth - 10) / Levels);

    /// <summary>
    /// The construct in <c>Main</c>, where <c>a</c> is an <c>Int</c> and <c>b</c> a <c>Bool</c>.
    /// </summary>
    public static NestedProgram InMain(string before, string open, string middle, string close, int levels, params string[] errors)
        => new($"func Main() {{\n    var a = 1\n    var b = true\n    {before}", open, middle, close, "\n}\n", levels, errors);

    /// <summary>
    /// The program with <paramref name="count"/> of the construct inside one another.
    /// </summary>
    public string Repeat(int count) => new StringBuilder(Before)
        .Insert(Before.Length, Open, count)
        .Append(Middle)
        .Insert(Before.Length + (Open.Length * count) + Middle.Length, Close, count)
        .Append(After)
        .ToString();

    /// <summary>
    /// Compiles <paramref name="source"/> to <paramref name="output"/>, if one is given, and
    /// asserts that the assembly verifies if there is one.
    /// </summary>
    public static DiagnosticBag Compile(string source, InMemoryAssemblyOutput? output = null)
    {
        output ??= new InMemoryAssemblyOutput();
        var diagnostics = new Compilation(SourceText.From(source), "program").Compile(output);
        if (output.IsWritten)
            IlVerifier.AssertVerifies([.. output.Image]);
        return diagnostics;
    }

    public static IEnumerable<string> IdsOf(DiagnosticBag diagnostics)
        => diagnostics.Select(static diagnostic => diagnostic.Descriptor.Id);

    /// <summary>
    /// The errors of <paramref name="source"/>, each written <c>id line:column: message</c>.
    /// </summary>
    public static IEnumerable<string> ErrorsOf(string source)
    {
        var text = SourceText.From(source);
        return Compile(source).Select(diagnostic =>
        {
            var (line, column) = text.GetLineAndColumn(diagnostic.Span.Start);
            return string.Create(CultureInfo.InvariantCulture, $"{diagnostic.Descriptor.Id} {line}:{column}: {diagnostic.Message}");
        });
    }
}

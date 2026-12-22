using System.Globalization;
using System.Text;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests;

/// <summary>
/// Programs that nest deeply, compiled whole: an error says where a program nests too deeply, and
/// no phase overflows the stack, which would end the test process, for one that does not quite.
/// </summary>
public sealed class NestingTests
{
    private const string TooDeep = "SILK1021";

    /// <summary>
    /// How often a shape is repeated to nest too deeply, whatever its <see cref="Shape.Levels"/>.
    /// </summary>
    private const int TooMany = Nesting.MaxDepth + 10_000;

    /// <summary>
    /// A construct that holds itself: <see cref="Open"/> and <see cref="Close"/> around the next one,
    /// which nest <see cref="Levels"/> deep each time, in a program between <see cref="Before"/> and
    /// <see cref="After"/>. It compiles unless it has <see cref="Errors"/>, whatever its depth.
    /// </summary>
    private sealed record Shape(string Before, string Open, string Middle, string Close, string After, int Levels, params string[] Errors)
    {
        /// <summary>
        /// The shape repeated until the program almost reaches the limit.
        /// </summary>
        public string AlmostTooDeep => Repeat((Nesting.MaxDepth - 10) / Levels);

        /// <summary>
        /// The program with <paramref name="count"/> of the shape inside one another.
        /// </summary>
        public string Repeat(int count) => new StringBuilder(Before)
            .Insert(Before.Length, Open, count)
            .Append(Middle)
            .Append(string.Concat(Enumerable.Repeat(Close, count)))
            .Append(After)
            .ToString();
    }

    private static Shape InMain(string before, string open, string middle, string close, int levels, params string[] errors)
        => new($"func Main() {{\n    var a = 1\n    var b = true\n    {before}", open, middle, close, "\n}\n", levels, errors);

    private static readonly Dictionary<string, Shape> Shapes = new()
    {
        // Chains, which the parser reads in a loop
        ["calls of members"] = InMain("let s = System.Text.StringBuilder()", ".Append(1)", "", "", 2),
        ["members of a namespace"] = InMain("let s = System", ".A", "", "", 1, "SILK2073"),
        ["additions"] = InMain("let s = a", " + a", "", "", 1),
        ["concatenations"] = InMain("let s = \"\"", " + a", "", "", 1),
        ["conjunctions"] = InMain("let s = b", " && b", "", "", 1),
        ["subscripts"] = InMain("let s = a", "[0]", "", "", 1, "SILK2090"),
        ["casts"] = InMain("let s = a", " as Int", "", "", 1, "SILK2005"),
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
        ["returns"] = InMain("", "return ", "Print(1)", "", 1),

        // Statements and conditionals
        ["'if's"] = InMain("", "if true {\n", "", "}\n", 2),
        ["'if's with a value"] = InMain("let s: Int = ", "if true { ", "1", " } else { 2 }", 2),
        ["'else if's"] = InMain("if b { }", " else if b { }", "", "", 1),
        ["'when's"] = InMain("", "when { true -> {\n", "", "}; else -> { } }\n", 3),
        ["'when's with a value"] = InMain("let s: Int = ", "when { true -> ", "1", "; else -> 2 }", 3),
        ["lambdas"] = InMain("let s = ", "{ ", "1", " }", 2, "SILK2005"),
        ["'try's"] = InMain("", "try {\n", "", "} finally { }\n", 2, "SILK2005"),
        ["object literals"] = InMain("let s = ", "object { let a = ", "1", " }", 2, "SILK2005"),

        // Declarations and types
        ["local functions"] = InMain("", "func F() {\n", "", "}\n", 2, "SILK2015"),
        ["classes"] = new("", "class A {\n", "", "}\n", "func Main() { }", 1, "SILK2015"),
        ["types in parentheses"] = new("func F(a: ", "(", "Int", ")", ") { }\nfunc Main() { }", 1, "SILK2015"),
        ["function types"] = new("func F(a: ", "(Int) -> ", "Int", "", ") { }\nfunc Main() { }", 1, "SILK2015"),
        ["type arguments"] = new("func F(a: ", "List<", "Int", ">", ") { }\nfunc Main() { }", 1, "SILK2015"),
        ["nested types"] = InMain("let s = a is A", ".A", "", "", 1, "SILK2005"),
        ["type arguments in an expression"] = InMain("let s = ", "List<", "Int", ">", 1, "SILK2002") with { After = "()\n}\n" },
        ["function types in an expression"] = InMain("let s = List<", "(Int) -> ", "Int", "", 1, "SILK2002") with { After = ">()\n}\n" },
        ["calls with type arguments"] = InMain("let s = a", ".A<Int>()", "", "", 2, "SILK2065"),
        ["comparisons like type arguments"] = InMain("let s = a", "<a", "", "", 1, "SILK2020"),

        // Bodies without an end
        ["open parentheses"] = InMain("let s = ", "(", "", "", 1, "SILK1002"),
        ["open lambdas"] = InMain("", "{\n", "", "", 2, "SILK1001") with { After = "" },
        ["open classes"] = new("func Main() { }\n", "class A {\n", "", "", "", 1, "SILK1001"),
    };

    public static TheoryData<string> ShapeNames => [.. Shapes.Keys];

    private static DiagnosticBag Compile(string source)
        => new Compilation(SourceText.From(source), "program").Compile(new InMemoryAssemblyOutput());

    private static IEnumerable<string> IdsOf(DiagnosticBag diagnostics)
        => diagnostics.Select(static diagnostic => diagnostic.Descriptor.Id);

    /// <summary>
    /// The errors of <paramref name="source"/>, each written <c>id line:column: message</c>.
    /// </summary>
    private static IEnumerable<string> ErrorsOf(string source)
    {
        var text = SourceText.From(source);
        return Compile(source).Select(diagnostic =>
        {
            var (line, column) = text.GetLineAndColumn(diagnostic.Span.Start);
            return string.Create(CultureInfo.InvariantCulture, $"{diagnostic.Descriptor.Id} {line}:{column}: {diagnostic.Message}");
        });
    }

    [Theory]
    [MemberData(nameof(ShapeNames))]
    public void Compile_AlmostTooDeep_PassesEveryPhaseThatItReaches(string name)
    {
        var shape = Shapes[name];
        var output = new InMemoryAssemblyOutput();

        var diagnostics = new Compilation(SourceText.From(shape.AlmostTooDeep), "program").Compile(output);

        Assert.Equal(shape.Errors, IdsOf(diagnostics));
        Assert.Equal(shape.Errors.Length == 0, output.IsWritten);
    }

    [Theory]
    [MemberData(nameof(ShapeNames))]
    public void Compile_TooDeep_ReportsItOnce(string shape)
    {
        var ids = IdsOf(Compile(Shapes[shape].Repeat(TooMany)));

        Assert.Equal([TooDeep], ids);
    }

    [Fact]
    public void Compile_LongChain_IsReportedAtItsStart()
        => Assert.Equal(
            ["SILK1021 4:13: The expression is too long or nested too deeply to compile"],
            ErrorsOf(Shapes["calls of members"].Repeat(TooMany)));

    [Fact]
    public void Compile_DeepParentheses_AreReportedWhereTheyAreTooDeep()
    {
        // Two levels are the function and the statement, and the parentheses start at column 13.
        var column = 13 + Nesting.MaxDepth - 2;

        Assert.Equal(
            [string.Create(CultureInfo.InvariantCulture, $"SILK1021 4:{column}: The expression is too long or nested too deeply to compile")],
            ErrorsOf(Shapes["parentheses"].Repeat(TooMany)));
    }

    [Theory]
    [InlineData("'if's", "expression")]
    [InlineData("local functions", "function")]
    [InlineData("classes", "type member")]
    [InlineData("types in parentheses", "type")]
    public void Compile_TooDeep_NamesTheConstruct(string shape, string construct)
        => Assert.Equal(
            $"The {construct} is too long or nested too deeply to compile",
            Assert.Single(Compile(Shapes[shape].Repeat(TooMany))).Message);

    /// <summary>
    /// A chain counts towards the depth of what is around it, however they alternate, so the depth of
    /// the tree is the product of the two here.
    /// </summary>
    [Fact]
    public void Compile_ChainsInParentheses_AddUp()
    {
        var shape = InMain("let s = ", "(", "a", string.Concat(Enumerable.Repeat(" + a", 999)) + ")", 1000);

        Assert.DoesNotContain(TooDeep, IdsOf(Compile(shape.AlmostTooDeep)));
        Assert.Equal([TooDeep], IdsOf(Compile(shape.Repeat(Nesting.MaxDepth / 1000 + 1))));
    }

    [Fact]
    public void Compile_ManyConstructsSideBySide_AreNotDeep()
    {
        // Neither what was parsed nor what an error abandoned leaves anything behind.
        var source = $"func Main() {{\n    var a = 1\n    let b = true\n{string.Concat(Enumerable.Repeat("    if b { a = (a + 1) } else { a = -a }\n    (a as)\n", Nesting.MaxDepth / 4))}}}";

        Assert.DoesNotContain(TooDeep, IdsOf(Compile(source)));
    }

    [Fact]
    public void Compile_TooDeep_StillReportsTheErrorsOfOtherDeclarations()
    {
        var source = $"func F(): Int {{ return {new string('(', TooMany)} }}\nfunc Main() {{\n    let x: Int = \"text\"\n    let y: Int = F()\n}}\n";

        Assert.Equal([TooDeep, "SILK2009"], IdsOf(Compile(source)));
    }

    // ---- Return types inferred from one another ----

    /// <summary>
    /// A program of <paramref name="count"/> functions, each of which returns what the next one does,
    /// in <paramref name="depth"/> parentheses.
    /// </summary>
    private static string ChainOfInferredFunctions(int count, int depth)
    {
        var (open, close) = (new string('(', depth), new string(')', depth));
        var functions = Enumerable.Range(0, count).Select(i => string.Create(CultureInfo.InvariantCulture, $"func F{i}() = {open}F{i + 1}(){close}\n"));
        return string.Create(CultureInfo.InvariantCulture, $"{string.Concat(functions)}func F{count}() = 1\nfunc Main() {{ Print(F0()) }}\n");
    }

    [Fact]
    public void Compile_ReturnTypesInferredFromOneAnother_Compile()
        => Assert.Empty(Compile(ChainOfInferredFunctions(count: 3_000, depth: 0)));

    [Fact]
    public void Compile_TooManyReturnTypesInferredFromOneAnother_ReportsWhereToAnnotate()
    {
        var only = Assert.Single(Compile(ChainOfInferredFunctions(count: 60, depth: Nesting.MaxDepth / 50)));

        Assert.Equal("SILK2097", only.Descriptor.Id);
        Assert.Matches("^The return type of 'F[0-9]+' cannot be inferred because too many functions are inferred from one another; add a return type annotation$", only.Message);
    }

    /// <summary>
    /// The binder counts no more than the parser does, so a call as deep as it can be is not too deep.
    /// </summary>
    [Theory]
    [InlineData("'if's")]
    [InlineData("'else if's")]
    [InlineData("'when's")]
    [InlineData("arguments")]
    [InlineData("calls of members")]
    public void Compile_CallOfAnInferredFunctionAlmostTooDeep_InfersItsReturnType(string name)
    {
        var shape = Shapes[name];
        var middle = shape.Middle switch
        {
            "a" => "Inferred()",
            var other when shape.Open.StartsWith('.') => $"{other}.Append(Inferred())",
            var other when shape.Open.StartsWith(' ') => $"{other} else {{ Inferred() }}",
            var other => $"{other}Inferred()",
        };

        Assert.Empty(Compile((shape with { Middle = middle, After = $"{shape.After}func Inferred() = 1\n" }).AlmostTooDeep));
    }

    /// <summary>
    /// Three bodies as deep as a third of the limit allows are too deep together, and two are not.
    /// </summary>
    [Fact]
    public void Compile_DeepBodiesInferredFromOneAnother_AddUp()
    {
        const int depth = Nesting.MaxDepth / 3;

        Assert.Empty(Compile(ChainOfInferredFunctions(count: 2, depth)));
        Assert.Equal(["SILK2097"], IdsOf(Compile(ChainOfInferredFunctions(count: 3, depth))));
    }
}

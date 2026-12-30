using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Declaring several top-level functions under one name, and choosing among them at a
/// call by arity, argument names and argument types.
/// </summary>
public sealed class BinderOverloadTests
{
    private static BoundCallExpression CallInMain(BoundProgram program, int statement = 0)
    {
        var main = MainOf(program);
        var expression = Assert.IsType<BoundExpressionStatement>(main.Statements[statement]).Expression;
        return Assert.IsType<BoundCallExpression>(expression);
    }

    private static (int Line, int Column) LineAndColumn(SourceText source, TextSpan span) => source.GetLineAndColumn(span.Start);

    /// <summary>
    /// Only the arguments that have to be changed are noted, and none where another argument, or an ambiguity, would still be in the way.
    /// </summary>
    [Theory]
    [InlineData("F(n, 1)", "4:3 Int?")]
    [InlineData("F(b: n, a: 1)", "4:6 Int?")]
    [InlineData("F(n, m)", "4:3 Int?", "4:6 Int?")]
    [InlineData("F(n!!, m)", "4:8 Int?")]
    [InlineData("F(s, t)", "4:3 String?")]
    [InlineData("F(true ? n : 1, 1)", "4:10 Int?")]
    [InlineData("F(n, true)")]
    [InlineData("F(null, 1)")]
    [InlineData("F(p, 1)")]
    [InlineData("G(p)")]
    [InlineData("F(&k, 1)")]
    [InlineData("F(n, s.Length)", "4:3 Int?")]
    [InlineData("F(-n, m)", "4:4 Int?", "4:7 Int?")]
    [InlineData("F(missing, true)")]
    [InlineData("D(.Monday, n)", "4:12 Int?")]
    [InlineData("D((.Monday), n)", "4:14 Int?")]
    [InlineData("D(true ? .Monday : .Friday, n)", "4:29 Int?")]
    [InlineData("E(.Monday, n)", "4:12 Int?")]
    [InlineData("D(.Monday, true)")]
    [InlineData("D(.Monday, null)")]
    [InlineData("D(.Mondey, n)")]
    [InlineData("Y(true ? 1 : 2, n)", "4:17 Int?")]
    [InlineData("Z(true ? 1 : 2, n)")]
    [InlineData("V(true ? .Monday : s.Length, l)")]
    [InlineData("D(true ? 1 : true, n)")]
    public void Call_NoOverloadFitsBecauseOfNull_NotesTheArguments(string call, params string[] notes)
    {
        var (_, diagnostics, text) = Analyze($$"""
            interface A { }; interface B { }; class P : A, B { }; func G(a: A) { }; func G(b: B) { }; func Y(a: Byte, b: Int) { }; func Y(a: Bool, b: Bool) { }; func Z(a: Byte, b: Int) { }; func Z(a: Int, b: Any) { }
            func F(a: Int, b: Int) { }; func F(a: String, b: String?) { }; func D(a: System.DayOfWeek, b: Int) { }; func D(a: String, b: Int) { }; func E(a: System.DayOfWeek, b: Int) { }; func E(a: System.DayOfWeek, b: String) { }; func V(a: System.DayOfWeek, b: Double) { }; func V(a: String, b: Long) { }
            func Test(n: Int?, m: Int?, s: String?, t: String?, p: P?, l: Long?) { var k: Int? = 1
            {{call}} }
            func Main() { }
            """);

        const string Advice = "' may be null; ";
        Assert.Equal(notes, diagnostics.SelectMany(static diagnostic => diagnostic.Notes)
            .Where(static note => note.Message.Contains(Advice, StringComparison.Ordinal))
            .Select(note => $"{LineAndColumn(text, note.Span).Line}:{LineAndColumn(text, note.Span).Column} {note.Message[1..note.Message.IndexOf(Advice, StringComparison.Ordinal)]}"));
        Assert.Contains(diagnostics, static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    // ---- Declarations ----

    [Fact]
    public void Overloads_WithDifferentParameterTypes_AreAllDeclared()
    {
        var program = AssertNoDiagnostics("""
            func Show(value: Int) { }
            func Show(value: String) { }
            func Show(value: Int, times: Int) { }
            func Main() { }
            """);

        var shows = program.Functions.Where(f => f.Symbol.Name == "Show").ToList();
        Assert.Equal(3, shows.Count);
        Assert.Equal(["Int", "String", "Int"], shows.Select(f => f.Symbol.Parameters[0].Type.Name));
    }

    [Fact]
    public void Overloads_DifferingOnlyInParameterNames_ReportDuplicate()
    {
        var diagnostic = AssertSingleError("""
            func Show(value: Int) { }
            func Show(other: Int) { }
            func Main() { }
            """, DiagnosticDescriptors.Binder.DuplicateOverload, 2, 6);

        Assert.Equal("Function 'Show(Int)' is already declared; overloads must differ in parameter types", diagnostic.Message);
    }

    [Fact]
    public void Overloads_DifferingOnlyInReturnType_ReportDuplicate()
    {
        var diagnostic = AssertSingleError("""
            func Parse(text: String, base: Int): Int = 0
            func Parse(text: String, base: Int): String = text
            func Main() { }
            """, DiagnosticDescriptors.Binder.DuplicateOverload, 2, 6);

        Assert.Equal("Function 'Parse(String, Int)' is already declared; overloads must differ in parameter types", diagnostic.Message);
    }

    [Fact]
    public void DuplicateOverload_NotesThePreviousDeclaration()
    {
        var (program, source) = Bind("""
            func Show(value: Int) { }
            func Show(value: String) { }
            func Show(other: String) { }
            func Main() { }
            """);

        var diagnostic = Assert.Single(program.Diagnostics);
        var note = Assert.Single(diagnostic.Notes);
        Assert.Equal("Previous declaration of 'Show(value: String)'", note.Message);
        Assert.Equal((2, 6), LineAndColumn(source, note.Span));
    }

    [Fact]
    public void DuplicateOverload_IsNotEmitted()
    {
        var (program, _) = Bind("""
            func Show(value: Int) { }
            func Show(other: Int) { }
            func Main() { }
            """);

        Assert.Single(program.Functions, f => f.Symbol.Name == "Show");
    }

    [Fact]
    public void Overload_WithAnUndefinedParameterType_IsNotADuplicate()
    {
        var (program, _) = Bind("""
            func Show(value: Missing) { }
            func Show(value: Unknown) { }
            func Main() { }
            """);

        Assert.Equal(
            [DiagnosticDescriptors.Binder.UndefinedType, DiagnosticDescriptors.Binder.UndefinedType],
            program.Diagnostics.Select(d => d.Descriptor));
        Assert.Equal(2, program.Functions.Count(f => f.Symbol.Name == "Show"));
    }

    [Theory]
    [InlineData("func Main(code: Int) { }\nfunc Main() { }")]
    [InlineData("func Main() { }\nfunc Main(code: Int) { }")]
    public void Main_WithAnOverload_TheParameterlessOneIsTheEntryPoint(string source)
    {
        var program = AssertNoDiagnostics(source);

        Assert.Empty(MainOf(program).Symbol.Parameters);
    }

    // ---- Resolution ----

    [Fact]
    public void Call_SelectsTheOverloadWhoseArityFits()
    {
        var program = AssertNoDiagnostics("""
            func Show(value: Int) { }
            func Show(value: Int, times: Int) { }
            func Main() {
                Show(1, 2)
                Show(1)
            }
            """);

        Assert.Equal(2, CallInMain(program, 0).Function.Parameters.Count);
        Assert.Single(CallInMain(program, 1).Function.Parameters);
    }

    [Fact]
    public void Call_SelectsTheOverloadWhoseParameterNamesFit()
    {
        var program = AssertNoDiagnostics("""
            func Move(x: Int) { }
            func Move(y: Double) { }
            func Main() {
                Move(y: 2.0)
                Move(x: 1)
            }
            """);

        Assert.Equal("y", CallInMain(program, 0).Function.Parameters[0].Name);
        Assert.Equal("x", CallInMain(program, 1).Function.Parameters[0].Name);
    }

    [Fact]
    public void Call_OmittingADefaultedArgument_SelectsTheOverloadThatHasTheDefault()
    {
        var program = AssertNoDiagnostics("""
            func Show(value: Int, times: Int = 2) { }
            func Show(text: String, times: Int) { }
            func Main() {
                Show(value: 1)
            }
            """);

        var call = CallInMain(program);
        Assert.Equal("value", call.Function.Parameters[0].Name);
        Assert.Single(call.Arguments);
    }

    // ---- Tie-break by defaults ----

    [Fact]
    public void Call_TiedWithAnOverloadThatFillsADefault_SelectsTheOverloadWithoutDefaults()
    {
        var program = AssertNoDiagnostics("""
            func Show(value: Int, times: Int = 2) { }
            func Show(value: Int) { }
            func Main() {
                Show(1)
                Show(value: 1)
            }
            """);

        Assert.Single(CallInMain(program, 0).Function.Parameters);
        Assert.Single(CallInMain(program, 1).Function.Parameters);
    }

    [Fact]
    public void Call_PassingTheDefaultedArgument_SelectsTheOverloadThatDeclaresIt()
    {
        var program = AssertNoDiagnostics("""
            func Show(value: Int) { }
            func Show(value: Int, times: Int = 2) { }
            func Main() {
                Show(1, 3)
            }
            """);

        Assert.Equal(2, CallInMain(program).Function.Parameters.Count);
    }

    [Fact]
    public void Call_MoreSpecificOverloadThatFillsADefault_BeatsALessSpecificOneWithout()
    {
        // Specificity decides first; the default tie-break applies only to a tie.
        var program = AssertNoDiagnostics("""
            func Show(value: Long) { }
            func Show(value: Int, times: Int = 2) { }
            func Main() {
                let n: Int = 1
                Show(n)
            }
            """);

        Assert.Equal("Int", CallInMain(program, 1).Function.Parameters[0].Type.Name);
    }

    [Fact]
    public void Call_TiedBetweenOverloadsThatBothFillADefault_IsAmbiguous()
    {
        var (program, source) = Bind("""
            func Show(value: Int, times: Int = 2) { }
            func Show(value: Int, label: String = "") { }
            func Main() {
                Show(1)
            }
            """);

        var diagnostic = Assert.Single(program.Diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.AmbiguousCall, diagnostic.Descriptor);
        Assert.Equal("The call to 'Show' is ambiguous between 2 overloads", diagnostic.Message);
        Assert.Equal(
            [("Candidate: Show(value: Int, times: Int)", (1, 6)), ("Candidate: Show(value: Int, label: String)", (2, 6))],
            diagnostic.Notes.Select(n => (n.Message, LineAndColumn(source, n.Span))));
    }

    [Fact]
    public void Call_TiedBetweenSeveralOverloadsWithoutDefaults_IsAmbiguousBetweenOnlyThose()
    {
        var (program, source) = Bind("""
            func Add(a: Int, b: Long, c: Int = 0) { }
            func Add(a: Int, b: Long) { }
            func Add(a: Long, b: Int) { }
            func Main() {
                let n: Int = 1
                Add(n, n)
            }
            """);

        var diagnostic = Assert.Single(program.Diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.AmbiguousCall, diagnostic.Descriptor);
        Assert.Equal("The call to 'Add' is ambiguous between 2 overloads", diagnostic.Message);
        Assert.Equal(
            [("Candidate: Add(a: Int, b: Long)", (2, 6)), ("Candidate: Add(a: Long, b: Int)", (3, 6))],
            diagnostic.Notes.Select(n => (n.Message, LineAndColumn(source, n.Span))));
    }

    [Fact]
    public void Call_TiedOnAnErroneousParameterType_IsNotBrokenByDefaults()
    {
        // Fixing either undefined type could make the overload that fills a default the right one.
        var (program, source) = Bind("""
            func Pick(value: Foo): Int = 1
            func Pick(value: Bar, n: Int = 0): String = "x"
            func Main() {
                let s: String = Pick(1)
            }
            """);

        Assert.Equal(
            [("The type 'Foo' could not be found", (1, 18)), ("The type 'Bar' could not be found", (2, 18))],
            program.Diagnostics.Select(d => (d.Message, LineAndColumn(source, d.Span))));
    }

    [Fact]
    public void Call_SelectedOverload_ChecksArgumentTypes()
    {
        var diagnostic = AssertSingleError("""
            func Show(value: Int) { }
            func Show(value: Int, times: Int) { }
            func Main() {
                Show("one")
            }
            """, DiagnosticDescriptors.Binder.ArgumentTypeMismatch, 4, 10);

        Assert.Contains("'value'", diagnostic.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Call_NoOverloadFits_ReportsNoMatchingOverloadWithEveryCandidate()
    {
        var (program, source) = Bind("""
            func Show(value: Int) { }
            func Show(value: Int, times: Int) { }
            func Main() {
                Show(count: 3)
            }
            """);

        var diagnostic = Assert.Single(program.Diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.NoMatchingOverload, diagnostic.Descriptor);
        Assert.Equal("No overload of 'Show' accepts these arguments", diagnostic.Message);
        Assert.Equal("Show", source.GetText(diagnostic.Span));
        Assert.Equal(
            [("Candidate: Show(value: Int)", (1, 6)), ("Candidate: Show(value: Int, times: Int)", (2, 6))],
            diagnostic.Notes.Select(n => (n.Message, LineAndColumn(source, n.Span))));
    }

    [Fact]
    public void Call_SeveralOverloadsFitByArityAlone_SelectsByArgumentType()
    {
        var program = AssertNoDiagnostics("""
            func Show(value: Int) { }
            func Show(value: Int, times: Int) { }
            func Show(value: String) { }
            func Main() {
                Show(1)
                Show("one")
            }
            """);

        Assert.Equal("Int", CallInMain(program, 0).Function.Parameters[0].Type.Name);
        Assert.Equal("String", CallInMain(program, 1).Function.Parameters[0].Type.Name);
    }

    // ---- Resolution by argument types ----

    [Fact]
    public void Call_SelectsTheOverloadWhoseParameterTypeMatchesExactly()
    {
        var program = AssertNoDiagnostics("""
            func Describe(value: Int): String = "Int"
            func Describe(value: Double): String = "Double"
            func Main() {
                Describe(2)
                Describe(2.5)
            }
            """);

        Assert.Equal("Int", CallInMain(program, 0).Function.Parameters[0].Type.Name);
        Assert.Equal("Double", CallInMain(program, 1).Function.Parameters[0].Type.Name);
    }

    [Fact]
    public void Call_SelectsAnOverloadTheArgumentWidensTo()
    {
        var program = AssertNoDiagnostics("""
            func Show(value: Long) { }
            func Show(value: String) { }
            func Main() {
                let n: Int = 1
                Show(n)
            }
            """);

        var call = CallInMain(program, 1);
        Assert.Equal("Long", call.Function.Parameters[0].Type.Name);
        var conversion = Assert.IsType<BoundConversionExpression>(Assert.Single(call.Arguments));
        Assert.Equal("Long", conversion.Type.Name);
    }

    [Fact]
    public void Call_SelectsAnOverloadAnIntegerLiteralAdaptsTo()
    {
        var program = AssertNoDiagnostics("""
            func Show(value: UInt8) { }
            func Show(value: String) { }
            func Main() {
                Show(200)
            }
            """);

        var call = CallInMain(program);
        Assert.Equal("UInt8", call.Function.Parameters[0].Type.Name);
        Assert.Equal("UInt8", Assert.Single(call.Arguments).Type.Name);
    }

    [Fact]
    public void Call_ExactMatchBeatsWideningParameterByParameter()
    {
        var program = AssertNoDiagnostics("""
            func Add(a: Long, b: Long) { }
            func Add(a: Int, b: Long) { }
            func Main() {
                let n: Int = 1
                Add(n, n)
            }
            """);

        Assert.Equal(["Int", "Long"], CallInMain(program, 1).Function.Parameters.Select(p => p.Type.Name));
    }

    [Fact]
    public void Call_WideningSignedToUnsigned_DoesNotFit()
    {
        var program = AssertNoDiagnostics("""
            func Show(value: UInt64) { }
            func Show(value: Long) { }
            func Main() {
                let n: Int = 1
                Show(n)
            }
            """);

        Assert.Equal("Long", CallInMain(program, 1).Function.Parameters[0].Type.Name);
    }

    [Fact]
    public void Call_TiedOnExactness_ReportsAmbiguityWithTheTiedCandidates()
    {
        var (program, source) = Bind("""
            func Add(a: Int, b: Long) { }
            func Add(a: Long, b: Int) { }
            func Add(a: Long, b: Long) { }
            func Main() {
                let n: Int = 1
                Add(n, n)
            }
            """);

        var diagnostic = Assert.Single(program.Diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.AmbiguousCall, diagnostic.Descriptor);
        Assert.Equal("The call to 'Add' is ambiguous between 2 overloads", diagnostic.Message);
        Assert.Equal("Add", source.GetText(diagnostic.Span));
        Assert.Equal(
            [("Candidate: Add(a: Int, b: Long)", (1, 6)), ("Candidate: Add(a: Long, b: Int)", (2, 6))],
            diagnostic.Notes.Select(n => (n.Message, LineAndColumn(source, n.Span))));
    }

    [Theory]
    [InlineData("Int", "Long", "Double", "Long")] // An integer prefers an integer type
    [InlineData("Int16", "Double", "Int", "Int")]
    [InlineData("Int8", "Long", "Int16", "Int16")]
    [InlineData("Int16", "Double", "Float", "Float")]
    [InlineData("Int16", "Float", "Long", "Long")]
    [InlineData("UInt8", "UInt64", "UInt32", "UInt32")]
    [InlineData("UInt8", "Float", "UInt16", "UInt16")]
    [InlineData("Char", "Long", "Int", "Int")]
    [InlineData("Int", "Any", "Long", "Long")]
    [InlineData("Float", "Any", "Double", "Double")]
    [InlineData("String", "Any", "System.IComparable", "IComparable")]
    public void Call_WithoutAnExactMatch_SelectsTheMoreSpecificType(string argument, string first, string second, string expected)
    {
        foreach (var (one, other) in new[] { (first, second), (second, first) })
        {
            var program = AssertNoDiagnostics($$"""
                func Show(value: {{one}}) { }
                func Show(value: {{other}}) { }
                func Call(n: {{argument}}) {
                    Show(n)
                }
                func Main() { }
                """);

            var statement = Assert.IsType<BoundExpressionStatement>(Assert.Single(program.Functions.Single(f => f.Symbol.Name == "Call").Statements));
            Assert.Equal(expected, Assert.IsType<BoundCallExpression>(statement.Expression).Function.Parameters[0].Type.Name);
        }
    }

    [Fact]
    public void Call_WithTypesThatDoNotConvertToEachOther_IsAmbiguous()
    {
        // Each overload is of an interface that an Int has, and neither interface extends the other.
        var (program, source) = Bind("""
            func Show(value: System.IComparable) { }
            func Show(value: System.IFormattable) { }
            func Main() {
                Show(1)
            }
            """);

        var diagnostic = Assert.Single(program.Diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.AmbiguousCall, diagnostic.Descriptor);
        Assert.Equal(
            ["Candidate: Show(value: IComparable)", "Candidate: Show(value: IFormattable)"],
            diagnostic.Notes.Select(n => n.Message));
        Assert.Equal((4, 5), LineAndColumn(source, diagnostic.Span));
    }

    private const string Pets = """

        interface Pet
        interface Named
        interface BigPet : Pet
        open class Animal
        class Puppy : Animal(), BigPet, Named
        """;

    /// <summary>
    /// A call chooses an overload only if it is more specific than every other one. The first <c>F</c> is more specific than the
    /// second and that than the third, but the first is not more specific than the third.
    /// </summary>
    [Fact]
    public void Call_WhoseOnlyUnbeatenOverloadDoesNotBeatEveryOther_IsAmbiguousBetweenThese()
        => AssertErrors(
            $$"""
            func F(x: Animal, y: BigPet) { }
            func F(x: BigPet, y: Pet) { }
            func F(x: Pet, y: Named) { }
            func Main() { F(Puppy(), Puppy()) }
            {{Pets}}
            """,
            "SILK2056 4:15: The call to 'F' is ambiguous between 2 overloads\n1:6: Candidate: F(x: Animal, y: BigPet)\n3:6: Candidate: F(x: Pet, y: Named)");

    /// <summary>
    /// Each of the first three is more specific than the next, and the third than the first. All are more specific than the
    /// fourth, and one of them than the fifth, so these are not tied. Defaults do not choose one that another is more specific than.
    /// </summary>
    [Fact]
    public void Call_WithEveryOverloadLessSpecificThanAnother_IsAmbiguousBetweenThoseInTheCircle()
        => AssertErrors(
            $$"""
            func F(x: Animal, y: BigPet, z: Pet) { }
            func F(x: BigPet, y: Pet, z: Named, n: Int = 0) { }
            func F(x: Pet, y: Named, z: BigPet, n: Int = 0) { }
            func F(x: Any, y: Any, z: Any) { }
            func F(x: Animal, y: Pet, z: Any) { }
            func Main() { F(Puppy(), Puppy(), Puppy()) }
            {{Pets}}
            """,
            "SILK2056 6:15: The call to 'F' is ambiguous between 3 overloads\n1:6: Candidate: F(x: Animal, y: BigPet, z: Pet)\n"
                + "2:6: Candidate: F(x: BigPet, y: Pet, z: Named, n: Int)\n3:6: Candidate: F(x: Pet, y: Named, z: BigPet, n: Int)");

    /// <summary>
    /// The only overload that none is more specific than is <c>F(Animal, BigPet)</c>, which ties with <c>F(Pet, Named)</c>. Defaults
    /// can choose the first of these. They never choose the second, because <c>F(BigPet, Pet)</c> is more specific than it.
    /// </summary>
    [Theory]
    [InlineData("F(x: Animal, y: BigPet); F(x: BigPet, y: Pet); F(x: Pet, y: Named, z: Int = 0)", null)]
    [InlineData("F(x: Animal, y: BigPet); F(x: BigPet, y: Pet, z: Int = 0); F(x: Pet, y: Named, z: Int = 0)", null)]
    [InlineData("F(x: Animal, y: BigPet, z: Int = 0); F(x: BigPet, y: Pet); F(x: Pet, y: Named)", "13")]
    [InlineData("F(x: Animal, y: BigPet, z: Int = 0); F(x: BigPet, y: Pet, z: Int = 0); F(x: Pet, y: Named)", "13")]
    [InlineData("F(x: Animal, y: BigPet); F(x: Pet, y: Named); F(x: BigPet, y: Pet, z: Int = 0)", "12")]
    // The last one is out because it fills a default.
    [InlineData("F(x: Animal, y: BigPet); F(x: BigPet, y: Pet); F(x: Pet, y: Named); F(x: Pet, y: Named, z: Int = 0)", "13")]
    public void Call_WithoutAClosestOverload_IsDecidedByDefaultsOnlyForAnUnbeatenOne(string overloads, string? tied)
    {
        var functions = overloads.Split("; ");
        var program = $$"""
            func Main() { let n: Int = F(Puppy(), Puppy()) }
            {{string.Join('\n', functions.Select(static (function, i) => $"func {function}: {(i == 0 ? "Int = 1" : "String = \"\"")}"))}}
            {{Pets}}
            """;

        if (tied is null)
            AssertNoDiagnostics(program);
        else
        {
            AssertErrors(program, string.Join('\n',
            [
                "SILK2056 1:28: The call to 'F' is ambiguous between 2 overloads",
                .. tied.Select(digit => digit - '0').Select(number => $"{number + 1}:6: Candidate: {functions[number - 1].Replace(" = 0", "", StringComparison.Ordinal)}"),
            ]));
        }
    }

    [Fact]
    public void Call_NoOverloadFitsByType_ReportsNoMatchingOverloadWithEveryCandidate()
    {
        var (program, source) = Bind("""
            func Show(value: Int) { }
            func Show(value: String) { }
            func Main() {
                Show(true)
            }
            """);

        var diagnostic = Assert.Single(program.Diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.NoMatchingOverload, diagnostic.Descriptor);
        Assert.Equal("No overload of 'Show' accepts these arguments", diagnostic.Message);
        Assert.Equal(
            [("Candidate: Show(value: Int)", (1, 6)), ("Candidate: Show(value: String)", (2, 6))],
            diagnostic.Notes.Select(n => (n.Message, LineAndColumn(source, n.Span))));
    }

    /// <summary>The other arguments are for a type that is known only where the overloads agree on it.</summary>
    [Theory]
    [InlineData("Show(missing)")]
    [InlineData("Show(missing, .Max(1.5, 2.5))")] // The literals fit Double, but not Decimal
    [InlineData("Add(missing, .Max(\"a\", 2))", "Argument for parameter 'x' of 'Int.Max': cannot convert type 'String' to 'Int'")]
    public void Call_WithAnErroneousArgument_ReportsNothingThatFollowsFromIt(string call, params string[] others)
    {
        var (program, _) = Bind($$"""
            func Show(value: Int) { }
            func Show(value: String) { }
            func Show(value: Int, max: System.Decimal) { }
            func Show(value: String, max: Double) { }
            func Add(value: Int, max: Int) { }
            func Add(value: String, max: Int) { }
            func Main() {
                {{call}}
            }
            """);

        Assert.Equal(["The name 'missing' does not exist in the current context", .. others], program.Diagnostics.Select(d => d.Message));
    }

    [Fact]
    public void Call_IntegerLiteralAdaptingToEitherOverload_IsAmbiguous()
    {
        // A literal's own type is Int, so adapting it to UInt8 is not an exact match.
        var (program, _) = Bind("""
            func Show(value: Long) { }
            func Show(value: UInt8) { }
            func Main() {
                Show(2)
            }
            """);

        var diagnostic = Assert.Single(program.Diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.AmbiguousCall, diagnostic.Descriptor);
    }

    [Fact]
    public void Call_SelectsAFloatingPointOverloadALongLiteralIsExactIn()
    {
        var program = AssertNoDiagnostics("""
            func Show(value: Double) { }
            func Show(value: String) { }
            func Main() {
                Show(3000000000)
            }
            """);

        Assert.Equal("Double", CallInMain(program).Function.Parameters[0].Type.Name);
    }

    [Fact]
    public void Call_SelectsTheOverloadAConditionalArgumentAdaptsTo()
    {
        var program = AssertNoDiagnostics("""
            func Show(value: UInt8) { }
            func Show(value: String) { }
            func Main() {
                let c = true
                Show(if c { 1 } else { 2 })
            }
            """);

        var call = CallInMain(program, 1);
        Assert.Equal("UInt8", call.Function.Parameters[0].Type.Name);
        Assert.Equal("UInt8", Assert.Single(call.Arguments).Type.Name);
    }

    [Theory]
    [InlineData("when { c -> 1; else -> 2 }")]
    [InlineData("c ? 1 : 2")]
    [InlineData("(if c { 1 } else { 2 })")]
    public void Call_SelectsTheOverloadEveryConditionalArgumentAdaptsTo(string argument)
    {
        var program = AssertNoDiagnostics($$"""
            func Show(value: UInt8) { }
            func Show(value: String) { }
            func Main() {
                let c = true
                Show({{argument}})
            }
            """);

        var call = CallInMain(program, 1);
        Assert.Equal("UInt8", call.Function.Parameters[0].Type.Name);
        Assert.Equal("UInt8", Assert.Single(call.Arguments).Type.Name);
    }

    [Theory]
    [InlineData("if c { a } else { b }")]
    [InlineData("when { c -> a; else -> b }")]
    [InlineData("c ? a : b")]
    public void Call_WithAConditionalArgumentWithoutATypeOfItsOwn_SkipsTheOverloadItsBranchesDoNotConvertTo(string argument)
    {
        // Int16 and UInt16 have no common type; both convert to Double, neither to String.
        var program = AssertNoDiagnostics($$"""
            func Show(value: Double) { }
            func Show(value: String) { }
            func Main() {
                let c = true
                let a: Int16 = 1
                let b: UInt16 = 2
                Show({{argument}})
            }
            """);

        var call = CallInMain(program, 3);
        Assert.Equal("Double", call.Function.Parameters[0].Type.Name);
        Assert.Equal("Double", Assert.Single(call.Arguments).Type.Name);
    }

    [Theory]
    [InlineData("func Show(value: Double) { }\nfunc Show(value: Float) { }")]
    [InlineData("func Show(value: Float) { }\nfunc Show(value: Double) { }")]
    public void Call_WithAConditionalArgumentWithoutATypeOfItsOwn_PrefersTheParameterTypeThatConvertsToTheOther(string overloads)
    {
        // Float converts implicitly to Double, so Show(Float) is the more specific.
        var program = AssertNoDiagnostics($$"""
            {{overloads}}
            func Main() {
                let c = true
                let a: Int16 = 1
                let b: UInt16 = 2
                Show(if c { a } else { b })
            }
            """);

        Assert.Equal("Float", CallInMain(program, 3).Function.Parameters[0].Type.Name);
    }

    [Fact]
    public void Call_WithAConditionalArgumentWithoutATypeOfItsOwnNoOverloadAccepts_ReportsOnlyItsBranches()
    {
        // The call fails only because of the conditional, which is reported on its own.
        var d = AssertSingleError("""
            func Show(value: String) { }
            func Show(value: Bool) { }
            func Main() {
                let c = true
                let a: Int16 = 1
                let b: UInt16 = 2
                Show(if c { a } else { b })
            }
            """, DiagnosticDescriptors.Binder.IncompatibleBranchTypes, 7, 10);
        Assert.Equal("The branches of 'if' have incompatible types 'Int16' and 'UInt16'", d.Message);
    }

    [Fact]
    public void Call_WithAConditionalArgumentWithoutATypeOfItsOwnAndAnotherThatFitsNoOverload_ReportsBoth()
    {
        var (program, source) = Bind("""
            func Show(value: Double, other: String) { }
            func Show(value: Float, other: Bool) { }
            func Main() {
                let c = true
                let a: Int16 = 1
                let b: UInt16 = 2
                Show(if c { a } else { b }, 5)
            }
            """);

        Assert.Equal(
            [
                (DiagnosticDescriptors.Binder.IncompatibleBranchTypes, (7, 10), "The branches of 'if' have incompatible types 'Int16' and 'UInt16'"),
                (DiagnosticDescriptors.Binder.NoMatchingOverload, (7, 5), "No overload of 'Show' accepts these arguments"),
            ],
            program.Diagnostics.Select(d => (d.Descriptor, LineAndColumn(source, d.Span), d.Message)));
    }

    [Fact]
    public void Call_WithAConditionalArgumentWithoutATypeOfItsOwnTiedBetweenOverloads_ReportsOnlyTheAmbiguity()
    {
        // The conditional fits both overloads, Float better and Double worse than the
        // literal fits Long and Int, so neither is more specific. The conditional is no error.
        var d = AssertSingleError("""
            func Show(v: Float, w: Long) { }
            func Show(v: Double, w: Int) { }
            func Main() {
                let c = true
                let a: Int16 = 1
                let b: UInt16 = 2
                Show(if c { a } else { b }, 1)
            }
            """, DiagnosticDescriptors.Binder.AmbiguousCall, 7, 5);
        Assert.Equal("The call to 'Show' is ambiguous between 2 overloads", d.Message);
    }

    [Fact]
    public void Call_WithAnErroneousConditionalArgumentTiedBetweenOverloads_ReportsOnlyTheError()
    {
        // The branch's error, not the branches' types, keeps the conditional from having a
        // type of its own, so the tie follows from that error.
        // Its other branch converts to only one of the tied types, so binding it against
        // the other must not report it.
        var d = AssertSingleError("""
            func Show(v: Int16) { }
            func Show(v: UInt16) { }
            func Main() {
                let c = true
                let b: UInt16 = 2
                Show(if c { missing } else { b })
            }
            """, DiagnosticDescriptors.Binder.UndefinedIdentifier, 6, 17);
        Assert.Equal("The name 'missing' does not exist in the current context", d.Message);
    }

    [Theory]
    [InlineData("func Show(v: Foo) { }\nfunc Show(v: Double) { }", 1)]
    [InlineData("func Show(v: Double) { }\nfunc Show(v: Foo) { }", 2)]
    public void Call_WithAConditionalArgumentWithoutATypeOfItsOwn_ReportsOnlyAnUndefinedParameterType(string overloads, int line)
    {
        // Whichever overload is declared first, only the parameter's own error is reported.
        var d = AssertSingleError(CallWithAConditionalWithoutATypeOfItsOwn(overloads),
            DiagnosticDescriptors.Binder.UndefinedType, line, 14);
        Assert.Equal("The type 'Foo' could not be found", d.Message);
    }

    [Theory]
    [InlineData("func Show(v: Unit) { }\nfunc Show(v: Double) { }", 1)]
    [InlineData("func Show(v: Double) { }\nfunc Show(v: Unit) { }", 2)]
    [InlineData("func Show(v: Unit) { }", 1)]
    public void Call_WithAConditionalArgumentWithoutATypeOfItsOwn_ReportsOnlyAUnitParameter(string overloads, int line)
    {
        // Whichever overload is declared first, and with a single candidate, only the
        // parameter's own error is reported.
        var d = AssertSingleError(CallWithAConditionalWithoutATypeOfItsOwn(overloads),
            DiagnosticDescriptors.Binder.UnitParameter, line, 14);
        Assert.Equal("Parameter 'v' cannot have type 'Unit'", d.Message);
    }

    private static string CallWithAConditionalWithoutATypeOfItsOwn(string overloads) => $$"""
        {{overloads}}
        func Main() {
            let c = true
            let a: Int16 = 1
            let b: UInt16 = 2
            Show(if c { a } else { b })
        }
        """;

    [Fact]
    public void Call_WithAWhenArgumentAdaptingToEitherOverload_IsAmbiguous()
    {
        // As for a literal, adapting the literals of a when to UInt8 is not an exact match.
        var (program, _) = Bind("""
            func Show(value: Long) { }
            func Show(value: UInt8) { }
            func Main() {
                let c = true
                Show(when { c -> 1; else -> 2 })
            }
            """);

        Assert.Equal([DiagnosticDescriptors.Binder.AmbiguousCall], program.Diagnostics.Select(d => d.Descriptor));
    }

    [Fact]
    public void Call_NoOverloadAccepts_BindsItsArgumentsAgainstTheOneThatFitsByArity()
    {
        // F(Double, String) is the only overload two arguments fit, so the branches unify
        // to Double and only the second argument is reported.
        var (program, source) = Bind("""
            func F(x: Double, y: String): Int = 0
            func F(z: Int): Int = 1
            func Main() {
                let c = true
                let a: Int16 = 1
                let b: UInt8 = 2
                F(if c { a } else { b }, 5)
            }
            """);

        var diagnostic = Assert.Single(program.Diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.ArgumentTypeMismatch, diagnostic.Descriptor);
        Assert.Equal((7, 30), LineAndColumn(source, diagnostic.Span));
    }

    [Fact]
    public async Task Call_BindsDeeplyNestedConditionalArgumentsWithinATimeBound()
    {
        // Each call tests its conditional argument against both overloads. Unless trials are
        // shared with the calls around it, the innermost call is bound again for every trial
        // of every call around it.
        var call = "0";
        for (var i = 0; i < 25; i++)
            call = $"F(if c {{ {call} }} else {{ 0 }})";

        var source = $$"""
            func F(x: Int): Int = x
            func F(x: Long): Int = 1
            func Main() {
                let c = true
                let v = {{call}}
            }
            """;

        await Task.Run(() => AssertNoDiagnostics(source)).WaitAsync(TimeSpan.FromSeconds(60));
    }

    /// <summary>
    /// Whether <c>x</c> has the method at all is asked first, in a trial that is not kept, so that one must not bind the arguments.
    /// </summary>
    [Theory]
    [InlineData("class C : Missing { }", 11)]
    [InlineData("class C { let F: Missing = 1 }", 18)]
    [InlineData("class C { func F(n: Missing): Int = 1 }", 21)]
    public async Task CallOfAnUnknownMethodOnANullableValue_BindsDeeplyNestedArgumentsWithinATimeBound(string type, int column)
    {
        var call = "0";
        for (var i = 0; i < 25; i++)
            call = $"P(c ? x.F({call}) : 0)";

        await Task.Run(() => AssertErrors(
            $"{type}\nfunc P(n: Int): Int = n\nfunc P(n: Long): Int = 1\nfunc G(x: C?, c: Bool) {{ let v = {call} }}\nfunc Main() {{ }}",
            $"SILK2014 1:{column}: The type 'Missing' could not be found",
            "SILK2351 4:42: Cannot use 'F' on a value of type 'C?' because it may be null; use '?.', '!!' or check for null first")).WaitAsync(TimeSpan.FromSeconds(60));
    }

    [Fact]
    public void Call_TestingCandidatesForAConditionalArgument_ReportsItsDiagnosticsOnce()
    {
        var (program, _) = Bind("""
            func Show(value: UInt8) { }
            func Show(value: String) { }
            func Main() {
                Show(if missing { 1 } else { 2 })
            }
            """);

        var diagnostic = Assert.Single(program.Diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.UndefinedIdentifier, diagnostic.Descriptor);
        Assert.Equal("UInt8", CallInMain(program).Function.Parameters[0].Type.Name);
    }

    [Fact]
    public void Call_TestingCandidatesForAConditionalArgument_KeepsTheDiagnosticsOfAFunctionItInfers()
    {
        // Twice() is first read inside a trial, which binds its body to infer its return type.
        var (program, source) = Bind("""
            func Show(value: UInt8) { }
            func Show(value: String) { }
            func Main() {
                let c = true
                Show(if c { Twice() } else { 2 })
            }
            func Twice() = missing * 2
            """);

        var diagnostic = Assert.Single(program.Diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.UndefinedIdentifier, diagnostic.Descriptor);
        Assert.Equal((7, 16), LineAndColumn(source, diagnostic.Span));
    }

    [Fact]
    public void Call_ReportsTheDiagnosticsOfAFunctionATrialInfersWhereTheCallIsBound()
    {
        // Twice() is first read inside a trial; its body's error follows the argument's own.
        var (program, source) = Bind("""
            func Show(value: UInt8) { }
            func Show(value: String) { }
            func Main() {
                let c = true
                Show(if missing { Twice() } else { 2 })
            }
            func Twice() = undefined * 2
            """);

        Assert.Equal(
            [(5, 13), (7, 16)],
            program.Diagnostics.Select(d => LineAndColumn(source, d.Span)));
    }

    [Fact]
    public void Call_ReportsTheDiagnosticsOfAFunctionATrialInfersInSourceOrder()
    {
        var (program, source) = Bind("""
            func Show(value: Int, other: Int) { }
            func Show(value: String, other: Int) { }
            func Main() {
                let c = true
                Show(if c { H() } else { 1 }, mid + H())
            }
            func H() = missingH
            """);

        Assert.Equal(
            [(5, 35), (7, 12)],
            program.Diagnostics.Select(d => LineAndColumn(source, d.Span)));
    }

    [Fact]
    public void Call_WithoutAConditionalArgument_ReportsFunctionDiagnosticsInSourceOrder()
    {
        // H's body is bound where the first argument reads its return type, before the rest of Main and G.
        var (program, source) = Bind("""
            func Show(a: Int, b: Int) { }
            func Show(a: String, b: String) { }
            func Main() {
                Show(H(), mid + G())
            }
            func G() = H() + missingG
            func H() = missingH
            """);

        Assert.Equal(
            [(4, 15), (6, 18), (7, 12)],
            program.Diagnostics.Select(d => LineAndColumn(source, d.Span)));
    }

    [Fact]
    public void Call_ReportsAReturnTypeCycleATrialFindsOnce()
    {
        // A trial in Loop's body reads Loop's return type while it is being inferred.
        var (program, source) = Bind("""
            func Show(value: UInt8): Int = 0
            func Show(value: String): Int = 1
            func Loop() = Show(if true { Loop() } else { 2 })
            func Main() { }
            """);

        var diagnostic = Assert.Single(program.Diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.ReturnTypeCannotBeInferred, diagnostic.Descriptor);
        Assert.Equal((3, 6), LineAndColumn(source, diagnostic.Span));
        Assert.Equal(
            [("'Loop' calls 'Loop' here", (3, 30))],
            diagnostic.Notes.Select(n => (n.Message, LineAndColumn(source, n.Span))));
    }

    [Fact]
    public void Call_NotesACycleWhoseInferenceATrialStarted()
    {
        // A trial of Show's conditional argument starts inferring Back's return type.
        var (program, source) = Bind("""
            func Show(value: UInt8): Int = 0
            func Show(value: String): Int = 1
            func Start() = Show(if true { Back() } else { 2 })
            func Back() = Start()
            func Main() { }
            """);

        Assert.Equal(
            [
                ((3, 6), "'Start' calls 'Back' here", (3, 31)),
                ((4, 6), "'Back' calls 'Start' here", (4, 15)),
            ],
            program.Diagnostics.Select(d => (LineAndColumn(source, d.Span), Assert.Single(d.Notes).Message, LineAndColumn(source, d.Notes[0].Span))));
    }

    [Fact]
    public void Call_ReportsTheDiagnosticsOfAConditionalArgumentInSourceOrder()
    {
        var (program, source) = Bind("""
            func Show(value: UInt8, count: Int) { }
            func Show(value: String, count: Int) { }
            func Main() {
                Show(if first { 1 } else { 2 }, second)
            }
            """);

        Assert.Equal(
            [(4, 13), (4, 37)],
            program.Diagnostics.Select(d => LineAndColumn(source, d.Span)));
    }

    [Fact]
    public void Call_MatchesTypesOfNamedArgumentsByParameter()
    {
        // By argument position, "x" and 1 would fit Show(a: String, b: Int); by parameter,
        // a is 1 and b is "x", which only Show(a: Int, b: String) accepts.
        var program = AssertNoDiagnostics("""
            func Show(a: String, b: Int) { }
            func Show(a: Int, b: String) { }
            func Main() {
                Show(b: "x", a: 1)
            }
            """);

        Assert.Equal(["Int", "String"], CallInMain(program).Function.Parameters.Select(p => p.Type.Name));
    }

    [Theory]
    [InlineData("Int", "String")]
    [InlineData("Long", "Double")] // Only an integer argument prefers the integer type.
    public void Call_WithANothingArgument_IsAmbiguous(string one, string other)
    {
        var (program, _) = Bind($$"""
            func Show(value: {{one}}) { }
            func Show(value: {{other}}) { }
            func Main() {
                Show(return)
            }
            """);

        Assert.Equal([DiagnosticDescriptors.Binder.AmbiguousCall], program.Diagnostics.Select(d => d.Descriptor));
    }

    [Fact]
    public void Call_WithANothingArgument_SelectsTheMoreSpecificType()
    {
        var program = AssertNoDiagnostics("""
            func Show(value: Any) { }
            func Show(value: Long) { }
            func Main() {
                Show(return)
            }
            """);

        Assert.Equal("Long", CallInMain(program).Function.Parameters[0].Type.Name);
    }

    [Fact]
    public void Call_WithAUnitArgument_ReportsThatItHasNoValue()
    {
        var diagnostic = AssertSingleError("""
            func Show(value: Int) { }
            func Show(value: String) { }
            func Main() {
                Show(Print("a"))
            }
            """, DiagnosticDescriptors.Binder.ExpressionHasNoValue, 4, 10);

        Assert.Contains("'Unit'", diagnostic.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Call_WithAUnitArgumentAndTooManyArguments_ReportsBoth()
    {
        var (program, _) = Bind("""
            func Show(value: Int) { }
            func Show(value: String) { }
            func Main() {
                Show(Print("a"), 2, 3)
            }
            """);

        Assert.Equal(
            [DiagnosticDescriptors.Binder.ExpressionHasNoValue, DiagnosticDescriptors.Binder.NoMatchingOverload],
            program.Diagnostics.Select(d => d.Descriptor));
    }

    [Fact]
    public void Call_WithAUnitArgumentAndAnotherThatFitsNoOverload_ReportsBoth()
    {
        var (program, _) = Bind("""
            func Show(a: Int, b: Int) { }
            func Show(a: String, b: String) { }
            func Main() {
                Show(Print("a"), true)
            }
            """);

        Assert.Equal(
            [DiagnosticDescriptors.Binder.ExpressionHasNoValue, DiagnosticDescriptors.Binder.NoMatchingOverload],
            program.Diagnostics.Select(d => d.Descriptor));
    }

    [Fact]
    public void Call_TiedOutsideAnErroneousParameterTypeTheyShare_ReportsOnlyTheTypes()
    {
        var (program, _) = Bind("""
            func Add(a: Int, b: Long, c: Bad) { }
            func Add(a: Long, b: Int, c: Bad) { }
            func Main() {
                let n: Int = 1
                Add(n, n, 1)
            }
            """);

        Assert.Equal(
            [DiagnosticDescriptors.Binder.UndefinedType, DiagnosticDescriptors.Binder.UndefinedType],
            program.Diagnostics.Select(d => d.Descriptor));
    }

    [Fact]
    public void Call_WithAnErroneousArgumentOutsideTheTie_StillReportsTheAmbiguity()
    {
        var (program, _) = Bind("""
            func Add(a: Int, b: Long, c: Int) { }
            func Add(a: Long, b: Int, c: Int) { }
            func Main() {
                let n: Int = 1
                Add(n, n, missing)
            }
            """);

        Assert.Equal(
            [DiagnosticDescriptors.Binder.UndefinedIdentifier, DiagnosticDescriptors.Binder.AmbiguousCall],
            program.Diagnostics.Select(d => d.Descriptor));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("if c { missing } else { 2 }")]
    [InlineData("if c { 2 } else { missing }")]
    [InlineData("c ? missing : 2")]
    [InlineData("when { c -> missing; else -> 2 }")]
    [InlineData("(c ? (missing) : 2)")]
    [InlineData("c ? 1 : (if c { 2 } else { when { c -> 3; else -> missing } })")]
    [InlineData("if c { let n = 1; missing + n } else { 2 }")]
    [InlineData("-(c ? missing : 2)")]
    [InlineData("(c ? missing : 2) + 1")]
    [InlineData("Pick(c ? missing : 2, 1)")]
    [InlineData("c ? Pick(c ? missing : 2, 1) : 2")]
    [InlineData("if c { let unknown = missing; unknown } else { 2 }")]
    public void Call_WithAnArgumentThatHasAnError_ReportsNothingAboutItsResult(string argument)
    {
        // Without the error, the call may mean the other overload, which returns an Int.
        Assert.Equal(["The name 'missing' does not exist in the current context"], ErrorsOfPick(argument));
    }

    [Theory]
    [InlineData("missing ? 1 : 2")]
    [InlineData("if missing { 1 } else { 2 }")]
    [InlineData("if c { missing; 1 } else { 2 }")]
    [InlineData("when { missing -> 1; else -> 2 }")]
    [InlineData("when (missing) { 1 -> 1; else -> 2 }")]
    [InlineData("when (missing) { 1 -> 1; 2 -> 2 }")]
    public void Call_WithAnErrorThatDoesNotChangeTheTypeOfItsArgument_StillReportsItsResult(string argument)
    {
        Assert.Equal(
            ["The name 'missing' does not exist in the current context", "Cannot convert type 'String' to 'Int'"],
            ErrorsOfPick(argument));
    }

    [Theory]
    [InlineData("if c { missing }")]
    [InlineData("if c { let v = missing; v }")]
    public void Call_WithAnIfWithoutElseWhoseBranchHasAnError_ReportsThatTheArgumentHasNoValue(string argument)
    {
        Assert.Equal(
            ["The name 'missing' does not exist in the current context", "An expression of type 'Unit' does not produce a value"],
            ErrorsOfPick(argument));
    }

    /// <summary>
    /// Gets the errors of a program that uses the result of a call as an <c>Int</c>, whose first argument is
    /// <paramref name="argument"/> and whose second one fits the overload that returns a <c>String</c> better.
    /// </summary>
    private static IEnumerable<string> ErrorsOfPick(string argument)
        => Analyze($$"""
            func Pick(a: Any, k: Any): Int = 1
            func Pick(a: Int, k: Int): String = "p"
            func Main() {
                let c = true
                let result: Int = Pick({{argument}}, 1)
            }
            """).Diagnostics.Select(static d => d.Message);

    [Fact]
    public void Call_WithAVariableOfAnUnknownType_ReportsNothingAboutItsResult()
    {
        AssertSingleError("""
            func Pick(a: Any, k: Any): Int = 1
            func Pick(a: Int, k: Int): String = "p"
            func Use(a: Missing): Int = Pick(a, 1)
            func Main() { }
            """, DiagnosticDescriptors.Binder.UndefinedType, 3, 13);
    }

    [Theory]
    [InlineData("2.5")]
    [InlineData("c ? 2.5 : 2")]
    [InlineData("c ? 2 : (if c { 2.5 } else { 2 })")]
    [InlineData("if c { let n = 2.5; n } else { 2 }")]
    [InlineData("when { c -> 2.5; else -> 2 }")]
    public void Call_WithAnArgumentThatDoesNotFit_ReportsNothingAboutItsResult(string argument)
    {
        // Only one overload takes one argument, but the call may lack the other one of the second.
        var (_, diagnostics, _) = Analyze($$"""
            func Pick(a: Int): String = "p"
            func Pick(a: Any, k: Any): Int = 1
            func Main() {
                let c = true
                let result: Int = Pick({{argument}})
            }
            """);

        Assert.Equal([DiagnosticDescriptors.Binder.ExplicitConversionRequired], diagnostics.Select(static d => d.Descriptor));
    }

    [Fact]
    public void Call_WithAWhenThatMayCoverItsUnknownSubject_StillReportsItsResult()
    {
        // The parameter gives the argument its type, which what happens to other values does not change.
        var (_, diagnostics, _) = Analyze("""
            func Pick(a: Int): String = "p"
            func Main() {
                let result: Int = Pick(when (missing) { 1 -> 1; 2 -> 2 })
            }
            """);

        Assert.Equal(
            [DiagnosticDescriptors.Binder.UndefinedIdentifier, DiagnosticDescriptors.Binder.TypeMismatch],
            diagnostics.Select(static d => d.Descriptor));
    }

    [Fact]
    public void Call_ToOverloadsWithErroneousParameterTypes_ReportsOnlyTheTypes()
    {
        var (program, _) = Bind("""
            func Show(value: Missing) { }
            func Show(value: Unknown) { }
            func Main() {
                Show(1)
            }
            """);

        Assert.Equal(
            [DiagnosticDescriptors.Binder.UndefinedType, DiagnosticDescriptors.Binder.UndefinedType],
            program.Diagnostics.Select(d => d.Descriptor));
    }

    [Fact]
    public void SelfRecursiveCall_WithAnErroneousArgument_ReportsBoth()
    {
        var (program, source) = Bind("""
            func F(n: Int) = F(missing)
            func Main() { }
            """);

        Assert.Equal(
            [
                (DiagnosticDescriptors.Binder.ReturnTypeCannotBeInferred, (1, 6)),
                (DiagnosticDescriptors.Binder.UndefinedIdentifier, (1, 20)),
            ],
            program.Diagnostics.Select(d => (d.Descriptor, LineAndColumn(source, d.Span))));
    }

    [Fact]
    public void Call_NoOverloadFits_StillBindsItsArguments()
    {
        var (program, _) = Bind("""
            func Show(value: Int) { }
            func Show(value: String) { }
            func Main() {
                Show(missing, 2)
            }
            """);

        Assert.Equal(
            [DiagnosticDescriptors.Binder.UndefinedIdentifier, DiagnosticDescriptors.Binder.NoMatchingOverload],
            program.Diagnostics.Select(d => d.Descriptor));
    }

    [Fact]
    public void Call_ToAnOverloadWithAnInferredReturnType_UsesTheInferredType()
    {
        var program = AssertNoDiagnostics("""
            func Twice(value: Int) = value * 2
            func Twice(text: String) = text + text
            func Main() {
                let n: Int = Twice(value: 2)
            }
            """);

        var declaration = Assert.IsType<BoundVariableDeclaration>(MainOf(program).Statements[0]);
        Assert.Equal("Int", declaration.Initializer!.Type.Name);
    }
}

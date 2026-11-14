using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Declaring several top-level functions under one name, and choosing among them at a
/// call by arity and argument names.
/// </summary>
public sealed class BinderOverloadTests
{
    private static BoundCallExpression CallInMain(BoundProgram program, int statement = 0)
    {
        var main = MainOf(program);
        var expression = Assert.IsType<BoundExpressionStatement>(main.Body.Statements[statement]).Expression;
        return Assert.IsType<BoundCallExpression>(expression);
    }

    private static (int Line, int Column) LineAndColumn(SourceText source, TextSpan span) => source.GetLineAndColumn(span.Start);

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

    [Fact]
    public void Function_NamedLikeAType_ReportsDuplicateSymbol()
    {
        var diagnostic = AssertSingleError("""
            func Int(value: Int) { }
            func Main() { }
            """, DiagnosticDescriptors.Binder.DuplicateSymbol, 1, 6);

        Assert.Contains("'Int'", diagnostic.Message, StringComparison.Ordinal);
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

    [Fact]
    public void Call_FittingTwoOverloadsOnlyThroughADefault_IsAmbiguous()
    {
        // Preferring the overload that fills no parameter from a default is #105.
        var (program, _) = Bind("""
            func Show(value: Int) { }
            func Show(value: Int, times: Int = 2) { }
            func Main() {
                Show(1)
            }
            """);

        var diagnostic = Assert.Single(program.Diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.AmbiguousCall, diagnostic.Descriptor);
        Assert.Equal(2, diagnostic.Notes.Length);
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
    public void Call_SeveralOverloadsFit_ReportsAmbiguityWithTheFittingCandidates()
    {
        var (program, source) = Bind("""
            func Show(value: Int) { }
            func Show(value: Int, times: Int) { }
            func Show(value: String) { }
            func Main() {
                Show(1)
            }
            """);

        var diagnostic = Assert.Single(program.Diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.AmbiguousCall, diagnostic.Descriptor);
        Assert.Equal("The call to 'Show' is ambiguous between 2 overloads", diagnostic.Message);
        Assert.Equal("Show", source.GetText(diagnostic.Span));
        Assert.Equal(
            [("Candidate: Show(value: Int)", (1, 6)), ("Candidate: Show(value: String)", (3, 6))],
            diagnostic.Notes.Select(n => (n.Message, LineAndColumn(source, n.Span))));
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

        var declaration = Assert.IsType<BoundVariableDeclaration>(MainOf(program).Body.Statements[0]);
        Assert.Equal("Int", declaration.Initializer!.Type.Name);
    }
}

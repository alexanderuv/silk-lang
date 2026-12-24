using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Binding of calls of static .NET methods: what a name before a dot refers to, and the
/// method a call chooses.
/// </summary>
public sealed class BinderStaticCallTests
{
    [Fact]
    public void Call_BindsToTheMethodItsArgumentsChoose()
    {
        var call = Assert.IsType<BoundCallExpression>(BindLastInitializer("let x = Math.Max(3, 7L)"));

        var method = Assert.IsType<MetadataMethod>(call.Function);
        Assert.Equal("Math.Max", method.DisplayName);
        Assert.Equal([TypeSymbol.Long, TypeSymbol.Long], method.Parameters.Select(static parameter => parameter.Type));
        Assert.Equal(TypeSymbol.Long, call.Type);
        Assert.All(call.Arguments, static argument => Assert.Equal(TypeSymbol.Long, argument.Type));
    }

    [Theory]
    [InlineData("Int.Parse(\"1\")", "Int.Parse")]
    [InlineData("Int32.Parse(\"1\")", "Int.Parse")]
    [InlineData("Long.Parse(\"1\")", "Long.Parse")]
    [InlineData("Int64.Parse(\"1\")", "Long.Parse")]
    [InlineData("Boolean.Parse(\"true\")", "Bool.Parse")]
    [InlineData("Single.Parse(\"1\")", "Float.Parse")]
    [InlineData("Guid.NewGuid()", "Guid.NewGuid")]
    public void Type_IsABuiltInOneOrOneOfSystem(string call, string method)
    {
        var bound = Assert.IsType<BoundCallExpression>(BindLastInitializer($"let x = {call}"));

        Assert.Equal(method, bound.Function.DisplayName);
    }

    [Fact]
    public void Variable_HidesATypeOfItsName_ButAFunctionDoesNot()
    {
        // Rule 6.26.3: the name means the variable, whether its type has a member Max, as Int does, or not.
        AssertSingleError("""
            func Main() {
                let Math = 1
                Math.Max(1, 2)
            }
            """, DiagnosticDescriptors.Binder.StaticMemberOfHidingValue, 3, 10);

        AssertSingleError("""
            func Main() {
                let Math = "a"
                Math.Max(1, 2)
            }
            """, DiagnosticDescriptors.Binder.UnknownMemberOfHidingValue, 3, 10);

        AssertNoDiagnostics("""
            func Math() = 1
            func Main() {
                Print(Math.Max(Math(), 2))
            }
            """);
    }

    [Fact]
    public void VoidMethod_HasTypeUnit()
    {
        var program = AssertNoDiagnostics("""
            func Greet() = Console.WriteLine("hi")
            func Main() { Greet() }
            """);

        Assert.Equal(TypeSymbol.Unit, program.Functions[0].Symbol.ReturnType);
    }

    [Fact]
    public void NoOverloadThatFits_NotesEachCandidateWithItsTypeAtTheCall()
    {
        var (_, diagnostics, source) = Analyze("""
            func Main() {
                Math.Round("a", true, 1)
            }
            """);

        Assert.StartsWith(
            """
            prog.silk:2:10: error: No overload of 'Math.Round' accepts these arguments
            prog.silk:2:10: note: Candidate: Math.Round(d: Decimal)
            """, Assert.Single(Formatted(diagnostics, source)), StringComparison.Ordinal);
    }

    [Fact]
    public void AmbiguousCall_NotesTheTiedMethods()
    {
        var (_, diagnostics, source) = Analyze("""
            func Main() {
                Math.Floor(return)
            }
            """);

        Assert.Equal(
            """
            prog.silk:2:10: error: The call to 'Math.Floor' is ambiguous between 2 overloads
            prog.silk:2:10: note: Candidate: Math.Floor(d: Decimal)
            prog.silk:2:10: note: Candidate: Math.Floor(d: Double)
            """, Assert.Single(Formatted(diagnostics, source)));
    }

    [Theory]
    [InlineData("Math.Max(nope, 1)", 14)] // Any overload could be the right one
    [InlineData("Math.Max(if (true) { nope } else { 1 }, 1)", 26)]
    public void ErroneousArgument_CausesNoSecondError(string call, int column)
        => AssertSingleError($$"""
            func Main() {
                {{call}}
            }
            """, DiagnosticDescriptors.Binder.UndefinedIdentifier, 2, column);

    [Fact]
    public void ArgumentsOfAMethodNoProgramCanUse_AreNotBound()
        => AssertSingleError("""
            func Main() {
                Array.ForEach(nope, { Print(it) })
            }
            """, DiagnosticDescriptors.Binder.MemberNeedsUnsupportedFeature, 2, 11);

    [Fact]
    public void TrailingLambda_IsNotYetSupported()
        => AssertSingleError("""
            func Main() {
                Math.Max { 1 }
            }
            """, DiagnosticDescriptors.Binder.UnsupportedConstruct, 2, 14);
}

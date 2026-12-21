using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Binding of calls of .NET methods on values, and of constructors: the receiver and how it is
/// passed, the member a call chooses, and what a name in one refers to.
/// </summary>
public sealed class BinderInstanceCallTests
{
    private static BoundCallExpression BindCall(string call, string before = "")
        => Assert.IsType<BoundCallExpression>(BindLastInitializer($"{before}\nlet result = {call}"));

    [Fact]
    public void Call_HasTheReceiverAndTheMethodItsTypeDeclares()
    {
        var call = BindCall("text.PadLeft(4, '0')", "let text = \"a\"");

        Assert.Equal("text", Assert.IsType<BoundVariableExpression>(call.Receiver).Variable.Name);
        var method = Assert.IsType<MetadataMethod>(call.Function);
        Assert.Equal("String.PadLeft", method.DisplayName);
        Assert.False(method.IsStatic);
        Assert.Equal(2, call.Arguments.Count);
        Assert.Equal(TypeSymbol.String, call.Type);
    }

    [Theory]
    [InlineData("\"a\".Trim()", "Reference")]
    [InlineData("Object().ToString()", "Reference")]
    [InlineData("Environment.GetCommandLineArgs().GetLength(0)", "Reference")]
    [InlineData("5.ToString()", "Address")]
    [InlineData("Guid().ToString()", "Address")]
    [InlineData("5.GetType()", "Boxed")]
    [InlineData("\"a\".GetType()", "Reference")]
    [InlineData("Guid().GetHashCode().GetTypeCode().ToString()", "ConstrainedAddress")] // An enum declares no ToString
    [InlineData("Math.Max(1, 2)", "None")]
    [InlineData("Object()", "None")]
    public void Receiver_IsPassedAsItsTypeAndTheMethodNeed(string call, string expected)
        => Assert.Equal(expected, BindCall(call).ReceiverPassing.ToString());

    [Theory]
    [InlineData("var n = 1", "n.ToString()", false)]
    [InlineData("let n = 1", "n.ToString()", false)] // No method of a primitive type changes it
    [InlineData("var h = HashCode()", "h.ToHashCode()", false)]
    [InlineData("let h = HashCode()", "h.ToHashCode()", true)] // HashCode is not marked readonly
    [InlineData("let g = Guid()", "g.ToString()", false)] // Guid is
    [InlineData("let g = Guid()", "g.ToByteArray()", false)]
    [InlineData("", "5.ToString()", true)]
    [InlineData("", "Guid().ToString()", true)]
    [InlineData("", "5.GetType()", false)]
    [InlineData("", "\"a\".Trim()", false)]
    public void ValueReceiver_NeedsACopy_UnlessTheMethodCanRunOnTheVariable(string before, string call, bool needsCopy)
        => Assert.Equal(needsCopy, BindCall(call, before).NeedsReceiverCopy);

    [Fact]
    public void ReceiverThatIsALoopVariableOrParameter_NeedsACopyOnlyIfItMayChange()
    {
        var program = AssertNoDiagnostics("""
            func F(h: System.HashCode, g: System.Guid) {
                h.ToHashCode()
                g.ToString()
                for i in 0...1 { i.ToString() }
            }
            func Main() { }
            """);

        var statements = program.Functions[0].Body.Statements;
        Assert.True(CallIn(statements[0]).NeedsReceiverCopy);
        Assert.False(CallIn(statements[1]).NeedsReceiverCopy);
        Assert.False(CallIn(Assert.IsType<BoundForRangeStatement>(statements[2]).Body.Statements[0]).NeedsReceiverCopy);

        static BoundCallExpression CallIn(BoundStatement statement)
            => Assert.IsType<BoundCallExpression>(Assert.IsType<BoundExpressionStatement>(statement).Expression);
    }

    [Fact]
    public void Constructor_ReturnsTheTypeItCreates()
    {
        var call = BindCall("System.Text.StringBuilder(\"ab\", 16)");

        var constructor = Assert.IsType<MetadataMethod>(call.Function);
        Assert.True(constructor.IsConstructor);
        Assert.Equal("StringBuilder", constructor.DisplayName);
        Assert.Equal<TypeSymbol>([TypeSymbol.String, TypeSymbol.Int], constructor.ParameterTypes);
        Assert.Equal("StringBuilder", call.Type.Name);
        Assert.Null(call.Receiver);

        Assert.Same(TypeSymbol.String, BindCall("String('a', 3)").Type);
    }

    [Fact]
    public void StructWithoutAParameterlessConstructor_HasOneForItsZeroValue()
    {
        var call = BindCall("Guid()");

        Assert.IsType<ZeroValueConstructor>(call.Function);
        Assert.Equal("Guid", call.Type.Name);
        Assert.IsType<MetadataMethod>(BindCall("Guid(\"\")").Function);
    }

    [Theory]
    [InlineData("System.Int32", "Int")]
    [InlineData("System.String", "String")]
    [InlineData("System.Single", "Float")]
    [InlineData("Boolean", "Bool")]
    public void FullNameOfAPrimitiveType_IsThatType(string written, string type)
    {
        var program = AssertNoDiagnostics($$"""
            func F(value: {{written}}): {{written}} = value
            func Main() { }
            """);

        var function = program.Functions[0].Symbol;
        Assert.Equal(type, Assert.IsType<PrimitiveTypeSymbol>(function.ReturnType).Name);
        Assert.Same(function.ReturnType, function.Parameters[0].Type);
    }

    [Fact]
    public void Void_IsUnit()
    {
        var program = AssertNoDiagnostics("""
            func F(): System.Void { }
            func Main() { }
            """);

        Assert.Same(TypeSymbol.Unit, program.Functions[0].Symbol.ReturnType);
        AssertSingleError("""
            func F(value: System.Void) { }
            func Main() { }
            """, DiagnosticDescriptors.Binder.UnitParameter, 1, 15);
    }

    [Theory]
    [InlineData("System.Environment.SpecialFolder", "SpecialFolder")]
    [InlineData("Environment.SpecialFolder", "SpecialFolder")]
    public void NestedType_IsFoundInTheTypeAroundIt(string written, string type)
    {
        var program = AssertNoDiagnostics($$"""
            func F(value: {{written}}) { }
            func Main() { }
            """);

        Assert.Equal(type, program.Functions[0].Symbol.Parameters[0].Type.Name);
    }

    [Fact]
    public void VariableThatCannotBeCalled_DoesNotHideAType()
    {
        AssertNoDiagnostics("""
            func Main() {
                let Guid = 1
                Guid().ToString()
            }
            """);

        // Neither can be called, so the error is about the one that is found first.
        var error = AssertSingleError("""
            func Main() {
                let Math = 1
                Math()
            }
            """, DiagnosticDescriptors.Binder.NotCallable, 3, 5);
        Assert.Equal("'Math' is a variable of type 'Int' and cannot be called", error.Message);
    }

    [Fact]
    public void FunctionThatDoesNotFit_LeavesTheCallToTheConstructors()
    {
        var program = AssertNoDiagnostics("""
            func Guid(value: Bool) = 1
            func Main() {
                let g = Guid()
                let n = Guid(true)
            }
            """);

        var types = MainOf(program).Body.Statements.Select(static statement => Assert.IsType<BoundVariableDeclaration>(statement).Variable.Type.Name);
        Assert.Equal(["Guid", "Int"], types);
    }

    [Fact]
    public void ErroneousVariableBeforeADot_CausesNoSecondError()
        => AssertSingleError("""
            func Main() {
                let Math = nope
                Math.Max(1, 2).Other()
            }
            """, DiagnosticDescriptors.Binder.UndefinedIdentifier, 2, 16);

    [Fact]
    public void DefaultValue_CannotCallAMethodOfALaterParameter()
        => AssertSingleError("""
            func F(a: Int = b.CompareTo(1), b: Int = 1) = a
            func Main() { }
            """, DiagnosticDescriptors.Binder.DefaultRefersToLaterParameter, 1, 17);

    [Fact]
    public void ArgumentsOfAConstructorNoProgramCanUse_AreNotBound()
        => AssertSingleError("""
            func Main() {
                System.Threading.Thread(nope)
            }
            """, DiagnosticDescriptors.Binder.MemberNeedsUnsupportedFeature, 2, 22);

    [Fact]
    public void TrailingLambda_IsNotYetSupported()
        => AssertSingleError("""
            func Main() {
                "a".Trim { 1 }
            }
            """, DiagnosticDescriptors.Binder.UnsupportedConstruct, 2, 14);

    [Theory]
    [InlineData("Obsolete", "String.Copy(\"a\")", "Warning")]
    [InlineData("ObsoleteAsError", "HashCode().GetHashCode()", "Error")]
    public void ObsoleteMember_IsReportedAtItsName_WithTheSeverityItAsksFor(string descriptor, string call, string severity)
    {
        var (_, diagnostics, _) = Analyze($"func Main() {{ {call} }}");

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(descriptor == "Obsolete" ? DiagnosticDescriptors.Binder.Obsolete : DiagnosticDescriptors.Binder.ObsoleteAsError, diagnostic.Descriptor);
        Assert.Equal(severity, diagnostic.Severity.ToString());
        Assert.Equal("func Main() { ".Length + call.LastIndexOf('.') + 1, diagnostic.Span.Start);
    }
}

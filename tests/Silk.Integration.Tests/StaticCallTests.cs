using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Calls of static .NET methods, of .NET itself and of the C# library <c>Silk.TestLibrary</c>,
/// and why other members cannot be used.
/// </summary>
public sealed class StaticCallTests
{
    /// <summary>
    /// Runs a <c>Main</c> of <paramref name="body"/> that can use the library.
    /// </summary>
    private static Task AssertBodyRunsAsync(string body, string expectedOutput)
        => AssertRunsAsync($"func Main() {{\n{body}\n}}", expectedOutput, WithLibrary);

    /// <summary>
    /// Asserts that <paramref name="statement"/>, on line 2, is exactly one error.
    /// </summary>
    private static void AssertError(string statement, string expected)
        => AssertDiagnostics(WithLibrary, $"func Main() {{\n{statement}\n}}", expected);

    [Fact]
    public Task Call_ChoosesTheOverloadByTheArguments() => AssertBodyRunsAsync("""
        Print(Math.Max(3, 7))
        Print(Math.Max(3L, 7))
        Print(Math.Max(1.5, 2))
        Print(Math.Max(if (true) { 4 } else { 5 }, 2))
        """, "7\n7\n2\n4\n");

    [Fact]
    public Task NamedArguments_UseTheMetadataNames_AndAreEvaluatedAsWritten() => AssertBodyRunsAsync("""
        Print(Math.Max(val2: 1, val1: 2))
        Print(Math.Pow(y: 3, x: 2))
        // The arguments wait in locals of a .NET type.
        Print(DateTime.Compare(t2: DateTime.FromBinary(3L), t1: DateTime.FromBinary(4L)))
        """, "2\n8\n1\n");

    [Fact]
    public Task Result_ThatIsNotUsed_IsDiscarded() => AssertBodyRunsAsync("""
        Library.Count()
        Library.Count()
        Guid.NewGuid()
        Environment.GetCommandLineArgs()
        Print(Library.Count() > 2)
        """, "true\n");

    [Fact]
    public Task VoidMethod_IsAStatementOrAFunctionBody() => AssertRunsAsync("""
        func Inferred() = Console.WriteLine("inferred")
        func Declared(): Unit = Console.WriteLine("declared")
        func Main() {
            Inferred()
            Declared()
            Console.WriteLine()
            if (true) { Console.WriteLine('c') }
        }
        """, "inferred\ndeclared\n\nc\n");

    [Fact]
    public Task DotNetValue_CanBeKeptReturnedAndPassed() => AssertRunsAsync("""
        func Zero() = TimeSpan.FromHours(0)
        func Arguments() = Environment.GetCommandLineArgs()
        func Main() {
            var span = Zero()
            span = TimeSpan.FromMinutes(if (true) { 1L } else { 2L })
            let longer = if (true) { TimeSpan.FromHours(1) } else { span }
            Print(TimeSpan.Compare(longer, span))
            let arguments = Arguments()
            Print(String.IsNullOrEmpty(String.Join(',', arguments, 0, 0)))
        }
        """, "1\ntrue\n");

    [Fact]
    public Task DotNetValue_OfANestedType_CanBePassed() => AssertRunsAsync("""
        func Main() {
            Print(Library.Describe(Library.Inner()))
        }
        """, "inner\n", WithLibrary);

    [Fact]
    public Task InheritedMethod_IsFoundThroughTheDerivedType() => AssertBodyRunsAsync("""
        Print(Circle.Kind())
        Print(Circle.Pick("a"))
        Print(Circle.Pick("a", 2))
        """, "Shape\nCircle a\nShape a 2\n");

    [Fact]
    public Task InterfaceMethod_IsFoundThroughAnInterfaceThatExtendsIt() => AssertBodyRunsAsync("""
        Print(IRoot.Root())
        Print(ILeaf.Root())
        """, "IRoot\nIRoot\n");

    [Fact]
    public void MembersOfObject_AreFoundThroughEveryType()
    {
        // A String does not convert to Object yet (#205), but each call finds the method.
        foreach (var type in (ReadOnlySpan<string>)["Circle", "GenericDerived", "ILeaf"])
        {
            var (diagnostics, _) = CompileWithErrors($"func Main() {{ {type}.ReferenceEquals(1) }}", WithLibrary);
            Assert.Equal("No argument for parameter 'objB' of 'Object.ReferenceEquals'", Assert.Single(diagnostics).Message);
        }
    }

    [Fact]
    public Task UnusableOverloads_AreNotCandidates() => AssertBodyRunsAsync("Print(Library.Mixed(\"x\"))", "string x\n");

    [Theory]
    [InlineData("Library.TakesGenericType(1)", "Library.TakesGenericType", "generic types")]
    [InlineData("Library.IsGeneric(1)", "Library.IsGeneric", "generic methods")]
    [InlineData("Library.TakesDelegate(Main)", "Library.TakesDelegate", "delegates")]
    [InlineData("Library.TakesParams(1, 2)", "Library.TakesParams", "separate arguments for 'params'")]
    [InlineData("Library.TakesParams()", "Library.TakesParams", "separate arguments for 'params'")]
    [InlineData("Library.TakesParamsSpan(1, 2)", "Library.TakesParamsSpan", "'ref struct' types")]
    [InlineData("Library.ReturnsRef()", "Library.ReturnsRef", "'ref' returns")]
    [InlineData("Library.TakesRefStruct(1)", "Library.TakesRefStruct", "'ref struct' types")]
    [InlineData("Library.TakesNullable(1)", "Library.TakesNullable", "Nullable<T>")]
    [InlineData("Library.HasDefault(1)", "Library.HasDefault", "default values for omitted arguments")]
    [InlineData("Library.TakesRef(1)", "Library.TakesRef", "arguments passed by reference")]
    [InlineData("Library.TakesNativeInteger(1)", "Library.TakesNativeInteger", "native-sized integers")]
    [InlineData("Library.Changed()", "Library.Changed", "events")]
    [InlineData("Library.Changed += Main", "Library.Changed", "events", "SILK2001 2:20: The name 'Main' does not exist in the current context")]
    [InlineData("Holder.Describe()", "Holder.Describe", "generic types")]
    [InlineData("GenericBase.Argument()", "GenericBase.Argument", "generic types")]
    public void MemberOfALaterVertical_IsAnErrorNamingTheFeature(string statement, string member, string feature, params string[] alsoExpected)
    {
        var column = member.IndexOf('.', StringComparison.Ordinal) + 2;
        AssertDiagnostics(WithLibrary, $"func Main() {{\n{statement}\n}}",
            [$"SILK2068 2:{column}: '{member}' needs {feature}, which is not yet supported by the compiler", .. alsoExpected]);
    }

    [Theory]
    [InlineData("Library.TakesPointer(1)", "Library.TakesPointer", "it uses a pointer")]
    [InlineData("Library.TakesFunctionPointer(1)", "Library.TakesFunctionPointer", "it uses a function pointer")]
    [InlineData("Library.TakesArgList(1)", "Library.TakesArgList", "it uses '__arglist'")]
    [InlineData("Library.TakesMatrix(1)", "Library.TakesMatrix", "it uses an array with more than one dimension")]
    [InlineData("IMaker.Make()", "IMaker.Make", "it can only be called through a type parameter")]
    public void MemberSilkCannotUse_IsAnErrorWithTheReason(string statement, string member, string reason)
        => AssertError(statement, $"SILK2069 2:{member.IndexOf('.', StringComparison.Ordinal) + 2}: '{member}' cannot be used from Silk because {reason}");

    [Fact]
    public void UnusableOverload_ThatFitsBest_ExplainsTheCall()
    {
        // Two strings fill only the params overload, which is not a candidate.
        AssertError("Library.Mixed(\"a\", \"b\")",
            "SILK2068 2:9: 'Library.Mixed' needs separate arguments for 'params', which is not yet supported by the compiler");

        // Nothing takes a Bool, so the error is about the one candidate.
        AssertError("Library.Mixed(true)",
            "SILK2007 2:15: Argument for parameter 'value' of 'Library.Mixed': cannot convert type 'Bool' to 'String'");
    }

    [Fact]
    public void WholeArray_IsNotTheArgumentOfParams() => AssertError(
        "String.Concat(Environment.GetCommandLineArgs())",
        "SILK2068 2:8: 'String.Concat' needs separate arguments for 'params', which is not yet supported by the compiler");

    [Theory]
    [InlineData("Shape.Name()", "SILK2067 2:7: 'Shape.Name' is not static; use it through a value of type 'Shape'")]
    [InlineData("Shape.Secret()", "SILK2066 2:7: 'Secret' is protected and cannot be used here")]
    [InlineData("Print(Shape.Secret)", "SILK2066 2:13: 'Secret' is protected and cannot be used here")]
    [InlineData("Print(Shape.Sides)", "SILK2066 2:13: 'Sides' is protected and cannot be used here")]
    [InlineData("Shape.Hidden()", "SILK2066 2:7: 'Hidden' is protected and cannot be used here")]
    [InlineData("Shape.HiddenPart()", "SILK2066 2:7: 'HiddenPart' is protected and cannot be used here")]
    [InlineData("Print(Shape.Twice)", "SILK2064 2:7: 'Shape.Twice' is a type and cannot be used as a value")]
    [InlineData("Shape.Several()", "SILK2068 2:7: 'Shape.Several' needs generic types, which is not yet supported by the compiler")]
    [InlineData("Shape.Overloaded()", "SILK2066 2:7: 'Overloaded' is protected and cannot be used here")]
    [InlineData("Shape.Part()", "SILK2068 2:7: 'Shape.Part' needs generic types, which is not yet supported by the compiler")]
    [InlineData("Shape.Part.Of()", "SILK2068 2:7: 'Shape.Part' needs generic types, which is not yet supported by the compiler")]
    [InlineData("GenericDerived.Argument()", "SILK2068 2:16: 'GenericBase.Argument' needs generic types, which is not yet supported by the compiler")]
    [InlineData("GenericDerived.Nope()", "SILK2065 2:16: The type 'GenericDerived' has no member named 'Nope'")]
    [InlineData("Circle.Radius()", "SILK2065 2:8: The type 'Circle' has no member named 'Radius'")]
    [InlineData("Print(Circle.Radius)", "SILK2065 2:14: The type 'Circle' has no member named 'Radius'")]
    [InlineData("Circle.Radius = 1", "SILK2065 2:8: The type 'Circle' has no member named 'Radius'")]
    [InlineData("Unit.Parse()", "SILK2065 2:6: The type 'Unit' has no member named 'Parse'")]
    public void MemberThatCannotBeCalled_IsAnError(string statement, string expected) => AssertError(statement, expected);

    [Theory]
    [InlineData("let x = Math", "SILK2064 2:9: 'Math' is a type and cannot be used as a value")]
    [InlineData("Print(Math)", "SILK2064 2:7: 'Math' is a type and cannot be used as a value")]
    [InlineData("Print(Int)", "SILK2064 2:7: 'Int' is a type and cannot be used as a value")]
    [InlineData("Print(Lazy)", "SILK2064 2:7: 'Lazy' is a type and cannot be used as a value")]
    [InlineData("Math = 1", "SILK2064 2:1: 'Math' is a type and cannot be used as a value")]
    [InlineData("(Math).Max(1, 2)", "SILK2064 2:2: 'Math' is a type and cannot be used as a value")]
    [InlineData("Math?.Max(1, 2)", "SILK2064 2:1: 'Math' is a type and cannot be used as a value")]
    public void TypeAsAValue_IsAnError(string statement, string expected) => AssertError(statement, expected);

    [Theory]
    [InlineData("Nope.Call()")]
    [InlineData("(Nope.Call)()")]
    [InlineData("Nope.Call().Other()")]
    [InlineData("Print(Nope.Value)")]
    [InlineData("Nope.Value = 1")]
    [InlineData("Nope.Value++")]
    public void UnknownFirstName_IsReportedOnce(string statement)
    {
        var column = statement.IndexOf("Nope", StringComparison.Ordinal) + 1;
        AssertError(statement, $"SILK2001 2:{column}: The name 'Nope' does not exist in the current context");
    }

    [Theory]
    [InlineData("let sum = TimeSpan.FromHours(1) + TimeSpan.FromHours(2)", 33)]
    [InlineData("Print(TimeSpan.FromHours(1) == TimeSpan.FromHours(2))", 29)]
    [InlineData("Print(-TimeSpan.FromHours(1))", 7)]
    [InlineData("when (TimeSpan.FromHours(1)) { TimeSpan.FromHours(2) -> Print(1) }", 32)]
    public void OperatorOfADotNetType_IsNotYetSupported(string statement, int column)
        => AssertError(statement, $"SILK2015 2:{column}: An operator of a .NET type is not yet supported by the compiler");

    [Theory]
    [InlineData("+= TimeSpan.FromHours(1)")]
    [InlineData("++")]
    public void AssigningOperatorOfADotNetType_IsNotYetSupported(string operation) => AssertDiagnostics($$"""
        func Main() {
            var span = TimeSpan.FromHours(1)
            span {{operation}}
        }
        """, "SILK2015 3:10: An operator of a .NET type is not yet supported by the compiler");

    [Theory]
    [InlineData("Print(Guid.NewGuid())", 7)]
    [InlineData("Print(\"${Guid.NewGuid()}\")", 10)]
    [InlineData("Print(\"id \" + Guid.NewGuid())", 15)]
    [InlineData("Print(Environment.GetCommandLineArgs())", 7)]
    public void TextOfADotNetValue_IsNotYetSupported(string statement, int column)
        => AssertError(statement, $"SILK2015 2:{column}: Converting a .NET value to text is not yet supported by the compiler");

    [Theory]
    [InlineData("Print(Int.self)", 7, "self")]
    [InlineData("Math.self()", 1, "self")]
    [InlineData("Guid.init()", 1, "init")]
    public void TypeSelfAndInit_AreNotYetSupported(string statement, int column, string keyword)
        => AssertError(statement, $"SILK2015 2:{column}: 'Type.{keyword}' is not yet supported by the compiler");

    [Fact]
    public void VoidCall_AsAValue_HasNoValue()
    {
        AssertError("let x = Console.WriteLine(1)", "SILK2016 2:9: An expression of type 'Unit' does not produce a value");
        AssertError("Print(Console.WriteLine(1))", "SILK2016 2:7: An expression of type 'Unit' does not produce a value");
    }
}

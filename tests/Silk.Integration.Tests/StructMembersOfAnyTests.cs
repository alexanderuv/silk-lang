using Silk.Compiler;
using Silk.Testing;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// The members of <c>Any</c> used through a struct: the static ones, those of the instance and the
/// protected ones (rules 4.5.7, 4.17.6, 4.17.7 and 5.5.11). A struct that the program declares has the
/// same ones as a struct of another assembly.
/// </summary>
public sealed class StructMembersOfAnyTests : IDisposable
{
    // `Hider` declares methods with the parameters of the static ones of `Any`.
    private const string Structs = """
        public struct P(let X: Int)
        public struct Hider {
            func Equals(a: Any, b: Any): Bool = true
            func ReferenceEquals(objA: Any, other: Any): Bool = true
        }
        public struct Overloads {
            func Equals(a: Int, b: Int): String = "own"
            func ReferenceEquals(a: Int): String = "own"
        }
        public struct Named(let ReferenceEquals: Int)
        """;

    private readonly SilkLibrary _library = new("Shapes", $"namespace Shapes\n{Structs}\nfunc Main() {{ }}");

    public void Dispose() => _library.Dispose();

    private static string InMain(string firstLine, string statements) => $"{firstLine}\nfunc Main() {{\n{statements}\n}}";

    // The structs are declared after the code, so that both programs have it at the same position.
    private (string Source, CompilationOptions Options)[] BothPrograms(string statements) =>
    [
        ($"{InMain("", statements)}\n{Structs}", CompilationOptions.Default),
        (InMain("import Shapes", statements), _library.Options),
    ];

    private Task AssertBothRunAsync(string statements, string expected)
        => Task.WhenAll(BothPrograms(statements).Select(program => AssertRunsAsync(program.Source, expected, program.Options)));

    private void AssertBothFail(string statement, params string[] expected)
    {
        foreach (var (source, options) in BothPrograms(statement))
            AssertDiagnostics(options, source, expected);
    }

    [Fact]
    public Task StaticMember_IsUsedThroughTheStruct() => AssertBothRunAsync("""
        Print("${P.ReferenceEquals(1, 1)} ${P.Equals(1, 1)} ${P.Equals(1, 2)}")
        Print("${Guid.ReferenceEquals(1, 1)} ${Guid.Equals(1, 1)} ${Guid.Equals(1, 2)}")
        let text: Any = "a"
        Print("${P.ReferenceEquals(objB: text, objA: text)} ${P.Equals(P(1), P(1))} ${P.Equals(P(1), P(2))}")
        """, "false true false\nfalse true false\ntrue true false\n");

    [Theory]
    [InlineData("P(1).ReferenceEquals(1, 1)", "SILK2072 3:6: 'P.ReferenceEquals' is static; use it through the type 'P'")]
    [InlineData("let f = P(1).ReferenceEquals", "SILK2072 3:14: 'P.ReferenceEquals' is static; use it through the type 'P'")]
    [InlineData("let f = P.ReferenceEquals", "SILK2084 3:11: 'Any.ReferenceEquals' is a method and must be called")]
    [InlineData("P(1).MemberwiseClone()", "SILK2066 3:6: 'MemberwiseClone' is protected and cannot be used here")]
    [InlineData("P(1).Finalize()", "SILK2066 3:6: 'Finalize' is protected and cannot be used here")]
    [InlineData("P.MemberwiseClone()", "SILK2066 3:3: 'MemberwiseClone' is protected and cannot be used here")]
    [InlineData("let f = P(1).Finalize", "SILK2066 3:14: 'Finalize' is protected and cannot be used here")]
    [InlineData("P.GetHashCode()", "SILK2067 3:3: 'P.GetHashCode' is not static; use it through a value of type 'P'")]
    [InlineData("P.GetType()", "SILK2067 3:3: 'P.GetType' is not static; use it through a value of type 'P'")]
    [InlineData("P.ToString()", "SILK2067 3:3: 'P.ToString' is not static; use it through a value of type 'P'")]
    [InlineData("P.Equals(1)", "SILK2050 3:11: No argument for parameter 'objB' of 'Any.Equals'")]
    [InlineData("P(1).Equals(1, 1)", "SILK2055 3:6: No overload of 'P.Equals' accepts these arguments")]
    [InlineData("P.Finalise()", "SILK2065 3:3: The type 'P' has no member named 'Finalise'")]
    public void OtherUse_IsAnError(string statement, string expected) => AssertBothFail(statement, expected);

    [Theory]
    [InlineData("Hider.Equals(1, 1)", "SILK2067 3:7: 'Hider.Equals' is not static; use it through a value of type 'Hider'")]
    [InlineData("Hider.ReferenceEquals(1, 1)", "SILK2067 3:7: 'Hider.ReferenceEquals' is not static; use it through a value of type 'Hider'")]
    [InlineData("Hider.Equals(1, true ? 1 : 2)", "SILK2067 3:7: 'Hider.Equals' is not static; use it through a value of type 'Hider'")]
    public void MethodOfTheStruct_WithTheSameParameters_HidesTheStaticOne(string statement, string expected) => AssertBothFail(statement, expected);

    [Fact]
    public Task InTheStruct_StaticMember_IsCalledByItsNameAlone() => AssertRunsAsync("""
        struct P(let X: Int, let Same: Bool = ReferenceEquals(1, 1)) {
            func ByName(): String = "${ReferenceEquals(self, self)} ${Equals(self, self)} ${Equals(self, P(2))} ${Equals(self)}"
            func ThroughTheType(): String = "${P.ReferenceEquals(self, self)} ${P.Equals(self, self)}"
        }
        struct Overloads {
            func Equals(a: Any, b: Any): String = "own"
            func ReferenceEquals(a: Int, b: Int): String = "own"
            func ByName(): String = "${Equals(1, 1)} ${ReferenceEquals(1, 1)} ${ReferenceEquals("a", 1)}"
        }
        struct Named(let ReferenceEquals: Int) {
            func ByName(): String = "$ReferenceEquals ${ReferenceEquals(1, 1)}"
        }
        func ReferenceEquals(a: P, b: P): String = "function"
        func Main() {
            Print("${P(1).ByName()} ${P(1).ThroughTheType()} ${P(1).Same}")
            Print("${Overloads().ByName()} ${Named(5).ByName()} ${ReferenceEquals(P(1), P(1))}")
        }
        """, "false true false true false true false\nown own false 5 false function\n");

    [Fact]
    public Task MemberOfTheStruct_ThatDoesNotFit_LeavesTheStaticOne() => AssertBothRunAsync("""
        Print("${Hider.ReferenceEquals(objA: 1, objB: 1)} ${Hider().ReferenceEquals(1, 1)} ${Hider().Equals(1, 2)}")
        Print("${Overloads.Equals(1, 1)} ${Overloads().Equals(1, 1)} ${Overloads.ReferenceEquals(1, 1)} ${Overloads().ReferenceEquals(1)}")
        Print("${Named.ReferenceEquals(1, 1)} ${Named(5).ReferenceEquals}")
        """, "false true true\ntrue own false own\nfalse 5\n");
}

using static Silk.Integration.Tests.LibraryDefaultTests;
using static Silk.Integration.Tests.LibraryInterfaceTests;

namespace Silk.Integration.Tests;

/// <summary>
/// The interfaces of a type in another Silk assembly have the order of the source, as in one program. The order says which
/// members an error names first, and which declaration a use takes when several fit.
/// </summary>
public sealed class LibraryInterfaceOrderTests
{
    /// <summary>
    /// The interfaces of the library are declared in the opposite order of the one in which its types list them.
    /// </summary>
    private const string Interfaces = """
        public interface Z { func F(): String }
        public interface C : Z
        public interface B { func F(): String }
        public interface A { func F(): String }
        """;

    /// <summary>
    /// The members that a class leaves out are named in the order of the headers.
    /// </summary>
    [Theory]
    [InlineData("public interface J : A, B", "class D : J", "'A.F(): String' and 'B.F(): String'")]
    [InlineData("public interface J : B, A", "class D : J", "'B.F(): String' and 'A.F(): String'")]
    [InlineData("public interface J : A, C, B", "class D : J", "'A.F(): String', 'Z.F(): String' and 'B.F(): String'")]
    [InlineData("public interface J : A, Z, C, B", "class D : J", "'A.F(): String', 'Z.F(): String' and 'B.F(): String'")]
    [InlineData("public interface J : B, A; public interface K : A, J", "class D : K", "'A.F(): String' and 'B.F(): String'")]
    public void MissingMembers_AreNamedInTheOrderOfTheSource(string types, string program, string missing)
        => AssertDiagnosticsAsInOneProgram($"{Interfaces}\n{types}", program, $"SILK2198 1:7: 'D' does not implement {missing}");

    /// <summary>
    /// The other errors that name interfaces take them in the same order.
    /// </summary>
    [Theory]
    [InlineData(
        "public interface G { func F(x: Int = 1) }; public interface H { func F(x: Int = 2) }; public interface J : H, G",
        "class D : J { override func F(x: Int) { } }",
        "SILK2268 1:29: 'F' takes default values from both 'H.F' and 'G.F'; only one of them may declare defaults")]
    [InlineData(
        "public interface J : A, B",
        "class D : J { func F() = \"\" }",
        "SILK2122 1:20: 'F' must be marked 'override' because it overrides 'A.F'")]
    public void OtherErrors_NameTheFirstInTheSource(string types, string program, string error)
        => AssertDiagnosticsAsInOneProgram($"{Interfaces}\n{types}", program, error);

    /// <summary>
    /// Of several declarations with the same type, a use takes the first one in the source. An object that implements each
    /// differently shows which one it is.
    /// </summary>
    [Theory]
    [InlineData("public interface J : A, B", "A")]
    [InlineData("public interface J : B, A", "B")]
    [InlineData("public interface J : C, B, A", "Z")]
    [InlineData("public interface I : B; public interface J : B, I, A", "B")]
    [InlineData("public interface I : B, A; public interface J : A, I", "A")]
    public Task Use_TakesTheFirstDeclarationInTheSource(string types, string expected) => AssertRunsWithLibraryAsync(
        $"{Interfaces}\n{types}",
        """
        class D : J, A, B, C {
            override func A.F() = "A"
            override func B.F() = "B"
            override func Z.F() = "Z"
        }
        func Use(j: J) = j.F()
        func Main() { Print(Use(D())) }
        """,
        $"{expected}\n");
}

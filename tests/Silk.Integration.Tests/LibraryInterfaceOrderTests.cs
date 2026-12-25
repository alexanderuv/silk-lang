using Silk.Testing;
using static Silk.Integration.Tests.LibraryDefaultTests;
using static Silk.Integration.Tests.LibraryInterfaceTests;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// The interfaces of a type in another Silk assembly have the order of the source, as in one program. The order says which
/// members an error names first, and which declaration a use takes when several fit (rule 4.17.6).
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
    [InlineData("public abstract class J : A, C, B", "class D : J()", "'A.F(): String', 'Z.F(): String' and 'B.F(): String'")]
    [InlineData("public abstract class J : B, A; public abstract class K : J(), A", "class D : K()", "'A.F(): String' and 'B.F(): String'")]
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
        "SILK2223 1:20: 'F' must be marked 'override' because it implements 'A.F'")]
    public void OtherErrors_NameTheFirstInTheSource(string types, string program, string error)
        => AssertDiagnosticsAsInOneProgram($"{Interfaces}\n{types}", program, error);

    /// <summary>
    /// Of several declarations with the same type, a use takes the first one in the source. An object that implements each
    /// differently shows which one it is.
    /// </summary>
    [Theory]
    [InlineData("public interface J : A, B", "J", "A")]
    [InlineData("public interface J : B, A", "J", "B")]
    [InlineData("public interface J : C, B, A", "J", "Z")]
    [InlineData("public interface I : B; public interface J : B, I, A", "J", "B")]
    [InlineData("public interface I : B, A; public interface J : A, I", "J", "A")]
    [InlineData("public abstract class J : A, B", "J()", "A")]
    [InlineData("public abstract class J : B, C, A", "J()", "B")]
    [InlineData("public abstract class I : A, B; public abstract class J : I()", "J()", "A")]
    [InlineData("public abstract class I : A, B; public abstract class J : I(), B", "J()", "B")]
    public Task Use_TakesTheFirstDeclarationInTheSource(string types, string listed, string expected) => AssertRunsWithLibraryAsync(
        $"{Interfaces}\n{types}",
        $$"""
        class D : {{listed}}, A, B, C {
            override func A.F() = "A"
            override func B.F() = "B"
            override func Z.F() = "Z"
        }
        func Use(j: J) = j.F()
        func Main() { Print(Use(D())) }
        """,
        $"{expected}\n");

    /// <summary>
    /// A class that implements a member of an interface again, which only a base class lists, has that one in its metadata, too.
    /// The interfaces still have the order of the base class, unless the class lists some again.
    /// </summary>
    [Theory]
    [InlineData("Base()", "A")]
    [InlineData("Base(), A", "A")]
    [InlineData("Base(), B", "B")]
    public Task InterfaceImplementedAgain_KeepsItsPlace(string listed, string expected) => AssertRunsWithLibraryAsync(
        $$"""
        public interface B { func F(): String; func G(): String }
        public interface A { func F(): String }
        public abstract class Base : A, B { override func G() = "G" }
        public abstract class Sub : {{listed}} { override func G() = "g" }
        """,
        """
        class D : Sub(), A, B { override func A.F() = "A"; override func B.F() = "B" }
        func Use(sub: Sub) = sub.F() + sub.G()
        func Main() { Print(Use(D())) }
        """,
        $"{expected}g\n");

    /// <summary>
    /// A class in another language between two of Silk leaves out the members in the order of the class that it extends. A class
    /// that implements some of them again does not change that.
    /// </summary>
    [Fact]
    public void ClassOfAnotherLanguageBetween_KeepsTheOrder()
    {
        using var library = new SilkLibrary("Lib", $$"""
            {{Interfaces}}
            public interface G : B { func Tag(): String }
            public abstract class First : A, C, G
            func Main() { }
            """);
        using var between = SilkLibrary.OfAnotherLanguage("Between", "public abstract class Between : First(); func Main() { }", library.Options);
        AssertDiagnostics(between.Options, "class D : Between(); func Main() { }",
            "SILK2198 1:7: 'D' does not implement 'A.F(): String', 'Z.F(): String', 'G.Tag(): String' and 'B.F(): String'");

        const string Sub = "public abstract class Sub : Between() { override func Tag() = \"t\" }";
        const string Missing = "SILK2198 1:7: 'D' does not implement 'A.F(): String', 'Z.F(): String' and 'B.F(): String'";
        AssertDiagnostics(between.Options, $"class D : Sub(); func Main() {{ }}\n{Sub}", Missing);
        using var last = new SilkLibrary("Last", $"{Sub}\nfunc Main() {{ }}", between.Options);
        AssertDiagnostics(last.Options, "class D : Sub(); func Main() { }", Missing);
    }

    /// <summary>
    /// A use through a class below one of another language takes the first declaration in the source, too, also where that class
    /// implements only members of a later interface.
    /// </summary>
    [Theory]
    [InlineData("Between() { override func Tag() = \"t\" }", "1 1 t")]
    [InlineData("Between(), Two { override func Tag() = \"t\" }", "2 2 t")]
    [InlineData("Between(), One { override func Tag() = \"t\" }", "1 1 t")]
    public async Task UseBelowClassOfAnotherLanguage_TakesTheFirstDeclarationInTheSource(string listed, string expected)
    {
        using var library = new SilkLibrary("Lib", """
            public interface Two { func F(): String; let P: String; func Tag(): String }
            public interface One { func F(): String; let P: String }
            public abstract class First : One, Two
            func Main() { }
            """);
        using var between = SilkLibrary.OfAnotherLanguage("Between", "public abstract class Between : First(); func Main() { }", library.Options);
        var sub = $"public abstract class Sub : {listed}";
        const string Program = """
            class D : Sub(), One, Two {
                override func One.F() = "1"
                override let One.P: String = "1"
                override func Two.F() = "2"
                override let Two.P: String = "2"
            }
            func Use(sub: Sub) = "${sub.F()} ${sub.P} ${sub.Tag()}"
            func Main() { Print(Use(D())) }
            """;
        await AssertRunsAsync($"{sub}\n{Program}", $"{expected}\n", between.Options);
        using var last = new SilkLibrary("Last", $"{sub}\nfunc Main() {{ }}", between.Options);
        await AssertRunsAsync(Program, $"{expected}\n", last.Options);
    }
}

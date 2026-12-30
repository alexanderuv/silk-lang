using Silk.Compiler.Binding;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Testing;

namespace Silk.Compiler.Tests.Binding;

public sealed class MemberFitTests
{
    /// <summary>
    /// The reasons do not depend on whether the program or a Silk library declares the two members.
    /// </summary>
    [Theory]
    // The same type, and a more specific one.
    [InlineData("let P: String = \"\"", "let P: String", "None")]
    [InlineData("var P: String = \"\"", "let P: String", "None")]
    [InlineData("var P: String = \"\"", "var P: String", "None")]
    [InlineData("let P: String = \"\"", "let P: Any", "None")]
    [InlineData("let P: String = \"\"", "let P: String?", "None")]
    [InlineData("let P: String = \"\"", "let P: Any?", "None")]
    [InlineData("func P(): String = \"\"", "func P(): Any?", "None")]
    // Another one. A value type would have to be boxed.
    [InlineData("let P: Any = \"\"", "let P: String", "Type")]
    [InlineData("let P: Int = 1", "let P: Any", "Type")]
    [InlineData("var P: Int = 1", "var P: String", "Type")]
    [InlineData("func P() { }", "func P(): String", "Type")]
    // Null where there is none.
    [InlineData("let P: String? = null", "let P: String", "Null")]
    [InlineData("let P: String? = null", "let P: Any", "Null")]
    [InlineData("let P: Any? = null", "let P: String", "Type, Null")]
    [InlineData("var P: String? = null", "var P: String", "Null")]
    [InlineData("func P(): String? = null", "func P(): String", "Null")]
    [InlineData("let P: Int? = null", "let P: Int", "Null")]
    [InlineData("let P: Int = 1", "let P: Int?", "Null")]
    // A property with a setter has the same type.
    [InlineData("var P: String = \"\"", "let P: Any", "SetterType")]
    [InlineData("var P: String = \"\"", "var P: Any", "SetterType")]
    [InlineData("var P: String = \"\"", "let P: String?", "SetterNull")]
    [InlineData("var P: String = \"\"", "var P: String?", "SetterNull")]
    [InlineData("var P: String = \"\"", "let P: Any?", "SetterType")]
    // The setter that the other has.
    [InlineData("let P: String = \"\"", "var P: String", "Setter")]
    [InlineData("let P: String = \"\"", "var P: Any", "SetterType, Setter")]
    [InlineData("var P: String = \"\"\n    protected set\n", "var P: String", "Visibility")]
    [InlineData("var P: String = \"\"\n    protected set\n", "let P: String", "None")]
    public void Reasons_AreTheSameForProgramsAndLibraries(string member, string other, string expected)
    {
        var @class = $"public open class A {{ {member} }}";
        var @interface = $"public interface I {{ {other} }}";
        const string Main = "\nfunc Main() { }";
        using var ofClass = new SilkLibrary("Class", @class + Main);
        using var ofInterface = new SilkLibrary("Interface", @interface + Main);
        var program = BinderTestHelper.Bind($"{@class}\n{@interface}{Main}").Program;

        MemberSymbol[] members = [MemberOf(TypeIn(program, "A")), MemberOf(TypeIn(ofClass, "A"))];
        MemberSymbol[] others = [MemberOf(TypeIn(program, "I")), MemberOf(TypeIn(ofInterface, "I"))];
        Assert.All(members, found => Assert.All(others, implemented => Assert.Equal(expected, Find(found, implemented).ToString())));
    }

    /// <summary>
    /// What another language does not check is no reason: a setter that takes no null can belong to a property that
    /// implements a nullable one without a setter.
    /// </summary>
    [Theory]
    [InlineData("var P: String = \"\"", "let P: String?", "None")]
    [InlineData("var P: String = \"\"", "var P: String?", "SetterNull")]
    [InlineData("var P: String = \"\"", "let P: Any", "SetterType")]
    [InlineData("let P: String? = null", "let P: String", "Null")]
    public void Reasons_ForAClassOfAnotherLanguage(string member, string other, string expected)
    {
        const string Main = "\nfunc Main() { }";
        using var ofClass = SilkLibrary.OfAnotherLanguage("Class", $"public open class A {{ {member} }}{Main}");
        var program = BinderTestHelper.Bind($"public interface I {{ {other} }}{Main}").Program;

        Assert.Equal(expected, Find(MemberOf(TypeIn(ofClass, "A")), MemberOf(TypeIn(program, "I"))).ToString());
    }

    /// <summary>A type that is not known is no reason to report anything, but the accessors can be one.</summary>
    [Theory]
    [InlineData("let P: String", "Unknown")]
    [InlineData("let P: String?", "Unknown")]
    [InlineData("var P: String", "Setter, Unknown")]
    public void TypeWithAnError_IsUnknown(string other, string expected)
    {
        var program = BinderTestHelper.Bind($"class A {{ let P: String = \"\" }}\ninterface I {{ {other} }}\nfunc Main() {{ }}").Program;
        var (member, implemented) = (MemberOf(TypeIn(program, "A")), MemberOf(TypeIn(program, "I")));

        Assert.Equal(expected, MemberFit.Find(member, TypeSymbol.Error, implemented, MemberQuestions.TypeOf(implemented), IsSubtype).ToString());
    }

    /// <summary>So is a type that Silk does not have, whichever of the two members has it.</summary>
    [Fact]
    public void TypeThatSilkDoesNotHave_IsUnknown()
    {
        var library = TestReferences.LoadCore(TestReferences.WithLibrary).References.FindType("System", "UnusableText") ?? throw new InvalidOperationException("The library has no 'UnusableText'.");
        var lines = library.Properties.Single(static property => property.Name == "Lines");
        var name = library.Properties.Single(static property => property.Name == "Name");

        Assert.Equal(SignatureType.Unrepresentable, lines.Type);
        Assert.True(Find(lines, name).HasFlag(Misfits.Unknown));
        Assert.True(Find(name, lines).HasFlag(Misfits.Unknown));
    }

    private static Misfits Find(MemberSymbol member, MemberSymbol other)
        => MemberFit.Find(member, MemberQuestions.TypeOf(member), other, MemberQuestions.TypeOf(other), IsSubtype);

    /// <summary>All that the tests need to know about types.</summary>
    private static bool IsSubtype(TypeSymbol type, TypeSymbol supertype) => type == TypeSymbol.String && supertype.NonNullable == TypeSymbol.Any;

    private static NamedTypeSymbol TypeIn(BoundProgram program, string name) => program.Types.Single(type => type.Symbol.Name == name).Symbol;

    private static NamedTypeSymbol TypeIn(SilkLibrary library, string name)
        => TestReferences.LoadCore(library.Options).References.FindType("", name) ?? throw new InvalidOperationException($"The library has no '{name}'.");

    private static MemberSymbol MemberOf(NamedTypeSymbol type) => type switch
    {
        DeclaredTypeSymbol declared => (MemberSymbol?)declared.FindProperty("P") ?? declared.Methods.Single(static method => method.Name == "P"),
        MetadataTypeSymbol dotNet => (MemberSymbol?)dotNet.Properties.SingleOrDefault(static property => property.Name == "P") ?? dotNet.Methods.Single(static method => method.Name == "P"),
        _ => throw new InvalidOperationException($"'{type.Name}' has no members."),
    };
}

using Silk.Compiler.Symbols;
using Silk.Testing;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Matching the interface members that an abstract class leaves out with the abstract members that it has for them in .NET
/// (rule 4.10, runtime semantics 10.13).
/// </summary>
public sealed class BinderLeftOutMemberTests
{
    private const string Interfaces = """
        public interface I { func F(): Any }
        public interface K { func F(): String }
        public interface Q { func F(): Any }
        public interface D : I { override func F(): Any = 1 }

        """;

    [Theory]
    [InlineData("public abstract class C : I", "F(): Any")]
    [InlineData("public abstract class C : I, K", "F(): String")]
    [InlineData("public abstract class B : I; public abstract class C : B()", "")]
    [InlineData("public abstract class B : I; public abstract class C : B(), Q", "")]
    [InlineData("public abstract class B : I; public abstract class C : B(), K", "F(): String")]
    [InlineData("public abstract class C : D", "")]
    [InlineData("public abstract class C : I { override func F(): Any = 1 }", "")]
    [InlineData("public abstract class B : I { override func I.F(): Any = 1 }; public abstract class C : B(), Q", "F(): Any")]
    [InlineData("abstract class C : I", "")]
    public void AbstractClass_HasOneMemberForThoseThatNoBaseClassHas(string classes, string expected)
        => Assert.Equal(expected, string.Join(' ', ClassC(classes).LeftOutMembers.Cast<FunctionSymbol>().Select(static method => $"{method.Name}(): {method.ReturnType.Name}")));

    [Theory]
    [InlineData("class C : B() { override func F(): Any = 1 }", "B.F", "")]
    [InlineData("class C : B() { override func F(): String = \"\" }", "B.F", "")]
    [InlineData("class C : B(), I { override func I.F(): Any = 1 }", "", "B.F")]
    [InlineData("class C : B(), D", "", "B.F")]
    [InlineData("open class M : B() { override func F(): Any = 1 }; class C : M() { override func F(): Any = 2 }", "", "")]
    public void Subclass_OverridesTheMemberOrHasABridge(string classes, string overridden, string bridged)
    {
        var type = ClassC($"public abstract class B : I; {classes}");

        Assert.Equal(overridden, string.Join(' ', type.Methods.Select(static method => method.OverriddenLeftOut).OfType<FunctionSymbol>().Select(NameOf)));
        Assert.Equal(bridged, string.Join(' ', type.LeftOutBridges.Select(static bridge => NameOf(bridge.Member))));

        static string NameOf(FunctionSymbol method) => $"{method.ContainingType!.Name}.{method.Name}";
    }

    /// <summary>
    /// The interface whose member a library's class leaves out is one of the program's class, and the errors are those of one
    /// program.
    /// </summary>
    [Theory]
    [InlineData("class C : B()", "SILK2198 'C' does not implement 'I.F(): Any'")]
    [InlineData("class C : B() { func F(): Any = 1 }", "SILK2223 'F' must be marked 'override' because it implements 'I.F'")]
    [InlineData("class C : B() { override func F(): Any = 1 }", "")]
    public void ClassOfALibrary_GivesItsInterfaceToTheSubclass(string type, string expected)
    {
        using var library = new SilkLibrary("Lib", $"{Interfaces}public abstract class B : I\nfunc Main() {{ }}");
        var (program, _) = Bind($"{type}\nfunc Main() {{ }}", TestReferences.LoadCore(library.Options));

        Assert.Equal(expected, string.Join('\n', program.Diagnostics.Select(static diagnostic => $"{diagnostic.Descriptor.Id} {diagnostic.Message}")));
        Assert.Equal(["I"], Assert.Single(program.Classes).AllInterfaces.Select(static inherited => inherited.Name));
    }

    private static ClassSymbol ClassC(string classes)
        => Assert.Single(AssertNoDiagnostics($"{Interfaces}{classes}\nfunc Main() {{ }}").Classes, static type => type.Name == "C");
}

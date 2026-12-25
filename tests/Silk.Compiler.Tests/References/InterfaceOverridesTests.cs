using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Testing;

namespace Silk.Compiler.Tests.References;

/// <summary>
/// Reading the overrides and explicit implementations in the interfaces, classes and structs of a Silk assembly (runtime semantics 10.13).
/// </summary>
public sealed class InterfaceOverridesTests : IDisposable
{
    private readonly SilkLibrary _library = new("Lib", """
        public interface Low : High, Other {
            override func F(n: Int): String = "low"
            override func Quiet(): String
            override var P: Int
                get() = 2
                set(v) { }
            override func Other.G(): String = "explicit"
            override var Other.Q: Int
                get() = 3
                set(v) { }
            func Own() = 1
        }
        public interface High : Top { override func F(count: Int): Any = "high" }
        public interface Top { func F(n: Int = 5): Any = "top"; func F(s: String) { }; func Quiet(): Any = 1; let P: Int }
        public interface Other { func G(): Any; var Q: Int }
        internal interface Secret { func Hush() = 1 }
        public open class Base : High, Secret { override func Top.F(s: String) { }; override func Quiet() = "base"; override let P: Int = 1 }
        public abstract class Sub : Base(), Other { override func Other.G() = "sub"; override var Q: Int = 1 }
        public open class OnDotNet : System.IO.MemoryStream(), Top { override func Quiet(): Any = 1; override let P: Int = 1 }
        func Main() { }
        """);

    public void Dispose() => _library.Dispose();

    private MetadataTypeSymbol FindType(string name)
    {
        var diagnostics = new DiagnosticBag();
        var type = ReferenceSet.Load(_library.Options, diagnostics)?.FindType("", name);
        Assert.Empty(diagnostics);
        Assert.NotNull(type);
        return type;
    }

    [Fact]
    public void Overrides_AreMembersWithTheirOwnSignature()
    {
        var low = FindType("Low");

        Assert.Equal(
            [("F", "String", false), ("Own", "Int", false), ("Quiet", "String", true)],
            low.Methods.Where(static method => !method.IsSpecialName).Select(static method => (method.Name, method.ReturnType.Name, method.IsAbstract)).Order());
        var property = Assert.Single(low.Properties);
        Assert.Equal(("P", true), (property.Name, property.HasSetter));
        Assert.Equal(["n"], low.Methods.Single(static method => method.Name == "F").Parameters.Select(static parameter => parameter.Name));
    }

    [Fact]
    public void Overrides_KnowWhatTheyOverride()
    {
        var low = FindType("Low");
        var method = low.Methods.Single(static method => method.Name == "F");

        Assert.Equal(["High.F", "Top.F"], NamesOf(method.Implemented));
        // .NET knows only the first declaration.
        Assert.Equal(["Top.F"], NamesOf(method.CalledThrough));
        Assert.Equal(["Top.P"], NamesOf(low.Properties[0].Implemented));
        // The setter that the override adds is a method of its own to .NET.
        Assert.Equal(["Top.get_P"], NamesOf(low.Properties[0].GetMethod!.CalledThrough));
        Assert.Empty(low.Properties[0].SetMethod!.CalledThrough);
    }

    [Fact]
    public void ExplicitImplementations_AreApartFromTheMembers()
    {
        var low = FindType("Low");

        Assert.Equal(["Other.G", "Other.Q"], low.ExplicitMembers.Select(static member => member.Name).Order());
        Assert.Equal(["Other.G"], NamesOf(low.ExplicitMembers.OfType<MetadataMethod>().Single().Implemented));
        Assert.Equal(["Other.Q"], NamesOf(low.ExplicitMembers.OfType<MetadataProperty>().Single().Implemented));
        Assert.Null(low.FindValueMember("Q"));
    }

    [Fact]
    public void InterfaceWithoutOverrides_HasNone()
    {
        var top = FindType("Top");

        Assert.Empty(top.ExplicitMembers);
        Assert.All(top.InstanceMembers.OfType<FunctionSymbol>(), static method => Assert.Empty(method.Implemented));
    }

    /// <summary>
    /// A class has the interfaces that it and its base classes list, up to the first class that is not from Silk. One that
    /// no other assembly can use is there too, and says so. One comes before those that it extends.
    /// </summary>
    [Fact]
    public void Class_HasTheInterfacesOfSilkClasses()
    {
        Assert.Equal(["High", "Top", "Secret"], FindType("Base").AllInterfaces.Select(static type => type.Name));
        Assert.Equal(["Secret"], FindType("Base").AllInterfaces.OfType<MetadataTypeSymbol>().Where(static type => !type.IsVisibleToSubclasses).Select(static type => type.Name));
        Assert.Equal(["Other", "High", "Top", "Secret"], FindType("Sub").AllInterfaces.Select(static type => type.Name));
        Assert.Equal(["Top"], FindType("OnDotNet").AllInterfaces.Select(static type => type.Name));
    }

    [Fact]
    public void ExplicitImplementationsInClasses_AreInherited()
    {
        var sub = FindType("Sub");

        Assert.Equal(["Other.G"], sub.ExplicitMembers.Select(static member => member.Name));
        Assert.Equal(["Other.G", "Top.F"], sub.InheritedExplicitMembers.Select(static member => member.Name));
        // The method that other types call for it is no member.
        Assert.DoesNotContain(sub.Methods.Concat(FindType("Base").Methods), static method => method.Name.Contains('$', StringComparison.Ordinal));
    }

    private static IEnumerable<string> NamesOf(IEnumerable<ValueSymbol> members)
        => members.Select(static member => $"{member.ContainingType!.Name}.{member.Name}").Order();
}

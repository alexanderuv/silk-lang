using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Testing;

namespace Silk.Compiler.Tests.References;

/// <summary>
/// Reading the interface members that the abstract classes of a Silk assembly leave out (runtime semantics 10.13).
/// </summary>
public sealed class LeftOutMembersTests : IDisposable
{
    private readonly SilkLibrary _library;
    private readonly ReferenceSet _references;

    public LeftOutMembersTests()
    {
        _library = new SilkLibrary("Lib", Source);
        var diagnostics = new DiagnosticBag();
        var references = ReferenceSet.Load(_library.Options, diagnostics);
        Assert.Empty(diagnostics);
        Assert.NotNull(references);
        _references = references;
    }

    private const string Source = """
        public interface Wide { func Read(): Any; let Size: Int }
        public interface Narrow { func Read(): String; var Size: Int }
        public interface Default : Wide { override func Read(): Any = 1 }
        internal interface Hidden { func Show(): Int }
        public abstract class First : Wide, Hidden
        public abstract class Second : First(), Narrow
        public abstract class Implements : First() { override func Read(): Any = 1 }
        public abstract class Explicit : First(), Wide { override func Wide.Read(): Any = 1 }
        public abstract class Given : First(), Default
        public interface Getter { func get_Size(): Any }
        public interface NarrowGetter { func get_Size(): String }
        public abstract class Method : First(), Getter
        public abstract class NarrowMethod : Method(), NarrowGetter
        public interface Sized { let Size: String }
        public abstract class Both : Getter, Sized
        public abstract class MethodOfBoth : Both() { override func get_Size(): Any = 1 }
        public abstract class PropertyOfBoth : Both() { override let Size: String = "" }
        public abstract class ExplicitMethodOfBoth : Both(), Getter { override func Getter.get_Size(): Any = 1 }
        public class Complete : Second() { override func Read(): String = ""; override var Size: Int = 1; override func Show(): Int = 1 }
        func Main() { }
        """;

    public void Dispose() => _library.Dispose();

    [Theory]
    [InlineData("First", "Read Show Size", "Wide")]
    [InlineData("Second", "Read Show Size", "Narrow Wide")]
    [InlineData("Implements", "Show Size", "Wide")]
    [InlineData("Explicit", "Show Size", "Wide")]
    [InlineData("Given", "Show Size", "Wide")]
    [InlineData("NarrowMethod", "Read Show Size get_Size", "Getter NarrowGetter Wide")]
    [InlineData("Both", "Size get_Size", "Getter Sized")]
    [InlineData("MethodOfBoth", "Size", "Sized")]
    [InlineData("PropertyOfBoth", "get_Size", "Getter")]
    [InlineData("ExplicitMethodOfBoth", "Size", "Sized")]
    [InlineData("Complete", "", "")]
    public void Class_KnowsWhatItLeavesOut(string name, string members, string interfaces)
    {
        var type = FindType(name);

        Assert.Equal(members, Joined(type.LeftOutMembers.Where(type.StillLeavesOut).Select(static member => member.Name)));
        Assert.Equal(interfaces, Joined(type.LeftOutInterfaces.Select(static left => left.Name)));
    }

    [Fact]
    public void Method_IsLeftToSubclassesUntilAClassOrADefaultImplementsIt()
    {
        var method = Assert.Single(FindType("Wide").Methods, static method => method.Name == "Read");

        Assert.True(FindType("First").LeavesToSubclasses(method));
        Assert.True(FindType("Second").LeavesToSubclasses(method));
        Assert.False(FindType("Implements").LeavesToSubclasses(method));
        Assert.False(FindType("Explicit").LeavesToSubclasses(method));
        Assert.False(FindType("Given").LeavesToSubclasses(method));
    }

    private static string Joined(IEnumerable<string> names) => string.Join(' ', names.Distinct().Order(StringComparer.Ordinal));

    private MetadataTypeSymbol FindType(string name)
    {
        var type = _references.FindType("", name);
        Assert.NotNull(type);
        return type;
    }
}

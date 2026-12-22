using System.Reflection;
using System.Runtime.CompilerServices;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Structs that the program declares as arguments of .NET methods, which box them, and what their
/// metadata tells .NET about the members that change them (rule 4.5).
/// </summary>
public sealed class StructInteropTests
{
    [Fact]
    public Task ArgumentOfTypeObject_UsesTheGeneratedMembers() => AssertRunsAsync("""
        import System.Text.StringBuilder

        struct Point(let X: Int, let Y: Int)
        func Main() {
            let p = Point(1, 2)
            Print("${Object.Equals(p, Point(1, 2))} ${Object.Equals(p, Point(2, 1))} ${Object.Equals(p, 1)} ${Object.ReferenceEquals(p, p)}")
            Print(StringBuilder().Append(p).Append(' ').Append(Point(X: 3, Y: 4)).ToString())
            Print(String.Format("{0}|{1}", p, Point(5, 6)))
            Print(String.Concat(p, "!"))
        }
        """, "true false false false\nPoint(X=1, Y=2) Point(X=3, Y=4)\nPoint(X=1, Y=2)|Point(X=5, Y=6)\nPoint(X=1, Y=2)!\n");

    [Fact]
    public Task ArgumentOfTypeObject_UsesTheOverriddenMembers_OfACopy() => AssertRunsAsync("""
        import System.Text.StringBuilder

        struct Money(var Cents: Int) {
            override func ToString(): String = "${Cents}c"
            override func GetHashCode(): Int = 7
            func Text(): String = StringBuilder().Append(self).ToString()
            mutating func Raise(): Int { Cents += 1; return Cents }
        }
        func Main() {
            var m = Money(5)
            Print(String.Format("{0} {1} {2}", m, m.Raise(), m))
            Print("${StringBuilder().Append(m)} ${m.Text()} ${Object.Equals(m, Money(6))}")
        }
        """, "5c 6 6c\n6c 6c true\n");

    [Fact]
    public void DotNet_SeesWhichMembersDoNotChangeTheStruct() => WithLoadedProgram("""
        struct Point(let X: Int) { func Get(n: Int = 1): Int = X + n }
        struct Counter(var N: Int) {
            func Get(): Int = N
            mutating func Up(by: Int = 1) { N += by }
        }
        func Main() { }
        """, static program =>
    {
        var point = program.Assembly.GetType("Point", throwOnError: true)!;
        var counter = program.Assembly.GetType("Counter", throwOnError: true)!;

        Assert.True(point.IsDefined(typeof(IsReadOnlyAttribute)));
        Assert.False(counter.IsDefined(typeof(IsReadOnlyAttribute)));
        Assert.Empty(ChangingMethods(point));
        Assert.Equal(["set_N", "Up", "Up$default"], ChangingMethods(counter));
        Assert.Contains(
            program.Assembly.GetCustomAttributes<AssemblyMetadataAttribute>(),
            static attribute => attribute is { Key: "Silk.MetadataVersion", Value: "1" });

        static IEnumerable<string> ChangingMethods(Type type)
            => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(static method => !method.IsDefined(typeof(IsReadOnlyAttribute)))
                .Select(static method => method.Name);
    });
}

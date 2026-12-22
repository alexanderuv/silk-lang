using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// The generated <c>Copy</c> of a struct, which gives a copy with some properties replaced (rule 4.4.8).
/// </summary>
public sealed class StructCopyTests
{
    private const string Point = "struct Point(let X: Int, let Y: Int)";

    [Fact]
    public Task Copy_ReplacesTheGivenProperties_AndLeavesTheStructUnchanged() => AssertRunsAsync($$"""
        {{Point}}
        func Main() {
            let p = Point(1, 2)
            Print("${p.Copy(Y: 5)} ${p.Copy(3)} ${p.Copy(3, 4)} ${p.Copy(Y: 6, X: 7)} $p")
            Print(p.Copy() == p)
        }
        """, "Point(X=1, Y=5) Point(X=3, Y=2) Point(X=3, Y=4) Point(X=7, Y=6) Point(X=1, Y=2)\ntrue\n");

    [Fact]
    public Task Copy_WorksOnEveryKindOfValue() => AssertRunsAsync($$"""
        struct Mixed(var A: Int, let B: String)
        struct Holder(let Held: Mixed)
        func Make(): Mixed = Mixed(1, "made")
        func OfParameter(m: Mixed): Mixed = m.Copy(A: 5)
        func Main() {
            var v = Mixed(1, "v")
            Print("${v.Copy(B: "w")} $v")
            v = v.Copy(A: v.A + 1)
            Print(v)
            Print("${OfParameter(v)} ${Make().Copy(9)} ${v.Copy(A: 3).Copy(B: "x")} ${Holder(v).Held.Copy(4).A}")
        }
        """, """
        Mixed(A=1, B=w) Mixed(A=1, B=v)
        Mixed(A=2, B=v)
        Mixed(A=5, B=v) Mixed(A=9, B=made) Mixed(A=3, B=x) 4

        """);

    [Fact]
    public Task Arguments_FollowTheRulesOfACall() => AssertRunsAsync("""
        struct S(let A: Double, let B: Byte, let C: Any)
        func Say(name: String, value: Int): Int { Print(name); return value }
        func Main() {
            let s = S(1.5, 2, "c")
            Print(s.Copy(C: Say("C", 1), A: Say("A", 2)))
            Print(s.Copy(B: s.A > 1.0 ? 255 : 0))
        }
        """, "C\nA\nS(A=2, B=2, C=1)\nS(A=1.5, B=255, C=c)\n");

    [Fact]
    public Task Copy_DoesNotRunTheDefaultsOfTheConstructor() => AssertRunsAsync("""
        func Trace(): Int { Print("traced"); return 1 }
        struct T(x: Int = Trace(), let Y: Int = 1)
        func Main() { Print(T().Copy(Y: 2)) }
        """, "traced\nT(Y=2)\n");

    [Fact]
    public Task CopyByItsName_IsOneOfSelf() => AssertRunsAsync("""
        struct Point(let X: Int, let Y: Int) {
            func Up(by: Int = 1): Point = Copy(Y: Y + by)
            func Down(): Point = self.Copy(Y: Y - 1)
            mutating func Clear() { self = Copy(0) }
            func Copy(text: String): String = text + Copy()
        }
        func Copy(X: Int): String = "function"
        func Main() {
            var p = Point(1, 2)
            Print("${p.Up()} ${p.Up(3)} ${p.Down()} ${p.Copy("a ")}")
            p.Clear()
            Print(p)
        }
        """, "Point(X=1, Y=3) Point(X=1, Y=5) Point(X=1, Y=1) a Point(X=1, Y=2)\nPoint(X=0, Y=2)\n");

    [Fact]
    public Task CopyOfAStructWithManyProperties_KeepsEveryOneThatIsNotGiven() => AssertRunsAsync($$"""
        struct S({{string.Join(", ", Enumerable.Range(1, 40).Select(static i => $"let P{i}: Int"))}})
        func Main() {
            let s = S({{string.Join(", ", Enumerable.Range(1, 40))}})
            Print("${s.Copy() == s} ${s.Copy(P33: 0) == s} ${s.Copy(P33: 0).Copy(P33: 33) == s} ${s.Copy(P1: 0, P40: 0).P39}")
        }
        """, "true false true 39\n");

    [Fact]
    public Task CopyOfAStructWithAProperty_NamedLikeTheParameterOfTheEmittedConstructor() => AssertRunsAsync("""
        struct S(let source: Int, let self1: Int)
        func Main() { Print(S(1, 2).Copy(source: 3)) }
        """, "S(source=3, self1=2)\n");

    [Fact]
    public Task SharedObject_IsStillSharedByTheCopy() => AssertRunsAsync("""
        struct S(let Text: System.Text.StringBuilder, let N: Int)
        func Main() {
            let s = S(System.Text.StringBuilder("a"), 1)
            s.Copy(N: 2).Text.Append("b")
            Print("$s ${s == s.Copy()}")
        }
        """, "S(Text=ab, N=1) true\n");

    [Fact]
    public void DotNet_CallsCopyWithEveryProperty() => WithLoadedProgram($$"""
        {{Point}}
        func Main() { }
        """, static program =>
    {
        var type = program.Assembly.GetType("Point", throwOnError: true)!;
        var copy = type.GetMethod("Copy")!;
        Assert.Equal(["X", "Y"], copy.GetParameters().Select(static parameter => parameter.Name));
        Assert.DoesNotContain(copy.GetParameters(), static parameter => parameter.IsOptional);
        Assert.Equal("Point(X=3, Y=4)", copy.Invoke(Activator.CreateInstance(type, 1, 2), [3, 4])!.ToString());

        // The constructor that Copy calls is no part of the public interface.
        Assert.Single(type.GetConstructors());
    });
}

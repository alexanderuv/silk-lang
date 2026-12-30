using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// What a name means that a .NET interface declares in a way of C#: a member that is not public, an event, or a method that
/// hides a property.
/// </summary>
public sealed class DotNetInterfaceNameTests
{
    [Fact]
    public void MemberThatIsNotPublic_IsReportedInAnInterface() => AssertDiagnostics(
        WithLibrary,
        """
        interface I : ISafe { func T(bolt: Bolt) { Spin(); Code; Heft; self.Open() } }
        interface J : I { override let Code: Int }
        func Use(i: I, safe: ISafe, bolt: J.Bolt) { i.Code; J.Heft; i.Shut(); safe.Code }
        func Main() { }
        """,
        "SILK2066 1:36: 'Bolt' is protected and cannot be used here",
        "SILK2066 1:44: 'Spin' is private and cannot be used here",
        "SILK2066 1:52: 'Code' is private and cannot be used here",
        "SILK2066 1:58: 'Heft' is protected and cannot be used here",
        "SILK2066 1:69: 'Open' is internal and cannot be used here",
        "SILK2066 2:32: 'Code' is private and cannot be used here",
        "SILK2066 3:37: 'Bolt' is protected and cannot be used here",
        "SILK2066 3:47: 'Code' is private and cannot be used here",
        "SILK2066 3:55: 'Heft' is protected and cannot be used here",
        "SILK2066 3:63: 'Shut' is protected and cannot be used here",
        "SILK2066 3:76: 'Code' is private and cannot be used here");

    /// <summary>
    /// A class or struct has no static member and no type of its interfaces, whatever their visibility is.
    /// </summary>
    [Fact]
    public void MemberThatIsNotPublic_IsReportedInAClassOrStruct() => AssertDiagnostics(
        WithLibrary,
        """
        class C : ISafe { func T() { Spin(); Code; Heft } }
        struct S : ISafe { override func Shut() { } }
        func Use(c: C, s: S, bolt: C.Bolt) { c.Open(); s.Dials; C.Heft; S.Bolt() }
        func UseOverloads(c: C) { c.Lean(); c.Tilt() }
        class D : Closet() { public class E : Closet.IHinge }
        func UseHinge(e: D.E) { e.Creaked; e.Swing() }
        func Main() { }
        """,
        "SILK2066 1:30: 'Spin' is private and cannot be used here",
        "SILK2066 1:38: 'Code' is private and cannot be used here",
        "SILK2001 1:44: The name 'Heft' does not exist in the current context",
        "SILK2066 2:34: 'Shut' is protected and cannot be used here",
        "SILK2014 3:28: The type 'C.Bolt' could not be found",
        "SILK2066 3:40: 'Open' is internal and cannot be used here",
        "SILK2066 3:50: 'Dials' is internal and cannot be used here",
        "SILK2065 3:59: The type 'C' has no member named 'Heft'",
        "SILK2065 3:67: The type 'S' has no member named 'Bolt'",
        "SILK2066 4:29: 'Lean' is protected and cannot be used here",
        "SILK2066 4:39: 'Tilt' is protected and cannot be used here",
        "SILK2065 6:27: The type 'E' has no member named 'Creaked'",
        "SILK2065 6:38: The type 'E' has no member named 'Swing'");

    /// <summary>
    /// A member that cannot be used does not hide one further out.
    /// </summary>
    [Fact]
    public Task MemberThatIsNotPublic_IsPassedOver() => AssertRunsAsync(
        """
        func Spin(): String = "top level"
        interface I : ISafe { func T(): String = Spin(); func Shut(): String = "I" }
        class C : I { let Code: Int = 8 }
        func Main() { Print("${C().T()} ${C().Shut()} ${C().Code}") }
        """,
        "top level I 8\n",
        WithLibrary);

    [Fact]
    public void EventUsedByItsNameAlone_IsReported() => AssertDiagnostics(
        WithLibrary,
        """
        interface I : IBell { func T() { Rung; Tested; Rung() } }
        class C : I { func T2() { Rung; Rung = 1 }; class D { func T3() { Rung } } }
        struct S : IBell { func T() { Rung } }
        func Main() { }
        """,
        "SILK2068 1:34: 'IBell.Rung' needs events, which is not yet supported by the compiler",
        "SILK2068 1:40: 'IBell.Tested' needs events, which is not yet supported by the compiler",
        "SILK2068 1:48: 'IBell.Rung' needs events, which is not yet supported by the compiler",
        "SILK2068 2:27: 'IBell.Rung' needs events, which is not yet supported by the compiler",
        "SILK2068 2:33: 'IBell.Rung' needs events, which is not yet supported by the compiler",
        "SILK2068 2:67: 'IBell.Rung' needs events, which is not yet supported by the compiler",
        "SILK2068 3:31: 'IBell.Rung' needs events, which is not yet supported by the compiler");

    /// <summary>
    /// An interface has no member that another one hides, static or not. A class still has a hidden property that is not static.
    /// </summary>
    [Fact]
    public void MemberHiddenByAnother_IsNotUsedInAnInterface() => AssertDiagnostics(
        WithLibrary,
        """
        interface I : IMethodScore { func T() { Points } }
        interface J : IScore, I { override let Points: Int }
        interface K : IStaticMethodScore
        func Use(i: I, score: IMethodScore, both: IBothScores) { i.Points; score.Points; both.Points }
        interface L : IEventScore { func T() { Points } }
        interface M : IBothScores { override func Points(): Int = 3; func T(M: M) { M.Points } }
        func Main() { K.Points; IStaticMethodScore.Points; IMixedScores.Points }
        interface N : ILateScore
        func UseLate(late: ILateScore, n: N) { late.Points; n.Points }
        interface O : INestedScore
        func UseNested(nested: INestedScore, o: O) { nested.Points; o.Points }
        interface P : IStaticEventScore
        func UseEvent(event: IStaticEventScore, p: P) { event.Points; p.Points; IStaticEventScore.Points; P.Points }
        class Q : IStaticEventScore { func T() { Q.Points } }
        """,
        "SILK2084 1:41: 'IMethodScore.Points' is a method and must be called",
        "SILK2129 2:40: 'Points' would hide the inherited method 'IMethodScore.Points'",
        "SILK2084 4:60: 'IMethodScore.Points' is a method and must be called",
        "SILK2084 4:74: 'IMethodScore.Points' is a method and must be called",
        "SILK2084 4:87: 'IMethodScore.Points' is a method and must be called",
        "SILK2068 5:40: 'IEventScore.Points' needs events, which is not yet supported by the compiler",
        "SILK2084 6:79: 'M.Points' is a method and must be called",
        "SILK2084 7:17: 'IStaticMethodScore.Points' is a method and must be called",
        "SILK2084 7:44: 'IStaticMethodScore.Points' is a method and must be called",
        "SILK2084 7:65: 'IStaticMethodScore.Points' is a method and must be called",
        "SILK2072 9:45: 'ILateScore.Points' is static; use it through the type 'ILateScore'",
        "SILK2072 9:55: 'N.Points' is static; use it through the type 'N'",
        "SILK2072 11:53: 'INestedScore.Points' is static; use it through the type 'INestedScore'",
        "SILK2072 11:63: 'O.Points' is static; use it through the type 'O'",
        "SILK2068 13:55: 'IStaticEventScore.Points' needs events, which is not yet supported by the compiler",
        "SILK2068 13:65: 'IStaticEventScore.Points' needs events, which is not yet supported by the compiler",
        "SILK2068 13:91: 'IStaticEventScore.Points' needs events, which is not yet supported by the compiler",
        "SILK2068 13:101: 'IStaticEventScore.Points' needs events, which is not yet supported by the compiler",
        "SILK2067 14:44: 'Q.Points' is not static; use it through a value of type 'Q'");

    /// <summary>The property that can be used is meant, in whichever order the interfaces are listed.</summary>
    [Theory]
    [InlineData("IScore, IPointerScore")]
    [InlineData("IPointerScore, IScore")]
    public void PropertyBesideOneThatNoProgramCanUse_IsUsed(string interfaces) => AssertDiagnostics(
        WithLibrary,
        $"interface I : {interfaces} {{ func T() {{ Print(Points) }} }}\nfunc Use(i: I) {{ Print(i.Points); i.Points = 1 }}\nfunc Main() {{ }}",
        "SILK2085 2:37: Cannot assign to 'IScore.Points' because it has no setter");

    /// <summary>A setter is for one of the two, so the use is ambiguous, in whichever order the interfaces are listed.</summary>
    [Theory]
    [InlineData("Settable, IPointerScore")]
    [InlineData("IPointerScore, Settable")]
    public void PropertyWithASetterBesideOneThatNoProgramCanUse_IsAmbiguous(string interfaces) => AssertDiagnostics(
        WithLibrary,
        $"interface Settable {{ var Points: Int }}\ninterface I : {interfaces}\nfunc Use(i: I) {{ i.Points }}\nfunc Main() {{ }}",
        "SILK2227 3:20: 'Points' is ambiguous between 'Settable.Points' and 'IPointerScore.Points'; convert the value to one of these interfaces first");

    [Fact]
    public Task MethodThatHidesAProperty_IsUsed() => AssertRunsAsync(
        """
        interface I : IMethodScore { override var IScore.Points: Int get() = super.Points + 4 }
        interface K : IStaticMethodScore
        class C : I
        interface J : IMethodScore { func Points(extra: Int): Int = Points() + extra }
        class D : J
        func Main() {
            let i: I = C()
            Print("${i.Points()} ${(i as IScore).Points} ${D().Points} ${D().Points(4)} ${K.Points()}")
        }
        """,
        "2 5 1 6 20\n",
        WithLibrary);

    /// <summary>
    /// A name that means both a value and its type reaches a method through the value also beside a static property.
    /// </summary>
    [Fact]
    public Task MethodBesideAStaticProperty_IsCalledThroughAValueWithTheNameOfItsType() => AssertRunsAsync(
        """
        interface I : IStaticScore, IMethodScore
        class C : IBothScores, I
        func Main() {
            let IBothScores: IBothScores = C()
            let I: I = C()
            Print("${IBothScores.Points()} ${IBothScores.Points} ${I.Points()} ${I.Points}")
        }
        """,
        "2 10 2 10\n",
        WithLibrary);

    [Fact]
    public void MethodBesideAStaticProperty_IsFoundAfterATypeTest() => AssertDiagnostics(
        WithLibrary,
        "func Use(value: Any) { value is IBothScores.Points; value is IStaticScore.Points }\nfunc Main() { }",
        "SILK2279 1:45: 'IBothScores' has no nested type 'Points'; test for 'IBothScores' and use '(... as IBothScores).Points' to read the member",
        "SILK2014 1:62: The type 'IStaticScore.Points' could not be found");

    /// <summary>
    /// A property that one interface can only read and another only assign is ambiguous for both uses, as in C#.
    /// </summary>
    [Theory]
    [InlineData("abstract class T : ILabel, ISlot", "ILabel", "ISlot")]
    [InlineData("abstract class T : ISlot, ILabel", "ISlot", "ILabel")]
    [InlineData("interface Read { let Letter: String }; interface T : Read, ISlot", "Read", "ISlot")]
    [InlineData("interface T : ILabelledSlot", "ILabel", "ISlot")]
    public void PropertySplitOverTwoInterfaces_IsAmbiguous(string header, string first, string second)
    {
        var error = $"'Letter' is ambiguous between '{first}.Letter' and '{second}.Letter'; convert the value to one of these interfaces first";
        AssertDiagnostics(
            WithLibrary,
            $"{header} {{ func F() {{\nLetter = \"a\"\nPrint(Letter)\nself.Letter += \"b\"\n}} }}\nfunc Main() {{ }}",
            $"SILK2227 2:1: {error}",
            $"SILK2227 3:7: {error}",
            $"SILK2227 4:6: {error}");
    }

    [Fact]
    public void PropertySplitOverTwoInterfaces_IsAmbiguousOnAnInterfaceOfALibrary() => AssertDiagnostics(
        WithLibrary,
        "func Use(both: ILabelledSlot) { both.Letter = \"a\"; both.Letter }\nfunc Main() { }",
        "SILK2227 1:38: 'Letter' is ambiguous between 'ILabel.Letter' and 'ISlot.Letter'; convert the value to one of these interfaces first",
        "SILK2227 1:57: 'Letter' is ambiguous between 'ILabel.Letter' and 'ISlot.Letter'; convert the value to one of these interfaces first");

    /// <summary>
    /// A conversion says which of them is meant, and a third interface whose property can be read and assigned stands for both,
    /// wherever it is listed.
    /// </summary>
    [Fact]
    public Task PropertySplitOverTwoInterfaces_IsUsedThroughOneThatHasTheAccessor() => AssertRunsAsync(
        """
        abstract class Split : ILabel, ISlot { func F() { (self as ISlot).Letter = "a"; Print((self as ILabel).Letter) } }
        abstract class First : ILetter, ILabel, ISlot { func F() { Letter = "b"; Letter += "c"; Print(Letter) } }
        abstract class Last : ISlot, ILabel, ILetter { func F() { Letter = "d"; self.Letter += "e"; Print(Letter) } }
        class A : Split() { override var Letter: String = "" }
        class B : First() { override var Letter: String = "" }
        class C : Last() { override var Letter: String = "" }
        func Main() { A().F(); B().F(); C().F() }
        """,
        "a\nbc\nde\n",
        WithLibrary);
}

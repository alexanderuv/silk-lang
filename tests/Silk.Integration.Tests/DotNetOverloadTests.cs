using Silk.Compiler.Diagnostics;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// The choice among the overloads of .NET methods, constructors and indexers: by the types of the
/// arguments, and by the type that declares each one.
/// </summary>
public sealed class DotNetOverloadTests
{
    /// <summary>
    /// Runs a <c>Main</c> of <paramref name="body"/>, whose first line is line 2, that can use the library.
    /// </summary>
    private static Task AssertBodyRunsAsync(string body, string expectedOutput)
        => AssertRunsAsync($"func Main() {{\n{body}\n}}", expectedOutput, WithLibrary);

    private static void AssertErrors(string body, params string[] expected)
        => AssertDiagnostics(WithLibrary, $"func Main() {{\n{body}\n}}", expected);

    /// <summary>
    /// Asserts that a <c>Main</c> of <paramref name="body"/> has one error, which is
    /// <paramref name="expected"/> with its notes, as the command line prints it.
    /// </summary>
    private static void AssertErrorWithNotes(string body, string expected)
    {
        var (diagnostics, source) = CompileWithErrors($"func Main() {{\n{body}\n}}", WithLibrary);
        Assert.Equal(expected, DiagnosticFormatter.Format(Assert.Single(diagnostics), source, "prog.silk"));
    }

    [Fact]
    public Task Arguments_ChooseTheTypeOfTheResult() => AssertBodyRunsAsync("""
        let a: Int = Math.Max(3, 7)
        let b: Long = Math.Max(3, 7L)
        let c: Float = Math.Max(1.5f, 2)
        let d: UInt8 = Math.Max(200.ToUInt8(), 7)
        let e: Decimal = Math.Max(Decimal(5), Decimal(6))
        Print("$a $b $c $d ${e.ToString()} ${Math.Sqrt(16)}")
        Print(TimeSpan.FromHours(2).ToString())
        Print(TimeSpan.FromHours(2, 30).ToString())
        Print(TimeSpan.FromHours(1.5).ToString())
        Print(DateTime(2024, 1, 15).Year)
        """, "7 7 2 200 6 4\n02:00:00\n02:30:00\n01:30:00\n2024\n");

    [Fact]
    public Task WithoutAnExactMatch_TheMoreSpecificTypeWins() => AssertBodyRunsAsync("""
        let b: UInt8 = 200
        Console.WriteLine(b)
        let s: Int16 = -5
        Console.WriteLine(s)
        let root = Math.Sqrt(s.ToInt() + 14)
        Console.WriteLine(root)
        Console.WriteLine(Math.Abs('c'))
        Console.WriteLine(Math.BigMul(b, 2))
        Console.WriteLine(System.IO.MemoryStream())
        """, "200\n-5\n3\n99\n400\nSystem.IO.MemoryStream\n");

    [Fact]
    public Task Conditional_ChoosesTheOverloadThatEveryBranchFits() => AssertBodyRunsAsync("""
        for c in 0...1 {
            let first = c == 0
            Print(Upcasts.Choose(first ? 1 : 2L))
            Print(Upcasts.Choose(first ? 1 : "text"))
            Print(Announcer().Say(first ? 1 : "text"))
            Print(ByReadOnlyReference.Object(first ? 1 : "text"))
            Print(ByReadOnlyReference.Number(first ? 1 : 2L))
            let signed: Int16 = 16777
            let unsigned: UInt16 = 2
            let widest = Math.Max(first ? signed : unsigned, 1)
            Print(widest.GetType().Name + " $widest")
            Print(first ? 1 : "text")
        }
        """, """
        long 1
        object Int32
        Announcer 1
        in 1
        in 1
        Single 16777
        1
        long 2
        object String
        Announcer text
        in text
        in 2
        Single 2
        text

        """);

    [Fact]
    public Task MethodOfADerivedType_IsChosenBeforeABetterMatchInItsBase() => AssertBodyRunsAsync("""
        let a = Announcer()
        Print(a.Say("s"))
        Print(a.Say("s", 2))
        Print(a.Tell("s"))
        Print(a["s"])
        Print(a[1])
        let s: Speaker = a
        Print(s.Say("s"))
        Print(s.Tell("s"))
        Print(s["s"])
        Print(s[1])
        """, """
        Announcer s
        Speaker s 2
        Announcer any s
        Announcer any s
        Announcer 1
        Speaker s
        Announcer s
        Announcer s
        Speaker 1

        """);

    [Fact]
    public Task Override_CountsWhereTheMemberIsFirstDeclared() => AssertBodyRunsAsync("""
        let h = Host()
        Print(h.Restart("s"))
        let a: Announcer = h
        Print(a.Restart("s"))
        let s: Speaker = h
        Print(s.Restart("s"))
        Print(a.Self("s"))
        Print(s.Self("s").Tell("s"))
        Print(TextReading().Read("s"))
        """, "Host any s\nHost s\nSpeaker s\nAnnouncer s\nAnnouncer s\nany s\n");

    [Fact]
    public Task OverrideThatCannotBeUsed_LeavesTheMemberItOverrides() => AssertBodyRunsAsync("""
        let a = Actor()
        Print(a.Act("s"))
        Print(a["s"])
        Print(a.ToString())
        let made = a.Make("abc")
        Print(made.GetType().Name)
        """, "GenericPerformer s\nGenericPerformer s\nGenericPerformer\nList`1\n");

    [Fact]
    public Task OverrideThatCannotBeUsed_GivesItsParameterNamesAndDefaults() => AssertBodyRunsAsync("""
        let a = Actor()
        Print(a.Count())
        Print(a.Count(y: 3))
        Print(a[1])
        Print(a[1, 2])
        Print(a.Shift())
        """, "GenericPerformer 5\nGenericPerformer 3\nGenericPerformer 1 6\nGenericPerformer 1 2\nGenericPerformer 5\n");

    [Theory]
    [InlineData("Actor().Count(x: 3)", "SILK2047 2:15: 'GenericPerformer.Count' has no parameter named 'x'")]
    [InlineData("Actor().Lean()", "SILK2050 2:14: No argument for parameter 'y' of 'GenericPerformer.Lean'")]
    [InlineData("Actor().Grow(1)", "SILK2069 2:9: 'GenericPerformer.Grow' cannot be used from Silk because it uses an array with more than one dimension")]
    public void OverrideThatCannotBeUsed_IsWhatAnErrorIsAbout(string call, string expected) => AssertErrors(call, expected);

    [Fact]
    public Task PropertyOverriddenInAGenericClass_IsThatOfItsFirstDeclaration() => AssertBodyRunsAsync("""
        let a = Actor()
        Print(a.Mood)
        Print(a.Pace)
        a.Pace = "fast"
        Print(a.Kind.ToString())
        a.Tempo = "slow"
        Print(a.Tempo)
        """, "GenericPerformer\nGenericPerformer pace\nPerformer pace = fast\nSystem.Collections.Generic.List`1[System.Int32]\nGenericPerformer tempo = slow\nActor tempo\n");

    [Fact]
    public Task IndexerOfAGenericClass_ThatIsOverriddenInPart_IsUsedThroughTheOverride() => AssertBodyRunsAsync("""
        Print(GetKeyed()["a"])
        Print(MoreGetKeyed()["b"])
        SetKeyed()["c"] = "x"
        IntLot()[1] = "y"
        """, "GetKeyed a\nGetKeyed b\nSetKeyed c = x\nIntLot 1 = y\n");

    [Theory]
    [InlineData("GetKeyed()[\"a\"] = \"b\"", "SILK2068 2:11: 'Keyed.subscript' needs generic types, which is not yet supported by the compiler")]
    [InlineData("Print(SetKeyed()[\"a\"])", "SILK2068 2:17: 'Keyed.subscript' needs generic types, which is not yet supported by the compiler")]
    [InlineData("Print(IntLot()[1])", "SILK2068 2:15: 'GenericLot.subscript' needs generic types, which is not yet supported by the compiler")]
    public void AccessorOfAGenericClass_IsAnErrorWhereItIsCalled(string statement, string expected) => AssertErrors(statement, expected);

    [Fact]
    public Task OverrideTwoClassesBelowAGenericOne_CountsWhereItIsFirstDeclared() => AssertBodyRunsAsync("""
        Print(TextStage().Play("s"))
        """, "TextStage any s\n");

    [Fact]
    public Task OverrideInAClassWithAGenericBase_IsOfTheMemberWithItsParameters() => AssertBodyRunsAsync("""
        let a = Actor()
        Print(a.Tag("s"))
        Print(a.Tag(1))
        Print(a.Say(1))
        """, "Performer s\nActor any 1\nActor any 1\n");

    [Fact]
    public Task IndexerWithOneAccessorOverridden_CountsWhereItIsFirstDeclared() => AssertBodyRunsAsync("""
        let s = SetSlots()
        Print(s["a"])
        s["a"] = "x"
        Print(s["a", 5])
        s["a", 5] = "y"
        """, "SetSlots any a\nSetSlots any a = x\nSlots a 5\nSetSlots a 5 = y\n");

    [Fact]
    public void IndexerWithOneAccessorOverridden_HasTheParameterNamesOfTheOverride()
        => AssertErrors("SetSlots()[1, 2]", "SILK2007 2:12: Argument for parameter 'key' of 'SetSlots.subscript': cannot convert type 'Int' to 'String'");

    [Fact]
    public Task MemberWithOtherParameters_HidesNothing() => AssertBodyRunsAsync("""
        let a = Announcer()
        Print(a.ByReference(1))
        Print(a.ByReadOnlyReference(2))
        Print(a.Generic(3))
        """, "Speaker 1\nSpeaker 2\nSpeaker 3\n");

    [Fact]
    public Task HiddenMember_IsNotACandidateWhereTheOneThatHidesItFits() => AssertBodyRunsAsync("""
        let a = Announcer()
        Print(a.Hide("s"))
        Print(Announcer.HideByStatic("s"))
        Print(a.Blocked(1))
        Print(a.Volume)
        Print(a.Volume(2))
        let s: Speaker = a
        Print(s.Hide("s") + ", " + s.HideByStatic("s") + ", " + s.Unusable(3))
        """, "Announcer s\nAnnouncer s\nSpeaker 1\n11\nSpeaker 2\nSpeaker s, Speaker s, Speaker 3\n");

    [Theory]
    [InlineData("Announcer().HideByStatic(\"s\")", "SILK2072 2:13: 'Announcer.HideByStatic' is static; use it through the type 'Announcer'")]
    [InlineData("Announcer().Unusable(1)", "SILK2068 2:13: 'Announcer.Unusable' needs 'ref' returns, which is not yet supported by the compiler")]
    [InlineData("TextReading().Read(1, 2)", "SILK2055 2:15: No overload of 'TextReading.Read' accepts these arguments")]
    public void CallThatOnlyAHiddenMemberFits_IsAnError(string call, string expected) => AssertErrors(call, expected);

    [Fact]
    public Task HiddenMember_IsACandidateWhereTheOneThatHidesItDoesNotFit() => AssertBodyRunsAsync("""
        let s = Tile()
        let dx: Int16 = 3
        Print(s.Move(dx))
        Print(s.Move(dx, 1))
        Print(s[dx])
        Print(s[dx, 1])
        """, "Figure.Move 3 59\nTile.Move 3 1\nFigure 3 59\nTile 3 1\n");

    [Fact]
    public Task HiddenMember_IsACandidateWhereAMemberThatIsNotOneDoesNotFit() => AssertBodyRunsAsync("""
        Print(Reels.MakeDeep().Open("a"))
        Print(Reels.MakeWide().Open("b"))
        Print(Reels.MakeWide().Open("c", 2))
        Print(StaticMeter().Read())
        Print(StaticMeter.Read(2))
        Print(StaticMeter.Count())
        Print(StaticMeter().Count(3))
        Print(IntMeter().Measure())
        Print(StaticMeter().Scale(first: 1, second: 2))
        Print(StaticMeter.Scale(first: 1, other: 2))
        """, "IReel a 1\nIReel b 1\nIFileReel c 2\nMeter 1\nStaticMeter 2\nMeter count 1\nStaticMeter count 3\nMeter measure 1\nMeter scale 1 2\nStaticMeter scale 1 2\n");

    [Theory]
    [InlineData("StaticMeter().Read(2)", "SILK2072 2:15: 'StaticMeter.Read' is static; use it through the type 'StaticMeter'")]
    [InlineData("StaticMeter.Count(2)", "SILK2067 2:13: 'StaticMeter.Count' is not static; use it through a value of type 'StaticMeter'")]
    [InlineData("StaticMeter().Read(true ? 2 : 3)", "SILK2072 2:15: 'StaticMeter.Read' is static; use it through the type 'StaticMeter'")]
    [InlineData("StaticMeter().Scale(1, 2)", "SILK2072 2:15: 'StaticMeter.Scale' is static; use it through the type 'StaticMeter'")]
    [InlineData("IntMeter().Measure(2)", "SILK2068 2:12: 'GenericMeter.Measure' needs generic types, which is not yet supported by the compiler")]
    public void HiddenMember_IsNotCalledWhereAMemberThatIsNotACandidateHidesIt(string call, string expected) => AssertErrors(call, expected);

    /// <summary>
    /// The branches convert to the parameter of the member that the error is about, though they have no common type.
    /// </summary>
    [Theory]
    [InlineData("Twins.Equals(true ? 1 : \"a\", 1)", "SILK2067 2:7: 'Twins.Equals' is not static; use it through a value of type 'Twins'")]
    [InlineData("Twins.Equals(1, if true { 1 } else { \"a\" })", "SILK2067 2:7: 'Twins.Equals' is not static; use it through a value of type 'Twins'")]
    [InlineData("Twins.ReferenceEquals(true ? 1 : \"a\", 1)", "SILK2068 2:7: 'Twins.ReferenceEquals' needs 'ref' returns, which is not yet supported by the compiler")]
    [InlineData("Twins.Weigh(true ? 1 : \"a\", 1)", "SILK2068 2:7: 'Twins.Weigh' needs 'ref' returns, which is not yet supported by the compiler")]
    [InlineData("System.IO.MemoryStream().Write(true ? 1 : 2)", "SILK2068 2:26: 'MemoryStream.Write' needs 'ref struct' types, which is not yet supported by the compiler")]
    [InlineData("System.IO.MemoryStream().Write(true ? 1 : \"a\")", "SILK2068 2:26: 'MemoryStream.Write' needs 'ref struct' types, which is not yet supported by the compiler")]
    public void CallOfAMemberThatIsNotACandidate_ReportsNothingAboutTheBranchesOfAnArgument(string call, string expected) => AssertErrors(call, expected);

    [Fact]
    public Task NamedArguments_AndDefaults_AreThoseOfTheMostDerivedDeclaration() => AssertBodyRunsAsync("""
        let h = Host()
        Print(h.Rename(right: 5, left: 4))
        Print(h.Rename(4))
        let a: Announcer = h
        Print(a.Rename(two: 5, one: 4))
        Print(a.Rename(4))
        let s: Speaker = h
        Print(s.Rename(second: 5, first: 4))
        Print(s.Rename(4))
        """, "Host 4 5\nHost 4 3\nHost 4 5\nHost 4 2\nHost 4 5\nHost 4 1\n");

    [Fact]
    public void NameThatAnOverrideReplaces_IsAnError()
        => AssertErrors("Host().Rename(first: 1)", "SILK2047 2:15: 'Host.Rename' has no parameter named 'first'");

    [Fact]
    public Task InterfaceType_HasTheMembersOfThoseItExtendsAndOfAny() => AssertBodyRunsAsync("""
        let source = Sources.Make()
        Print(source.Open("f"))
        Print(source.Close("c"))
        let net: INetSource = source
        Print(net.Open("f"))
        Print(net.Close("c"))
        Print(net.Connect("p"))
        Print(source.Equals(net))
        Print(source.GetHashCode() == net.GetHashCode())
        Print(source.ToString() == net.ToString())
        """, "IFileSource f\nIAnySource c\nISource f\nISource c\nINetSource p\ntrue\ntrue\ntrue\n");

    /// <summary>
    /// The members of a .NET interface come before those of the interfaces that it extends, also on a value of an interface
    /// that extends them both. Those of unrelated interfaces rank equally (rule 4.17.6).
    /// </summary>
    [Fact]
    public Task ExtendingInterface_ComesFirst() => AssertBodyRunsAsync("""
        let smart = Lamps.MakeSmart()
        let dimmer: IDimmer = smart
        Print(dimmer.Shine(1))
        Print(smart.Shine(1))
        Print(smart.Shine("red"))
        Print(dimmer[1])
        Print(smart[1])
        let small: Int16 = 2
        let headlamp = Lamps.MakeHeadlamp()
        Print(headlamp.Shine(small))
        Print(headlamp.Shine(3))
        """, "IDimmer 1\nIDimmer 1\nILamp red\nIDimmer 1\nIDimmer 1\nITorch 2\nILamp 3\n");

    [Fact]
    public Task Defaults_CountAfterTheTypesAndTheLevels() => AssertBodyRunsAsync("""
        let filler = LegacyFiller()
        Print(filler.Fill(1))
        Print(filler.Fill(1L))
        Print(filler.Level(1))
        let words = "a b".Split(' ')
        Print(filler.Join(words))
        Print(filler.Join(words, 4))
        Print(filler[words])
        Print(filler[words, 4])
        let known: Filler = filler
        Print(known.Level(1))
        Print(known.Join(words))
        Print(known[words])
        """, """
        int 1 2
        long 1
        LegacyFiller 1 5
        any
        LegacyFiller 2 4
        any
        LegacyFiller 2 4
        Filler 1
        LegacyFiller 2 1
        LegacyFiller 2 1

        """);

    [Fact]
    public Task WhatArraysSayAboutNull_DoesNotCountInTheChoice() => AssertBodyRunsAsync("""
        let filler = Filler()
        Print(filler.Pick("a b".Split(' '), "x"))
        Print(filler.Pick(Legacy.Items(), "x"))
        Print(filler.Pick(names: "a b".Split(' '), other: 5))
        """, "text 2 x\ntext 2 x\nany 2 5\n");

    [Fact]
    public void MembersOfUnrelatedInterfaces_AreAmbiguous() => AssertErrorWithNotes("""Sources.Make().Connect("p")""", """
        prog.silk:2:16: error: The call to 'INetSource.Connect' is ambiguous between 2 overloads
        prog.silk:2:16: note: Candidate: INetSource.Connect(name: String)
        prog.silk:2:16: note: Candidate: IPhone.Connect(name: String)
        """);

    [Fact]
    public Task ConversionOperator_IsReplacedByAConstructor() => AssertBodyRunsAsync("""
        Print(Decimal.Negate(Decimal(5)).ToString())
        """, "-5\n");

    [Theory]
    [InlineData("Decimal.Negate(5)", "SILK2007 2:16: Argument for parameter 'd' of 'Decimal.Negate': cannot convert type 'Int' to 'Decimal'")]
    [InlineData("let d: Decimal = 5", "SILK2009 2:18: Cannot convert type 'Int' to 'Decimal'")]
    [InlineData("DateTimeOffset.Compare(DateTimeOffset(), DateTime())", "SILK2007 2:42: Argument for parameter 'second' of 'DateTimeOffset.Compare': cannot convert type 'DateTime' to 'DateTimeOffset'")]
    public void ConversionOperator_IsNeverApplied(string statement, string expected) => AssertErrors(statement, expected);

    [Fact]
    public void CallThatNoMethodAccepts_ListsEveryCandidateAtTheCall() => AssertErrorWithNotes("Announcer().Say(1, 2, 3)", """
        prog.silk:2:13: error: No overload of 'Announcer.Say' accepts these arguments
        prog.silk:2:13: note: Candidate: Announcer.Say(value: Any)
        prog.silk:2:13: note: Candidate: Speaker.Say(text: String)
        prog.silk:2:13: note: Candidate: Speaker.Say(text: String, times: Int)
        """);

    [Fact]
    public void TypesOfOneName_AreShownWithTheirNamespaces()
    {
        AssertErrorWithNotes("SameNames.Take(1)", """
            prog.silk:2:11: error: No overload of 'SameNames.Take' accepts these arguments
            prog.silk:2:11: note: Candidate: SameNames.Take(item: Lib.Item)
            prog.silk:2:11: note: Candidate: SameNames.Take(item: Other.Item)
            """);
        AssertErrorWithNotes("SameNames.Pick(1, 2)", """
            prog.silk:2:11: error: No overload of 'SameNames.Pick' accepts these arguments
            prog.silk:2:11: note: Candidate: SameNames.Pick(text: String, items: Array<Lib.Item>)
            prog.silk:2:11: note: Candidate: SameNames.Pick(text: String, items: Array<Other.Item>)
            """);
    }

    [Theory]
    [InlineData("SameNames.TakeOne(Other.Item(\"a\"))", "SILK2007 2:19: Argument for parameter 'item' of 'SameNames.TakeOne': cannot convert type 'Other.Item' to 'Lib.Item'")]
    [InlineData("Lib.Item(1).Swap(1)", "SILK2007 2:18: Argument for parameter 'other' of 'Lib.Item.Swap': cannot convert type 'Int' to 'Other.Item'")]
    [InlineData("let n: Int = Lib.Int(\"a\")", "SILK2009 2:14: Cannot convert type 'Lib.Int' to 'System.Int32'")]
    [InlineData("let n: Lib.Int = 1", "SILK2009 2:18: Cannot convert type 'System.Int32' to 'Lib.Int'")]
    [InlineData("let n = true ? 1 : Lib.Int(\"a\")", "SILK2034 2:14: The branches of '? :' have incompatible types 'System.Int32' and 'Lib.Int'")]
    [InlineData("Print(1 && Lib.Int(\"a\"))", "SILK2020 2:9: Operator '&&' cannot be applied to operands of type 'System.Int32' and 'Lib.Int'")]
    [InlineData("when Lib.Int(\"a\") { in 1...2 -> Print(1); else -> Print(2) }", "SILK2045 2:21: A subject of type 'Lib.Int' cannot be tested against a range of 'System.Int32'")]
    public void TwoTypesOfOneName_AreShownWithTheirNamespaces(string statement, string expected) => AssertErrors(statement, expected);

    [Fact]
    public void TypesOfOneNameInASilkFunction_AreShownWithTheirNamespaces() => AssertDiagnostics(WithLibrary, """
        import Lib.Version
        func F(a: Version = System.Version()) { }
        func G(a: Version, b: System.Version) { }
        func G(a: Version, b: System.Version) { }
        func Main() { }
        """,
        "SILK2051 2:21: Default value of parameter 'a' of 'F': cannot convert type 'System.Version' to 'Lib.Version'",
        "SILK2054 4:6: Function 'G(Lib.Version, System.Version)' is already declared; overloads must differ in parameter types");
}

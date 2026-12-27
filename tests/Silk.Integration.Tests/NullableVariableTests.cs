using Silk.Testing;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// What a member of a C# class says about null for the variable of an <c>out</c> or <c>ref</c> argument, and for the value that
/// a setter takes, decides whether it implements a member of a C# interface (rule 4.10.3).
/// </summary>
public sealed class NullableVariableTests
{
    /// <summary>
    /// An <c>out</c> variable that may be null does not implement one that never is, and a <c>ref</c> one needs the same type.
    /// Neither does an indexer with another type. No member of Silk can implement these instead (rule 10.5.4).
    /// </summary>
    [Theory]
    [InlineData("GappedText(), ITextTry", "TryGet", "out")]
    [InlineData("GappedText(), ITextSwap", "Swap", "ref")]
    [InlineData("FullText(), IGappedTextSwap", "Swap", "ref")]
    // The elements of an array, in both directions.
    [InlineData("GappedText(), ITextSplit", "Split", "out")]
    [InlineData("FullText(), IGappedTextSplit", "Split", "out")]
    // .NET would run the member of the class and not the default.
    [InlineData("GappedText(), IDefaultTextTry", "TryGet", "out")]
    [InlineData("MaybeText(), ITextTry", "TryGet", "out")]
    [InlineData("UnmarkedText(), ITextTry", "TryGet", "out")]
    [InlineData("UnmarkedText(), ITextSwap", "Swap", "ref")]
    [InlineData("MaybeText(), ITextSwap", "Swap", "ref")]
    [InlineData("MaybeWhenText(), ITextTry", "TryGet", "out")]
    // The closest member counts, also if it hides one that fits.
    [InlineData("HidingGappedText(), ITextTry", "TryGet", "out")]
    [InlineData("GappedTryOf(), ITextTry", "TryGet", "out")]
    [InlineData("GappedTryOf(), ITextSwap", "Swap", "ref")]
    [InlineData("FullTryOf(), IGappedTextSwap", "Swap", "ref")]
    [InlineData("GappedTryOf(), ITextSplit", "Split", "out")]
    [InlineData("MaybeTextTryOf(), ITextTry", "TryGet", "out")]
    [InlineData("SureTextTryOf(), IGappedTextSwap", "Swap", "ref")]
    [InlineData("FullTable(), IGappedTextTable", "subscript", null)]
    [InlineData("GappedTable(), ITextTable", "subscript", null)]
    [InlineData("FullTable(), IGappedTextTableSink", "subscript", null)]
    public void VariableWithOtherNullsThanInTheInterface_IsReported(string supertypes, string member, string? keyword)
    {
        var @interface = supertypes[(supertypes.IndexOf(' ') + 1)..];
        var reason = keyword is null ? "indexers" : $"'{keyword}' parameters";
        AssertDiagnostics(
            WithLibrary,
            $"class C : {supertypes}\nfunc Main() {{ }}",
            $"SILK2226 1:{"class C : ".Length + supertypes.IndexOf(' ') + 2}: 'C' cannot implement '{@interface}.{member}' because Silk cannot declare {reason} yet");
    }

    /// <summary>
    /// A property implements one with a getter and a setter only if the two have the same type. It implements one that is only
    /// assigned unless a null that the interface takes would come back from the class.
    /// </summary>
    [Theory]
    [InlineData("class C : FullSlot(), IGappedTextSlot", "SILK2225 1:23: 'C' cannot inherit both 'FullSlot.Slot' and 'IGappedTextSlot.Slot' because no return type fits both")]
    [InlineData("class C : GappedSlot(), ITextSlot", "SILK2225 1:25: 'C' cannot inherit both 'GappedSlot.Slot' and 'ITextSlot.Slot' because no return type fits both")]
    [InlineData("class C : FullSlot(), IGappedTextSink", "SILK2225 1:23: 'C' cannot inherit both 'FullSlot.Slot' and 'IGappedTextSink.Slot' because no return type fits both")]
    [InlineData("class C : FullSlot(), IDefaultGappedTextSlot", "SILK2225 1:23: 'C' cannot inherit both 'FullSlot.Slot' and 'IDefaultGappedTextSlot.Slot' because no return type fits both")]
    [InlineData("class C : HidingSlot(), IGappedTextSlot", "SILK2225 1:25: 'C' cannot inherit both 'HidingSlot.Slot' and 'IGappedTextSlot.Slot' because no return type fits both")]
    [InlineData("class C : UnmarkedSlot(), ITextSlot", "SILK2225 1:27: 'C' cannot inherit both 'UnmarkedSlot.Slot' and 'ITextSlot.Slot' because no return type fits both")]
    // One that is not virtual.
    [InlineData("class C : Tape(), IQuietPlayer", "SILK2225 1:19: 'C' cannot inherit both 'Tape.Title' and 'IQuietPlayer.Title' because no return type fits both")]
    // Attributes say that the value is never null.
    [InlineData("class C : SureSlot(), IGappedTextSlot", "SILK2225 1:23: 'C' cannot inherit both 'SureSlot.Slot' and 'IGappedTextSlot.Slot' because no return type fits both")]
    // The C# class has the interface, but only methods that the compiler added for it.
    [InlineData("interface I : IWatchedFolder { override var Path: String? }; class C : WatchedFolder(), I", "SILK2198 1:68: 'C' does not implement 'I.Path: String?'")]
    // Only the interface takes null, for properties of the same type.
    [InlineData("class C : FullSlot(), ILenientTextSlot", "SILK2198 1:7: 'C' does not implement 'ILenientTextSlot.Slot: String'")]
    // The class has no setter at all.
    [InlineData("class C : ReadOnlyGappedSlot(), ITextSlot", "SILK2198 1:7: 'C' does not implement 'ITextSlot.Slot: String'")]
    [InlineData("class C : FullSlotOf(), IGappedTextSlot", "SILK2068 1:25: 'SlotOf.Slot' needs generic types, which is not yet supported by the compiler")]
    [InlineData("class C : GappedSlotOf(), ITextSlot", "SILK2068 1:27: 'SlotOf.Slot' needs generic types, which is not yet supported by the compiler")]
    // Only the member that does not fit is reported, and once.
    [InlineData("class C : FullSlot(), ITextSlot, IGappedTextSource, IGappedTextSink", "SILK2225 1:53: 'C' cannot inherit both 'FullSlot.Slot' and 'IGappedTextSink.Slot' because no return type fits both")]
    [InlineData("open class B : FullSlot(), IGappedTextSlot; class C : B(); class D : B(), IGappedTextSlot",
        "SILK2225 1:28: 'B' cannot inherit both 'FullSlot.Slot' and 'IGappedTextSlot.Slot' because no return type fits both")]
    [InlineData("abstract class B : FullSlot(), IGappedTextSlot; class C : B()", "SILK2198 1:55: 'C' does not implement 'IGappedTextSlot.Slot: String?'")]
    [InlineData("interface I : IGappedTextSlot; class C : FullSlot(), I", "SILK2225 1:54: 'C' cannot inherit both 'FullSlot.Slot' and 'IGappedTextSlot.Slot' because no return type fits both")]
    public void PropertyWithASetter_OfAnotherTypeThanInTheInterface_IsReported(string declarations, string expected)
        => AssertDiagnostics(WithLibrary, $"{declarations}\nfunc Main() {{ }}", expected);

    /// <summary>An abstract class of a library leaves such a property to its subclasses.</summary>
    [Fact]
    public async Task PropertyWithASetter_OfAnotherTypeThanInTheInterface_IsLeftOutByAnAbstractClass()
    {
        using var library = new SilkLibrary("Lib", "public abstract class B : FullSlot(), IGappedTextSlot; func Main() { }", WithLibrary);
        AssertDiagnostics(library.Options, "class C : B(); func Main() { }", "SILK2198 1:7: 'C' does not implement 'IGappedTextSlot.Slot: String?'");
        await AssertRunsAsync("""
            class C : B(), IGappedTextSlot { override var IGappedTextSlot.Slot: String? = "own" }
            func Main() {
                let c = C()
                (c as IGappedTextSlot).Slot = null
                Print("${c.Slot} ${(c as IGappedTextSlot).Slot}")
            }
            """, "full null\n", library.Options);
    }

    /// <summary>
    /// A variable that is never null can stand for one that may be, which one without annotations is too. An
    /// attribute, an override, a type argument and an interface of the C# class itself come before the type. Parameters that no
    /// null comes back from are not compared.
    /// </summary>
    [Fact]
    public Task VariableWithTheNullsOfTheInterface_ImplementsIt() => AssertRunsAsync("""
        class Full : FullText(), ITextTry, IGappedTextTry, ITextSwap, ITextSplit, IGappedTextTake
        class Gapped : GappedText(), IGappedTextTry, IGappedTextSwap, IGappedTextSplit
        class Maybe : MaybeText(), IGappedTextTry, IGappedTextSwap
        class Sure : SureText(), ITextTry, IGappedTextTry, ITextSwap, IGappedTextSwap
        class Allowing : AllowingText(), ITextSwap, IGappedTextSwap
        class Filled : FilledText(), ITextTry
        class Hiding : HidingFullText(), ITextTry
        class Listed : ListedText(), ITextTry
        class Unmarked : UnmarkedText(), IGappedTextTry, IGappedTextSwap
        class FullOf : FullTryOf(), ITextTry, IGappedTextTry, ITextSwap, ITextSplit
        class GappedOf : GappedTryOf(), IGappedTextTry, IGappedTextSwap, IGappedTextSplit
        class AllowingOf : AllowingTextTryOf(), IGappedTextSwap
        class SureOf : SureTextTryOf(), ITextSwap
        class SureGappedOf : SureGappedTryOf(), ITextSwap, IGappedTextSwap
        class NumberOf : NumberTryOf(), INumberTry
        class MaybeNumberOf : MaybeNumberTryOf(), INumberTry
        class Event : TextEvent(), ITextEvent
        func Show(t: ITextTry) { let s: String; t.TryGet(&s); Print(s) }
        func Show(t: IGappedTextTry) { let s: String?; t.TryGet(&s); Print(s) }
        func Show(t: ITextSwap) { var s = "a"; t.Swap(&s); Print(s) }
        func Show(t: IGappedTextSwap) { var s: String? = null; t.Swap(&s); Print(s) }
        func Show(t: INumberTry) { let n: Int; t.TryGet(&n); Print(n) }
        func Main() {
            Show(Full() as ITextTry)
            Show(Full() as IGappedTextTry)
            Show(Full() as ITextSwap)
            var parts = "a b".Split(' ')
            (Full() as ITextSplit).Split(&parts)
            Print("${parts[0]} ${(Full() as IGappedTextTake).Take(null)}")
            Show(Gapped() as IGappedTextTry)
            Show(Gapped() as IGappedTextSwap)
            Show(Maybe() as IGappedTextTry)
            Show(Sure() as ITextTry)
            Show(Sure() as ITextSwap)
            Show(Sure() as IGappedTextSwap)
            Show(Allowing() as IGappedTextSwap)
            Show(Filled() as ITextTry)
            Show(Hiding() as ITextTry)
            Show(Unmarked() as IGappedTextTry)
            Show(Unmarked() as IGappedTextSwap)
            Show(FullOf() as ITextTry)
            Show(FullOf() as ITextSwap)
            Show(GappedOf() as IGappedTextTry)
            Show(AllowingOf() as IGappedTextSwap)
            Show(SureOf() as ITextSwap)
            Show(SureGappedOf() as IGappedTextSwap)
            Show(NumberOf() as INumberTry)
            Show(MaybeNumberOf() as INumberTry)
            Event().Raise()
        }
        """, """
        full
        full
        a swapped
        full part null
        null
        null
        null
        sure
        a
        sure
        allowed
        filled
        hiding
        unmarked
        unmarked
        of
        of
        null
        null
        a
        sure of
        7
        0

        """, WithLibrary);

    /// <summary>
    /// A member that no program can use yet gives it no null, and neither does an <c>init</c> setter, so what they say about null
    /// is not compared.
    /// </summary>
    [Fact]
    public Task MemberThatSilkCannotUse_IsNotCompared() => AssertRunsAsync("""
        class C : UnusableText(), IUnusableText
        func Main() { Print((C() as IUnusableText).Name) }
        """, "name\n", WithLibrary);

    /// <summary>
    /// Properties and indexers of the same type implement each other, and one without annotations may be null. One that may be
    /// null also implements one that only takes a value, and an attribute can make a setter take null.
    /// </summary>
    [Fact]
    public Task PropertyWithASetter_OfTheTypeInTheInterface_ImplementsIt() => AssertRunsAsync("""
        class Full : FullSlot(), ITextSlot, ITextSink, IGappedTextSource, IStrictTextSink
        class Gapped : GappedSlot(), IGappedTextSlot, IGappedTextSink, ITextSink
        class Lenient : LenientSlot(), ILenientTextSlot, ITextSlot, IGappedTextSlot
        class Strict : StrictSlot(), IGappedTextSlot, IStrictTextSink, ITextSink
        class Sink : StrictSink(), IGappedTextSink
        class Maybe : MaybeSlot(), IGappedTextSlot, IGappedTextSink
        class Setter : SetterSlot(), IGappedTextSlot
        class MaybeOf : MaybeTextSlotOf(), IGappedTextSlot
        class Unmarked : UnmarkedSlot(), IGappedTextSlot
        class FullOf : FullSlotOf(), ITextSlot
        class GappedOf : GappedSlotOf(), IGappedTextSlot
        class Table : FullTable(), ITextTable, ITextTableSink
        class GappedCells : GappedTable(), IGappedTextTable, ITextTableSink
        class Own : FullSlot(), IGappedTextSlot { override var IGappedTextSlot.Slot: String? = "own" }
        class Overriding : GappedSlot(), IGappedTextSlot { override var Slot: String? = "overriding" }
        func Show(s: ITextSlot) { s.Slot = "a"; Print(s.Slot) }
        func Show(s: IGappedTextSlot) { s.Slot = null; Print(s.Slot) }
        func Main() {
            Show(Full() as ITextSlot)
            Print((Full() as IGappedTextSource).Slot)
            Show(Gapped() as IGappedTextSlot)
            let gapped = Gapped()
            (gapped as ITextSink).Slot = "d"
            Print(gapped.Slot)
            Show(Lenient() as ITextSlot)
            Show(Lenient() as IGappedTextSlot)
            let maybe = Maybe()
            Show(maybe as IGappedTextSlot)
            Print(maybe.Slot ?? "maybe")
            Show(Setter() as IGappedTextSlot)
            Show(MaybeOf() as IGappedTextSlot)
            Show(Unmarked() as IGappedTextSlot)
            Show(FullOf() as ITextSlot)
            Show(GappedOf() as IGappedTextSlot)
            let strict = Strict()
            (strict as ITextSink).Slot = "b"
            (Sink() as IGappedTextSink).Slot = null
            Print(strict.Slot)
            let table = Table() as ITextTable
            table[0] = "c"
            Print("${table[0]} ${(GappedCells() as IGappedTextTable)[0]}")
            let own = Own()
            Show(own as IGappedTextSlot)
            Print(own.Slot)
            Show(Overriding() as IGappedTextSlot)
        }
        """, """
        a
        full
        null
        d
        a
        lenient
        null
        maybe
        null
        null
        null
        a
        null
        b
        c null
        null
        full
        null

        """, WithLibrary);
}

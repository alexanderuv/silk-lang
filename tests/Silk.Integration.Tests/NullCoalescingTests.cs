using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// <c>??</c> (rules 7.6 and 7.7) and conditionals with a branch that may be null (rule 5.9.2) in the places that have IL of
/// their own, and with the types whose conversions do.
/// </summary>
public sealed class NullCoalescingTests
{
    [Fact]
    public Task Coalesce_WorksWhereverAValueIsWritten() => AssertRunsAsync("""
        struct P(var X: Int) { mutating func Add(n: Int): Int { X += n; return X } }
        open class Base(let N: Int)
        class Derived(let Source: Int?) : Base(Source ?? 1) {
            let Initial: Int = Source ?? 2
            var Late: String?
            init { Late = Source?.ToString() ?? "none" }
        }
        class Holder(var Item: P, var Name: String?)

        let top: Int = Make(0) ?? 3
        func Make(n: Int): Int? { return n > 0 ? n : null }
        func Three(a: Int, b: Int, c: Int): String = "$a$b$c"
        func Leaves(n: Int?, leave: Bool): Int {
            let v = 10 * (n ?? (if leave { return 7 } else { 1 }))
            return v
        }

        func Main() {
            Print("$top ${Derived(5).N} ${Derived(null).N} ${Derived(null).Initial} ${Derived(null).Late} ${Derived(6).Late}")
            Print("${Leaves(null, true)} ${Leaves(2, true)} ${Leaves(null, false)}")
            Print(Three(1 + (Make(0) ?? 1), c: Make(5) ?? 6, b: (Make(0) ?? Make(0)) ?? 4))
            let holder = Holder(P(1), null)
            holder.Item.X += Make(0) ?? 4
            Print("${holder.Item.Add(Make(0) ?? 5)} ${holder.Item.X}")
            holder.Name = holder.Name ?? "a"
            Print(holder.Name)
            Print((holder.Name ?? "b") + (holder.Name?.ToUpper() ?? "c"))

            // A mutating method runs on a copy.
            let p: P? = P(1)
            let copy = p ?? P(9)
            Print("${copy.X} ${"abc".Substring(Make(0) ?? 1, Make(2) ?? 1)}")
            var left = Make(3)
            var steps = 0
            while (left ?? 0) > 0 {
                steps += left ?? 100
                left = left == 1 ? null : (left ?? 0) - 1
            }
            Print(steps)
            for i in (Make(0) ?? 1)...(Make(2) ?? 5) { Print(i) }
            Print(when Make(0) ?? 4 { 4 -> "four"; else -> "other" })
        }
        """,
        """
        3 5 1 2 none 6
        7 20 10
        245
        10 10
        a
        aA
        1 bc
        6
        1
        2
        four

        """);

    /// <summary>
    /// The branches meet as one type in IL, also where a struct becomes an object or an interface.
    /// </summary>
    [Fact]
    public Task ValuesOfDifferentTypes_AreConverted() => AssertRunsAsync("""
        interface Shape { func Area(): Int }
        struct Tile(let Side: Int) : Shape { override func Area(): Int = Side * Side }
        class Room(let Size: Int) : Shape { override func Area(): Int = Size }
        class Garden(let Size: Int) : Shape { override func Area(): Int = Size * 2 }

        func Find(n: Int): Tile? = n > 0 ? Tile(n) : null
        func FindRoom(n: Int): Room? = n > 0 ? Room(n) : null
        func FindShape(n: Int): Shape? = n > 0 ? Garden(n) : FindRoom(1)

        func Main() {
            for i in 0...1 {
                let shape: Shape = Find(i) ?? Room(7)
                let other = FindRoom(i) ?? FindShape(i)
                let third: Shape? = i == 0 ? Find(i) : FindRoom(i)
                let fourth: Shape = (i == 0 ? Find(3) : null) ?? Garden(4)
                let any: Any = Find(i) ?? "none"
                let maybe: Any? = Find(i) ?? null
                let day: Any? = i == 0 ? DayOfWeek.Friday : null
                Print("${shape.Area()} ${other?.Area()} ${third?.Area()} ${fourth.Area()} $any $maybe $day")
                let id: Guid? = i == 0 ? null : Guid.Empty
                Print((id ?? Guid.Empty) == Guid.Empty)
                let letter: Int = (i == 0 ? 'a' : null)?.CompareTo('a') ?? 9
                let number: Double = (i == 0 ? 2 : null) ?? 1.5
                let inferred = (i == 0 ? 2 : null) ?? 1.5
                Print("$letter $number $inferred")
                let person: Person? = i == 0 ? null : Person()
                Print(person?.Age ?? person?.Height ?? -1)
            }
        }
        """,
        """
        7 1 null 9 none null Friday
        true
        0 2 2
        -1
        1 1 1 8 Tile(Side=1) Tile(Side=1) null
        true
        9 1.5 1.5
        36

        """, WithLibrary);
}

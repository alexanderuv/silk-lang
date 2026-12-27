using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Assignments to a safe call, <c>a?.B = v</c> and <c>a?[i] = v</c> (rule 6.9.3.1), with a jump in them, in code that creates an
/// object, and to the members of .NET types.
/// </summary>
public sealed class SafeAssignmentTests
{
    [Fact]
    public Task JumpInASafeAssignment_LeavesOnlyWhereItRuns() => AssertRunsAsync("""
        class Box(var Count: Int, var Next: Box?)

        func Value(x: Int?, box: Box?): Int { box?.Count = x ?? return -1; return box?.Count ?? -2 }
        func Add(x: Int?, box: Box?): Int { box?.Count += 2 * (x ?? return -1); return box?.Count ?? -2 }
        func Always(box: Box?): Int { box?.Count = if true { return 1 } else { return 2 }; return 3 }
        func Loop(x: Int?, text: String?): String {
            let letters = text?.ToCharArray()
            var n = 0
            while n < 3 {
                n++
                letters?[x ?? break] = 'z'
                letters?[0] = n == 2 ? 'q' : x == 1 ? 'c' : continue
            }
            return "$n ${letters == null ? "none" : String(letters!!)}"
        }
        func Chain(a: Box?, b: Box?) { a?.Next?.Count = b?.Next?.Count ?? return; Print("after") }
        func Out(box: Box?, text: String): Int { var n = 0; box?.Next = Int.TryParse(text, &n) ? null : box; return n }

        func Main() {
            let box: Box? = Box(5, Box(6, null))
            Print("${Value(1, box)} ${Value(null, box)} ${Value(null, null)} ${Value(3, null)}")
            Print("${Add(1, box)} ${Add(null, box)} ${Add(null, null)}")
            Print("${Always(box)} ${Always(null)}")
            Print("${Loop(1, "abc")}, ${Loop(null, "abc")}, ${Loop(null, null)}, ${Loop(0, "abc")}")
            Chain(box, box)
            Chain(box, null)
            Chain(null, null)
            Print("${Out(box, "12")} ${box?.Next == null} ${Out(null, "13")}")
        }
        """,
        """
        1 -1 -2 -2
        3 -1 -2
        1 3
        3 czc, 1 abc, 3 none, 3 zbc
        after
        after
        12 true 0

        """);

    [Fact]
    public Task SafeAssignment_WorksWhereAnObjectIsCreatedAndAtTheTopLevel() => AssertRunsAsync("""
        open class Box(var Count: Int, var Next: Box?) {
            protected open var Text: String = "text"
            func Show() = "$Count $Text"
        }
        class Built(let Other: Box?) : Box(1, Other) {
            let Late: Int
            init { Next?.Count = 40; Other?.Count += 2; Late = Other?.Count ?? -1; Next?.Next = Box(Late, null) }
            func Change(other: Built?) { other?.Text += "s"; other?.Next?.Count = 0 }
        }
        struct Holder(let Item: Box?) {
            func Set(n: Int) { Item?.Count = n }
        }
        var top: Box? = Box(0, null)

        func Main() {
            let built = Built(Box(1, null))
            Print("${built.Late} ${built.Next?.Next?.Show()} ${Built(null).Late}")
            built.Change(built)
            built.Change(null)
            Print("${built.Show()} ${built.Next?.Count}")
            Holder(top).Set(4)
            Holder(null).Set(5)
            top?.Next = top
            top?.Next?.Next?.Count += 1
            Print(top?.Show())
        }
        """, "42 42 text -1\n1 texts 0\n5 text\n");

    [Fact]
    public Task SafeAssignment_ToADotNetMember_UsesItsSetter() => AssertRunsAsync("""
        func Next(n: Int): Int { Print("next $n"); return n }

        func Main() {
            let person: Person? = Person()
            let nobody: Person? = null
            person?.Title = "Prof"
            person?.Score += Next(1)
            person?.Alias = "Al"
            nobody?.Score += Next(2)
            Print("${person?.Title} ${person?.Score} ${person?.Alias}")
            person?.Alias = null
            person?.Nickname = null
            Print("${person?.Alias} ${person?.Nickname}")

            let grid: Grid? = Grid()
            let noGrid: Grid? = null
            grid?[Next(3), Next(4)] = Next(5)
            grid?[Next(6), 7] += Next(8)
            grid?["x"] += "y"
            grid?[true] = 9
            noGrid?[Next(10), Next(11)] = Next(12)
            noGrid?[Next(13), Next(14)] += Next(15)
            let optional: OptionalIndexer? = OptionalIndexer()
            optional?[1] = "a"
            optional?[2, "b"] += "c"

            // A setter that does not change its struct can be used on one in a nullable (rule 4.4).
            let spot: Spot? = Spot(1)
            spot?.Last = 6
            spot?.Last += 1
            Print(spot?.Last)
            let spots: SpotIndexer? = SpotIndexer()
            spots?[2] = Spot(3)
            spots?.Cells = Cells()

            let numbers = Same("a")?.Length == 1 ? Arrays.Numbers() : null
            numbers?[Next(0)] += Next(41)
            numbers?[2] *= 3
            Print("${numbers?[0]} ${numbers?[2]}")
        }
        func Same(text: String?): String? = text
        """,
        """
        next 1
        Prof 8 Al
        null null
        next 3
        next 4
        next 5
        set 3,4 = 5
        next 6
        get 6,7
        next 8
        set 6,7 = 75
        set x = <x>y
        set True = 9
        1 none = a
        2 b = 2 bc
        7
        set 2 = 3
        next 0
        next 41
        42 9

        """, WithLibrary);

    [Fact]
    public void DotNetMemberThatCannotBeAssigned_GivesTheErrorOfADot() => AssertDiagnostics(WithLibrary, """
        func F(settings: Settings?, spot: Spot?, other: Spot?, limits: Restricted?, cells: Cells?) {
            settings?.Size = 1
            spot?.Start = 1
            spot?.X = 1
            spot!!.Y += 1
            limits?[true] = 1
            cells?[0] = 1
            cells?[0]++
            limits?[1]++
            Int.TryParse("1", &other!!.X)
        }
        func G(person: Person?) {
            person?.Alias += "a"
            person?.Title = null
            person?.Title = person?.Alias
        }
        func Main() { }
        """,
        "SILK2085 2:15: Cannot assign to 'Settings.Size' because it can only be set while the object is created",
        "SILK2085 3:11: Cannot assign to 'Spot.Start' because it is a read-only field",
        "SILK2360 4:5: Cannot change 'spot' in place because its type 'Spot?' is nullable; copy its value to a 'var' with '!!' or after a null check, and change the copy",
        "SILK2360 5:5: Cannot change 'spot' in place because its type 'Spot?' is nullable; copy its value to a 'var' with '!!' or after a null check, and change the copy",
        "SILK2085 6:11: Cannot assign to 'Restricted.subscript' because its setter is protected",
        "SILK2360 7:5: Cannot change 'cells' in place because its type 'Cells?' is nullable; copy its value to a 'var' with '!!' or after a null check, and change the copy",
        "SILK2360 8:5: Cannot change 'cells' in place because its type 'Cells?' is nullable; copy its value to a 'var' with '!!' or after a null check, and change the copy",
        "SILK2086 9:11: Cannot read 'Restricted.subscript' because it has no getter",
        "SILK2360 10:24: Cannot change 'other' in place because its type 'Spot?' is nullable; copy its value to a 'var' with '!!' or after a null check, and change the copy",
        "SILK2020 13:19: Operator '+=' cannot be applied to operands of type 'String?' and 'String'",
        "SILK2353 14:21: 'null' cannot be converted to 'String'; only a nullable type can hold it",
        "SILK2009 15:21: Cannot convert type 'String?' to 'String'");
}

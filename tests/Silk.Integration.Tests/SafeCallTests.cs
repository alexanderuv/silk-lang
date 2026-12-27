using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Safe calls <c>a?.b</c> and <c>a?[i]</c> (rules 7.4 and 7.5) in the places that have IL of their own, and on .NET types.
/// </summary>
public sealed class SafeCallTests
{
    [Fact]
    public Task SafeCall_WorksWhereverAValueIsWritten() => AssertRunsAsync("""
        struct Shown(let Value: Any?)
        struct P(var X: Int, let Label: String?) {
            func Plus(n: Int): Int = X + n
            mutating func Set(n: Int?): Int? { X += 1; return n }
        }
        open class Base(let N: Int?)
        class Derived(let Source: P?) : Base(Source?.X) {
            let Initial: Int? = Source?.X
            var Late: String?
            init { Late = Source?.Label }
        }
        class Holder(var Item: P)

        let top: Int? = Make(3)?.X
        func Make(n: Int): P? { return n > 0 ? P(n, "p$n") : null }
        func Default(n: Int? = Make(4)?.X): Int? = n
        func Leaves(p: P?, leave: Bool): Int {
            let v: Int
            let sum = p?.Plus(if leave { return 7 } else { 1 })
            v = 2
            return v
        }

        func Main() {
            Print(Shown(top))
            Print(Shown(Default()))
            Print(Shown(Default(Make(0)?.X)))
            let derived: Derived? = Derived(Make(5))
            Print("${Shown(derived?.N)} ${Shown(derived?.Initial)} ${Shown(derived?.Late)}")
            let empty: Derived? = Derived(null)
            Print("${Shown(empty?.N)} ${Shown(empty?.Initial)} ${Shown(empty?.Late)}")
            Print("${Leaves(null, true)} ${Leaves(Make(1), true)} ${Leaves(Make(1), false)}")

            // The argument runs before the struct in the property is copied, changed and stored back.
            let holder = Holder(P(1, null))
            Print("${Shown(holder.Item.Set(Make(9)?.X))} ${holder.Item.X}")
            Print(Shown(Make(Make(0)?.X == null ? 1 : 0)?.Plus(1)))
            Print("${Make(2)?.X == 2} ${Make(0)?.Label == null} ${Make(2)?.Label == "p2"} ${Make(0)?.X != Make(0)?.Plus(1)}")
        }
        """,
        """
        Shown(Value=3)
        Shown(Value=4)
        Shown(Value=null)
        Shown(Value=5) Shown(Value=5) Shown(Value=p5)
        Shown(Value=null) Shown(Value=null) Shown(Value=null)
        2 7 2
        Shown(Value=9) 2
        Shown(Value=2)
        true true true false

        """);

    [Fact]
    public Task SafeCall_OnADotNetType_UsesItsMember() => AssertRunsAsync("""
        struct Shown(let Value: Any?)
        func Show(value: Any?) { Print(Shown(value)) }

        func Main() {
            let person: Person? = Person()
            let nobody: Person? = null
            Show(person?.Age)
            Show(person?.Title)
            Show(person?.Height)
            Show(nobody?.Age)
            Show(nobody?.Title)
            Show(nobody?.Height)

            let n: Int? = 4
            let id: Guid? = Guid.Empty
            let letter: Char? = 'x'
            let small: UInt8? = 200
            Show(n?.GetType())
            Show(id?.ToString("N"))
            Show(letter?.CompareTo('a'))
            Show(small?.ToInt8())

            // A method that changes the struct does so in a copy, as on a 'let'.
            var counter: Counter? = Counter(1)
            Show(counter?.Next())
            Show(counter?.Next())
            Show(counter?.Sum(second: 3, first: 2))
        }
        """,
        """
        Shown(Value=36)
        Shown(Value=Dr)
        Shown(Value=null)
        Shown(Value=null)
        Shown(Value=null)
        Shown(Value=null)
        Shown(Value=System.Int32)
        Shown(Value=00000000000000000000000000000000)
        Shown(Value=23)
        Shown(Value=-56)
        Shown(Value=2)
        Shown(Value=2)
        Shown(Value=123)

        """, WithLibrary);

    // What .NET says about null is not read yet, so such a member has no value here either.
    [Fact]
    public void SafeCallOfADotNetMemberThatMayBeNull_IsNotYetSupported() => AssertDiagnostics(WithLibrary, """
        func F(person: Person?) {
            let name = person?.Nickname
            let found = person?.Find("a")
            person?.Find("a")
        }
        func Main() { }
        """,
        "SILK2089 2:24: 'Person.Nickname' may return null, and nullable values are not yet supported by the compiler",
        "SILK2089 3:25: 'Person.Find' may return null, and nullable values are not yet supported by the compiler");

    [Fact]
    public Task SafeSubscript_OnADotNetType_UsesItsIndexer() => AssertRunsAsync("""
        func Next(n: Int): Int { Print("index $n"); return n }
        func Same(text: String?): String? = text

        func Main() {
            let one: OptionalIndexer? = OptionalIndexer()
            let none: OptionalIndexer? = null
            Print(one?[Next(1)])
            Print(one?[Next(2), "x"])
            Print(one?[true]?.ToLong())
            Print(none?[Next(4)])
            Print(none?[Next(5), "x"])

            // The value in the '?' is copied, so an indexer that changes its struct changes the copy.
            let cells: Cells? = Cells()
            Print(cells?[1] == cells?[1])
            let spots: SpotIndexer? = SpotIndexer()
            Print(spots?["abc"]?.ToString() == null)
            let words = Same("a b")?.Split(" ")
            Print(words?[words?[0]?.Length == 1 ? 1 : 0])
        }
        """,
        """
        index 1
        1 none
        index 2
        2 x
        108
        null
        null
        true
        false
        b

        """, WithLibrary);

    [Fact]
    public Task DiscardedResultOfADotNetMember_MayBeNull() => AssertRunsAsync("""
        func Main() {
            let person: Person? = Person()
            person?.Find("a")
            person?.Nickname
            Print("done")
        }
        """, "find a\ndone\n", WithLibrary);

    [Fact]
    public Task ArgumentsThatJumpInAChain_LeaveOnlyWhereTheyRun() => AssertRunsAsync("""
        class Box(let Text: String?) { func This(): Box = self }
        func Last(box: Box?, text: String?): Int {
            let n: Int
            let letter = box?.This()?.Text?.PadLeft(if text == null { return -1 } else { n = 2; n })?[if text == "x" { return -2 } else { 0 }]
            return letter == null ? 0 : 1
        }

        func Main() {
            let box: Box? = Box("t")
            Print("${Last(box, null)} ${Last(box, "x")} ${Last(box, "y")} ${Last(Box(null), null)} ${Last(null, null)}")
        }
        """, "-1 -2 1 0 0\n");

    [Fact]
    public Task ChainOfAThousandLinks_Runs()
    {
        var links = string.Concat(Enumerable.Repeat("?.Next()", 1_000));
        return AssertRunsAsync($$"""
            class Node(let Left: Int) { func Next(): Node? = Left == 0 ? null : Node(Left - 1) }
            func Main() {
                let node: Node? = Node(1_000)
                Print(node{{links}}?.Left)
                Print(node{{links}}?.Next()?.Left)
            }
            """, "0\nnull\n");
    }
}

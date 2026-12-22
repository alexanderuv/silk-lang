using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Classes and structs declared in the body of a class, and what the names in that body mean
/// (rules 4.6.6 and 4.17.7).
/// </summary>
public sealed class NestedTypeTests
{
    [Fact]
    public Task NestedClass_IsNamedByItselfInsideAndThroughItsClassOutside() => AssertRunsAsync("""
        class Outer(let Name: String) {
            class Inner(let Count: Int) {
                func More(by: Int): Inner = Inner(Count + by)
            }
            func Make(): Inner = Inner(1)
            func Twice(inner: Inner): Outer.Inner {
                let result: Inner = Outer.Inner(inner.Count * 2)
                return result
            }
        }
        func Describe(inner: Outer.Inner): String = "inner ${inner.Count}"
        func Main() {
            let inner: Outer.Inner = Outer.Inner(2)
            let outer = Outer("o")
            Print(Describe(inner.More(3)))
            Print(Describe(outer.Make()))
            Print(Describe(outer.Twice(inner)))
        }
        """, "inner 5\ninner 1\ninner 4\n");

    [Fact]
    public Task NestedStruct_IsAValueLikeAnyOther() => AssertRunsAsync("""
        class Path(var Start: Path.Point) {
            struct Point(var X: Int, let Y: Int = 0) {
                mutating func Move(by: Int) { X += by }
            }
            func Origin(): Point = Point(0)
        }
        func Main() {
            var point = Path.Point(1, 2)
            let path = Path(point)
            point.Move(5)
            path.Start.X = 9
            Print("$point ${path.Start} ${path.Origin()}")
            Print(point.Copy(X: 1) == Path.Point(1, 2))
        }
        """, "Point(X=6, Y=2) Point(X=9, Y=2) Point(X=0, Y=0)\ntrue\n");

    [Fact]
    public Task TypesNestedAtAnyDepth_AreFoundFromTheInsideOut() => AssertRunsAsync("""
        class A {
            class Leaf { func Text(): String = "A.Leaf" }
            class B {
                class C(let N: Int = 3) {
                    struct D(let Text: String)
                    func Leafs(): String = "${Leaf().Text()} ${D("d").Text} ${B().Other().Text} ${A.B.C.D("full")}"
                }
                func Other(): C.D = C.D("other")
            }
            func Deep(c: B.C): B.C.D = B.C.D("${c.N}")
        }
        func Main() {
            let c: A.B.C = A.B.C()
            Print(c.Leafs())
            Print(A().Deep(c))
        }
        """, "A.Leaf d other D(Text=full)\nD(Text=3)\n");

    [Fact]
    public Task NamesOfTheTypes_InTheirNamespace_AreThoseOfDotNet() => AssertRunsAsync("""
        namespace My.App
        class A
        class Outer {
            class Inner { class Deep }
            struct Value(let N: Int)
        }
        func Main() {
            let inner: My.App.Outer.Inner = My.App.Outer.Inner()
            Print(A())
            Print("$inner ${My.App.Outer.Inner.Deep().GetType()}")
            Print(Outer.Value(1).GetType())
        }
        """, "My.App.A\nMy.App.Outer+Inner My.App.Outer+Inner+Deep\nMy.App.Outer+Value\n");

    [Fact]
    public Task NestedType_WinsInTheBody_AndTheTopLevelOneInTheHeader() => AssertRunsAsync("""
        class Inner(let Text: String)
        class Outer(let Top: Inner, let Own: Outer.Inner = Outer.Inner(7), let Other: Inner = Inner("default")) {
            class Inner(let N: Int)
            let Made: Inner = Inner(8)
            func Sum(inner: Inner): Int = Own.N + Made.N + inner.N
        }
        func Main() {
            let outer = Outer(Inner("top"))
            Print("${outer.Top.Text} ${outer.Other.Text} ${outer.Sum(Outer.Inner(1))}")
        }
        """, "top default 16\n");

    [Fact]
    public Task UnqualifiedCall_TakesTheFirstLevelWithAFittingCandidate() => AssertRunsAsync("""
        func Tag(value: Any): String = "function"
        func Item(text: String): String = "function $text"
        class Item(let Wide: Double, let Wider: Double)
        class Shelf {
            class Item(let N: Int) { func Text(): String = "Shelf.Item $N" }
            class Label {
                func Print(value: Int) { Print("method $value") }
                func Tag(value: Int): String = "method"
                func Show() {
                    Print(1)
                    Print("x")
                    let Tag = 2
                    Print(Tag(Tag) + " " + Tag("a"))
                    Print(Item(3).Text())
                    Print(Item("b"))
                }
            }
        }
        func Main() { Shelf.Label().Show() }
        """, "method 1\nx\nmethod function\nShelf.Item 3\nfunction b\n");

    [Fact]
    public Task FunctionsAndConstructorsOfOneName_FormOneOverloadSet() => AssertRunsAsync("""
        func Person(id: Int): String = "person number $id"
        class Person(let Name: String, let Age: Int = 1) {
            func Friend(): Person = Person("friend of $Name")
            func Number(): String = Person(7)
        }
        func Main() {
            Print(Person(4))
            Print(Person("Ann").Friend().Name)
            Print(Person("Ann", 2).Number())
        }
        """, "person number 4\nfriend of Ann\nperson number 7\n");

    [Fact]
    public Task NestedObject_ReachesAnObjectOfTheClassAroundItThatItIsGiven() => AssertRunsAsync("""
        class Counter(var Count: Int) {
            class Step(let Owner: Counter, let By: Int = 1) {
                func Take(): Step { Owner.Count += By; Owner.Log("+$By"); return self }
            }
            func Log(text: String) { Print("$text -> $Count") }
            func Next(): Step = Step(self, 2)
        }
        func Main() {
            let counter = Counter(1)
            counter.Next().Take().Take()
            Counter.Step(counter).Take()
        }
        """, "+2 -> 3\n+2 -> 5\n+1 -> 6\n");

    [Fact]
    public Task ImportedNestedType_IsNamedByItsSimpleNameOrAlias() => AssertRunsAsync("""
        namespace Shop
        import Shop.Cart.Item
        import Shop.Cart.Item.Price as Cost
        class Cart {
            class Item(let Cost: Cart.Item.Price) { struct Price(let Cents: Int) }
        }
        func Main() {
            let item: Item = Item(Cost(5))
            Print("$item ${item.Cost}")
        }
        """, "Shop.Cart+Item Price(Cents=5)\n");
}

using Silk.Testing;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// <c>Equals</c> and <c>System.IComparable.CompareTo</c> that a program declares (rules 4.4.6, 4.9.6 and 5.5.4), beyond the
/// fixture <c>overridden-equality.silk</c>: when they run, and with base classes and interfaces of .NET and Silk.
/// </summary>
public sealed class EqualsOverrideTests
{
    /// <summary>
    /// Each operand runs once, the left one first, and its <c>Equals</c> only if neither is null.
    /// </summary>
    [Theory]
    [InlineData("class")]
    [InlineData("struct")]
    public Task Equals_RunsOnTheLeftOperand_IfNeitherIsNull(string kind) => AssertRunsAsync($$"""
        {{kind}} Item(let Id: Int) {
            override func Equals(other: Any?): Bool { Print("$Id.Equals"); return true }
            override func GetHashCode(): Int = 0
        }
        func Get(id: Int): Item { Print("get $id"); return Item(id) }
        func Find(id: Int): Item? { Print("find $id"); return id == 0 ? null : Item(id) }
        func Main() {
            Print(Get(1) == Get(2))
            Print(Find(3) != Find(4))
            Print("${Find(0) == Get(5)} ${Get(6) == Find(0)} ${Find(0) == Find(0)} ${Find(7) == null} ${null != Find(8)}")
        }
        """, """
        get 1
        get 2
        1.Equals
        true
        find 3
        find 4
        3.Equals
        false
        find 0
        get 5
        get 6
        find 0
        find 0
        find 0
        find 7
        find 8
        false false true false true

        """);

    /// <summary>
    /// An object is not taken to equal itself, as <c>Object.Equals</c> with two operands does, unless its <c>Equals</c> says so.
    /// </summary>
    [Fact]
    public Task Equals_RunsAlsoIfBothOperandsAreOneObject() => AssertRunsAsync("""
        class Reading(let Value: Double) {
            override func Equals(other: Any?): Bool = other is Reading && Value == other.Value
            override func GetHashCode(): Int = 0
        }
        func Main() {
            let broken = Reading(Double.NaN)
            let any: Any = broken
            Print("${broken == broken} ${broken != broken} ${any == broken} ${broken === broken}")
        }
        """, "false true false true\n");

    [Fact]
    public Task Override_IsInheritedAndCalledOnSuper() => AssertRunsAsync("""
        open class Base(let N: Int) {
            override func Equals(other: Any?): Bool = other == N
            override func GetHashCode(): Int = N
        }
        class Plain(n: Int) : Base(n)
        class Strict(n: Int, let Open: Bool) : Base(n) {
            override func Equals(other: Any?): Bool = Open && super.Equals(other)
            override func GetHashCode(): Int = super.GetHashCode() + 1
        }
        abstract class Shape {
            abstract override func Equals(other: Any?): Bool
            abstract override func GetHashCode(): Int
        }
        class Square(let Side: Int) : Shape() {
            override func Equals(other: Any?) = other == Side
            override func GetHashCode() = Side
        }
        func Same(a: Shape, b: Shape) = a == b
        func Main() {
            Print("${Plain(1) == Plain(1)} ${Plain(1) == Base(1)} ${Plain(1) == Plain(2)}")
            Print("${Strict(1, true) == Base(1)} ${Strict(1, false) == Base(1)} ${Strict(1, true).GetHashCode()}")
            Print("${Same(Square(2), Square(2))} ${Same(Square(2), Square(3))}")
        }
        """, "true true false\ntrue false 2\ntrue false\n");

    /// <summary>
    /// The method of a .NET base class may say nothing about null, and the one that <c>==</c> calls is that of
    /// <c>IEquatable</c> where the wider type implements that for itself (rule 5.5.4).
    /// </summary>
    [Fact]
    public Task Override_InASubclassOfADotNetClass_IsCalled() => AssertRunsAsync("""
        class Token(n: Int, let Text: String) : Weighed(n), IMatches {
            override func Equals(other: Any?): Bool = other == Text
            override func GetHashCode(): Int = Text.Length
        }
        class Gold(n: Int) : Coin(n) {
            override func Equals(other: Any?): Bool { Print("Gold"); return false }
            override func GetHashCode(): Int = 1
        }
        class Failure(message: String) : Exception(message) {
            override func Equals(other: Any?): Bool = other == Message
            override func GetHashCode(): Int = 1
        }
        class Ranked(n: Int) : Weighed(n), IComparable
        class Last(n: Int) : Weighed(n), IComparable {
            override func CompareTo(other: Any?): Int = 9
            override func Equals(left: Any?, right: Any?): Bool = left == right
        }
        func Main() {
            Print("${Token(1, "a") == Token(2, "a")} ${Token(1, "a") == Token(1, "b")} ${Weighed(1) == Token(1, "b")}")
            Print((Token(1, "a") as IMatches).Equals(Token(2, "a")))
            Print(Gold(1) == Gold(1))
            let coin: Coin = Gold(1)
            Print(coin == Gold(1))
            Print("${Failure("a") == Failure("a")} ${Failure("a") == Failure("b")}")
            Print((Ranked(5) as IComparable).CompareTo(Ranked(3)))
            let last: Weighed = Last(1)
            Print("${last.CompareTo(last)} ${(last as IComparable).CompareTo(last)} ${last.Equals(1, 1)}")
        }
        """, "true false true\ntrue\nGold\nfalse\nEquals(Coin)\ntrue\ntrue false\n2\n9 9 true\n", WithLibrary);

    [Fact]
    public Task CompareTo_IsImplementedInEveryWay() => AssertRunsAsync("""
        interface Ranked : IComparable {
            let Rank: Int
            override func CompareTo(other: Any?): Int = other == Rank ? 0 : 1
        }
        struct ByDefault(override let Rank: Int) : Ranked
        class Explicit(let N: Int) : IComparable { override func IComparable.CompareTo(other: Any?): Int = N }
        open class Base(let N: Int) { open func CompareTo(other: Any?): Int = N }
        class Inheriting(n: Int) : Base(n), IComparable
        abstract class Open : IComparable
        class Closed : Open() { override func CompareTo(other: Any?): Int = other == null ? 4 : 5 }
        func Compare(a: IComparable, b: Any?): Int = b == null ? a.CompareTo(null) : a.CompareTo(1)
        func Main() {
            Print("${Compare(ByDefault(1), null)} ${Compare(ByDefault(1), 1)} ${Compare(Explicit(2), 1)} ${Compare(Inheriting(3), 1)}")
            Print("${Compare(Closed(), null)} ${Compare(Closed(), 1)}")
        }
        """, "1 0 2 3\n4 5\n");

    /// <summary>
    /// A type of a Silk assembly has the <c>Equals</c> that it declares, and its subclasses can override that again.
    /// </summary>
    [Fact]
    public async Task Override_OfAnotherAssembly_IsCalledAndOverridden()
    {
        using var library = new SilkLibrary("Lib", """
            namespace Lib
            public open class Key(let N: Int) {
                override func Equals(other: Any?): Bool = other == N
                override func GetHashCode(): Int = N
            }
            public struct Tag(let N: Int, let Label: String) {
                override func Equals(other: Any?): Bool = other == N
                override func GetHashCode(): Int = N
            }
            func Main() { }
            """);

        await AssertRunsAsync("""
            import Lib
            class Never(n: Int) : Key(n) {
                override func Equals(other: Any?): Bool = false
                override func GetHashCode(): Int = 0
            }
            struct Holder(let Item: Tag)
            func Main() {
                Print("${Key(1) == Key(1)} ${Key(1) == Key(2)} ${Never(1) == Key(1)} ${Key(1) == Never(1)}")
                Print("${Tag(1, "a") == Tag(1, "b")} ${Holder(Tag(1, "a")) == Holder(Tag(1, "b"))} ${Tag(1, "a").Equals(null)}")
            }
            """, "true false false false\ntrue true false\n", library.Options);
    }

    [Fact]
    public void Override_ThatDotNetDoesNotAllow_IsReported() => AssertDiagnostics(
        WithLibrary,
        """
        class A : Settled() { override func Equals(other: Any?): Bool = true; override func GetHashCode(): Int = 1 }
        class B(n: Int) : Weighed(n) { override func Equals(other: Any?): Bool = true }
        class C(n: Int) : Weighed(n) { override func Equals(other: Any): Bool = true; override func GetHashCode(): Int = 1 }
        func Main() { }
        """,
        "SILK2196 1:37: Cannot override 'Settled.Equals' because it is marked 'final'",
        "SILK2358 2:46: 'B' overrides 'Equals' but not 'GetHashCode'; equal values must have equal hash codes",
        "SILK2125 3:46: 'Equals(Any)' overrides nothing; 'Weighed' declares 'Equals(Any?)'");

    /// <summary>
    /// .NET cannot tell methods apart that differ only in what may be null, so an override is compared with the closest one, and
    /// implementing the interface again cannot hide that (rule 4.9.1).
    /// </summary>
    [Theory]
    [InlineData("class B(n: Int) : Weighed(n), IComparable { override func CompareTo(other: Any): Int = 2 }", 1, 59, "Any", "Weighed", "Any?")]
    [InlineData("open class A : IComparable { final override func CompareTo(other: Any?): Int = 1 }\nclass B : A(), IComparable { override func CompareTo(other: Any): Int = 2 }", 2, 44, "Any", "A", "Any?")]
    [InlineData("open class A(n: Int) : Weighed(n) { final override func CompareTo(other: Any?): Int = 1 }\nclass B(n: Int) : A(n) { override func CompareTo(other: Any): Int = 2 }", 2, 40, "Any", "A", "Any?")]
    [InlineData("class B : Ranking(), IComparable { override func CompareTo(other: Any?): Int = 2 }", 1, 50, "Any?", "Ranking", "Any")]
    [InlineData("open class A { open func CompareTo(other: Any): Int = 1 }\nclass B : A() { override func CompareTo(other: Any?): Int = 2 }", 2, 31, "Any?", "A", "Any")]
    public void CompareTo_ThatDiffersFromAnInheritedOneInNull_IsReported(
        string classes, int line, int column, string parameter, string declaring, string declared)
        => AssertDiagnostics(
            WithLibrary,
            $"{classes}\nfunc Main() {{ }}",
            $"SILK2125 {line}:{column}: 'CompareTo({parameter})' overrides nothing; '{declaring}' declares 'CompareTo({declared})'");

    /// <summary>
    /// One that implements the interface does not override nothing, but for .NET it is the inherited one (rule 4.17.1).
    /// </summary>
    [Fact]
    public void CompareTo_BesideAnInheritedOneThatDiffersInNull_IsReported() => AssertDiagnostics(
        """
        open class A { func CompareTo(other: Any): Int = 1 }
        class B : A(), IComparable { override func CompareTo(other: Any?): Int = 2 }
        func Main() { }
        """,
        "SILK2363 2:44: Function 'A.CompareTo' is already declared; overloads cannot differ only in whether a reference type is nullable");

    /// <summary>
    /// No type can have an <c>Equals(Any)</c> beside that of <c>Any</c>, also not for an interface that asks for another type.
    /// </summary>
    [Theory]
    [InlineData("class")]
    [InlineData("struct")]
    public void EqualsOfAnInterface_WithAnotherType_IsReported(string kind)
        => AssertDiagnostics(
            WithLibrary,
            $"{kind} K : ICountsEqual {{\n    override func Equals(other: Any): Int = 1 }}\nfunc Main() {{ }}",
            "SILK2125 2:19: 'Equals(Any)' overrides nothing; 'Any' declares 'Equals(Any?)'");

    /// <summary>
    /// Every <c>Equals</c> with one <c>Any</c> takes null. Where another overload of .NET may be meant, that has to wait for its annotations.
    /// </summary>
    [Fact]
    public Task Equals_OfAnyValue_TakesNull() => AssertRunsAsync("""
        func Main() {
            let none: Any? = null
            let one: Any? = 1
            Print("${1.Equals(none)} ${1.Equals(one)} ${"a".Equals(none)} ${Object().Equals(null)} ${Guid().Equals(null)}")
        }
        """, "false true false false false\n");

    /// <summary>
    /// <c>IEquatable&lt;T&gt;.Equals</c> of a .NET class takes null, too.
    /// </summary>
    [Fact]
    public Task Equals_OfItsOwnType_TakesNull() => AssertRunsAsync("""
        func Main() {
            let coin: Coin? = Coin(1)
            let text: String? = "a"
            Print("${Coin(1).Equals(null)} ${Coin(1).Equals(coin)} ${"a".Equals(text)} ${"a".Equals(null)}")
        }
        """, "Equals(Coin)\nEquals(Coin)\nfalse true true false\n", WithLibrary);
}

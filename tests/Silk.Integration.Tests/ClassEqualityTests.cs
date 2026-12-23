using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Class objects compared with <c>===</c> and <c>==</c> (rules 5.5.4 and 5.5.6), as text
/// (section 3.8) and converted to <c>Any</c> (rule 3.5).
/// </summary>
public sealed class ClassEqualityTests
{
    private const string Person = """
        class Person(let Name: String, var Age: Int) {
            func IsMe(other: Person): Bool = self === other
            func EqualsMe(other: Person): Bool = self == other && !(self != other)
            func IsIn(value: Any): Bool = value == self
        }
        """;

    [Fact]
    public Task References_AreTheSame_OnlyForTheSameObject() => AssertRunsAsync($$"""
        {{Person}}
        func Same(a: Person, b: Person): Bool = a === b
        func Main() {
            let p = Person("a", 1)
            let q = Person("a", 1)
            var r = p
            Print("${p === r} ${p !== r} ${p === q} ${p !== q}")
            Print("${Same(p, p)} ${Same(p, q)} ${p.IsMe(r)} ${p.IsMe(q)}")
            r.Age = 2
            Print(p === r)
            r = q
            Print("${p === r} ${q === r} ${Person("a", 1) === Person("a", 1)}")
            if p !== q { Print("two objects") }
        }
        """, "true false false true\ntrue false true false\ntrue\nfalse true false\ntwo objects\n");

    [Fact]
    public Task Equality_CallsEquals_WhichComparesReferencesInASilkClass() => AssertRunsAsync($$"""
        {{Person}}
        struct Pair(let Left: Person, let Right: Any)
        func Main() {
            let p = Person("a", 1)
            let q = Person("a", 1)
            let r = p
            Print("${p == r} ${p != r} ${p == q} ${p != q}")
            Print("${p.EqualsMe(r)} ${p.EqualsMe(q)} ${p.Equals(r)} ${p.Equals(q)}")
            let any: Any = p
            Print("${any == p} ${p == any} ${any == q} ${any != q} ${p.IsIn(any)}")
            Print("${Pair(p, q) == Pair(r, q)} ${Pair(p, q) == Pair(q, q)}")
        }
        """, "true false false true\ntrue false true false\ntrue true false true true\ntrue false\n");

    [Fact]
    public Task DotNetObjects_CanBeEqualButNotTheSame() => AssertRunsAsync("""
        func Main() {
            let v = System.Version(1, 2)
            let w = System.Version(1, 2)
            let u = v
            Print("${v == w} ${v != w} ${v === w} ${v !== w} ${u === v}")
            let e: System.Exception = System.ArgumentException("x")
            let a = System.ArgumentException("x")
            Print("${e === a} ${e == a} ${a == a}")
        }
        """, "true false false true true\nfalse false true\n");

    [Fact]
    public Task When_ComparesAClassSubjectWithEquals() => AssertRunsAsync($$"""
        {{Person}}
        func Find(who: Person, p: Person, q: Person): String = when who {
            Person("a", 1) -> "new"
            p -> "p"
            q -> "q"
            else -> "nobody"
        }
        func Major(v: System.Version): Int = when v {
            System.Version(1, 0) -> 1
            System.Version(2, 0) -> 2
            else -> 0
        }
        func Main() {
            let p = Person("a", 1)
            let q = Person("a", 1)
            Print("${Find(p, p, q)} ${Find(q, p, q)} ${Find(Person("a", 1), p, q)}")
            Print("${Major(System.Version(2, 0))} ${Major(System.Version(3, 0))}")
        }
        """, "p q nobody\n2 0\n");

    [Theory]
    [InlineData("1", "1", "Int", "Int")]
    [InlineData("1.5", "1.5", "Double", "Double")]
    [InlineData("true", "true", "Bool", "Bool")]
    [InlineData("'a'", "'a'", "Char", "Char")]
    [InlineData("s", "s", "S", "S")]
    [InlineData("text", "text", "String", "String")]
    [InlineData("any", "any", "Any", "Any")]
    [InlineData("a", "any", "A", "Any")]
    [InlineData("a", "s", "A", "S")]
    [InlineData("a", "text", "A", "String")]
    [InlineData("a", "b", "A", "B")]
    [InlineData("a", "version", "A", "Version")]
    [InlineData("version", "a", "Version", "A")]
    [InlineData("a", "disposable", "A", "IDisposable")] // No class can derive from A and implement it.
    public void ReferenceEquality_OfValuesThatCannotBeOneObject_IsAnError(string left, string right, string leftType, string rightType)
    {
        foreach (var op in (ReadOnlySpan<string>)["===", "!=="])
            AssertComparisonError(left, op, right, leftType, rightType);
    }

    [Theory]
    [InlineData("a", "b", "A", "B")]
    [InlineData("a", "version", "A", "Version")]
    [InlineData("text", "a", "String", "A")]
    [InlineData("a", "s", "A", "S")]
    [InlineData("a", "1", "A", "Int")]
    [InlineData("a", "disposable", "A", "IDisposable")]
    public void Equality_OfUnrelatedTypes_IsAnError(string left, string right, string leftType, string rightType)
    {
        foreach (var op in (ReadOnlySpan<string>)["==", "!="])
            AssertComparisonError(left, op, right, leftType, rightType);
    }

    [Fact]
    public void Equality_OfArrayProperties_IsNotYetSupported() => AssertDiagnostics("""
        class C { let Parts = "a b".Split(" ") }
        func Main() {
            let c = C()
            let d = C()
            c.Parts == d.Parts
            c.Parts != d.Parts
        }
        """,
        "SILK2015 5:13: Comparing arrays with '==' is not yet supported by the compiler",
        "SILK2015 6:13: Comparing arrays with '!=' is not yet supported by the compiler");

    [Fact]
    public void When_WithAValueOfAnUnrelatedClass_IsAnError() => AssertDiagnostics("""
        class A
        class B
        func F(a: A): Int = when a {
            B() -> 1
            else -> 2
        }
        func Main() { }
        """, "SILK2020 4:5: Operator '==' cannot be applied to operands of type 'A' and 'B'");

    private static void AssertComparisonError(string left, string op, string right, string leftType, string rightType) => AssertDiagnostics($$"""
        class A
        class B
        struct S
        func F(a: A, b: B, s: S, text: String, any: Any, version: System.Version, disposable: System.IDisposable): Bool {
            return {{left}} {{op}} {{right}}
        }
        func Main() { }
        """, $"SILK2020 5:{13 + left.Length}: Operator '{op}' cannot be applied to operands of type '{leftType}' and '{rightType}'");

    [Theory]
    [InlineData("", "Person")]
    [InlineData("namespace My.App", "My.App.Person")]
    public Task TextOfAnObject_IsTheFullNameOfItsClass_WhereverItBecomesText(string @namespace, string name) => AssertRunsAsync($$"""
        {{@namespace}}
        class Person(let Name: String) {
            func Text(): String = "${self}, ${ToString()}, ${self.ToString()}"
        }
        struct Holder(let Held: Person)
        func Main() {
            let p = Person("a")
            Print(p)
            Print("$p")
            Print("" + p)
            Print(p.ToString())
            Print(p.Text())
            let any: Any = p
            Print("$any, ${any.ToString()}")
            Print(Holder(p))
        }
        """, $"{name}\n{name}\n{name}\n{name}\n{name}, {name}, {name}\n{name}, {name}\nHolder(Held={name})\n");

    [Fact]
    public Task ObjectConvertedToAny_StaysTheSameObject() => AssertRunsAsync($$"""
        {{Person}}
        class Box(var Item: Any)
        func Same(a: Any, b: Any): Bool = Any.ReferenceEquals(a, b)
        func Back(p: Person): Any = p
        func Pick(first: Bool, p: Person): Any = first ? p : "text"
        func Main() {
            let p = Person("a", 1)
            let box = Box("nothing")
            box.Item = p
            var any: Any = p
            Print("${Same(any, p)} ${Same(box.Item, p)} ${Same(Back(p), p)} ${Same(Pick(true, p), p)} ${Same(any, Person("a", 1))}")
            any = box
            Print("${Same(any, box)} ${any.GetHashCode() == box.GetHashCode()} ${any.GetType() === box.GetType()}")

            let builder = System.Text.StringBuilder("x")
            let held: Any = builder
            builder.Append("y")
            Print(held.ToString())
        }
        """, "true true true true false\ntrue true true\nxy\n");
}

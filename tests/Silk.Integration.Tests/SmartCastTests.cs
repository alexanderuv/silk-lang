using System.Reflection;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Smart casts (section 7.3) between every pair of kinds of types, each with and without <c>?</c> on both sides, beyond the
/// fixture <c>smart-casts.silk</c>.
/// </summary>
public sealed class SmartCastTests
{
    /// <summary>The values that are tested, each with its type first and then the supertypes of that.</summary>
    private static readonly (string Value, string[] Types)[] Values =
    [
        ("Hound()", ["Hound", "Animal", "Loud", "Any"]),
        ("Cat()", ["Cat", "Animal", "Any"]),
        ("Point(1)", ["Point", "Loud", "Any"]),
        ("5", ["Int", "IComparable", "Any"]),
        ("true", ["Bool", "IComparable", "Any"]),
        ("\"a\"", ["String", "IComparable", "Any"]),
        ("DayOfWeek.Friday", ["DayOfWeek", "IComparable", "Any"]),
        ("Guid.Empty", ["Guid", "IComparable", "Any"]),
    ];

    private static bool IsSubtype(string type, string supertype)
        => type == supertype || supertype == "Any" || Values.Any(value => value.Types[0] == type && value.Types.Contains(supertype));

    /// <summary>
    /// What the arguments of a safe call prove or assign is read only where the call has run (rules 6.7.1 and 7.12.1).
    /// </summary>
    [Fact]
    public Task ArgumentsOfASafeCall_ProveWhereTheyHaveRun()
        => AssertRunsAsync("""
            class A(var V: Int) { func F(x: Int): A? = x > 0 ? A(V + x) : null; func G(x: Int): Int = V * x; func Q(s: String): Bool = s.Length == V }
            func Coalesced(a: A?, x: Int?): Int { a?.F(x!!) ?? return -1; return x + 1 }
            func Chained(a: A?, x: Int?): Int = a?.F(x!!)?.F(x + 1)?.G(x) ?? -1
            func Asserted(a: A?, x: Int?): Int { let b = a?.F(x!!)!!; return b.V * x }
            func Tested(a: A?, x: Int?): Int {
                if a?.F(x!!) != null { return x }
                return a?.G(x ?? 7) == 0 ? -2 : -1
            }
            func Equal(a: A?, x: Int?): Int { if a?.G(x!!) == 4 { return x }; return -1 }
            func Element(s: String?, i: Int?): String { let c = s?[i!!] ?? return "none"; return "$c${i + 1}" }
            func Condition(a: A?, v: String?): Int { if a?.Q(v ?? return -2) ?? false { return v.Length }; return -1 }
            func Chosen(a: A?, x: Int?): Int = when a?.F(x!!) { null -> 0; else -> x }
            func Looped(a: A?, x: Any?): Int { var n = 0; while a?.F(x as Int - n) != null { n += x }; return n }
            func Assigned(a: A?, x: Int?): Int { if a == null { return -1 }; a?.V = x!!; return a.V + x }

            // The receiver is never null, by its type here.
            func Always(a: A, x: Int?, c: Bool): Int { let u: Int; a?.G(if c { u = 7; 1 } else { u = 8; 2 }); a?.F(x!!); return u * 10 + x }

            func Main() {
                let a = A(2)
                Print("${Coalesced(a, 3)} ${Coalesced(a, 0)} ${Coalesced(null, null)}")
                Print("${Chained(a, 1)} ${Chained(null, null)} ${Asserted(a, 3)}")
                Print("${Tested(a, 3)} ${Tested(a, 0)} ${Tested(null, null)}")
                Print("${Equal(a, 2)} ${Equal(a, 3)} ${Equal(null, null)}")
                Print("${Element("abc", 1)} ${Element(null, null)}")
                Print("${Condition(a, "ab")} ${Condition(a, "a")} ${Condition(a, null)} ${Condition(null, null)}")
                Print("${Chosen(a, 5)} ${Chosen(a, 0)} ${Chosen(null, null)} ${Looped(a, 3)} ${Looped(null, null)}")
                Print("${Assigned(A(1), 4)} ${Assigned(null, null)} ${Always(a, 3, true)} ${Always(a, 4, false)}")
            }
            """, "4 -1 -1\n5 -1 15\n3 -2 -1\n2 -1 -1\nb2 none\n2 -1 -2 -1\n5 0 0 3 0\n8 -1 73 84\n");

    /// <summary>
    /// A smart cast relies on types that say no null and on values that stay the same. In a few cases neither is so, and nothing checks
    /// that when the value is used: a null in an array of .NET, a struct that is replaced in its object while its own member runs, and a
    /// property that is read before its constructor assigns it.
    /// </summary>
    [Theory]
    [InlineData("""
        func Main() {
            let words = "a b".Split(' ')
            System.Array.Clear(words)
            let text: String? = null
            if text == words[0] { Print("equal"); Print(text.Length) }
        }
        """, "equal\n", typeof(NullReferenceException))]
    [InlineData("""
        func Main() {
            let words = "a b".Split(' ')
            System.Array.Clear(words)
            let text: String? = null
            words[0]?.CompareTo(text!!)
            Print("not compared")
            Print(text.Length)
        }
        """, "not compared\n", typeof(NullReferenceException))]
    [InlineData("""
        interface Owner { func Show(owner: Owner); func Clear() }
        struct Item(let Name: String?) {
            func Show(owner: Owner) { if Name != null { owner.Clear(); Print("cleared"); Print(Name.Length) } }
        }
        struct Slot(var Item: Item) : Owner {
            override mutating func Show(owner: Owner) { Item.Show(owner) }
            override mutating func Clear() { Item = Item(null) }
        }
        func Main() { let slot: Owner = Slot(Item("abc")); slot.Show(slot) }
        """, "cleared\n", typeof(NullReferenceException))]
    [InlineData("""
        open class Base { var Kept: Base? = null; init { Kept = self } }
        class Late : Base {
            let Value: Any?
            init(value: Any?) : super() {
                let early = Kept
                if early is Late && early.Value is Int? { Value = value; Print("assigned"); Print(early.Value ?? 0) } else { Value = value }
            }
        }
        func Main() { Late("text") }
        """, "assigned\n", typeof(InvalidCastException))]
    public async Task ValueThatIsNotWhatASmartCastReliesOn_FailsWhereItIsUsed(string source, string output, Type exception)
    {
        var result = await RunAsync(source);

        Assert.IsType(exception, result.Exception);
        Assert.Equal(output, result.Output);
    }

    [Fact]
    public void EveryPairOfTypes_KeepsTheValue()
    {
        string[] names = [.. Values.SelectMany(static value => value.Types).Distinct()];
        var pairs = (
            from @from in names
            from to in names
            where IsSubtype(@from, to) || IsSubtype(to, @from)
            from fromMark in (string[])["", "?"]
            from toMark in (string[])["", "?"]
            select (From: @from, FromMark: fromMark, To: to, ToMark: toMark)).ToList();

        // Where the test proves that there is a value, the variable is returned as an 'Any', which null does not convert to. It
        // can still be compared with null.
        var functions = pairs.Select(static (pair, i) =>
        {
            var (from, test) = (pair.From + pair.FromMark, pair.To + pair.ToMark);
            var proved = IsSubtype(pair.From, pair.To) ? pair.From : pair.To;
            var present = pair.FromMark == "" || pair.ToMark == "" ? $"func Present{i}(x: {from}): Any = !(x is {test}){(pair.FromMark == "" ? "" : " || x == null")} ? \"no\" : x" : "";
            return $$"""
                func Ternary{{i}}(x: {{from}}): {{proved}}? = x is {{test}} ? x : null
                func Else{{i}}(x: {{from}}): Any? { let y = x; if y !is {{test}} { return null } else { let z: {{proved}}? = y; return z } }
                func Operand{{i}}(x: {{from}}): Bool = x is {{test}} && Take(x) == Take(x)
                class Held{{i}}(let Value: {{from}})
                func Property{{i}}(x: {{from}}): {{proved}}? { let held = Held{{i}}(x); if held.Value !is {{test}} { return null }; return held.Value }
                {{present}}

                """;
        });
        var values = Values.Select(static (value, i) => $"func Value{i}(): Any = {value.Value}\n");
        var source = $$"""
            interface Loud; open class Animal; class Hound : Animal(), Loud; class Cat : Animal(); struct Point(let X: Int) : Loud
            func Take(x: Any?): Any? = x
            {{string.Concat(values)}}{{string.Concat(functions)}}func Main() { }
            """;

        WithLoadedProgram(source, program =>
        {
            var checks = 0;
            foreach (var (i, (from, fromMark, to, toMark)) in pairs.Index())
            {
                for (var v = fromMark == "" ? 0 : -1; v < Values.Length; v++)
                {
                    if (v >= 0 && !Values[v].Types.Contains(from))
                        continue;

                    var value = v < 0 ? null : Call($"Value{v}");
                    var succeeds = v < 0 ? toMark != "" : Values[v].Types.Contains(to);
                    var name = $"{value ?? "null"} of type {from}{fromMark} tested for {to}{toMark}";
                    Assert.True(Equals(succeeds ? value : null, Call($"Ternary{i}", value)), name);
                    Assert.True(Equals(succeeds ? value : null, Call($"Else{i}", value)), name);
                    Assert.True(succeeds.Equals(Call($"Operand{i}", value)), name);
                    Assert.True(Equals(succeeds ? value : null, Call($"Property{i}", value)), name);
                    if (fromMark == "" || toMark == "")
                        Assert.True(Equals(succeeds ? value : "no", Call($"Present{i}", value)), name);
                    checks++;
                }
            }

            Assert.True(checks > 150, $"Only {checks} combinations were tried.");

            object? Call(string function, params object?[] arguments)
                => program.GetMethod(function, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!.Invoke(null, arguments);
        });
    }
}

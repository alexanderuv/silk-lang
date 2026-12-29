using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// A type is inferred where it is first needed, so the order of the declarations decides which body is bound inside which. It
/// must not decide what is reported.
/// </summary>
public sealed class BinderDeclarationOrderTests
{
    /// <summary>
    /// Programs with the errors that they have in every order. Each declaration is on a line of its own, and an error is written as the
    /// number of its declaration, the column there and its id, followed by the places of its notes.
    /// </summary>
    public static TheoryData<string[], string[]> Programs { get; } = new()
    {
        // The error in F says nothing about the operand.
        {
            ["func Main() { let b = 1 || F() }", "func F() = nope ? true : false"],
            ["1:25 SILK2020", "2:12 SILK2001"]
        },
        {
            ["func Main() { let b = 1 && C(2).M() }", "class C(n: Int) { func M(x: Int = nope) = true }"],
            ["1:25 SILK2020", "2:35 SILK2001"]
        },
        {
            ["func Main() { let b = 1 || P }", "let P = nope ? true : false"],
            ["1:25 SILK2020", "2:9 SILK2001"]
        },
        {
            [
                "class C { let A = 1 || F(); func F() = nope ? true : false }",
                "class D { let B = C().A || 1 }",
                "func Main() { }",
            ],
            ["1:21 SILK2020", "1:40 SILK2001"]
        },
        {
            [
                "class C { var A: Bool get() = 1 || F() set(v) { let b = 1 && G() } }",
                "func F() = nope ? true : false",
                "func G() = missing || F()",
                "func Main() { }",
            ],
            ["1:33 SILK2020", "2:12 SILK2001", "3:12 SILK2001"]
        },
        {
            [
                "func G(a: Bool = 1 || F()) { }",
                "class C(a: Bool = 1 || F()) { init(n: Int) : self(1 && F()) { } }",
                "func F() = nope ? true : false",
                "func Main() { }",
            ],
            ["1:20 SILK2020", "2:21 SILK2020", "2:53 SILK2020", "3:12 SILK2001"]
        },
        {
            [
                "class C { init { let b = 1 || F() } }",
                "struct S { func G() = 1 || F() }",
                "interface I { func H() = 1 || F() }",
                "func F() = nope ? true : false",
                "func Main() { }",
            ],
            ["1:28 SILK2020", "2:25 SILK2020", "3:28 SILK2020", "4:12 SILK2001"]
        },
        // One of the operands may be null, and the other one is bound twice.
        {
            [
                "func Main() { let x: Int? = 1; let b = x || F() }",
                "func F() = K(Z().A) ? true : false",
                "func K(n: Int) = n > 1",
                "class Z { let A = missing }",
            ],
            ["1:42 SILK2020, 1:40", "4:19 SILK2001"]
        },
        // A trial infers the types first.
        {
            [
                "func Main() { Take(c ? F() : 1) }",
                "func Take(a: String) { }",
                "func Take(a: Int) { }",
                "func F() = G() == 2 ? 1 : 2",
                "func G() = \"a\"",
            ],
            ["1:20 SILK2001", "4:16 SILK2020"]
        },
        {
            [
                "func Main() { let x: String? = \"a\"; Take(x, F()) }",
                "func Take(a: String, b: Int) { }",
                "func Take(a: Int, b: Int) { }",
                "func F() = nope ? 1 : 2",
            ],
            ["1:37 SILK2055, 1:42, 2:6, 3:6", "4:12 SILK2001"]
        },
        // A trial infers a type that the binding which is kept does not use.
        {
            [
                "interface B { func F(n: Int = 8): String; func G(n: Int = 8): String }",
                "interface J : B { override func B.F(n: Int) = \"J\"; override func B.G(n: Int) = \"J\" }",
                "open class V { func G() = \"none\" }",
                "open class X : V() { func F(n: Int) = \"${D().T()}\"; func G(n: Int) = Make(nope ? 1 : 2) }",
                "func Make(n: Int): Any = n",
                "class D : X(), J { func T() = Id(true ? self.G() : \"x\") }",
                "func Id(s: String) = s",
                "func Id(n: Int) = \"Int\"",
                "func Main() { Print(\"${D().F(1)}\") }",
            ],
            ["4:75 SILK2001"]
        },
        // H is on a cycle only through G, whose own cycle does not need H.
        {
            [
                "func F() = \"${G()} ${H()}\"",
                "func G() = \"${F()}\"",
                "func H() = \"${G()}\"",
                "func Main() { Print(H() - 1) }",
            ],
            ["1:6 SILK2028, 1:15", "2:6 SILK2028, 2:15", "3:6 SILK2028, 3:15"]
        },
        {
            [
                "func F(a: Int = G(), b: Int = nope) = b",
                "func G() = H(1) || 2",
                "func H(a: Int, b: Int = F()) = a",
                "func Main() { }",
            ],
            ["1:31 SILK2001", "1:6 SILK2053, 1:17", "2:6 SILK2028, 2:12", "3:6 SILK2053, 3:25"]
        },
        {
            [
                "let A = C().N",
                "class C { let N = B; func M() = A }",
                "let B = A + 1",
                "func Main() { Print(C().M()) }",
            ],
            ["1:5 SILK2131, 1:13", "2:15 SILK2131, 2:19", "3:5 SILK2131, 3:9"]
        },
        {
            [
                "func A() = B(C(true ? 1 : \"a\"))",
                "func B(a: String) = nope",
                "func C(a: Int) = 1",
                "func C(a: Any) = \"${A()}\"",
                "func Main() { A() }",
            ],
            ["1:6 SILK2028, 1:14", "2:21 SILK2001", "4:6 SILK2028, 4:21"]
        },
        // The types of overrides are compared once they are inferred.
        {
            [
                "open class A { open func F() = U() }",
                "class B : A() { override func F() = \"x\" }",
                "func U() = B().F().Length > 1 ? 1 : 2",
                "func V() = B().F() - 1",
                "func Main() { V() }",
            ],
            ["2:31 SILK2126, 1:26"]
        },
        {
            [
                "interface I { func F() = 1; let P: Int }",
                "class C : I { override func F() = G(); override let P = nope }",
                "class D : I { override func F() = \"a\"; override let P = C().F() }",
                "func G() = D().F() - \"a\" + D().P.Nope",
                "func Main() { Print(C().F().Nope) }",
            ],
            ["2:29 SILK2028, 2:35", "2:57 SILK2001", "3:29 SILK2126, 1:20", "3:53 SILK2131, 3:57", "4:6 SILK2028, 4:32"]
        },
        {
            [
                "open class A(let N: Int = F()) { open func G() = N }",
                "class B(n: Int) : A(H(n)) { override func G() = super.G() - \"a\" }",
                "func F() = nope",
                "func H(n: Int) = B(1).G() ? 1 : 2",
                "func Main() { B(1).N }",
            ],
            ["2:59 SILK2020", "3:12 SILK2001"]
        },
        // The trials in the body of F are not those of the operand.
        {
            [
                "func Main() { let b: Bool? = null; let r = b && Two(F(), b!!) }",
                "func Two(a: String, c: Bool) = true",
                "func F() = \"${Id(1 > 2 ? .Monday : .Friday)}\"",
                "func Id(a: String): Int = 1",
                "func Id(a: System.DayOfWeek): Int = 1",
            ],
            ["1:46 SILK2020, 1:44"]
        },
        // Only a trial infers the type of the first K. The binding that is kept uses the other one.
        {
            [
                "func Main() { let n: Bool? = true; let b = n || K(n) }",
                "func K(b: Bool) = nope ? true : false",
                "func K(b: Bool?): Bool = true",
            ],
            ["1:46 SILK2020, 1:44", "2:19 SILK2001"]
        },
        // Only a trial of its own body reads the type of the first H, so it does not depend on itself.
        {
            [
                "let V: Bool? = null",
                "func H(b: Bool) = V || H(V)",
                "func H(b: Bool?): Bool = true",
                "func Main() { }",
            ],
            ["2:21 SILK2020, 2:19"]
        },
        {
            [
                "let V: Bool? = null",
                "func H(b: Bool) = V || K(V)",
                "func K(b: Bool) = H(b)",
                "func K(b: Bool?): Bool = true",
                "func Main() { }",
            ],
            ["2:6 SILK2028, 2:24", "3:6 SILK2028, 3:19"]
        },
        {
            [
                "func F() = Take(true ? F() : 1)",
                "func Take(a: String) = 1",
                "func Take(a: Bool) = 1",
                "func Main() { F() }",
            ],
            ["1:6 SILK2028, 1:24"]
        },
        // The uses of an override whose type does not fit report nothing.
        {
            [
                "open class A { open func F(): Int = 1 }",
                "class B : A() { override func F() = \"x\"; func F(n: Int): Int = n }",
                "class E { func U() { B().F(true) }; func V() = B().F(true) }",
                "let P = B().F(true)",
                "func Main() { }",
            ],
            ["2:31 SILK2126, 1:26"]
        },
        {
            [
                "open class A { open func F(): Int = 1 }",
                "class B : A() { override func F() = \"x\"; func F(n: Int): Int = n }",
                "class C { var P = B().F(true); func set_P(v: Int) { } }",
                "func Main() { }",
            ],
            ["2:31 SILK2126, 1:26"]
        },
    };

    [Theory]
    [MemberData(nameof(Programs))]
    public void EveryOrder_HasTheSameErrors(string[] declarations, string[] expected)
    {
        foreach (var order in OrdersOf([.. Enumerable.Range(0, declarations.Length)]))
        {
            var (_, diagnostics, text) = Analyze(string.Join('\n', order.Select(i => declarations[i])));

            Assert.Equal(expected.Order(StringComparer.Ordinal), diagnostics.Select(Describe).Order(StringComparer.Ordinal));

            string Describe(Diagnostic error)
                => string.Join(", ", error.Notes.Select(note => At(note.Span)).Order(StringComparer.Ordinal).Prepend($"{At(error.Span)} {error.Descriptor.Id}"));

            string At(TextSpan span)
            {
                var (line, column) = text.GetLineAndColumn(span.Start);
                return $"{order[line - 1] + 1}:{column}";
            }
        }
    }

    /// <summary>Gets every order of up to five items, and of more each rotation, forward and backward.</summary>
    private static IEnumerable<int[]> OrdersOf(int[] items) => items.Length <= 5
        ? Permutations(items)
        : items.SelectMany(first => (int[][])[[.. items[first..], .. items[..first]], [.. items[first..].Reverse(), .. items[..first].Reverse()]]);

    private static IEnumerable<int[]> Permutations(int[] items) => items.Length <= 1
        ? [items]
        : items.SelectMany(first => Permutations([.. items.Where(item => item != first)]).Select(rest => (int[])[first, .. rest]));
}

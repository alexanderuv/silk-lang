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
                "class C { var A: Bool get() = 1 || F() set(v) { let b = 1 && F() } }",
                "class D { init { let b = 1 || F() } }; struct S { func G() = 1 || F() }",
                "interface I { func H() = 1 || F() }",
                "func F() = nope ? true : false",
                "func Main() { }",
            ],
            ["1:33 SILK2020", "1:59 SILK2020", "2:28 SILK2020", "2:64 SILK2020", "3:28 SILK2020", "4:12 SILK2001"]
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
        // What F means on super is not known, so the type of B.G is not either.
        {
            [
                "interface I { func F(n: Int): Int }",
                "open class A0 { open func F(): String = \"a\"; open func G(): Int = 1 }",
                "open class A : A0(), I { }",
                "class B : A() { override func G() = super.F() }",
                "func Main() { }",
            ],
            ["3:12 SILK2198"]
        },
        // A forgotten return type is reported once, and not again where the value is used.
        {
            [
                "func Divide(a: Int, b: Int) { return a / b }",
                "func Main() { Print(Divide(4, 2)); let x = Divide(1, 1); Divide(3, 1) + x; Divide(2, 1) }",
            ],
            ["1:38 SILK2009, 1:6"]
        },
        {
            [
                "func F() { return 1 }",
                "func Take(a: Int) = 1",
                "func Take(a: String) = \"a\"",
                "func Main() { Take(F()); Take(1 > 2 ? F() : 2) - 1; let b = 1 > 2 ? \"a\" : F(); b.Nope }",
            ],
            ["1:19 SILK2009, 1:6"]
        },
        {
            [
                "func F(n: Int) { if (n > 1) { return \"a\" }; Print(n) }",
                "func Main() { F(1).Length; F(2) }",
            ],
            ["1:38 SILK2009, 1:6"]
        },
        // Its own calls may come before the value, and so may those of the functions that it needs.
        {
            [
                "func F(n: Int) { if (n > 1) { return n * F(n - 1) }; return 1 }",
                "func Main() { Print(F(4)) }",
            ],
            ["1:61 SILK2009, 1:6"]
        },
        {
            [
                "func F(n: Int) { if (n > 1) { return n * G(n - 1) }; return 1 }",
                "func G(n: Int) = F(n) + 1",
                "func H(n: Int) { return G(n) }",
                "let P = H(1)",
                "func Main() { Print(P) }",
            ],
            ["1:61 SILK2009, 1:6"]
        },
        // Only F returns a value, and that of G has to be one.
        {
            [
                "func F(n: Int) { if (n > 1) { G(n) }; return 1 }",
                "func G(n: Int) { let x = F(n); let y = G(n); return Print(n) }",
                "func Main() { Print(G(1)); F(1) - 1 }",
            ],
            ["1:46 SILK2009, 1:6", "2:40 SILK2016", "3:21 SILK2016"]
        },
        {
            [
                "func F() { return G() }",
                "func G() { return nope }",
                "func Main() { Print(F()); Print(G()) }",
            ],
            ["2:19 SILK2001"]
        },
        // A call can be returned that gives nothing, also around a cycle.
        {
            [
                "func F(n: Int) { if (n > 1) { return G(n - 1) }; return Print(n) }",
                "func G(n: Int) = F(n)",
                "func H(n: Int) { if (n > 1) { return H(n - 1) }; F(n) }",
                "let P = Q()",
                "func Q(): Int { R(); return 1 }",
                "func Main() { F(1); G(1); H(1); R() }; func R() { return Print(Q()) }",
            ],
            []
        },
        // The cycle of G and H does not need F.
        {
            [
                "func F() { if (1 > 2) { return G() }; Print(1) }",
                "func G() = H()",
                "func H() { return K() }",
                "func K() = L() + 1",
                "func L() = K()",
                "func Main() { F(); G() }",
            ],
            ["4:6 SILK2028, 4:12", "5:6 SILK2028, 5:12"]
        },
        // B returns nothing after all, so its error says nothing about A.
        {
            [
                "func A(n: Int) { let x: Int; Print(x); if (n > 0) { return B(n - 1) } }",
                "func B(n: Int) { nope; if (n > 0) { return A(n - 1) } }",
                "func Main() { A(1) }",
            ],
            ["1:36 SILK2030", "2:18 SILK2001"]
        },
        // An override returns what the overridden method does.
        {
            [
                "open class A { open func F() { return 1 } }",
                "class B : A() { override func F() { } }",
                "class C : A() { override func F() { return 2 } }",
                "interface I { func F() { return 1 }; func G() }",
                "class D : I { override func F() { }; override func G() { return 1 } }",
                "func Main() { Print(A().F()); Print(B().F()); Print(C().F()); Print(D().F()); Print(D().G()); let i: I = D(); Print(i.F()) }",
            ],
            ["1:39 SILK2009, 1:26", "3:44 SILK2009", "4:33 SILK2009, 4:20", "5:65 SILK2009"]
        },
        // That B.F needs the type of A.F says more than that it returns a value.
        {
            [
                "open class A { open func F() = 1; open func G() = 1 }",
                "class B : A() { override func F() { return 3 } }",
                "class C : A() { override func G() = B().F() }",
                "func Main() { Print(B().F() + C().G()) }",
            ],
            ["2:31 SILK2197, 1:26"]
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

    private static IEnumerable<int[]> OrdersOf(int[] items) => items.Length <= 1
        ? [items]
        : items.SelectMany(first => OrdersOf([.. items.Where(item => item != first)]).Select(rest => (int[])[first, .. rest]));
}

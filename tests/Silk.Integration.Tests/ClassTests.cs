using System.Globalization;
using System.Reflection;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Classes that the program declares: their objects are created with the primary constructor and
/// shared by every variable that holds them, and a class is a type like any other (section 4.3).
/// </summary>
public sealed class ClassTests
{
    private const string Box = "class Box(var Count: Int)";

    [Fact]
    public Task Object_IsSharedByTheVariablesThatHoldIt() => AssertRunsAsync($$"""
        {{Box}}
        func Main() {
            let a = Box(1)
            let b = a
            b.Count = 20
            Print(a.Count)
            Print(Box(1).Count)
        }
        """, "20\n1\n");

    [Theory]
    [InlineData("class A")]
    [InlineData("class A()")]
    [InlineData("class A { }")]
    [InlineData("public final class A() { }")]
    public Task ClassWithoutMembers_IsCreated(string declaration) => AssertRunsAsync($$"""
        {{declaration}}
        func Main() {
            A()
            let a = A()
            let other: A = A()
            Print("${a.Equals(a)} ${a.Equals(other)}")
        }
        """, "true false\n");

    [Fact]
    public Task ObjectPassedOrReturned_IsShared() => AssertRunsAsync($$"""
        {{Box}}
        func Fill(box: Box, count: Int) { box.Count = count }
        func Same(box: Box): Box = box
        func Main() {
            let box = Box(1)
            Fill(box, 2)
            Print(box.Count)
            Same(box).Count = 3
            Print(box.Count)
        }
        """, "2\n3\n");

    [Fact]
    public Task PropertiesOfAnObject_AreAssignedThroughALetAndAParameter() => AssertRunsAsync("""
        class Counter(var N: Int, var Text: String) {
            func Add(n: Int) { N += n }
        }
        func Change(c: Counter) {
            c.N *= 10
            c.Text += "!"
            c.N++
            c.Add(5)
        }
        func Main() {
            let c = Counter(1, "a")
            c.Add(2)
            Change(c)
            Print("${c.N} ${c.Text}")
        }
        """, "36 a!\n");

    [Fact]
    public void BindingOfAnObject_AndItsLetProperties_CannotBeAssigned() => AssertDiagnostics("""
        class A(let X: Int, var Y: Int) {
            func F(o: A) { X = 1; o.X = 1; self.X++ }
        }
        func F(p: A) {
            p = A(1, 2)
            p.X = 5
        }
        func Main() {
            let a = A(1, 2)
            a = A(3, 4)
            a.X += 1
        }
        """,
        "SILK2022 2:20: Cannot assign to 'X' because it is declared with 'let'; declare it with 'var' to allow changes",
        "SILK2022 2:29: Cannot assign to 'X' because it is declared with 'let'; declare it with 'var' to allow changes",
        "SILK2022 2:41: Cannot assign to 'X' because it is declared with 'let'; declare it with 'var' to allow changes",
        "SILK2023 5:5: Cannot assign to 'p' because it is a parameter; copy it into a 'var' first",
        "SILK2022 6:7: Cannot assign to 'X' because it is declared with 'let'; declare it with 'var' to allow changes",
        "SILK2022 10:5: Cannot assign to 'a' because it is declared with 'let'; declare it with 'var' to allow changes",
        "SILK2022 11:7: Cannot assign to 'X' because it is declared with 'let'; declare it with 'var' to allow changes");

    [Fact]
    public Task Class_WorksWhereverATypeIsWritten() => AssertRunsAsync($$"""
        {{Box}}
        class Other(let Name: String)
        class Holder(var Held: Box)
        func Kind(b: Box): String = "box ${b.Count}"
        func Kind(o: Other): String = "other ${o.Name}"
        func Kind(a: Any): String = "any"
        func Pick(first: Bool, a: Box, b: Box): Box = first ? a : b
        func Main() {
            let annotated: Box = Box(1)
            let deferred: Box
            if annotated.Count == 1 { deferred = Box(2) } else { deferred = annotated }
            var changed = Holder(deferred).Held
            changed.Count = 3
            Print(deferred.Count)
            changed = annotated
            Print(changed.Count)
            Print("${Kind(annotated)}, ${Kind(Other("o"))}, ${Kind("")}")
            Print(Pick(false, annotated, deferred).Count)
            let chosen = if changed.Count > 5 { Box(5) } else { Pick(true, annotated, deferred) }
            chosen.Count = 9
            Print(annotated.Count)
            let matched = when annotated.Count { 9 -> Box(90); else -> annotated }
            Print(matched.Count)
            let holder = Holder(annotated)
            holder.Held = matched
            holder.Held.Count = 91
            Print("${matched.Count} ${annotated.Count}")
        }
        """, "3\n1\nbox 1, other o, any\n3\n9\n90\n91 9\n");

    [Fact]
    public Task DefaultValue_CreatesANewObjectOnEachCall() => AssertRunsAsync($$"""
        {{Box}}
        class Holder(let Held: Box = Box(7), let Twice: Int = Held.Count * 2)
        func Next(b: Box = Box(1)): Box {
            b.Count += 1
            return b
        }
        func Main() {
            let first = Next()
            let second = Next()
            Next(first)
            Print("${first.Count} ${second.Count}")
            let a = Holder()
            let b = Holder()
            a.Held.Count = 0
            Print("${a.Held.Count} ${b.Held.Count} ${b.Twice} ${Holder(Box(4)).Twice}")
        }
        """, "3 2\n0 7 14 8\n");

    [Fact]
    public Task Declarations_CanUseEachOtherInAnyOrder()
    {
        // The two orders of the declarations are opposite.
        string[] declarations =
        [
            "func Main() { let p = Make(3); Print(p.Name); Print(p.Home.At.X); Print(p.Home.At.Moved(p.Home).X) }",
            "func Make(n: Int) = Person(\"p$n\", House(Point(n)))",
            "class Person(let Name: String, let Home: House) { func Visit(other: Person): House = other.Home.Of(other) }",
            "class House(var At: Point) { func Of(owner: Person): House = owner.Home\nfunc Built() = House(At) }",
            "struct Point(let X: Int) { func Moved(by: House): Point = Point(X + by.Built().At.X) }",
            "struct Pair(let First: Person, let Second: House)",
        ];
        return Task.WhenAll(
            AssertRunsAsync(string.Join('\n', declarations), "p3\n3\n6\n"),
            AssertRunsAsync(string.Join('\n', declarations.Reverse()), "p3\n3\n6\n"));
    }

    [Fact]
    public Task Classes_CanReferToThemselvesAndToEachOther() => AssertRunsAsync("""
        class Node(let Value: Int, var Next: Node) {
            func After(steps: Int): Node = if steps == 0 { self } else { Next.After(steps - 1) }
        }
        class Even(var Odd: Odd)
        class Odd(var Even: Even)
        struct Entry(let Node: Node, var Count: Int)
        let First: Node = Node(1, Peek())
        let Second: Node = Node(2, First)
        func Peek(): Node = Second
        let Left: Even = Even(Late())
        let Right: Odd = Odd(Left)
        func Late(): Odd = Right
        func Swap(e: Even, o: Odd) {
            e.Odd = o
            o.Even = e
        }
        func Main() {
            First.Next = Second
            Swap(Left, Right)
            Print("${First.Next.Next === First} ${Left.Odd.Even === Left}")
            Print("${Entry(First, 1).Node.After(2).Value} ${First.After(3).Value}")
        }
        """, "true true\n1 2\n");

    [Fact]
    public Task StructWithAnObject_SharesItWithItsCopies() => AssertRunsAsync($$"""
        {{Box}}
        struct Pair(let Box: Box, var N: Int) {
            func Fill(n: Int) { Box.Count = n }
        }
        func Main() {
            let a = Pair(Box(1), 1)
            var b = a
            b.N = 5
            b.Box.Count = 2
            Print("${a.Box.Count} ${a.N} ${a.Box.Equals(b.Copy(N: 9).Box)}")
            a.Fill(3)
            Print("${b.Box.Count} ${a == b} ${a == b.Copy(N: 1)} ${a == Pair(Box(3), 1)}")
        }
        """, "2 1 true\n3 false true false\n");

    [Fact]
    public Task StructInAProperty_IsReadAsACopy_AndAssignedWhole() => AssertRunsAsync("""
        struct Point(var X: Int, let Y: Int) { func Sum(): Int = X + Y }
        class Shape(var At: Point) {
            func Move() { At = Point(At.X + 1, self.At.Y) }
        }
        func Main() {
            let shape = Shape(Point(1, 2))
            var copy = shape.At
            copy.X = 100
            Print("${shape.At.X} ${shape.At.Sum()}")
            shape.Move()
            Print(shape.At)
            shape.At = copy
            Print(shape.At.Sum())
        }
        """, "1 3\nPoint(X=2, Y=2)\n102\n");

    [Fact]
    public Task ClassNamedLikeABuiltInOrImportedType_HidesIt() => AssertRunsAsync("""
        import System.Text
        class String(let N: Int)
        class StringBuilder(let N: Int)
        class Guid(let Id: Int)
        func NOf(s: String): Int = s.N
        func Main() {
            let text = "abc"
            let b: StringBuilder = StringBuilder(1)
            Print(NOf(String(4)) + text.Length)
            Print(b.N + Guid(2).Id)
        }
        """, "7\n3\n");

    [Fact]
    public Task ClassInANamespace_IsFoundByItsSimpleAndFullName() => AssertRunsAsync("""
        namespace My.App
        class A(let X: Int)
        func Main() {
            let p: A = My.App.A(1)
            let q: My.App.A = A(3)
            Print(p.X + q.X)
            Print(p.GetType())
        }
        """, "4\nMy.App.A\n");

    [Theory]
    [InlineData("class A(let X: Int)\nstruct A", "SILK2003 2:8: A symbol named 'A' is already defined in this scope")]
    [InlineData("struct A\nclass A(let X: Int)", "SILK2003 2:7: A symbol named 'A' is already defined in this scope")]
    [InlineData("class A\nclass A(let X: Int)", "SILK2003 2:7: A symbol named 'A' is already defined in this scope")]
    [InlineData("class A(let X Int)", "SILK1012 1:15: Expected ':' after parameter name")]
    public void ClassThatFailed_StillDeclaresItsName(string declarations, string error) => AssertDiagnostics($$"""
        {{declarations}}
        func Use(a: A): Int = a.X
        func Main() { Print(Use(A(1)) + A(2).X) }
        """, error);

    [Fact]
    public void ConstraintOnAClassThatIsNotGeneric_IsNotYetSupported() => AssertDiagnostics(
        "class C where Int : Any\nfunc Main() { }",
        "SILK2015 1:9: A constraint on a class is not yet supported by the compiler");

    [Fact]
    public Task PropertyOfAClass_WorksInEveryExpression() => AssertRunsAsync("""
        class C(let Name: String, var N: Int, var On: Bool) {
            func Text(): String = "$Name has $N"
            func Clamp(n: Int, max: Int = N): Int = n > max ? max : n
        }
        func Twice(n: Int): Int = n * 2
        func Main() {
            let c = C("c", 3, true)
            Print("${c.Name}: ${c.N}, ${c.Text()}")
            Print(c.N * 2 + 1 - c.N % 2)
            Print("a" + c.Name + c.On)
            Print(c.N >= 3 && !c.On || c.Name == "c")
            if c.On { Print("on") }
            Print(when c.N { 1 -> "one"; 3 -> "three"; else -> "many" })
            for i in 1..<c.N { Print(i) }
            Print(Twice(c.N) + c.Clamp(10) + Math.Max(c.N, 1))
            while c.N > 0 { c.N-- }
            Print("${c.N++} ${++c.N}")
        }
        """, "c: 3, c has 3\n6\nactrue\ntrue\non\nthree\n1\n2\n12\n0 2\n");

    [Fact]
    public Task Constructor_TakesNamedArgumentsAndDefaults() => AssertRunsAsync("""
        class P(let Name: String, var Age: Int = 1, extra: Int = Age * 2, let Sum: Int = Age + extra)
        func T(n: Int): Int { Print("eval $n"); return n }
        func Show(p: P) { Print("${p.Name} ${p.Age} ${p.Sum}") }
        func Main() {
            Show(P("a"))
            Show(P(Age: T(3), Name: "b${T(4)}"))
            Show(P("c", extra: T(5)))
            Show(P("d", 1, 2, 3))
        }
        """, "a 1 3\neval 3\neval 4\nb4 3 9\neval 5\nc 1 6\nd 1 3\n");

    [Fact]
    public void Class_HasTheMembersThatOtherNetLanguagesExpect() => WithLoadedProgram("""
        public class P(let Name: String, var Age: Int = 5) { func Hi(to: String): String = to }
        func Main() { }
        """, static program =>
    {
        var type = program.Assembly.GetType("P", throwOnError: true)!;
        Assert.True(type is { IsClass: true, IsPublic: true, IsSealed: true, IsAbstract: false });
        Assert.Equal(typeof(object), type.BaseType);
        var constructor = Assert.Single(type.GetConstructors());
        Assert.Equal(["Name", "Age"], constructor.GetParameters().Select(static parameter => parameter.Name));

        var person = constructor.Invoke(["a", 1]);
        var age = type.GetProperty("Age")!;
        age.SetValue(person, 7);
        Assert.Equal(7, age.GetValue(person));
        Assert.False(type.GetProperty("Name")!.CanWrite);
        Assert.Equal("b", type.GetMethod("Hi")!.Invoke(person, ["b"]));
        Assert.All(
            type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic), static field => Assert.True(field.IsPrivate));
    });

    /// <summary>
    /// C# passes arguments by the declared names and may omit those with a literal default (rule 10.5.1).
    /// It names the parameter of every setter <c>value</c>.
    /// </summary>
    [Fact]
    public void ParametersOfEveryMember_HaveTheNamesAndDefaultsThatOtherNetLanguagesUse() => WithLoadedProgram("""
        public class Account(let Owner: String, private var cents: Long = 5, note: String = "n" + Owner) {
            init(text: String, scale: Int, Up: Bool = true) : self(text) { }
            var Balance: Long
                get() = cents
                set(amount) { cents = amount }
            var Limit: Double = 1.5
                set(newLimit: Double) { field = newLimit }
            var Plain: Int = 0
            func Pay(amount: Long, times: Int = -2, by: Long = amount, kind: Char = 'c'): Long = amount
        }
        public struct Rate(var Percent: Double) {
            var Share: Double
                get() = Percent / 100
                mutating set(share) { Percent = share * 100 }
        }
        public var Total: Int = 0
            set(sum) { field = sum }
        func Main() { }
        """, static program =>
    {
        const BindingFlags Declared = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var account = program.Assembly.GetType("Account", throwOnError: true)!;
        var rate = program.Assembly.GetType("Rate", throwOnError: true)!;

        Assert.Equal(["Owner, cents = 5, note", "text, scale, Up = True"], account.GetConstructors().Select(Describe));
        Assert.Equal("amount, times = -2, by, kind = c", Describe(account.GetMethod("Pay")!));
        Assert.All(
            [account.GetProperty("Balance"), account.GetProperty("Limit"), account.GetProperty("Plain"), rate.GetProperty("Share"), program.GetProperty("Total", Declared)],
            static property => Assert.Equal("value", Describe(property!.SetMethod!)));

        static string Describe(MethodBase method) => string.Join(", ", method.GetParameters().Select(static parameter =>
        {
            Assert.Equal(parameter.IsOptional, parameter.HasDefaultValue);
            return parameter.IsOptional ? string.Create(CultureInfo.InvariantCulture, $"{parameter.Name} = {parameter.DefaultValue}") : parameter.Name;
        }));
    });

    [Fact]
    public void ConstructorWithOnlyDefaults_AlsoHasOneWithoutParameters() => WithLoadedProgram("""
        class P(let Name: String = "x", var Age: Int = 5)
        func Main() { }
        """, static program =>
    {
        var type = program.Assembly.GetType("P", throwOnError: true)!;
        Assert.Equal(5, type.GetProperty("Age")!.GetValue(Activator.CreateInstance(type)));
    });

    [Fact]
    public Task Deinit_IsAName() => AssertRunsAsync("""
        class C(var deinit: Int) {
            func Get(): Int = deinit
        }
        func deinit(by: Int): Int = by + 1
        func Main() {
            Print(C(3).Get())
            Print(deinit(4))
            let deinit = 1
            Print(deinit)
        }
        """, "3\n5\n1\n");
}

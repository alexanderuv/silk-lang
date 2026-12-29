using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Calls of .NET methods that say with an attribute after which results an argument is not null (rule 10.1.1).
/// </summary>
public sealed class TestMethodTests
{
    private static Task AssertBodyRunsAsync(string body, string expectedOutput)
        => AssertRunsAsync($"func Main() {{\n{body}\n}}", expectedOutput, WithLibrary);

    [Fact]
    public Task TestMethod_NarrowsItsArgument() => AssertRunsAsync("""
        func AfterExit(s: String?): Int {
            if String.IsNullOrEmpty(s) { return -1 }
            return s.Length
        }
        func InCondition(s: String?): Bool = !String.IsNullOrEmpty(s) && s.Length > 1
        func AfterCheck(s: String?): Int {
            System.ArgumentNullException.ThrowIfNull(s)
            return s.Length
        }
        func Main() {
            Print("${AfterExit(null)} ${AfterExit("")} ${AfterExit("abc")}")
            Print("${InCondition(null)} ${InCondition("a")} ${InCondition("ab")}")
            Print(AfterCheck("ab"))
        }
        """, "-1 -1 3\nfalse false true\n2\n");

    /// <summary>
    /// Everything that a comparison with <c>null</c> can be part of, a call can be part of too.
    /// </summary>
    [Fact]
    public Task TestMethod_IsATestLikeAnyOther() => AssertRunsAsync("""
        class Person(let Name: String?, let Friend: Person?) {
            func Own(): Int = Check.IsPresent(Name) ? Name.Length : -1
        }
        func Branches(s: String?): String {
            if !Check.IsPresent(s) { return "-" } else { return "${s.Length}" }
        }
        func Either(s: String?): Int = s == null || String.IsNullOrEmpty(s) ? 0 : s.Length
        func Entries(s: String?): Int = when {
            Check.IsMissing(s) -> 0
            s.Length == 1 -> 1
            else -> s.Length * 10
        }
        func Loop(s: String?): Int {
            while Check.IsMissing(s) { return -1 }
            return s.Length
        }
        func Break(s: String?): Int {
            while true { if (Check.IsPresent((s))) { break }; return -2 }
            return s.Length
        }
        func Number(n: Int?): Int = Check.IsNumber(n) && n > 1 ? n + 1 : 0
        func Boxed(n: Int?): Int { Check.Present(n); return n + 1 }
        func Path(p: Person): String = Check.IsPresent(p.Friend) && !String.IsNullOrEmpty(p.Friend.Name) ? p.Friend.Name.ToUpper() : "alone"
        func Typed(x: Any?): Int = x is String? && Check.IsPresent(x) ? x.Length : -3
        func Default(s: String?, n: Int = Check.IsPresent(s) ? s.Length : -4): Int = n
        func Main() {
            Print("${Branches(null)} ${Branches("ab")} ${Either(null)} ${Either("abc")}")
            Print("${Entries(null)} ${Entries("a")} ${Entries("ab")} ${Loop(null)} ${Loop("ab")} ${Break(null)} ${Break("ab")}")
            Print("${Number(null)} ${Number(5)} ${Boxed(6)}")
            Print("${Path(Person(null, null))} ${Path(Person(null, Person("Bo", null)))} ${Person("Ann", null).Own()}")
            Print("${Typed("ab")} ${Typed(1)} ${Typed(null)} ${Default("abcd")} ${Default(null)}")
        }
        """, """
        - 2 0 3
        0 1 20 -1 2 -2 2
        0 6 7
        alone BO 3
        2 -3 -3 4 -4

        """, WithLibrary);

    [Fact]
    public Task EachArgument_IsNarrowedByItsOwnParameter() => AssertRunsAsync("""
        func F(a: String?, b: String?, c: String?): String {
            if Check.Three(third: c, first: a, second: b) {
                return "${a.Length} ${b.Length} ${c?.Length}"
            }
            return "${a.Length} ${b?.Length} ${c.Length}"
        }
        // What an argument proves holds in those after it, and what the call proves only after it.
        func G(a: String?, b: String?): Int = Check.Three(a!!, b, a) ? a.Length + b.Length : a.Length
        func Main() {
            Print(F("a", "bcd", "ef"))
            Print(F("a", null, "ef"))
            Print(F("a", "b", null))
            Print("${G("a", "bc")} ${G("a", null)}")
        }
        """, "1 3 2\n1 null 2\n1 1 null\n3 1\n", WithLibrary);

    [Fact]
    public Task OutArgument_IsNarrowedAfterTheResultThatSaysSo() => AssertRunsAsync("""
        func Lengths(name: String): String {
            let found: String?
            let text: String?
            let number: Int?
            let made: String?
            let sure: String?
            Check.Make(&made)
            let first = Check.Find(name, &found) ? found.Length : -1
            let second = !Check.FindText(name, &text) ? -2 : text.Length
            if !Check.FindNumber(name, &number) || !Check.FindSurely(&sure) { return "$first $second ${made.Length} ${number ?? -3}" }
            return "${number + 1} ${sure.Length} ${found ?? "none"}"
        }
        func Main() {
            let v: Version?
            if Version.TryParse("1.2", &v) { Print(v.Major) }
            Print(v?.Minor)
            Print("${Lengths("a")}, ${Lengths("b")}, ${Lengths("41")}")
            for name in 0...1 {
                let first: String?
                let second: String?
                if Check.FindBoth(name == 0 ? "a" : "b", &first, second: &second, other: "a") { Print(first.Length + second.Length) } else { Print(second) }
            }
            let both: Version?
            let other: Version?
            if Version.TryParse("3.4", &both) && Version.TryParse("5.6", &other) && other.Major > both.Major { Print(other) }
        }
        """, """
        1
        2
        5 5 4 -3, -1 -2 4 -3, 42 4 none
        10
        found
        5.6

        """, WithLibrary);

    /// <summary>
    /// The attributes of the member that is called count, also where another one runs. A member of Silk has none.
    /// </summary>
    [Fact]
    public Task MemberThatIsCalled_SaysWhatIsProved() => AssertRunsAsync("""
        class Own(let Text: String?) : Check("own") {
            func Length(): Int {
                if Accepts(Text) { return Text.Length }
                Require(Text)
                return 0
            }
        }
        class Silk() : Check("silk") {
            override func Accepts(text: String?): Bool = text == null
            func OfBase(s: String?): Int = super.Accepts(s) ? s.Length : -1
        }
        class Named : Check {
            init(name: String?) : super(name) { Print(name.Length) }
        }
        func Create(s: String?): Int { Check(s); return s.Length }
        func Main() {
            let check = Check("a")
            let s: String? = "abc"
            if check.Accepts(s) { Print(s.Length) }
            if StrictCheck().Accepts(given: s) { Print(s.Length) }
            Print("${Own("ab").Length()} ${Silk().OfBase(s)} ${Silk().OfBase(null)} ${Create("abcd")}")
            let named = Named("abcde")
        }
        """, "3\n3\n2 3 -1 4\n5\n", WithLibrary);

    /// <summary>
    /// An override does not have to do what the attributes of the .NET member say, and nothing checks that.
    /// </summary>
    [Fact]
    public async Task OverrideThatDoesNotDoWhatTheMemberSays_LetsNullThrough()
    {
        var result = await RunAsync(
            """
            class Loose() : Check("loose") { override func Accepts(text: String?): Bool = true }
            func Use(check: Check, text: String?) { if check.Accepts(text) { Print("accepted"); Print(text.Length) } }
            func Main() { Use(Loose(), null) }
            """,
            options: WithLibrary);

        Assert.IsType<NullReferenceException>(result.Exception);
        Assert.Equal("accepted\n", result.Output);
    }

    [Fact]
    public Task CallWithoutItsType_AndOneOfADefaultMember_NarrowTheirArguments() => AssertRunsAsync("""
        class Tester : ICheck { }
        func Of(s: String?): Int { let c: Check = .Create(s); return s.Length }
        func Main() {
            let s: String? = "abcd"
            if Tester().Tests(s) { Print(s.Length) }
            Print(Of("ab"))
        }
        """, "4\n2\n", WithLibrary);

    [Fact]
    public Task UnannotatedParameter_NarrowsItsArgument() => AssertBodyRunsAsync("""
        let s: String? = "abc"
        if Check.IsText(s) { Print(s.Length) }
        """, "3\n");

    [Fact]
    public Task NarrowedArgument_ChoosesAnotherOverload() => AssertBodyRunsAsync("""
        let s: String? = "a"
        Print(Check.Pick(s))
        if !String.IsNullOrEmpty(s) { Print(Check.Pick(s)) }
        """, "object a\ntext a\n");

    /// <summary>
    /// What a call proves for any result holds where a safe call of it has run.
    /// </summary>
    [Fact]
    public Task SafeCall_ProvesWhatHoldsForAnyResult() => AssertBodyRunsAsync("""
        let text: SureText? = SureText()
        let v: String?
        text?.TryGet(&v) ?? return
        Print(v.Length)
        """, "4\n");

    /// <summary>
    /// Where a call says that an argument is not null, the arguments of a safe call in it have run (rule 6.7.1).
    /// </summary>
    [Fact]
    public Task ArgumentsOfASafeCall_HaveRunWhereItsValueIsPresent() => AssertRunsAsync("""
        class A(let V: Int) {
            func S(n: Int): String? = n > V ? "s$n" : null
            func T(b: Bool): String? = b ? "t" : null
        }
        class Place(var At: Corner = Corner()) { }
        class Named : Check {
            init(a: A?, x: Int?) : super(a?.S(x!!)) { Print("named ${x + 1}") }
        }
        func Assigned(a: A?, text: String): Int {
            let x: Int
            if !String.IsNullOrEmpty(a?.T(Int.TryParse(text, &x))) { return x }
            return -1
        }
        func Narrowed(a: A?, x: Int?): Int = Check.IsPresent(a?.S(x!!)) ? x + 1 : -1
        func Reordered(a: A?, x: Int?, y: Int?): Int {
            let n: Int
            if Check.Three(third: null, second: a?.S(x!!), first: a?.T(Int.TryParse("7", &n))) { return x * 10 + n }
            return n
        }
        func Both(a: A?, x: Int?, y: Int?): String {
            if Check.IsPresent(a?.S(x!!)) && !Check.IsMissing(a?.S(y!!)) { return "${x + y}" }
            return "-"
        }
        func Number(s: String?, i: Int?): Int {
            while Check.IsMissing(s?[i!!]) { return -1 }
            return i + 1
        }
        func InAProperty(p: Place, a: A?): Int {
            let n: Int
            if !Check.Add(&p.At.X, a?.T(Int.TryParse("6", &n))) || p.At.X > 1 { return p.At.X * -1 }
            return n + p.At.X
        }
        func Entries(a: A?, x: Int?): Int = when {
            Check.IsMissing(a?.S(x!!)) -> 0
            else -> x
        }
        func Created(a: A?, x: Int?): Int { let c: Check = .Create(a?.S(x!!)); return x }
        func Main() {
            let a = A(2)
            Print("${Assigned(a, "5")} ${Assigned(a, "z")} ${Assigned(null, "5")}")
            Print("${Narrowed(a, 3)} ${Narrowed(a, 1)} ${Narrowed(null, null)}")
            Print("${Reordered(a, 3, 4)} ${Reordered(a, 1, 4)}")
            Print("${Both(a, 3, 4)} ${Both(a, 3, 1)} ${Both(null, null, null)}")
            Print("${Number("abc", 1)} ${Number(null, null)}")
            let p = Place()
            Print("${InAProperty(p, a)} ${InAProperty(p, null)} ${InAProperty(p, a)}")
            Print("${Entries(a, 3)} ${Entries(null, null)} ${Created(a, 4)}")
            let named = Named(a, 5)
        }
        """, "5 -1 -1\n4 -1 -1\n37 7\n7 - -\n2 -1\n7 -1 -2\n3 0 4\nnamed 6\n", WithLibrary);

    private const string Check = "'?.', '!!' or check for null first";
    private const string Copy = "'?.', '!!' or copy it into a 'let' local and check the copy";

    private static string MayBeNull(string member, int column, string type = "String?", string ways = Check)
        => $"SILK2351 2:{column}: Cannot use '{member}' on a value of type '{type}' because it may be null; use {ways}";

    [Theory]
    [InlineData("let v: String?; if Check.FindMaybe(&v) { v.Length }", 44)]
    [InlineData("let v: String?; if Check.FindOptional(&v) { v.Length }", 47)]
    [InlineData("let v: String?; if Check.FindUnmarked(&v) { v.Length }", 47)]
    [InlineData("let v: String?; if Check.Forget(&v) { v.Length }", 41)]
    [InlineData("let v: String?; if Check.Find(\"a\", &v) { }; v.Length", 47)]
    [InlineData("let v: String?; if Check.FindText(\"a\", &v) { } else { v.Length }", 57)]
    [InlineData("if Check.IsPresent(s) { } else { s.Length }", 36)]
    [InlineData("let ok = Check.IsPresent(s); if ok { s.Length }", 40)]
    [InlineData("var x = s; Check.Fill(&x); x.Length", 30, "'?.' or '!!'")]
    [InlineData("if Check.IsPresent(s) == true { s.Length }", 35)]
    [InlineData("if Check.IsPresent(s as Any?) { s.Length }", 35)]
    [InlineData("if (check?.Accepts(s) ?? true) { s.Length }", 36)]
    [InlineData("if check?.Accepts(s) ?? false { s.Length }", 35)]
    [InlineData("check?.Annotate(); Check.Same(s).Length", 34, Copy)]
    [InlineData("if Check.Count(s) > 0 { s.Length }", 27)]
    [InlineData("if Own().Accepts(s) { s.Length }", 25)]
    [InlineData("if LooseCheck().Accepts(s) { s.Length }", 32)]
    public void CallThatSaysNothingElse_NarrowsNothing(string statements, int column, string ways = Check)
        => AssertDiagnostics(
            WithLibrary,
            $"func F(s: String?, check: Check?) {{\n{statements}\n}}\nclass Own() : Check(\"\") {{ override func Accepts(text: String?): Bool = true }}\nfunc Main() {{ }}",
            MayBeNull("Length", column, ways: ways));

    /// <summary>
    /// What a call does not say about the value of a safe call is not known of its arguments either.
    /// </summary>
    [Theory]
    [InlineData("if check?.Accepts(a?.S(s!!)) ?? false { s.Length }", 43)]
    [InlineData("if check?.Accepts(a?.S(s!!)) == true { s.Length }", 42)]
    [InlineData("if Check.IsPresent(Check.Same(a?.S(s!!))) { s.Length }", 47)]
    [InlineData("if Check.Count(a?.S(s!!)) > 0 { s.Length }", 35)]
    [InlineData("if Own().Accepts(a?.S(s!!)) { s.Length }", 33)]
    [InlineData("if Check.Three(first: \"\", third: a?.S(s!!), second: \"\") { s.Length }", 61)]
    [InlineData("Check.Three(a?.S(s!!), (s.Length > 1 ? \"\" : null), null)", 27)]
    [InlineData("One(.Create(a?.S(s!!)), 1); s.Length", 31)]
    [InlineData("if Check.IsPresent(a?.S(s!!)) || Check.IsPresent(a) { s.Length }", 57)]
    public void ArgumentsOfASafeCall_MayNotHaveRun(string statements, int column)
        => AssertDiagnostics(
            WithLibrary,
            $"func F(s: String?, a: A?, check: Check?) {{\n{statements}\n}}\nclass Own() : Check(\"\") {{ override func Accepts(text: String?): Bool = true }}\nclass A {{ func S(s: String): String? = s }}\nfunc One(c: Check, n: Int) {{ }}\nfunc Main() {{ }}",
            MayBeNull("Length", column));

    [Theory]
    [InlineData("if check?.Accepts(a?.S(Int.TryParse(\"3\", &n))) ?? false { Print(n) }", 65)]
    [InlineData("if check?.Accepts(a?.S(Int.TryParse(\"3\", &n))) == true { Print(n) }", 64)]
    [InlineData("Check.Three(a?.S(Int.TryParse(\"3\", &n)), (n > 1 ? \"\" : null), null)", 43)]
    [InlineData("One(.Create(a?.S(Int.TryParse(\"3\", &n))), 1); Print(n)", 53)]
    // What is said about 'null' does not count, however the call passes it.
    [InlineData("if Check.IsNumber(null) { Print(n) }", 33)]
    [InlineData("if Check.Three(second: null as String?, first: \"\", third: \"\") { Print(n) }", 71)]
    [InlineData("if Check.Add(&p.At.X, null as String?) { Print(n) }", 48)]
    [InlineData("if Check.Add(&p.At.X, a?.S(Int.TryParse(\"3\", &n))) { Print(n) }; Print(n)", 72)]
    public void LocalThatTheArgumentsOfASafeCallAssign_MayBeUnassigned(string statements, int column)
        => AssertDiagnostics(
            WithLibrary,
            $"func F(a: A?, check: Check?, p: Place) {{ let n: Int\n{statements}\n}}\nclass Place(var At: Corner = Corner()) {{ }}\nclass A {{ func S(b: Bool): String? = null }}\nfunc One(c: Check, n: Int) {{ }}\nfunc Main() {{ }}",
            $"SILK2030 2:{column}: Variable 'n' must be assigned before it is used");

    /// <summary>
    /// The type that has a <c>.Create</c> is not known while an overload is chosen, and so not what it proves (#791). The error is
    /// reported wherever the call is.
    /// </summary>
    [Theory]
    [InlineData("One(.Create(s), s.Length)", 19)]
    [InlineData("Two(.Create(s), s.Length)", 19)]
    [InlineData("Two(c: true ? .Create(s) : .Create(s), n: s.Length)", 45)]
    [InlineData("Late(c: .Create(s), n: s.Length)", 26)]
    [InlineData("Out(true ? 1 : 2, Two(.Create(s), s.Length), 1)", 37)]
    [InlineData("Out(Two(.Create(s), s.Length), 1, true ? 1 : 2)", 23)]
    [InlineData("Out(Dist(.Create(s), 1), s.Length, true ? 1 : 2)", 28)]
    [InlineData("Two(.Create(s), 1); s.Length", 23)]
    public void ArgumentWithoutItsType_NarrowsNothing(string statement, int column)
        => AssertDiagnostics(
            WithLibrary,
            $$"""
            func F(s: String?) {
            {{statement}}
            }
            func One(c: Check, n: Int): Int = n
            func Two(c: Check, n: Int): Int = n
            func Two(c: Check, n: String): Int = 0
            func Late(n: Int, c: Check) { }
            func Late(n: String, c: Check) { }
            func Dist(c: Check, n: Int): Int = n
            func Dist(c: DayOfWeek, n: Int): Int = n
            func Out(a: Int, b: Int, c: Int): Int = a
            func Out(a: Int, b: String, c: Int): Int = a
            func Out(a: String, b: Int, c: Int): Int = b
            func Main() { }
            """,
            MayBeNull("Length", column));

    [Theory]
    [InlineData("System.IO.Path.GetFileName(\"a\").Length", 33)]
    [InlineData("let c = Check(\"\"); c.Annotate(); c.Note.Length", 41)]
    public void OtherAttributes_HaveNoEffect(string statement, int column)
        => AssertDiagnostics(WithLibrary, $"func Main() {{\n{statement}\n}}", MayBeNull("Length", column, ways: Copy));

    /// <summary>
    /// A method that is not known because of an error may say anything about its arguments.
    /// </summary>
    [Theory]
    [InlineData("if String.IsNullOrEmty(s) { return }; Print(s.Length)", "SILK2065 2:11: The type 'String' has no member named 'IsNullOrEmty'")]
    [InlineData("if String.IsNullOrEmpty(s, 1) { return }; Print(s.Length)", "SILK2006 2:28: Too many arguments for 'String.IsNullOrEmpty': it takes 1")]
    [InlineData("ArgumentNulException.ThrowIfNull(s); Print(s.Length)", "SILK2001 2:1: The name 'ArgumentNulException' does not exist in the current context")]
    [InlineData("if Check.IsPresent(p.Friend) && Check.Has(p.Friend.Name) { Print(p.Friend.Name.Length) }", "SILK2065 2:39: The type 'Check' has no member named 'Has'")]
    [InlineData("let v: Version?; if Version.TryPrse(\"1\", &v) { Print(v.Major) }", "SILK2065 2:29: The type 'Version' has no member named 'TryPrse'")]
    // A function of the program proves nothing, but as a condition, one that does not exist is meant to.
    [InlineData("if Has(s) { Print(s.Length) }", "SILK2002 2:4: The function 'Has' does not exist")]
    [InlineData("Has(s); Print(s.Length)", "SILK2002 2:1: The function 'Has' does not exist", "SILK2351 2:17: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first")]
    [InlineData("let v: Version? = null; if v != null && Version.TryParse(\"1\", &v) { Print(v.Major) }", "SILK2031 2:64: Cannot assign to 'v' because it is declared with 'let' and may already have been assigned")]
    // The same goes for constructors and inherited methods, and for calls in code that is not bound.
    [InlineData("Check(s, 1); Print(s.Length)", "SILK2006 2:10: Too many arguments for 'Check': it takes 1")]
    [InlineData("zz(Check.Present(s)); Print(s.Length)", "SILK2002 2:1: The function 'zz' does not exist")]
    [InlineData("for i in Check.Present(s) { }; Print(s.Length)", "SILK2015 2:10: A 'for' loop over anything but a range is not yet supported by the compiler")]
    [InlineData("let z = try { if String.IsNullOrEmpty(s, 1) { return }; 1 } finally { }; Print(s.Length)", "SILK2006 2:42: Too many arguments for 'String.IsNullOrEmpty': it takes 1")]
    [InlineData("if String.IsNullOrEmpty(s): return\nPrint(s.Length)", "SILK1001 2:27: Expected '{', got ':'")]
    [InlineData("}\nclass Own(let S: String?) : Check(\"\") { func G() { if Accepts(S, 1) { Print(S.Length) } }", "SILK2006 3:66: Too many arguments for 'Check.Accepts': it takes 1")]
    [InlineData("}\nclass Own(let S: String?) : Check(\"\") { func G() { if Acepts(S) { Print(S.Length) } }", "SILK2002 3:55: The function 'Acepts' does not exist")]
    [InlineData("}\nclass Own : Check { init(s: String?) : super(s, 1) { Print(s.Length) }", "SILK2006 3:49: Too many arguments for 'Check': it takes 1")]
    [InlineData("}\nclass Own : Check { init(p: Person, i: Int?) : super(p.Friend?.Same(\"${i!!}\"), 1) { Print(i + 1) }", "SILK2006 3:80: Too many arguments for 'Check': it takes 1")]
    [InlineData("let c: Check = .Create(s, 1); Print(s.Length)", "SILK2006 2:27: Too many arguments for 'Check.Create': it takes 1")]
    [InlineData("let c: Check = .Creat(s); Print(s.Length)", "SILK2065 2:17: The type 'Check' has no member named 'Creat'")]
    // So do the members of each interface and of each type that is proved for a value.
    [InlineData("if t.Tests(s, 1) { Print(s.Length) }", "SILK2006 2:15: Too many arguments for 'ICheck.Tests': it takes 1")]
    [InlineData("if t.Test(s) { Print(s.Length) }", "SILK2065 2:6: The type 'Tester' has no member named 'Test'")]
    [InlineData("if x is ICheck && x is Person && x.Tests(s, 1) { Print(s.Length) }", "SILK2006 2:45: Too many arguments for 'ICheck.Tests': it takes 1")]
    [InlineData("if x is ICheck && x is Person && x.Test(s) { Print(s.Length) }", "SILK2065 2:36: The type 'Person' has no member named 'Test'")]
    // A .NET method without such an attribute proves nothing either.
    [InlineData("Version(s, 1); Print(s.Length)", "SILK2007 2:9: Argument for parameter 'major' of 'Version': cannot convert type 'String?' to 'Int'", "SILK2351 2:24: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first")]
    // One of the program proves nothing here either.
    [InlineData("p.Has(s); p.Same(s, 1); Print(s.Length)", "SILK2065 2:3: The type 'Person' has no member named 'Has'", "SILK2006 2:21: Too many arguments for 'Person.Same': it takes 1", "SILK2351 2:33: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first")]
    public void CallWithAnError_CausesNoOther(string statements, params string[] expected)
        => AssertDiagnostics(WithLibrary, $"func F(s: String?, p: Person, t: Tester, x: Any) {{\n{statements}\n}}\nclass Tester : ICheck {{ }}\nopen class Person(let Name: String?, let Friend: Person?) {{ func Same(s: String?): String? = s }}\nfunc Main() {{ }}", expected);
}

using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Calls of .NET members that leave out optional arguments: the default values and the
/// information about the caller that they pass instead (rule 10.4.4).
/// </summary>
public sealed class OptionalArgumentTests
{
    /// <summary>
    /// Runs a <c>Main</c> of <paramref name="body"/>, whose first line is line 2, that can use the library.
    /// </summary>
    private static Task AssertBodyRunsAsync(string body, string expectedOutput)
        => AssertRunsAsync($"func Main() {{\n{body}\n}}", expectedOutput, WithLibrary);

    [Fact]
    public Task OmittedArguments_TakeTheirDefaults() => AssertBodyRunsAsync("""
        Print("a,b".Split(',').Length)
        Print("a,b,,c".Split(',', options: StringSplitOptions.RemoveEmptyEntries).Length)
        Print(Library.HasDefault(1))
        Print(Optional.Numbers())
        Print(Optional.Values())
        Print(Optional.Nulls())
        Print(Optional.Enums())
        Print(Optional.Decimals())
        Print(Optional.Structs())
        Print(Optional.Date())
        Print(Optional.NoValue())
        Print(Optional.Boxed())
        Print(Optional.Converted())
        """, """
        2
        3
        2
        -8 -16 -32 -9223372036854775808 255 65535 4294967295 18446744073709551615 -5 5
        0.5 0.1 True ñ a "text"
        True True True True True
        Friday High Most
        -12345678901234567890.12345 0
        00000000-0000-0000-0000-000000000000 0 Sunday
        2022-09-28
        0 True 00000000-0000-0000-0000-000000000000
        5 Int32
        x 5 5 5 97 16777216 1.5 5 18446744073709551615 -5 201

        """);

    [Fact]
    public Task GivenArguments_GoToTheirParameters() => AssertRunsAsync("""
        func T(name: String, value: Int): Int {
            Print(name)
            return value
        }
        func Main() {
            Print(Optional.Between(third: 5))
            Print(Optional.Between(4, fourth: DayOfWeek.Sunday))
            Print(Optional.Between(third: T("third", 6), first: T("first", 9)))
        }
        """, "1 2.5 5 Friday\n4 2.5 3 Sunday\nthird\nfirst\n9 2.5 6 Friday\n", WithLibrary);

    [Fact]
    public Task OverloadThatOmitsNothing_IsPreferred() => AssertBodyRunsAsync("""
        Print(Optional.Pick(1))
        Print(Optional.Pick(1, 3))
        Print(Optional.Pick(other: 1, value: 3))
        """, "one 1\ntwo 1 3\ntwo 3 1\n");

    [Fact]
    public Task ConstructorsAndMethods_HaveOptionalArguments() => AssertBodyRunsAsync("""
        Print(OptionalBox().Describe())
        Print(OptionalBox(name: "x").Describe("?"))
        Print(OptionalSpot(1).Sum())
        Print(OptionalSpot(second: 1, first: 2).Sum())
        Print(OptionalSpot().Sum())
        """, "box 7!\nx 7?\n10\n3\n0\n");

    [Fact]
    public Task Indexer_HasOptionalArguments() => AssertBodyRunsAsync("""
        let texts = OptionalIndexer()
        Print(texts[1])
        Print(texts[1, "x"])
        texts[2] = "v"
        texts[2] += "w"
        texts[true] += 1
        """, "1 none\n1 x\n2 none = v\n2 none = 2 nonew\nTrue Friday 0 True 3 = 109\n");

    [Fact]
    public Task CallerInformation_IsAboutTheCall() => AssertRunsAsync("""
        func Where(place: String = CallerInfo.Where()): String = place
        func Main() {
            Print(CallerInfo.Where())
            Print(CallerInfo
                .Where
                (
                ))
            Print(CallerInfo().Line)
            Print(CallerInfo.Where(line: 3))
            Print(Where())
            Print(CallerInfo()["ab"])
            // The file is not filled in yet.
            Print(CallerInfo.File())
            Print(CallerInfo.Converted())
        }
        """, "Main 3\nMain 6\n8\nMain 3\nWhere 1\n13\nunknown\n14 Int32 Main 14 14 14\n", WithLibrary);

    [Fact]
    public Task CallerMemberName_InAProperty_IsItsName() => AssertRunsAsync("""
        class C(let D: String = CallerInfo.Where()) {
            var X: String
                get() = CallerInfo.Where()
                set(value) { Print("${CallerInfo.Where()} = $value") }
            let Y: String = CallerInfo.Where()
            let Inferred = CallerInfo.Where()
            let Nested: String = CallerInfo.Where(CallerInfo.Where())
            init { Print(CallerInfo.Where()) }
            init(n: Int)
                : self(CallerInfo.Where()) {
                Print(CallerInfo.Where())
            }
        }
        struct S(let N: Int) {
            let Y: String = CallerInfo.Where()
            var X: String
                get() = CallerInfo.Where()
        }
        var T: String
            get() = CallerInfo.Where()
            set(value) { Print("${CallerInfo.Where()} = $value") }
        let U = CallerInfo.Where()
        func Main() {
            let c = C(1)
            c.X = "v"
            T = "w"
            Print("${C().D}, ${c.D}, ${c.X}, ${c.Y}, ${c.Inferred}, ${c.Nested}")
            Print("${S(1).Y}, ${S(1).X}, $T, $U")
        }
        """,
        ".ctor 8\n.ctor 11\nX 4 = v\nT 21 = w\n.ctor 8\n.ctor 1, .ctor 10, X 3, Y 5, Inferred 6, Nested 7 7\nY 15, X 17, T 20, U 22\n",
        WithLibrary);

    /// <summary>
    /// The name is that of the interface's member, without the interface, as in C# (rule 10.4.4).
    /// </summary>
    [Fact]
    public Task CallerMemberName_InAnExplicitMember_IsThatOfTheInterfaceMember() => AssertRunsAsync("""
        interface A {
            func F(): String
            var P: String
            let Q: String
        }
        class C : A, System.IDisposable {
            override func A.F(): String = CallerInfo.Where()
            override var A.P: String
                get() = CallerInfo.Where()
                set(value) { Print("${CallerInfo.Where()} = $value") }
            override let A.Q: String = CallerInfo.Where()
            override func System.IDisposable.Dispose() { Print(CallerInfo.Where()) }
        }
        struct S(let N: Int) : A {
            override func A.F(): String = CallerInfo.Where()
            override var A.P: String
                get() = CallerInfo.Where()
                set(value) { Print("${CallerInfo.Where()} = $value") }
            override let A.Q: String = CallerInfo.Where()
        }
        interface B : A {
            override func A.F(): String = CallerInfo.Where()
            override var A.P: String
                get() = CallerInfo.Where()
                set(value) { Print("${CallerInfo.Where()} = $value") }
            override var A.Q: String
                get() = CallerInfo.Where()
        }
        class D : B { }
        func Use(a: A) {
            a.P = "v"
            Print("${a.F()}, ${a.P}, ${a.Q}")
        }
        func Main() {
            Use(C())
            Use(S(1))
            Use(D())
            (C() as System.IDisposable).Dispose()
        }
        """,
        "P 10 = v\nF 7, P 9, Q 11\nP 18 = v\nF 15, P 17, Q 19\nP 25 = v\nF 22, P 24, Q 27\nDispose 12\n",
        WithLibrary);

    /// <summary>
    /// Nobody wrote the call of the base constructor that an <c>init</c> without <c>: super(...)</c> makes, so it passes the
    /// plain defaults, as in C# (rule 10.4.4). One in the header of the class is written.
    /// </summary>
    [Fact]
    public Task CallerInformation_OfABaseCallThatIsLeftOut_IsTheDefaultValues() => AssertRunsAsync("""
        class LeftOut : CallerInfoBase {
            init() { Print(CallerInfo.Where()) }
            init(n: Int) : self() { }
        }
        class Written : CallerInfoBase {
            init() : super() { }
            init(n: Int)
                : super(n + 1) { }
        }
        class InHeader : CallerInfoBase() { }
        class WithParameter(n: Int) : CallerInfoBase(n) { }
        func Main() {
            Print(LeftOut().Text)
            Print(LeftOut(1).Text)
            Print(Written().Text)
            Print(Written(1).Text)
            Print(InHeader().Text)
            Print(WithParameter(3).Text)
        }
        """,
        ".ctor 2\n5 0 none [no text]\n.ctor 2\n5 0 none [no text]\n5 6 .ctor [no text]\n2 8 .ctor [n + 1]\n5 10 .ctor [no text]\n3 11 .ctor [n]\n",
        WithLibrary);

    [Fact]
    public Task CallerArgumentExpression_IsTheTextOfTheArgument() => AssertBodyRunsAsync("""
        Print(CallerInfo.Text(1 + 2))
        Print(CallerInfo.Text(other: (  3), value: ((4  +
        /* c */ 5))))
        Print(CallerInfo.Text(text: "given", value: 1))
        Print(CallerInfo.Unknown(1))
        """, "[1 + 2] [none] 3 2\n[4  +\n/* c */ 5] [3] 9 3\n[given] [none] 1 2\n1 none\n");

    [Fact]
    public async Task ArgumentCheck_NamesTheArgument()
    {
        var result = await RunAsync("func Main() {\nlet name = \"\"\nArgumentException.ThrowIfNullOrEmpty(name)\n}");

        var exception = Assert.IsType<ArgumentException>(result.Exception);
        Assert.Equal("The value cannot be an empty string. (Parameter 'name')", exception.Message);
    }

    [Theory]
    [InlineData("Print(Library.HasDefault())", "SILK2050 2:26: No argument for parameter 'value' of 'Library.HasDefault'")]
    [InlineData("Print(OptionalBox(size: \"a\"))", "SILK2007 2:25: Argument for parameter 'size' of 'OptionalBox': cannot convert type 'String' to 'Int'")]
    [InlineData("Print(Optional.Pick(other: 1))", "SILK2055 2:16: No overload of 'Optional.Pick' accepts these arguments")]
    public void CallThatDoesNotFit_IsAnError(string statement, string expected)
        => AssertDiagnostics(WithLibrary, $"func Main() {{\n{statement}\n}}", expected);
}

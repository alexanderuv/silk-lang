using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Silk.Compiler;
using Silk.Testing;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// <c>throw</c>, and <c>try</c> with <c>catch</c>, compiled and executed.
/// </summary>
public sealed class ExceptionTests
{
    /// <summary>
    /// The stack trace of an exception starts at the member that threw it, if that is all the member does: the JIT inlines no member
    /// that it sees never returns (runtime semantics 10.8). With tiered compilation it would optimize only what has run often, so it is off.
    /// </summary>
    [Fact]
    public async Task StackTrace_StartsAtTheMemberThatThrew_WhenTheProcessOptimizesEverything()
    {
        var result = await ProcessRunner.RunAsync("""
            func Save() {
                throw FormatException()
            }

            func SaveAsExpression() = throw FormatException()

            func SaveWithCodeAfterIt() {
                throw FormatException()
                Print("not here")
            }

            func SaveThroughACall() {
                Refuse()
            }

            func Refuse(): Nothing {
                throw FormatException()
            }

            func SaveInATry() {
                try {
                    throw FormatException()
                } finally {
                }
            }

            class Meter {
                var Low: Int
                    get() {
                        throw FormatException()
                    }
                    set(value) {
                        throw FormatException()
                    }

                var High: Int
                    get() = throw FormatException()
                    set(value) = throw FormatException()

                func Read() {
                    throw FormatException()
                }
            }

            struct Counter(var Count: Int) {
                mutating func Add() {
                    throw FormatException()
                }
            }

            class Made {
                init() {
                    throw FormatException()
                }
            }

            class Block {
                init {
                    throw FormatException()
                }

                let Count: Int = 1
            }

            func Run(form: Int, meter: Meter) {
                var counter = Counter(0)
                when form {
                    0 -> Save()
                    1 -> SaveAsExpression()
                    2 -> SaveWithCodeAfterIt()
                    3 -> SaveThroughACall()
                    4 -> SaveInATry()
                    5 -> Print(meter.Low)
                    6 -> meter.Low = 1
                    7 -> Print(meter.High)
                    8 -> meter.High = 1
                    9 -> meter.Read()
                    10 -> counter.Add()
                    11 -> Print(Made())
                    else -> Print(Block())
                }
            }

            func Main() {
                let meter = Meter()
                for form in 0...12 {
                    try {
                        Run(form, meter)
                    } catch e: FormatException {
                        // The JIT may inline 'Run', which returns.
                        let frames = e.StackTrace!!.Split("\n")
                        var i = 0
                        while !frames[i].Contains("Program.Run(") && !frames[i].Contains("Program.Main(") {
                            Print(frames[i].Trim())
                            i++
                        }
                    }
                }
            }
            """, new Dictionary<string, string> { ["DOTNET_TieredCompilation"] = "0" });

        Assert.Equal((0, ""), (result.ExitCode, result.Error));
        Assert.Equal(
            """
            at Program.Save()
            at Program.SaveAsExpression()
            at Program.SaveWithCodeAfterIt()
            at Program.Refuse()
            at Program.SaveThroughACall()
            at Program.SaveInATry()
            at Meter.get_Low()
            at Meter.set_Low(Int32 value)
            at Meter.get_High()
            at Meter.set_High(Int32 value)
            at Meter.Read()
            at Counter.Add()
            at Made..ctor()
            at Block..ctor()

            """,
            result.Output,
            ignoreLineEndingDifferences: true);
    }

    /// <summary>
    /// The code after a <c>throw</c>, and after each call that it ends, does not run.
    /// </summary>
    [Fact]
    public async Task Throw_EndsEveryCallThatDoesNotCatch()
    {
        var result = await RunAsync("""
            open class ParseError(let Line: Int, message: String) : Exception(message)

            func Descend(depth: Int): Int {
                if depth == 0 {
                    throw ParseError(7, "too deep")
                }
                let below = Descend(depth - 1)
                Print("not here")
                return below
            }

            func Main() {
                Print("start")
                Print(Descend(3))
            }
            """);

        Assert.Equal("start\n", result.Output);
        Assert.Equal(("ParseError", "too deep"), (result.Exception?.GetType().Name, result.Exception?.Message));
    }

    /// <summary>
    /// The operand may be on the next line, and a line that starts with a name after a complete <c>try</c> is a statement of its own.
    /// </summary>
    [Fact]
    public async Task NextLine_IsTheOperandOfAThrowButNotPartOfATry()
    {
        var result = await RunAsync("""
            func cacth(text: String) {
                Print(text)
            }

            func Main() {
                var finaly = 1
                try {
                    throw
                    FormatException("thrown")
                } catch e: FormatException {
                    Print(e.Message)
                }
                cacth("called")
                try {
                    Print("tried")
                } finally {
                    Print("last")
                }
                finaly = 2
                Print(finaly)
            }
            """);

        Assert.Equal("thrown\ncalled\ntried\nlast\n2\n", result.Output);
        Assert.Null(result.Exception);
    }

    /// <summary>
    /// The operand may also be on the line after a <c>throw</c> in an entry of a <c>when</c>, before the next entry, or in the value of a local.
    /// </summary>
    [Fact]
    public async Task NextLine_IsTheOperandOfAThrowInAnEntryOrALocal()
    {
        var result = await RunAsync("""
            class Named {
                let name: String? = null

                func Read(text: String?): String {
                    let name = text ?? throw
                    FormatException(name ?? "no name")
                    return name
                }
            }

            func Check(n: Int) {
                when n {
                    1 -> throw
                    FormatException("one")
                    2 -> Print("two")
                    else -> throw
                    Exception("other")
                }
            }

            func Try(action: Int) {
                try {
                    if action == 0 {
                        Print(Named().Read("read"))
                        Print(Named().Read(null))
                    }
                    Check(action)
                } catch e: FormatException {
                    Print("format: ${e.Message}")
                } catch e: Exception {
                    Print(e.Message)
                }
            }

            func Main() {
                Try(0)
                Try(1)
                Try(2)
                Try(3)
            }
            """);

        Assert.Equal("read\nformat: no name\nformat: one\ntwo\nother\n", result.Output);
        Assert.Null(result.Exception);
    }

    [Theory]
    [InlineData("Create()")]
    [InlineData("held")]
    [InlineData("parameter")]
    [InlineData("Holder().Held")]
    [InlineData("parameter.InnerException!!")]
    [InlineData("if parameter.Message == \"\" { FormatException() } else { held }")]
    [InlineData("parameter.Message == \"\" ? FormatException() : TimeoutException(\"thrown\")")]
    public async Task Operand_CanBeAnyExpressionThatIsAnException(string operand)
    {
        var result = await RunAsync($$"""
            class Holder {
                let Held: Exception = Exception("thrown")
            }

            func Create(): TimeoutException = TimeoutException("thrown")

            func Throw(parameter: Exception) {
                let held = Exception("thrown")
                throw {{operand}}
            }

            func Main() {
                Throw(Exception("thrown", Exception("thrown")))
            }
            """);

        Assert.Equal("thrown", result.Exception?.Message);
    }

    /// <summary>
    /// Where .NET code, an operator or a cast throws, the type of the exception is the one that the spec names.
    /// </summary>
    [Theory]
    [InlineData("throw FormatException()", "FormatException")]
    [InlineData("Int.Parse(\"abc\")", "FormatException")]
    [InlineData("Print(1 / zero)", "DivideByZeroException")]
    [InlineData("Print(Int.MinValue / minusOne)", "OverflowException")]
    [InlineData("Print(value as String)", "InvalidCastException")]
    [InlineData("Print(text!!)", "NullReferenceException")]
    public async Task Exception_IsCaughtByItsType(string statement, string type)
        => await AssertRunsAsync($$"""
            func Main() {
                let zero = 0
                let minusOne = -1
                let value: Any = 5
                let text: String? = null
                try {
                    {{statement}}
                    Print("not here")
                } catch other: ArgumentException {
                    Print("another type")
                } catch e: {{type}} {
                    Print("caught")
                }
            }
            """, "caught\n");

    [Theory]
    [InlineData("ArgumentException(\"Input cannot be empty\", \"input\")")]
    [InlineData("ArgumentException(message: \"Input cannot be empty\", paramName: \"input\")")]
    [InlineData("ArgumentException(paramName: \"input\", message: \"Input cannot be empty\")")]
    public async Task ThrownException_HasItsArguments(string exception)
        => await AssertRunsAsync($$"""
            func Main() {
                try {
                    throw {{exception}}
                } catch e: ArgumentException {
                    Print("${e.ParamName}, ${e.Message}")
                }
            }
            """, "input, Input cannot be empty (Parameter 'input')\n");

    /// <summary>
    /// The variable of a <c>catch</c> hides a parameter or function of its name, but only in its block.
    /// </summary>
    [Fact]
    public async Task CatchVariable_HidesOuterNamesInItsBlock()
        => await AssertRunsAsync("""
            func Name(): String = "function"

            func Show(e: Int) {
                try {
                    throw FormatException("first")
                } catch e: Exception {
                    Print(e.Message)
                }
                Print(e)
            }

            func Main() {
                Show(1)
                try {
                    throw FormatException("second")
                } catch Name: Exception {
                    Print(Name.Message)
                }
                Print(Name())
            }
            """, "first\n1\nsecond\nfunction\n");

    [Fact]
    public async Task Jumps_LeaveBothBlocksForTheirLoop()
        => await AssertRunsAsync("""
            func Run(last: Int) {
                var i = 0
                do {
                    i++
                    try {
                        if i == 2 {
                            continue
                        }
                        while true {
                            if i > 0 {
                                break
                            }
                        }
                        Int.Parse("x")
                    } catch {
                        if i == last {
                            return
                        }
                        for k in 1...3 {
                            if k == 2 {
                                continue
                            }
                            Print("$i $k")
                        }
                        continue
                    }
                } while i < 4
                Print("end")
            }

            func Main() {
                Run(3)
                Run(5)
            }
            """, "1 1\n1 3\n1 1\n1 3\n3 1\n3 3\n4 1\n4 3\nend\n");

    [Fact]
    public async Task Try_WorksInTheMembersOfATypeAndItsConstructors()
        => await AssertRunsAsync("""
            class Reader {
                var Value: Int
                init(text: String) {
                    try {
                        Value = Int.Parse(text)
                        if Value == 5 {
                            return
                        }
                    } catch {
                        Value = -1
                    }
                    Print("read")
                }
            }

            struct Counter(var Count: Int) {
                mutating func Fail(): Int {
                    try {
                        Count += 1
                        throw TimeoutException()
                    } catch {
                        Count += 10
                        return Count
                    }
                }
            }

            func Main() {
                Print(Reader("5").Value)
                Print(Reader("x").Value)
                var counter = Counter(0)
                Print(counter.Fail())
                Print(counter.Count)
            }
            """, "5\nread\n-1\n11\n11\n");

    /// <summary>
    /// An explicit member and an override handle exceptions of the default member, or of the base class, that they call.
    /// </summary>
    [Fact]
    public async Task Try_WorksInExplicitMembersAndOverrides()
        => await AssertRunsAsync("""
            interface Source {
                func Read(n: Int): Int {
                    return n > 0 ? n : throw FormatException("default member")
                }
            }

            open class Gauge {
                open var Level: Int = 1
                    get() = field
                    set(value) {
                        field = value < 5 ? value : throw FormatException("base setter")
                    }
            }

            class Meter : Gauge(), Source {
                override func Source.Read(n: Int): Int {
                    try {
                        return super<Source>.Read(n)
                    } catch e: FormatException {
                        Print(e.Message)
                        throw TimeoutException("explicit member")
                    }
                }

                override var Level: Int
                    get() = super.Level
                    set(value) {
                        try {
                            super.Level = value
                        } catch e: FormatException {
                            Print(e.Message)
                            super.Level = 4
                        }
                    }
            }

            func Main() {
                let meter = Meter()
                let source: Source = meter
                Print(source.Read(2))
                try {
                    source.Read(0)
                } catch e: TimeoutException {
                    Print(e.Message)
                }
                meter.Level += 9
                Print(meter.Level)
            }
            """, "2\ndefault member\nexplicit member\nbase setter\n4\n");

    [Fact]
    public async Task Try_WorksInTheBranchesOfAStatement()
        => await AssertRunsAsync("""
            func Show(n: Int) {
                when n {
                    1 -> throw FormatException()
                    2 -> try {
                        throw TimeoutException()
                    } catch {
                        Print("two")
                    }
                    else -> Print("else")
                }
            }

            func Main() {
                for n in 1...3 {
                    try {
                        Show(n)
                    } catch {
                        Print("one")
                    }
                }
            }
            """, "one\ntwo\nelse\n");

    /// <summary>
    /// A .NET method that says that it never returns is one that returns <c>Nothing</c> (rule 10.8.1), but only if it returns no
    /// value. If it returns all the same, the code after it does not run.
    /// </summary>
    [Fact]
    public async Task DotNetMethodThatNeverReturns_ReturnsNothing()
        => await AssertRunsAsync("""
            func Get(s: String?): Int {
                let text = s ?? Failures.Stop("stopped")
                return text.Length + Failures.Compute()
            }

            func Lock(): Int {
                Failures.Locked = 5
                return 0
            }

            func Lie(): Int {
                Failures.Lie()
            }

            class Quieter : QuietFailing() {
                override func Fail() {
                    Print("quieter")
                    super.Fail()
                }
            }

            class Same : QuietFailing(), IFailing

            struct Value : IFailing {
                override func Fail() = Failures.Stop("value")
            }

            func Call(failing: IFailing): Int {
                failing.Fail()
            }

            func Show(n: Int): Int = when n {
                0 -> Get("four")
                1 -> Get(null)
                2 -> Lock()
                3 -> Call(Value())
                4 -> Call(Quieter())
                5 -> Call(Same())
                else -> Lie()
            }

            func Main() {
                for n in 0...6 {
                    try {
                        Print(Show(n))
                    } catch e: InvalidOperationException {
                        Print(e.Message)
                    } catch e: NullReferenceException {
                        Print("returned")
                    }
                }
            }
            """, "11\nstopped\nlocked 5\nvalue\nquieter\nquiet\nquiet\nreturned\n", TestReferences.WithLibrary);

    /// <summary>
    /// A Silk class overrides a C# method that says it never returns with one that returns <c>Nothing</c>, and can call it with <c>super</c>.
    /// </summary>
    [Fact]
    public async Task DotNetMethodThatNeverReturns_IsOverriddenByOneThatReturnsNothing()
        => await AssertRunsAsync("""
            open class Louder : LoudFailing() {
                override func Fail(): Nothing {
                    Print("louder")
                    super.Fail()
                }
            }

            class Loudest : Louder() {
                override func Fail() = throw FormatException("loudest")
            }

            func Get(failing: LoudFailing, text: String?): Int {
                if text == null {
                    failing.Fail()
                }
                return text.Length
            }

            func Main() {
                Print(Get(Louder(), "four"))
                for n in 0...2 {
                    try {
                        Print(Get(n == 0 ? LoudFailing() : n == 1 ? Louder() : Loudest(), null))
                    } catch e: Exception {
                        Print(e.Message)
                    }
                }
            }
            """, "4\nloud\nlouder\nloud\nloudest\n", TestReferences.WithLibrary);

    /// <summary>
    /// A C# class may implement a <c>void</c> method of an interface with one that never returns. A call through the class ends the path,
    /// and one through the interface does not.
    /// </summary>
    [Fact]
    public async Task DotNetMethodThatNeverReturns_ImplementsOneThatMayReturn()
        => await AssertRunsAsync("""
            class Closing : LoudClosing()

            class Again : LoudClosing(), IClosing

            func Close(closing: Closing): Int {
                closing.Close()
            }

            func Close(closing: IClosing): Int {
                closing.Close()
                return 1
            }

            func Main() {
                for n in 0...2 {
                    try {
                        Print(n == 0 ? Close(Closing()) : n == 1 ? Close(Again()) : Close(Closing() as IClosing))
                    } catch e: InvalidOperationException {
                        Print("${n} ${e.Message}")
                    }
                }
            }
            """, "0 closed\n1 closed\n2 closed\n", TestReferences.WithLibrary);

    /// <summary>
    /// A method without the attribute implements one with it only where a .NET class has the interface already (rule 3.4.2).
    /// </summary>
    [Fact]
    public void DotNetMethodThatMayReturn_ImplementsNoneThatNeverReturns()
        => AssertDiagnostics(
            TestReferences.WithLibrary,
            "class A : QuietBase(), IFailing\nclass B : QuieterFailing()\nclass C : QuieterFailing(), IFailing\ninterface I { func Fail(): Nothing }\nclass D : QuietBase(), I\nfunc Main() { }",
            "SILK2225 1:24: 'A' cannot inherit both 'QuietBase.Fail' and 'IFailing.Fail' because no return type fits both",
            "SILK2225 5:24: 'D' cannot inherit both 'QuietBase.Fail' and 'I.Fail' because no return type fits both");

    /// <summary>
    /// The reverse holds too: one with the attribute implements a method without it only where a C# class has the interface already.
    /// </summary>
    [Fact]
    public void DotNetMethodThatNeverReturns_ImplementsNoneThatMayReturn()
        => AssertDiagnostics(
            TestReferences.WithLibrary,
            "class A : LoudFailing(), IClosing\ninterface I { func Close() }\nclass B : LoudFailing(), I\nclass C : LoudFailing() {\noverride func Fail() { }\n}\nfunc Main() { }",
            "SILK2225 1:26: 'A' cannot inherit both 'LoudFailing.Close' and 'IClosing.Close' because no return type fits both",
            "SILK2225 3:26: 'B' cannot inherit both 'LoudFailing.Close' and 'I.Close' because no return type fits both",
            "SILK2197 5:15: 'Fail' has no return type, but 'LoudFailing.Fail' returns 'Nothing'; add the return type ': Nothing'");

    /// <summary>
    /// The attribute on what Silk emits says to another Silk program that the function returns <c>Nothing</c>.
    /// </summary>
    [Fact]
    public Task FunctionsOfALibraryThatReturnNothing_NeverReturn() => LibraryInterfaceTests.AssertRunsWithLibraryAsync(
        """
        public interface Failing { func Fail(code: Int = 3): Nothing; func Stop(): Nothing = Fail(4) }
        public open class Base : Failing { override func Fail(code: Int): Nothing { throw FormatException("base ${code}") } }
        public struct Value { public func Fail(text: String = "value"): Nothing { throw FormatException(text) } }
        """,
        """
        class Derived : Base() {
            override func Fail(code: Int): Nothing {
                Print("derived")
                super.Fail(code + 10)
            }
        }

        func Get(n: Int): Int {
            let failing: Failing = n < 2 ? Base() : Derived()
            when n {
                0 -> failing.Fail()
                1 -> failing.Stop()
                2 -> failing.Fail(5)
                else -> Value().Fail()
            }
        }

        func Main() {
            for n in 0...3 {
                try {
                    Print(Get(n))
                } catch e: FormatException {
                    Print(e.Message)
                }
            }
        }
        """,
        "base 3\nbase 4\nderived\nbase 15\nvalue\n");

    /// <summary>
    /// C# code that calls a Silk function gets the exception that it throws, of the class that the program declares.
    /// </summary>
    [Fact]
    public void ExceptionOfASilkClass_IsCaughtByItsDotNetCaller() => WithLoadedProgram("""
        public open class ParseError(message: String, let Line: Int) : Exception(message)

        public func Fail(line: Int): Int {
            throw ParseError("unexpected end", line)
        }

        func Main() {
        }
        """, program =>
    {
        var thrown = Assert.Throws<TargetInvocationException>(() => program.GetMethod("Fail")!.Invoke(null, [3])).InnerException!;

        Assert.Equal(program.Assembly.GetType("ParseError"), thrown.GetType());
        Assert.True(thrown.GetType().IsPublic);
        Assert.Equal(typeof(Exception), thrown.GetType().BaseType);
        Assert.Equal(("unexpected end", 3), (thrown.Message, thrown.GetType().GetProperty("Line")!.GetValue(thrown)));
    });

    [Fact]
    public Task ExceptionOfACSharpClass_IsCaughtByItsType()
        => AssertRunsAsync("""
            func Main() {
                try {
                    Failures.BreakDown("overheated")
                } catch e: InvalidOperationException {
                    Print("another type")
                } catch e: BreakdownException {
                    Print("${e.Message} ${e.Code}")
                }
            }
            """, "overheated 7\n", TestReferences.WithLibrary);

    [Fact]
    public void ErrorInEachBlock_IsReported()
        => AssertDiagnostics(
            """
            func Main() {
                try {
                    let a: Int = "a"
                } catch {
                    let b: String = 1
                } finally {
                    let c: Bool = 'c'
                }
            }
            """,
            "SILK2009 3:22: Cannot convert type 'String' to 'Int'",
            "SILK2009 5:25: Cannot convert type 'Int' to 'String'",
            "SILK2009 7:23: Cannot convert type 'Char' to 'Bool'");

    /// <summary>
    /// A block may need more than 64 KB of IL, for which the regions have another format in the assembly.
    /// </summary>
    [Fact]
    public async Task BlockOfMoreThan64Kilobytes_Runs()
    {
        var additions = string.Concat(Enumerable.Repeat("        n += 100000 * one - 99999\n", 6_000));
        var result = await RunAsync(
            $$"""
            func Count(text: String): Int {
                let one = 1
                var n = 0
                try {
                    n = Int.Parse(text)
            {{additions}}
                    if n > 10000 {
                        return n
                    }
                    throw TimeoutException()
                } catch e: FormatException {
            {{additions}}
                } finally {
                    Print("finally")
                }
                return -n
            }

            func Main() {
                Print(Count("5000"))
                Print(Count("x"))
                try {
                    Count("5")
                } catch e: TimeoutException {
                    Print("too few")
                }
            }
            """,
            inspectAssembly: static image =>
            {
                using var pe = new PEReader([.. image]);
                var reader = pe.GetMetadataReader();
                var count = reader.MethodDefinitions.Select(reader.GetMethodDefinition).Single(method => reader.StringComparer.Equals(method.Name, "Count"));
                Assert.All(pe.GetMethodBody(count.RelativeVirtualAddress).ExceptionRegions, static region => Assert.True(region.TryLength > ushort.MaxValue));
            });

        AssertRan(result, "finally\n11000\nfinally\n-6000\nfinally\ntoo few\n");
    }

    [Fact]
    public Task ManyTriesInARow_Run()
        => AssertRunsAsync(
            $$"""
            func Main() {
                var n = 0
            {{string.Concat(Enumerable.Range(0, 100).Select(static i => $$"""
                    try {
                        n += Int.Parse("{{(i % 2 == 0 ? "1" : "x")}}")
                    } catch e: FormatException {
                        n += 100
                    } finally {
                        n += 10000
                    }

                """))}}
                Print(n)
            }
            """, "1005050\n");

    /// <summary>
    /// The innermost block throws, each <c>catch</c> throws again, and each <c>finally</c> runs.
    /// </summary>
    [Fact]
    public Task TriesNestedDeeply_Run()
        => AssertRunsAsync(
            $$"""
            func Main() {
                var caught = 0
                var left = 0
                try {
            {{string.Concat(Enumerable.Repeat("try {\n", 50))}}
                    throw FormatException("innermost")
            {{string.Concat(Enumerable.Repeat("} catch e: FormatException {\n    caught++\n    throw e\n} finally {\n    left++\n}\n", 50))}}
                } catch e: Exception {
                    Print("${e.Message} $caught $left")
                }
            }
            """, "innermost 50 50\n");

    /// <summary>
    /// .NET code can throw an object that is no exception, which .NET wraps in one (runtime semantics 10.8).
    /// </summary>
    [Fact]
    public async Task ThrownObjectThatIsNoException_IsCaughtInAnException()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.Combine("Throwing.dll");
        await File.WriteAllBytesAsync(path, new TestAssembly("Throwing")
        {
            TypeReferences = [("System.Runtime", "System", "Object")],
            Types = [("", "Thrower")],
            BaseType = MetadataTokens.TypeReferenceHandle(1),
            Methods = [("ThrowText", [0x00, 0x00, 0x01])], // void ThrowText()
            ThrownText = "no exception",
        }.Build());

        await AssertRunsAsync("""
            import System.Runtime.CompilerServices.RuntimeWrappedException

            func Main() {
                try {
                    Thrower.ThrowText()
                } catch e: FormatException {
                    Print("another type")
                } catch e: Exception {
                    Print((e as RuntimeWrappedException).WrappedException as String)
                }
                try {
                    Thrower.ThrowText()
                } catch {
                    Print("caught")
                }
                try {
                    try {
                        Thrower.ThrowText()
                    } catch e: Exception {
                        throw e
                    }
                } catch e: RuntimeWrappedException {
                    Print(e.WrappedException as String)
                }
            }
            """, "no exception\ncaught\nno exception\n", CompilationOptions.Default with { ReferencePaths = [path] });
    }
}

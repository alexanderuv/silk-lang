using System.Reflection.Metadata.Ecma335;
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

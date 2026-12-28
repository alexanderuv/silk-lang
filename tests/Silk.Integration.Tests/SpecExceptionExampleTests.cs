using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// The examples of the language specification about exceptions, in sections 3.1, 5.5, 5.8, 6.2, 6.5, 7.2, 7.3 and 10.8, with calls that show
/// what their comments say.
/// </summary>
public sealed class SpecExceptionExampleTests
{
    [Fact]
    public Task Nothing_FitsAnyType() => AssertRunsAsync("""
        func Fail(message: String): Nothing {
            throw ArgumentException(message)
        }

        func Choose(condition: Bool): Int {
            let x: Int = if condition { 42 } else { Fail("error") }
            return x
        }

        func Main() {
            Print(Choose(true))
            try {
                Choose(false)
            } catch e: ArgumentException {
                Print(e.Message)
            }
        }
        """, "42\nerror\n");

    /// <summary>
    /// The handlers of sections 6.5 and 10.8, which have the same order: the first that fits handles the exception.
    /// </summary>
    [Fact]
    public Task TryCatchFinally() => AssertRunsAsync("""
        import System.IO.IOException

        func RiskyOperation(n: Int) {
            when n {
                0 -> throw FormatException("format")
                1 -> throw System.IO.FileNotFoundException("file")
                2 -> throw TimeoutException("time")
                else -> Print("no exception")
            }
        }

        func Handle(n: Int) {
            try {
                RiskyOperation(n)
            } catch e: FormatException {
                Print("Format error: ${e.Message}")
            } catch e: IOException {
                Print("IO error: ${e.Message}")
            } catch e: Exception {
                Print("Unknown error: ${e.Message}")
            } finally {
                Print("Cleanup")
            }
        }

        func Main() {
            for n in 0...3 {
                Handle(n)
            }
        }
        """, "Format error: format\nCleanup\nIO error: file\nCleanup\nUnknown error: time\nCleanup\nno exception\nCleanup\n");

    [Fact]
    public Task ValueOfATry() => AssertRunsAsync("""
        func Read(input: String): Int {
            let result = try {
                Int.Parse(input)
            } catch e: FormatException {
                -1
            } finally {
                Print("Parsing complete")
            }
            return result
        }

        func F(): Int {
            var x = 1
            try {
                return x
            } finally {
                x = 2
            }
        }

        func Port(text: String): Int {
            let port = try { Int.Parse(text) } catch { 80 }
            return port
        }

        func Main() {
            Print(Read("7"))
            Print(Read("x"))
            Print(F())
            Print(Port("8080") + Port("http"))
            Print(try { "abc" } catch { "b" }.Length)
        }
        """, "Parsing complete\n7\nParsing complete\n-1\n1\n8160\n3\n");

    [Fact]
    public Task Throw() => AssertRunsAsync("""
        import System.IO.IOException

        func Save(code: Int) {
            Print("Save")
            throw IOException("disk", code)
        }

        func CanRetry(e: IOException): Bool = e.HResult == 1

        func Try(code: Int) {
            try {
                Save(code)
            } catch e: IOException {
                if !CanRetry(e) {
                    throw e
                }
                Print("Retry")
            }
        }

        func Validate(input: String) {
            if input.Length == 0 {
                throw ArgumentException("Input cannot be empty", "input")
            }
        }

        func Reject(value: Int) {
            throw ArgumentException("Invalid input: $value")
        }

        func GetName(name: String?): String {
            let value = name ?? throw InvalidOperationException()
            return value
        }

        func Require(text: String?): String {
            let value = text ?? throw InvalidOperationException("Value required")
            return value
        }

        func Main() {
            Try(1)
            try {
                Try(2)
            } catch e: Exception {
                Print("${e.Message} ${e.StackTrace?.Contains("Save") ?? false}")
            }
            try {
                Validate("a")
                Validate("")
            } catch e: ArgumentException {
                Print(e.ParamName)
            }
            try {
                Reject(5)
            } catch e: Exception {
                Print(e.Message)
            }
            try {
                GetName(null)
            } catch e: InvalidOperationException {
                Print("no name")
            }
            Print(Require("given"))
            try {
                Require(null)
            } catch e: InvalidOperationException {
                Print(e.Message)
            }
        }
        """, "Save\nRetry\nSave\ndisk true\ninput\nInvalid input: 5\nno name\ngiven\nValue required\n");

    [Fact]
    public void ErrorsOfExamples() => AssertDiagnostics("""
        import System.IO.IOException

        func Log(text: String) {
            Print(text)
        }

        func Measure(text: String?): Int {
            try {
                if text == null {
                    throw ArgumentNullException("text")
                }
                Log(text)
            } catch e: IOException {
                Print(text.Length)
                return -1
            }
            return text.Length
        }

        func Port(text: String): Int {
            let port: Int
            try {
                port = Int.Parse(text)
            } catch {
                port = 80
            }
            return port
        }

        func Main() {
        }
        """,
        "SILK2351 14:20: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
        "SILK2031 25:9: Cannot assign to 'port' because it is declared with 'let' and may already have been assigned");
}

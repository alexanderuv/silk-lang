using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Uses of .NET members in code that ILVerify is strict about: with values on the evaluation
/// stack where a loop starts or branches meet, on fields that only a constructor may change, and
/// with more variables than the short forms of the instructions reach. The harness verifies every
/// program before it runs.
/// </summary>
public sealed class VerifiedCodeTests
{
    // The short forms of ldloc, ldloca, stloc, ldarg and ldarga have one byte for the number.
    private const int Many = 300;

    [Fact]
    public Task LocalsAndParameters_BeyondTheFirst255_AreUsed()
    {
        var parameters = string.Join(", ", Enumerable.Range(0, Many).Select(static i => $"p{i}: Int"));
        var arguments = string.Join(", ", Enumerable.Range(0, Many));
        var locals = string.Join('\n', Enumerable.Range(0, Many).Select(static i => $"var v{i} = {i}"));

        return AssertRunsAsync($$"""
            import System.Threading

            func Last({{parameters}}, spin: SpinWait): Int {
                spin.SpinOnce()
                return p{{Many - 1}} + p{{Many - 1}}.CompareTo(0) + spin.Count
            }

            func Main() {
                {{locals}}
                let words = System.Text.StringBuilder()
                var spin = SpinWait()
                let parsed: Int
                spin.SpinOnce()
                if Int.TryParse("12", &parsed) { words.Append(v{{Many - 1}}++).Append(' ').Append(parsed) }
                Interlocked.Increment(&v{{Many - 1}})
                Print("$words $v{{Many - 1}} ${v{{Many - 1}}.ToString().PadLeft(4, '0')} ${spin.Count}")
                Print(Last({{arguments}}, SpinWait()))
            }
            """, "299 12 301 0301 1\n300\n");
    }

    [Fact]
    public Task CallsInLoops_WithValuesOnTheStack() => AssertRunsAsync("""
        import System.Text

        func Count(text: String): Int {
            var found = 0
            var n: Int
            // The receiver and the first argument wait while the loop runs, or the function returns.
            let line = StringBuilder("<").Insert(1, if text.Length > 0 {
                for i in 0..<text.Length {
                    if text[i] == ';' { break }
                    if !Int.TryParse(text[i].ToString(), &n) { continue }
                    found += Math.Max(n, when n { 1 -> 10; else -> 0 })
                }
                found
            } else { return -1 })
            Print(line)
            return found
        }

        func Main() {
            var spin = System.Threading.SpinWait()
            var round = 0
            while round.CompareTo(3) < 0 {
                let copy = spin
                copy.SpinOnce()
                spin.SpinOnce()
                round++
            }
            do { spin.Reset() } while spin.Count > 0
            Print("$round ${spin.Count}")
            Print(Count("a12;9"))
            Print(Count(""))
        }
        """, "3 0\n<12\n12\n-1\n");

    [Fact]
    public Task BranchesOfDifferentClasses_AreUsedAsWhatTheyShare() => AssertRunsAsync("""
        import System.IO

        func Pick(n: Int): IDisposable = when n { 0 -> MemoryStream(); 1 -> StringReader("a"); else -> StringWriter() }
        func Name(value: IDisposable, other: Any): String = "${value.GetType().Name} ${other.GetType().Name}"

        func Main() {
            for i in 0...2 {
                // Another value is on the stack where the branches meet.
                Print(Name(Pick(i), i == 0 ? "text" : i == 1 ? MemoryStream() : i))
                let reader: TextReader = i == 0 ? StringReader("b") : i == 1 ? TextReader.Null : StreamReader(MemoryStream())
                Print(reader.Read())
                let named: INamed = if i == 0 { Pawn() } else if i == 1 { Queen() } else { Marker(i) }
                Print(named.Name)
            }
        }
        """, """
        MemoryStream String
        98
        Pawn
        StringReader MemoryStream
        -1
        Queen
        StringWriter Int32
        -1
        Marker

        """, WithLibrary);

    [Fact]
    public Task ReadOnlyFieldsOfAStructType_AreReadThroughACopyOfTheirOwn() => AssertRunsAsync("""
        func Main() {
            var line = Line()
            let still = Line()
            for i in 1...2 {
                // The field is not changed, whatever the method does and wherever its object is.
                Print("${Fields.Origin.Move(i)} ${line.Fixed.Move(i)} ${still.Fixed.Move(i)} ${Line().Fixed.Ticks}")
            }
            Print("${Fields.Origin.X} ${line.Fixed.X} ${still.Fixed.Start} ${Guid.Empty.ToString().Length}")
            Print(Decimal.One.CompareTo(Decimal.Zero))
        }
        """, "4 1 1 1\n5 2 2 1\n3 0 0 36\n1\n", WithLibrary);
}

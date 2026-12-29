using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Whole programs in which the operators for null, smart casts and values from .NET that may be null work together, and lines that are
/// errors in such programs. <see cref="NullabilityTests"/> has more on .NET members with and without annotations and on arrays,
/// <c>BinderNeverNullTests</c> has the warnings about operators that are not needed, <see cref="CoalescedTextTests"/> has <c>??</c> beside
/// a string, <see cref="SmartCastMemberTests"/> has structs that are held as objects, and <see cref="SpecExceptionExampleTests"/> has
/// programs with <c>throw</c>.
/// </summary>
public sealed class SpecNullSafetyExampleTests
{
    // "Safe Call Operator"
    private const string People = """
        class City(let Name: String)
        class Address(let City: City?)
        class Person(let Name: String, var Age: Int, let Address: Address?)

        """;

    [Fact]
    public Task NullSafetyOperators() => AssertRunsAsync($$"""
        {{People}}
        func Show(person: Person?) {
            let name: String? = person?.Name
            let same: String? = if person != null { person.Name } else { null }
            let city: String? = person?.Address?.City?.Name
            person?.Age = 30
            let length: Int = name?.Length ?? 0
            Print("$name $same $city ${person?.Name ?? "Unknown"} $length ${person?.Age}")
        }
        func Process(input: String?) {
            let value = input ?? return
            // value is a String, and input is smart-cast to String here
            Print(value.Length + input.Length)
        }
        func Cast(value: Any?) {
            let str: String? = value as? String
            let same: String? = if value is String { value } else { null }
            Print("$str $same")
        }
        func Assert(nullableName: String?) {
            let name: String = nullableName!!
            let length = name?.Length    // warning: name is never null
            Print("$name $length")
        }
        func Main() {
            Show(Person("Ann", 20, Address(City("Oslo"))))
            Show(Person("Bob", 20, null))
            Show(null)
            Process("abc")
            Process(null)
            Cast("a")
            Cast(1)
            let name: String = "Alice"     // Cannot be null
            let nickname: String? = null   // Can be null
            Print("$name $nickname")
            Assert("Bo")
        }
        """, "Ann Ann Oslo Ann 3 30\nBob Bob null Bob 3 30\nnull null null Unknown 0 null\n6\na a\nnull null\nAlice null\nBo 2\n");

    [Fact]
    public Task SmartCasts() => AssertRunsAsync("""
        func PrintLength(name: String?) {
            if name != null {
                // name is smart-cast to String here
                Print(name.Length)
            }
        }
        func Describe(value: Any) {
            if value is String {
                // value is smart-cast to String here
                Print("String of length ${value.Length}")
            }
        }
        func PrintUpper(input: String?) {
            if input == null { return }
            // input is smart-cast to String after this point
            Print(input.ToUpper())
        }
        func Compare(x: String?): String {
            if x != null && x.Length > 5 { return "long" }
            if x == null || x.Length == 0 { return "nothing" } else { return x }
        }
        func Process(value: Any?) = when {
            value == null -> "null"
            value is String -> "String: ${value.ToUpper()}"  // Smart cast
            value is Int -> "Int: ${value + 1}"              // Smart cast
            else -> "Unknown"
        }
        class Example {
            var Name: String? = null

            func Test() {
                if Name != null {
                    Print(Name?.Length)  // Must use safe call
                }

                let localName = Name
                if localName != null {
                    Print(localName.Length)  // Smart cast works
                }
            }
        }
        func Main() {
            PrintLength("abc"); PrintLength(null)
            Describe("ab"); Describe(1)
            PrintUpper("a"); PrintUpper(null)
            Print("${Compare("abcdef")} ${Compare("abc")} ${Compare("")} ${Compare(null)}")
            Print("${Process(null)}, ${Process("hi")}, ${Process(5)}, ${Process(2.5)}")
            let example = Example()
            example.Test()
            example.Name = "Al"
            example.Test()
        }
        """, "3\nString of length 2\nA\nlong abc nothing nothing\nnull, String: HI, Int: 6, Unknown\n2\n2\n");

    [Fact]
    public Task DotNetValues() => AssertRunsAsync("""
        func FindName(): String = Legacy.Nothing() ?? "Untitled"
        func Main() {
            Print(FindName())
            Print(Legacy.IsNull(null))

            Console.Out.NewLine = null          // OK: the default of the platform
            Print(Console.Out.NewLine.Length > 0)
            let v: Version?
            if Version.TryParse("1.2", &v) {
                Print(v.Major)  // v is Version here
            }

            let legacy = Legacy()
            legacy.Names = "a,b".Split(',')     // OK: a .NET property of type Array<String?>?
            Print(legacy.Names?.Length)

            // The array holds a null afterwards, although its type says that it does not (rule 7.1).
            let words = "a b".Split(' ')
            System.Array.Clear(words)
            Print(words[0])
        }
        """, "Untitled\ntrue\ntrue\n1\n2\nnull\n", WithLibrary);

    [Theory]
    [InlineData("let error: String = null", "SILK2353 5:21: 'null' cannot be converted to 'String'; only a nullable type can hold it")]
    [InlineData("let city = person?.Address.City", "SILK2351 5:28: Cannot use 'City' on a value of type 'Address?' because it may be null; use '?.', '!!' or copy it into a 'let' local and check the copy")]
    public void LineThatIsAnError(string statement, string error)
        => AssertDiagnostics($"{People}func F(person: Person?) {{\n{statement} }}\nfunc Main() {{ }}", error);

    [Fact]
    public void LinesThatAreErrorsForDotNetValues()
    {
        AssertDiagnostics(
            WithLibrary,
            "func Main() {\nlet title = Legacy.Nothing()\ntitle.Length }",
            "SILK2351 3:7: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first");
        AssertDiagnostics(
            WithLibrary,
            "func Main() {\nvar parts = Person().Parts()\nparts = \"a b\".Split(' ') }",
            "SILK2009 3:9: Cannot convert type 'Array<String>' to 'Array<String?>'");
    }
}

using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Arguments of <c>in</c> and <c>ref readonly</c> parameters (rule 10.4.2).
/// </summary>
public sealed class ReadOnlyReferenceTests
{
    /// <summary>
    /// Runs a <c>Main</c> of <paramref name="body"/>, whose first line is line 2, that can use the library.
    /// </summary>
    private static Task AssertBodyRunsAsync(string body, string expectedOutput)
        => AssertProgramRunsAsync($"func Main() {{\n{body}\n}}", expectedOutput);

    private static Task AssertProgramRunsAsync(string source, string expectedOutput)
        => AssertRunsAsync(source, expectedOutput, WithLibrary);

    [Fact]
    public Task Argument_NeedsNoMarker() => AssertProgramRunsAsync("""
        func Pass(n: Long, place: Spot): String = ByReadOnlyReference.Number(n) + " ${ByReadOnlyReference.Sum(place, Spot(1))}"
        func Main() {
            var a: Long = 1
            let b: Long = 2
            let c = 3
            Print(ByReadOnlyReference.Number(a))
            Print(ByReadOnlyReference.Number(b))
            Print(ByReadOnlyReference.Number(c))
            Print(ByReadOnlyReference.Number(4))
            Print(ByReadOnlyReference.Number(b + 3L))
            Print(ByReadOnlyReference.Variable(c))
            Print(ByReadOnlyReference.Variable(5))
            Print(ByReadOnlyReference.Object("text"))
            Print(ByReadOnlyReference.Object(6))
            let text = "variable"
            Print(ByReadOnlyReference.Object(text))
            Print(Pass(7, Spot(8)))
            Print(ByReadOnlyReference(c).Field)
        }
        """, "in 1\nin 2\nin 3\nin 4\nin 5\nref readonly 3\nref readonly 5\nin text\nin 6\nin variable\nin 7 9\n3\n");

    [Fact]
    public Task Variable_IsPassedByReference() => AssertProgramRunsAsync("""
        func Parameter(n: Int): Bool = ByReadOnlyReference.AreSame(n, n)
        func Main() {
            var a = 1
            let b = 1
            let o = ByReadOnlyReference()
            let numbers = Arrays.Numbers()
            let words = "a b".Split(" ")
            var spot = Spot(1)
            Print(ByReadOnlyReference.AreSame(a, a))
            Print(ByReadOnlyReference.AreSame(b, b))
            Print(Parameter(1))
            Print(ByReadOnlyReference.AreSame(o.Field, o.Field))
            Print(ByReadOnlyReference.AreSame(numbers[1], numbers[1]))
            Print(ByReadOnlyReference.AreSame(spot.X, spot.X))
            Print(ByReadOnlyReference.AreSame(second: o.Field, first: o.Field))
            Print(ByReadOnlyReference.AreSame(second: numbers[0], first: numbers[0]))
            Print(ByReadOnlyReference.AreSameText(ByReadOnlyReference.Shared, ByReadOnlyReference.Shared))
            Print(ByReadOnlyReference.AreSameText(second: ByReadOnlyReference.Shared, first: ByReadOnlyReference.Shared))
            Print("different")
            Print(ByReadOnlyReference.AreSameText(words[0], words[0]))
            Print(ByReadOnlyReference.AreSame(a, b))
            Print(ByReadOnlyReference.AreSame(1, 1))
            Print(ByReadOnlyReference.AreSame(o.Fixed, o.Fixed))
            Print(ByReadOnlyReference.AreSame(o.Volatile, o.Volatile))
            Print(ByReadOnlyReference.AreSame(o.Property, o.Property))
        }
        """, $"{string.Concat(Enumerable.Repeat("true\n", 10))}different\n{string.Concat(Enumerable.Repeat("false\n", 6))}");

    [Fact]
    public Task ReferencedVariable_IsReadWhenTheMethodRuns() => AssertBodyRunsAsync("""
        let o = ByReadOnlyReference()
        var n = 1
        Print(o.Pair(n, n++))
        Print(o.Pair(second: n++, first: n))
        Print(o.Pair(o.Field, o.Change()))
        Print(o.Pair(second: o.Change(), first: o.Field))
        Print(o.Pair(n + 0, n++))
        """, "2 1\n3 2\n2 0\n3 0\n3 3\n");

    [Fact]
    public Task Arguments_AreEvaluatedOnceInSourceOrder() => AssertProgramRunsAsync("""
        func Next(n: Int): Int {
            Print("next $n")
            return n
        }
        func Get(name: String, o: ByReadOnlyReference): ByReadOnlyReference {
            Print(name)
            return o
        }
        func Main() {
            let o = ByReadOnlyReference()
            let numbers = Arrays.Numbers()
            var i = 0
            Print(ByReadOnlyReference.Mixed(Next(1), Next(2), Next(3)))
            Print(ByReadOnlyReference.Mixed(third: Next(1), second: Next(2), first: Next(3)))
            Print(ByReadOnlyReference.Mixed(third: numbers[i++], second: i, first: numbers[i++]))
            Print(ByReadOnlyReference.Mixed(third: Get("a", o).Field, first: Get("b", o).Field, second: i))
            for k in 1...2 {
                Print(ByReadOnlyReference.Mixed(k + 10, k, k))
            }
        }
        """, """
        next 1
        next 2
        next 3
        1 2 3
        next 1
        next 2
        next 3
        3 2 1
        2 1 1
        a
        b
        1 2 1
        11 1 1
        12 2 2

        """);

    [Theory]
    [InlineData("ByReadOnlyReference.Mixed(third: ByReadOnlyReference.Missing().Field, second: 1, first: Next())", typeof(NullReferenceException))]
    [InlineData("ByReadOnlyReference.Mixed(third: Arrays.Numbers()[3], second: 1, first: Next())", typeof(IndexOutOfRangeException))]
    [InlineData("ByReadOnlyReference.Mixed(Arrays.Numbers()[3], 1, Next())", typeof(IndexOutOfRangeException))]
    [InlineData("ByReadOnlyReference.Mixed(third: Unready.Spot.X, second: 1, first: Next())", typeof(TypeInitializationException))]
    public async Task VariableThatIsNotThere_FailsBeforeTheArgumentsAfterIt(string call, Type exception)
    {
        var result = await RunAsync($$"""
            func Next(): Int {
                Print("next")
                return 1
            }
            func Main() { Print({{call}}) }
            """, options: WithLibrary);

        Assert.IsType(exception, result.Exception);
        Assert.Empty(result.Output);
    }

    [Fact]
    public Task OmittedArguments_TakeTheirDefaults() => AssertBodyRunsAsync("""
        Print(ByReadOnlyReference.Optional())
        Print(ByReadOnlyReference.Optional(1))
        Print(ByReadOnlyReference.Optional(place: Spot(2)))
        """, "7 0\n1 0\n7 2\n");

    [Fact]
    public Task Indexer_TakesReferences() => AssertBodyRunsAsync("""
        let o = ByReadOnlyReference()
        let spot = Spot(10)
        Print(o[spot])
        o[spot] = 2
        Print(o.Field)
        o[Spot(1)] += 5
        Print(o.Field)
        """, "11\n20\n26\n");

    [Fact]
    public Task CompoundAssignment_PassesTheVariableToBothAccessors() => AssertBodyRunsAsync("""
        let s = Shifter()
        s[s.Field] += 1
        s.Field = 4
        s[s.Field]++
        s[5] += 2
        s[s.Field + 0] += 3
        """, "get 3\nset 10 = 2\nget 4\nset 10 = 2\nget 5\nset 5 = 3\nget 10\nset 10 = 4\n");

    [Fact]
    public Task ElementOfAnArrayOfAMoreDerivedType_CanBePassed() => AssertBodyRunsAsync("""
        Print(ByReadOnlyReference.Object(Arrays.Covariant()[0]))
        """, "in first\n");

    [Fact]
    public Task ArgumentThatNeverCompletes_LeavesTheFunction() => AssertProgramRunsAsync("""
        func F(stop: Bool): String {
            Print(ByReadOnlyReference.Number(stop ? return "stopped" : 1))
            Print(ByReadOnlyReference.Mixed(1, 2, return "done"))
        }
        func Main() {
            Print(F(true))
            Print(F(false))
        }
        """, "stopped\nin 1\ndone\n");

    /// <summary>
    /// An overload that takes a value is chosen over one that takes a reference to a variable of the same type.
    /// </summary>
    [Fact]
    public Task OverloadByValue_WinsATie() => AssertBodyRunsAsync("""
        let number = 2.5
        Print(ByReadOnlyReference.Tied(1))
        Print(ValueOrReference.Variable(1.5))
        Print(ValueOrReference.Variable(number))
        Print(ValueOrReference.Several(1, 2))
        Print(ValueOrReference.Named(second: 5))
        Print(ValueOrReference.Omitted(1, 3))
        Print(ValueOrReference.Unrelated(1, "text"))
        """, "value 1\nvalue 1.5\nvalue 2.5\nin 1, value 2\n1, value 5\n1, value 3\nvalue 1 text\n");

    [Fact]
    public Task ConstructorAndIndexerByValue_WinATie() => AssertProgramRunsAsync("""
        class Derived : ValueOrReference(3.5)
        func Main() {
            let o = ValueOrReference(1.5)
            Print(o.Created)
            Print(Derived().Created)
            Print(o[2.5])
            o[2.5] = "new"
            o[2.5] += "!"
        }
        """, "value 1.5\nvalue 3.5\nvalue 2.5\nvalue 2.5 = new\nvalue 2.5 = value 2.5!\n");

    [Fact]
    public Task MembersByValueOfAnotherInterface_WinATie() => AssertProgramRunsAsync("""
        class Both : ITakesReference, ITakesValue {
            func Get(): String = super.Take(5.5)
        }
        func Main() {
            let o: ITakesEither = TakesEither()
            Print(o.Take(1.5))
            Print(o[2.5])
            Print(Both().Take(3.5))
            Print((o as ITakesReference).Take(4.5))
            Print(Both().Get())
        }
        """, "value 1.5\nvalue 2.5\nvalue 3.5\nin 4.5\nvalue 5.5\n");

    /// <summary>The names put the argument in different places of one method that two interfaces declare (rule 4.17.6).</summary>
    [Fact]
    public Task DeclarationWhoseNamePassesTheArgumentByValue_WinsATie() => AssertBodyRunsAsync("""
        let o: ISwappedNames = SwappedNames()
        Print(o.Swapped(first: 6))
        Print(o.Swapped(second: 7))
        """, "by value 6 3\nby reference 1 7\n");

    /// <summary>The types of the parameters and the defaults come first.</summary>
    [Fact]
    public Task OverloadByReference_WinsWhereItFitsBetter() => AssertBodyRunsAsync("""
        Print(ValueOrReference.Exact(1))
        Print(ValueOrReference.Default(1))
        """, "in int 1\nin 1\n");

    /// <summary>
    /// The first overload is the only one that none is more specific than, and ties with the third. Taking a value can choose the
    /// first of these, but not the third, because the second is more specific than it (rule 4.17.2).
    /// </summary>
    [Fact]
    public Task OverloadByValue_WinsATieOnlyIfNoneIsMoreSpecificThanIt() => AssertBodyRunsAsync("""
        let list = System.Collections.ArrayList()
        Print(ValueOrReference.FirstByValue(list, list, 1))
        """, "first\n");

    [Theory]
    [InlineData("let n: Int; ByReadOnlyReference.Variable(n)", "SILK2030 2:42: Variable 'n' must be assigned before it is used")]
    [InlineData("ByReadOnlyReference.Number(\"a\")", "SILK2007 2:28: Argument for parameter 'value' of 'ByReadOnlyReference.Number': cannot convert type 'String' to 'Long'")]
    [InlineData("ValueOrReference.Opposite(1, 2)", "SILK2056 2:18: The call to 'ValueOrReference.Opposite' is ambiguous between 2 overloads")]
    [InlineData("let list = System.Collections.ArrayList(); ValueOrReference.LastByValue(list, list, 1)", "SILK2056 2:61: The call to 'ValueOrReference.LastByValue' is ambiguous between 2 overloads")]
    [InlineData("ValueOrReference.Variable(missing)", "SILK2001 2:27: The name 'missing' does not exist in the current context")]
    [InlineData("ValueOrReference.Omitted(1)", "SILK2056 2:18: The call to 'ValueOrReference.Omitted' is ambiguous between 2 overloads")]
    public void ArgumentThatDoesNotFit_IsAnError(string statement, string expected)
        => AssertDiagnostics(WithLibrary, $"func Main() {{\n{statement}\n}}", expected);
}

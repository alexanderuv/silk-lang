using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Arguments of <c>ref</c> and <c>out</c> parameters, marked with <c>&amp;</c>.
/// </summary>
public sealed class ReferenceArgumentTests
{
    /// <summary>
    /// Runs a <c>Main</c> of <paramref name="body"/>, whose first line is line 2, that can use the library.
    /// </summary>
    private static Task AssertBodyRunsAsync(string body, string expectedOutput)
        => AssertProgramRunsAsync($"func Main() {{\n{body}\n}}", expectedOutput);

    private static Task AssertProgramRunsAsync(string source, string expectedOutput)
        => AssertRunsAsync(source, expectedOutput, WithLibrary);

    /// <summary>
    /// Asserts what is wrong in a <c>Main</c> of <paramref name="statements"/>, which start on line 2.
    /// </summary>
    private static void AssertErrors(string statements, params string[] expected)
        => AssertDiagnostics(WithLibrary, $"func Main() {{\n{statements}\n}}", expected);

    // ---- Locals ----

    [Fact]
    public Task OutArgument_AssignsALocal() => AssertBodyRunsAsync("""
        var unassigned: Int
        var assigned = 1
        let once: Int
        Print(Int.TryParse("5", &unassigned))
        Print(Int.TryParse("6", &assigned))
        Print(Int.TryParse("7", &once))
        Print("$unassigned $assigned $once")
        Print(Int.TryParse("x", &assigned))
        Print(assigned)
        var rest: Int
        Print(Math.DivRem(7, 2, result: &rest))
        Print(rest)
        """, "true\ntrue\ntrue\n5 6 7\nfalse\n0\n3\n1\n");

    [Fact]
    public Task RefArgument_IsReadAndChanged() => AssertProgramRunsAsync("""
        import System.Threading
        func Main() {
            var n = 5
            Print(Interlocked.Increment(&n))
            Print(n)
            Print(Interlocked.Exchange(&n, 9))
            var long: Long = 1
            Interlocked.Increment(&long)
            Print("$n $long")
            var a = 1
            var b = 2
            ByReference.Swap(&a, &b)
            Print("$a $b")
            Print(ByReference.Add(&a, a))
            var made = "none"
            let o = ByReference(&a, &made)
            Print("${o.Field} $a $made")
        }
        """, "6\n6\n6\n9 2\n2 1\n4\n4 5 created\n");

    [Fact]
    public Task Locals_OfEveryKindOfType() => AssertBodyRunsAsync("""
        var number: UInt8
        var letter: Char
        var flag: Bool
        var day: DayOfWeek
        ByReference.Narrow(&number, &letter, &flag, &day)
        Print("$number $letter $flag $day")
        var spot = Spot(1)
        ByReference.Move(&spot, 4)
        Print(spot.X)
        ByReference.Place(&spot)
        Print(spot.X)
        var any: Any
        ByReference.Make(&any)
        Print(any)
        var parts = "a".Split(" ")
        ByReference.Split("b c d", &parts)
        Print("${parts.Length}${parts[2]}")
        var text: String? = "text"
        ByReference.Forget(&text)
        Print(text)
        var found: Int
        ByReference.FindNumber(&found)
        Print(found)
        """, "200 c true Friday\n5\n9\nmade\n3d\nnull\n5\n");

    [Fact]
    public Task LocalInALoop_IsAssignedAgain() => AssertBodyRunsAsync("""
        var sum = 0
        for i in 1...3 {
            let n: Int
            if Int.TryParse("${i * 10}", &n) && n > 10 { sum += n }
        }
        Print(sum)
        """, "50\n");

    // ---- Fields and elements ----

    [Fact]
    public Task FieldOrElement_IsPassedItself() => AssertBodyRunsAsync("""
        let o = ByReference()
        ByReference.Add(&o.Field, 10)
        ByReference.Add(&ByReference.Shared, 20)
        ByReference.Add(&o.Volatile, 30)
        Print("${o.Field} ${ByReference.Shared} ${o.Volatile}")
        let numbers = Arrays.Numbers()
        ByReference.Add(&numbers[1], 40)
        ByReference.Get(&numbers[2])
        Print("${numbers[0]} ${numbers[1]} ${numbers[2]}")
        let words = "a b".Split(" ")
        ByReference.Mixed(&numbers[0], "", &words[1])
        Print("${numbers[0]} ${words[1]}")
        var line = Line()
        ByReference.Add(&line.From.X, 5)
        ByReference.Move(&line.From, 1)
        let fields = Fields()
        ByReference.Add(&fields.Spot.X, 7)
        ByReference.Add(&ByReference.SharedSpot.X, 8)
        Print("${line.From.X} ${fields.Spot.X} ${ByReference.SharedSpot.X}")
        """, "11 22 35\n1 42 7\n10 b!\n6 7 8\n");

    [Fact]
    public Task ElementThatIsAnArray_IsPassedItself() => AssertBodyRunsAsync("""
        let numbers = Arrays.NestedNumbers()
        ByReference.Count(&numbers[0])
        Print("${numbers[0][0]} ${numbers[0].Length}")
        let words = Arrays.Nested()
        ByReference.Split("x y z", &words[1])
        ByReference.Split(parts: &words[0], text: words[1][2])
        Print("${words[0][0]} ${words[0].Length} ${words[1][1]}")
        """, "9 2\nz 1 y\n");

    [Fact]
    public Task Operands_AreEvaluatedOnceInSourceOrder() => AssertProgramRunsAsync("""
        func Next(n: Int): Int {
            Print("next $n")
            return n
        }
        func Get(name: String, o: ByReference): ByReference {
            Print(name)
            return o
        }
        func Main() {
            let o = ByReference()
            let numbers = Arrays.Numbers()
            var i = 0
            ByReference.Add(&numbers[i++], i)
            Print("$i ${numbers[0]}")
            ByReference.Add(amount: Next(5), value: &Get("a", o).Field)
            Print(ByReference.Mixed(&Get("b", o).Field, Next(1).ToString(), &Get("c", o).Text))
            Print(ByReference.Mixed(text: &Get("d", o).Text, number: &numbers[Next(2)], middle: Next(3).ToString()))
            Print("${o.Field} ${o.Text} ${numbers[2]}")
            i = 0
            Print(ByReference.Mixed(text: &"x y".Split(" ")[i++], middle: "${i++}", number: &numbers[i]))
        }
        """, """
        1 2
        next 5
        a
        b
        next 1
        c
        6 1 text
        d
        next 2
        next 3
        3 3 text!
        60 text!! 30
        30 1 x

        """);

    [Fact]
    public Task ReorderedArguments_SeeWhatRanBeforeThem() => AssertBodyRunsAsync("""
        let o = ByReference()
        var n = 1
        Print(o.Pair(n, &n))
        Print(o.Pair(variable: &n, value: n))
        Print(o.Pair(variable: &n, value: n++))
        Print(o.Pair(variable: &o.Field, value: o.Change()))
        Print(n)
        Print(o.Field)
        var first: Int
        var second: Int
        ByReference.GetBoth(second: &second, first: &first)
        Print("$first $second")
        """, "1 1\n2 2\n3 4\n0 2\n5\n3\n1 2\n");

    [Fact]
    public Task FieldAssignedByATry_IsOneOfTheObjectBeforeIt() => AssertBodyRunsAsync("""
        var o = ByReference()
        let first = o
        first.Field = 5
        o.Field = try { o = ByReference(); Int.Parse("a") } catch { 7 }
        Print("${first.Field} ${o.Field}")
        """, "7 1\n");

    /// <summary>
    /// The array and the index of an element are those before a <c>try</c>, and the element is the variable itself.
    /// </summary>
    [Fact]
    public Task ElementBesideATry_IsTheOneBeforeIt() => AssertProgramRunsAsync("""
        func Fail(): Int = Int.Parse("a")

        func Main() {
            var spots = Arrays.Spots()
            let first = spots
            spots[0].X = try {
                spots = Arrays.Spots()
                Fail()
            } catch {
                7
            }
            Print("${first[0].X} ${spots[0].X}")
            spots[try {
                1
            } catch {
                0
            }].X += try {
                spots[1].X = 50
                Fail()
            } catch {
                2
            }
            Print(spots[1].X)
            Print(spots[try {
                Fail()
            } catch {
                1
            }].Move(try {
                spots[1].X = 10
                5
            } catch {
                0
            }))
            Print(ByReference.Add(&spots[try {
                1
            } catch {
                0
            }].X, try {
                spots[1].X = 20
                Fail()
            } catch {
                5
            }))
            Print(spots[1].X * 10 + try {
                spots[1].X = 0
                1
            } catch {
                2
            })
        }
        """, "7 1\n4\n15\n25\n251\n");

    [Theory]
    [InlineData("ByReference.Add(&ByReference.Missing().Field, Next())", typeof(NullReferenceException))]
    [InlineData("ByReference.Add(&Arrays.Numbers()[3], Next())", typeof(IndexOutOfRangeException))]
    [InlineData("ByReference.Add(&ByReference.Missing().Field, try { Next() } catch { 2 })", typeof(NullReferenceException))]
    [InlineData("ByReference.Add(&Arrays.Numbers()[3], try { Next() } catch { 2 })", typeof(IndexOutOfRangeException))]
    [InlineData("ByReference.Mixed(text: &ByReference.Missing().Text, middle: \"\", number: &Arrays.Numbers()[Next()])", typeof(NullReferenceException))]
    [InlineData("ByReference.Mixed(text: &\"a\".Split(\" \")[1], middle: \"\", number: &Arrays.Numbers()[Next()])", typeof(IndexOutOfRangeException))]
    [InlineData("ByReference.Make(&Arrays.Covariant()[0])", typeof(ArrayTypeMismatchException))] // As in C#
    public async Task VariableThatIsNotThere_FailsWhenItsTurnComes(string call, Type exception)
    {
        var result = await RunAsync($$"""
            func Next(): Int {
                Print("next")
                return 1
            }
            func Main() { {{call}} }
            """, options: WithLibrary);

        Assert.IsType(exception, result.Exception);
        Assert.Empty(result.Output);
    }

    [Fact]
    public Task ArgumentThatNeverCompletes_LeavesTheFunction() => AssertProgramRunsAsync("""
        func F(stop: Bool): String {
            let numbers = Arrays.Numbers()
            ByReference.Add(&numbers[0], stop ? return "stopped" : 1)
            ByReference.Mixed(text: &ByReference().Text, middle: return "done", number: &numbers[1])
        }
        func Main() {
            Print(F(true))
            Print(F(false))
        }
        """, "stopped\ndone\n");

    // ---- Overloads ----

    [Fact]
    public Task Marker_ChoosesTheOverload() => AssertBodyRunsAsync("""
        var n = 1
        var long: Long = 2
        Print(ByReference.Choose(n))
        Print(ByReference.Choose(&n))
        Print(ByReference.Choose(&long))
        Print(ByReference.Choose(true ? n : 0))
        Print("$n $long")
        """, "value 1\nref 1\nref long 2\nvalue 2\n2 3\n");

    [Theory]
    [InlineData("var n = 1; ByReference.Tied(&n, \"a\")", "SILK2056 2:24: The call to 'ByReference.Tied' is ambiguous between 2 overloads")]
    [InlineData("var n: Int16 = 1; ByReference.Choose(&n)", "SILK2055 2:31: No overload of 'ByReference.Choose' accepts these arguments")]
    [InlineData("ByReference.Choose(&nope)", "SILK2001 2:21: The name 'nope' does not exist in the current context")]
    [InlineData("ByReference.Either(nope)", "SILK2001 2:20: The name 'nope' does not exist in the current context")]
    [InlineData("ByReference.Either(&nope)", "SILK2001 2:21: The name 'nope' does not exist in the current context")]
    // The arguments of the first call fit only the hidden method by their '&', and those of the second neither.
    [InlineData("StaticMeter().Adjust(first: &nope, second: nope)",
        "SILK2001 2:30: The name 'nope' does not exist in the current context", "SILK2001 2:44: The name 'nope' does not exist in the current context")]
    [InlineData("StaticMeter().Adjust(first: nope, second: nope)",
        "SILK2001 2:29: The name 'nope' does not exist in the current context", "SILK2001 2:43: The name 'nope' does not exist in the current context")]
    [InlineData("var n = 1; Math.Max(&n, 1)", "SILK2055 2:17: No overload of 'Math.Max' accepts these arguments")]
    [InlineData("Math.Max(&nope, 1)", "SILK2001 2:11: The name 'nope' does not exist in the current context")]
    [InlineData("var n = 1; ByReference.FindNullable(&n)", "SILK2094 2:38: Parameter 'found' of 'ByReference.FindNullable' needs a variable of type 'Int?', not 'Int'")]
    [InlineData("var n = 1; ByReference.FindAny(&n)", "SILK2068 2:24: 'ByReference.FindAny' needs generic methods, which is not yet supported by the compiler")]
    [InlineData("ByReference.Optional()", "SILK2050 2:22: No argument for parameter 'value' of 'ByReference.Optional'")]
    public void CallWithoutAMatchingOverload_IsAnError(string statement, params string[] expected) => AssertErrors(statement, expected);

    /// <summary>
    /// An error in the index does not change that the element is a variable.
    /// </summary>
    [Fact]
    public void ElementWithAnErrorInItsIndex_NeedsAnAmpersand() => AssertErrors(
        "let a = Decimal.GetBits(Decimal(1)); Int.TryParse(\"5\", a[1 ? 0 : 1])",
        "SILK2091 2:56: Parameter 'result' of 'Int.TryParse' is passed by reference; write '&' before the argument",
        "SILK2029 2:58: A condition must be of type 'Bool', not 'Int'");

    [Theory]
    // A missing '&', and one that does not belong.
    [InlineData("var n = 1; Int.TryParse(\"5\", n)", "SILK2091 2:30: Parameter 'result' of 'Int.TryParse' is passed by reference; write '&' before the argument")]
    [InlineData("Int.TryParse(\"5\", result: 1)", "SILK2091 2:27: Parameter 'result' of 'Int.TryParse' is passed by reference; pass a variable with '&'")]
    [InlineData("let n = 1; Int.TryParse(\"5\", n)", "SILK2091 2:30: Parameter 'result' of 'Int.TryParse' is passed by reference; pass a variable with '&'")]
    [InlineData("var n = 1; Double.TryParse(\"5\", n)", "SILK2091 2:33: Parameter 'result' of 'Double.TryParse' is passed by reference; pass a variable with '&'")]
    [InlineData("var n: Int; Int.TryParse(\"5\", n); Print(n)", "SILK2091 2:31: Parameter 'result' of 'Int.TryParse' is passed by reference; write '&' before the argument")]
    [InlineData("var n = 1; Print(&n)", "SILK2092 2:18: Parameter 'value' of 'Print' is not passed by reference; remove '&'")]
    [InlineData("Print(&1)", "SILK2092 2:7: Parameter 'value' of 'Print' is not passed by reference; remove '&'")]
    [InlineData("var n = 1; Math.Sqrt(d: &n)", "SILK2092 2:25: Parameter 'd' of 'Math.Sqrt' is not passed by reference; remove '&'")]
    [InlineData("var n = 1; ByReadOnlyReference.Variable(&n)", "SILK2092 2:41: Parameter 'value' of 'ByReadOnlyReference.Variable' is not passed by reference; remove '&'")]
    // What is no variable.
    [InlineData("ByReference.Marshalled(&ByReference().Property)", "SILK2093 2:25: '&' needs a variable, and a property is not one")]
    [InlineData("ByReference.Marshalled(&ByReference().WriteOnly)", "SILK2093 2:25: '&' needs a variable, and a property is not one")]
    [InlineData("ByReference.Forget(&ByReference().Nickname)", "SILK2093 2:21: '&' needs a variable, and a property is not one")]
    [InlineData("ByReference.Marshalled(&ByReference()[0])", "SILK2093 2:25: '&' needs a variable, and a subscript is not one")]
    [InlineData("ByReference.Marshalled(&ByReference()[\"a\"])", "SILK2093 2:25: '&' needs a variable, and a subscript is not one")]
    [InlineData("ByReference.Marshalled(&Int.Parse(\"1\"))", "SILK2093 2:25: '&' needs a variable, and the result of a call is not one")]
    [InlineData("ByReference.Forget(&Console.ReadLine())", "SILK2093 2:21: '&' needs a variable, and the result of a call is not one")]
    [InlineData("ByReference.Marshalled(&Print(1))", "SILK2093 2:25: '&' needs a variable, and the result of a call is not one")]
    [InlineData("ByReference.Marshalled(&5)", "SILK2093 2:25: '&' needs a variable, and a literal is not one")]
    [InlineData("var n = 1; ByReference.Marshalled(&(n))", "SILK2093 2:36: '&' needs a variable, and an expression in parentheses is not one")]
    [InlineData("var n = 1; ByReference.Marshalled(&(true ? n : n))", "SILK2093 2:36: '&' needs a variable, and an expression in parentheses is not one")]
    [InlineData("var n = 1; ByReference.Marshalled(&n++)", "SILK2093 2:36: '&' needs a variable, and an expression is not one")]
    [InlineData("ByReference.Marshalled(&Math)", "SILK2064 2:25: 'Math' is a type and cannot be used as a value")]
    [InlineData("ByReference.Marshalled(&System.Math)", "SILK2064 2:25: 'System.Math' is a type and cannot be used as a value")]
    [InlineData("ByReference.Marshalled(&Math.Abs)", "SILK2084 2:30: 'Math.Abs' is a method and must be called")]
    // A variable of another type.
    [InlineData("var x: Long; Int.TryParse(\"5\", &x); Print(x)", "SILK2094 2:33: Parameter 'result' of 'Int.TryParse' needs a variable of type 'Int', not 'Long'")]
    [InlineData("var s = \"\"; ByReference.Make(&s)", "SILK2094 2:31: Parameter 'value' of 'ByReference.Make' needs a variable of type 'Any', not 'String'")]
    [InlineData("var p = \"a\".Split(\" \"); ByReference.SplitSome(&p)", "SILK2094 2:48: Parameter 'parts' of 'ByReference.SplitSome' needs a variable of type 'Array<String?>', not 'Array<String>'")]
    // A variable that may not change.
    [InlineData("let n = 1; ByReference.Marshalled(&n)", "SILK2022 2:36: Cannot assign to 'n' because it is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("let n: Int; ByReference.Marshalled(&n)", "SILK2022 2:37: Cannot assign to 'n' because it is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("for i in 1...2 { ByReference.Marshalled(&i) }", "SILK2036 2:42: Cannot assign to loop variable 'i'; loop variables are immutable")]
    [InlineData("for i in 1...2 { ByReference.Get(&i) }", "SILK2036 2:35: Cannot assign to loop variable 'i'; loop variables are immutable")]
    [InlineData("try { } catch e: Exception { ByReference.MakeException(&e) }", "SILK2370 2:57: Cannot assign to catch variable 'e'; catch variables are immutable")]
    [InlineData("ByReference.Marshalled(&ByReference().Fixed)", "SILK2085 2:39: Cannot assign to 'ByReference.Fixed' because it is a read-only field")]
    [InlineData("ByReference.Get(&ByReference.Constant)", "SILK2085 2:30: Cannot assign to 'ByReference.Constant' because it is a constant")]
    [InlineData("let s = Spot(1); ByReference.Marshalled(&s.X)", "SILK2087 2:44: Cannot change 'X' because 's' is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("ByReference.Marshalled(&Fields.Origin.X)", "SILK2087 2:39: Cannot change 'X' because 'Origin' is a read-only field")]
    // A variable that may become null, or be null already.
    [InlineData("var t = \"\"; ByReference.Find(\"a\", &t); Print(t)", "SILK2094 2:36: Parameter 'found' of 'ByReference.Find' needs a variable of type 'String?', not 'String'")]
    [InlineData("var t: String; ByReference.FindMaybe(found: &t); Print(t)", "SILK2094 2:46: Parameter 'found' of 'ByReference.FindMaybe' needs a variable of type 'String?', not 'String'")]
    [InlineData("var t: String; ByReference.FindWhen(&t)", "SILK2094 2:38: Parameter 'found' of 'ByReference.FindWhen' needs a variable of type 'String?', not 'String'")]
    [InlineData("ByReference.Clear(&ByReference().Text)", "SILK2094 2:20: Parameter 'text' of 'ByReference.Clear' needs a variable of type 'String?', not 'String'")]
    [InlineData("ByReference.Clear(&\"a\".Split(\" \")[0])", "SILK2094 2:20: Parameter 'text' of 'ByReference.Clear' needs a variable of type 'String?', not 'String'")]
    [InlineData("var u: Uri; Uri.TryCreate(\"a\", UriKind.Absolute, &u)", "SILK2055 2:17: No overload of 'Uri.TryCreate' accepts these arguments")]
    [InlineData("ByReference.Forget(&ByReference().Text)", "SILK2094 2:21: Parameter 'text' of 'ByReference.Forget' needs a variable of type 'String?', not 'String'")]
    public void ArgumentThatCannotBePassed_IsOneError(string statement, string expected) => AssertErrors(statement, expected);

    [Theory]
    [InlineData("ByReference.Marshalled(&n)")]
    [InlineData("ByReference.Get(&n)")]
    public void Parameter_CannotBePassed(string call) => AssertDiagnostics(
        WithLibrary,
        $"func F(n: Int) {{\n{call}\n}}\nfunc Main() {{ }}",
        $"SILK2023 2:{call.IndexOf('n', call.IndexOf('&')) + 1}: Cannot assign to 'n' because it is a parameter; copy it into a 'var' first");

    /// <summary>
    /// In an initializer there is no place for a variable, so there is no advice to use one.
    /// </summary>
    [Fact]
    public void ErrorWhereThereCanBeNoLocal_HasNoAdvice()
        => AssertDiagnostics(
            WithLibrary,
            "let P = Int.TryParse(\"5\", result: 0)\nclass C(n: Int) { let M: Int = n++ }\nfunc Main() { }",
            "SILK2091 1:35: Parameter 'result' of 'Int.TryParse' is passed by reference",
            "SILK2023 2:32: Cannot assign to 'n' because it is a parameter");

    // ---- Which locals are assigned ----

    [Theory]
    [InlineData("let n = 1; Int.TryParse(\"5\", &n)", "SILK2031 2:31")]
    [InlineData("let n: Int; ByReference.Get(&n); ByReference.Get(&n)", "SILK2031 2:51")]
    [InlineData("let n: Int; ByReference.GetBoth(&n, &n)", "SILK2031 2:38")]
    [InlineData("let n: Int; while true { ByReference.Get(&n) }", "SILK2031 2:43")]
    [InlineData("let n: Int; if Environment.HasShutdownStarted { ByReference.Get(&n) }; ByReference.Get(&n)", "SILK2031 2:89")]
    public void LetThatMayBeAssigned_IsAnErrorForAnOutParameter(string statements, string expected)
        => AssertErrors(statements, $"{expected}: Cannot assign to 'n' because it is declared with 'let' and may already have been assigned");

    [Fact]
    public Task RefArgument_IsReadWhenTheCallRuns() => AssertBodyRunsAsync("""
        var a: Int
        Print(ByReference.Add(amount: Math.DivRem(7, 2, result: &a), value: &a))
        var b: Int
        Print(ByReference.Add(&b, Math.DivRem(7, 2, result: &b)))
        var c: Int
        Print(ByReference().Pair(variable: &c, value: Math.DivRem(7, 2, result: &c)))
        var d: Int
        Print(ByReference.Mixed(text: &ByReference().Text, middle: ByReference.Get(&d) ? "a" : "b", number: &d))
        """, "4\n4\n3 1\n7 a text\n");

    [Theory]
    [InlineData("var n: Int; ByReference.Marshalled(&n)", "SILK2030 2:37")]
    [InlineData("var n: Int; ByReference.Get(&n, n)", "SILK2030 2:33")]
    [InlineData("var n: Int; ByReference.Get(result: n, value: &n)", "SILK2030 2:37")]
    [InlineData("var n: Int; ByReference().Pair(n, &n)", "SILK2030 2:32")]
    [InlineData("var n: Int; ByReference.Get(&n, ByReference.Add(&n, 1))", "SILK2030 2:50")]
    [InlineData("var n: Int; if Environment.HasShutdownStarted && ByReference.Get(&n) { }; Print(n)", "SILK2030 2:81")]
    public void UnassignedLocal_IsReadBeforeTheCall(string statements, string expected)
        => AssertErrors(statements, $"{expected}: Variable 'n' must be assigned before it is used");

    [Theory]
    [InlineData("if ByReference.Nope(&n) { Print(n) }", "SILK2065 3:16: The type 'ByReference' has no member named 'Nope'")]
    [InlineData("if !ByReference.Get(&n, \"a\") { return }; Print(n)", "SILK2007 3:25: Argument for parameter 'result' of 'ByReference.Get': cannot convert type 'String' to 'Int'")]
    [InlineData("Nope.Get(&n); Print(n)", "SILK2001 3:1: The name 'Nope' does not exist in the current context")]
    // The call binds, and what is around it does not.
    [InlineData("if ByReference.Get(&n) && nope { Print(n) }", "SILK2001 3:27: The name 'nope' does not exist in the current context")]
    [InlineData("Nope(ByReference.Get(&n)); Print(n)", "SILK2002 3:1: The function 'Nope' does not exist")]
    [InlineData("Print(ByReference.Get(&n).Nope); Print(n)", "SILK2065 3:27: The type 'Bool' has no member named 'Nope'")]
    [InlineData("let b = Math.DivRem(7, 2, result: &n) + true; Print(n)", "SILK2020 3:39: Operator '+' cannot be applied to operands of type 'Int' and 'Bool'")]
    [InlineData("if Math.DivRem(7, 2, result: &n) { Print(n) }", "SILK2029 3:4: A condition must be of type 'Bool', not 'Int'")]
    [InlineData("let s: String = ByReference.Get(&n); Print(n)", "SILK2009 3:17: Cannot convert type 'Bool' to 'String'")]
    [InlineData("Print(Arrays.Numbers()[ByReference.Get(&n)]); Print(n)", "SILK2007 3:24: Argument for parameter 'index' of 'Array<Int>.subscript': cannot convert type 'Bool' to 'Int'")]
    [InlineData("Print(Math.Max(Math.DivRem(7, 2, &n), \"a\")); Print(n)", "SILK2055 3:12: No overload of 'Math.Max' accepts these arguments")]
    [InlineData("ByReference.Marshalled(&ByReference.Nope(&n)); Print(n)", "SILK2065 3:37: The type 'ByReference' has no member named 'Nope'")]
    public void CallThatFailsToBind_MayHaveAssignedTheVariable(string statements, params string[] expected)
        => AssertErrors($"var n: Int\n{statements}", expected);
}

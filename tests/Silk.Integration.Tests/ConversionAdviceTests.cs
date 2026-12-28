using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// What the errors about a value of another type advise: each program has the error with the advice, and runs once that is followed as it
/// is written.
/// </summary>
public sealed class ConversionAdviceTests
{
    private static string InTest(string statement) => $$"""
        struct Point(var X: UInt8, var Y: Int)
        class Counter(var N: Int, var P: Point, var L: Long?)
        func Next(counter: Counter): Counter { counter.N++; return counter }
        func ShowInt(n: Int) { Print(n) }
        func ShowText(s: String) { Print(s) }
        func Test(n: Int, u: UInt32, l: Long, d: Double, f: Float, c: Char, a: Any, b: Bool, ni: Int?, nl: Long?, na: Any?, nu: UInt32?, counter: Counter) {
        {{statement}}
        }
        func Main() { Test(3, 2, 7, 2.5, 1.5f, 'c', 5, true, 4, 6, 8, 9, Counter(3, Point(1, 2), 11)) }
        """;

    private static async Task AssertAdviceAsync(string broken, string expected, string corrected, string output)
    {
        var (diagnostics, _) = CompileWithErrors(broken);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(expected, string.Join('\n', [$"{diagnostic.Descriptor.Id} {diagnostic.Message}", .. diagnostic.Notes.Select(static note => note.Message)]));
        await AssertRunsAsync(corrected, output);
    }

    /// <summary>
    /// The result of <c>x op= e</c> can only be converted with an <c>=</c>. Where the target would be evaluated twice, there is no example.
    /// </summary>
    [Theory]
    [InlineData("var i = 3; i *= 1.5; Print(i)", "Double", "Int", "write 'i = (i * 1.5).ToInt()'", "var i = 3; i = (i * 1.5).ToInt(); Print(i)", "4\n")]
    [InlineData("var i = 3; i -= d - 1; Print(i)", "Double", "Int", "write 'i = (i - (d - 1)).ToInt()'", "var i = 3; i = (i - (d - 1)).ToInt(); Print(i)", "1\n")]
    [InlineData("var i = 3; i *= (d - 1); Print(i)", "Double", "Int", "write 'i = (i * (d - 1)).ToInt()'", "var i = 3; i = (i * (d - 1)).ToInt(); Print(i)", "4\n")]
    [InlineData("var i = 3; i *= -d; Print(i)", "Double", "Int", "write 'i = (i * (-d)).ToInt()'", "var i = 3; i = (i * (-d)).ToInt(); Print(i)", "-7\n")]
    [InlineData("var i = 3; i += l; Print(i)", "Long", "Int", "write 'i = (i + l).ToInt()'", "var i = 3; i = (i + l).ToInt(); Print(i)", "10\n")]
    [InlineData("var x: Int8 = 127; x += 1; Print(x)", "Int", "Int8", "write 'x = (x + 1).ToInt8()'", "var x: Int8 = 127; x = (x + 1).ToInt8(); Print(x)", "-128\n")]
    [InlineData("var x = f; x /= d; Print(x)", "Double", "Float", "write 'x = (x / d).ToFloat()'", "var x = f; x = (x / d).ToFloat(); Print(x)", "0.6\n")]
    [InlineData("counter.N *= d; Print(counter.N)", "Double", "Int", "write 'counter.N = (counter.N * d).ToInt()'", "counter.N = (counter.N * d).ToInt(); Print(counter.N)", "7\n")]
    [InlineData("counter.P.X += 1; Print(counter.P.X)", "Int", "UInt8", "write 'counter.P.X = (counter.P.X + 1).ToUInt8()'", "counter.P.X = (counter.P.X + 1).ToUInt8(); Print(counter.P.X)", "2\n")]
    [InlineData("let x = Convert.FromHexString(\"0102\"); x[n - 2] += 1; Print(x[1])", "Int", "UInt8", "write 'x[n - 2] = (x[n - 2] + 1).ToUInt8()'", "let x = Convert.FromHexString(\"0102\"); x[n - 2] = (x[n - 2] + 1).ToUInt8(); Print(x[1])", "3\n")]
    [InlineData("Next(counter).N *= d; Print(counter.N)", "Double", "Int", "convert the result explicitly", "let next = Next(counter); next.N = (next.N * d).ToInt(); Print(counter.N)", "10\n")]
    public Task CompoundAssignment_IsWrittenOut(string broken, string from, string to, string advice, string corrected, string output)
        => AssertAdviceAsync(InTest(broken), $"SILK2026 Cannot implicitly convert type '{from}' to '{to}' because the conversion could lose data; {advice}", InTest(corrected), output);

    [Fact]
    public Task CompoundAssignmentOfSelf_IsWrittenOut() => AssertAdviceAsync(
        "class A(var N: Int) { func F() { self.N *= 1.5 } }\nfunc Main() { let a = A(3); a.F(); Print(a.N) }",
        "SILK2026 Cannot implicitly convert type 'Double' to 'Int' because the conversion could lose data; write 'self.N = (self.N * 1.5).ToInt()'",
        "class A(var N: Int) { func F() { self.N = (self.N * 1.5).ToInt() } }\nfunc Main() { let a = A(3); a.F(); Print(a.N) }",
        "4\n");

    /// <summary>
    /// An operation needs parentheses before the member that converts it. One that is too long for the message is not repeated.
    /// </summary>
    [Theory]
    [InlineData("l", "Long", "Int", "use 'ToInt()' to convert it", "l.ToInt()", "7\n")]
    [InlineData("d * n", "Double", "Int", "use '(d * n).ToInt()' to convert it", "(d * n).ToInt()", "7\n")]
    [InlineData("(d * n)", "Double", "Int", "use '(d * n).ToInt()' to convert it", "(d * n).ToInt()", "7\n")]
    [InlineData("n * d + n * d + n * d + n * d + n * d + n * d", "Double", "Int", "use '(...).ToInt()' to convert it", "(n * d + n * d + n * d + n * d + n * d + n * d).ToInt()", "45\n")]
    [InlineData("-d", "Double", "Int", "use '(-d).ToInt()' to convert it", "(-d).ToInt()", "-2\n")]
    [InlineData("n + 1", "Int", "Int8", "use '(n + 1).ToInt8()' to convert it", "(n + 1).ToInt8()", "4\n")]
    [InlineData("nl", "Long?", "Int?", "use '?.ToInt()' to convert it", "nl?.ToInt()", "6\n")]
    [InlineData("counter.L", "Long?", "Int?", "use '?.ToInt()' to convert it", "counter.L?.ToInt()", "11\n")]
    public Task Value_IsConvertedAsAWhole(string value, string from, string to, string advice, string corrected, string output) => AssertAdviceAsync(
        InTest($"let x: {to} = {value}; Print(x)"),
        $"SILK2026 Cannot implicitly convert type '{from}' to '{to}' because the conversion could lose data; {advice}",
        InTest($"let x: {to} = {corrected}; Print(x)"), output);

    /// <summary>A literal that does not fit the type has no conversion to it.</summary>
    [Theory]
    [InlineData("let x: Int = 5000000000L", "Cannot implicitly convert type 'Long' to 'Int' because the conversion could lose data")]
    [InlineData("let x: UInt32 = -1L", "Cannot implicitly convert type 'Long' to 'UInt32' because the conversion could lose data")]
    [InlineData("300 as UInt8", "'as' does not convert numbers")]
    public void LiteralThatDoesNotFit_HasNoAdvice(string statement, string expected)
        => Assert.Equal(expected, Assert.Single(CompileWithErrors(InTest(statement)).Diagnostics).Message);

    /// <summary>A cast throws for null, as <c>!!</c> does, unless its type is nullable.</summary>
    [Theory]
    [InlineData("let x: Long = ni as Long; Print(x)", "'as'", "!!.ToLong()", "let x: Long = ni!!.ToLong(); Print(x)", "4\n")]
    [InlineData("let x = ni as Long?; Print(x)", "'as'", "?.ToLong()", "let x = ni?.ToLong(); Print(x)", "4\n")]
    [InlineData("let x = ni as? Long; Print(x)", "'as?'", "?.ToLong()", "let x = ni?.ToLong(); Print(x)", "4\n")]
    [InlineData("let x = (n + 1) as Long; Print(x)", "'as'", "(n + 1).ToLong()", "let x = (n + 1).ToLong(); Print(x)", "4\n")]
    [InlineData("let x = -n as Long; Print(x)", "'as'", "(-n).ToLong()", "let x = (-n).ToLong(); Print(x)", "-3\n")]
    public Task Cast_IsReplacedByAConversion(string broken, string @operator, string conversion, string corrected, string output)
        => AssertAdviceAsync(InTest(broken), $"SILK2277 {@operator} does not convert numbers; use '{conversion}' to convert 'Int' to 'Long'", InTest(corrected), output);

    /// <summary>
    /// The target of a compound assignment can only be converted with an <c>=</c>, which an integer needs that would otherwise lose the
    /// fraction of the other operand, and a narrow one, because the result is no narrow integer.
    /// </summary>
    [Theory]
    [InlineData("Print(n + u)", "+", "Int", "UInt32", "convert one operand explicitly", "Print(n + u.ToInt())", "5\n")]
    [InlineData("var x = n; x += u; Print(x)", "+=", "Int", "UInt32", "convert the right operand explicitly", "var x = n; x += u.ToInt(); Print(x)", "5\n")]
    [InlineData("var x = u; x *= n + 1; Print(x)", "*=", "UInt32", "Int", "convert the right operand explicitly", "var x = u; x *= (n + 1).ToUInt32(); Print(x)", "8\n")]
    [InlineData("var x = d; x += l; Print(x)", "+=", "Double", "Long", "convert the right operand explicitly", "var x = d; x += l.ToDouble(); Print(x)", "9.5\n")]
    [InlineData("var x = n; x *= f; Print(x)", "*=", "Int", "Float", "write 'x = (x.ToFloat() * f).ToInt()'", "var x = n; x = (x.ToFloat() * f).ToInt(); Print(x)", "4\n")]
    [InlineData("var x = l; x *= d - 1; Print(x)", "*=", "Long", "Double", "write 'x = (x.ToDouble() * (d - 1)).ToLong()'", "var x = l; x = (x.ToDouble() * (d - 1)).ToLong(); Print(x)", "10\n")]
    [InlineData("counter.P.X += n; Print(counter.P.X)", "+=", "UInt8", "Int", "write 'counter.P.X = (counter.P.X.ToInt() + n).ToUInt8()'", "counter.P.X = (counter.P.X.ToInt() + n).ToUInt8(); Print(counter.P.X)", "4\n")]
    [InlineData("var x: Int8 = 5; x -= u; Print(x)", "-=", "Int8", "UInt32", "write 'x = (x - u.ToLong()).ToInt8()'", "var x: Int8 = 5; x = (x - u.ToLong()).ToInt8(); Print(x)", "3\n")]
    [InlineData("var x: Int8 = 5; x -= counter.P.X; Print(x)", "-=", "Int8", "UInt8", "write 'x = (x - counter.P.X.ToInt()).ToInt8()'", "var x: Int8 = 5; x = (x - counter.P.X.ToInt()).ToInt8(); Print(x)", "4\n")]
    [InlineData("var x = u; x += -1; Print(x)", "+=", "UInt32", "Int", "write 'x = (x.ToLong() + (-1)).ToUInt32()'", "var x = u; x = (x.ToLong() + (-1)).ToUInt32(); Print(x)", "1\n")]
    [InlineData("var x: UInt64 = 5000000000; x += -1; Print(x)", "+=", "UInt64", "Int", "write 'x = (x.ToLong() + (-1)).ToUInt64()'", "var x: UInt64 = 5000000000; x = (x.ToLong() + (-1)).ToUInt64(); Print(x)", "4999999999\n")]
    [InlineData("var x: UInt32 = 4000000000; x %= -7; Print(x)", "%=", "UInt32", "Int", "write 'x = (x.ToLong() % (-7)).ToUInt32()'", "var x: UInt32 = 4000000000; x = (x.ToLong() % (-7)).ToUInt32(); Print(x)", "3\n")]
    [InlineData("Next(counter).N *= f; Print(counter.N)", "*=", "Int", "Float", "use '=' and convert an operand and the result explicitly", "let next = Next(counter); next.N = (next.N.ToFloat() * f).ToInt(); Print(counter.N)", "6\n")]
    public Task Operands_AreConverted(string broken, string @operator, string left, string right, string advice, string corrected, string output)
    {
        var why = left is "Int" or "UInt32" or "UInt64" or "UInt8" or "Int8" && right != "Float" ? "signed and unsigned integers do not mix" : "neither converts to the other without losing data";
        return AssertAdviceAsync(InTest(broken), $"SILK2027 Operator '{@operator}' cannot be applied to operands of type '{left}' and '{right}' because {why}; {advice}", InTest(corrected), output);
    }

    [Theory]
    [InlineData("let x: Int = nl; Print(x)", "Long?", "Int", "'Long?' may be null; use '!!.ToInt()', or '?.ToInt()' with '??'", "let x: Int = nl!!.ToInt(); Print(x)", "6\n")]
    [InlineData("let x: Int = nl; Print(x)", "Long?", "Int", "'Long?' may be null; use '!!.ToInt()', or '?.ToInt()' with '??'", "let x: Int = nl?.ToInt() ?? 0; Print(x)", "6\n")]
    [InlineData("let x: String = n; Print(x)", "Int", "String", "use a template to convert it, as in '\"${n}\"'", "let x: String = \"${n}\"; Print(x)", "3\n")]
    [InlineData("let x: String = d * n; Print(x)", "Double", "String", "use a template to convert it, as in '\"${d * n}\"'", "let x: String = \"${d * n}\"; Print(x)", "7.5\n")]
    [InlineData("let x: String? = b; Print(x)", "Bool", "String?", "use a template to convert it, as in '\"${b}\"'", "let x: String? = \"${b}\"; Print(x)", "true\n")]
    [InlineData("let x: String = c; Print(x)", "Char", "String", "use a template to convert it, as in '\"${c}\"'", "let x: String = \"${c}\"; Print(x)", "c\n")]
    [InlineData("let x: Int = a; Print(x)", "Any", "Int", "use 'as Int' to convert it", "let x: Int = a as Int; Print(x)", "5\n")]
    [InlineData("let x: Int? = na; Print(x)", "Any?", "Int?", "use 'as Int?' to convert it", "let x: Int? = na as Int?; Print(x)", "8\n")]
    [InlineData("let x: Int = na; Print(x)", "Any?", "Int", "use 'as Int' to convert it", "let x: Int = na as Int; Print(x)", "8\n")]
    [InlineData("let x: Decimal = d; Print(x)", "Double", "Decimal", "use 'Decimal(d)' to convert it", "let x: Decimal = Decimal(d); Print(x)", "2.5\n")]
    [InlineData("let x: Decimal = 5; Print(x)", "Int", "Decimal", "use 'Decimal(5)' to convert it", "let x: Decimal = Decimal(5); Print(x)", "5\n")]
    [InlineData("let x: Decimal? = (d + 1); Print(x)", "Double", "Decimal?", "use 'Decimal(d + 1)' to convert it", "let x: Decimal? = Decimal(d + 1); Print(x)", "3.5\n")]
    [InlineData("let x: Char = \"a\"; Print(x)", "String", "Char", "write 'a' with single quotes", "let x: Char = 'a'; Print(x)", "a\n")]
    [InlineData("let x: Char? = \"'\"; Print(x)", "String", "Char?", "write '\\'' with single quotes", "let x: Char? = '\\''; Print(x)", "'\n")]
    [InlineData("let x: Char = \"\\\"\"; Print(x)", "String", "Char", "write '\\\"' with single quotes", "let x: Char = '\\\"'; Print(x)", "\"\n")]
    [InlineData("let x: Char = \"\"\"\\\"\"\"; Print(x)", "String", "Char", "write '\\\\' with single quotes", "let x: Char = '\\\\'; Print(x)", "\\\n")]
    public Task Mismatch_HasTheConversionAsANote(string broken, string from, string to, string note, string corrected, string output)
        => AssertAdviceAsync(InTest(broken), $"SILK2009 Cannot convert type '{from}' to '{to}'\n{note}", InTest(corrected), output);

    [Theory]
    [InlineData("ShowInt(nl)", "SILK2007 Argument for parameter 'n' of 'ShowInt': cannot convert type 'Long?' to 'Int'\n'Long?' may be null; use '!!.ToInt()', or '?.ToInt()' with '??'", "ShowInt(nl!!.ToInt())", "6\n")]
    [InlineData("ShowText(n + 1)", "SILK2007 Argument for parameter 's' of 'ShowText': cannot convert type 'Int' to 'String'\nuse a template to convert it, as in '\"${n + 1}\"'", "ShowText(\"${n + 1}\")", "4\n")]
    [InlineData("ShowInt(a)", "SILK2007 Argument for parameter 'n' of 'ShowInt': cannot convert type 'Any' to 'Int'\nuse 'as Int' to convert it", "ShowInt(a as Int)", "5\n")]
    public Task Argument_HasTheConversionAsANote(string broken, string expected, string corrected, string output)
        => AssertAdviceAsync(InTest(broken), expected, InTest(corrected), output);

    [Fact]
    public Task DefaultValue_HasTheConversionAsANote() => AssertAdviceAsync(
        "func F(m: Decimal = 1.5) { Print(m) }\nfunc Main() { F() }",
        "SILK2051 Default value of parameter 'm' of 'F': cannot convert type 'Double' to 'Decimal'\nuse 'Decimal(1.5)' to convert it",
        "func F(m: Decimal = Decimal(1.5)) { Print(m) }\nfunc Main() { F() }",
        "1.5\n");

    /// <summary>What is meant is not known, or no conversion is a single member.</summary>
    [Theory]
    [InlineData("let x: Int = \"5\"")]
    [InlineData("let x: Char = \"ab\"")]
    [InlineData("let x: Char = \"\"")]
    [InlineData("let x: Int = b")]
    [InlineData("let x: String = ni")]
    [InlineData("let x: Decimal = nl")]
    [InlineData("Print(c + c)")]
    [InlineData("Print(c + f)")]
    [InlineData("var x = c; x += 1")]
    [InlineData("n is String")]
    [InlineData("var x = 5L; Int.TryParse(\"12\", &x)")]
    [InlineData("var x: Double = 5; Int.TryParse(\"12\", &x)")]
    [InlineData("var x = 5; Long.TryParse(\"12\", &x)")]
    [InlineData("var x = ni; x += u")]
    public void OtherMismatch_HasNoNote(string statement)
        => Assert.Empty(Assert.Single(CompileWithErrors(InTest(statement)).Diagnostics).Notes);

    /// <summary>A number is of its own type only, so instead of a test there is a conversion.</summary>
    [Theory]
    [InlineData("if n is Long { Print(n) }", "ToLong()", "Print(n.ToLong())", "3\n")]
    [InlineData("if (n + 1) !is Long { Print(n) }", "(n + 1).ToLong()", "Print((n + 1).ToLong())", "4\n")]
    [InlineData("if ni is Long { Print(ni) }", "?.ToLong()", "Print(ni?.ToLong())", "4\n")]
    [InlineData("when n { is Long -> Print(1); else -> Print(2) }", "ToLong()", "Print(n.ToLong())", "3\n")]
    public Task TypeTest_IsReplacedByAConversion(string broken, string conversion, string corrected, string output)
        => AssertAdviceAsync(InTest(broken), $"SILK2275 A value of type 'Int' can never be a 'Long'\nuse '{conversion}' to convert it instead of testing it", InTest(corrected), output);

    [Theory]
    [InlineData("var x: Long = 0; Int.TryParse(\"12\", &x); Print(x)", "var x: Int = 0; Int.TryParse(\"12\", &x); Print(x)")]
    [InlineData("var x: Long; Int.TryParse(\"12\", &x); Print(x)", "var x: Int; Int.TryParse(\"12\", &x); Print(x)")]
    public Task Reference_NeedsAVariableOfTheType(string broken, string corrected)
        => AssertAdviceAsync(InTest(broken), "SILK2094 Parameter 'result' of 'Int.TryParse' needs a variable of type 'Int', not 'Long'\ndeclare 'x' as 'Int'", InTest(corrected), "12\n");

    /// <summary>Two mistakes have a note each, which are followed together.</summary>
    [Theory]
    [InlineData("Print(ni + u)", "+", "Int?", "UInt32", "'Int?' may be null; use '(ni ?? 0)', 'ni!!' or check for null first\nsigned and unsigned integers do not mix; convert one operand explicitly", "Print(ni!! + u.ToInt())", "6\n")]
    [InlineData("Print(ni + u)", "+", "Int?", "UInt32", "'Int?' may be null; use '(ni ?? 0)', 'ni!!' or check for null first\nsigned and unsigned integers do not mix; convert one operand explicitly", "Print((ni ?? 0).ToUInt32() + u)", "6\n")]
    [InlineData("Print(ni * nu)", "*", "Int?", "UInt32?", "'Int?' may be null; use '(ni ?? 0)', 'ni!!' or check for null first\n'UInt32?' may be null; use '(nu ?? 0)', 'nu!!' or check for null first\nsigned and unsigned integers do not mix; convert one operand explicitly", "Print(ni!! * nu!!.ToInt())", "36\n")]
    [InlineData("var x = n; x += nu; Print(x)", "+=", "Int", "UInt32?", "'UInt32?' may be null; use '??', '!!' or check for null first\nsigned and unsigned integers do not mix; convert the right operand explicitly", "var x = n; x += nu!!.ToInt(); Print(x)", "12\n")]
    [InlineData("let y: Float? = f; var x = n; x *= y; Print(x)", "*=", "Int", "Float?", "'Float?' may be null; use '??', '!!' or check for null first\nneither converts to the other without losing data; write 'x = (x.ToFloat() * y!!).ToInt()'", "let y: Float? = f; var x = n; x = (x.ToFloat() * y!!).ToInt(); Print(x)", "4\n")]
    [InlineData("Print(c + n)", "+", "Char", "Int", "a 'Char' is no number; use 'Convert.ToInt32(c)'", "Print(Convert.ToInt32(c) + n)", "102\n")]
    [InlineData("Print(d * c)", "*", "Double", "Char", "a 'Char' is no number; use 'Convert.ToInt32(c)'", "Print(d * Convert.ToInt32(c))", "247.5\n")]
    [InlineData("Print(c - 'a')", "-", "Char", "Char", "a 'Char' is no number; use 'Convert.ToInt32(c)'\na 'Char' is no number; use 'Convert.ToInt32('a')'", "Print(Convert.ToInt32(c) - Convert.ToInt32('a'))", "2\n")]
    [InlineData("var x = n; x += c; Print(x)", "+=", "Int", "Char", "a 'Char' is no number; use 'Convert.ToInt32(c)'", "var x = n; x += Convert.ToInt32(c); Print(x)", "102\n")]
    public Task OperandsThatNeedMore_HaveNotes(string broken, string @operator, string left, string right, string notes, string corrected, string output)
        => AssertAdviceAsync(InTest(broken), $"SILK2020 Operator '{@operator}' cannot be applied to operands of type '{left}' and '{right}'\n{notes}", InTest(corrected), output);
}

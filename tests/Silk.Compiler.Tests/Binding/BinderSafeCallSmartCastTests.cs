using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// What the arguments of a safe call prove holds where the call has run (rules 6.7.1 and 7.12.1).
/// </summary>
public sealed class BinderSafeCallSmartCastTests
{
    private const string Declarations = """
        class A(var V: Int, var P: A?) { func F(x: Int): A? = self; func G(x: Int): Int = x; func Q(x: Int): Bool = x > 0; func T(s: String): String = s; func B(b: Bool): Bool? = b; func O(x: Int): Any = x }
        func N(x: Int): Int = x
        func F(a: A?, there: A, tested: A?, x: Int?, i: Int, j: Int?, v: Any?, s: String?, c: Bool): Int {
        if tested == null { return 0 }
        """;

    /// <summary>
    /// Asserts that the errors of <paramref name="statements"/> are <paramref name="others"/> and one for each <c>^</c>, which is before
    /// an <c>x</c> that may still be null.
    /// </summary>
    private static void AssertMarkedErrors(string statements, params string[] others)
    {
        List<string> errors = [.. others];
        while (statements.IndexOf('^', StringComparison.Ordinal) is var mark and >= 0)
        {
            statements = statements.Remove(mark, 1);
            errors.Add($"SILK2007 5:{mark + 1}: Argument for parameter 'x' of 'N': cannot convert type 'Int?' to 'Int'\n5:{mark + 1}: 'Int?' may be null; use '??', '!!' or check for null first");
        }

        AssertErrorsBesideWarnings($"{Declarations}\n{statements}\nreturn 0 }}\nfunc Main() {{ }}", [.. errors]);
    }

    [Theory]
    [InlineData("a?.F(x!!); N(^x)")]
    [InlineData("a?.F(x!!) ?? return -1; N(x)")]
    [InlineData("a?.F(x ?? return 1) ?? return -1; N(x)")]
    [InlineData("a?.F(x!!)?.G(N(x))")]
    [InlineData("a?.F(x!!)?.F(1)?.F(N(x))?.P?.V = N(x)")]
    [InlineData("a?.F(1)?.F(x!!); N(^x)")]
    [InlineData("let l = a?.F(x!!)!!; N(x)")]
    [InlineData("let l = a?.F(x!!) as A; N(x)")]
    [InlineData("let l = a?.F(x!!) as A?; N(^x)")]
    [InlineData("let l = (a?.F(x!!) as? A) ?? return 0; N(x)")]
    [InlineData("let l = (a?.F(x!!) as Any?) ?? return 0; N(x)")]
    [InlineData("s?[x!!] ?? return -1; N(x)")]
    [InlineData("a?.V = x!!; N(^x)")]
    [InlineData("a?.F(x!!)?.V += N(x); N(^x)")]
    [InlineData("a?.F(there.G(a?.G(x!!) ?? 1)); N(^x)")]
    [InlineData("a?.F(a?.G(x!!) ?? return 1)?.G(N(x)); N(^x)")]
    [InlineData("a?.B(v is Int && x != null && N(x) > 1) ?? return 0; N(^x)")]
    [InlineData("a?.T(v as String) ?? return 0; v.Length")]
    [InlineData("a?.T(String.IsNullOrEmpty(s) ? return 0 : s) ?? return 0; s.Length")]
    [InlineData("let l = a?.F(x!!) ?? a?.F(x!!) ?? return 0; N(x)")]
    [InlineData("let l = a?.F(x!!) ?? a?.F(1) ?? return 0; N(^x)")]
    [InlineData("let l = a?.F(x!!) ?? a; N(^x)")]
    [InlineData("let l = a?.F(x!!) ?? there.F(x!!); N(x)")]
    [InlineData("let l = (c ? a?.F(x!!) : null) ?? return 0; N(x)")]
    [InlineData("let l = (if c { i; a?.F(x!!) } else { a }) ?? return 0; N(^x)")]
    [InlineData("let l = (when i { 1 -> a?.F(x!!); 2 -> null; else -> a?.F(2)?.F(x!!) }) ?? return 0; N(x)")]
    [InlineData("let l = \"${a?.G(x!!) ?? return 0} ${N(x)}\"")]
    public void Arguments_ProveWhereTheValueIsNotNull(string statements) => AssertMarkedErrors(statements);

    [Theory]
    [InlineData("if a?.F(x!!) != null { N(x) } else { N(^x) }")]
    [InlineData("if null === (a?.F(x!!)) { N(^x) } else { N(x) }")]
    [InlineData("if !(a?.F(x!!) == null) && N(x) > 1 { N(x) }")]
    [InlineData("if a?.F(x!!) == null || N(x) > 1 { return 1 }; N(x)")]
    [InlineData("if c || a?.F(x!!) != null { N(^x) }")]
    [InlineData("if a?.F(x!!) is A { N(x) } else { N(^x) }")]
    [InlineData("if a?.F(x!!) is A? { N(^x) } else { N(x) }")]
    [InlineData("if a?.F(x!!) !is A { return 1 }; N(x)")]
    [InlineData("if (a?.F(x!!) as A?) != null { N(x) } else { N(^x) }")]
    [InlineData("if a?.G(x!!) == 4 { N(x) } else { N(^x) }")]
    [InlineData("if -4 != a?.G(x!!) { N(^x) } else { N(x) }")]
    [InlineData("if a?.G(x!!) == i { N(x) }")]
    [InlineData("if a?.G(x!!) == j { N(^x) }")]
    [InlineData("if a?.G(1) == there.G(x!!) { N(x) } else { N(x) }")]
    [InlineData("if a?.T(\"\" + x!!) == \"a\" { N(x) }")]
    [InlineData("if a?.T(\"\" + x!!) == s { N(^x) }")]
    [InlineData("if a?.F(x!!) === there { N(^x) }")]
    [InlineData("if a?.O(x!!) == 5 { N(x) } else { N(^x) }")]
    [InlineData("if a?.O(x!!) == ((c as Any) as Bool) { N(x) }")]
    [InlineData("if a?.O(x!!) == (i as Any) { N(^x) }")]
    [InlineData("if (5 as Int?) == a?.O(x!!) { N(^x) }")]
    [InlineData("if a?.Q(x!!) == true { N(x) }")]
    [InlineData("if a?.Q(x!!) ?? false { N(x) } else { N(^x) }")]
    [InlineData("if a?.Q(x!!) ?? true { N(^x) } else { N(x) }")]
    [InlineData("if a?.Q(x!!) ?? (x != null) { N(x) }")]
    [InlineData("if a?.Q(x!!) ?? a?.Q(x!!) ?? false { N(x) }")]
    [InlineData("let l = a?.F(x!!) != null ? N(x) : N(^x)")]
    [InlineData("while a?.F(x!!) == null { if c { return 1 }; N(^x) }; N(x)")]
    [InlineData("while true { if a?.F(x!!) != null { break } }; N(x)")]
    [InlineData("do { if c { continue } } while a?.F(x!!) == null; N(x)")]
    [InlineData("while true { a?.F(x!!); if c { break } }; N(^x)")]
    [InlineData("let l = a?.F(x!!); if l != null { N(^x) }")]
    public void Arguments_ProveWhereAConditionRulesNullOut(string statements) => AssertMarkedErrors(statements);

    [Theory]
    [InlineData("when a?.F(x!!) { null -> N(^x); else -> N(x) }")]
    [InlineData("when a?.F(x!!) { null -> return 1; else -> { } }; N(x)")]
    [InlineData("when (a?.F(x!!)) { is A -> N(x); else -> N(^x) }")]
    [InlineData("when a?.F(x!!) { !is A -> return 1; else -> N(x) }; N(x)")]
    [InlineData("when a?.G(x!!) { 1, i -> N(x); 2, j -> N(^x); null -> N(^x); in 3...4 -> N(x); else -> N(x) }")]
    [InlineData("when a?.Q(x!!) { true, false -> N(x); null -> N(^x) }")]
    [InlineData("when i { a?.G(x!!) -> N(x); else -> N(^x) }")]
    [InlineData("when j { a?.G(x!!) -> N(^x); else -> N(^x) }")]
    [InlineData("when j { null -> 0; a?.G(x!!) -> N(x); else -> N(^x) }")]
    public void Arguments_ProveInAWhenOverTheValue(string statements) => AssertMarkedErrors(statements);

    /// <summary>
    /// A .NET method can say that its argument is not null, and so that the arguments of a safe call in it have run (rule 10.1.1).
    /// </summary>
    [Theory]
    [InlineData("if !String.IsNullOrEmpty(a?.T(\"\" + x!!)) { N(x) } else { N(^x) }")]
    [InlineData("if String.IsNullOrEmpty(a?.T(\"\" + x!!)) { return 1 }; N(x)")]
    [InlineData("if c || String.IsNullOrEmpty(a?.T(\"\" + x!!)) { N(^x) } else { N(x) }")]
    [InlineData("if !String.IsNullOrEmpty(a?.T(\"\" + x!!)) && N(x) > 1 { N(x) }")]
    [InlineData("if !String.IsNullOrEmpty(a?.T(\"\" + x!!)) && c || c { N(^x) }")]
    [InlineData("while String.IsNullOrEmpty(a?.T(\"\" + x!!)) { if c { return 1 }; N(^x) }; N(x)")]
    [InlineData("while true { if !String.IsNullOrEmpty(a?.T(\"\" + x!!)) { break } }; N(x)")]
    [InlineData("when { String.IsNullOrEmpty(a?.T(\"\" + x!!)) -> N(^x); else -> N(x) }")]
    [InlineData("let l = String.IsNullOrEmpty(a?.T(\"\" + x!!)) ? N(^x) : N(x)")]
    [InlineData("if !String.IsNullOrEmpty(a?.T(String.IsNullOrEmpty(a?.T(\"\" + x!!)) ? \"\" : \"b\")) { N(^x) }")]
    [InlineData("System.ArgumentNullException.ThrowIfNull(a?.F(x!!)); N(x)")]
    [InlineData("System.ArgumentNullException.ThrowIfNull(a?.F(x!!)?.P); N(x)")]
    [InlineData("System.ArgumentNullException.ThrowIfNull(a?.F(1)?.F(x!!)); N(x)")]
    [InlineData("System.ArgumentNullException.ThrowIfNull(s?[x!!]); N(x)")]
    [InlineData("System.ArgumentNullException.ThrowIfNull((a?.F(x!!) ?? there.F(x!!)) as Any?); N(x)")]
    [InlineData("System.ArgumentNullException.ThrowIfNull(a?.F(x!!) ?? a); N(^x)")]
    [InlineData("System.ArgumentNullException.ThrowIfNull(c ? a?.F(x!!) : null); N(x)")]
    [InlineData("System.ArgumentNullException.ThrowIfNull(a?.F(x ?? return 1)); N(x)")]
    [InlineData("if x == null { System.ArgumentNullException.ThrowIfNull(a?.F(return 1)) }; N(x)")]
    [InlineData("if x == null { System.ArgumentNullException.ThrowIfNull(null) }; N(^x)")]
    [InlineData("if x == null { System.ArgumentNullException.ThrowIfNull(null as A? as Any?) }; N(^x)")]
    [InlineData("let b = String.IsNullOrEmpty(a?.T(\"\" + x!!)); if !b { N(^x) }")]
    [InlineData("if String.IsNullOrEmpty(a?.T(\"\" + x!!)) == false { N(^x) }")]
    [InlineData("if c ? !String.IsNullOrEmpty(a?.T(\"\" + x!!)) : false { N(^x) }")]
    public void Arguments_ProveWhereATestMethodRulesNullOut(string statements) => AssertMarkedErrors(statements);

    /// <summary>
    /// A safe call on a receiver that is never null always runs, also if it is of a type that .NET code can break.
    /// </summary>
    [Theory]
    [InlineData("there?.F(x!!); N(x)")]
    [InlineData("(there)?.F(x!!)?.F(1); N(x)")]
    [InlineData("tested?.F(x!!); N(x)")]
    [InlineData("there?.V = x!!; N(x)")]
    [InlineData("tested?.V += x!!; N(x)")]
    [InlineData("\"abc\"?[x!!]; N(x)")]
    [InlineData("i?.CompareTo(x!!); N(x)")]
    [InlineData("there?.F(1)?.F(x!!); N(^x)")]
    [InlineData("while true { there?.F(x!!); if c { break } }; N(x)")]
    [InlineData("if x == null { there?.F(return 1) }; N(x)")]
    public void ReceiverThatIsNeverNull_AlwaysRunsTheArguments(string statements) => AssertMarkedErrors(statements);

    /// <summary>
    /// A safe call with an error proves what it would without, and one on an unknown receiver may have been meant to run.
    /// </summary>
    [Theory]
    [InlineData("a?.G(wrong + x!!) ?? return 0; N(x)", 6)]
    [InlineData("if a?.G(wrong + x!!) == 3 { N(x) }", 9)]
    [InlineData("if a?.G(x!!) == wrong { N(x) }", 17)]
    [InlineData("a?.G(wrong + x!!)?.CompareTo(N(x))", 6)]
    [InlineData("if a?.F(wrong + x!!) is A { N(x) }", 9)]
    [InlineData("if (c ? a?.F(wrong + x!!) : null) !is A { return 1 }; N(x)", 14)]
    [InlineData("when a?.F(wrong + x!!) { is A -> N(x); else -> 0 }", 11)]
    [InlineData("there?.G(wrong + x!!); N(x)", 10)]
    [InlineData("a?.G(wrong + x!!); N(^x)", 6)]
    [InlineData("wrong?.G(x!!); N(x)", 1)]
    [InlineData("wrong?.G(x!!) ?? return 0; N(x)", 1)]
    [InlineData("if !String.IsNullOrEmpty(a?.T(wrong + x!!)) { N(x) }", 31)]
    [InlineData("if wrong && !String.IsNullOrEmpty(a?.T(\"\" + x!!)) { N(x) }", 4)]
    [InlineData("System.ArgumentNullException.ThrowIfNull(a?.F(wrong + x!!)); N(x)", 47)]
    [InlineData("wrong.Test(a?.F(x!!)); N(x)", 1)]
    [InlineData("N(a?.G(wrong + x!!) ?? 1); N(^x)", 8)]
    public void SafeCallWithAnError_ProvesTheSame(string statements, int column)
        => AssertMarkedErrors(statements, $"SILK2001 5:{column}: The name 'wrong' does not exist in the current context");

    /// <summary>
    /// Code after a condition that is an error because it may be null is bound as if null had been ruled out.
    /// </summary>
    [Theory]
    [InlineData("if a?.Q(x!!) { N(x) }", "SILK2029 5:4: A condition must be of type 'Bool', not 'Bool?'")]
    [InlineData("while !a?.Q(x!!) { N(x) }", "SILK2021 5:7: Operator '!' cannot be applied to an operand of type 'Bool?'")]
    [InlineData("if a?.Q(x!!) && N(x) > 1 { N(x) }", "SILK2020 5:14: Operator '&&' cannot be applied to operands of type 'Bool?' and 'Bool'")]
    [InlineData("if c || a?.Q(x!!) { return 1 }; N(x)", "SILK2020 5:6: Operator '||' cannot be applied to operands of type 'Bool' and 'Bool?'")]
    [InlineData("if a?.G(x!!) > N(x) { N(x) }", "SILK2020 5:14: Operator '>' cannot be applied to operands of type 'Int?' and 'Int'")]
    [InlineData("when a?.G(x!!) { in 1...4 -> N(x); null -> 0; else -> 1 }", "SILK2045 5:18: A subject of type 'Int?' cannot be tested against a range of 'Int'")]
    public void ConditionThatMayBeNull_IsReportedOnce(string statements, string error)
    {
        var (_, diagnostics, text) = Analyze($"{Declarations}\n{statements}\nreturn 0 }}\nfunc Main() {{ }}");
        var diagnostic = Assert.Single(diagnostics);
        var (line, column) = text.GetLineAndColumn(diagnostic.Span.Start);
        Assert.Equal(error, $"{diagnostic.Descriptor.Id} {line}:{column}: {diagnostic.Message}");
    }

    /// <summary>
    /// A test of a <c>var</c> is forgotten where the arguments, or code after them, may have assigned it.
    /// </summary>
    [Theory]
    [InlineData("a?.G(if c { w = null; 1 } else { 2 }); w.Length")]
    [InlineData("a?.G(if c { w = null; 1 } else { 2 }) ?? return 0; w.Length")]
    [InlineData("there?.G(if c { w = null; 1 } else { 2 }); w.Length")]
    [InlineData("if s?.IndexOf(w!!) == (if c { w = null; 1 } else { 2 }) { w.Length", " }")]
    [InlineData("when s?.IndexOf(w!!) { null -> 0; (if c { w = null; 1 } else { 2 }) -> w.Length", "; else -> 0 }")]
    public void AssignmentInTheArgumentsOrAfterThem_EndsATest(string statements, string end = "")
    {
        var text = $"var w = s; if w == null {{ return 0 }}; {statements}";
        AssertErrorsBesideWarnings(
            $"{Declarations}\n{text}{end}\nreturn 0 }}\nfunc Main() {{ }}",
            $"SILK2351 5:{text.Length - 5}: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or copy it into a 'let' local and check the copy");
    }

    /// <summary>
    /// The error of a <c>var</c> names a test in the arguments that would have counted, unless a later argument assigns the variable.
    /// </summary>
    [Theory]
    [InlineData("\"\"", true)]
    [InlineData("if c { w = null; \"\" } else { \"\" }", false)]
    public void TestOfAVarInATestMethod_IsNamedUnlessItIsAssignedAfterIt(string second, bool isNamed)
    {
        var text = $"var w = s; System.ArgumentNullException.ThrowIfNull(s?.IndexOf(w!!), {second}); w.Length";
        var (ways, note) = isNamed ? ("'?.' or '!!'", $"\n5:{text.IndexOf("w!!", StringComparison.Ordinal) + 1}: 'w' is not smart-cast because 'w' is declared with 'var'; copy it into a 'let' local and check the copy") : ("'?.', '!!' or copy it into a 'let' local and check the copy", "");
        AssertErrorsBesideWarnings(
            $"{Declarations}\n{text}\nreturn 0 }}\nfunc Main() {{ }}",
            $"SILK2351 5:{text.Length - 5}: Cannot use 'Length' on a value of type 'String?' because it may be null; use {ways}{note}");
    }
}

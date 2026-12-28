using System.Globalization;
using System.Text.RegularExpressions;
using Silk.Compiler.Diagnostics;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// A condition with an error that is meant to test a value for null: the error is the only one, because nothing is known about
/// the value where the test would have held.
/// </summary>
public sealed class BinderBrokenNullTestTests
{
    private const string Declarations = """
        class P(let Id: String?, var Name: String?) { func T(s: String): Bool? = true }
        func S(s: String): Bool = true
        func F(x: String?, y: Int?, b: Bool?, a: Any?, p: P, q: P?, c: Bool, z: String?): Int {
        """;

    /// <summary>
    /// Asserts that the errors of <paramref name="statements"/>, in line 4, are <paramref name="others"/>, written without their line, and
    /// one for each <c>^</c> or <c>~</c>, which is before the <c>Length</c> of a value that may still be null. A check of one with a <c>~</c>
    /// would have no effect.
    /// </summary>
    private static void AssertMarkedErrors(string statements, params string[] others)
    {
        List<string> errors = [.. others.Select(static error => error.Replace("@", "4:", StringComparison.Ordinal))];
        while (statements.AsSpan().IndexOfAny('^', '~') is var mark and >= 0)
        {
            var check = statements[mark] == '^' ? "check for null first" : "copy it into a 'let' local and check the copy";
            statements = statements.Remove(mark, 1);
            errors.Add($"SILK2351 4:{mark + 1}: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or {check}");
        }

        AssertErrorsBesideWarnings($"{Declarations}\n{statements}\nreturn 0 }}\nfunc Main() {{ }}", [.. errors]);
    }

    private static string NotABool(int column, string type, string? example = null, int? noteColumn = null)
        => $"SILK2029 @{column}: A condition must be of type 'Bool', not '{type}'{Note(example, noteColumn ?? column)}";

    private static string NoOperator(int column, string op, string left, string right, params string[] notes)
        => $"SILK2020 @{column}: Operator '{op}' cannot be applied to operands of type '{left}' and '{right}'{string.Concat(notes)}";

    private static string NoNot(int column, string type, string example)
        => $"SILK2021 @{column}: Operator '!' cannot be applied to an operand of type '{type}'{Note(example, column + 1)}";

    private static string NoMember(int column, string member, string type = "Int?")
        => $"SILK2351 @{column}: Cannot use '{member}' on a value of type '{type}' because it may be null; use '?.', '!!' or check for null first";

    private static string Missing(int column, string member, string type = "Int") => $"SILK2065 @{column}: The type '{type}' has no member named '{member}'";

    private static string Static(int column, string member) => $"SILK2072 @{column}: 'String.{member}' is static; use it through the type 'String'";

    private static string NoFunction(int column, string name) => $"SILK2002 @{column}: The function '{name}' does not exist";

    private static string NoHasValue(int column, string example, int noteColumn, string type = "Int?") => Missing(column, "HasValue", type.TrimEnd('?')) + Note(example, noteColumn);

    private static string NoValue(int column, string value, int noteColumn, string type = "Int")
        => $"{Missing(column, "Value", type)}\n@{noteColumn}: use '!!' to get the value, as in '{value}!!'";

    private static string NoValueAfterTest(int column, string value = "y", string type = "Int") => $"{Missing(column, "Value", type)}\n@{column - value.Length - 1}: use '{value}' itself";

    private static string NoPlus(int column, string value = "y") => NoOperator(column, "+", "Int?", "Int", MayBeNull(column - 2, "Int?", $"'({value} ?? 0)', '{value}!!'"));

    private static string Unknown(int column, string name = "nil") => $"SILK2001 @{column}: The name '{name}' does not exist in the current context";

    private static string Note(string? example, int column) => example is null ? "" : $"\n@{column}: compare it with 'null', as in '{example}'";

    private static string MayBeNull(int column, string type, string operators = "'??', '!!'") => $"\n@{column}: '{type}' may be null; use {operators} or check for null first";

    [Fact]
    public void NullableValueAsACondition_IsTheOnlyError()
    {
        AssertMarkedErrors("if x { x.Length }", NotABool(4, "String?", "x != null"));
        AssertMarkedErrors("while (x) { x.Length }", NotABool(7, "String?", "x != null", noteColumn: 8));
        AssertMarkedErrors("let l = x ? x.Length : 0", NotABool(9, "String?", "x != null"));
        AssertMarkedErrors("when { x -> x.Length; else -> 0 }", NotABool(8, "String?", "x != null"));
        AssertMarkedErrors("if p.Id { p.Id.Length }", NotABool(4, "String?", "p.Id != null"));
        AssertMarkedErrors("if y { let n: Int = y }", NotABool(4, "Int?", "y != null"));
        AssertMarkedErrors("if q { q.Id }", NotABool(4, "P?", "q != null"));
        AssertMarkedErrors("if b { let l: Bool = b }", NotABool(4, "Bool?") + MayBeNull(4, "Bool?"));
    }

    [Fact]
    public void NotOfANullableValue_IsTheOnlyError()
    {
        AssertMarkedErrors("if !x { return 1 }; x.Length", NoNot(4, "String?", "x == null"));
        AssertMarkedErrors("if !x { } else { x.Length }", NoNot(4, "String?", "x == null"));
        AssertMarkedErrors("if !x || x.Length > 0 { return 1 }; x.Length", NoNot(4, "String?", "x == null"));
        AssertMarkedErrors("while !p.Id { }; p.Id.Length", NoNot(7, "String?", "p.Id == null"));
        AssertMarkedErrors("if !!x { x.Length }", NoNot(5, "String?", "x != null"));
        AssertMarkedErrors("if !(!x) { x.Length }", NoNot(6, "String?", "x != null"));
        AssertMarkedErrors("if !!!x { } else { x.Length }", NoNot(6, "String?", "x == null"));
        AssertMarkedErrors("if !(c && !x) { }", NoNot(11, "String?", "x == null"));
        AssertMarkedErrors("if !b { return 1 }; let l: Bool = b", $"SILK2021 @4: Operator '!' cannot be applied to an operand of type 'Bool?'{MayBeNull(5, "Bool?", "'(b ?? false)', 'b!!'")}");
    }

    [Theory]
    [InlineData("if x != nil { x.Length }", 9)]
    [InlineData("if nil != x { x.Length }", 4)]
    [InlineData("if x == nil { return 1 }; x.Length", 9)]
    [InlineData("if x == nil || x.Length > 0 { return 1 }; x.Length", 9)]
    [InlineData("if !(x == nil) && x.Length > 0 { x.Length }", 11)]
    [InlineData("if x !== nil { x.Length }", 10)]
    [InlineData("if x === nil { } else { x.Length }", 10)]
    [InlineData("if p.Id != nil { p.Id.Length }", 12)]
    [InlineData("if (x) != (nil) { x.Length }", 12)]
    // What an operand asserts where it has a value may hold too.
    [InlineData("if q?.T(x!!) != nil { x.Length }", 17)]
    [InlineData("if nil == q?.T(x!!) { } else { x.Length }", 4)]
    public void ComparisonWithAnError_IsTheOnlyError(string statements, int column) => AssertMarkedErrors(statements, Unknown(column));

    [Theory]
    [InlineData("if a is Unknown { a.F() }", 9)]
    [InlineData("if a !is Unknown { return 1 }; a.F()", 10)]
    [InlineData("if a is Unknown? { } else { a.ToString() }", 9)]
    public void TestForAnUnknownType_IsTheOnlyError(string statements, int column)
        => AssertMarkedErrors(statements, $"SILK2014 @{column}: The type 'Unknown' could not be found");

    /// <summary>
    /// The error is at the operator, also where the other operand would have the only one.
    /// </summary>
    [Fact]
    public void NullableOperandOfALogicalOperator_IsTheOnlyError()
    {
        AssertMarkedErrors("if x && c { x.Length }", NoOperator(6, "&&", "String?", "Bool", Note("x != null", 4)));
        AssertMarkedErrors("if c && x { x.Length }", NoOperator(6, "&&", "Bool", "String?", Note("x != null", 9)));
        AssertMarkedErrors("if x && y { x.Length + y }", NoOperator(6, "&&", "String?", "Int?", Note("x != null", 4), Note("y != null", 9)));
        AssertMarkedErrors("if x && x.Length > 0 { x.Length }", NoOperator(6, "&&", "String?", "Bool", Note("x != null", 4)));
        AssertMarkedErrors("if x && x.Length > 0 && x.Length < 9 { x.Length }", NoOperator(6, "&&", "String?", "Bool", Note("x != null", 4)));
        AssertMarkedErrors("if q && q.Id && q.Id.Length > 0 { }", NoOperator(6, "&&", "P?", "String?", Note("q != null", 4), Note("q.Id != null", 9)));
        AssertMarkedErrors("let l = (x && S(x)) ? x.Length : 0", NoOperator(12, "&&", "String?", "Bool", Note("x != null", 10)));
        AssertMarkedErrors("if x && x.Length > wrong { x.Length }", NoOperator(6, "&&", "String?", "Bool", Note("x != null", 4)), Unknown(20, "wrong"));
        AssertMarkedErrors("if x && x { }", NoOperator(6, "&&", "String?", "String"));
        AssertMarkedErrors("if b && b { let l: Bool = b }", NoOperator(6, "&&", "Bool?", "Bool", MayBeNull(4, "Bool?")));
    }

    /// <summary>
    /// Outside a condition, the operands are compared with <c>null</c> only in the initializer of a variable or property without a type, and
    /// if every one is a <c>Bool</c> then. The error names the type that the right operand has where the left one is not null.
    /// </summary>
    [Fact]
    public void LogicalOperatorForAValue_HasNotesOnlyWhereComparisonsWork()
    {
        AssertMarkedErrors("let l = x || \"you\"", NoOperator(11, "||", "String?", "String"));
        AssertMarkedErrors("let l = p.Id || y", NoOperator(14, "||", "String?", "Int?", Note("p.Id != null", 9), Note("y != null", 17)));
        AssertMarkedErrors("let l = b || 5; let m: Any? = y || p", NoOperator(11, "||", "Bool?", "Int"), NoOperator(33, "||", "Int?", "P"));
        AssertMarkedErrors("let l = p.Name?.Trim() || \"you\"", NoOperator(24, "||", "String?", "String"));
        AssertMarkedErrors("let l = x ||\n\"you\"", NoOperator(11, "||", "String?", "String"));
        AssertMarkedErrors("let l = q || 5", NoOperator(11, "||", "P?", "Int"));
        AssertMarkedErrors("let l = x || x.Length", NoOperator(11, "||", "String?", "Int"));
        AssertMarkedErrors("let l = x || z", NoOperator(11, "||", "String?", "String?", Note("x != null", 9), Note("z != null", 14)));
        AssertMarkedErrors("let l = x || z || p.Name", NoOperator(11, "||", "String?", "String?"));
        AssertMarkedErrors("if x && x.Length + 1 { }; let l = 1 + (x && x.Length + 1)", NoOperator(6, "&&", "String?", "Int"), NoOperator(42, "&&", "String?", "Int"));
        AssertMarkedErrors("let l = x || \"a\" || z; let m = x || z || c", NoOperator(11, "||", "String?", "String"), NoOperator(34, "||", "String?", "String?"));
        AssertMarkedErrors("let l: Int = x || z || \"a\"; let m = y || z || \"a\"", NoOperator(16, "||", "String?", "String?"), NoOperator(39, "||", "Int?", "String?"));
        AssertMarkedErrors("let l: Bool = x || z", NoOperator(17, "||", "String?", "String?", Note("x != null", 15), Note("z != null", 20)));
        AssertMarkedErrors("if x || z { }", NoOperator(6, "||", "String?", "String?", Note("x != null", 4), Note("z != null", 9)));
        AssertMarkedErrors("S(x || z)", NoOperator(5, "||", "String?", "String?"));
        AssertMarkedErrors("let l = (x || z) == c", NoOperator(12, "||", "String?", "String?", Note("x != null", 10), Note("z != null", 15)));
        AssertMarkedErrors("let l: Bool = x && x.Length", NoOperator(17, "&&", "String?", "Int"));
        AssertMarkedErrors("if x || 5 { }", NoOperator(6, "||", "String?", "Int"));

        AssertMarkedErrors("let l = x && x.Length", NoOperator(11, "&&", "String?", "Int"));
        AssertMarkedErrors("let l = x && x.Trim().Substring(1)", NoOperator(11, "&&", "String?", "String"));
        AssertMarkedErrors("let l = x && x[0]", NoOperator(11, "&&", "String?", "Char"));
        AssertMarkedErrors("let l = q && q.Id", NoOperator(11, "&&", "P?", "String?", Note("q != null", 9), Note("q.Id != null", 14)));
        AssertMarkedErrors("let l = x && x.Length + 1", NoOperator(11, "&&", "String?", "Int"));
        AssertMarkedErrors("let l = x && x.Substring(x.Length)", NoOperator(11, "&&", "String?", "String"));
        AssertMarkedErrors("let l = x && x.Length > 1", NoOperator(11, "&&", "String?", "Bool", Note("x != null", 9)));
        AssertMarkedErrors("let l = x && 5", NoOperator(11, "&&", "String?", "Int"));
        AssertMarkedErrors("let l = c && x", NoOperator(11, "&&", "Bool", "String?", Note("x != null", 14)));
    }

    /// <summary>
    /// In a longer chain, each error has the notes on its own operands, and none if the chain is no condition.
    /// </summary>
    [Fact]
    public void LongerChain_HasEachNoteOnce()
    {
        AssertMarkedErrors("if (x || z) && (y || q) { }", NoOperator(7, "||", "String?", "String?", Note("x != null", 5), Note("z != null", 10)),
            NoOperator(19, "||", "Int?", "P?", Note("y != null", 17), Note("q != null", 22)));
        AssertMarkedErrors("if x || z || p.Name { }", NoOperator(6, "||", "String?", "String?", Note("x != null", 4), Note("z != null", 9)));
        AssertMarkedErrors("let l = (x || z) && (y || q)", NoOperator(12, "||", "String?", "String?"), NoOperator(24, "||", "Int?", "P?"));
        AssertMarkedErrors("let l = (if c { wrong; true } else { false }) || x || z", Unknown(17, "wrong"), NoOperator(47, "||", "Bool", "String?"));

        // The argument is bound for each overload, and then for the first one, which takes a 'Bool'.
        foreach (var other in (string[])["s: String", "b: Bool, n: Int"])
        {
            AssertErrors($"func O(b: Bool) {{ }}\nfunc O({other}) {{ }}\nfunc F(a: String?, b: Int?, d: String?, r: Bool) {{\nO(r ? a || b || d : r)\n}}\nfunc Main() {{ }}",
                NoOperator(9, "||", "String?", "Int?", Note("a != null", 7), Note("b != null", 12)).Replace("@", "4:", StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData("let P = a || b", true)]
    [InlineData("let P: Any = a || b", false)]
    [InlineData("func F() = a || b", false)]
    [InlineData("func F(): Unit = a || b", false)]
    public void LogicalOperatorOfAMember_HasNotesOnlyIfItGivesAPropertyItsType(string member, bool isNoted)
    {
        var column = member.IndexOf('a', member.IndexOf('=')) + 1;
        AssertErrors($"class C(let a: String?, let b: String?) {{\n{member}\n}}\nfunc Main() {{ }}",
            NoOperator(column + 2, "||", "String?", "String?", isNoted ? [Note("a != null", column), Note("b != null", column + 5)] : []).Replace("@", "2:", StringComparison.Ordinal));
    }

    /// <summary>
    /// Finding the type of the right operand leaves nothing behind: its own mistakes are reported once, and nothing is known after it.
    /// </summary>
    [Fact]
    public void RightOperandWhoseTypeIsFound_IsBoundOnce()
    {
        AssertMarkedErrors("let l = x && Math.Max(x.Length, wrong)", Unknown(33, "wrong"));
        AssertMarkedErrors("let l = x && S(z!!); z.^Length; x.^Length", NoOperator(11, "&&", "String?", "Bool", Note("x != null", 9)));
        AssertMarkedErrors("let l = x && Math.Max(x.Length, y!!); y + 1; x.^Length", NoOperator(11, "&&", "String?", "Int"), NoPlus(41));
    }

    /// <summary>
    /// Outside a condition, a mistake in the right operand is the only error, because the operator has none that is known before that is
    /// corrected. In a condition, and beside a <c>Bool</c>, nothing changes.
    /// </summary>
    [Fact]
    public void RightOperandWithAnErrorOutsideACondition_IsTheOnlyError()
    {
        AssertMarkedErrors("let l = x && x.Lenght", Missing(16, "Lenght", "String"));
        AssertMarkedErrors("let l = x || x.Lenght", Missing(16, "Lenght", "String"));
        AssertMarkedErrors("let l = q && q.Id.^Length");
        AssertMarkedErrors("Print(\"Id: ${q && q.Id.^Length}\")");
        AssertMarkedErrors("Print(q && q.Id.^Length)");
        AssertMarkedErrors("let l = q && q.T(1)", "SILK2007 @18: Argument for parameter 's' of 'P.T': cannot convert type 'Int' to 'String'\n@18: use a template to convert it, as in '\"${1}\"'");
        AssertMarkedErrors("let l = q && \"${q.T(wrong)}\"", Unknown(21, "wrong"));
        AssertMarkedErrors("let l = q && (if q.T(wrong) == c { 1 } else { 2 })", Unknown(22, "wrong"));
        AssertMarkedErrors("let l = b && b.Foo", Missing(16, "Foo", "Bool"));
        AssertMarkedErrors("let l = q && (x && x.Lenght)", Missing(22, "Lenght", "String"));
        AssertMarkedErrors("let l = q && q.Lenght && q.Id", Missing(16, "Lenght", "P"));
        AssertMarkedErrors("let l = q && q.Id.^Length; x.^Length; q.Id", NoMember(39, "Id", "P?"));
        AssertMarkedErrors("let l = 5 && x.^Length");
        AssertMarkedErrors("let l = 5 && (if wrong { 1 } else { 2 })", Unknown(18, "wrong"));

        // What is known afterwards does not depend on the mistake, and no warning says that the left operand is never null.
        AssertMarkedErrors("let l = x || wrong; x.^Length", Unknown(14, "wrong"));
        AssertMarkedErrors("let l = x || x.Lenght; x.^Length", Missing(16, "Lenght", "String"));
        AssertMarkedErrors("Print(x || (y + 1)); x.^Length", NoPlus(15));
        AssertMarkedErrors("let l = x && wrong; x.^Length", Unknown(14, "wrong"));
        foreach (var right in (string[])["q?.Nope", "(q == null || q.Nope)", "(null != q && wrong)", "(q is P && q.Nope)", "((q) !! .Nope)"])
            Assert.Empty(WarningsOf($"let l = q || {right}"));
        Assert.Equal(["'!!' is not needed because a value of type 'P' is never null"], WarningsOf("let l = q || (p!!.T(\"\") && q.Nope)"));
        Assert.Equal(["This comparison is always 'false' because a value of type 'P' is never null"], WarningsOf("let l = q || (p == null || q.Nope)"));
        Assert.Empty(WarningsOf("let l = q?.Id || (q == null || q?.Id?.Nope)"));
        Assert.Single(WarningsOf("let l = p.Id || (p == null || p.Id.Nope)"));
        Assert.Single(WarningsOf("let l = p.Id || (p is P && p.Id.Nope)"));
        Assert.Single(WarningsOf("let l = p.Id || (p?.T(\"\") == c || p.Id.Nope)"));
        Assert.Single(WarningsOf("let l = x || (x.Length == null || x.Nope)"));

        // The type of the other operand is not known, so nothing else is reported.
        AssertMarkedErrors("if x { let l = q && x.Lenght }", NotABool(4, "String?", "x != null"), NoOperator(18, "&&", "P?", "Bool", Note("q != null", 16)));

        AssertMarkedErrors("let l: Bool = x && x.Lenght", NoOperator(17, "&&", "String?", "Bool", Note("x != null", 15)));
        AssertMarkedErrors("if x && x.Lenght { }", NoOperator(6, "&&", "String?", "Bool", Note("x != null", 4)));
        AssertMarkedErrors("let l = !(x && x.Lenght)", NoOperator(13, "&&", "String?", "Bool", Note("x != null", 11)));
        AssertMarkedErrors("let l = c && x.^Length");

        static IEnumerable<string> WarningsOf(string statement)
        {
            var (_, diagnostics, _) = Analyze($"{Declarations}\n{statement}\nreturn 0 }}\nfunc Main() {{ }}");
            Assert.Contains(diagnostics, static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
            return diagnostics.Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Warning).Select(static diagnostic => diagnostic.Message);
        }
    }

    /// <summary>
    /// Where a value is silent, an operator or a comparison says nothing about it, but a mistake about another value in it is still one.
    /// </summary>
    [Fact]
    public void MistakeNextToASilentValue_IsReported()
    {
        AssertMarkedErrors("if x { if x && z { z.Length } }", NotABool(4, "String?", "x != null"),
            NoOperator(13, "&&", "String?", "String?", Note("z != null", 16)));
        AssertMarkedErrors("if x { if z && S(x) { z.Length } }", NotABool(4, "String?", "x != null"),
            NoOperator(13, "&&", "String?", "Bool", Note("z != null", 11)));
        AssertMarkedErrors("if x != nil && (z && x.Length > 3) { z.Length }", Unknown(9), NoOperator(19, "&&", "String?", "Bool", Note("z != null", 17)));
        AssertMarkedErrors("if x { if S(x) || z { z.^Length } }", NotABool(4, "String?", "x != null"),
            NoOperator(16, "||", "Bool", "String?", Note("z != null", 19)));
        AssertMarkedErrors("if x { if x && c { x.Length } }", NotABool(4, "String?", "x != null"));
    }

    /// <summary>
    /// Only an operand with an error of its own may be meant to be <c>null</c>.
    /// </summary>
    [Fact]
    public void ComparisonWithASilentValue_ProvesNothing()
    {
        AssertMarkedErrors("if x { if x != z { z.^Length } }", NotABool(4, "String?", "x != null"));
        AssertMarkedErrors("if x != nil && z != x { z.^Length }", Unknown(9));
        AssertMarkedErrors("if x == nil { return 1 }; if x == z { return 1 }; z.^Length", Unknown(9));
        AssertMarkedErrors("let l = wrong; if z != l { z.^Length }", Unknown(9, "wrong"));
        AssertMarkedErrors("if x { if z != x.Lenght + wrong { z.Length } }", NotABool(4, "String?", "x != null"), Unknown(27, "wrong"));
    }

    /// <summary>
    /// The right operand of a <c>||</c> runs where the left one is false, so if it uses the value, that is meant not to be null there.
    /// </summary>
    [Fact]
    public void NullableOperandOfOr_IsMeantAsNullIfTheOtherOneUsesIt()
    {
        AssertMarkedErrors("if x || x.Length > 0 { return 1 }; x.Length", NoOperator(6, "||", "String?", "Bool", Note("x == null", 4)));
        AssertMarkedErrors("if x || x.Length > 0 { x.^Length }", NoOperator(6, "||", "String?", "Bool", Note("x == null", 4)));
        AssertMarkedErrors("if p.Id || S(p.Id) { return 1 }; p.Id.Length", NoOperator(9, "||", "String?", "Bool", Note("p.Id == null", 4)));
        AssertMarkedErrors("if x || c || x.Length == 0 { return 1 }; x.Length", NoOperator(6, "||", "String?", "Bool", Note("x == null", 4)));
        AssertMarkedErrors("if c || x || x.Length == 0 { return 1 }; x.Length", NoOperator(6, "||", "Bool", "String?", Note("x == null", 9)));
        AssertMarkedErrors("if (c || (c || x)) || c || x.Length == 0 { return 1 }; x.Length", NoOperator(13, "||", "Bool", "String?", Note("x == null", 16)));
        AssertMarkedErrors("if x || z || x.Length > z.Length { return 1 }; x.Length + z.Length",
            NoOperator(6, "||", "String?", "String?", Note("x == null", 4), Note("z == null", 9)));
        AssertMarkedErrors("if p.Id || S( (p) . Id ) { return 1 }; p.Id.Length", NoOperator(9, "||", "String?", "Bool", Note("p.Id == null", 4)));
        AssertMarkedErrors("if p.Id || S(q?.Id ?? \"\") { }", NoOperator(9, "||", "String?", "Bool", Note("p.Id != null", 4)));
        AssertMarkedErrors("if (x && c) || x == \"a\" { }", NoOperator(7, "&&", "String?", "Bool", Note("x != null", 5)));
        AssertMarkedErrors("if x || c { x.^Length } else { x.^Length }", NoOperator(6, "||", "String?", "Bool", Note("x != null", 4)));
        AssertMarkedErrors("if c || x { x.^Length }", NoOperator(6, "||", "Bool", "String?", Note("x != null", 9)));
        AssertMarkedErrors("if !(x || c) { x.^Length }", NoOperator(8, "||", "String?", "Bool", Note("x != null", 6)));
        AssertMarkedErrors("if b || b == true { }", NoOperator(6, "||", "Bool?", "Bool", MayBeNull(4, "Bool?")));
    }

    /// <summary>
    /// Where the test would not have held, or would have proved nothing, the value may still be null.
    /// </summary>
    [Fact]
    public void ValueThatTheTestWouldNotHaveProved_MayStillBeNull()
    {
        AssertMarkedErrors("if x { } else { x.^Length }", NotABool(4, "String?", "x != null"));
        AssertMarkedErrors("if x { }; x.^Length", NotABool(4, "String?", "x != null"));
        AssertMarkedErrors("if x { return 1 }; x.^Length", NotABool(4, "String?", "x != null"));
        AssertMarkedErrors("if !x { x.^Length }", NoNot(4, "String?", "x == null"));
        AssertMarkedErrors("if y { x.^Length }", NotABool(4, "Int?", "y != null"));
    }

    /// <summary>
    /// Where the name that is tested does not exist, any value that may be null can be meant, on each path that the test decides.
    /// </summary>
    [Theory]
    [InlineData("if wrong { x.Length }", 4)]
    [InlineData("if wrong == null { return 1 }; x.Length + z.Length", 4)]
    [InlineData("if (null != wrong) { x.Length }", 13)]
    [InlineData("if !(wrong == null) { x.Length }", 6)]
    [InlineData("if wrong is String { x.Length }", 4)]
    [InlineData("if wrong.Id == null { return 1 }; p.Id.Length", 4)]
    [InlineData("if String.IsNullOrEmpty(wrong) { return 1 }; x.Length", 25)]
    [InlineData("if x == wrong.Id || wrong == null { return 1 }; z.Length", 9, 21)]
    [InlineData("if c || wrong == null { return 1 }; x.Length", 9)]
    [InlineData("let l = wrong != null && x.Length > 0", 9)]
    [InlineData("let l = wrong != null ? x.Length : 0", 9)]
    [InlineData("while wrong != null { x.Length }", 7)]
    [InlineData("while wrong == null { }; x.Length", 7)]
    [InlineData("do { } while wrong == null; x.Length", 14)]
    [InlineData("while c { if wrong == null { continue }; x.Length }", 14)]
    [InlineData("when { wrong == null -> return 1; else -> x.Length }", 8)]
    [InlineData("when wrong { null -> return 1; else -> x.Length }", 6)]
    [InlineData("when wrong { null -> return 1; \"a\" -> x.Length }; z.Length", 6)]
    [InlineData("when wrong { is String -> x.Length; else -> 0 }", 6)]
    [InlineData("let l = wrong ?? return 1; x.Length", 9)]
    [InlineData("let l = (wrong) ?? (return 1); x.Length", 10)]
    [InlineData("let l = wrong ?? retrun; x.Length", 9, 18, "retrun")]
    // A literal that is misspelled may decide the condition.
    [InlineData("if x == null && wrong { return 1 }; x.Length", 17)]
    [InlineData("if wrong && x == null { return 1 }; x.Length", 4)]
    [InlineData("if x == null || wrong { return 1 }; x.Length + z.Length", 17)]
    // What is copied from such a value is not known either.
    [InlineData("if wrong == null { return 1 }; let l = x; let m = c ? l : \"a\"; m.Length", 4)]
    public void TestOfAMissingName_IsTheOnlyError(string statements, int column, int? otherColumn = null, string other = "wrong")
        => AssertMarkedErrors(statements, otherColumn is { } second ? [Unknown(column, "wrong"), Unknown(second, other)] : [Unknown(column, "wrong")]);

    [Fact]
    public void TestOfAMissingMember_IsTheOnlyError()
    {
        AssertMarkedErrors("if p.Wrong != null { p.Id.Length }", Missing(6, "Wrong", "P"));
        AssertMarkedErrors("if p.Wrong == null { return 1 }; p.Id.Length", Missing(6, "Wrong", "P"));
        AssertMarkedErrors("let l = p.Wrong ?? return 1; p.Id.Length", Missing(11, "Wrong", "P"));
        AssertMarkedErrors("when p.Wrong { null -> return 1; else -> p.Id.Length }", Missing(8, "Wrong", "P"));
        AssertErrors("class C(let Id: String?) {\nfunc T(): Int { if self.Di == null { return 1 }; return Id.Length }\nfunc U(): Int = Di == null ? 0 : self.Id.Length\n}\nfunc Main() { }",
            "SILK2065 2:25: The type 'C' has no member named 'Di'", "SILK2001 3:17: The name 'Di' does not exist in the current context");
    }

    /// <summary>
    /// In a <c>when</c>, a value that does not exist is compared with the subject, which is meant to be null or not.
    /// </summary>
    [Fact]
    public void MissingNameInAnEntry_IsTheOnlyError()
    {
        AssertMarkedErrors("when x { nil -> return 1; else -> x.Length }", Unknown(10));
        AssertMarkedErrors("when x { nil -> 0; \"a\" -> x.Length; else -> x.Length }", Unknown(10));
        AssertMarkedErrors("when x { nil -> return 1 }; x.Length", Unknown(10));
        AssertMarkedErrors("when c { wrong -> return 1; else -> x.Length }", Unknown(10, "wrong"));

        // The subject is known, and so is whether the other entries cover its values.
        AssertMarkedErrors("when x { nil -> return 1; else -> z.^Length }", Unknown(10));
        AssertMarkedErrors("let l = when x { nil -> 1; null -> 2 }", "SILK2042 @9: 'when' must have an 'else' branch when its value is used, unless its entries cover every value", Unknown(18));
    }

    /// <summary>
    /// After a condition with a syntax error, it is not known what that tests, also if the code before the error can be bound.
    /// </summary>
    [Theory]
    [InlineData("if String.IsNullOrEmpty x { return 1 }")]
    [InlineData("if not x { return 1 }")]
    [InlineData("if x. { return 1 }")]
    [InlineData("if x = null { return 1 }")]
    [InlineData("while String.IsNullOrEmpty x { }")]
    [InlineData("when String.IsNullOrEmpty x { true -> return 1 }")]
    [InlineData("when { x null -> return 1 }")]
    public void ConditionWithASyntaxError_IsTheOnlyError(string statement)
        => AssertOnlySyntaxErrors($"{Declarations}\n{statement}\nx.Length + z.Length\nreturn 0 }}\nfunc Main() {{ }}");

    [Fact]
    public void ConditionThatBreaksOff_HasNoErrorAboutNull()
    {
        foreach (var condition in (string[])["x == null ||", "!", "x =="])
        {
            var (_, diagnostics) = AnalyzeWithSyntaxErrors($"{Declarations}\nif {condition} {{ return 1 }}\nx.Length + z.Length\nreturn 0 }}\nfunc Main() {{ }}");
            Assert.Equal(["A lambda expression is not yet supported by the compiler"], diagnostics.Select(static diagnostic => diagnostic.Message));
        }
    }

    /// <summary>
    /// The branch begins where the condition ends, so what it tests is not part of that.
    /// </summary>
    [Fact]
    public void TestRightAfterACondition_IsNotPartOfIt()
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors($"{Declarations}\nlet v = if (c)wrong ?? return 1 else wrong ?? return 1\nx.Length\nreturn 0 }}\nfunc Main() {{ }}");
        Assert.Equal(Enumerable.Repeat("The name 'wrong' does not exist in the current context", 2), diagnostics.Select(static diagnostic => diagnostic.Message));
    }

    /// <summary>
    /// The value may still be null on a path that the test does not decide, and so may one that it cannot have narrowed.
    /// </summary>
    [Fact]
    public void ValueThatATestOfAMissingNameCannotNarrow_MayStillBeNull()
    {
        AssertMarkedErrors("if wrong == null { }; x.^Length", Unknown(4, "wrong"));
        AssertMarkedErrors("if wrong == null { c } else if c { y } else { z }; x.^Length", Unknown(4, "wrong"));
        AssertMarkedErrors("if wrong != null { x.Trim() }; x.^Length", Unknown(4, "wrong"));
        AssertMarkedErrors("if c && wrong == null { return 1 }; x.^Length", Unknown(9, "wrong"));
        AssertMarkedErrors("if c { if wrong == null { return 1 } }; x.^Length", Unknown(11, "wrong"));
        AssertMarkedErrors("if x == null && wrong { return 1 }; z.^Length", Unknown(17, "wrong"));
        AssertMarkedErrors("if wrong == null { p.Name.~Length.CompareTo(1) }; x.^Length", Unknown(4, "wrong"));
        AssertMarkedErrors("let l = wrong ?? x.^Length; x.^Length", Unknown(9, "wrong"));
        AssertMarkedErrors("let l = wrong ?? return z.^Length; x.Length", Unknown(9, "wrong"));
        AssertMarkedErrors("when wrong { null -> 1; else -> 2 }; x.^Length", Unknown(6, "wrong"));
        AssertMarkedErrors("let l = wrong ?? 5; x.^Length", Unknown(9, "wrong"));
        AssertMarkedErrors("let l = wrong == null || S(z!!); x.^Length", Unknown(9, "wrong"));
        AssertMarkedErrors("x.^Length; if wrong == null { return 1 }", Unknown(14, "wrong"));

        // A smart cast does not apply to these, or they are declared after the test.
        AssertMarkedErrors("if wrong == null { return 1 }; p.Name.~Length", Unknown(4, "wrong"));
        AssertMarkedErrors("var l = x; if wrong == null { return 1 }; l.~Length", Unknown(15, "wrong"));
        AssertMarkedErrors("if wrong == null { return 1 }; let l: String? = \"a\"; l.^Length", Unknown(4, "wrong"));
        AssertMarkedErrors("let l: String? = wrong ?? return 1; l.^Length", Unknown(18, "wrong"));

        // Of a call, only the arguments can be narrowed, whatever the name of the function is.
        AssertMarkedErrors("if Wrong() { return 1 }; x.^Length", NoFunction(4, "Wrong"));
        AssertMarkedErrors("if p.Wrong() { return 1 }; p.Id.^Length", Missing(6, "Wrong", "P"));
    }

    /// <summary>
    /// A missing name hides nothing where no value that may be null could be tested in its place: next to an operator that does not take null, as an
    /// index, in a template, or as a member of a type.
    /// </summary>
    [Theory]
    [InlineData("1 > wrong", 5)]
    [InlineData("(wrong) <= 1", 2)]
    [InlineData("1 + wrong == 2", 5)]
    [InlineData("-wrong == 2", 2)]
    [InlineData("x == null && 1 > wrong", 18)]
    [InlineData("\"abc\"[wrong] == 'b'", 7)]
    [InlineData("Math.Abs(1 + wrong) == 1", 14)]
    [InlineData("\"${wrong}\" == \"a\"", 4)]
    [InlineData("1 > p.Wrong", 7, "P")]
    [InlineData("d == System.DayOfWeek.Wrong", 23, "DayOfWeek")]
    [InlineData("d == .Wrong", 7, "DayOfWeek")]
    [InlineData("P.Wrong == null", 3, "P")]
    public void MissingNameThatCannotBeNull_HidesNothing(string condition, int column, string? type = null)
    {
        AssertHidesNothing("if @ { return 1 }; x.^Length");
        AssertHidesNothing("while @ { return 1 }; x.^Length");
        AssertHidesNothing("when { @ -> return 1; else -> x.^Length }");

        void AssertHidesNothing(string statements)
        {
            var start = statements.IndexOf('@', StringComparison.Ordinal);
            AssertMarkedErrors($"let d = System.DayOfWeek.Monday; {statements.Replace("@", condition, StringComparison.Ordinal)}",
                type is null ? Unknown(33 + start + column, "wrong") : Missing(33 + start + column, "Wrong", type));
        }
    }

    [Fact]
    public void MissingNameThatCannotBeNull_HidesNothingInASubjectAnEntryOrACoalescing()
    {
        AssertMarkedErrors("when 1 + wrong { 2 -> return 1; else -> x.^Length }", Unknown(10, "wrong"));
        AssertMarkedErrors("when x { \"a\" + wrong -> return 1; else -> x.^Length }", Unknown(16, "wrong"));
        AssertMarkedErrors("when x { P.Wrong -> return 1; else -> x.^Length }", Missing(12, "Wrong", "P"));
        AssertMarkedErrors("when System.DayOfWeek.Monday { .Wrong -> return 1; else -> x.^Length }", Missing(33, "Wrong", "DayOfWeek"));
        AssertMarkedErrors("let l = P.Wrong ?? return 1; x.^Length", Missing(11, "Wrong", "P"));
    }

    /// <summary>
    /// The place of the name itself counts, not the operator around that.
    /// </summary>
    [Theory]
    [InlineData("1 > wrong.Id", 5)]
    [InlineData("1 > (wrong ?? 2)", 6)]
    [InlineData("1 + Math.Abs(wrong) == 1", 14)]
    [InlineData("wrong[0] == 'b'", 1)]
    [InlineData("\"abc\"[wrong.Id] == 'b'", 7)]
    [InlineData("\"${wrong.Id}\" == \"a\"", 4)]
    [InlineData("wrong.Monday == System.DayOfWeek.Monday", 1)]
    [InlineData("System.DayOfWeek.Monday == wrong", 28)]
    [InlineData("!wrong", 2)]
    public void MissingNameThatMayBeNull_IsTheOnlyError(string condition, int column)
        => AssertMarkedErrors($"if {condition} {{ return 1 }}; x.Length", Unknown(3 + column, "wrong"));

    /// <summary>
    /// Where paths meet, a value counts as tested if each of them may have tested it, whether that hides the same name or not.
    /// </summary>
    [Fact]
    public void ValueThatEachPathMayHaveTested_HasNoErrorAboutNull()
    {
        AssertMarkedErrors("if c { if x == null { return 1 } } else { if wrong == null { return 1 } }; x.Length + z.^Length", Unknown(46, "wrong"));
        AssertMarkedErrors("if wrong == null { return 1 }; let l = z; if c { if l == null { return 1 } } else { if wrong { return 1 } }; l.Length", Unknown(4, "wrong"), Unknown(88, "wrong"));

        // On the path through the first branch, 'x' is null.
        AssertMarkedErrors("if x == null && wrong { c } else if x == null && wrong { return 1 }; x.^Length", Unknown(17, "wrong"), Unknown(50, "wrong"));
    }

    /// <summary>
    /// What is kept about the conditions does not grow with their number. If it does, this takes several minutes instead of about a second.
    /// </summary>
    [Fact]
    public async Task MissingNameInManyConditions_TakesNoLongerThanAnyOther()
    {
        const int Count = 300;
        var blocks = Enumerable.Range(0, Count).Select(static i => string.Create(CultureInfo.InvariantCulture, $$"""
            let a{{i}} = Read()
            if a{{i}} == null {
                return 0
            }
            if wrong.Strict && a{{i}}.Length > 5 || wrong.Short && a{{i}}.Length > 9 {
                return 0
            }
            """));
        var source = $"func Read(): String? = null\nfunc F(): Int {{\n{string.Join('\n', blocks)}\nreturn 0\n}}\nfunc Main() {{ }}";

        var (_, diagnostics, _) = await Task.Run(() => Analyze(source)).WaitAsync(TimeSpan.FromSeconds(60));

        Assert.Equal(2 * Count, diagnostics.Count);
        Assert.All(diagnostics, static error => Assert.Equal(DiagnosticDescriptors.Binder.UndefinedIdentifier, error.Descriptor));
    }

    /// <summary>
    /// If the test names a value that may be null, that is the one that is meant.
    /// </summary>
    [Fact]
    public void OtherValueThanTheTestedOne_MayStillBeNull()
    {
        AssertMarkedErrors("if x == nil { return 1 }; z.^Length", Unknown(9));
        AssertMarkedErrors("if x == nil { return 1 }; if x == nil { return 1 }; z.^Length", Unknown(9), Unknown(35));
        AssertMarkedErrors("if x == nil { return 1 }; when x { nil -> return 1; else -> return z.^Length }", Unknown(9), Unknown(36));
        AssertMarkedErrors("if wrong == null { return 1 }; let l: String? = \"a\"; if x == nil { return 1 }; l.^Length", Unknown(4, "wrong"), Unknown(62));
        AssertMarkedErrors("if wrong == null { return 1 }; let l: String? = \"a\"; when x { nil -> return 1; else -> 0 }; l.^Length", Unknown(4, "wrong"), Unknown(63));
        AssertMarkedErrors("if x == null { return 1 }; when x { wrong -> return 1; else -> z.^Length }", Unknown(37, "wrong"));
        AssertMarkedErrors("when x { null -> return 1; wrong -> return 2; else -> 0 }; z.^Length", Unknown(28, "wrong"));
        AssertMarkedErrors("if x.IsNull() { return 1 }; z.^Length", Missing(6, "IsNull", "String"));
        AssertMarkedErrors("if y.HasValue { x.^Length }", NoHasValue(6, "y != null", 4));
        AssertMarkedErrors("if Wrong.IsNullOrEmpty(x) { return 1 }; x.Length; z.^Length", Unknown(4, "Wrong"));
    }

    /// <summary>
    /// A mistake that has nothing to do with null is still one of a value that may have been tested.
    /// </summary>
    [Fact]
    public void OtherMistakeAfterATestOfAMissingName_IsReported()
    {
        AssertAfterTest("x.Lenght", Missing(3, "Lenght", "String"));
        AssertAfterTest("x.Lenght()", Missing(3, "Lenght", "String"));
        AssertAfterTest("x?.Lenght", Missing(4, "Lenght", "String"));
        AssertAfterTest("p.Id.Lenght; p.Di", Missing(6, "Lenght", "String"), Missing(16, "Di", "P"));
        AssertAfterTest("S(x); S(y)", "SILK2007 @9: Argument for parameter 's' of 'S': cannot convert type 'Int?' to 'String'");
        AssertAfterTest("let l: Int = x", "SILK2009 @14: Cannot convert type 'String?' to 'Int'");
        AssertAfterTest("if x { }", NotABool(4, "String?", "x != null"));
        AssertAfterTest("-x", "SILK2021 @1: Operator '-' cannot be applied to an operand of type 'String?'");
        AssertAfterTest("let l: String?; Print(l)", "SILK2030 @23: Variable 'l' must be assigned before it is used");

        AssertAfterTest("var u: Int; when b { true -> u = 1; false -> u = 2 }; Print(u)", "SILK2030 @61: Variable 'u' must be assigned before it is used");
        AssertAfterTest("let l = when b { true -> 1; false -> 2 }", "SILK2042 @9: 'when' must have an 'else' branch when its value is used, unless its entries cover every value");
        AssertAfterTest("(c ? x : null).Length", "SILK2351 @16: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or copy it into a 'let' local and check the copy");
        AssertAfterTest("S(c ? x : p.Name)", "SILK2009 @11: Cannot convert type 'String?' to 'String'\n@11: 'String?' may be null; use '??', '!!' or check for null first");

        // What is made of the value has the same mistakes.
        AssertAfterTest("let l = x; l.Lenght", Missing(14, "Lenght", "String"));
        AssertAfterTest("var l = x; l = 3; l.Lenght", "SILK2009 @16: Cannot convert type 'Int' to 'String?'\n@16: use a template to convert it, as in '\"${3}\"'", Missing(21, "Lenght", "String"));
        AssertMarkedErrors("let l = wrong == null ? \"\" : x; l.Lenght", Unknown(9, "wrong"), Missing(35, "Lenght", "String"));
        AssertMarkedErrors("if x == null && wrong { return 1 }; x.Lenght", Unknown(17, "wrong"), Missing(39, "Lenght", "String"));
        AssertAfterTest("let l = x!!; l.Lenght", Missing(16, "Lenght", "String"));
        AssertAfterTest("let l = x ?? \"a\"; l.Lenght", Missing(21, "Lenght", "String"));
        AssertAfterTest("let l = x ?? return 1; l.Lenght", Missing(26, "Lenght", "String"));
        AssertAfterTest("if x == null { return 1 }; x.Lenght", Missing(30, "Lenght", "String"));
        AssertAfterTest("if String.IsNullOrEmpty(x) { return 1 }; x.Lenght", Missing(44, "Lenght", "String"));
        AssertAfterTest("if x != null { c }; x.Lenght", Missing(23, "Lenght", "String"));
        AssertAfterTest("if x == null && c { return 1 }; x.Lenght", Missing(35, "Lenght", "String"));
        AssertAfterTest("if a is String { c }; a.Lenght", Missing(25, "Lenght", "Any"));
        AssertAfterTest("if x != null { c }; when x { null -> return 1; else -> return x.Lenght }", Missing(65, "Lenght", "String"));
        AssertMarkedErrors("if x == null { return 1 }; if wrong == null { return 1 }; x.Lenght", Unknown(31, "wrong"), Missing(61, "Lenght", "String"));

        // The errors are written with their columns after the test.
        static void AssertAfterTest(string statements, params string[] errors)
        {
            const string Test = "if wrong == null { return 1 }; ";
            AssertMarkedErrors(Test + statements,
                [Unknown(4, "wrong"), .. errors.Select(static error => Regex.Replace(error, "@([0-9]+)", static match
                    => string.Create(CultureInfo.InvariantCulture, $"@{int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) + Test.Length}")))]);
        }
    }

    /// <summary>
    /// A test for a type proves that type as it does anywhere else, before and after a test of a missing name.
    /// </summary>
    [Fact]
    public void TypeTestBesideATestOfAMissingName_ProvesTheType()
    {
        const string Test = "if wrong == null { return 1 }; ";
        AssertMarkedErrors(Test + "if a is String { a.Length; S(a) }", Unknown(4, "wrong"));
        AssertMarkedErrors(Test + "if a !is String { return 1 }; let l: String = a", Unknown(4, "wrong"));
        AssertMarkedErrors(Test + "if a is String && a.Length > 1 { }", Unknown(4, "wrong"));
        AssertMarkedErrors(Test + "when a { is String -> a.Length; else -> 0 }", Unknown(4, "wrong"));
        AssertMarkedErrors(Test + "a as String; a.Length", Unknown(4, "wrong"));
        AssertMarkedErrors("if a !is String? { return 1 }; if wrong == null { return 1 }; a.Length", Unknown(35, "wrong"));
        AssertMarkedErrors("if a !is String? { return 1 }; if wrong == null { return 1 }; a.Lenght", Unknown(35, "wrong"), Missing(65, "Lenght", "String"));
    }

    /// <summary>
    /// Whatever only null makes wrong is an error of this kind.
    /// </summary>
    [Fact]
    public void ErrorThatOnlyNullCauses_IsLeftOut()
    {
        foreach (var statements in (string[])
            [
                "x[0]", "S(x)", "S(c ? x : \"a\")", "let l: String = x", "let l: Int = y", "-y", "y + 1", "let l: String = x + p.Name", "y + y > 2", "\"a\" + x == x + \"a\"", "if b { }", "if !b { }", "while c && b { }",
                "for i in 0...y { }", "when y { in 0...3 -> 1; else -> 2 }", "Math.Abs(y)", "p.Id.Trim().Length",
            ])
        {
            AssertErrors($"{Declarations}\nif wrong == null {{ return 1 }}; {statements}\nreturn 0 }}\nfunc Main() {{ }}", "SILK2001 4:4: The name 'wrong' does not exist in the current context");
        }
    }

    /// <summary>
    /// The type of a value that may have been tested stays the same, and so does the one of code with an error that is left out. So neither a
    /// warning nor another error follows, nor is another overload chosen.
    /// </summary>
    [Fact]
    public void TestOfAMissingName_AddsNothing()
    {
        foreach (var statements in (string[])
            [
                "x == null", "x != null && c", "x ?? \"a\"", "x?.Length", "x!!", "x is String", "let l = x; l == null", "let l = x; l is String", "p.Id?.Length",
                "var l = x; l = null", "var l = c ? x : \"a\"; l = null", "when x { null -> 1; else -> 2 }", "when x { is String -> 1; null -> 2; else -> 3 }",
                "when b { true -> return 1; false -> return 2 }; x.Length",
                "let l = q.T(\"a\"); l.Foo; l.Bar; let m: String = l", "let l = x.Length; l.Foo; let m: String = l; S(l)", "q.T(nope, nope)", "x.Substring(true, c)",
                "let u: Int; var w: Int; x.Substring(u, w)", "let l = -y; S(l); S(l)", "when q.Id { is Int -> 1; 5 -> 2; else -> 3 }", "let l = q.Id; l.Length", "q.Name.Length",
                "var l = q.Id; l = 3", "var l = x.Length; l = null",
            ])
        {
            AssertOnlyMissing($"if wrong == null {{ return 1 }}; {statements}");
        }

        foreach (var value in (string[])
            ["(wrong == null ? \"\" : x)", "(if wrong == null { \"\" } else { x })", "(when wrong { null -> \"a\"; else -> x })"])
        {
            foreach (var use in (string[]) ["@ ?? \"a\"", "@ == null", "@?.Length", "@!!", "@ is String", "when @ { null -> 1; else -> 2 }", "c && @ == null", "\"${@ ?? \"z\"}\"", "var l = @; l = null", "let l = @; l ?? \"a\"; l.Length"])
                AssertOnlyMissing(use.Replace("@", value, StringComparison.Ordinal));
        }

        // The operand is not bound again: the 'break' would no longer keep what the test of 'x' proves.
        AssertMarkedErrors("if x == null { return 1 }; while true { if (q ?? break).Id == wrong { c } }; x.Length", Unknown(63, "wrong"));

        const string Overloads = """
            open class A { }
            func O(s: Int): String = ""
            func O(s: Int?): Int = 1
            func Q(a: A): String = ""
            func Q(a: Any?): Int = 1
            """;
        AssertErrors(Overloads + "\nfunc F(i: Int?, a: A?): Int { if wrong == null { return 1 }; let l: Int = O(i); return Q(a) }\nfunc Main() { }",
            "SILK2001 6:34: The name 'wrong' does not exist in the current context");

        static void AssertOnlyMissing(string statements)
            => AssertErrors($"{Declarations}\n{statements}\nreturn 0 }}\nfunc Main() {{ }}",
                $"SILK2001 4:{statements.IndexOf("wrong", StringComparison.Ordinal) + 1}: The name 'wrong' does not exist in the current context");
    }

    /// <summary>
    /// No test applies to a copy in a <c>var</c>, and the arguments of a function that does not exist are not bound.
    /// </summary>
    [Fact]
    public void RareForms_KeepTheSecondError()
    {
        AssertMarkedErrors("if wrong == null { return 1 }; var l = x; l.~Length", Unknown(4, "wrong"));
        AssertMarkedErrors("if Wrong(p.Di) { return 1 }; p.Id.^Length", NoFunction(4, "Wrong"));
    }

    /// <summary>
    /// A test of a value to which smart casts do not apply would have proved nothing either, and it is not the reason for the other error.
    /// </summary>
    [Fact]
    public void ValueThatIsNeverSmartCast_MayStillBeNull()
    {
        AssertMarkedErrors("if p.Name { p.Name.~Length }", NotABool(4, "String?", "p.Name != null"));
        AssertMarkedErrors("if p.Name != nil { p.Name.~Length }", Unknown(14));
        AssertMarkedErrors("var v = x; if v { v.~Length }", NotABool(15, "String?", "v != null"));
        AssertMarkedErrors("var v = x; if v && v.~Length > 0 { v.~Length }");
        AssertMarkedErrors("if p?.Name { S(p?.Name) }", NotABool(4, "String?", "p?.Name != null"), NotAString(16));
        AssertMarkedErrors("if !q?.Id { return 1 }; S(q?.Id)", NoNot(4, "String?", "q?.Id == null"), NotAString(27));
        AssertMarkedErrors("if q?.Id != nil { S(q?.Id) }", Unknown(13), NotAString(21));

        static string NotAString(int column)
            => $"SILK2007 @{column}: Argument for parameter 's' of 'S': cannot convert type 'String?' to 'String'{MayBeNull(column, "String?")}";
    }

    /// <summary>
    /// People who know C# test a value of a value type with <c>HasValue</c>. Uses that <c>y != null</c> would make valid say nothing.
    /// </summary>
    [Fact]
    public void HasValue_IsTheOnlyError()
    {
        AssertMarkedErrors("if y.HasValue { let n: Int = y }", NoHasValue(6, "y != null", 4));
        AssertMarkedErrors("if !y.HasValue { return 1 }; y + 1", NoHasValue(7, "y == null", 5));
        AssertMarkedErrors("if !(y.HasValue) { } else { y + 1 }", NoHasValue(8, "y == null", 6));
        AssertMarkedErrors("if !!y.HasValue { y + 1 }", NoHasValue(8, "y != null", 6));
        AssertMarkedErrors("if y.HasValue && y > 3 && c { y + 1 }", NoHasValue(6, "y != null", 4));
        AssertMarkedErrors("if !y.HasValue || y > 3 { return 1 }; y + 1", NoHasValue(7, "y == null", 5));
        AssertMarkedErrors("if !(y.HasValue && c) { return 1 }; y + 1", NoHasValue(8, "y != null", 6));
        AssertMarkedErrors("while (y).HasValue { y + 1 }", NoHasValue(11, "y != null", 8));
        AssertMarkedErrors("let n: Int = y.HasValue ? y : 0", NoHasValue(16, "y != null", 14));
        AssertMarkedErrors("when { y.HasValue -> y + 1; else -> 0 }", NoHasValue(10, "y != null", 8));
        AssertMarkedErrors("if b.HasValue { let l: Bool = b }", NoHasValue(6, "b != null", 4, "Bool?"));
        AssertMarkedErrors("if !(!c ? y : null).HasValue { }", NoHasValue(21, "(!c ? y : null) == null", 6));
        AssertMarkedErrors("let has = y.HasValue", NoHasValue(13, "y != null", 11));
        AssertMarkedErrors("let i = q?.Id?.Length; if (i ?? y).HasValue { i }", NoHasValue(36, "i ?? y != null", 28));
    }

    /// <summary>
    /// Where <c>y != null</c> would have proved nothing about a value, its uses are errors of their own.
    /// </summary>
    [Fact]
    public void ValueThatHasValueWouldNotHaveProved_MayStillBeNull()
    {
        AssertMarkedErrors("if y.HasValue { } else { y + 1 }", NoHasValue(6, "y != null", 4), NoPlus(28));
        AssertMarkedErrors("if y.HasValue || y + 1 > 3 { }", NoHasValue(6, "y != null", 4), NoPlus(20));
        AssertMarkedErrors("if !y.HasValue { y + 1 }", NoHasValue(7, "y == null", 5), NoPlus(20));
        AssertMarkedErrors("let has = y.HasValue; if has { y + 1 }", NoHasValue(13, "y != null", 11), NoPlus(34));
        AssertMarkedErrors("var v = y; if v.HasValue { v + 1 }", NoHasValue(17, "v != null", 15), NoPlus(30, "v"));
        AssertMarkedErrors("if y.HasValue { x.^Length }", NoHasValue(6, "y != null", 4));

        // 'x' is asserted only where the call has run.
        AssertMarkedErrors("if q?.T(x!!).HasValue { x.Length } else { x.^Length }", NoHasValue(14, "q?.T(x!!) != null", 4, "Bool?"));
    }

    /// <summary>
    /// After <c>y.HasValue</c>, as after <c>y != null</c>, the value has the type <c>Int</c>, which has none of these members either.
    /// </summary>
    [Fact]
    public void UseThatIsWrongAfterTheRightTest_IsStillAnError()
    {
        AssertMarkedErrors("if y.HasValue { y.Value + 1 }", NoHasValue(6, "y != null", 4), NoValueAfterTest(19));
        AssertMarkedErrors("if y.HasValue && y.Value > 1 { y.GetValueOrDefault() }", NoHasValue(6, "y != null", 4), NoValueAfterTest(20), Missing(34, "GetValueOrDefault"));
        AssertMarkedErrors("let n = y.HasValue ? y.Value : 0", NoHasValue(11, "y != null", 9), NoValueAfterTest(24));
        AssertMarkedErrors("if y.HasValue { } else { y.Value }", NoHasValue(6, "y != null", 4), NoValue(28, "y", 26));
        AssertMarkedErrors("if y.HasValue { if !y.HasValue { } }", NoHasValue(6, "y != null", 4), Missing(23, "HasValue"));
        AssertMarkedErrors("if y.HasValue { S(y) }", NoHasValue(6, "y != null", 4), "SILK2007 @19: Argument for parameter 's' of 'S': cannot convert type 'Int' to 'String'\n@19: use a template to convert it, as in '\"${y}\"'");
    }

    /// <summary>
    /// A test or cast after <c>s.HasValue</c> counts too. One for a type that is not known leaves the type of the value unknown.
    /// </summary>
    [Fact]
    public void TypeTestAfterHasValue_Counts()
    {
        AssertInStruct("if s.HasValue && s is IHas { s.Value }", "s != null");
        AssertInStruct("if s.HasValue { s as IHas; s.Value }", "s != null");
        AssertInStruct("if s.HasValue { if s is IHas { s.Value } }", "s != null");
        AssertInStruct("if s.HasValue { s.Value }", "s != null", "SILK2315 3:35: 'S' implements 'IHas.Value' only for 'IHas'; use it on '(s as IHas)'\n2:49: 'S.IHas.Value' is declared here");
        AssertMarkedErrors("if y.HasValue && y is Unknown { y.Value }", NoHasValue(6, "y != null", 4), "SILK2014 @23: The type 'Unknown' could not be found");
        AssertMarkedErrors("if y is Unknown { y.Value }", "SILK2014 @9: The type 'Unknown' could not be found");
        AssertMarkedErrors("y as Unknown; y.Value", "SILK2014 @6: The type 'Unknown' could not be found");

        static void AssertInStruct(string statement, string example, params string[] others)
            => AssertErrorsBesideWarnings(
                $"interface IHas {{ let Value: Int }}\nstruct S(let N: Int) : IHas {{ override let IHas.Value: Int = 1 }}\nfunc F(s: S?) {{ {statement} }}\nfunc Main() {{ }}",
                [NoHasValue(22, example, 20, "S?").Replace("@", "3:", StringComparison.Ordinal), .. others]);
    }

    /// <summary>
    /// A <c>HasValue</c> that is no test of a value type for null has no note.
    /// </summary>
    [Fact]
    public void OtherHasValue_HasNoNote()
    {
        AssertMarkedErrors("if x.HasValue { x.Length }", Missing(6, "HasValue", "String"));
        AssertMarkedErrors("if y.HasValue() { y + 1 }", Missing(6, "HasValue"));
        AssertMarkedErrors("y.HasValue = true", Missing(3, "HasValue"));
        AssertMarkedErrors("Bool.TryParse(\"\", &y.HasValue)", Missing(22, "HasValue"));
        AssertMarkedErrors("if y?.HasValue { }", "SILK2065 @7: The type 'Int' has no member named 'HasValue'");
        AssertErrors("struct V(let HasValue: Bool, let N: Int)\nfunc F(v: V?) { if v.HasValue { v.N } }\nfunc Main() { }",
            NoMember(22, "HasValue", "V?").Replace("@", "2:", StringComparison.Ordinal), NoMember(35, "N", "V?").Replace("@", "2:", StringComparison.Ordinal));
        AssertErrors("struct V(let Value: Int)\nfunc F(v: V?) { if v.HasValue { v.Value } }\nfunc Main() { }",
            NoHasValue(22, "v != null", 20, "V?").Replace("@", "2:", StringComparison.Ordinal));
    }

    /// <summary>
    /// People who know Kotlin test a value with a function that does not exist, or that is static. It is not known what result it is meant
    /// to have for null, so nothing is reported for either.
    /// </summary>
    [Fact]
    public void CallThatDoesNotExist_IsTheOnlyError()
    {
        AssertMarkedErrors("if x.IsNullOrEmpty() { return 1 }; x.Length", Static(6, "IsNullOrEmpty"));
        AssertMarkedErrors("if !x.IsNullOrEmpty() { x.Length }", Static(7, "IsNullOrEmpty"));
        AssertMarkedErrors("if x?.IsNullOrEmpty() ?? true { return 1 }; x.Length", Static(7, "IsNullOrEmpty"));
        AssertMarkedErrors("if (x?.IsNullOrEmpty()) == false { x.Length }", Static(8, "IsNullOrEmpty"));
        AssertMarkedErrors("if x?.IsNullOrEmpty() { return 1 }; x.Length", Static(7, "IsNullOrEmpty"));
        AssertMarkedErrors("if IsNullOrEmpty(x) { return 1 }; x.Length", NoFunction(4, "IsNullOrEmpty"));
        AssertMarkedErrors("if x.IsNull() || x.Length > 0 { return 1 }; x.Length", Missing(6, "IsNull", "String"));
        AssertMarkedErrors("if c && x.IsPresent() { x.Length }", Missing(11, "IsPresent", "String"));
        AssertMarkedErrors("while p.Id.IsNull() { }; p.Id.Length", Missing(12, "IsNull", "String"));
        AssertMarkedErrors("let l = (x.IsNull()) ? 0 : x.Length", Missing(12, "IsNull", "String"));
        AssertMarkedErrors("when { x.IsNull() -> 0; else -> x.Length }", Missing(10, "IsNull", "String"));
        AssertMarkedErrors("if x.IsNull() { return 1 }; if Foo(x) && b { }", Missing(6, "IsNull", "String"), NoFunction(32, "Foo"));
        AssertMarkedErrors("if x.IsNull() { return 1 }; if b && Foo(x) { }", Missing(6, "IsNull", "String"), NoFunction(37, "Foo"));
        AssertMarkedErrors("if p.IsNull(x) { return 1 }; x.Length", Missing(6, "IsNull", "P"));
        AssertMarkedErrors("if P.IsNull(x) { return 1 }; x.Length", Missing(6, "IsNull", "P"));
        AssertMarkedErrors("if q.IsNull() { return 1 }; q.T(\"\")", Missing(6, "IsNull", "P"));

        // Where the value hides the type that it is named like, the error says that as well.
        AssertMarkedErrors("let Math = y; Math.Max(1, 2)", "SILK2251 @20: 'Int.Max' is static, and 'Math' is a value here, not a type");
    }

    [Fact]
    public void PropertyThatDoesNotExist_IsTheOnlyError()
    {
        AssertMarkedErrors("if x.IsEmpty { x.Length }", Missing(6, "IsEmpty", "String"));
        AssertMarkedErrors("if !x.IsEmpty { x.Length }", Missing(7, "IsEmpty", "String"));
        AssertMarkedErrors("if x.IsEmpty || x.Length > 0 { return 1 }; x.Length", Missing(6, "IsEmpty", "String"));
        AssertMarkedErrors("if (x?.IsEmpty) == false { x.Length }", Missing(8, "IsEmpty", "String"));
        AssertMarkedErrors("if x?.IsEmpty ?? true { return 1 }; x.Length", Missing(7, "IsEmpty", "String"));
        AssertMarkedErrors("while p.Id.IsEmpty { }; p.Id.Length", Missing(12, "IsEmpty", "String"));
        AssertMarkedErrors("if x.Empty { x.Length }", Static(6, "Empty"));
        AssertMarkedErrors("if y.HasValue == true { y + 1 }", NoHasValue(6, "y != null", 4));

        // One that is no condition, or that the value has, is no mistaken test, and another value may still be null.
        AssertMarkedErrors("x.IsEmpty; x.^Length", Missing(3, "IsEmpty", "String"));
        AssertMarkedErrors("if x.Length { x.^Length }", NoMember(6, "Length", "String?"));
        AssertMarkedErrors("if x.IsEmpty { z.^Length }", Missing(6, "IsEmpty", "String"));
        AssertMarkedErrors("if x != null && x.IsEmpty { return 1 }; x.^Length", Missing(19, "IsEmpty", "String"));
    }

    /// <summary>
    /// A check for null helps only if the value has the member.
    /// </summary>
    [Fact]
    public void PropertyThatDoesNotExistOrIsStatic_IsWhatTheErrorSays()
    {
        AssertMarkedErrors("Print(x.Foo)", Missing(9, "Foo", "String"));
        AssertMarkedErrors("Print(x.Empty)", Static(9, "Empty"));
        AssertMarkedErrors("Print(q.Foo.Bar)", Missing(9, "Foo", "P"));
        AssertMarkedErrors("q.Foo = 1", Missing(3, "Foo", "P"));
        AssertMarkedErrors("p.Name.Foo", Missing(8, "Foo", "String"));
        AssertMarkedErrors("x.Value", Missing(3, "Value", "String"));
        AssertMarkedErrors("x.Trim", "SILK2084 @3: 'String.Trim' is a method and must be called");
        AssertMarkedErrors("let Math = y; Math.PI", "SILK2250 @20: The type 'Int' has no member named 'PI'; 'Math' is a value here, not a type");
        AssertErrors("class A : Missing { }\nfunc F(a: A?) { a.T }\nfunc Main() { }",
            "SILK2014 1:11: The type 'Missing' could not be found", NoMember(19, "T", "A?").Replace("@", "2:", StringComparison.Ordinal));
    }

    /// <summary>
    /// People who know C# get the value of a value type with <c>Value</c>, which <c>y!!</c> does, but it cannot be changed there.
    /// </summary>
    [Fact]
    public void ValueOfAValueType_HasANoteWhereAnAssertionCanTakeItsPlace()
    {
        AssertMarkedErrors("let n: Int = y.Value", NoValue(16, "y", 14));
        AssertMarkedErrors("y.Value = 4; if y != null { y.Value = 4 }; var v = y; v.Value += 1", Missing(3, "Value"), Missing(31, "Value"), Missing(57, "Value"));
        AssertMarkedErrors("Print(-(y ?? null).Value)", NoValue(20, "(y ?? null)", 8));
        AssertMarkedErrors("Print(q?.Id?.Length.Value)", NoValue(21, "q?.Id?.Length", 7));
        AssertMarkedErrors("Print(y.Value.ToString())", NoValue(9, "y", 7));
        AssertMarkedErrors("Print((y\n).Value)", Missing(4, "Value").Replace("@4", "5:3", StringComparison.Ordinal));
        AssertMarkedErrors("y.Value = 3", Missing(3, "Value"));
        AssertMarkedErrors("y.Value += 3", Missing(3, "Value"));
        AssertMarkedErrors("y.Value++", Missing(3, "Value"));
        AssertMarkedErrors("Math.DivRem(7, 2, &y.Value)", Missing(22, "Value"));
        AssertMarkedErrors("Print(y?.Value)", Missing(10, "Value"));

        AssertInStruct("s.Value.N", NoValue(3, "s", 1, "S"));
        AssertInStruct("s.Value.Get()", NoValue(3, "s", 1, "S"));
        AssertInStruct("s.Value.B.N = 1", NoValue(3, "s", 1, "S"));
        AssertInStruct("s.Value.N = 1", Missing(3, "Value", "S"));
        AssertInStruct("s.Value.N += 1", Missing(3, "Value", "S"));
        AssertInStruct("s.Value.Add()", Missing(3, "Value", "S"));

        static void AssertInStruct(string statement, string error)
            => AssertErrors(
                $"class B(var N: Int)\nstruct S(var N: Int, let B: B) {{ func Get(): Int = N; mutating func Add() {{ N = N + 1 }} }}\nfunc F(s: S?) {{\n{statement} }}\nfunc Main() {{ }}",
                error.Replace("@", "4:", StringComparison.Ordinal));
    }

    /// <summary>
    /// <c>x.Equals(null)</c> is meant as <c>x == null</c>, so where that would have proved nothing, the value may still be null.
    /// </summary>
    [Fact]
    public void EqualsNull_IsTheOnlyError()
    {
        AssertMarkedErrors("if x.Equals(null) { return 1 }; x.Length", NoEquals(6, "x == null", 4));
        AssertMarkedErrors("if !x.Equals((null)) { x.Length }", NoEquals(7, "x != null", 5));
        AssertMarkedErrors("if x.Equals(null) || x.Length > 0 { return 1 }; x.Length", NoEquals(6, "x == null", 4));
        AssertMarkedErrors("if x.Equals(null) == false { x.Length }", NoEquals(6, "x != null", 4));
        AssertMarkedErrors("if x.Equals(null) != false { return 1 }; x.Length", NoEquals(6, "x == null", 4));
        AssertMarkedErrors("if y.Equals(null) { return 1 }; y + 1", NoEquals(6, "y == null", 4, "Int?"));
        AssertMarkedErrors("let none = p.Id.Equals(null)", NoEquals(17, "p.Id == null", 12));
        AssertMarkedErrors("if x.Equals(null) { x.^Length }", NoEquals(6, "x == null", 4));
        AssertMarkedErrors("if x.Equals(null) { }; x.^Length", NoEquals(6, "x == null", 4));
        AssertMarkedErrors("var v = x; if v.Equals(null) { return 1 }; v.~Length", NoEquals(17, "v == null", 15).Replace("check for null first", "copy it into a 'let' local and check the copy", StringComparison.Ordinal));

        static string NoEquals(int column, string example, int noteColumn, string type = "String?") => NoMember(column, "Equals", type) + Note(example, noteColumn);
    }

    /// <summary>
    /// A call of a member that the value has if it is not null, or one that is no condition, is no mistaken test for null.
    /// </summary>
    [Fact]
    public void OtherCallWithAnError_IsNoTestForNull()
    {
        AssertMarkedErrors("if x.StartsWith(\"a\") { x.^Length }", NoMember(6, "StartsWith", "String?"));
        AssertMarkedErrors("if x.Equals(z) { x.^Length }", NoMember(6, "Equals", "String?"));
        AssertMarkedErrors("if x.Length() { x.^Length }", "SILK2058 @6: 'Length' is a property of type 'Int' and cannot be called");
        AssertMarkedErrors("if S(x) { x.^Length }", $"SILK2007 @6: Argument for parameter 's' of 'S': cannot convert type 'String?' to 'String'{MayBeNull(6, "String?")}");
        AssertMarkedErrors("x.Reset(); x.^Length", Missing(3, "Reset", "String"));
        AssertMarkedErrors("if x.IsNull() { z.^Length }", Missing(6, "IsNull", "String"));
        AssertMarkedErrors("if p.Id.IsNull() { return 1 }; if q != null { q.Id.^Length }", Missing(9, "IsNull", "String"));
        AssertMarkedErrors("if x != null && x.IsBlank() { return 1 }; x.^Length", Missing(19, "IsBlank", "String"));
        AssertMarkedErrors("if x != null { if x.IsBlank() { let i: Int = x } }", Missing(21, "IsBlank", "String"),
            "SILK2009 @46: Cannot convert type 'String' to 'Int'");
        AssertMarkedErrors("if null.Equals(null) { }", "SILK2355 @4: 'null' has no type; write a value here instead");
        AssertMarkedErrors("var v = x; if v.IsNull() { return 1 }; v.~Length", Missing(17, "IsNull", "String"));
        AssertMarkedErrors("if q?.Id.IsNull() { return 1 }; q?.Id.~Length", Missing(10, "IsNull", "String"));
    }

    /// <summary>
    /// The example is what the whole comparison with <c>true</c> or <c>false</c> means.
    /// </summary>
    [Theory]
    [InlineData("if y.HasValue == false { return 1 }; y + 1", 6, "y == null")]
    [InlineData("if y.HasValue == true { y + 1 }", 6, "y != null")]
    [InlineData("if y.HasValue != false { y + 1 }", 6, "y != null")]
    [InlineData("if y.HasValue != true { return 1 }; y + 1", 6, "y == null")]
    [InlineData("if false == y.HasValue { return 1 }; y + 1", 15, "y == null")]
    [InlineData("if (y.HasValue) == (false) { return 1 }; y + 1", 7, "y == null")]
    [InlineData("if !(y.HasValue == false) { y + 1 }", 8, "y != null")]
    [InlineData("if !(y.HasValue == true) { return 1 }; y + 1", 8, "y == null")]
    [InlineData("if !y.HasValue == false { }", 7, "y != null")]
    [InlineData("if (y.HasValue == false) == false { y + 1 }", 7, "y != null")]
    [InlineData("let has = y.HasValue == false", 13, "y == null")]
    [InlineData("if !(y.HasValue && c == false) { }", 8, "y != null")]
    public void HasValueComparedWithABool_IsTheOnlyError(string statements, int column, string example)
        => AssertMarkedErrors(statements, NoHasValue(column, example, column - 2));

    /// <summary>
    /// A member of a type that is not known may exist.
    /// </summary>
    [Fact]
    public void CallOfAMemberThatIsNotKnown_SaysThatTheValueMayBeNull()
        => AssertErrors("class A : Missing { }\nfunc F(a: A?) { a.T() }\nfunc Main() { }",
            "SILK2014 1:11: The type 'Missing' could not be found", NoMember(19, "T", "A?").Replace("@", "2:", StringComparison.Ordinal));

    [Fact]
    public void HasValueOfAProperty_TestsTheProperty()
    {
        AssertErrors("class Room(let Size: Int?)\nfunc F(r: Room) { if r.Size.HasValue { r.Size + 1; r.Size.Value } }\nfunc Main() { }",
            NoHasValue(29, "r.Size != null", 22).Replace("@", "2:", StringComparison.Ordinal),
            NoValueAfterTest(59, "r.Size").Replace("@", "2:", StringComparison.Ordinal));
        AssertErrors("class K(let N: Int?, var M: Int?) { func F() { if N.HasValue { self.N + 1 }; if self.M.HasValue { M + 1 }; if N.HasValue { N.Value } } }\nfunc Main() { }",
            NoHasValue(53, "N != null", 51).Replace("@", "1:", StringComparison.Ordinal),
            NoHasValue(88, "self.M != null", 81).Replace("@", "1:", StringComparison.Ordinal),
            NoPlus(101, "M").Replace("@", "1:", StringComparison.Ordinal),
            NoHasValue(113, "N != null", 111).Replace("@", "1:", StringComparison.Ordinal),
            NoValueAfterTest(126, "N").Replace("@", "1:", StringComparison.Ordinal));
    }

    [Fact]
    public void PropertyOfSelf_IsTheSameWithAndWithoutSelf()
        => AssertErrors("class K(let N: String?) { func F() { if N || self.N.Length > 0 { return }; Print(N.Length) } }\nfunc Main() { }",
            "SILK2020 1:43: Operator '||' cannot be applied to operands of type 'String?' and 'Bool'\n1:41: compare it with 'null', as in 'N == null'");

    [Fact]
    public void OtherErrorNextToAUse_Stays()
        => AssertMarkedErrors("if x { S(x.Length > wrong ? x : wrong) }", NotABool(4, "String?", "x != null"), Unknown(21, "wrong"), Unknown(33, "wrong"));

    [Fact]
    public void NoteOnTheTest_ShowsWhatIsWritten()
    {
        AssertMarkedErrors("if (c ? x : null) { }", NotABool(4, "String?", "(c ? x : null) != null", noteColumn: 5));
        AssertMarkedErrors("if x ?? p.Name { }", NotABool(4, "String?", "x ?? p.Name != null"));
        AssertMarkedErrors("if a as? String { }", NotABool(4, "String?", "a as? String != null"));

        // One of several lines is not shown.
        AssertErrors("func F(x: String?, c: Bool) {\nif (if c {\nx } else { null }) { } }\nfunc Main() { }", "SILK2029 2:4: A condition must be of type 'Bool', not 'String?'");

        // A copy of the value would be a 'Bool'.
        AssertMarkedErrors("var v = a; if v is Bool && v { }",
            $"{NoOperator(25, "&&", "Bool", "Any?")}\n@15: 'v' is not smart-cast because 'v' is declared with 'var'; copy it into a 'let' local and check the copy");
    }
}

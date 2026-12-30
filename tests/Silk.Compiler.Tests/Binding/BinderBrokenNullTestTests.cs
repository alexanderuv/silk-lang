using System.Globalization;
using System.Text.RegularExpressions;
using Silk.Compiler.Diagnostics;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// A condition with an error that is meant to test a value for null: the errors about null wait until it is corrected, and no other error
/// or warning follows from it.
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
    /// one for each <c>^</c>, which is before the <c>Length</c> of a value that may still be null.
    /// </summary>
    private static void AssertMarkedErrors(string statements, params string[] others)
    {
        List<string> errors = [.. others.Select(static error => error.Replace("@", "4:", StringComparison.Ordinal))];
        while (statements.IndexOf('^', StringComparison.Ordinal) is var mark and >= 0)
        {
            statements = statements.Remove(mark, 1);
            errors.Add($"SILK2351 4:{mark + 1}: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first");
        }

        AssertErrorsBesideWarnings($"{Declarations}\n{statements}\nreturn 0 }}\nfunc Main() {{ }}", [.. errors]);
    }

    // A 'Bool?' has the note of a value that may be null instead.
    private static string NotABool(int column, string type, int? noteColumn = null)
        => $"SILK2029 @{column}: A condition must be of type 'Bool', not '{type}'{(type is "Bool?" or "String" ? "" : CompareWithNull(noteColumn ?? column))}";

    private static string NoOperator(int column, string op, string left, string right, params string[] notes)
        => $"SILK2020 @{column}: Operator '{op}' cannot be applied to operands of type '{left}' and '{right}'{string.Concat(notes)}";

    private static string NoNot(int column) => $"SILK2021 @{column}: Operator '!' cannot be applied to an operand of type 'String?'{CompareWithNull(column + 1)}";

    private static string NoMember(int column, string member, string type = "Int?")
        => $"SILK2351 @{column}: Cannot use '{member}' on a value of type '{type}' because it may be null; use '?.', '!!' or check for null first";

    private static string Missing(int column, string member, string type = "Int") => $"SILK2065 @{column}: The type '{type}' has no member named '{member}'";

    private static string MisspelledLength(int column) => $"{Missing(column, "Lenght", "String")}\n@{column}: Did you mean 'Length'?";

    private static string Static(int column, string member) => $"SILK2072 @{column}: 'String.{member}' is static; use it through the type 'String'";

    private static string NoFunction(int column, string name) => $"SILK2002 @{column}: The function '{name}' does not exist";

    private static string NoHasValue(int column, int noteColumn, string type = "Int?") => Missing(column, "HasValue", type.TrimEnd('?')) + CompareWithNull(noteColumn);

    private static string NoValue(int column, int noteColumn, string type = "Int") => $"{Missing(column, "Value", type)}\n@{noteColumn}: use '!!' to get the value";

    private static string NoValueNeeded(int column, int? noteColumn = null, string member = "Value") => $"{Missing(column, member)}\n@{noteColumn ?? column - 2}: use the value itself";

    private static string NoPlus(int column) => NoOperator(column, "+", "Int?", "Int", MayBeNull(column - 2, "Int?", " in parentheses"));

    private static string Unknown(int column, string name = "nil") => $"SILK2001 @{column}: The name '{name}' does not exist in the current context";

    private static string CompareWithNull(int column) => $"\n@{column}: compare it with 'null'";

    private static string MayBeNull(int column, string type, string where = "") => $"\n@{column}: '{type}' may be null; use '??'{where}, '!!' or check for null first";

    [Fact]
    public void NullableValueAsACondition_IsTheOnlyError()
    {
        AssertMarkedErrors("if x { x.Length }", NotABool(4, "String?"));
        AssertMarkedErrors("while (x) { x.Length }", NotABool(7, "String?", noteColumn: 8));
        AssertMarkedErrors("let l = x ? x.Length : 0", NotABool(9, "String?"));
        AssertMarkedErrors("when { x -> x.Length; else -> 0 }", NotABool(8, "String?"));
        AssertMarkedErrors("if p.Id { p.Id.Length }", NotABool(4, "String?"));
        AssertMarkedErrors("if y { let n: Int = y }", NotABool(4, "Int?"));
        AssertMarkedErrors("if q { q.Id }", NotABool(4, "P?"));
        AssertMarkedErrors("if b { let l: Bool = b }", NotABool(4, "Bool?") + MayBeNull(4, "Bool?"));
    }

    [Fact]
    public void NotOfANullableValue_IsTheOnlyError()
    {
        AssertMarkedErrors("if !x { return 1 }; x.Length", NoNot(4));
        AssertMarkedErrors("if !x { } else { x.Length }", NoNot(4));
        AssertMarkedErrors("if !x || x.Length > 0 { return 1 }; x.Length", NoNot(4));
        AssertMarkedErrors("while !p.Id { }; p.Id.Length", NoNot(7));
        AssertMarkedErrors("if !!x { x.Length }", NoNot(5));
        AssertMarkedErrors("if !(c && !x) { }", NoNot(11));
        AssertMarkedErrors("if !b { return 1 }; let l: Bool = b", $"SILK2021 @4: Operator '!' cannot be applied to an operand of type 'Bool?'{MayBeNull(5, "Bool?", " in parentheses")}");
    }

    [Theory]
    [InlineData("if a is Unknown { a.F() }", 9)]
    [InlineData("if a !is Unknown { return 1 }; a.F()", 10)]
    [InlineData("if a is Unknown? { } else { a.ToString() }", 9)]
    public void TestForAnUnknownType_IsTheOnlyError(string statements, int column)
        => AssertMarkedErrors(statements, $"SILK2014 @{column}: The type 'Unknown' could not be found");

    /// <summary>
    /// Each operand is a condition, wherever the operator is.
    /// </summary>
    [Fact]
    public void OperandOfALogicalOperator_HasTheErrorsOfACondition()
    {
        AssertMarkedErrors("if x && x.Length > 0 { x.Length }", NotABool(4, "String?"));
        AssertMarkedErrors("if c && x { x.Length }", NotABool(9, "String?"));
        AssertMarkedErrors("if x || c { return 1 }; x.Length", NotABool(4, "String?"));
        AssertMarkedErrors("if x && y { x.Length + y }", NotABool(4, "String?"), NotABool(9, "Int?"));
        AssertMarkedErrors("if b && b { let l: Bool = b }", NotABool(4, "Bool?") + MayBeNull(4, "Bool?"));
        AssertMarkedErrors("S(x || z || c)", NotABool(3, "String?"), NotABool(8, "String?"));
        AssertMarkedErrors("let l = x || \"you\"", NotABool(9, "String?"), NotABool(14, "String"));
        AssertMarkedErrors("let l = x && Math.Max(x.Length, wrong)", NotABool(9, "String?"), Unknown(33, "wrong"));
        AssertMarkedErrors("if x { if x && z { z.Length } }", NotABool(4, "String?"), NotABool(16, "String?"));
        AssertMarkedErrors("let l = c && x.^Length");
    }

    /// <summary>
    /// Code that is not bound because of an error about null, which waits for no other, may still assert that a value is not null.
    /// </summary>
    [Fact]
    public void AssertionInAnArgumentThatIsNotBound_Counts()
    {
        AssertMarkedErrors("q.T(x!!); x.Length", NoMember(3, "T", "P?"));
        AssertMarkedErrors("q.T(x ?? return 1); x.Length", NoMember(3, "T", "P?"));
    }

    /// <summary>
    /// The value may still be null, so the entries do not cover all of it, which is an error about null.
    /// </summary>
    [Fact]
    public void WhenAfterATestOfAMissingName_NeedsNoEntryForNull()
        => AssertMarkedErrors("if b == nil { return 1 }; let l = when b { true -> 1; false -> 2 }", Unknown(9));

    /// <summary>
    /// It is not known which value of the subject an entry with an error is meant to cover.
    /// </summary>
    [Fact]
    public void MissingNameInAnEntry_CoversNothing()
        => AssertMarkedErrors("let l = when x { nil -> 1; null -> 2 }",
            "SILK2042 @9: 'when' must have an 'else' branch when its value is used, unless its entries cover every value", Unknown(18));

    /// <summary>
    /// A mistake that has nothing to do with null is still one of a value that may have been tested.
    /// </summary>
    [Fact]
    public void OtherMistakeAfterATestOfAMissingName_IsReported()
    {
        AssertAfterTest("x.Lenght", MisspelledLength(3));
        AssertAfterTest("x.Lenght()", MisspelledLength(3));
        AssertAfterTest("x?.Lenght", MisspelledLength(4));
        AssertAfterTest("p.Id.Lenght; p.Di", MisspelledLength(6), Missing(16, "Di", "P"));
        AssertAfterTest("S(x); S(y)", "SILK2007 @9: Argument for parameter 's' of 'S': cannot convert type 'Int?' to 'String'");
        AssertAfterTest("let l: Int = x", "SILK2009 @14: Cannot convert type 'String?' to 'Int'");
        AssertAfterTest("if x { }", NotABool(4, "String?"));
        AssertAfterTest("-x", "SILK2021 @1: Operator '-' cannot be applied to an operand of type 'String?'");
        AssertAfterTest("let l = when b { true -> 1; null -> 2 }", "SILK2042 @9: 'when' must have an 'else' branch when its value is used, unless its entries cover every value");

        // What is made of the value has the same mistakes.
        AssertAfterTest("let l = x; l.Lenght", MisspelledLength(14));
        AssertAfterTest("var l = x; l = 3; l.Lenght", "SILK2009 @16: Cannot convert type 'Int' to 'String?'\n@16: use a template to convert it, as in '\"${3}\"'", MisspelledLength(21));
        AssertMarkedErrors("let l = wrong == null ? \"\" : x; l.Lenght", Unknown(9, "wrong"), MisspelledLength(35));
        AssertMarkedErrors("if x == null && wrong { return 1 }; x.Lenght", Unknown(17, "wrong"), MisspelledLength(39));
        AssertAfterTest("let l = x!!; l.Lenght", MisspelledLength(16));
        AssertAfterTest("let l = x ?? \"a\"; l.Lenght", MisspelledLength(21));
        AssertAfterTest("let l = x ?? return 1; l.Lenght", MisspelledLength(26));
        AssertAfterTest("if x == null { return 1 }; x.Lenght", MisspelledLength(30));
        AssertAfterTest("if String.IsNullOrEmpty(x) { return 1 }; x.Lenght", MisspelledLength(44));
        AssertAfterTest("if x != null { c }; x.Lenght", MisspelledLength(23));
        AssertAfterTest("if x == null && c { return 1 }; x.Lenght", MisspelledLength(35));
        AssertAfterTest("if a is String { c }; a.Lenght", Missing(25, "Lenght", "Any"));
        AssertAfterTest("if x != null { c }; when x { null -> return 1; else -> x.Lenght }", MisspelledLength(58));
        AssertMarkedErrors("if x == null { return 1 }; if wrong == null { return 1 }; x.Lenght", Unknown(31, "wrong"), MisspelledLength(61));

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
        AssertMarkedErrors("if a !is String? { return 1 }; if wrong == null { return 1 }; a.Lenght", Unknown(35, "wrong"), MisspelledLength(65));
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
                "for i in 0...y { }", "when y { in 0...3 -> 1; else -> 2 }", "let l = when b { true -> 1; false -> 2 }", "Math.Abs(y)", "p.Id.Trim().Length",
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
    /// People who know C# test a value of a value type with <c>HasValue</c>. Uses that <c>y != null</c> would make valid say nothing.
    /// </summary>
    [Fact]
    public void HasValue_IsTheOnlyError()
    {
        AssertMarkedErrors("if y.HasValue { let n: Int = y }", NoHasValue(6, 4));
        AssertMarkedErrors("if !y.HasValue { return 1 }; y + 1", NoHasValue(7, 5));
        AssertMarkedErrors("if y.HasValue && y > 3 && c { y + 1 }", NoHasValue(6, 4));
        AssertMarkedErrors("if !y.HasValue || y > 3 { return 1 }; y + 1", NoHasValue(7, 5));
        AssertMarkedErrors("if !(y.HasValue && c) { return 1 }; y + 1", NoHasValue(8, 6));
        AssertMarkedErrors("while (y).HasValue { y + 1 }", NoHasValue(11, 8));
        AssertMarkedErrors("let n: Int = y.HasValue ? y : 0", NoHasValue(16, 14));
        AssertMarkedErrors("when { y.HasValue -> y + 1; else -> 0 }", NoHasValue(10, 8));
        AssertMarkedErrors("if b.HasValue { let l: Bool = b }", NoHasValue(6, 4, "Bool?"));
        AssertMarkedErrors("if !(!c ? y : null).HasValue { }", NoHasValue(21, 6));
        AssertMarkedErrors("let has = y.HasValue", NoHasValue(13, 11));
        AssertMarkedErrors("let i = q?.Id?.Length; if (i ?? y).HasValue { i }", NoHasValue(36, 28));
    }

    /// <summary>
    /// After <c>y.HasValue</c>, as after <c>y != null</c>, the value has the type <c>Int</c>, which has none of these members either.
    /// </summary>
    [Fact]
    public void UseThatIsWrongAfterTheRightTest_IsStillAnError()
    {
        AssertMarkedErrors("if y.HasValue { y.Value + 1 }", NoHasValue(6, 4), NoValueNeeded(19));
        AssertMarkedErrors("if y.HasValue && y.Value > 1 { y.GetValueOrDefault() }", NoHasValue(6, 4), NoValueNeeded(20), NoValueNeeded(34, member: "GetValueOrDefault"));
        AssertMarkedErrors("let n = y.HasValue ? y.Value : 0", NoHasValue(11, 9), NoValueNeeded(24));
        AssertMarkedErrors("if y.HasValue { } else { y.Value }", NoHasValue(6, 4), NoValue(28, 26));
        AssertMarkedErrors("if y.HasValue { if !y.HasValue { } }", NoHasValue(6, 4), Missing(23, "HasValue"));
        AssertMarkedErrors("if y.HasValue { S(y) }", NoHasValue(6, 4), "SILK2007 @19: Argument for parameter 's' of 'S': cannot convert type 'Int' to 'String'\n@19: use a template to convert it, as in '\"${y}\"'");
    }

    /// <summary>
    /// A test or cast after <c>s.HasValue</c> counts too. One for a type that is not known leaves the type of the value unknown.
    /// </summary>
    [Fact]
    public void TypeTestAfterHasValue_Counts()
    {
        AssertInStruct("if s.HasValue && s is IHas { s.Value }");
        AssertInStruct("if s.HasValue { s as IHas; s.Value }");
        AssertInStruct("if s.HasValue { if s is IHas { s.Value } }");
        AssertInStruct("if s.HasValue { s.Value }", "SILK2315 3:35: 'S' implements 'IHas.Value' only for 'IHas'; use it on '(s as IHas)'\n2:49: 'S.IHas.Value' is declared here");
        AssertMarkedErrors("if y.HasValue && y is Unknown { y.Value }", NoHasValue(6, 4), "SILK2014 @23: The type 'Unknown' could not be found");
        AssertMarkedErrors("if y is Unknown { y.Value }", "SILK2014 @9: The type 'Unknown' could not be found");
        AssertMarkedErrors("y as Unknown; y.Value", "SILK2014 @6: The type 'Unknown' could not be found");

        static void AssertInStruct(string statement, params string[] others)
            => AssertErrorsBesideWarnings(
                $"interface IHas {{ let Value: Int }}\nstruct S(let N: Int) : IHas {{ override let IHas.Value: Int = 1 }}\nfunc F(s: S?) {{ {statement} }}\nfunc Main() {{ }}",
                [NoHasValue(22, 20, "S?").Replace("@", "3:", StringComparison.Ordinal), .. others]);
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
            NoHasValue(22, 20, "V?").Replace("@", "2:", StringComparison.Ordinal));
    }

    /// <summary>
    /// The value is tested with a function that does not exist, or that is static.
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
        AssertMarkedErrors("if y.HasValue == true { y + 1 }", NoHasValue(6, 4));

        // One that the value has is no mistaken test.
        AssertMarkedErrors("if x.Length { x.^Length }", NoMember(6, "Length", "String?"));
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
    /// People who know C# get the value of a value type with <c>Value</c>, which <c>y!!</c> does. Where that is assigned or checked, <c>y</c> does.
    /// </summary>
    [Fact]
    public void ValueOfAValueType_HasANote()
    {
        AssertMarkedErrors("let n: Int = y.Value", NoValue(16, 14));
        AssertMarkedErrors("Print(-(y ?? null).Value)", NoValue(20, 8));
        AssertMarkedErrors("Print(y.Value.ToString())", NoValue(9, 7));
        AssertMarkedErrors("y.Value = 3", NoValueNeeded(3));
        AssertMarkedErrors("y.Value++", NoValueNeeded(3));
        AssertMarkedErrors("Math.DivRem(7, 2, &y.Value)", NoValueNeeded(22));
        AssertMarkedErrors("Print(y?.Value)", Missing(10, "Value"));
        AssertErrors(
            "class K { class Value { } }\nfunc F(K: Int?) { let v = K.Value }\nfunc Main() { }",
            "SILK2250 2:29: The type 'Int' has no member named 'Value'; 'K' is a value here, not a type\n2:27: use '!!' to get the value");
    }

    /// <summary>
    /// <c>x.Equals(null)</c> is meant as <c>x == null</c>, so where that would have proved nothing, the value may still be null.
    /// </summary>
    [Fact]
    public void EqualsNull_IsTheOnlyError()
    {
        AssertMarkedErrors("if x.Equals(null) { return 1 }; x.Length", NoEquals(6, 4));
        AssertMarkedErrors("if !x.Equals((null)) { x.Length }", NoEquals(7, 5));
        AssertMarkedErrors("if x.Equals(null) || x.Length > 0 { return 1 }; x.Length", NoEquals(6, 4));
        AssertMarkedErrors("if x.Equals(null) == false { x.^Length }", NoEquals(6, 4));
        AssertMarkedErrors("if x.Equals(null) != false { return 1 }; x.^Length", NoEquals(6, 4));
        AssertMarkedErrors("if y.Equals(null) { return 1 }; y + 1", NoEquals(6, 4, "Int?"));
        AssertMarkedErrors("let none = p.Id.Equals(null)", NoEquals(17, 12));
        AssertMarkedErrors("if x.Equals(null) { x.^Length }", NoEquals(6, 4));
        AssertMarkedErrors("if x.Equals(null) { }; x.^Length", NoEquals(6, 4));

        static string NoEquals(int column, int noteColumn, string type = "String?") => NoMember(column, "Equals", type) + CompareWithNull(noteColumn);
    }

    /// <summary>
    /// A call of a member that the value has if it is not null, or one that is no condition, is no mistaken test for null.
    /// </summary>
    [Fact]
    public void OtherCallWithAnError_IsNoTestForNull()
    {
        AssertMarkedErrors("if x.StartsWith(\"a\") { x.^Length }", NoMember(6, "StartsWith", "String?"));
        AssertMarkedErrors("if x.Equals(z) { x.^Length }", NoMember(6, "Equals", "String?"));
        AssertMarkedErrors("if x.Length() { }", "SILK2058 @6: 'Length' is a property of type 'Int' and cannot be called");
        AssertMarkedErrors("if S(x) { x.^Length }", $"SILK2007 @6: Argument for parameter 's' of 'S': cannot convert type 'String?' to 'String'{MayBeNull(6, "String?")}");
        AssertMarkedErrors("if x != null { if x.IsBlank() { let i: Int = x } }", Missing(21, "IsBlank", "String"),
            "SILK2009 @46: Cannot convert type 'String' to 'Int'");
        AssertMarkedErrors("if null.Equals(null) { }", "SILK2355 @4: 'null' has no type; write a value here instead");
    }

    [Theory]
    [InlineData("if y.HasValue == false { return 1 }; y + 1", 6)]
    [InlineData("if y.HasValue != false { y + 1 }", 6)]
    [InlineData("if false == y.HasValue { return 1 }; y + 1", 15)]
    [InlineData("if (y.HasValue == false) == false { y + 1 }", 7)]
    public void HasValueComparedWithABool_IsTheOnlyError(string statements, int column)
        => AssertMarkedErrors(statements, NoHasValue(column, column - 2));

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
            NoHasValue(29, 22).Replace("@", "2:", StringComparison.Ordinal),
            NoValueNeeded(59, 52).Replace("@", "2:", StringComparison.Ordinal));
        AssertErrors("class K(let N: Int?, var M: Int?) { func F() { if N.HasValue { self.N + 1 }; if self.M.HasValue { M + 1 }; if N.HasValue { N.Value } } }\nfunc Main() { }",
            NoHasValue(53, 51).Replace("@", "1:", StringComparison.Ordinal),
            NoHasValue(88, 81).Replace("@", "1:", StringComparison.Ordinal),
            NoHasValue(113, 111).Replace("@", "1:", StringComparison.Ordinal),
            NoValueNeeded(126).Replace("@", "1:", StringComparison.Ordinal));
    }

    [Fact]
    public void PropertyOfSelf_IsTheSameWithAndWithoutSelf()
        => AssertErrors("class K(let N: String?) { func F() { if N || self.N.Length > 0 { return }; Print(N.Length) } }\nfunc Main() { }",
            NotABool(41, "String?").Replace("@", "1:", StringComparison.Ordinal));

    [Fact]
    public void OtherErrorNextToAUse_Stays()
        => AssertMarkedErrors("if x { S(x.Length > wrong ? x : wrong) }", NotABool(4, "String?"), Unknown(21, "wrong"), Unknown(33, "wrong"));
}

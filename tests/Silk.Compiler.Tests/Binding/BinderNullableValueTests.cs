using Silk.Compiler.Diagnostics;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Nullable value types: what converts to them, what an error says that only null causes, and which overloads and overrides
/// they fit.
/// </summary>
public sealed class BinderNullableValueTests
{
    private const string Declarations = """
        struct Point(let X: Int)
        func N(): Int? = null
        func L(): Long? = null
        func B(): Bool? = null
        func S(): String? = null
        func T(n: Int) { }

        """;

    /// <summary>
    /// Binds the statements after <see cref="Declarations"/>; errors in them are in line 7, from column 15.
    /// </summary>
    private static void AssertErrorsIn(string statements, params string[] expected)
        => AssertErrors($"{Declarations}func Main() {{ {statements} }}", expected);

    private static string MayBeNull(int column, string type, string coalesced = "'??'") => $"\n7:{column}: '{type}' may be null; use {coalesced}, '!!' or check for null first";

    [Theory]
    [InlineData("Int32?", "Int?")]
    [InlineData("Byte?", "UInt8?")]
    [InlineData("Bool?", "Bool?")]
    [InlineData("Char?", "Char?")]
    [InlineData("NInt?", "NInt?")]
    [InlineData("Point?", "Point?")]
    [InlineData("DayOfWeek?", "DayOfWeek?")]
    [InlineData("System.DateTime?", "DateTime?")]
    public void ValueType_IsNullableEverywhere(string type, string name)
    {
        var program = AssertNoDiagnostics($$"""
            {{Declarations}}interface I { let A: {{type}}
              func F(a: {{type}}): {{type}} }
            class K(let A: {{type}}) { var B: {{type}} = null }
            struct V(let A: {{type}}, var B: {{type}})
            let top: {{type}} = null
            func F(a: {{type}}, b: {{type}} = null): {{type}} { return a }
            func Main() { var x: {{type}} = null; x = F(null); F(x, V(x, null).A); K(x).B = null; let a: Any? = x }
            """);

        Assert.Equal(name, program.Functions.Single(static function => function.Symbol is { Name: "F", Parameters.Count: 2 }).Symbol.Parameters[0].Type.Name);
    }

    [Theory]
    [InlineData("let a: Long? = N(); let b: Double? = N(); let c: Long? = 5; let d: Long? = -5; let e: UInt8? = 255; let f: Float? = 1")]
    [InlineData("let a: Int? = 'a'; let b: Char? = 'a'; let c: Long? = b; let d: DayOfWeek? = .Monday")]
    [InlineData("let a: Any? = N(); let b: IFormattable? = N(); let c: IComparable? = 5")]
    [InlineData("let a: Double? = true ? 1 : N(); let b: UInt8? = true ? 1 : null; let c = true ? N() : 1; let d: Long? = c")]
    public void Value_ConvertsToANullableType(string statements) => AssertErrorsIn(statements);

    [Theory]
    [InlineData("let a: UInt8? = 300", "SILK2012 7:31: Integer literal '300' is out of range for type 'UInt8?'")]
    [InlineData("let a: Int? = L()", "SILK2026 7:29: Cannot implicitly convert type 'Long?' to 'Int?' because the conversion could lose data; use '?.ToInt()' to convert it")]
    [InlineData("let a: Int? = 5L", "SILK2026 7:29: Cannot implicitly convert type 'Long' to 'Int?' because the conversion could lose data; use 'ToInt()' to convert it")]
    [InlineData("let a: Int = L()", "SILK2009 7:28: Cannot convert type 'Long?' to 'Int'\n7:28: 'Long?' may be null; use '!!.ToInt()', or '?.ToInt()' with '??'")]
    [InlineData("let a: Point? = N()", "SILK2009 7:31: Cannot convert type 'Int?' to 'Point?'")]
    [InlineData("let a: Point = null", "SILK2353 7:30: 'null' cannot be converted to 'Point'; only a nullable type can hold it")]
    public void OtherValue_DoesNotConvert(string statement, string error) => AssertErrorsIn(statement, error);

    /// <summary>
    /// The error has a note at the value where only null is wrong.
    /// </summary>
    [Theory]
    [InlineData("let a: Long = N()", "SILK2009 7:29: Cannot convert type 'Int?' to 'Long'", 29, "Int?")]
    [InlineData("let a: Any = N()", "SILK2009 7:28: Cannot convert type 'Int?' to 'Any'", 28, "Int?")]
    [InlineData("let a: String = S()", "SILK2009 7:31: Cannot convert type 'String?' to 'String'", 31, "String?")]
    [InlineData("T(N())", "SILK2007 7:17: Argument for parameter 'n' of 'T': cannot convert type 'Int?' to 'Int'", 17, "Int?")]
    [InlineData("func F(n: Int = N()) { }", "SILK2051 7:31: Default value of parameter 'n' of 'F': cannot convert type 'Int?' to 'Int'", 31, "Int?")]
    [InlineData("1 < N()", "SILK2020 7:17: Operator '<' cannot be applied to operands of type 'Int' and 'Int?'", 19, "Int?")]
    [InlineData("N() > 1", "SILK2020 7:19: Operator '>' cannot be applied to operands of type 'Int?' and 'Int'", 15, "Int?")]
    [InlineData("1 <= N()", "SILK2020 7:17: Operator '<=' cannot be applied to operands of type 'Int' and 'Int?'", 20, "Int?")]
    [InlineData("N() >= 1", "SILK2020 7:19: Operator '>=' cannot be applied to operands of type 'Int?' and 'Int'", 15, "Int?")]
    [InlineData("false || B()", "SILK2020 7:21: Operator '||' cannot be applied to operands of type 'Bool' and 'Bool?'", 24, "Bool?")]
    [InlineData("B() && true", "SILK2020 7:19: Operator '&&' cannot be applied to operands of type 'Bool?' and 'Bool'", 15, "Bool?")]
    [InlineData("while B() { }", "SILK2029 7:21: A condition must be of type 'Bool', not 'Bool?'", 21, "Bool?")]
    public void NullWhereTheRestFits_IsNoted(string statement, string error, int column, string type)
    {
        if (statement.StartsWith("func", StringComparison.Ordinal))
            AssertErrors($"{Declarations}{new string(' ', 14)}{statement}\nfunc Main() {{ }}", error + MayBeNull(column, type));
        else
            AssertErrorsIn(statement, error + MayBeNull(column, type));
    }

    /// <summary>
    /// An operand of an operator that binds tighter than <c>??</c> needs parentheses. The note shows them for a name or a short chain of
    /// names, with a value of its type for null, but not zero for a divisor.
    /// </summary>
    [Theory]
    [InlineData("n + 1", 1, "Int?", "n", "0")]
    [InlineData("1 - n", 5, "Int?", "n", "0")]
    [InlineData("n / 2", 1, "Int?", "n", "0")]
    [InlineData("-(n)", 3, "Int?", "n", "0")]
    [InlineData("!w.B == true", 2, "Bool?", "w.B", "false")]
    [InlineData("\"a\" + 1 + (1.5 * w.D)", 18, "Double?", "w.D", "0")]
    [InlineData("s + \"a\"", 1, "String?", "s", "\"\"")]
    [InlineData("1 < -n", 6, "Int?", "n", "0")]
    [InlineData("n + 1 ?? 2", 1, "Int?", "n", "0")]
    [InlineData("Takes(n + 1)", 7, "Int?", "n", "0")]
    [InlineData("Takes(1 + w.Next?.N)", 11, "Int?", "w.Next?.N", "0")]
    [InlineData("for i in 0...n { }", 14, "Int?", "n", "0")]
    [InlineData("for i: Long in n...5 { }", 16, "Int?", "n", "0")]
    [InlineData("when 1 { in 0..<n -> { }; else -> { } }", 17, "Int?", "n", "0")]
    [InlineData("1 + w.Next!!.Next!!.N", 5, "Int?")]
    [InlineData("1 + w.Next?.Next?.N", 5, "Int?")]
    [InlineData("-w.I()", 2, "Int?")]
    [InlineData("1 / n", 5, "Int?")]
    [InlineData("5 % (n)", 6, "Int?")]
    [InlineData("1 / -n", 6, "Int?")]
    [InlineData("5 % (+(-n))", 9, "Int?")]
    [InlineData("-n / 2", 2, "Int?", "n", "0")]
    [InlineData("n < 1", 1, "Int?", null, null, "'??'")]
    [InlineData("1 + 1 < n", 9, "Int?", null, null, "'??'")]
    [InlineData("w.B && true", 1, "Bool?", null, null, "'??'")]
    [InlineData("Takes(n)", 7, "Int?", null, null, "'??'")]
    [InlineData("let x: Int = (n)", 15, "Int?", null, null, "'??'")]
    [InlineData("var x = 1; x += n", 17, "Int?", null, null, "'??'")]
    // At a branch or a right operand, a '??' needs no parentheses.
    [InlineData("1 + (n ?? n)", 11, "Int?", null, null, "'??'")]
    [InlineData("1 + (true ? n : 1)", 13, "Int?", null, null, "'??'")]
    [InlineData("-(if true { 1 } else { n })", 24, "Int?", null, null, "'??'")]
    [InlineData("1 + (true ? w.Next?.N : 1)", 13, "Int?", null, null, "'??'")]
    [InlineData("1 + (s != null ? n : s == null ? 1 : 2)", 18, "Int?", null, null, "'??'")]
    [InlineData("Takes(when { true -> 1; else -> ((n)) })", 35, "Int?", null, null, "'??'")]
    [InlineData("let x: String = s ?? (true ? n : 1)", 30, "Int?", null, null, "'??'")]
    [InlineData("1.5 + (true ? n : 1.5)", 15, "Int?", null, null, "'??'")]
    public void NoteOnAnOperand_ShowsTheParenthesesItNeeds(string statement, int column, string type, string? value = null, string? other = null, string coalesced = "'??' in parentheses")
    {
        const string Program = "class W(let N: Int?, let B: Bool?, let D: Double?, let Next: W?) { func I(): Int? = N }\nfunc Takes(n: Int) { }\nfunc F(n: Int?, s: String?, w: W) {\n";
        var advice = value is null ? $"{coalesced}, '!!'" : $"'({value} ?? {other})', '{value}!!'";
        var (_, diagnostics, text) = Analyze($"{Program}{statement}\n}}\nfunc Main() {{ }}");
        var note = Assert.Single(Assert.Single(diagnostics).Notes);

        Assert.Equal((4, column), text.GetLineAndColumn(note.Span.Start));
        Assert.Equal($"'{type}' may be null; use {advice} or check for null first", note.Message);
    }

    /// <summary>
    /// The notes of a conditional or a <c>??</c> are at each value that it may give and that may be null, first those about null and then
    /// those about tests. No operator helps at a literal <c>null</c>, so its note asks for another value.
    /// </summary>
    [Theory]
    [InlineData("(p.A != null ? p.A : 0) + 1", "SILK2020 5:25: Operator '+' cannot be applied to operands of type 'Int?' and 'Int'", "16 tested", "2 test")]
    [InlineData("-(when { c -> n; !c -> { n }; else -> (n ?? (p.A)) })", "SILK2021 5:1: Operator '-' cannot be applied to an operand of type 'Int?'", "15 null", "26 null", "46 null")]
    [InlineData("-(p.A != null ? (c ? p.A : n) : p.A ?? p.A)", "SILK2021 5:1: Operator '-' cannot be applied to an operand of type 'Int?'", "22 tested", "28 null", "40 null", "3 test")]
    [InlineData("-(c ? null : n)", "SILK2021 5:1: Operator '-' cannot be applied to an operand of type 'Int?'", "7 literal", "14 null")]
    [InlineData("-(c ? null : 5)", "SILK2021 5:1: Operator '-' cannot be applied to an operand of type 'Int?'", "7 literal")]
    [InlineData("-(p.A ?? null)", "SILK2021 5:1: Operator '-' cannot be applied to an operand of type 'Int?'", "10 literal")]
    [InlineData("-(null as Int?)", "SILK2021 5:1: Operator '-' cannot be applied to an operand of type 'Int?'", "3 literal")]
    [InlineData("-(c ? p?.N : 5)", "SILK2021 5:1: Operator '-' cannot be applied to an operand of type 'Int?'", "7 null")]
    [InlineData("(p.X is Int ? p.X : 0) + 1", "SILK2020 5:24: Operator '+' cannot be applied to operands of type 'Any?' and 'Int'", "2 test")]
    [InlineData("(if p.X is Int { p.X } else { null }) + 1", "SILK2020 5:39: Operator '+' cannot be applied to operands of type 'Any?' and 'Int'", "5 test")]
    [InlineData("(when { p.X is Int -> { p.X }; else -> { null } }) + 1", "SILK2020 5:52: Operator '+' cannot be applied to operands of type 'Any?' and 'Int'", "9 test")]
    [InlineData("(if p.X is Int { p.X } else { c ? null : null }) + 1", "SILK2020 5:50: Operator '+' cannot be applied to operands of type 'Any?' and 'Int'", "5 test")]
    [InlineData("(if p.X is String { p.X } else { null })?.Length", "SILK2065 5:43: The type 'Any' has no member named 'Length'", "5 test")]
    [InlineData("(p.X is String ? p.X : \"\").Length", "SILK2065 5:28: The type 'Any' has no member named 'Length'", "2 test")]
    [InlineData("(p.X is String ? p.X : \"\")?.Length", "SILK2065 5:29: The type 'Any' has no member named 'Length'", "2 test")]
    [InlineData("(p.X is String ? p.X : \"\")!!.Length", "SILK2065 5:30: The type 'Any' has no member named 'Length'", "2 test")]
    [InlineData("(p.X != null ? p.X : \"\")?.Length", "SILK2065 5:27: The type 'Any' has no member named 'Length'")]
    [InlineData("if (p.X is Bool ? p.X : c) { }", "SILK2029 5:4: A condition must be of type 'Bool', not 'Any?'", "5 test")]
    [InlineData("if (c ? n : 1) { }", "SILK2029 5:4: A condition must be of type 'Bool', not 'Int?'", "5 compare it with 'null', as in '(c ? n : 1) != null'")]
    public void NotesOnAConditional_AreAtItsBranches(string statement, string error, params string[] notes)
    {
        var (_, diagnostics, text) = Analyze($"class P(var A: Int?, var X: Any?, let N: Int)\nfunc F(p: P, n: Int?, c: Bool) {{\n// The statement is in line 5.\n\n{statement}\n}}\nfunc Main() {{ }}");
        var reported = Assert.Single(diagnostics, static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var (line, column) = text.GetLineAndColumn(reported.Span.Start);
        Assert.Equal(error, $"{reported.Descriptor.Id} {line}:{column}: {reported.Message}");
        Assert.Equal(notes, reported.Notes.Select(note => $"{text.GetLineAndColumn(note.Span.Start).Column} {Kind(note.Message)}"));

        static string Kind(string message) => message switch
        {
            "'Int?' may be null; use '??', '!!' or check for null first" => "null",
            "'Int?' may be null; use '??' or '!!'" => "tested",
            "'p.A' is not smart-cast because 'A' is declared with 'var'; copy it into a 'let' local and check the copy" => "test",
            "'p.X' is not smart-cast because 'X' is declared with 'var'; copy it into a 'let' local and check the copy" => "test",
            "'null' makes the type 'Int?'; write a value here instead" => "literal",
            _ => message,
        };
    }

    /// <summary>
    /// The argument of a <c>GetValueOrDefault</c> that is no literal has no note, because binding it would leave traces.
    /// </summary>
    [Fact]
    public void DefaultThatIsNoLiteral_IsNotBound()
        => AssertErrors(
            "func F(n: Int?, m: Int?) { n.GetValueOrDefault(m!!); n.GetValueOrDefault(Foo()); let k = m ?? 2 }\nfunc Foo() = 1 + nope\nfunc Main() { }",
            "SILK2065 1:30: The type 'Int' has no member named 'GetValueOrDefault'",
            "SILK2065 1:56: The type 'Int' has no member named 'GetValueOrDefault'",
            "SILK2001 2:18: The name 'nope' does not exist in the current context");

    [Theory]
    [InlineData("-B()", "SILK2021 7:15: Operator '-' cannot be applied to an operand of type 'Bool?'")]
    [InlineData("N().GetValueOrDefault()", "SILK2065 7:19: The type 'Int' has no member named 'GetValueOrDefault'\n7:15: use 'N() ?? 0'")]
    [InlineData("N().GetValueOrDefault(3) + 1", "SILK2065 7:19: The type 'Int' has no member named 'GetValueOrDefault'\n7:15: use '(N() ?? 3)'")]
    [InlineData("N() + true", "SILK2020 7:19: Operator '+' cannot be applied to operands of type 'Int?' and 'Bool'")]
    [InlineData("if N() { }", "SILK2029 7:18: A condition must be of type 'Bool', not 'Int?'\n7:18: compare it with 'null', as in 'N() != null'")]
    [InlineData("for i in 0...B() { }", "SILK2037 7:28: The bounds of a range must be integers, not 'Bool?'")]
    [InlineData("N().Value", "SILK2065 7:19: The type 'Int' has no member named 'Value'\n7:15: use '!!' to get the value, as in 'N()!!'")]
    [InlineData("var n: Int? = 1; Int.TryParse(\"1\", &n)", "SILK2094 7:51: Parameter 'result' of 'Int.TryParse' needs a variable of type 'Int', not 'Int?'")]
    public void OtherUse_IsOneError(string statement, string error) => AssertErrorsIn(statement, error);

    /// <summary>
    /// There is no <c>Unit?</c> to use instead.
    /// </summary>
    [Fact]
    public void NullWhereThereIsNoNullableType_HasNoAdvice()
        => AssertErrors("func Find(id: Int) { if id == 0 { return null } }\nfunc Main() { }", "SILK2353 1:42: 'null' cannot be converted to 'Unit'");

    /// <summary>
    /// The operands of an equality are compared by their types without the '?', and only a reference has an identity.
    /// </summary>
    [Theory]
    [InlineData("N() == S()", "SILK2020 7:19: Operator '==' cannot be applied to operands of type 'Int?' and 'String?'")]
    [InlineData("N() != \"a\"", "SILK2020 7:19: Operator '!=' cannot be applied to operands of type 'Int?' and 'String'")]
    [InlineData("let u: UInt32? = 1; u == N()", "SILK2027 7:37: Operator '==' cannot be applied to operands of type 'UInt32?' and 'Int?' because signed and unsigned integers do not mix; convert one operand explicitly")]
    [InlineData("N() === null", "SILK2020 7:19: Operator '===' cannot be applied to operands of type 'Int?' and 'Nothing?'")]
    [InlineData("null !== S()", "SILK2020 7:20: Operator '!==' cannot be applied to operands of type 'Nothing?' and 'String?'")]
    [InlineData("5 === null", "SILK2020 7:17: Operator '===' cannot be applied to operands of type 'Int' and 'Nothing?'")]
    [InlineData("N() == Missing()", "SILK2002 7:22: The function 'Missing' does not exist")]
    [InlineData("N() == T(1)", "SILK2016 7:22: An expression of type 'Unit' does not produce a value")]
    [InlineData("N() == 5 && B() == true && null != L() && 1 == L() && S() == \"a\" && N() == null == true")]
    [InlineData("let day: DayOfWeek? = .Monday; day == .Friday || .Monday != day")]
    [InlineData("let a: Any? = N(); a == N() || a == 5 || S() == a || a == null")]
    public void Equality_ComparesTheTypesWithoutNull(string statements, params string[] expected) => AssertErrorsIn(statements, expected);

    /// <summary>
    /// The unknown supertype may relate the classes, so nothing more is reported.
    /// </summary>
    [Theory]
    [InlineData("==")]
    [InlineData("!==")]
    public void EqualityOfClassesWithAnUnknownSupertype_IsNoSecondError(string op)
        => AssertErrors(
            $"class A : Missing\nclass B\nfunc F(a: A?, b: B?) = a {op} b || b {op} a\nfunc Main() {{ }}",
            "SILK2014 1:11: The type 'Missing' could not be found");

    [Fact]
    public void Main_CannotReturnANullableInt()
        => AssertErrors("func Main(): Int? = null", "SILK2019 1:14: The entry point 'Main' must return 'Unit' or 'Int', not 'Int?'");

    [Fact]
    public void Struct_CannotContainItselfThroughANullable()
        => AssertErrors(
            "struct A(let B: B?)\nstruct B(let A: A)\nclass C(let Next: C?, let Value: A?)\nfunc Main() { }",
            "SILK2108 1:14: Struct 'A' contains itself: A -> B -> A; use a class for a recursive structure",
            "SILK2108 2:14: Struct 'B' contains itself: B -> A -> B; use a class for a recursive structure");

    [Theory]
    [InlineData("func F(n: Int) = 1; func F(n: Int?) = \"\"", "Int")]
    [InlineData("func F(n: Long?) = 1; func F(n: Double?) = \"\"", "Int")]
    [InlineData("func F(n: Long) = 1; func F(n: Double?) = \"\"", "Int")]
    [InlineData("func F(n: Int?) = 1; func F(n: Any?) = \"\"", "Int")]
    [InlineData("func F(n: Int?) = 1; func F(n: Any) = \"\"", "Int")]
    public void Overload_WithANullableType_IsChosen(string functions, string type)
        => AssertNoDiagnostics($"{functions.Replace("; ", "\n", StringComparison.Ordinal)}\nfunc Main() {{ let result: {type} = F(5) }}");

    [Fact]
    public void IntegerOverloadWithANullableType_DoesNotBeatANumberWithoutOne()
        => AssertErrors(
            "func F(n: Int?) { }\nfunc F(n: Double) { }\nfunc Main() { F(5) }",
            "SILK2056 3:15: The call to 'F' is ambiguous between 2 overloads\n1:6: Candidate: F(n: Int?)\n2:6: Candidate: F(n: Double)");

    [Fact]
    public void AmbiguousCall_ListsOnlyTheOverloadsThatNoNullableTypeIsCloserThan()
        => AssertErrors(
            "func F(n: Int?) { }\nfunc F(n: Double) { }\nfunc F(x: Any) { }\nfunc Main() { F(5) }",
            "SILK2056 4:15: The call to 'F' is ambiguous between 2 overloads\n1:6: Candidate: F(n: Int?)\n2:6: Candidate: F(n: Double)");

    [Fact]
    public void Override_HasExactlyTheOverriddenValueType()
        => AssertErrors(
            "interface I { func F(): Int? }\ninterface J { func F(): Int }\nclass A : I { override func F(): Int = 1 }\nclass B : I, J\nfunc Main() { }",
            "SILK2126 3:34: 'F' returns 'Int', but 'I.F' returns 'Int?'; an override returns the same type or a reference type that is a subtype of it\n1:20: 'I.F' is declared here",
            "SILK2225 4:14: 'B' cannot inherit both 'I.F' and 'J.F' because no return type fits both\n1:20: 'I.F' is declared here\n2:20: 'J.F' is declared here\n4:14: To have both, implement them explicitly, as 'override func I.F()' and 'override func J.F()'");

    [Fact]
    public void InheritedMembersThatDifferByBoxing_AreLikeThoseWithoutNull()
        => AssertErrors(
            "interface I { func F(): Any? }\ninterface J { func F(): Int? }\ninterface K : I, J\nfunc G(k: K): Int? = k.F()\nclass C : I, J { override func F(): Int? = 1 }\nfunc Main() { }",
            "SILK2226 5:14: 'C' cannot implement 'I.F' because its type and the type of 'J.F' differ by boxing, which is not yet supported\n1:20: 'I.F' is declared here\n2:20: 'J.F' is declared here");
}

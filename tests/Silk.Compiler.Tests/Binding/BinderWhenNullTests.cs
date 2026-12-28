using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// <c>when</c> on a subject that may be null, which of its values the entries cover, and what the conditions of a <c>when</c> prove
/// (rules 5.10.5, 5.10.6 and 7.12.1).
/// </summary>
public sealed class BinderWhenNullTests
{
    private const string Declarations = """
        import System.DayOfWeek
        interface Shape { func Area(): Int }
        open class Animal(let Id: Int); class Dog(id: Int) : Animal(id) { func Bark() { } }
        class Square(let Side: Int) : Shape { override func Area(): Int = Side }
        func S(): String? = null; func N(): Int? = 1; func Get(): Any? = 1
        func F(c: Bool, b: Bool?, v: Any?, any: Any, s: String?, n: Int?, i: Int, animal: Animal, shape: Shape?, day: DayOfWeek?): Any? {
        """;

    private const string MissingElse = "'when' must have an 'else' branch when its value is used, unless its entries cover every value";

    /// <summary>
    /// Asserts the errors of <paramref name="statements"/>, which start line 7.
    /// </summary>
    private static void AssertErrorsIn(string statements, params string[] expected)
        => AssertErrors($"{Declarations}\n{statements}\nreturn 1 }}\nfunc Main() {{ }}", expected);

    private static string[] Diagnose(string statements)
    {
        var (_, diagnostics, text) = Analyze($"{Declarations}\n{statements}\nreturn 1 }}\nfunc Main() {{ }}");
        return [.. diagnostics.Select(diagnostic => $"{diagnostic.Descriptor.Id} {text.GetLineAndColumn(diagnostic.Span.Start).Column}: {diagnostic.Message}")];
    }

    /// <summary>
    /// Gets the types of the variables <c>x</c> that the bodies of <paramref name="when"/>, one of <c>{ let x = ... }</c> each, declare.
    /// </summary>
    private static string TypesIn(string when)
    {
        var (program, diagnostics, _) = Analyze($"{Declarations}\n{when}\nreturn 1 }}\nfunc Main() {{ }}");
        Assert.DoesNotContain(diagnostics, static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var statement = Assert.IsType<BoundExpressionStatement>(program.Functions.Single(static function => function.Symbol.Name == "F").Block.Statements[0]);
        var bound = Assert.IsType<BoundWhenExpression>(statement.Expression);
        return string.Join(", ", bound.Entries.Select(static entry => entry.Body).Append(bound.Else).OfType<BoundBlockExpression>()
            .Select(static body => Assert.IsType<BoundVariableDeclaration>(Assert.Single(body.Statements)).Variable.Type.Name));
    }

    [Theory]
    [InlineData("when s { null -> 1; \"a\", S() -> 2; else -> 3 }")]
    [InlineData("when S() { \"a\" -> 1; null, \"b\" -> 2 }")]
    [InlineData("when n { 1 -> 1; 5L, N() -> 2; null -> 3; in 1...5 -> 4 }")]
    [InlineData("when N() { null -> 1; in 1...5 -> 2; !in 0L...9L -> 3 }")]
    [InlineData("when N() { null, in 1...5 -> 1 }")]
    [InlineData("when i { N() -> 1 }")]
    [InlineData("when day { .Monday -> 1; null -> 2; .Friday -> 3 }")]
    [InlineData("when shape { Square(1) -> 1; null -> 2 }")]
    [InlineData("when v { is Int? -> 1; is Dog, !is String? -> 2 }")]
    [InlineData("when Get() { !is Int -> 1; in 1...5 -> 2 }")]
    public void ConditionOnAValueThatMayBeNull_Binds(string when) => Assert.Empty(Diagnose(when));

    [Theory]
    [InlineData("when n { in 1...5 -> 1; null -> 2 }",
        "SILK2045 7:10: A subject of type 'Int?' cannot be tested against a range of 'Int'\n7:6: 'Int?' may be null; handle 'null' in an earlier entry")]
    [InlineData("let x: Int16? = 1; when x { !in 0...70000, null -> 2 }",
        "SILK2045 7:29: A subject of type 'Int16?' cannot be tested against a range of 'Int'\n7:25: 'Int16?' may be null; handle 'null' in an earlier entry")]
    [InlineData("when n { in 1...5 -> n + 1; in 6...9 -> 2; null -> 3; else -> n + 2 }",
        "SILK2045 7:10: A subject of type 'Int?' cannot be tested against a range of 'Int'\n7:6: 'Int?' may be null; handle 'null' in an earlier entry")]
    [InlineData("when s { in 1...5 -> 1 }", "SILK2045 7:10: A subject of type 'String?' cannot be tested against a range of 'Int'")]
    [InlineData("when s { null -> 1; in 1...5 -> 1 }", "SILK2045 7:21: A subject of type 'String' cannot be tested against a range of 'Int'")]
    [InlineData("when s { 5 -> 1; null -> 2 }", "SILK2020 7:10: Operator '==' cannot be applied to operands of type 'String?' and 'Int'")]
    [InlineData("when n { is String? -> 1 }", "SILK2275 7:10: A value of type 'Int' can never be a 'String'")]
    [InlineData("when null { null -> 1 }", "SILK2355 7:6: 'null' has no type here; use it where a nullable type is expected")]
    [InlineData("when Wrong() { null -> 1; in 1...5 -> 2; is Int -> 3 }", "SILK2002 7:6: The function 'Wrong' does not exist")]
    public void ConditionThatDoesNotFit_IsOneError(string when, string error) => AssertErrorsIn(when, error);

    [Theory]
    [InlineData("when s { null -> 1; null -> 2 }", "SILK2046 21: 'null' is already covered by an earlier 'when' entry")]
    [InlineData("when N() { 1, null, null -> 2 }", "SILK2046 21: 'null' is already covered by an earlier 'when' entry")]
    [InlineData("when v { is Int? -> 1; null -> 2 }", "SILK2046 24: 'null' is already covered by an earlier 'when' entry")]
    [InlineData("when v { !is Int -> 1; null -> 2 }", "SILK2046 24: 'null' is already covered by an earlier 'when' entry")]
    [InlineData("when i { null -> 1 }", "SILK2362 10: This comparison is always 'false' because a value of type 'Int' is never null")]
    [InlineData("if s != null { when s { null -> 1 } }", "SILK2362 25: This comparison is always 'false' because a value of type 'String' is never null")]
    [InlineData("when b { true -> 1; true -> 2 }", "SILK2046 21: 'true' is already covered by an earlier 'when' entry")]
    [InlineData("when v { is Int -> 1; is Int? -> 2; is Int? -> 3 }", "SILK2046 37: 'is Int?' is already covered by an earlier 'when' entry")]
    [InlineData("when v { null -> 1; is Int -> 2; is Int? -> 3 }", "SILK2046 34: 'is Int?' is already covered by an earlier 'when' entry")]
    [InlineData("when n { null -> 1; is Int -> 2 }", "SILK2276 21: The result of this test is always 'true'")]
    public void ConditionThatIsAlwaysTheSame_IsAWarning(string when, string warning) => Assert.Equal([warning], Diagnose(when));

    [Theory]
    [InlineData("let r: Int = when b { true -> 1; false -> 2; null -> 3 }")]
    [InlineData("let r: Int = when b { null, false -> 2; true -> 3 }")]
    [InlineData("let r: Int = when b { !is Bool -> 1; true -> 2; false -> 3 }")]
    [InlineData("let r: Int; when b { null -> r = 1; false -> r = 2; true -> r = 3 }; Print(r)")]
    [InlineData("when b { null -> return 1; false -> return 2; true -> return 3 } }; func G(): Any? {")]
    [InlineData("let r: Int = when b { true -> 1; false -> 2 }", $"SILK2042 7:14: {MissingElse}")]
    [InlineData("let r: Int = when b { true -> 1; null -> 2 }", $"SILK2042 7:14: {MissingElse}")]
    [InlineData("let r: Int = when v { !is Bool -> 1; true -> 2; false -> 3 }", $"SILK2042 7:14: {MissingElse}")]
    [InlineData("let r: Int; when b { false -> r = 2; true -> r = 3 }; Print(r)", "SILK2030 7:61: Variable 'r' must be assigned before it is used")]
    public void BoolThatMayBeNull_IsCoveredByThreeValues(string statements, params string[] errors) => AssertErrorsIn(statements, errors);

    /// <summary>
    /// A condition with an error may be meant to be the value that is missing.
    /// </summary>
    [Theory]
    [InlineData("let r = when c { true -> 1; wrong -> 2 }", "SILK2001 7:29: The name 'wrong' does not exist in the current context")]
    [InlineData("let r = when b { true -> 1; wrong, null -> 2 }", "SILK2001 7:29: The name 'wrong' does not exist in the current context")]
    [InlineData("let r = when c { true -> 1; 0 -> 2 }", "SILK2020 7:29: Operator '==' cannot be applied to operands of type 'Bool' and 'Int'")]
    [InlineData("let r = when b { true, false -> 1; !is Wrong -> 2 }", "SILK2014 7:40: The type 'Wrong' could not be found")]
    [InlineData("let r = when b { wrong -> 1; null -> 2 }", $"SILK2042 7:9: {MissingElse}", "SILK2001 7:18: The name 'wrong' does not exist in the current context")]
    public void ValueThatAnErrorMayCover_IsNotReported(string statements, params string[] errors) => AssertErrorsIn(statements, errors);

    /// <summary>
    /// The assignments that differ between a subject that is null and one that is not count in each entry, in any order.
    /// </summary>
    [Theory]
    [InlineData("null -> 0; else -> r")]
    [InlineData("5 -> r; null -> 0; else -> r")]
    [InlineData("5, null -> r; else -> r", "SILK2030 7:75: Variable 'r' must be assigned before it is used")]
    public void Entries_KnowWhatIsAssigned(string entries, params string[] errors)
        => AssertErrorsIn($"let r: Int; when s?.CompareTo(Int.TryParse(\"1\", &r) ? s : s) {{ {entries} }}", errors);

    [Theory]
    [InlineData("when s { null -> { let x = s }; else -> { let x = s } }", "String?, String")]
    [InlineData("when s { \"a\" -> { let x = s }; null, \"b\" -> { let x = s }; \"c\" -> { let x = s } }", "String, String?, String")]
    [InlineData("when s { \"a\", \"b\" -> { let x = s }; S() -> { let x = s }; else -> { let x = s } }", "String, String?, String?")]
    [InlineData("when v { \"a\", is Int -> { let x = v }; 5, is Int? -> { let x = v }; else -> { let x = v } }", "Any, Any?, Any")]
    [InlineData("when (n) { 5L -> { let x = n }; else -> { let x = n } }", "Int, Int?")]
    [InlineData("when \"a\" { s -> { let x = s }; else -> { let x = s } }", "String, String?")]
    [InlineData("when S() { null -> { let x = s }; s -> { let x = s }; else -> { let x = s } }", "String?, String, String?")]
    [InlineData("when { s == \"a\", s == \"b\" -> { let x = s }; else -> { let x = s } }", "String, String?")]
    [InlineData("when v { is Int -> { let x = v }; !is String -> { let x = v }; else -> { let x = v } }", "Int, Any?, String")]
    [InlineData("when v { is Int? -> { let x = v }; else -> { let x = v } }", "Int?, Any")]
    [InlineData("when v { !is Int? -> { let x = v }; else -> { let x = v } }", "Any, Int?")]
    [InlineData("when v { is Square, is Shape -> { let x = v }; else -> { let x = v } }", "Shape, Any?")]
    [InlineData("when v { is Square, is Int -> { let x = v }; null, is String -> { let x = v }; else -> { let x = v } }", "Any, Any?, Any")]
    [InlineData("when (v) { !is Shape, !is Square -> { let x = v }; else -> { let x = v } }", "Any?, Square")]
    [InlineData("when { s == null -> { let x = s }; c -> { let x = s }; else -> { let x = s } }", "String?, String, String")]
    [InlineData("when { v is Square, v is Shape -> { let x = v }; v !is Int || c -> { let x = v }; else -> { let x = v } }", "Shape, Any?, Int")]
    [InlineData("when { v == null, v !is Int && c -> { let x = v }; else -> { let x = v } }", "Any?, Any")]
    [InlineData("when c { s == null -> { let x = s }; else -> { let x = s } }", "String?, String?")]
    [InlineData("when s ?? null { null -> { let x = s }; else -> { let x = s } }", "String?, String?")]
    [InlineData("when s?.Length { null -> { let x = s }; else -> { let x = s } }", "String?, String?")]
    public void Entry_ProvesAType(string when, string types) => Assert.Equal(types, TypesIn(when));

    /// <summary>
    /// What every path that goes on proves holds after the <c>when</c>, that where no entry matches included.
    /// </summary>
    [Theory]
    [InlineData("when s { null -> return 1 }; s.Length")]
    [InlineData("when { s == null -> return 1; c -> Print(s.Length) }; s.Length")]
    [InlineData("when v { is Dog -> { }; !is Animal -> return 1; else -> { } }; v.Id")]
    [InlineData("while c { when s { null, \"\" -> continue }; s.Length }")]
    [InlineData("when s { null -> { }; else -> { } }; s.Length", "SILK2351 7:40: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first")]
    [InlineData("when s { null -> return 1; \"a\" -> { } }; when s { \"b\" -> return 1 }; s.Length")]
    [InlineData("when s { \"a\" -> return 1 }; s.Length", "SILK2351 7:31: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first")]
    public void WhatEveryPathProves_HoldsAfterwards(string statements, params string[] errors) => AssertErrorsIn(statements, errors);

    /// <summary>
    /// The type of the value is then not known in the entry, in those after it, or after the <c>when</c>.
    /// </summary>
    [Theory]
    [InlineData("when v { is Wrong -> v.X(); else -> { } }", "SILK2014 7:13: The type 'Wrong' could not be found")]
    [InlineData("when v { !is Wrong -> { }; in 1...5 -> v.X(); null -> v.Y() }", "SILK2014 7:14: The type 'Wrong' could not be found")]
    [InlineData("when { v !is Wrong -> { }; v == 5 -> v.X() }", "SILK2014 7:14: The type 'Wrong' could not be found")]
    [InlineData("when { v !is Dog -> wrong(v); c -> { }; else -> { } }; v is Square", "SILK2002 7:21: The function 'wrong' does not exist")]
    [InlineData("when s { null -> wrong(); \"a\" -> { }; else -> { } }; var t = s; t = null; Print(s?.Length)", "SILK2002 7:18: The function 'wrong' does not exist")]
    [InlineData("if c { if v !is Dog { wrong() } } else if v !is Dog { return 1 }; v is Square", "SILK2002 7:23: The function 'wrong' does not exist")]
    public void Error_IsReportedOnce(string when, string error) => AssertErrorsIn(when, error);
}

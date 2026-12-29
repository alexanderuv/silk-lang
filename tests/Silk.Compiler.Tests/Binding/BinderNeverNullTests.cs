using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The operators for null and comparisons with <c>null</c> on a value that is never null.
/// </summary>
public sealed class BinderNeverNullTests
{
    private const string Declarations = """
        struct Tile(var Side: Int, let Tag: String?) { mutating func Grow() { Side += 1 }; func Area(): Int = Side }
        class Dog(var Name: String, var Tile: Tile, let Nick: String?) { func Bark() { }; init { self?.Name = "a"; Print(self!!.Name.Length) } }
        func F(c: Bool, s: String, maybe: String?, n: Int?, d: DayOfWeek, dog: Dog, tile: Tile, any: Any?, list: System.Collections.IList) {
        """;

    /// <summary>
    /// Asserts everything that is reported about <paramref name="statements"/>, which start line 4.
    /// </summary>
    private static BoundProgram AssertReports(string statements, params string[] expected)
    {
        var (program, diagnostics, text) = Analyze($"{Declarations}\n{statements} }}\nfunc Main() {{ }}");
        Assert.Equal(expected, diagnostics.Where(diagnostic => text.GetLineAndColumn(diagnostic.Span.Start).Line > 2).Select(diagnostic =>
        {
            var (line, column) = text.GetLineAndColumn(diagnostic.Span.Start);
            var severity = diagnostic.Severity == DiagnosticSeverity.Warning ? "warning " : "";
            return $"{severity}{diagnostic.Descriptor.Id} {line}:{column}: {diagnostic.Message}";
        }));
        return program;
    }

    private static string NotNeeded(int column, string @operator, string type)
        => $"warning SILK2361 4:{column}: '{@operator}' is not needed because a value of type '{type}' is never null";

    private static string AlwaysSame(int column, string result, string type)
        => $"warning SILK2362 4:{column}: This comparison is always '{result}' because a value of type '{type}' is never null";

    [Theory]
    [InlineData("let x = s?.Length", 10, "?.", "String", "Int?")]
    [InlineData("let x = dog?.Nick", 12, "?.", "Dog", "String?")]
    [InlineData("let x = tile?.Side", 13, "?.", "Tile", "Int?")]
    [InlineData("let x = tile?.Area()", 13, "?.", "Tile", "Int?")]
    [InlineData("let x = d?.ToString()", 10, "?.", "DayOfWeek", "String?")]
    [InlineData("let x = s?[0]", 10, "?[", "String", "Char?")]
    [InlineData("let x = s!!", 10, "!!", "String", "String")]
    [InlineData("let x = 5!!", 10, "!!", "Int", "Int")]
    [InlineData("let x = maybe!!!!", 16, "!!", "String", "String")]
    [InlineData("let x: UInt8 = 5!!", 17, "!!", "Int", "UInt8")]
    [InlineData("let x = s ?? \"b\"", 11, "??", "String", "String")]
    [InlineData("let x = s ?? maybe", 11, "??", "String", "String?")]
    [InlineData("let x = 5 ?? 6L", 11, "??", "Int", "Long")]
    [InlineData("let x = 5 ?? \"b\"", 11, "??", "Int", "String")]
    [InlineData("let x = n ?? \"b\" ?? maybe", 18, "??", "String", "String?")]
    [InlineData("let x: String = (c ? 1 : 2) ?? \"b\"", 29, "??", "Int", "String")]
    [InlineData("let x: UInt8 = 5 ?? 6", 18, "??", "Int", "UInt8")]
    [InlineData("let x = 5 as Int?? 0", 17, "??", "Int", "Int")]
    [InlineData("let x = (n ?? 1) ?? 2", 18, "??", "Int", "Int")]
    [InlineData("let x: Int = (c ? 1 : 2) ?? 3", 26, "??", "Int", "Int")]
    [InlineData("let x: Int = (try { 1 } catch { 2 }) ?? 3", 38, "??", "Int", "Int")]
    [InlineData("let x: Any? = (c ? 1 : 2L) ?? 3", 28, "??", "Any", "Any?")]
    [InlineData("let x = n!! ?? 1", 13, "??", "Int", "Int")]
    [InlineData("let x: DayOfWeek = d ?? .Monday", 22, "??", "DayOfWeek", "DayOfWeek")]
    [InlineData("let x = s ?? return", 11, "??", "String", "String")]
    public void Operator_IsAWarningAndKeepsItsType(string statement, int column, string @operator, string type, string result)
    {
        var function = AssertReports(statement, NotNeeded(column, @operator, type)).Functions.Single(static function => function.Symbol.Name == "F");
        Assert.Equal(result, Assert.IsType<BoundVariableDeclaration>(Assert.Single(function.Block.Statements)).Variable.Type.Name);
    }

    /// <summary>
    /// The right operand is only bound as if the left one were not null where it has an error then. An argument without a type of its own,
    /// which is tried for each overload, is none.
    /// </summary>
    [Theory]
    [InlineData("String.Equals(s, b!! ? \"x\" : \"y\", .Ordinal)")]
    [InlineData("String.Concat(b ?? 1) == s")]
    public void Operator_AfterARejectedTest_IsNoWarningBecauseOfAnArgumentWithoutAType(string right)
        => AssertReports(
            $"let b = any as Bool?; let r = b && {right}",
            "SILK2020 4:33: Operator '&&' cannot be applied to operands of type 'Bool?' and 'Bool'");

    /// <summary>
    /// An error that an argument has although its type is known, as in the condition of a conditional, is one of the right operand too. It
    /// is there whether or not the left one is null, so it is reported instead of that of the operator. The <c>!!</c> on the
    /// left one gets no warning then, since nothing says yet that it needs a test.
    /// </summary>
    [Fact]
    public void ErrorInAnArgumentWithAType_IsReportedInsteadOfThatOfTheOperator()
    {
        AssertReports("let r = maybe || String.IsNullOrEmpty(maybe!!.Length ? \"x\" : \"y\")", "SILK2029 4:39: A condition must be of type 'Bool', not 'Int'");
        AssertReports("let r = maybe && String.IsNullOrEmpty(maybe!!.Length ? \"x\" : \"y\")", "SILK2029 4:39: A condition must be of type 'Bool', not 'Int'");
        AssertReports("let r = maybe && (maybe!!.Length ? true : c)", "SILK2029 4:19: A condition must be of type 'Bool', not 'Int'");
    }

    /// <summary>
    /// Without the operator, a variable that gets a value that may be null later would have the wrong type.
    /// </summary>
    [Theory]
    [InlineData("var x = s?.Length; x = null", 10, "?.", false)]
    [InlineData("var x = s?[0]; x = maybe?[0]", 10, "?[", false)]
    [InlineData("var x = (s ?? maybe); if c { x = maybe }", 12, "??", false)]
    [InlineData("var x = c ? s?.Length : 3; x = null", 14, "?.", false)]
    [InlineData("var x = try { s?.Length } catch { 3 }; x = null", 16, "?.", false)]
    [InlineData("var x = if c { s?.Length } else { null }; x = null", 17, "?.", true)]
    [InlineData("var x = c ? s?.Length : maybe?.Length; x = null", 14, "?.", true)]
    [InlineData("var x = s?.Length; x = 3", 10, "?.", true)]
    [InlineData("var x: Int? = s?.Length; x = null", 16, "?.", true)]
    public void OperatorForALaterNull_IsNotCalledUnneeded(string statements, int column, string @operator, bool isUnneeded)
    {
        AssertReports(statements, isUnneeded ? NotNeeded(column, @operator, "String")
            : NotNeeded(column, @operator, "String").Replace("is not needed", "only makes the type nullable", StringComparison.Ordinal));
        AssertReports("var x = s ?? \"b\"; x = null", NotNeeded(11, "??", "String"), "SILK2353 4:23: 'null' cannot be converted to 'String'; only a nullable type can hold it");
    }

    [Theory]
    [InlineData("let x = s == null", 9, "false", "String")]
    [InlineData("let x = null != 5", 9, "true", "Int")]
    [InlineData("let x = dog === null", 9, "false", "Dog")]
    [InlineData("let x = null !== dog", 9, "true", "Dog")]
    [InlineData("let x = tile == null", 9, "false", "Tile")]
    [InlineData("let x = c && (d) != null", 14, "true", "DayOfWeek")]
    public void ComparisonWithNull_IsAWarning(string statement, int column, string result, string type)
        => AssertReports(statement, AlwaysSame(column, result, type));

    /// <summary>
    /// The type is the one after smart casts.
    /// </summary>
    [Fact]
    public void SmartCastValue_IsNeverNull()
    {
        AssertReports("if maybe != null { maybe?.Length; maybe ?? s; maybe!!; maybe == null; maybe?[0] }",
            NotNeeded(25, "?.", "String"), NotNeeded(41, "??", "String"), NotNeeded(52, "!!", "String"), AlwaysSame(56, "false", "String"), NotNeeded(76, "?[", "String"));
        AssertReports("if n == null { return }; n ?? 0", NotNeeded(28, "??", "Int"));
        AssertReports("if dog.Nick != null { dog.Nick?.Length }", NotNeeded(31, "?.", "String"));
        AssertReports("if any is Dog && any != null { any?.Bark() }", AlwaysSame(18, "true", "Dog"), NotNeeded(35, "?.", "Dog"));
        AssertReports("if any is Int? { any ?? 0 }; if any is Dog? { any?.Bark() }");
        AssertReports("if any is Dog && any.Nick != null { any!!.Nick.Length }", NotNeeded(40, "!!", "Dog"));
        AssertReports("if any is String { let a: Int = any?.Length ?? 0; let b: String = any ?? s; let c: String = any!! }",
            NotNeeded(36, "?.", "String"), NotNeeded(71, "??", "String"), NotNeeded(96, "!!", "String"));
    }

    /// <summary>
    /// A member that an object of the proved type has only for an interface is found through the declared type.
    /// </summary>
    [Fact]
    public void MemberOfTheDeclaredType_CanStillBeUsed()
        => AssertReports("if list is System.Array { list?.Clear(); list!!.Contains(1) }",
            NotNeeded(31, "?.", "Array"), NotNeeded(46, "!!", "Array"));

    /// <summary>
    /// A test of <c>x!!</c> is none of <c>x</c>.
    /// </summary>
    [Fact]
    public void TestOfNotNull_NarrowsNothing()
    {
        AssertReports("if any != null && any!! is Dog { any.Bark() }", NotNeeded(22, "!!", "Any"), "SILK2065 4:38: The type 'Any' has no member named 'Bark'");

        var (_, diagnostics, _) = Analyze("open class A { func F(): Int = (self!!) is B ? self.N : 0 }\nclass B(let N: Int) : A()\nfunc Main() { }");
        Assert.Equal(["'!!' is not needed because a value of type 'A' is never null", "The type 'A' has no member named 'N'"], diagnostics.Select(static diagnostic => diagnostic.Message));
    }

    /// <summary>
    /// A member of a struct is used as with '.', so that it can change where the struct can, and an error does not call the
    /// type nullable.
    /// </summary>
    [Fact]
    public void Struct_IsUsedInPlace()
    {
        AssertReports("var t = tile; t?.Side = 1; t?.Side += 1; t?.Grow(); t!!.Grow()",
            NotNeeded(16, "?.", "Tile"), NotNeeded(29, "?.", "Tile"), NotNeeded(43, "?.", "Tile"), NotNeeded(54, "!!", "Tile"));
        AssertReports("dog.Tile?.Side = 2", NotNeeded(9, "?.", "Tile"));
        AssertReports("if any is Tile { any?.Side = 3 }", NotNeeded(21, "?.", "Tile"), "SILK2087 4:23: Cannot change 'Side' because 'any' is a parameter; copy it into a 'var' first");
        AssertReports("tile?.Grow()", NotNeeded(5, "?.", "Tile"), "SILK2105 4:7: Cannot call 'mutating' method 'Tile.Grow' because 'tile' is a parameter; copy it into a 'var' first");
        AssertReports("var t = tile; t?.Side++", NotNeeded(16, "?.", "Tile"), "SILK2359 4:22: '++' cannot be applied to a safe call; write 't?.Side += 1'");
    }

    /// <summary>
    /// A value without a type of its own, or with an error, gets no warning, and neither does a comparison that is an error.
    /// </summary>
    [Theory]
    [InlineData("missing ?? 1; missing?.F(); missing!!; missing == null", "SILK2001 4:1: The name 'missing' does not exist in the current context",
        "SILK2001 4:15: The name 'missing' does not exist in the current context", "SILK2001 4:29: The name 'missing' does not exist in the current context",
        "SILK2001 4:40: The name 'missing' does not exist in the current context")]
    [InlineData("5 === null", "SILK2020 4:3: Operator '===' cannot be applied to operands of type 'Int' and 'Nothing?'")]
    [InlineData("s === null", "SILK2020 4:3: Operator '===' cannot be applied to operands of type 'String' and 'Nothing?'")]
    [InlineData("null == null", "SILK2355 4:1: 'null' has no type; write a value here instead")]
    [InlineData("dog.Bark() == null", "SILK2016 4:1: An expression of type 'Unit' does not produce a value")]
    [InlineData("dog.Bark() ?? 1", "SILK2016 4:1: An expression of type 'Unit' does not produce a value")]
    public void OtherOperand_HasOnlyItsError(string statement, params string[] errors) => AssertReports(statement, errors);

    /// <summary>
    /// The conversion that fails is to the type that the program names, without a '?'.
    /// </summary>
    [Fact]
    public void ErrorBesideAWarning_NamesTheTypeWithoutAQuestionMark()
    {
        AssertReports("let x: Int = s ?? 1", NotNeeded(16, "??", "String"), "SILK2009 4:14: Cannot convert type 'String' to 'Int'");
        AssertReports("let y: Int = s?.Length", NotNeeded(15, "?.", "String"), "SILK2009 4:14: Cannot convert type 'Int?' to 'Int'");
    }
}

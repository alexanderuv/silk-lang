using Silk.Compiler.Binding;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// What a name before a dot is bound to where it is that of a value and of a type or namespace (rule 6.26.3).
/// </summary>
public sealed class BinderSharedNameTests
{
    [Theory]
    [InlineData("Version.Parse(\"1.2\")", true)]
    [InlineData("Version.ToString()", false)]
    [InlineData("Version.Equals(Version)", false)]
    [InlineData("Version.Equals(Version, Version)", true)]
    public void Call_HasTheValueAsItsReceiver_UnlessTheMethodIsStatic(string call, bool isStatic)
    {
        var bound = Assert.IsType<BoundCallExpression>(BindLastInitializer($"let Version = Version(1, 2)\nlet result = {call}"));

        Assert.Equal(isStatic, Assert.IsAssignableFrom<MetadataMethod>(bound.Function).IsStatic);
        if (isStatic)
            Assert.Null(bound.Receiver);
        else
            Assert.Equal("Version", Assert.IsType<BoundVariableExpression>(bound.Receiver).Variable.Name);
    }

    [Fact]
    public void Field_BelongsToTheTypeIfItIsStatic()
    {
        var field = Assert.IsType<BoundFieldExpression>(BindLastInitializer("let Guid = Guid()\nlet result = Guid.Empty"));

        Assert.Null(field.Receiver);
        Assert.Equal("Empty", field.Field.Name);
    }

    /// <summary>
    /// The type of the variable is known by another name than that of the program.
    /// </summary>
    [Theory]
    [InlineData("let Int32 = 5", "Int32.MaxValue", "Int")]
    [InlineData("let Int64: Long = 5", "Int64.MaxValue", "Long")]
    public void OtherNameOfThePrimitiveType_IsThatTypeToo(string variable, string member, string type)
        => Assert.Equal(type, BindLastInitializer($"{variable}\nlet result = {member}").Type.Name);

    [Fact]
    public void NestedType_ComesBeforeATopLevelProperty()
    {
        var program = AssertNoDiagnostics("""
            let Part = 4
            class Outer {
                class Part { class Bolt }
                func F() { let bolt = Part.Bolt() }
            }
            func Main() { }
            """);

        Assert.Contains(program.Types, static type => type.Symbol.FullName == "Outer.Part.Bolt");
        AssertErrors(
            """
            let Part = "top"
            class Outer {
                class Part
                func F() { Part.Length }
            }
            func Main() { Part.Length }
            """,
            "SILK2065 4:21: The type 'Part' has no member named 'Length'");
    }

    [Fact]
    public void PropertyWhoseTypeIsInferred_CannotUseItsOwnNameInItsInitializer()
        => AssertErrors(
            "let Version = Version.Parse(\"1.2\")\nfunc Main() { }",
            "SILK2131 1:5: The type of 'Version' cannot be inferred because its initializer depends on it; add a type annotation\n1:15: 'Version' uses 'Version' here");

    [Theory]
    [InlineData("let System = 3; System.Console.WriteLine()", "SILK2250 2:24: The type 'Int' has no member named 'Console'; 'System' is a value here, not a namespace")]
    [InlineData("let System = 3; System.Missing", "SILK2065 2:24: The type 'Int' has no member named 'Missing'")]
    // An instance member of the type would not help.
    [InlineData("let Version = 3; Version.Major", "SILK2065 2:26: The type 'Int' has no member named 'Major'")]
    [InlineData("let Math = 3; Math.Missing", "SILK2065 2:20: The type 'Int' has no member named 'Missing'")]
    [InlineData("let Math = 3; Math.PI", "SILK2250 2:20: The type 'Int' has no member named 'PI'; 'Math' is a value here, not a type")]
    [InlineData("let Math = 3; Math.Max(1, 2)", "SILK2251 2:20: 'Int.Max' is static, and 'Math' is a value here, not a type")]
    [InlineData("let Math = 3; Math.MaxValue", "SILK2072 2:20: 'Int.MaxValue' is static; use it through the type 'Int'")]
    [InlineData("let Double = 3; Double.MaxValue", "SILK2251 2:24: 'Int.MaxValue' is static, and 'Double' is a value here, not a type")]
    [InlineData("let Environment = 3; Environment.SpecialFolder", "SILK2250 2:34: The type 'Int' has no member named 'SpecialFolder'; 'Environment' is a value here, not a type")]
    [InlineData("let Random = 3; Random.self", "SILK2250 2:24: The type 'Int' has no member named 'self'; 'Random' is a value here, not a type")]
    [InlineData("let Version = Version(1, 2); Version.self", "SILK2015 2:30: 'Type.self' is not yet supported by the compiler")]
    [InlineData("let Version = Version(1, 2); Version.Missing()", "SILK2065 2:38: The type 'Version' has no member named 'Missing'")]
    [InlineData("let Version = Version(1, 2); Version.Parse", "SILK2084 2:38: 'Version.Parse' is a method and must be called")]
    [InlineData("let Math = missing; Math.PI", "SILK2001 2:12: The name 'missing' does not exist in the current context")]
    public void Error_IsAboutTheValueUnlessTheTypeHasTheMember(string statements, string expected)
        => AssertErrors($"func Main() {{\n{statements}\n}}", expected);

    /// <summary>
    /// The type of the value is not the one that its name would mean, so the message gives the full name.
    /// </summary>
    [Theory]
    [InlineData("Guid.ReferenceEquals(1, 2)", "SILK2251 2:34: 'System.Guid.ReferenceEquals' is static, and 'Guid' is a value here, not a type")]
    [InlineData("Guid.Entry()", "SILK2250 2:34: The type 'System.Guid' has no member named 'Entry'; 'Guid' is a value here, not a type")]
    public void ValueWhoseTypeSharesItsSimpleNameWithTheHiddenOne_HasAFullTypeNameInTheError(string statement, string expected)
        => AssertErrors($"class Guid {{ class Entry }}\nfunc F(Guid: System.Guid) {{ {statement} }}\nfunc Main() {{ }}", expected);

    [Fact]
    public void ImportThatFailed_DoesNotMatterToAValueOfItsName()
        => AssertErrors(
            """
            import System.Missing as M
            func Main() {
                let M = "a"
                Print(M.Length)
                M.Other
            }
            """,
            "SILK2079 1:15: Cannot import 'System.Missing': 'System.Missing' does not exist",
            "SILK2065 5:7: The type 'String' has no member named 'Other'");

    /// <summary>
    /// There is no <c>self</c> in the arguments of a base constructor, but the type of the property is still there.
    /// </summary>
    [Fact]
    public void PropertyInBaseArguments_IsStillTheNameOfItsType()
        => AssertErrors(
            """
            open class Base(let Number: Int)
            class A : Base(Version.Parse("1.2").Major) { let Version: System.Version = Version(1, 2) }
            class B : Base(Version.Major) { let Version: System.Version = Version(1, 2) }
            func Main() { }
            """,
            "SILK2191 3:16: 'Version' cannot be used in the arguments of the base constructor, which run before the object exists");

    [Fact]
    public void ArgumentsOfSuperInit_UseTheParameterBeforeTheType()
        => AssertErrors(
            """
            open class Base(let Number: Int)
            class A : Base {
                let Version: System.Version = Version(1, 2)
                init(Random: Int) { super.init(Random.Shared.Next()) }
                init() { super.init(Version.Major) }
            }
            func Main() { }
            """,
            "SILK2250 4:43: The type 'Int' has no member named 'Shared'; 'Random' is a value here, not a type",
            "SILK2191 5:25: 'Version' cannot be used in the arguments of the base constructor, which run before the object exists");

    /// <summary>
    /// A property that an abstract class inherits from an interface is a value like any other.
    /// </summary>
    [Theory]
    [InlineData("DayOfWeek.Monday; DayOfWeek.ToString(); DayOfWeek == DayOfWeek.Friday")]
    [InlineData("DayOfWeek = DayOfWeek.Monday; self.DayOfWeek = DayOfWeek.Friday")]
    [InlineData("Random.ToString(); System.Random.Shared; let r: Random = Random()")]
    [InlineData("DayOfWeek.Missing", "SILK2065 3:11: The type 'DayOfWeek' has no member named 'Missing'")]
    [InlineData("Random.Shared", "SILK2250 3:8: The type 'Int' has no member named 'Shared'; 'Random' is a value here, not a type")]
    public void PropertyOfAnInterface_IsAValueWithTheNameOfAType(string statements, params string[] errors)
        => AssertErrors($"interface I {{ var DayOfWeek: System.DayOfWeek; let Random: Int }}\nabstract class C : I {{ func F() {{\n{statements} }} }}\nfunc Main() {{ }}", errors);

    /// <summary>
    /// The name can mean two properties, so whether it is also that of a type does not depend on which is listed first.
    /// </summary>
    [Theory]
    [InlineData("I, J", "I", "J", 3, 4)]
    [InlineData("J, I", "J", "I", 4, 3)]
    public void AmbiguousPropertyWithTheNameOfItsType_IsAnErrorInAnyOrder(string interfaces, string first, string second, int firstLine, int secondLine)
        => AssertErrors(
            $"interface N\nopen class A {{ class Kind }}\ninterface I {{ let A: A }}\ninterface J {{ let A: N }}\nabstract class C : {interfaces} {{ func F() {{\nA.Kind() }} }}\nfunc Main() {{ }}",
            $"SILK2227 6:1: 'A' is ambiguous between '{first}.A' and '{second}.A'; convert the value to one of these interfaces first\n{firstLine}:19: '{first}.A' is declared here\n{secondLine}:19: '{second}.A' is declared here");
}

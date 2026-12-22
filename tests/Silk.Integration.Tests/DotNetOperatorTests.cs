using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Operators on .NET values. One that the types define is not yet supported (chapter 9), and any
/// other is not defined (rule 5.4.1).
/// </summary>
public sealed class DotNetOperatorTests
{
    private const string NotYetSupported = "An operator of a .NET type is not yet supported by the compiler";

    private static void AssertError(string declarations, string statement, string expected)
        => AssertDiagnostics(WithLibrary, $"func Main() {{\n{declarations}\n{statement}\n}}", expected);

    [Theory]
    [InlineData("TimeSpan.Zero + TimeSpan.Zero", 15)]
    [InlineData("TimeSpan.Zero / 2", 15)] // The literal is a Double.
    [InlineData("DateTime.MinValue - TimeSpan.Zero", 19)]
    [InlineData("TimeSpan.Zero >= TimeSpan.Zero", 15)]
    [InlineData("Decimal(5) % Decimal(2)", 12)]
    [InlineData("-TimeSpan.Zero", 1)]
    [InlineData("+Decimal(1)", 1)]
    [InlineData("Sum() + SubSum()", 7)]
    [InlineData("SubSum() + SubSum()", 10)]
    [InlineData("2 * SubSum()", 3)]
    [InlineData("-SubSum()", 1)]
    [InlineData("Weight(1) < Weight(2)", 11)] // Ordered by IComparable<T> (rule 9.7)
    [InlineData("Weight(1) >= Load(2)", 11)]
    [InlineData("Load(1) > Weight(2)", 9)]
    [InlineData("Mass() + Mass()", 8)]
    [InlineData("Mass() <= Mass()", 8)]
    [InlineData("Joint.Make() + Joint()", 14)]
    // What the type parameter of a generic base class stands for is not known until generic types are supported.
    [InlineData("Mass() * 2", 8)]
    [InlineData("Mass() * \"a\"", 8)]
    public void OperatorThatADotNetTypeDefines_IsNotYetSupported(string expression, int column)
        => AssertError("", expression, $"SILK2015 3:{column}: {NotYetSupported}");

    [Theory]
    [InlineData("var x = TimeSpan.Zero", "x += x")]
    [InlineData("var x = Decimal(1)", "x++")]
    [InlineData("var x = Decimal(1)", "x--")]
    [InlineData("var x = Odometer()", "x += 1")]
    [InlineData("var x = Odometer()", "x++")]
    public void AssigningOperatorThatADotNetTypeDefines_IsNotYetSupported(string declaration, string statement)
        => AssertError(declaration, statement, $"SILK2015 3:{statement.IndexOfAny(['+', '-']) + 1}: {NotYetSupported}");

    [Theory]
    [InlineData("System.Text.StringBuilder() + \"x\"", 29, "+", "StringBuilder", "String")]
    [InlineData("DateTime.MinValue + \"\"", 19, "+", "DateTime", "String")]
    [InlineData("DayOfWeek.Monday + \"b\"", 18, "+", "DayOfWeek", "String")]
    [InlineData("DayOfWeek.Monday + 1", 18, "+", "DayOfWeek", "Int")]
    [InlineData("DayOfWeek.Monday < DayOfWeek.Friday", 18, "<", "DayOfWeek", "DayOfWeek")]
    [InlineData("Decimal(5) + 1", 12, "+", "Decimal", "Int")] // Conversion operators are not applied (rule 3.8.2).
    [InlineData("TimeSpan.Zero * TimeSpan.Zero", 15, "*", "TimeSpan", "TimeSpan")]
    [InlineData("TimeSpan.Zero < 1", 15, "<", "TimeSpan", "Int")]
    [InlineData("\"a\" - TimeSpan.Zero", 5, "-", "String", "TimeSpan")]
    [InlineData("Object() + 1", 10, "+", "Any", "Int")]
    [InlineData("1 + Object()", 3, "+", "Int", "Any")]
    [InlineData("Object() < Object()", 10, "<", "Any", "Any")]
    [InlineData("\"a\".Split(\" \") + \"a\".Split(\" \")", 16, "+", "Array<String>", "Array<String>")]
    [InlineData("Sum() + 1", 7, "+", "Sum", "Int")]
    [InlineData("Sum() * 2", 7, "*", "Sum", "Int")]
    [InlineData("Weight(1) + Weight(2)", 11, "+", "Weight", "Weight")]
    [InlineData("Weight(1) < 1", 11, "<", "Weight", "Int")]
    [InlineData("1 < Weight(1)", 3, "<", "Int", "Weight")]
    [InlineData("Mass() + 1", 8, "+", "Mass", "Int")]
    [InlineData("Mass() < Weight(1)", 8, "<", "Mass", "Weight")]
    [InlineData("Odometer() + 1", 12, "+", "Odometer", "Int")] // It has only '+='.
    [InlineData("Joint() + Joint()", 9, "+", "Joint", "Joint")]
    [InlineData("Joint() - Joint()", 9, "-", "Joint", "Joint")]
    [InlineData("NInt(1) + Weight(1)", 9, "+", "NInt", "Weight")]
    public void OperatorThatNoTypeDefines_CannotBeApplied(string expression, int column, string op, string left, string right)
        => AssertError("", expression, $"SILK2020 3:{column}: Operator '{op}' cannot be applied to operands of type '{left}' and '{right}'");

    [Theory]
    [InlineData("var x: Any = 1", "x += 1", "Any", "Int")]
    [InlineData("var x = DayOfWeek.Monday", "x += 1", "DayOfWeek", "Int")]
    [InlineData("var x = Odometer()", "x += \"a\"", "Odometer", "String")]
    [InlineData("var x = Arrays.Objects()", "x[0] += 5", "Any", "Int")]
    public void CompoundAssignmentThatNoTypeDefines_CannotBeApplied(string declaration, string statement, string left, string right)
        => AssertError(declaration, statement, $"SILK2020 3:{statement.IndexOf('+') + 1}: Operator '+=' cannot be applied to operands of type '{left}' and '{right}'");

    [Theory]
    [InlineData("let x: Any = 1", "!x", "!", "Any")]
    [InlineData("let x: Any = 1", "-x", "-", "Any")]
    [InlineData("var x: Any = 1", "x++", "++", "Any")]
    [InlineData("let x = DayOfWeek.Monday", "-x", "-", "DayOfWeek")]
    [InlineData("var x = DayOfWeek.Monday", "--x", "--", "DayOfWeek")]
    [InlineData("let x = TimeSpan.Zero", "!x", "!", "TimeSpan")]
    [InlineData("let x = \"a\".Split(\" \")", "-x", "-", "Array<String>")]
    [InlineData("let x = Odometer()", "+x", "+", "Odometer")]
    public void UnaryOperatorThatTheTypeDoesNotDefine_CannotBeApplied(string declaration, string statement, string op, string type)
        => AssertError(declaration, statement, $"SILK2021 3:{statement.IndexOf(op, StringComparison.Ordinal) + 1}: Operator '{op}' cannot be applied to an operand of type '{type}'");
}

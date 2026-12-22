using System.Reflection.Metadata;
using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Text;
using Silk.Testing;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The operator table, one operand type at a time: which operators exist, the
/// operand type they promote to, the result type, and the IL shape the emitter reads.
/// </summary>
/// <remarks>
/// An IL shape is written in emit order: <c>push</c> and the constant (if any),
/// <c>call</c> and the method, <c>compare</c> and the type whose default comparer is
/// called, the instruction, <c>wrap</c> and the conversion back to a narrow type,
/// <c>not</c> when the Bool result is negated, and <c>branch</c> with the branch taken
/// when the result is true / false (<c>none</c> for a missing one).
/// An empty shape (nothing to emit, or the emitter handles the operator structurally)
/// is <c>""</c>, and an undefined operator is <c>-</c>.
/// </remarks>
public sealed class OperatorTableTests
{
    private static readonly BinaryOperatorKind[] Arithmetic =
    [
        BinaryOperatorKind.Add, BinaryOperatorKind.Subtract, BinaryOperatorKind.Multiply,
        BinaryOperatorKind.Divide, BinaryOperatorKind.Modulo,
    ];

    private static readonly BinaryOperatorKind[] Comparisons =
    [
        BinaryOperatorKind.LessThan, BinaryOperatorKind.GreaterThan,
        BinaryOperatorKind.LessThanOrEqual, BinaryOperatorKind.GreaterThanOrEqual,
        BinaryOperatorKind.Equals, BinaryOperatorKind.NotEquals,
    ];

    private static readonly SyntaxNode Syntax =
        new Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From("x"))).Parse();

    // One shape per operator in Comparisons: < > <= >= == !=.
    private const string Signed =
        "clt branch blt/bge|" +
        "cgt branch bgt/ble|" +
        "cgt not branch ble/bgt|" +
        "clt not branch bge/blt|" +
        "ceq branch beq/bne.un|" +
        "ceq not branch bne.un/beq";

    private const string Unsigned =
        "clt.un branch blt.un/bge.un|" +
        "cgt.un branch bgt.un/ble.un|" +
        "cgt.un not branch ble.un/bgt.un|" +
        "clt.un not branch bge.un/blt.un|" +
        "ceq branch beq/bne.un|" +
        "ceq not branch bne.un/beq";

    private const string Floating = "clt|cgt|cgt.un not|clt.un not|ceq|ceq not";

    private const string BoolComparisons =
        "-|-|-|-|" +
        "ceq branch beq/bne.un|" +
        "ceq not branch bne.un/beq";

    private const string StringComparisons =
        "-|-|-|-|" +
        "call String.op_Equality(String, String): Bool|" +
        "call String.op_Inequality(String, String): Bool";

    [Theory]
    [InlineData("Int8", "Int", "add|sub|mul|div|rem", Signed)]
    [InlineData("Int16", "Int", "add|sub|mul|div|rem", Signed)]
    [InlineData("Int", "Int", "add|sub|mul|div|rem", Signed)]
    [InlineData("Long", "Long", "add|sub|mul|div|rem", Signed)]
    [InlineData("UInt8", "Int", "add|sub|mul|div|rem", Signed)]
    [InlineData("UInt16", "Int", "add|sub|mul|div|rem", Signed)]
    [InlineData("UInt32", "UInt32", "add|sub|mul|div.un|rem.un", Unsigned)]
    [InlineData("UInt64", "UInt64", "add|sub|mul|div.un|rem.un", Unsigned)]
    [InlineData("Float", "Float", "add|sub|mul|div|rem", Floating)]
    [InlineData("Double", "Double", "add|sub|mul|div|rem", Floating)]
    [InlineData("Char", "Char", null, Signed)]
    [InlineData("Bool", "Bool", null, BoolComparisons)]
    [InlineData("String", "String", "|-|-|-|-", StringComparisons)]
    public void BinaryOperators_OverTwoOperandsOfOneType(string typeName, string operandTypeName, string? arithmetic, string comparisons)
    {
        var type = TypeNamed(typeName);
        var operandType = TypeNamed(operandTypeName);

        var arithmeticShapes = (arithmetic ?? "-|-|-|-|-").Split('|');
        for (var i = 0; i < Arithmetic.Length; i++)
            AssertBinary(Arithmetic[i], type, operandType, arithmeticShapes[i], resultType: operandType);

        var comparisonShapes = comparisons.Split('|');
        for (var i = 0; i < Comparisons.Length; i++)
            AssertBinary(Comparisons[i], type, operandType, comparisonShapes[i], resultType: TypeSymbol.Bool);
    }

    [Theory]
    [InlineData("Int8", "Int", "", "neg")]
    [InlineData("Int16", "Int", "", "neg")]
    [InlineData("Int", "Int", "", "neg")]
    [InlineData("Long", "Long", "", "neg")]
    [InlineData("UInt8", "Int", "", "neg")]
    [InlineData("UInt16", "Int", "", "neg")]
    [InlineData("UInt32", "UInt32", "", "-")]
    [InlineData("UInt64", "UInt64", "", "-")]
    [InlineData("Float", "Float", "", "neg")]
    [InlineData("Double", "Double", "", "neg")]
    public void UnaryArithmetic_PromotesNarrowIntegers(string typeName, string operandTypeName, string plus, string minus)
    {
        var type = TypeNamed(typeName);
        var operandType = TypeNamed(operandTypeName);

        AssertUnary(UnaryOperatorKind.Plus, type, operandType, plus);
        AssertUnary(UnaryOperatorKind.Minus, type, operandType, minus);
    }

    [Fact]
    public void LogicalNot_NegatesABool()
    {
        AssertUnary(UnaryOperatorKind.Not, TypeSymbol.Bool, TypeSymbol.Bool, "not");
        Assert.Null(OperatorTable.LookupUnary(UnaryOperatorKind.Not, TypeSymbol.Int));
    }

    [Theory]
    [InlineData("Int8", "push Int8 1 add wrap conv.i1", "push Int8 1 sub wrap conv.i1")]
    [InlineData("UInt8", "push UInt8 1 add wrap conv.u1", "push UInt8 1 sub wrap conv.u1")]
    [InlineData("Int16", "push Int16 1 add wrap conv.i2", "push Int16 1 sub wrap conv.i2")]
    [InlineData("UInt16", "push UInt16 1 add wrap conv.u2", "push UInt16 1 sub wrap conv.u2")]
    [InlineData("Int", "push Int 1 add", "push Int 1 sub")]
    [InlineData("Long", "push Long 1 add", "push Long 1 sub")]
    [InlineData("UInt32", "push UInt32 1 add", "push UInt32 1 sub")]
    [InlineData("UInt64", "push UInt64 1 add", "push UInt64 1 sub")]
    [InlineData("Float", "push Float 1 add", "push Float 1 sub")]
    [InlineData("Double", "push Double 1 add", "push Double 1 sub")]
    public void Increments_KeepTheVariableTypeAndWrapNarrowIntegers(string typeName, string increment, string decrement)
    {
        var type = TypeNamed(typeName);

        foreach (var kind in new[] { UnaryOperatorKind.PrefixIncrement, UnaryOperatorKind.PostfixIncrement })
            AssertUnary(kind, type, type, increment);
        foreach (var kind in new[] { UnaryOperatorKind.PrefixDecrement, UnaryOperatorKind.PostfixDecrement })
            AssertUnary(kind, type, type, decrement);
    }

    [Theory]
    [InlineData(BinaryOperatorKind.And, BoundBinaryOperatorKind.LogicalAnd)]
    [InlineData(BinaryOperatorKind.Or, BoundBinaryOperatorKind.LogicalOr)]
    public void LogicalOperators_HaveNoInstructionOfTheirOwn(Enum syntaxKind, Enum expected)
    {
        var kind = (BinaryOperatorKind)syntaxKind;
        var op = Assert.IsType<BoundBinaryOperator>(OperatorTable.LookupBinary(kind, TypeSymbol.Bool, TypeSymbol.Bool));

        Assert.Equal(expected, op.Kind);
        Assert.Equal("", Describe(op.IL));
        Assert.Null(OperatorTable.LookupBinary(kind, TypeSymbol.Int, TypeSymbol.Int));
    }

    [Theory]
    [InlineData("Int8")]
    [InlineData("UInt64")]
    [InlineData("Char")]
    [InlineData("Bool")]
    [InlineData("String")]
    [InlineData("Any")]
    public void StringPlusAnyValue_IsConcatenationAndKeepsTheRightOperand(string rightTypeName)
    {
        var right = TypeNamed(rightTypeName);

        var op = Assert.IsType<BoundBinaryOperator>(OperatorTable.LookupBinary(BinaryOperatorKind.Add, TypeSymbol.String, right));

        Assert.Equal(BoundBinaryOperatorKind.StringConcatenation, op.Kind);
        Assert.Same(right, op.RightType);
        Assert.Same(TypeSymbol.String, op.ResultType);
    }

    [Fact]
    public void StringPlusNoValue_HasNoOperator()
    {
        Assert.Null(OperatorTable.LookupBinary(BinaryOperatorKind.Add, TypeSymbol.String, TypeSymbol.Unit));
        Assert.Null(OperatorTable.LookupBinary(BinaryOperatorKind.Add, TypeSymbol.String, TypeSymbol.Nothing));
    }

    [Theory]
    [InlineData("Int8", "Int16", "Int")]
    [InlineData("UInt8", "UInt16", "Int")]
    [InlineData("Int8", "Long", "Long")]
    [InlineData("Int", "Long", "Long")]
    [InlineData("UInt32", "UInt64", "UInt64")]
    [InlineData("Int", "Double", "Double")]
    public void MixedOperands_ConvertToOneOperandType(string leftName, string rightName, string operandTypeName)
    {
        var operandType = TypeNamed(operandTypeName);

        foreach (var (left, right) in new[] { (leftName, rightName), (rightName, leftName) })
        {
            var op = Assert.IsType<BoundBinaryOperator>(OperatorTable.LookupBinary(BinaryOperatorKind.Add, TypeNamed(left), TypeNamed(right)));
            Assert.Same(operandType, op.LeftType);
            Assert.Same(operandType, op.RightType);
        }
    }

    [Theory]
    [InlineData("Int")]
    [InlineData("Long")]
    public void CharNextToAnInteger_IsComparedAsThatIntegerButHasNoOtherOperator(string integerName)
    {
        var integer = TypeNamed(integerName);

        foreach (var (left, right) in (ReadOnlySpan<(TypeSymbol, TypeSymbol)>)[(TypeSymbol.Char, integer), (integer, TypeSymbol.Char)])
        {
            foreach (var kind in Enum.GetValues<BinaryOperatorKind>())
            {
                var op = OperatorTable.LookupBinary(kind, left, right);
                if (Comparisons.Contains(kind))
                    Assert.Equal((integer, integer, TypeSymbol.Bool), (op?.LeftType, op?.RightType, op?.ResultType));
                else
                    Assert.Null(op);
            }
        }
    }

    [Theory]
    [InlineData("Int8")]
    [InlineData("Int16")]
    [InlineData("UInt8")]
    [InlineData("UInt16")]
    [InlineData("UInt32")]
    [InlineData("UInt64")]
    [InlineData("Float")]
    [InlineData("Double")]
    [InlineData("String")]
    [InlineData("Nothing")]
    public void CharNextToATypeItDoesNotConvertTo_HasNoComparison(string otherName)
    {
        var other = TypeSymbol.BuiltInTypes.Append(TypeSymbol.Nothing).First(type => type.Name == otherName);

        foreach (var kind in Comparisons)
        {
            Assert.Null(OperatorTable.LookupBinary(kind, TypeSymbol.Char, other));
            Assert.Null(OperatorTable.LookupBinary(kind, other, TypeSymbol.Char));
        }
    }

    [Theory]
    [InlineData("UInt8", "Int8")]
    [InlineData("Int", "UInt32")]
    [InlineData("Long", "UInt64")]
    [InlineData("Long", "Float")]
    public void SignedUnsignedOrInexactMixes_AreNotDefined(string leftName, string rightName)
    {
        Assert.Null(OperatorTable.LookupBinary(BinaryOperatorKind.Add, TypeNamed(leftName), TypeNamed(rightName)));
        Assert.Null(OperatorTable.LookupBinary(BinaryOperatorKind.Add, TypeNamed(rightName), TypeNamed(leftName)));
    }

    [Theory]
    [InlineData("UInt8", 1000, "Int", "Int", "Int")]
    [InlineData("Int8", 1000, "Int", "Int", "Int")]
    [InlineData("UInt32", 5, "UInt32", "UInt32", "UInt32")]
    [InlineData("Double", 5, "Double", "Double", "Double")]
    [InlineData("Long", 5, "Long", "Long", "Long")]
    public void ApplyBinary_AdaptsOrPromotesAnIntegerLiteralOperand(string variableTypeName, int literal, string leftTypeName, string rightTypeName, string resultTypeName)
    {
        var variable = Variable(TypeNamed(variableTypeName));
        var constant = new BoundLiteralExpression(Syntax, ConstantValue.Create(literal), adaptsToTargetType: true);

        var (binary, why) = OperatorTable.ApplyBinary(Syntax, BinaryOperatorKind.Multiply, variable, constant);

        Assert.Null(why);
        Assert.NotNull(binary);
        Assert.Equal(
            (leftTypeName, rightTypeName, resultTypeName),
            (binary.Left.Type.Name, binary.Right.Type.Name, binary.Type.Name));

        // The literal is retyped or kept as is, never converted.
        Assert.IsType<BoundLiteralExpression>(binary.Right);
    }

    [Fact]
    public void ApplyBinary_PromotesNarrowOperandsWithAConversion()
    {
        var (binary, _) = OperatorTable.ApplyBinary(Syntax, BinaryOperatorKind.Add, Variable(TypeSymbol.Int8), Variable(TypeSymbol.Int16));

        Assert.NotNull(binary);
        Assert.Same(TypeSymbol.Int, Assert.IsType<BoundConversionExpression>(binary.Left).Type);
        Assert.Same(TypeSymbol.Int, Assert.IsType<BoundConversionExpression>(binary.Right).Type);
    }

    [Theory]
    [InlineData("UInt8", "Int8", BinaryOperatorKind.Add, "signed and unsigned integers do not mix")]
    [InlineData("Long", "Float", BinaryOperatorKind.Add, "neither converts to the other without losing data")]
    [InlineData("Int", "UInt32", BinaryOperatorKind.LessThan, "signed and unsigned integers do not mix")]
    [InlineData("Int", "Bool", BinaryOperatorKind.Add, null)]
    [InlineData("Int", "Long", BinaryOperatorKind.And, null)]
    [InlineData("String", "String", BinaryOperatorKind.ReferenceEquals, null)]
    public void ApplyBinary_ExplainsOnlyAMixOfTypesTheOperatorIsDefinedFor(string leftName, string rightName, Enum kind, string? why)
    {
        var application = OperatorTable.ApplyBinary(Syntax, (BinaryOperatorKind)kind, Variable(TypeNamed(leftName)), Variable(TypeNamed(rightName)));

        Assert.Null(application.Expression);
        Assert.Equal(why, application.WhyNoCommonType);
    }

    [Theory]
    [InlineData("Any", "Any", BinaryOperatorKind.Equals, "Any", "compare Any")]
    [InlineData("Any", "UInt8", BinaryOperatorKind.NotEquals, "Any", "compare Any not")]
    [InlineData("String", "Any", BinaryOperatorKind.Equals, "Any", "compare Any")]
    [InlineData("Guid", "Guid", BinaryOperatorKind.Equals, "Guid", "compare Guid")]
    [InlineData("Int", "IComparable", BinaryOperatorKind.Equals, "IComparable", "compare IComparable")]
    [InlineData("DayOfWeek", "DayOfWeek", BinaryOperatorKind.Equals, "DayOfWeek", "ceq branch beq/bne.un")]
    [InlineData("DayOfWeek", "DayOfWeek", BinaryOperatorKind.NotEquals, "DayOfWeek", "ceq not branch bne.un/beq")]
    [InlineData("DayOfWeek", "Enum", BinaryOperatorKind.Equals, "Enum", "compare Enum")]
    public void ApplyEquality_ConvertsBothOperandsToTheWiderType(string left, string right, Enum kind, string operandType, string shape)
    {
        var binary = ApplyEquality((BinaryOperatorKind)kind, left, right);

        Assert.NotNull(binary);
        Assert.Equal((operandType, operandType, "Bool"), (binary.Left.Type.Name, binary.Right.Type.Name, binary.Type.Name));
        Assert.Equal(shape, Describe(binary.Operator.IL));
    }

    [Theory]
    [InlineData("Version", "Version", BinaryOperatorKind.ReferenceEquals, "ceq branch beq/bne.un")]
    [InlineData("Version", "ICloneable", BinaryOperatorKind.ReferenceNotEquals, "ceq not branch bne.un/beq")]
    [InlineData("Random", "ICloneable", BinaryOperatorKind.ReferenceEquals, "ceq branch beq/bne.un")] // A class derived from Random may implement it
    [InlineData("ICloneable", "IComparable", BinaryOperatorKind.ReferenceEquals, "ceq branch beq/bne.un")]
    [InlineData("ValueType", "IComparable", BinaryOperatorKind.ReferenceEquals, "ceq branch beq/bne.un")]
    public void ApplyEquality_ComparesReferencesAsTheyAre(string left, string right, Enum kind, string shape)
    {
        var binary = ApplyEquality((BinaryOperatorKind)kind, left, right);

        Assert.NotNull(binary);
        Assert.Equal((left, right, "Bool"), (binary.Left.Type.Name, binary.Right.Type.Name, binary.Type.Name));
        Assert.Equal(shape, Describe(binary.Operator.IL));
    }

    [Theory]
    [InlineData("Guid", "Int", BinaryOperatorKind.Equals)]
    [InlineData("ICloneable", "IComparable", BinaryOperatorKind.Equals)]
    [InlineData("Any", "Any", BinaryOperatorKind.LessThan)]
    [InlineData("Any", "Any", BinaryOperatorKind.ReferenceEquals)]
    [InlineData("String", "ICloneable", BinaryOperatorKind.ReferenceEquals)]
    [InlineData("Guid", "IComparable", BinaryOperatorKind.ReferenceEquals)]
    [InlineData("Version", "Random", BinaryOperatorKind.ReferenceEquals)]
    [InlineData("Version", "IFormatProvider", BinaryOperatorKind.ReferenceEquals)] // Version is sealed
    public void ApplyEquality_OfOtherOperands_IsNotDefined(string left, string right, Enum kind)
        => Assert.Null(ApplyEquality((BinaryOperatorKind)kind, left, right));

    /// <summary>Applies an operator to operands of two types, each a built-in one or one of the namespace <c>System</c>.</summary>
    private static BoundBinaryExpression? ApplyEquality(BinaryOperatorKind kind, string left, string right)
    {
        var core = TestReferences.Core;
        return OperatorTable.ApplyEquality(Syntax, kind, Variable(Find(left)), Variable(Find(right)), core);

        TypeSymbol Find(string name)
            => (TypeSymbol?)TypeSymbol.BuiltInTypes.SingleOrDefault(type => type.Name == name)
                ?? core.References.FindType("System", name)
                ?? throw new ArgumentException($"There is no type '{name}'.", nameof(name));
    }

    [Fact]
    public void ApplyUnary_PromotesANarrowOperand()
    {
        var unary = OperatorTable.ApplyUnary(Syntax, UnaryOperatorKind.Minus, Variable(TypeSymbol.UInt8));

        Assert.NotNull(unary);
        Assert.Same(TypeSymbol.Int, unary.Type);
        Assert.Same(TypeSymbol.Int, Assert.IsType<BoundConversionExpression>(unary.Operand).Type);
    }

    [Theory]
    [InlineData(UnaryOperatorKind.PrefixIncrement)]
    [InlineData(UnaryOperatorKind.PostfixIncrement)]
    [InlineData(UnaryOperatorKind.PrefixDecrement)]
    [InlineData(UnaryOperatorKind.PostfixDecrement)]
    public void ApplyUnary_RejectsIncrements(Enum kind)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => OperatorTable.ApplyUnary(Syntax, (UnaryOperatorKind)kind, Variable(TypeSymbol.Int)));
    }

    private static BoundVariableExpression Variable(TypeSymbol type) => new(Syntax, new VariableSymbol("x", type));

    private static void AssertBinary(BinaryOperatorKind kind, TypeSymbol type, TypeSymbol operandType, string shape, TypeSymbol resultType)
    {
        var op = OperatorTable.LookupBinary(kind, type, type);
        if (shape == "-")
        {
            Assert.True(op is null, $"'{kind}' should not be defined for '{type.Name}'.");
            return;
        }

        Assert.True(op is not null, $"'{kind}' should be defined for '{type.Name}'.");
        Assert.Equal(
            (kind, operandType, operandType, resultType, shape),
            (op.SyntaxKind, op.LeftType, op.RightType, op.ResultType, Describe(op.IL)));
    }

    private static void AssertUnary(UnaryOperatorKind kind, TypeSymbol type, TypeSymbol operandType, string shape)
    {
        var op = OperatorTable.LookupUnary(kind, type);
        if (shape == "-")
        {
            Assert.True(op is null, $"'{kind}' should not be defined for '{type.Name}'.");
            return;
        }

        Assert.True(op is not null, $"'{kind}' should be defined for '{type.Name}'.");
        Assert.Equal(
            (kind, operandType, operandType, shape),
            (op.SyntaxKind, op.OperandType, op.ResultType, Describe(op.IL)));
    }

    private static TypeSymbol TypeNamed(string name) => TypeSymbol.BuiltInTypes.Single(t => t.Name == name);

    private static string Describe(OperatorIL il)
    {
        List<string> parts = [];
        if (il.Constant is { } constant)
            parts.Add($"push {constant.Type} {constant}");
        if (il.Method is { } method)
            parts.Add($"call {method.DeclaringType.Name}.{method.Name}({method.Left.Name}, {method.Right.Name}): {method.Result.Name}");
        if (il.ComparedType is { } compared)
            parts.Add($"compare {compared.Name}");
        if (il.OpCode is { } opCode)
            parts.Add(Name(opCode));
        if (il.ResultConversion is { } conversion)
            parts.Add($"wrap {Name(conversion)}");
        if (il.NegatesResult)
            parts.Add("not");
        if (il.BranchWhenTrue is not null || il.BranchWhenFalse is not null)
            parts.Add($"branch {Name(il.BranchWhenTrue)}/{Name(il.BranchWhenFalse)}");
        return string.Join(' ', parts);
    }

    private static string Name(ILOpCode? opCode) => opCode?.ToString().ToLowerInvariant().Replace('_', '.') ?? "none";
}

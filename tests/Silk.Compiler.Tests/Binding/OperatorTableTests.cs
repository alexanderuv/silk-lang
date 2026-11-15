using System.Reflection.Metadata;
using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The operator table, one operand type at a time: which operators exist, the
/// operand type they promote to, the result type, and the IL shape the emitter reads.
/// </summary>
/// <remarks>
/// An IL shape is written as its instruction, then <c>not</c> when the Bool result is
/// negated, <c>wrap</c> and the conversion back to a narrow type, <c>call</c> and the
/// method, and <c>branch</c> with the branch taken when the result is true / false.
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

    private const string Signed = "clt branch blt/bge|cgt branch bgt/ble|cgt not branch ble/bgt|clt not branch bge/blt|ceq branch beq/bne.un|ceq not branch bne.un/beq";
    private const string Unsigned = "clt.un branch blt.un/bge.un|cgt.un branch bgt.un/ble.un|cgt.un not branch ble.un/bgt.un|clt.un not branch bge.un/blt.un|ceq branch beq/bne.un|ceq not branch bne.un/beq";
    private const string Floating = "clt|cgt|cgt.un not|clt.un not|ceq|ceq not";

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
    [InlineData("Bool", "Bool", null, "-|-|-|-|ceq branch beq/bne.un|ceq not branch bne.un/beq")]
    [InlineData("String", "String", "|-|-|-|-", "-|-|-|-|call op_Equality|call op_Inequality")]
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
    [InlineData("Int", "Int", "", "neg")]
    [InlineData("Long", "Long", "", "neg")]
    [InlineData("UInt8", "Int", "", "neg")]
    [InlineData("UInt32", "UInt32", "", "-")]
    [InlineData("UInt64", "UInt64", "", "-")]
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
    [InlineData("Int8", "add wrap conv.i1", "sub wrap conv.i1")]
    [InlineData("UInt8", "add wrap conv.u1", "sub wrap conv.u1")]
    [InlineData("Int16", "add wrap conv.i2", "sub wrap conv.i2")]
    [InlineData("UInt16", "add wrap conv.u2", "sub wrap conv.u2")]
    [InlineData("Int", "add", "sub")]
    [InlineData("UInt64", "add", "sub")]
    [InlineData("Float", "add", "sub")]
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
    public void StringPlusAnyValue_IsConcatenationAndKeepsTheRightOperand(string rightTypeName)
    {
        var right = TypeNamed(rightTypeName);

        var op = Assert.IsType<BoundBinaryOperator>(OperatorTable.LookupBinary(BinaryOperatorKind.Add, TypeSymbol.String, right));

        Assert.Equal(BoundBinaryOperatorKind.StringConcatenation, op.Kind);
        Assert.Same(right, op.RightType);
        Assert.Same(TypeSymbol.String, op.ResultType);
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
    [InlineData("UInt8", "Int8")]
    [InlineData("Int", "UInt32")]
    [InlineData("Long", "UInt64")]
    [InlineData("Long", "Float")]
    public void SignedUnsignedOrInexactMixes_AreNotDefined(string leftName, string rightName)
    {
        Assert.Null(OperatorTable.LookupBinary(BinaryOperatorKind.Add, TypeNamed(leftName), TypeNamed(rightName)));
        Assert.Null(OperatorTable.LookupBinary(BinaryOperatorKind.Add, TypeNamed(rightName), TypeNamed(leftName)));
    }

    private static void AssertBinary(BinaryOperatorKind kind, TypeSymbol type, TypeSymbol operandType, string shape, TypeSymbol resultType)
    {
        var op = OperatorTable.LookupBinary(kind, type, type);
        if (shape == "-")
        {
            Assert.True(op is null, $"'{kind}' should not be defined for '{type.Name}'.");
            return;
        }

        Assert.True(op is not null, $"'{kind}' should be defined for '{type.Name}'.");
        Assert.Equal((kind, operandType, operandType), (op.SyntaxKind, op.LeftType, op.RightType));
        Assert.Equal((kind, resultType), (kind, op.ResultType));
        Assert.Equal((kind, shape), (kind, Describe(op.IL)));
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
        Assert.Equal((kind, operandType, operandType), (op.SyntaxKind, op.OperandType, op.ResultType));
        Assert.Equal((kind, shape), (kind, Describe(op.IL)));
    }

    private static TypeSymbol TypeNamed(string name) => TypeSymbol.BuiltInTypes.Single(t => t.Name == name);

    private static string Describe(OperatorIL il)
    {
        List<string> parts = [];
        if (il.OpCode is { } opCode)
            parts.Add(Name(opCode));
        if (il.NegatesResult)
            parts.Add("not");
        if (il.ResultConversion is { } conversion)
            parts.Add($"wrap {Name(conversion)}");
        if (il.MethodName is { } method)
            parts.Add($"call {method}");
        if (il.BranchWhenTrue is { } whenTrue && il.BranchWhenFalse is { } whenFalse)
            parts.Add($"branch {Name(whenTrue)}/{Name(whenFalse)}");
        return string.Join(' ', parts);
    }

    private static string Name(ILOpCode opCode) => opCode.ToString().ToLowerInvariant().Replace('_', '.');
}

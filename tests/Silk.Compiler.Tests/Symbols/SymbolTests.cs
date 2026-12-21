using System.Reflection;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Symbols;

public sealed class SymbolTests
{
    [Fact]
    public void TypeSymbol_Int_HasCorrectName()
    {
        Assert.Equal("Int", TypeSymbol.Int.Name);
    }

    [Fact]
    public void TypeSymbol_String_HasCorrectName()
    {
        Assert.Equal("String", TypeSymbol.String.Name);
    }

    [Fact]
    public void TypeSymbol_Bool_HasCorrectName()
    {
        Assert.Equal("Bool", TypeSymbol.Bool.Name);
    }

    [Fact]
    public void TypeSymbol_Unit_HasCorrectName()
    {
        Assert.Equal("Unit", TypeSymbol.Unit.Name);
    }

    [Fact]
    public void TypeSymbol_Error_HasCorrectName()
    {
        Assert.Equal("?", TypeSymbol.Error.Name);
    }

    [Fact]
    public void TypeSymbol_StaticInstances_AreSingletons()
    {
        Assert.Same(TypeSymbol.Int, TypeSymbol.Int);
        Assert.Same(TypeSymbol.String, TypeSymbol.String);
        Assert.Same(TypeSymbol.Bool, TypeSymbol.Bool);
        Assert.Same(TypeSymbol.Unit, TypeSymbol.Unit);
        Assert.Same(TypeSymbol.Error, TypeSymbol.Error);
    }

    [Fact]
    public void VariableSymbol_HasCorrectProperties()
    {
        var variable = new VariableSymbol("count", TypeSymbol.Int, isMutable: true);

        Assert.Equal("count", variable.Name);
        Assert.Same(TypeSymbol.Int, variable.Type);
        Assert.True(variable.IsMutable);
    }

    [Fact]
    public void VariableSymbol_HasNoSettableProperties()
    {
        // Symbols are not modified after binding; the emitter keeps its own state.
        var settable = typeof(VariableSymbol)
            .GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Where(property => property.SetMethod is { } setter && !IsInitOnly(setter))
            .Select(property => property.Name);

        Assert.Empty(settable);
    }

    private static bool IsInitOnly(MethodInfo setter) =>
        setter.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(System.Runtime.CompilerServices.IsExternalInit));

    [Fact]
    public void ParameterSymbol_HasCorrectProperties()
    {
        var parameter = new ParameterSymbol("value", TypeSymbol.String, ordinal: 2);

        Assert.Equal("value", parameter.Name);
        Assert.Same(TypeSymbol.String, parameter.Type);
        Assert.Equal(2, parameter.Ordinal);
    }

    [Fact]
    public void FunctionSymbol_HasCorrectProperties()
    {
        var function = new FunctionSymbol("Add", [new ParameterSymbol("x", TypeSymbol.Int)], TypeSymbol.Int);

        Assert.Equal("Add", function.Name);
        Assert.Single(function.Parameters);
        Assert.Same(TypeSymbol.Int, function.ReturnType);
        Assert.Equal(CallKind.ThisAssembly, function.CallKind);
        Assert.Null(function.Declaration);
    }

    [Fact]
    public void FunctionSymbol_Intrinsic_HasThatCallKind()
    {
        var function = new FunctionSymbol("Print", [], TypeSymbol.Unit, intrinsic: Intrinsic.Print);

        Assert.Equal(CallKind.Intrinsic, function.CallKind);
    }

    [Fact]
    public void NumericConversion_IsAnIntrinsicOfEachNumericType()
    {
        string[] names = ["ToInt8", "ToInt16", "ToInt", "ToLong", "ToUInt8", "ToUInt16", "ToUInt32", "ToUInt64", "ToFloat", "ToDouble"];
        foreach (var type in TypeSymbol.BuiltInTypes)
        {
            foreach (var name in names)
            {
                var conversion = NumericConversion.Find(type, name);
                Assert.Equal(type.IsNumeric, conversion is not null);
                if (conversion is null)
                    continue;

                Assert.Equal(CallKind.Intrinsic, conversion.CallKind);
                Assert.Equal(Intrinsic.NumericConversion, conversion.Intrinsic);
                Assert.Empty(conversion.Parameters);
                Assert.Equal($"To{conversion.ReturnType.Name}", name);
                Assert.Equal($"{type.Name}.{name}", conversion.DisplayName);
            }
        }

        Assert.Null(NumericConversion.Find(TypeSymbol.Int, "ToChar"));
    }

    [Fact]
    public void IntegerRange_IsThatOfTheDotNetType()
    {
        Assert.Equal((sbyte.MinValue, sbyte.MaxValue), TypeSymbol.Int8.IntegerRange);
        Assert.Equal((long.MinValue, long.MaxValue), TypeSymbol.Long.IntegerRange);
        Assert.Equal((byte.MinValue, byte.MaxValue), TypeSymbol.UInt8.IntegerRange);
        Assert.Equal((ulong.MinValue, ulong.MaxValue), TypeSymbol.UInt64.IntegerRange);
        Assert.Throws<InvalidOperationException>(() => TypeSymbol.Double.IntegerRange);
        Assert.False(TypeSymbol.Double.CanRepresent(0));
        Assert.False(TypeSymbol.Long.CanRepresent(ulong.MaxValue));
        Assert.True(TypeSymbol.UInt64.CanRepresent(ulong.MaxValue));
    }

    private static FunctionSymbol Inferred(Func<FunctionSymbol, TypeSymbol> infer, Action<FunctionSymbol> recordCycle)
    {
        var parser = new Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From("func F() = 1")));
        var declaration = (FunctionDeclaration)parser.Parse().Declarations[0];
        return FunctionSymbol.WithInferredReturnType("F", [], declaration, infer, recordCycle);
    }

    [Fact]
    public void FunctionSymbol_InferredReturnType_IsInferredOnFirstReadAndCached()
    {
        var inferences = 0;
        var function = Inferred(_ => { inferences++; return TypeSymbol.Int; }, _ => Assert.Fail("No cycle expected."));

        Assert.Equal(0, inferences);
        Assert.Same(TypeSymbol.Int, function.ReturnType);
        Assert.Same(TypeSymbol.Int, function.ReturnType);
        Assert.Equal(1, inferences);
    }

    [Fact]
    public void FunctionSymbol_InferredReturnType_ReadWhileInferring_ReportsACycleAndIsTheErrorType()
    {
        List<FunctionSymbol> cycles = [];
        TypeSymbol? readWhileInferring = null;
        var function = Inferred(self => { readWhileInferring = self.ReturnType; return TypeSymbol.String; }, cycles.Add);

        Assert.Same(TypeSymbol.String, function.ReturnType);
        Assert.Same(TypeSymbol.Error, readWhileInferring);
        Assert.Same(function, Assert.Single(cycles));
    }

    [Fact]
    public void GlobalScope_DeclaresBuiltInTypesAsTypes()
    {
        var scope = new GlobalScope();

        Assert.Same(TypeSymbol.Int, scope.LookupType("Int"));
        Assert.Same(TypeSymbol.String, scope.LookupType("String"));
        Assert.Same(TypeSymbol.Bool, scope.LookupType("Bool"));
        Assert.Same(TypeSymbol.Unit, scope.LookupType("Unit"));
    }

    [Fact]
    public void GlobalScope_DeclaresPrintAsAValue()
    {
        var scope = new GlobalScope();

        var print = Assert.IsType<FunctionSymbol>(scope.LookupValue("Print"));
        Assert.Equal(CallKind.Intrinsic, print.CallKind);
        Assert.Single(print.Parameters);
        Assert.Equal(Intrinsic.Print, print.Intrinsic);
        Assert.Same(TypeSymbol.Any, print.Parameters[0].Type);
        Assert.Same(TypeSymbol.Unit, print.ReturnType);
    }

    [Fact]
    public void BuiltInFunctions_GetAll_ReturnsPrint()
    {
        var functions = BuiltInFunctions.GetAll().ToList();

        Assert.Single(functions);
        Assert.Same(BuiltInFunctions.Print, functions[0]);
    }
}

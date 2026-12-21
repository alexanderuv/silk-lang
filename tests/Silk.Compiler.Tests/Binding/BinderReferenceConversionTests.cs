using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Testing;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Binding of <c>Any</c> and of the implicit conversions to it, to base classes and to interfaces.
/// </summary>
public sealed class BinderReferenceConversionTests
{
    [Theory]
    [InlineData("Any")]
    [InlineData("Object")]
    [InlineData("System.Object")]
    public void AnyAndObject_AreOneType(string name)
        => Assert.Same(TypeSymbol.Any, BindLastInitializer($"let a: {name} = \"x\"\nlet b = a").Type);

    [Theory]
    [InlineData("Any", "5")]
    [InlineData("IComparable", "5")]
    [InlineData("Any", "\"x\"")]
    [InlineData("System.IO.Stream", "System.IO.MemoryStream()")]
    [InlineData("Enum", "DayOfWeek.Monday")]
    [InlineData("Array", "\"ab\".ToCharArray()")]
    public void ValueOfASubtype_IsConverted(string type, string value)
    {
        var conversion = Assert.IsType<BoundConversionExpression>(BindLastInitializer($"let x: {type} = {value}"));

        Assert.Equal(type.Split('.')[^1], conversion.Type.Name);
        Assert.NotEqual(conversion.Type, conversion.Operand.Type);
        Assert.Null(conversion.ConstantValue);
    }

    [Fact]
    public void ValueOfTheTypeItself_IsNotConverted()
        => Assert.IsType<BoundVariableExpression>(BindLastInitializer("let a: Any = 1\nlet b: Any = a"));

    [Fact]
    public void Literal_KeepsItsOwnType()
    {
        var conversion = Assert.IsType<BoundConversionExpression>(BindLastInitializer("let a: Any = 5"));

        Assert.Same(TypeSymbol.Int, conversion.Operand.Type);
    }

    [Fact]
    public void ExpressionThatNeverCompletes_FitsAny()
        => AssertNoDiagnostics("func F(c: Bool): Int { let a: Any = c ? 1 : return 2\n a.ToString()\n return 3 }\nfunc Main() { }");

    [Fact]
    public void Branches_AreEachConverted()
    {
        var conditional = Assert.IsType<BoundIfExpression>(BindLastInitializer("let a: Any = 1\nlet b = true ? 1 : a"));

        Assert.Same(TypeSymbol.Any, conditional.Type);
        Assert.IsType<BoundConversionExpression>(conditional.Then);
        Assert.IsType<BoundVariableExpression>(conditional.Else);
    }

    [Theory]
    [InlineData("Int", "Any", true)]
    [InlineData("Any", "Any", true)]
    [InlineData("Any", "Int", false)]
    [InlineData("Unit", "Any", false)]
    [InlineData("Int", "Long", false)] // An Int widens to Long, but is not one
    public void IsSubtype_OfPrimitiveTypes(string type, string supertype, bool expected)
        => Assert.Equal(expected, TestReferences.Core.IsSubtype(Named(type), Named(supertype)));

    [Fact]
    public void NoType_IsASubtypeOfOneThatNoValueHas()
        => Assert.False(TestReferences.Core.IsSubtype(TypeSymbol.Int, SignatureType.Unrepresentable));

    [Fact]
    public void ArrayType_IsNotASubtypeOfAnotherArrayType()
        => Assert.False(TestReferences.Core.IsSubtype(new ArrayTypeSymbol(TypeSymbol.String), new ArrayTypeSymbol(TypeSymbol.Any)));

    [Fact]
    public void Overloads_PreferTheSubtype_ButAnExactMatchMost()
    {
        var program = AssertNoDiagnostics("""
            func Take(value: Any): Int = 1
            func Take(value: IComparable): Int = 2
            func Take(value: Long): Int = 3
            func Main() {
                Take("x")
                Take(5L)
                Take(5)
                Take(Object())
            }
            """);

        var parameters = MainOf(program).Body.Statements
            .Select(static statement => Assert.IsType<BoundCallExpression>(Assert.IsType<BoundExpressionStatement>(statement).Expression))
            .Select(static call => call.Function.Parameters[0].Type.Name);
        Assert.Equal(["IComparable", "Long", "Long", "Any"], parameters);
    }

    [Fact]
    public void ErroneousArgument_PrefersNoOverload()
    {
        var error = AssertSingleError("""
            func Take(value: Any): Int = 1
            func Take(value: String): String = "x"
            func Main() { let x: Int = Take(nope) }
            """, DiagnosticDescriptors.Binder.UndefinedIdentifier, 3, 33);

        Assert.Contains("nope", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Print_TakesAny_ButItsArgumentKeepsItsType()
    {
        var call = Assert.IsType<BoundCallExpression>(Assert.IsType<BoundExpressionStatement>(BindMainBody("Print(5)")[0]).Expression);

        Assert.Same(TypeSymbol.Any, Assert.Single(call.Function.Parameters).Type);
        Assert.Same(TypeSymbol.Int, Assert.Single(call.Arguments).Type);
    }

    [Theory]
    [InlineData("F()", CallKind.ThisAssembly)]
    [InlineData("Math.Max(1, 2)", CallKind.OtherAssembly)]
    [InlineData("\"a\".Trim()", CallKind.OtherAssembly)]
    [InlineData("Object()", CallKind.OtherAssembly)]
    [InlineData("Guid()", CallKind.OtherAssembly)]
    [InlineData("Print(1)", CallKind.Intrinsic)]
    [InlineData("1.ToLong()", CallKind.Intrinsic)]
    public void Call_HasTheKindOfItsFunction(string call, Enum expected)
    {
        var program = AssertNoDiagnostics($"func F() {{ }}\nfunc Main() {{ {call} }}");

        var statement = Assert.IsType<BoundExpressionStatement>(MainOf(program).Body.Statements[0]);
        Assert.Equal(expected, Assert.IsType<BoundCallExpression>(statement.Expression).Function.CallKind);
    }

    private static TypeSymbol Named(string name) => new GlobalScope().LookupType(name)!;
}

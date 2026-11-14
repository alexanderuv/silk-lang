using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;
using Xunit;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// Tests for type syntax parsing (T118 for User Story 2).
/// </summary>
public sealed class ParserTypeTests
{
    private static CompilationUnit Parse(string source)
    {
        var lexer = new Silk.Compiler.Lexer.Lexer(SourceText.From(source));
        var parser = new Silk.Compiler.Syntax.Parser(lexer);
        return parser.Parse();
    }

    private static FunctionDeclaration ParseFunction(string source)
    {
        var unit = Parse(source);
        Assert.Single(unit.Declarations);
        return Assert.IsType<FunctionDeclaration>(unit.Declarations[0]);
    }

    #region T118: Function Type Parameter Tests

    [Fact]
    public void Parse_FunctionType_SimpleCallback()
    {
        // Function parameter that takes a callback
        var func = ParseFunction("func Apply(callback: (Int) -> String) { }");

        Assert.Single(func.Parameters);
        var param = func.Parameters[0];
        var funcType = Assert.IsType<FunctionTypeSyntax>(param.Type);
        Assert.Null(funcType.ReceiverType);
        Assert.Single(funcType.ParameterTypes.Items);
        var paramType = Assert.IsType<SimpleTypeSyntax>(funcType.ParameterTypes[0]);
        Assert.Equal("Int", paramType.Name.Value);
        var returnType = Assert.IsType<SimpleTypeSyntax>(funcType.ReturnType);
        Assert.Equal("String", returnType.Name.Value);
    }

    [Fact]
    public void Parse_FunctionType_MultipleParameters()
    {
        var func = ParseFunction("func Combine(f: (Int, String) -> Bool) { }");

        Assert.Single(func.Parameters);
        var param = func.Parameters[0];
        var funcType = Assert.IsType<FunctionTypeSyntax>(param.Type);
        Assert.Equal(2, funcType.ParameterTypes.Count);
    }

    [Fact]
    public void Parse_FunctionType_NoParameters()
    {
        var func = ParseFunction("func Run(action: () -> Unit) { }");

        Assert.Single(func.Parameters);
        var param = func.Parameters[0];
        var funcType = Assert.IsType<FunctionTypeSyntax>(param.Type);
        Assert.Empty(funcType.ParameterTypes.Items);
    }

    [Fact]
    public void Parse_FunctionType_WithReceiver()
    {
        // Extension function type: String.() -> Int
        var func = ParseFunction("func WithReceiver(f: String.() -> Int) { }");

        Assert.Single(func.Parameters);
        var param = func.Parameters[0];
        var funcType = Assert.IsType<FunctionTypeSyntax>(param.Type);
        Assert.NotNull(funcType.ReceiverType);
        var receiverType = Assert.IsType<SimpleTypeSyntax>(funcType.ReceiverType);
        Assert.Equal("String", receiverType.Name.Value);
    }

    [Fact]
    public void Parse_NullableType()
    {
        var func = ParseFunction("func MaybeNull(value: String?) { }");

        Assert.Single(func.Parameters);
        var param = func.Parameters[0];
        var nullableType = Assert.IsType<NullableTypeSyntax>(param.Type);
        var elementType = Assert.IsType<SimpleTypeSyntax>(nullableType.ElementType);
        Assert.Equal("String", elementType.Name.Value);
    }

    [Fact]
    public void Parse_NullableFunctionType()
    {
        // ((Int) -> String)? is parsed as Nullable(Parenthesized(FunctionType))
        var func = ParseFunction("func MaybeCallback(callback: ((Int) -> String)?) { }");

        Assert.Single(func.Parameters);
        var param = func.Parameters[0];
        var nullableType = Assert.IsType<NullableTypeSyntax>(param.Type);
        var parenType = Assert.IsType<ParenthesizedTypeSyntax>(nullableType.ElementType);
        var funcType = Assert.IsType<FunctionTypeSyntax>(parenType.InnerType);
        Assert.Single(funcType.ParameterTypes.Items);
    }

    [Fact]
    public void Parse_GenericType()
    {
        var func = ParseFunction("func Process(list: List<Int>) { }");

        Assert.Single(func.Parameters);
        var param = func.Parameters[0];
        var simpleType = Assert.IsType<SimpleTypeSyntax>(param.Type);
        Assert.Equal("List", simpleType.Name.Value);
        Assert.NotNull(simpleType.TypeArguments);
        Assert.Single(simpleType.TypeArguments.Arguments);
    }

    [Fact]
    public void Parse_NestedGenericType()
    {
        var func = ParseFunction("func Process(map: Map<String, List<Int>>) { }");

        Assert.Single(func.Parameters);
        var param = func.Parameters[0];
        var mapType = Assert.IsType<SimpleTypeSyntax>(param.Type);
        Assert.Equal("Map", mapType.Name.Value);
        Assert.NotNull(mapType.TypeArguments);
        Assert.Equal(2, mapType.TypeArguments.Arguments.Count);
    }

    [Fact]
    public void Parse_QualifiedType()
    {
        var func = ParseFunction("func Process(value: Collections.List) { }");

        Assert.Single(func.Parameters);
        var param = func.Parameters[0];
        var qualifiedType = Assert.IsType<QualifiedTypeSyntax>(param.Type);
        var leftType = Assert.IsType<SimpleTypeSyntax>(qualifiedType.Left);
        Assert.Equal("Collections", leftType.Name.Value);
        Assert.Equal("List", qualifiedType.Right.Name.Value);
    }

    #endregion
}

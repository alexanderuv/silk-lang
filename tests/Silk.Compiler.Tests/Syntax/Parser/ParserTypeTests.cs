using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Tests.Helpers;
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

    private static Expression ParseExpression(string source)
    {
        var expression = ParserTestHelper.ParseExpression(source, out var diagnostics);
        Assert.Empty(diagnostics);
        return expression;
    }

    private static IEnumerable<SyntaxNode> Descendants(SyntaxNode node)
        => node.Children.SelectMany(static child => Descendants(child).Prepend(child));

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
    public void Parse_FunctionType_WithANullableReceiver()
    {
        // 'String?.()' lexes '?.' as one token: the receiver's '?' and its '.'.
        var func = ParseFunction("func WithReceiver(f: String?.() -> Int) { }");

        var funcType = Assert.IsType<FunctionTypeSyntax>(func.Parameters[0].Type);
        var receiver = Assert.IsType<NullableTypeSyntax>(funcType.ReceiverType);
        Assert.Equal("String", Assert.IsType<SimpleTypeSyntax>(receiver.ElementType).Name.Value);
        Assert.Equal(new TextSpan(27, 1), receiver.QuestionToken.Span);
        Assert.Equal(TokenKind.Dot, funcType.ReceiverDot!.Value.Kind);
        Assert.Equal(new TextSpan(28, 1), funcType.ReceiverDot!.Value.Span);
    }

    [Theory]
    [InlineData("let f: A.\n() -> Int")]
    [InlineData("let f: A?.\n(Int) -> Int")]
    [InlineData("let f: A.\n((B)) -> Int")]
    [InlineData("let f: A.\n(List<Int?>, (B.C, D?.() -> Int) -> Int) -> Int")]
    [InlineData("let f: A.\n(B.\n(C?.\n((D)) -> Int) -> Int) -> E.\n() -> Int")]
    public void Parse_FunctionType_WithItsParametersOnTheLineAfterTheReceiver(string source)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));

        var unit = parser.Parse();

        Assert.Empty(parser.Diagnostics);
        var type = Assert.IsType<FunctionTypeSyntax>(Assert.IsType<PropertyDeclaration>(Assert.Single(unit.Declarations)).Type);
        Assert.NotNull(type.ReceiverType);
        Assert.Equal(source.Length, type.Span.End);
    }

    /// <summary>Text after the receiver's dot on its line can only be meant as the parameters.</summary>
    [Theory]
    [InlineData("let f: A.(a: Int) -> Int")]
    [InlineData("let f: A?.(a: Int) -> Int")]
    public void Parse_FunctionType_WithAParameterNameAfterItsReceiver_LacksACloseParen(string source)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        parser.Parse();

        var only = Assert.Single(parser.Diagnostics);
        Assert.Equal("Expected ')', got ':'", only.Message);
        Assert.Equal(source.LastIndexOf(':'), only.Span.Start);
    }

    [Fact]
    public void Parse_NullableGenericType()
    {
        var func = ParseFunction("func F(x: List<Int>?) { }");

        var nullable = Assert.IsType<NullableTypeSyntax>(func.Parameters[0].Type);
        Assert.IsType<SimpleTypeSyntax>(nullable.ElementType);
    }

    [Fact]
    public void Parse_FunctionType_WithANullableReturnType()
    {
        var func = ParseFunction("func F(f: (Int) -> Int?) { }");

        var funcType = Assert.IsType<FunctionTypeSyntax>(func.Parameters[0].Type);
        Assert.IsType<NullableTypeSyntax>(funcType.ReturnType);
    }

    [Theory]
    // The nullable '?' touches its type: with whitespace or a comment before it, it
    // is not part of the type and gets the ordinary errors. After a complete declaration,
    // the run of tokens that starts no declaration is reported once, over the run.
    [InlineData("func F(x: Int ?) { }", "SILK1001", "Expected ')', got '?'", 14, 1)]
    [InlineData("func F(x: Int/*c*/?) { }", "SILK1001", "Expected ')', got '?'", 18, 1)]
    [InlineData("let x: Int ? = null", "SILK1001", "Expected declaration, got '?'", 11, 8)]
    public void Parse_SeparatedQuestion_IsNotANullableMarker(string source, string id, string message, int start, int length)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        parser.Parse();

        var only = Assert.Single(parser.Diagnostics);
        Assert.Equal(id, only.Descriptor.Id);
        Assert.Equal(message, only.Message);
        Assert.Equal(new TextSpan(start, length), only.Span);
    }

    [Theory]
    // 'T??' is not a type: '??' is an operator, reported where it is.
    [InlineData("func F(x: Int??) { }", "SILK1001", "Expected ')', got '??'")]
    [InlineData("func F(x: List<Int??>) { }", "SILK1001", "Expected '>', got '??'")]
    [InlineData("func F(f: (Int) -> Int??) { }", "SILK1001", "Expected ')', got '??'")]
    [InlineData("func F(): Int?? { }", "SILK1001", "Expected declaration, got '??'")]
    [InlineData("let x: Int?? = null", "SILK1001", "Expected declaration, got '??'")]
    [InlineData("func F() { let x: Int?? = null }", "SILK1006", "Expected ';' or a newline, got '??'")]
    // After a receiver whose parameters are on the next line too.
    [InlineData("let f: A.\n(Int??) -> Int", "SILK1001", "Expected ')', got '??'")]
    [InlineData("let f: A?.\n(Int??) -> Int", "SILK1001", "Expected ')', got '??'")]
    [InlineData("let f: A.\n(List<Int?>, (B.C, D?.() -> Int??) -> Int) -> Int", "SILK1001", "Expected ')', got '??'")]
    public void Parse_TwoQuestionsAfterAType_AreNoPartOfIt(string source, string id, string message)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        parser.Parse();

        var only = Assert.Single(parser.Diagnostics);
        Assert.Equal(id, only.Descriptor.Id);
        Assert.Equal(message, only.Message);
        Assert.Equal(source.IndexOf("??", StringComparison.Ordinal), only.Span.Start);
    }

    [Theory]
    // Only a name goes on with '.' and another name. A type in parentheses is complete, and only a cast can have a member after it.
    [InlineData("func F(x: (Int).B) { }", "SILK1001", "Expected ')', got '.'")]
    [InlineData("func F(x: Any) = x is (Int).B", "SILK1001", "Expected end of expression, got '.'")]
    [InlineData("class K : (A).B { }", "SILK1001", "Expected declaration, got '.'")]
    public void Parse_DotAfterATypeInParentheses_IsNoPartOfIt(string source, string id, string message)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        parser.Parse();

        var only = Assert.Single(parser.Diagnostics);
        Assert.Equal(id, only.Descriptor.Id);
        Assert.Equal(message, only.Message);
        Assert.Equal(source.IndexOf('.'), only.Span.Start);
    }

    [Theory]
    // A receiver's '?.' must touch its type too; separated, it is not a nullable receiver.
    [InlineData("func W(f: String ?.() -> Int) { }", 17)]
    [InlineData("func W(f: String/*c*/?.() -> Int) { }", 21)]
    public void Parse_SeparatedQuestionDot_IsNotANullableReceiver(string source, int start)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        parser.Parse();

        var only = Assert.Single(parser.Diagnostics);
        Assert.Equal("SILK1001", only.Descriptor.Id);
        Assert.Equal("Expected ')', got '?.'", only.Message);
        Assert.Equal(new TextSpan(start, 2), only.Span);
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

    [Theory]
    [InlineData("x is System.Text.Rune")]
    [InlineData("x !is System.Text.Rune")]
    [InlineData("x as System.Text.Rune")]
    [InlineData("x as? System.Text.Rune")]
    [InlineData("when (x) { is System.Text.Rune -> 1 }")]
    [InlineData("try { } catch e: System.Text.Rune { }")]
    [InlineData("try { } catch e: System.Text.Rune? { }")]
    [InlineData("object : A, System.Text.Rune { }")]
    [InlineData("stackalloc System.Text.Rune[3]")]
    [InlineData("{ x: System.Text.Rune -> x }")]
    public void Parse_QualifiedType_WhereverATypeIsWritten(string expression)
    {
        var type = Assert.Single(Descendants(ParseExpression(expression)).OfType<QualifiedTypeSyntax>(), static type => type.Right.Name.Value is "Rune");

        Assert.Equal("Text", Assert.IsType<QualifiedTypeSyntax>(type.Left).Right.Name.Value);
        Assert.Equal("System.Text.Rune", expression.Substring(type.Span.Start, type.Span.Length));
    }

    /// <summary>
    /// The type after <c>is</c> and <c>as</c> is parsed like any other. A <c>&lt;</c> after its name starts type
    /// arguments, however it is spaced.
    /// </summary>
    [Theory]
    [InlineData("List<Int>", typeof(SimpleTypeSyntax))]
    [InlineData("List < Int >", typeof(SimpleTypeSyntax))]
    [InlineData("Box<Int>.Item", typeof(QualifiedTypeSyntax))]
    [InlineData("List<Int>?", typeof(NullableTypeSyntax))]
    [InlineData("(Int)", typeof(ParenthesizedTypeSyntax))]
    [InlineData("(Int, A.B) -> Bool", typeof(FunctionTypeSyntax))]
    [InlineData("String.(Int) -> Bool", typeof(FunctionTypeSyntax))]
    public void Parse_AnyType_AfterIsAndAs(string type, Type expected)
    {
        Assert.IsType(expected, Assert.IsType<IsExpression>(ParseExpression($"x is {type}")).Type);
        Assert.IsType(expected, Assert.IsType<IsExpression>(ParseExpression($"x !is {type}")).Type);
        Assert.IsType(expected, Assert.IsType<AsExpression>(ParseExpression($"x as {type}")).Type);
        var entry = Assert.IsType<WhenExpression>(ParseExpression($"when x {{ is {type}, 1 -> 1 }}")).Entries[0];
        Assert.IsType(expected, Assert.IsType<IsWhenCondition>(entry.Conditions[0]).Type);
    }

    /// <summary>In a condition of a <c>when</c>, a <c>-></c> after parentheses belongs to a function type, and the next one ends the condition.</summary>
    [Fact]
    public void Parse_FunctionType_BeforeTheArrowOfAnEntry()
    {
        var entry = Assert.IsType<WhenExpression>(ParseExpression("when x { is (Int) -> Bool -> 1 }")).Entries[0];

        Assert.IsType<FunctionTypeSyntax>(Assert.IsType<IsWhenCondition>(Assert.Single(entry.Conditions)).Type);
    }

    [Fact]
    public void Parse_QualifiedType_CanBeNullableAfterAs()
    {
        var expression = Assert.IsType<AsExpression>(ParseExpression("x as System.Guid?"));

        Assert.IsType<QualifiedTypeSyntax>(Assert.IsType<NullableTypeSyntax>(expression.Type).ElementType);
    }

    [Fact]
    public void Parse_KeyPath_TakesTheNamesAfterItsTypeAsComponents()
    {
        var keyPath = Assert.IsType<KeyPathExpression>(ParseExpression("\\Person.address.city"));

        Assert.IsType<SimpleTypeSyntax>(keyPath.Type);
        Assert.Equal(2, keyPath.Components.Length);
    }

    #endregion
}

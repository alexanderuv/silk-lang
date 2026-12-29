using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;
using Silk.Testing;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Binding of calls whose arguments name their parameters, and the diagnostics for
/// arguments that cannot be matched to parameters.
/// </summary>
public sealed class BinderNamedArgumentTests
{
    private const string Greet = """
        func Greet(name: String, greeting: String): String = "$greeting, $name!"

        """;

    private static (BoundProgram Program, SourceText Source) Bind(string source)
    {
        var sourceText = SourceText.From(source);
        var parser = new Parser(new Silk.Compiler.Lexer.Lexer(sourceText));
        var compilationUnit = parser.Parse();
        Assert.Empty(parser.Diagnostics);
        return (new Binder(TestReferences.Core).Bind(compilationUnit), sourceText);
    }

    private static Diagnostic AssertSingleError(string source, DiagnosticDescriptor expected, string spanText)
    {
        var (program, text) = Bind(source);
        var diagnostic = Assert.Single(program.Diagnostics);
        Assert.Equal(expected.Id, diagnostic.Descriptor.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal(spanText, text.GetText(diagnostic.Span));
        return diagnostic;
    }

    private static BoundCallExpression GreetCallInMain(BoundProgram program)
    {
        Assert.Empty(program.Diagnostics);
        var main = Assert.IsType<BoundFunction>(program.MainFunction);
        var statement = Assert.IsType<BoundExpressionStatement>(main.Statements[0]);
        var print = Assert.IsType<BoundCallExpression>(statement.Expression);
        return Assert.IsType<BoundCallExpression>(print.Arguments[0]);
    }

    [Fact]
    public void NamedArgument_AfterPositional_BindsToItsParameter()
    {
        var (program, _) = Bind(Greet + """
            func Main() {
                Print(Greet("Bob", greeting: "Hi"))
            }
            """);

        var call = GreetCallInMain(program);
        Assert.Equal(2, call.Arguments.Count);
        Assert.Equal("Bob", Assert.IsType<BoundLiteralExpression>(call.Arguments[0]).Value.BoxedValue);
        Assert.Equal("Hi", Assert.IsType<BoundLiteralExpression>(call.Arguments[1]).Value.BoxedValue);
    }

    [Fact]
    public void AllArgumentsNamed_BindInParameterOrder()
    {
        var (program, _) = Bind(Greet + """
            func Main() {
                Print(Greet(name: "Bob", greeting: "Hi"))
            }
            """);

        var call = GreetCallInMain(program);
        Assert.Equal("Bob", Assert.IsType<BoundLiteralExpression>(call.Arguments[0]).Value.BoxedValue);
    }

    [Fact]
    public void NamedArgumentInItsOwnPosition_FollowedByPositional_Binds()
    {
        var (program, _) = Bind(Greet + """
            func Main() {
                Print(Greet(name: "Bob", "Hi"))
            }
            """);

        var call = GreetCallInMain(program);
        Assert.Equal("Hi", Assert.IsType<BoundLiteralExpression>(call.Arguments[1]).Value.BoxedValue);
    }

    [Fact]
    public void Print_AcceptsItsParameterName()
    {
        var (program, _) = Bind("""
            func Main() {
                Print(value: 1)
            }
            """);

        Assert.Empty(program.Diagnostics);
    }

    [Fact]
    public void UnknownArgumentName_IsReportedOnTheName()
    {
        var d = AssertSingleError(Greet + """
            func Main() {
                Greet("Bob", salutation: "Hi")
            }
            """, DiagnosticDescriptors.Binder.UnknownArgumentName, "salutation");

        Assert.Equal("'Greet' has no parameter named 'salutation'", d.Message);
    }

    [Fact]
    public void ParameterGivenTwice_IsReportedOnTheSecondArgument()
    {
        var d = AssertSingleError(Greet + """
            func Main() {
                Greet("Bob", name: "Al")
            }
            """, DiagnosticDescriptors.Binder.ParameterAlreadyGiven, "name: \"Al\"");

        Assert.Equal("Parameter 'name' of 'Greet' is given more than one argument", d.Message);
    }

    [Fact]
    public void PositionalAfterMisplacedNamed_IsReportedOnThePositionalArgument()
    {
        var d = AssertSingleError(Greet + """
            func Main() {
                Greet(greeting: "Hi", "Bob")
            }
            """, DiagnosticDescriptors.Binder.PositionalArgumentAfterMisplacedNamed, "\"Bob\"");

        Assert.Equal(
            "A positional argument cannot follow a named argument that is not in its own position",
            d.Message);
    }

    [Fact]
    public void MissingArgument_IsReportedOnTheClosingParenthesis()
    {
        var d = AssertSingleError(Greet + """
            func Main() {
                Greet("Bob")
            }
            """, DiagnosticDescriptors.Binder.MissingArgument, ")");

        Assert.Equal("No argument for parameter 'greeting' of 'Greet'", d.Message);
    }

    [Fact]
    public void MissingArguments_AreReportedPerParameter()
    {
        var (program, _) = Bind(Greet + """
            func Main() {
                Greet()
            }
            """);

        Assert.Equal(
            ["No argument for parameter 'name' of 'Greet'", "No argument for parameter 'greeting' of 'Greet'"],
            program.Diagnostics.Select(d => d.Message));
    }

    [Fact]
    public void TooManyArguments_IsReportedOnTheExtraArguments()
    {
        var d = AssertSingleError(Greet + """
            func Main() {
                Greet("Bob", "Hi", "x", "y")
            }
            """, DiagnosticDescriptors.Binder.TooManyArguments, "\"x\", \"y\"");

        Assert.Equal("Too many arguments for 'Greet': it takes 2", d.Message);
    }

    [Fact]
    public void ReorderedNamedArguments_KeepSourceOrder_AndMapToTheirParameters()
    {
        var (program, _) = Bind(Greet + """
            func Main() {
                Print(Greet(greeting: "Hi", name: "Bob"))
            }
            """);

        var call = GreetCallInMain(program);
        Assert.Equal(["Hi", "Bob"], call.Arguments.Select(argument => Assert.IsType<BoundLiteralExpression>(argument).Value.BoxedValue));
        Assert.Equal([1, 0], call.ParameterForArgument);
        Assert.False(call.IsInParameterOrder);
    }

    [Fact]
    public void ArgumentsInParameterOrder_HaveNoParameterMap()
    {
        var (program, _) = Bind(Greet + """
            func Main() {
                Print(Greet(name: "Bob", greeting: "Hi"))
            }
            """);

        var call = GreetCallInMain(program);
        Assert.True(call.IsInParameterOrder);
        Assert.Null(call.ParameterForArgument);
    }

    [Fact]
    public void ReorderedNamedArgument_IsConvertedToItsParametersType()
    {
        var (program, _) = Bind("""
            func F(a: Long, b: String): String = "$a $b"
            func Main() {
                Print(F(b: "x", a: 1))
            }
            """);

        Assert.Empty(program.Diagnostics);
        var main = Assert.IsType<BoundFunction>(program.MainFunction);
        var print = Assert.IsType<BoundCallExpression>(Assert.IsType<BoundExpressionStatement>(main.Statements[0]).Expression);
        var call = Assert.IsType<BoundCallExpression>(print.Arguments[0]);
        Assert.Equal("Long", call.Arguments[1].Type.Name);
        Assert.Equal("String", call.Arguments[0].Type.Name);
    }

    [Fact]
    public void ReorderedNamedArgumentTypeMismatch_NamesItsParameter()
    {
        var d = AssertSingleError(Greet + """
            func Main() {
                Greet(greeting: 1, name: "Bob")
            }
            """, DiagnosticDescriptors.Binder.ArgumentTypeMismatch, "1");

        Assert.Equal("Argument for parameter 'greeting' of 'Greet': cannot convert type 'Int' to 'String'", d.Message);
    }

    [Fact]
    public void NamedArgumentTypeMismatch_IsReportedOnTheValue()
    {
        var d = AssertSingleError(Greet + """
            func Main() {
                Greet("Bob", greeting: 1)
            }
            """, DiagnosticDescriptors.Binder.ArgumentTypeMismatch, "1");

        Assert.Equal("Argument for parameter 'greeting' of 'Greet': cannot convert type 'Int' to 'String'", d.Message);
    }

    [Fact]
    public void ArgumentErrors_StillBindEveryArgumentExpression()
    {
        var (program, _) = Bind(Greet + """
            func Main() {
                Greet("Bob", salutation: undefined)
            }
            """);

        Assert.Contains(program.Diagnostics, d => d.Descriptor == DiagnosticDescriptors.Binder.UndefinedIdentifier);
        Assert.Contains(program.Diagnostics, d => d.Descriptor == DiagnosticDescriptors.Binder.UnknownArgumentName);
    }

    /// <summary>
    /// The type of the parameter that the argument is meant for is not known, so its branches need no common type.
    /// </summary>
    [Theory]
    [InlineData("Draw(shpe: c ? Rect() : Circle(), n: 1)", "SILK2047 7:6: 'Draw' has no parameter named 'shpe'\n7:6: Did you mean 'shape'?")]
    [InlineData("Draw(Rect(), 1, if c { Rect() } else { Circle() })", "SILK2006 7:17: Too many arguments for 'Draw': it takes 2")]
    [InlineData("Page(Mian: c ? Rect() : Circle())", "SILK2047 7:6: 'Page' has no parameter named 'Mian'\n7:6: Did you mean 'Main'?")]
    public void ConditionalArgumentWithoutAParameter_NeedsNoCommonType(string call, string error)
        => BinderTestHelper.AssertErrors(
            $$"""
            interface Shape
            class Rect : Shape
            class Circle : Shape
            class Page(var Main: Shape)
            func Draw(shape: Shape, n: Int) { }
            func Go(c: Bool) {
            {{call}}
            }
            func Main() { }
            """,
            error);
}

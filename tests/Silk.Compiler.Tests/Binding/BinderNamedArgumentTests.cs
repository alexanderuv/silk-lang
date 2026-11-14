using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;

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
        return (new Binder().Bind(compilationUnit), sourceText);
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
        var statement = Assert.IsType<BoundExpressionStatement>(main.Body.Statements[0]);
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
        Assert.Equal("Bob", Assert.IsType<BoundLiteralExpression>(call.Arguments[0]).Value);
        Assert.Equal("Hi", Assert.IsType<BoundLiteralExpression>(call.Arguments[1]).Value);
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
        Assert.Equal("Bob", Assert.IsType<BoundLiteralExpression>(call.Arguments[0]).Value);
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
        Assert.Equal("Hi", Assert.IsType<BoundLiteralExpression>(call.Arguments[1]).Value);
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
        var (program, text) = Bind(Greet + """
            func Main() {
                Greet(greeting: "Hi", "Bob")
            }
            """);

        var d = Assert.Single(program.Diagnostics, d => d.Descriptor == DiagnosticDescriptors.Binder.PositionalArgumentAfterMisplacedNamed);
        Assert.Equal("\"Bob\"", text.GetText(d.Span));
        Assert.Equal(
            "A positional argument cannot follow a named argument that is not in its own position",
            d.Message);
    }

    [Fact]
    public void MissingArgument_IsReportedOnTheCall()
    {
        var d = AssertSingleError(Greet + """
            func Main() {
                Greet("Bob")
            }
            """, DiagnosticDescriptors.Binder.MissingArgument, "Greet(\"Bob\")");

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
    public void TooManyArguments_IsReportedOnTheFirstExtraArgument()
    {
        var d = AssertSingleError(Greet + """
            func Main() {
                Greet("Bob", "Hi", "x", "y")
            }
            """, DiagnosticDescriptors.Binder.TooManyArguments, "\"x\"");

        Assert.Equal("Too many arguments for 'Greet': it takes 2", d.Message);
    }

    [Fact]
    public void NamedArgumentsOutOfParameterOrder_AreNotYetSupported()
    {
        var d = AssertSingleError(Greet + """
            func Main() {
                Greet(greeting: "Hi", name: "Bob")
            }
            """, DiagnosticDescriptors.Binder.UnsupportedConstruct, "greeting: \"Hi\"");

        Assert.Equal("A named argument out of parameter order is not yet supported by the compiler", d.Message);
    }

    [Fact]
    public void NamedArgumentTypeMismatch_IsReportedOnTheValue()
    {
        var d = AssertSingleError(Greet + """
            func Main() {
                Greet("Bob", greeting: 1)
            }
            """, DiagnosticDescriptors.Binder.ArgumentTypeMismatch, "1");

        Assert.Equal("Argument 2 of 'Greet': cannot convert type 'Int' to 'String'", d.Message);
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
}

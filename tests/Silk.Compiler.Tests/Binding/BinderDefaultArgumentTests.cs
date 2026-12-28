using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;
using Silk.Testing;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Binding of parameter default values, and of calls that leave trailing parameters
/// to their defaults.
/// </summary>
public sealed class BinderDefaultArgumentTests
{
    private const string Greet = """
        func Greet(name: String, greeting: String = "Hello"): String = "$greeting, $name!"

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

    private static BoundFunction Function(BoundProgram program, string name)
        => program.Functions.Single(function => function.Symbol.Name == name);

    private static BoundCallExpression GreetCallInMain(BoundProgram program)
    {
        Assert.Empty(program.Diagnostics);
        var main = Assert.IsType<BoundFunction>(program.MainFunction);
        var statement = Assert.IsType<BoundExpressionStatement>(main.Statements[0]);
        var print = Assert.IsType<BoundCallExpression>(statement.Expression);
        return Assert.IsType<BoundCallExpression>(print.Arguments[0]);
    }

    [Fact]
    public void ParameterWithADefault_IsMarkedAndItsDefaultIsBound()
    {
        var (program, _) = Bind(Greet + "func Main() { }");

        Assert.Empty(program.Diagnostics);
        var greet = Function(program, "Greet");
        Assert.Equal([false, true], greet.Symbol.Parameters.Select(parameter => parameter.HasDefault));
        Assert.True(greet.Symbol.HasDefaults);
        Assert.Null(greet.Defaults[0]);
        var value = Assert.IsType<BoundLiteralExpression>(greet.Defaults[1]);
        Assert.Equal("Hello", value.Value.BoxedValue);
    }

    [Fact]
    public void FunctionWithoutDefaults_HasNoDefaults()
    {
        var (program, _) = Bind("func F(a: Int): Int = a\nfunc Main() { }");

        var f = Function(program, "F");
        Assert.False(f.Symbol.HasDefaults);
        Assert.Equal([null], f.Defaults);
    }

    [Fact]
    public void Default_IsConvertedToTheParameterType()
    {
        var (program, _) = Bind("func F(a: Long = 1): Long = a\nfunc Main() { }");

        Assert.Empty(program.Diagnostics);
        var value = Assert.IsType<BoundLiteralExpression>(Function(program, "F").Defaults[0]);
        Assert.Equal(TypeSymbol.Long, value.Type);
    }

    [Fact]
    public void Default_MayCallAnotherFunction()
    {
        var (program, _) = Bind("""
            func Zero(): Int = 0
            func F(a: Int = Zero()): Int = a
            func Main() { }
            """);

        Assert.Empty(program.Diagnostics);
        Assert.IsType<BoundCallExpression>(Function(program, "F").Defaults[0]);
    }

    [Fact]
    public void DefaultOfTheWrongType_IsReportedOnTheValue()
    {
        var d = AssertSingleError("""
            func F(a: Int = "one"): Int = a
            func Main() { }
            """, DiagnosticDescriptors.Binder.DefaultValueTypeMismatch, "\"one\"");

        Assert.Equal("Default value of parameter 'a' of 'F': cannot convert type 'String' to 'Int'", d.Message);
    }

    [Fact]
    public void DefaultWithoutAValue_IsReported()
    {
        var d = AssertSingleError("""
            func F(a: Int = Print(1)): Int = a
            func Main() { }
            """, DiagnosticDescriptors.Binder.ExpressionHasNoValue, "Print(1)");

        Assert.Contains("'Unit'", d.Message);
    }

    [Theory]
    [InlineData("return 1")]
    [InlineData("try { return 1 } catch { 2 }")]
    [InlineData("try { 2 } catch { return 1 }")]
    [InlineData("try { 2 } finally { return 1 }")]
    public void ReturnInADefault_IsReported(string value)
    {
        var d = AssertSingleError($$"""
            func F(a: Int = {{value}}): Int = a
            func Main() { }
            """, DiagnosticDescriptors.Binder.ReturnInDefaultValue, "return 1");

        Assert.Equal("'return' is not allowed in a default value", d.Message);
    }

    [Fact]
    public void DefaultReferringToAnEarlierParameter_BindsToThatParameter()
    {
        var (program, _) = Bind("""
            func Box(width: Int, height: Int = width): Int = width * height
            func Main() { }
            """);

        Assert.Empty(program.Diagnostics);
        var box = Function(program, "Box");
        var reference = Assert.IsType<BoundParameterExpression>(box.Defaults[1]);
        Assert.Same(box.Symbol.Parameters[0], reference.Parameter);
    }

    [Fact]
    public void DefaultReferringToAnEarlierDefaultedParameter_BindsToThatParameter()
    {
        var (program, _) = Bind("""
            func F(a: Int, b: Int = a + 1, c: Int = a + b): Int = c
            func Main() { }
            """);

        Assert.Empty(program.Diagnostics);
    }

    [Fact]
    public void DefaultReferringToALaterParameter_IsReported()
    {
        var d = AssertSingleError("""
            func Box(width: Int = height, height: Int): Int = width * height
            func Main() { }
            """, DiagnosticDescriptors.Binder.DefaultRefersToLaterParameter, "height");

        Assert.Equal("The default value of 'width' can refer only to parameters declared before it, not to 'height'", d.Message);
    }

    [Fact]
    public void DefaultReferringToItsOwnParameter_IsReported()
    {
        var d = AssertSingleError("""
            func F(a: Int, b: Int = a + b): Int = b
            func Main() { }
            """, DiagnosticDescriptors.Binder.DefaultRefersToLaterParameter, "b");

        Assert.Equal("The default value of 'b' can refer only to parameters declared before it, not to 'b'", d.Message);
    }

    /// <summary>
    /// A parameter whose type is not known may have the type that its name, or a misspelled one, stands for. The default value
    /// then uses the type, as it does where the type is known.
    /// </summary>
    [Theory]
    [InlineData("class Log(let Encoding: Encoding = Encoding.UTF8)", "Encoding")]
    [InlineData("struct Log(let Encoding: Encoding = Encoding.UTF8)", "Encoding")]
    [InlineData("class Log { init(Encoding: Encoding = Encoding.GetEncoding(1)) { } }", "Encoding")]
    [InlineData("func Log(Encoding: Encoding = Encoding.UTF8.EncodingName) { }", "Encoding")]
    [InlineData("func Log(Encoding: Encoding = Encoding()) { }", "Encoding")]
    [InlineData("class Log(let N: Int = Encoding.Size, let Encoding: Encoding = Encoding.UTF8)", "Encoding")]
    [InlineData("class Color(let N: Int)\nclass Log(let Color: Colr = Color(1))", "Colr")]
    [InlineData("func Log(Int32: Int23 = Int32.MaxValue) { }", "Int23")]
    public void DefaultNamingAParameterOfAnUnknownType_IsNotReported(string declaration, string type)
    {
        var d = AssertSingleError($"{declaration}\nfunc Main() {{ }}", DiagnosticDescriptors.Binder.UndefinedType, type);

        Assert.Equal($"The type '{type}' could not be found", d.Message);
    }

    [Theory]
    [InlineData("let Encoding: Encoding = Encoding.UTF8")]
    [InlineData("let Encoding: Encoding = Encoding.GetEncoding(\"utf-8\")")]
    public void DefaultNamingTheTypeOfItsOwnParameter_UsesTheType(string parameter)
    {
        var (program, _) = Bind($"import System.Text\nclass Log({parameter})\nfunc Main() {{ }}");

        Assert.Empty(program.Diagnostics);
    }

    [Fact]
    public void LocalInADefault_ShadowsALaterParameterOfTheSameName()
    {
        var (program, _) = Bind("""
            func F(a: Int = if true { let b = 7; b } else { 0 }, b: Int = a): Int = a + b
            func Main() { }
            """);

        Assert.Empty(program.Diagnostics);
        var value = Assert.IsType<BoundIfExpression>(Function(program, "F").Defaults[0]);
        var block = Assert.IsType<BoundBlockExpression>(value.Then);
        Assert.IsType<BoundVariableExpression>(block.Value);
    }

    [Fact]
    public void DefaultReferringToALaterParameter_InsideABlock_IsReported()
    {
        AssertSingleError("""
            func F(a: Int = if true { c } else { 0 }, c: Int = 1): Int = a
            func Main() { }
            """, DiagnosticDescriptors.Binder.DefaultRefersToLaterParameter, "c");
    }

    [Fact]
    public void DefaultCallingItsOwnFunction_WithAnInferredReturnType_IsReported()
    {
        var d = AssertSingleError("""
            func F(a: Int = F()) = a
            func Main() { }
            """, DiagnosticDescriptors.Binder.ReturnTypeCannotBeInferredFromDefault, "F");

        Assert.Equal(
            "The return type of 'F' cannot be inferred because a default value depends on it; add a return type annotation",
            d.Message);
        var note = Assert.Single(d.Notes);
        Assert.Equal("'F' calls 'F' here", note.Message);
        Assert.Equal(new TextSpan(16, 3), note.Span); // F() in the default
    }

    [Theory]
    [InlineData("func F(a: Int = G()) = a\nfunc G() = F(1)\nfunc Main() { }")]
    [InlineData("func G() = F(1)\nfunc F(a: Int = G()) = a\nfunc Main() { }")]
    public void DefaultDependingOnItsFunctionThroughAnother_IsBlamedOnTheDefault(string source)
    {
        var (program, text) = Bind(source);

        Assert.Equal(
            [
                ("F", "The return type of 'F' cannot be inferred because a default value depends on it; add a return type annotation", "G()", "'F' calls 'G' here"),
                ("G", "The return type of 'G' cannot be inferred because its body depends on it; add a return type annotation", "F(1)", "'G' calls 'F' here"),
            ],
            program.Diagnostics.Select(d => (text.GetText(d.Span), d.Message, text.GetText(Assert.Single(d.Notes).Span), d.Notes[0].Message)).Order());
    }

    [Fact]
    public void CycleThroughAnotherFunctionsDefault_BlamesThePartOfEachFunctionInIt()
    {
        var (program, text) = Bind("""
            func F() = G()
            func G(a: Int = F()) = a
            func Main() { }
            """);

        Assert.Equal(
            [
                ("F", "The return type of 'F' cannot be inferred because its body depends on it; add a return type annotation", "G()", "'F' calls 'G' here"),
                ("G", "The return type of 'G' cannot be inferred because a default value depends on it; add a return type annotation", "F()", "'G' calls 'F' here"),
            ],
            program.Diagnostics.Select(d => (text.GetText(d.Span), d.Message, text.GetText(Assert.Single(d.Notes).Span), d.Notes[0].Message)));
    }

    [Fact]
    public void DefaultCallingItsOwnFunction_WithADeclaredReturnType_Binds()
    {
        var (program, _) = Bind("""
            func F(a: Int = F(0)): Int = a
            func Main() { }
            """);

        Assert.Empty(program.Diagnostics);
    }

    private const string Three = """
        func F(a: Int, b: Int = 2, c: Int = 3): Int = a + b + c

        """;

    private static BoundCallExpression CallInMain(BoundProgram program)
    {
        Assert.Empty(program.Diagnostics);
        var main = Assert.IsType<BoundFunction>(program.MainFunction);
        return Assert.IsType<BoundCallExpression>(Assert.IsType<BoundExpressionStatement>(main.Statements[0]).Expression);
    }

    [Fact]
    public void NamedArgumentSkippingADefaultedParameter_FillsTheParameterItNames()
    {
        var (program, _) = Bind(Three + """
            func Main() {
                F(1, c: 5)
            }
            """);

        var call = CallInMain(program);
        Assert.Equal([0, 2], call.ParameterForArgument);
        Assert.True(call.IsInParameterOrder);
        Assert.True(call.UsesDefaults);
    }

    [Fact]
    public void ReorderedNamedArguments_ThatSkipADefaultedParameter_KeepTheirSourceOrder()
    {
        var (program, _) = Bind(Three + """
            func Main() {
                F(c: 5, a: 1)
            }
            """);

        var call = CallInMain(program);
        Assert.Equal([5, 1], call.Arguments.Select(argument => Assert.IsType<BoundLiteralExpression>(argument).Value.BoxedValue));
        Assert.Equal([2, 0], call.ParameterForArgument);
        Assert.False(call.IsInParameterOrder);
        Assert.True(call.UsesDefaults);
    }

    [Fact]
    public void SkippingADefaultedParameter_StillReportsAMissingArgumentForOneWithoutADefault()
    {
        var d = AssertSingleError("""
            func F(a: Int, b: Int = 2, c: Int = 3): Int = a + b + c
            func Main() {
                F(c: 5)
            }
            """, DiagnosticDescriptors.Binder.MissingArgument, ")");

        Assert.Equal("No argument for parameter 'a' of 'F'", d.Message);
    }

    [Fact]
    public void ReorderedNamedArguments_LeavingTrailingDefaults_Bind()
    {
        var (program, _) = Bind("""
            func F(a: Int, b: Int = 2, c: Int = 3): Int = a + b + c
            func Main() {
                F(b: 5, a: 1)
            }
            """);

        Assert.Empty(program.Diagnostics);
    }

    [Fact]
    public void DefaultErrors_AreReportedOnce_HoweverOftenTheFunctionIsCalled()
    {
        var (program, _) = Bind("""
            func F(a: Int = undefined): Int = a
            func Main() {
                F()
                F()
            }
            """);

        Assert.Equal(DiagnosticDescriptors.Binder.UndefinedIdentifier, Assert.Single(program.Diagnostics).Descriptor);
    }

    [Fact]
    public void CallOmittingATrailingDefault_PassesOnlyTheGivenArguments()
    {
        var (program, _) = Bind(Greet + """
            func Main() {
                Print(Greet("Alice"))
            }
            """);

        var call = GreetCallInMain(program);
        Assert.Equal("Alice", Assert.IsType<BoundLiteralExpression>(Assert.Single(call.Arguments)).Value.BoxedValue);
        Assert.True(call.UsesDefaults);
    }

    [Fact]
    public void CallPassingEveryArgument_UsesNoDefaults()
    {
        var (program, _) = Bind(Greet + """
            func Main() {
                Print(Greet("Bob", greeting: "Hi"))
            }
            """);

        var call = GreetCallInMain(program);
        Assert.Equal(2, call.Arguments.Count);
        Assert.False(call.UsesDefaults);
    }

    [Fact]
    public void CallOmittingAParameterWithoutADefault_IsStillReported()
    {
        var d = AssertSingleError("""
            func F(a: Int, b: Int, c: Int = 3): Int = a + b + c
            func Main() {
                F(1)
            }
            """, DiagnosticDescriptors.Binder.MissingArgument, ")");

        Assert.Equal("No argument for parameter 'b' of 'F'", d.Message);
    }
}

using Silk.Compiler.Analysis;
using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lowering;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Binding after syntax errors. The parser already reported its error nodes, so binding
/// them reports nothing more. One rule decides what they contribute: an abandoned
/// construct that reached a declared name still declares it, typed <c>Error</c>;
/// everything else from it contributes nothing.
/// </summary>
public sealed class BinderErrorSyntaxTests
{
    // ---- What an abandoned construct contributes ----

    [Fact]
    public void AbandonedStatement_AddsNoDiagnostic()
    {
        AssertOnlySyntaxErrors("""
            func Main() {
                Print(1 +)
            }
            """);
    }

    [Fact]
    public void AbandonedStatement_BindsAsAnErrorExpression()
    {
        var (program, _) = BindWithSyntaxErrors("""
            func Main() {
                Print(1 +)
            }
            """);

        var statement = Assert.IsType<BoundExpressionStatement>(Assert.Single(program.MainFunction!.Body.Statements));
        Assert.IsType<BoundErrorExpression>(statement.Expression);
        Assert.Same(TypeSymbol.Error, statement.Expression.Type);
    }

    [Theory]
    [InlineData("func F(: Int) { }\nfunc Main() { }")]
    [InlineData("func () { }\nfunc Main() { }")]
    [InlineData("import\nfunc Main() { }")]
    public void AbandonedTopLevelConstruct_AddsNoDiagnostic(string source)
    {
        AssertOnlySyntaxErrors(source);
    }

    [Fact]
    public void AbandonedLocal_DeclaresItsNameTypedError()
    {
        var (program, _) = BindWithSyntaxErrors("""
            func Main() {
                let x = )
            }
            """);

        var declaration = Assert.IsType<BoundVariableDeclaration>(Assert.Single(program.MainFunction!.Body.Statements));
        Assert.Equal("x", declaration.Variable.Name);
        Assert.Same(TypeSymbol.Error, declaration.Variable.Type);
        Assert.False(declaration.Variable.IsMutable);
    }

    [Theory]
    [InlineData("let x = )\nPrint(x)")]
    [InlineData("let x: = 1\nPrint(x + 1)")]
    [InlineData("var x = )\nx = 1\nPrint(x + 1)")]
    // A local function the parser abandoned declares its name too.
    [InlineData("func g( { }\ng(1)")]
    public void UseOfAbandonedLocal_AddsNoDiagnostic(string body)
    {
        AssertOnlySyntaxErrors($$"""
            func Main() {
            {{body}}
            }
            """);
    }

    [Theory]
    [InlineData("let x = )")]
    [InlineData("var x = )")]
    public void UseOfAbandonedTopLevelVariable_AddsNoDiagnostic(string declaration)
    {
        AssertOnlySyntaxErrors($$"""
            {{declaration}}
            func Main() {
                Print(x)
            }
            """);
    }

    [Fact]
    public void AbandonedLet_IsDeclaredAsALet()
    {
        var (_, diagnostics) = BindWithSyntaxErrors("""
            func Main() {
                let x = )
                x = 2
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Same(DiagnosticDescriptors.Binder.CannotAssignToLet, diagnostic.Descriptor);
    }

    [Fact]
    public void AbandonedLocalWithANameInScope_DeclaresNothing()
    {
        AssertOnlySyntaxErrors("""
            func Main() {
                let x = 1
                let x = )
                Print(x + 1)
            }
            """);
    }

    [Fact]
    public void CallToAbandonedFunction_AddsNoDiagnostic()
    {
        AssertOnlySyntaxErrors("""
            func F(: Int) { }
            func Main() {
                F(1)
            }
            """);
    }

    [Fact]
    public void AbandonedFunctionNamedLikeADeclaredOne_DeclaresNothing()
    {
        var (_, diagnostics) = BindWithSyntaxErrors("""
            func F(: Int) { }
            func F() { }
            func Main() {
                F(1)
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Same(DiagnosticDescriptors.Binder.TooManyArguments, diagnostic.Descriptor);
    }

    [Fact]
    public void AbandonedExtension_DeclaresNothing()
    {
        // The identifier after 'extension' is the extended type, not a declared name.
        var (_, diagnostics) = BindWithSyntaxErrors("""
            extension Foo() { }
            func Main() {
                Foo(1)
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Same(DiagnosticDescriptors.Binder.UndefinedFunction, diagnostic.Descriptor);
    }

    [Fact]
    public void CallToUndeclaredFunction_NextToAnAbandonedOne_IsReported()
    {
        var (_, diagnostics) = BindWithSyntaxErrors("""
            func F(: Int) { }
            func Main() {
                G(1)
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Same(DiagnosticDescriptors.Binder.UndefinedFunction, diagnostic.Descriptor);
    }

    [Theory]
    [InlineData("func Main( { }")]
    [InlineData("public func Main( { }")]
    public void AbandonedMain_IsDeclared(string source)
    {
        AssertOnlySyntaxErrors(source);
    }

    [Theory]
    [InlineData("func F( { }")]
    [InlineData("func () { }")]
    [InlineData("import\nfunc F() { }")]
    [InlineData("fun Main() { }")]
    public void AbandonedConstructThatDeclaresNoMain_ReportsTheMissingMain(string source)
    {
        var (_, diagnostics) = BindWithSyntaxErrors(source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Same(DiagnosticDescriptors.Binder.MissingMainFunction, diagnostic.Descriptor);
    }

    [Fact]
    public void AbandonedDeclaration_KeepsErrorsInOtherDeclarations()
    {
        var (_, diagnostics) = BindWithSyntaxErrors("""
            func F(: Int) { }
            func Main() {
                let x: Int = "text"
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Same(DiagnosticDescriptors.Binder.TypeMismatch, diagnostic.Descriptor);
    }

    // ---- Flow analysis: an abandoned statement ends its path with an unknown outcome ----

    [Fact]
    public void AbandonedReturn_DoesNotReportAMissingReturn()
    {
        AssertOnlySyntaxErrors("""
            func F(): Int {
                return 1 +
            }
            func Main() { }
            """);
    }

    [Fact]
    public void AbandonedAssignment_DoesNotReportAnUnassignedReadAfterIt()
    {
        AssertOnlySyntaxErrors("""
            func Main() {
                var x: Int
                x = )
                Print(x)
            }
            """);
    }

    [Fact]
    public void CodeAfterAnAbandonedStatement_IsNotReportedUnreachable()
    {
        AssertOnlySyntaxErrors("""
            func Main() {
                Print(1 +)
                Print(2)
            }
            """);
    }

    [Fact]
    public void CodeAfterBranchesThatEndAbandonedOrJump_IsNotReportedUnreachable()
    {
        AssertOnlySyntaxErrors("""
            func F(c: Bool) {
                if c { Print(1 +) } else { return }
                Print(2)
            }
            func Main() { }
            """);
    }

    [Fact]
    public void UnassignedReadBeforeAnAbandonedStatement_IsReported()
    {
        var (_, diagnostics) = BindWithSyntaxErrors("""
            func Main() {
                var x: Int
                Print(x)
                x = )
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Same(DiagnosticDescriptors.Binder.UnassignedVariable, diagnostic.Descriptor);
    }

    [Fact]
    public void UnassignedReadOnAPathWithoutTheAbandonedStatement_IsReported()
    {
        var (_, diagnostics) = BindWithSyntaxErrors("""
            func F(c: Bool) {
                var x: Int
                if c { x = ) }
                Print(x)
            }
            func Main() { }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Same(DiagnosticDescriptors.Binder.UnassignedVariable, diagnostic.Descriptor);
    }

    // ---- An error expression where a value is used ----
    // The parser abandons the whole statement on an error, so these trees are built by
    // hand: the identifier ERR in the source is replaced with an error expression.

    [Theory]
    [InlineData("Print(ERR + 1)")]
    [InlineData("Print(1 + ERR)")]
    [InlineData("Print(-ERR)")]
    [InlineData("Print(!ERR)")]
    [InlineData("Print(ERR)")]
    [InlineData("Print(ERR == \"a\")")]
    [InlineData("let x: Int = ERR")]
    [InlineData("let x: String = ERR + 1")]
    [InlineData("let x = ERR")]
    [InlineData("let x = ERR\nPrint(x + 1)")]
    [InlineData("var x = ERR\nx = 2\nPrint(x)")]
    public void ErrorExpression_AsOperandArgumentOrInitializer_AddsNoDiagnostic(string body)
    {
        var program = new Binder().Bind(WithErrorExpressions($$"""
            func Main() {
            {{body}}
            }
            """));
        IEnumerable<Diagnostic> diagnostics = [.. program.Diagnostics, .. FlowAnalysis.Analyze(Lowerer.Lower(program))];

        Assert.Empty(diagnostics);
    }

    /// <summary>
    /// Parses <paramref name="source"/>, asserting the parser reports errors, and binds,
    /// lowers and flow-analyzes it; returns the binder's and flow analysis's diagnostics.
    /// </summary>
    private static (BoundProgram Program, IReadOnlyList<Diagnostic> Diagnostics) BindWithSyntaxErrors(string source)
    {
        var parser = new Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        var unit = parser.Parse();
        Assert.True(parser.Diagnostics.HasErrors);

        var program = new Binder().Bind(unit);
        return (program, [.. program.Diagnostics, .. FlowAnalysis.Analyze(Lowerer.Lower(program))]);
    }

    private static void AssertOnlySyntaxErrors(string source) => Assert.Empty(BindWithSyntaxErrors(source).Diagnostics);

    /// <summary>
    /// Parses <paramref name="source"/>, which must have no syntax errors and one function,
    /// and replaces each identifier <c>ERR</c> in its statements with an error expression.
    /// </summary>
    private static CompilationUnit WithErrorExpressions(string source)
    {
        var parser = new Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        var unit = parser.Parse();
        Assert.Empty(parser.Diagnostics);

        var function = Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
        var block = Assert.IsType<BlockFunctionBody>(function.Body).Block;
        var body = new BlockFunctionBody(new Block(block.OpenBrace, [.. block.Statements.Select(Splice)], block.CloseBrace));
        var spliced = new FunctionDeclaration(
            function.Modifiers, function.FuncKeyword, function.Name, function.TypeParameters, function.OpenParen,
            function.Parameters, function.CloseParen, function.Colon, function.ReturnType, function.Constraints, body);
        return new CompilationUnit(unit.NamespaceDirective, unit.Imports, [spliced], unit.EndOfFile);
    }

    private static Statement Splice(Statement statement) => statement switch
    {
        ExpressionStatement s => new ExpressionStatement(Splice(s.Expression), s.Semicolon),
        LocalDeclarationStatement s => new LocalDeclarationStatement(
            s.Modifiers, s.Keyword, s.Name, s.Colon, s.Type, s.EqualsToken,
            s.Initializer is null ? null : Splice(s.Initializer), s.Accessors),
        _ => statement,
    };

    private static Expression Splice(Expression expression) => expression switch
    {
        IdentifierExpression { Name: "ERR" } e => new ErrorExpression(e.Span, "Expected expression", []),
        BinaryExpression e => new BinaryExpression(Splice(e.Left), e.Operator, Splice(e.Right)),
        UnaryExpression e => new UnaryExpression(e.Kind, Splice(e.Operand), e.OperatorTokens, e.IsPostfix),
        CallExpression e => new CallExpression(
            e.Callee,
            e.OpenParen,
            new SeparatedList<Argument>(
                [.. e.Arguments.Select(a => new Argument(a.Name, a.Colon, Splice(a.Expression)))],
                e.Arguments.Separators),
            e.CloseParen,
            e.TrailingLambda),
        _ => expression,
    };
}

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
using Silk.Testing;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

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
        var (program, _) = AnalyzeWithSyntaxErrors("""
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
        var (program, _) = AnalyzeWithSyntaxErrors("""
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
    // So does one after a modifier that belongs only on a parameter.
    [InlineData("ref var x: Int = 1\nx = 2\nPrint(x + 1)")]
    [InlineData("vararg let x = 1\nPrint(x)")]
    [InlineData("private ref let x = 1\nPrint(x)")]
    [InlineData("ref func g() { }\ng()")]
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

    [Theory]
    [InlineData("let x Int = 1")]
    [InlineData("var x: Int { return 1 }")]
    [InlineData("let x: Int = \"a\" 5")]
    [InlineData("func x() -> Int { return 1 }")]
    [InlineData("let x init = 1")]
    public void UnexpectedTextAfterALocalDeclaration_AbandonsIt(string declaration)
        => AssertOnlySyntaxErrors($"func Main() {{\n{declaration}\nPrint(x)\n}}");

    [Theory]
    [InlineData("let x: Int = \"a\" let y = 1")]
    [InlineData("let y = 1\nlet x: Int = \"a\"")]
    public void DeclarationAfterALocalOnItsLine_LeavesTheLocalBound(string declarations)
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors($"func Main() {{\n{declarations}\nPrint(y)\nlet )\n}}");

        Assert.Same(DiagnosticDescriptors.Binder.TypeMismatch, Assert.Single(diagnostics).Descriptor);
    }

    [Fact]
    public void AbandonedLetWithoutAValue_CanBeAssigned()
        => AssertOnlySyntaxErrors("func Main() {\nlet x: Int 1\nx = 2\nlet y: )\ny = 2\n}");

    [Fact]
    public void AbandonedLet_IsDeclaredAsALet()
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors("""
            func Main() {
                let x = )
                x = 2
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Same(DiagnosticDescriptors.Binder.CannotAssignToLet, diagnostic.Descriptor);
    }

    [Theory]
    [InlineData("func Total: Int = 1", "Total = 2")]
    [InlineData("func Total: Int = 1", "Total += 2")]
    [InlineData("func Total: Int = 1", "Total++")]
    [InlineData("func Total: Int = 1", "let n: Int = --Total")]
    [InlineData("", "func total: Int = 1\ntotal = 2")]
    public void AssignmentToTheNameOfAnAbandonedFunction_AddsNoDiagnostic(string declaration, string body)
    {
        // It may have been meant as a 'var'.
        AssertOnlySyntaxErrors($"{declaration}\nfunc Main() {{\n{body}\n)\n}}");
        AssertOnlySyntaxErrors($"{declaration}\nclass A {{\ninit {{\n{body}\n)\n}}\n}}\nfunc Main() {{ }}");
    }

    [Theory]
    [InlineData("let Total: Int { get { n = 1 } }")]
    [InlineData("let Total(n: Int = 1)")]
    [InlineData("let Total[n = 1]: Int")]
    [InlineData("let Total: Int get() = 1 )")]
    [InlineData("let Total: Int\nprivate set(v) = 1 )")]
    [InlineData("let Total: Int get = 1")]
    [InlineData("let Total: Int\nset = 1")]
    public void AbandonedLetWithAnEqualsSignOnlyInBracketsOrAnAccessor_HasNoValue(string declaration)
        => AssertOnlySyntaxErrors($"{declaration}\nfunc Main() {{ Total = 2 }}");

    [Theory]
    [InlineData("let Total Int = (1)")]
    [InlineData("let Total: Int) = 1")]
    [InlineData("let Total: Int = 1 get() = field )")]
    [InlineData("let Total get = 1")]
    [InlineData("let Total: get) = 1")]
    public void AbandonedTopLevelLetWithAValue_CannotBeAssigned(string declaration)
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors($"{declaration}\nfunc Main() {{ Total = 2 }}");

        Assert.Same(DiagnosticDescriptors.Binder.CannotAssignToLet, Assert.Single(diagnostics).Descriptor);
    }

    // ---- An abandoned declaration named 'field' ----

    [Theory]
    [InlineData("let field x = 1")]
    [InlineData("var field x = 1")]
    [InlineData("func field x() { }")]
    [InlineData("func field: Int = 1")]
    [InlineData("let field: = 1")]
    public void FieldInAnAccessor_IsTheBackingField_BesideAnAbandonedDeclarationOfThatName(string abandoned)
    {
        const string Valid = "var X: Int = 1 get() = field set(v) { field = v }";
        const string Invalid = "var X: Int = 1 set(v) { field = \"a\" }";
        AssertOnlySyntaxErrors($"{abandoned}\nclass A {{ {Valid} }}\nfunc Main() {{ }}");
        AssertOnlySyntaxErrors($"{abandoned}\n{Valid}\nfunc Main() {{ }}");
        AssertOnlySyntaxErrors($"class A {{\n{abandoned}\n{Valid}\n}}\nfunc Main() {{ }}");

        // It has the type of the property, not that of the abandoned declaration.
        AssertTypeMismatch($"{abandoned}\nclass A {{ {Invalid} }}\nfunc Main() {{ }}");
        AssertTypeMismatch($"class A {{\n{abandoned}\n{Invalid}\n}}\nfunc Main() {{ }}");

        static void AssertTypeMismatch(string source)
            => Assert.Same(DiagnosticDescriptors.Binder.TypeMismatch, Assert.Single(AnalyzeWithSyntaxErrors(source).Diagnostics).Descriptor);
    }

    [Theory]
    [InlineData("let field = )\nfield = v")]
    [InlineData("let field = )\nif true { field = v }")]
    [InlineData("func field x() { }\nfield = \"a\"")]
    public void AbandonedLocalNamedFieldInAnAccessor_CanBeAssigned(string body)
    {
        // Nothing can have the name there, as for a local that is not broken.
        AssertOnlySyntaxErrors($"class A {{\nvar X: Int = 1 set(v) {{\n{body}\n}}\n}}\nfunc Main() {{ }}");
    }

    [Theory]
    [InlineData("var X: Int get() {\nlet field = )\nreturn field\n}")]
    [InlineData("var X: Int get() {\nfunc field x() { }\nreturn field\n}")]
    [InlineData("var X: Int get() {\nfor field in ) { }\nreturn field\n}")]
    [InlineData("var X: Int set(v) {\nlet field = )\nfield = v\n}")]
    public void AbandonedLocalNamedFieldInAnAccessor_LeavesUnknownHowThePropertyGetsItsValue(string property)
    {
        AssertOnlySyntaxErrors($"class A {{\n{property}\n}}\nfunc Main() {{ }}");
        AssertOnlySyntaxErrors($"{property}\nfunc Main() {{ }}");
    }

    [Theory]
    [InlineData("get() {\nlet field = )\nreturn field\n}")]
    [InlineData("get() {\nfor field in ) { }\nreturn field\n}")]
    [InlineData("get() = other set(v) {\nlet field = )\nfield = v\n}")]
    public void AbandonedLocalNamedFieldInAnAccessor_LeavesUnknownWhetherAStructHoldsTheValue(string accessors)
    {
        AssertOnlySyntaxErrors($"struct S(let A: Int) {{\nvar X: S {accessors.Replace("other", "S(1)", StringComparison.Ordinal)}\n}}\nfunc Main() {{ }}");
        AssertOnlySyntaxErrors($"struct S {{\nvar X = [1] {accessors.Replace("other", "[2]", StringComparison.Ordinal)}\n}}\nfunc Main() {{ }}");
    }

    [Fact]
    public void FieldUsedInOneAccessor_BesideAnAbandonedLocalOfThatNameInTheOther_IsTheBackingField()
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors(
            "struct S(let A: Int) {\nvar X: S get() = field set(v) {\nlet field = )\n}\n}\nfunc Main() { }");

        Assert.Same(DiagnosticDescriptors.Binder.StructContainsItself, Assert.Single(diagnostics).Descriptor);
    }

    [Theory]
    [InlineData("class A { func field( { }")]
    [InlineData("func field x() { }\nclass A {")]
    public void CallOfFieldInAnAccessor_BesideAnAbandonedFunctionOfThatName_IsReported(string start)
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors($"{start}\nvar X: Int = 1 get() = field()\n}}\nfunc Main() {{ }}");

        Assert.Same(DiagnosticDescriptors.Binder.NotCallable, Assert.Single(diagnostics).Descriptor);
    }

    [Theory]
    [InlineData("let field = )")]
    [InlineData("for field in ) { }")]
    [InlineData("let y = other.field )")]
    [InlineData("return field + )")]
    public void FieldOnlyInAnAbandonedStatement_LeavesUnknownWhetherThePropertyIsStored(string statement)
        => AssertOnlySyntaxErrors($$"""
            class A(let other: B) {
                var X: Int get() {
                    {{statement}}
                    return 1
                }
                func F() { X = 2 }
            }
            struct S(let other: B) {
                var X: S get() {
                    {{statement}}
                    return S(B(1))
                }
                var Items = [1] get() {
                    {{statement}}
                    return [2]
                }
            }
            class B(let field: Int)
            var Y: Int get() {
                {{statement}}
                return 1
            }
            func Main() { }
            """);

    [Fact]
    public void FieldInAnAbandonedStatement_LeavesAStoredPropertyToBeAssigned()
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors("""
            class A {
                var X: Int get() {
                    let y = field )
                    return field
                }
            }
            func Main() { }
            """);

        Assert.Same(DiagnosticDescriptors.Binder.PropertyNotInitialized, Assert.Single(diagnostics).Descriptor);
    }

    // ---- An abandoned member with the name of a property ----

    [Theory]
    [InlineData("func Up( { }")]
    [InlineData("let Up String = \"a\"")]
    public void PropertyNamedLikeAnAbandonedMember_NeedsNoAssignment(string abandoned)
    {
        // The assignment may mean the abandoned one.
        foreach (var assignment in new[] { "Up = \"a\"", "self.Up = \"a\"", "Up = \"a\"\nF()\nPrint(Up)", "if true { (self).Up = \"a\" }" })
        {
            foreach (var keyword in new[] { "class", "struct" })
            {
                AssertOnlySyntaxErrors($"{keyword} P {{\nlet Up: String\n{abandoned}\ninit {{\n{assignment}\n}}\nfunc F() {{ }}\n}}\nfunc Main() {{ }}");
                AssertOnlySyntaxErrors($"{keyword} P {{\n{abandoned}\nvar Up: String\ninit(n: Int) {{\n{assignment}\n}}\nfunc F() {{ }}\n}}\nfunc Main() {{ }}");
            }
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("init { }")]
    [InlineData("init { Other().Up = \"a\" }")]
    [InlineData("init { Up += \"a\" }")]
    [InlineData("func F() { Up = \"a\" }")]
    public void PropertyNamedLikeAnAbandonedMember_ThatNoConstructionCodeAssigns_IsReported(string member)
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors(
            $"class P {{\nlet Up: String\nfunc Up( {{ }}\n{member}\n}}\nclass Other {{ var Up: String = \"a\" }}\nfunc Main() {{ }}");

        Assert.Same(DiagnosticDescriptors.Binder.PropertyNotInitialized, Assert.Single(diagnostics).Descriptor);
    }

    [Fact]
    public void PropertyNamedLikeAMemberThatIsNotSupported_NeedsNoAssignment()
        => AssertErrors(
            "class P {\nlet Up: String\nfunc Up<T>(x: Int) { }\ninit { Up = \"a\" }\n}\nfunc Main() { }",
            "SILK2015 3:8: A generic method is not yet supported by the compiler");

    [Fact]
    public void PropertyBesideAnAbandonedMemberOfAnotherName_MustBeAssigned()
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors("""
            class P {
                let Up: String
                let Down: String
                func Up( { }
                init { Up = "a" }
            }
            func Main() { }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Same(DiagnosticDescriptors.Binder.PropertyNotInitialized, diagnostic.Descriptor);
        Assert.Contains("'Down'", diagnostic.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("func F() { N = \"b\" }")]
    [InlineData("func F() { self.N = \"b\" }")]
    [InlineData("func F(): Int = N")]
    [InlineData("init() {\nself.init(\"a\")\nN = \"b\"\n}")]
    public void UseOfAConstructorPropertyNamedLikeAnAbandonedMember_AddsNoDiagnostic(string member)
        => AssertOnlySyntaxErrors($"class P(let N: String) {{\nvar N String = \"a\"\n{member}\n}}\nfunc Main() {{ }}");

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
    public void CallOfADeclaredFunctionNamedLikeAnAbandonedOne_AddsNoDiagnostic()
    {
        // The call may mean the abandoned one, as a call of a method does.
        AssertOnlySyntaxErrors("""
            func F(: Int) { }
            func F() { }
            func Main() {
                F(1)
            }
            """);
    }

    [Fact]
    public void AbandonedExtension_DeclaresNothing()
    {
        // The identifier after 'extension' is the extended type, not a declared name.
        var (_, diagnostics) = AnalyzeWithSyntaxErrors("""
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
        var (_, diagnostics) = AnalyzeWithSyntaxErrors("""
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
    [InlineData("import func Main() { }")]
    [InlineData("func Main() 5")]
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
        var (_, diagnostics) = AnalyzeWithSyntaxErrors(source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Same(DiagnosticDescriptors.Binder.MissingMainFunction, diagnostic.Descriptor);
    }

    [Theory]
    [InlineData("class A {\n    func F() {\n        Print(1)\n}\nfunc Main() { }")]
    [InlineData("func F() {\n    Print(1)\nfunc Main() { }")]
    [InlineData("func F() {\n    let x =")]
    [InlineData("class A(x: Int {\n    func F() { }\nfunc Main() { }")]
    [InlineData("func F() {\n    Print({ 1)\n}\nfunc Main() { }")]
    [InlineData("func Main(x: Int) { }\nclass A {\nfunc Main() { }")] // The one in A may be the entry point.
    public void FileThatEndsInAnUnclosedBody_ReportsNoMissingMain(string source) => AssertOnlySyntaxErrors(source);

    [Theory]
    [InlineData("class A {\n    func F() { let }\n}")]
    [InlineData("class A { }\nfunc F(")]
    [InlineData("class A(\"${G {\"")] // The '{' is in the string.
    public void AbandonedConstructAtTheEndOfTheFile_WithoutAnUnclosedBody_ReportsTheMissingMain(string source)
        => Assert.Same(
            DiagnosticDescriptors.Binder.MissingMainFunction,
            Assert.Single(AnalyzeWithSyntaxErrors(source).Diagnostics).Descriptor);

    [Theory]
    [InlineData("func Main(x: Int): Int = x")]
    [InlineData("func Main(x: Int): String = \"a\"\nfunc Main(x: String) { }")]
    [InlineData("let Main: Int = 1")]
    public void DeclarationNamedLikeAnAbandonedMain_IsNotCheckedAsTheEntryPoint(string other)
    {
        // The abandoned Main may be the entry point.
        AssertOnlySyntaxErrors($"func Main() -> Int {{ return 0 }}\n{other}");
        AssertOnlySyntaxErrors($"{other}\nfunc Main() 5");
    }

    [Theory]
    [InlineData("func Main(x: Int) -> Int { return x }\nfunc Main(): String = \"a\"", "SILK2019")]
    [InlineData("func F( { }\nfunc Main(x: Int) { }", "SILK2018")]
    [InlineData("let Main Int = 1\nfunc Main(x: Int) { }", "SILK2018")]
    public void EntryPointBesideAnAbandonedDeclaration_IsCheckedWhenItIsKnown(string source, string error)
        => Assert.Equal(error, Assert.Single(AnalyzeWithSyntaxErrors(source).Diagnostics).Descriptor.Id);

    [Fact]
    public void AbandonedDeclaration_KeepsErrorsInOtherDeclarations()
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors("""
            func F(: Int) { }
            func Main() {
                let x: Int = "text"
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Same(DiagnosticDescriptors.Binder.TypeMismatch, diagnostic.Descriptor);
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
        var program = new Binder(TestReferences.Core).Bind(WithErrorExpressions($$"""
            func Main() {
            {{body}}
            }
            """));
        IEnumerable<Diagnostic> diagnostics = [.. program.Diagnostics, .. FlowAnalysis.Analyze(Lowerer.Lower(program))];

        Assert.Empty(diagnostics);
    }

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
        var body = new BlockFunctionBody(new Block(block.OpenBrace, [.. block.Statements.Select(Splice)], block.Semicolons, block.CloseBrace));
        var spliced = new FunctionDeclaration(
            function.Modifiers, function.FuncKeyword, function.Name, function.TypeParameters, function.OpenParen,
            function.Parameters, function.CloseParen, function.Colon, function.ReturnType, function.Constraints, body);
        return new CompilationUnit(unit.Source, unit.NamespaceDirective, unit.Imports, unit.Semicolons, [spliced], unit.EndOfFile);
    }

    private static Statement Splice(Statement statement) => statement switch
    {
        ExpressionStatement s => new ExpressionStatement(Splice(s.Expression), s.Semicolon),
        LocalDeclarationStatement s => new LocalDeclarationStatement(
            s.Modifiers, s.Keyword, s.Name, s.Colon, s.Type, s.EqualsToken,
            s.Initializer is null ? null : Splice(s.Initializer), s.ByKeyword, s.DelegateTarget, s.Accessors),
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
                [.. e.Arguments.Select(a => new Argument(a.Name, a.Colon, a.Ampersand, Splice(a.Expression)))],
                e.Arguments.Separators),
            e.CloseParen,
            e.TrailingLambda),
        _ => expression,
    };
}

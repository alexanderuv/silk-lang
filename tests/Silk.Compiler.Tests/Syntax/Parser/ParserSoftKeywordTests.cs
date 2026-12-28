using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;
using Silk.Testing;
using static Silk.Compiler.Tests.Helpers.ParserTestHelper;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// A soft keyword is a keyword only in its own context (appendix B): anywhere else it
/// stands wherever the grammar takes an <c>IDENTIFIER</c>.
/// </summary>
public sealed class ParserSoftKeywordTests
{
    public static TheoryData<string> SoftKeywords => ["by", "extension", "field", "infix", "it", "vararg"];

    private static CompilationUnit Parse(string source)
    {
        var text = SourceText.From(source);
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(text));
        var unit = parser.Parse();
        Assert.Empty(parser.Diagnostics);
        TokenOwnership.AssertEveryTokenHasOneOwner(text, unit);
        return unit;
    }

    private static T ParseDeclaration<T>(string source)
        where T : Declaration
        => Assert.IsType<T>(Assert.Single(Parse(source).Declarations));

    private static Expression ParseOnlyExpression(string source)
        => Assert.IsType<ExpressionStatement>(ParseStatement(source)).Expression;

    private static void AssertName(string expected, SyntaxNode node)
        => Assert.Equal(expected, Assert.IsType<IdentifierExpression>(node).Name);

    private static void AssertType(string expected, TypeSyntax? type)
        => Assert.Equal(expected, Assert.IsType<SimpleTypeSyntax>(type).Name.Value);

    [Theory]
    [MemberData(nameof(SoftKeywords))]
    public void Directives_TakeItAsAName(string keyword)
    {
        var unit = Parse($"namespace {keyword}.{keyword}\nimport {keyword}\nimport A.{keyword}\n");

        Assert.Equal($"{keyword}.{keyword}", unit.NamespaceDirective?.Name.FullName);
        Assert.Equal([keyword, $"A.{keyword}"], unit.Imports.Select(import => import.Name.FullName));
    }

    [Theory]
    [MemberData(nameof(SoftKeywords))]
    public void Function_TakesItAsEveryName(string keyword)
    {
        var function = ParseDeclaration<FunctionDeclaration>(
            $"func {keyword}<{keyword}>({keyword}: {keyword}, b: ref A.{keyword} = {keyword}): {keyword}? where {keyword}: {keyword} = {keyword}");

        Assert.Equal(keyword, function.Name.Value);
        Assert.Equal(keyword, Assert.Single(function.TypeParameters?.Parameters ?? []).Name.Value);
        var first = function.Parameters[0];
        Assert.Null(first.VarargModifier);
        Assert.Equal(keyword, first.Name.Value);
        AssertType(keyword, first.Type);
        var second = function.Parameters[1];
        AssertType(keyword, Assert.IsType<QualifiedTypeSyntax>(second.Type).Right);
        AssertName(keyword, Assert.IsAssignableFrom<Expression>(second.DefaultValue));
        AssertType(keyword, Assert.IsType<NullableTypeSyntax>(function.ReturnType).ElementType);
        Assert.Equal(keyword, Assert.Single(Assert.Single(function.Constraints).Constraints).TypeParameter.Value);
        AssertName(keyword, Assert.IsType<ExpressionFunctionBody>(function.Body).Expression);
    }

    [Theory]
    [MemberData(nameof(SoftKeywords))]
    public void Types_TakeItAsAName(string keyword)
    {
        var unit = Parse($$"""
            class {{keyword}}
            struct {{keyword}}
            interface {{keyword}}
            object {{keyword}}
            enum {{keyword}} { {{keyword}}, B }
            """);

        Assert.Collection(
            unit.Declarations,
            d => Assert.Equal(keyword, Assert.IsType<ClassDeclaration>(d).Name.Value),
            d => Assert.Equal(keyword, Assert.IsType<StructDeclaration>(d).Name.Value),
            d => Assert.Equal(keyword, Assert.IsType<InterfaceDeclaration>(d).Name.Value),
            d => Assert.Equal(keyword, Assert.IsType<ObjectDeclaration>(d).Name.Value),
            d =>
            {
                var type = Assert.IsType<EnumDeclaration>(d);
                Assert.Equal(keyword, type.Name.Value);
                Assert.Equal(keyword, type.Members[0].Name.Value);
            });
    }

    [Theory]
    [MemberData(nameof(SoftKeywords))]
    public void Members_TakeItAsAName(string keyword)
    {
        var type = ParseDeclaration<ClassDeclaration>(
            $$"""
            class C({{keyword}}: Int, private {{keyword}}: Int, let {{keyword}}: Int, vararg {{keyword}}: Int) : {{keyword}} {
                let {{keyword}} = {{keyword}}
                func {{keyword}}() { }
            }
            """);

        var parameters = type.PrimaryConstructor?.Parameters ?? [];
        Assert.All(parameters, parameter => Assert.Equal(keyword, parameter.Name.Value));
        Assert.Equal([0, 1, 0, 0], parameters.Select(parameter => parameter.Modifiers.Length));
        Assert.Equal([false, false, false, true], parameters.Select(parameter => parameter.VarargModifier is not null));
        AssertType(keyword, Assert.IsType<InterfaceDelegation>(Assert.Single(type.DelegationSpecifiers)).Type);
        var property = Assert.IsType<PropertyDeclaration>(type.Members[0]);
        Assert.Equal(keyword, property.Name.Value);
        AssertName(keyword, Assert.IsAssignableFrom<Expression>(property.Initializer));
        Assert.Equal(keyword, Assert.IsType<FunctionDeclaration>(type.Members[1]).Name.Value);
    }

    [Theory]
    [MemberData(nameof(SoftKeywords))]
    public void Locals_TakeItAsAName(string keyword)
    {
        Assert.Equal(keyword, Assert.IsType<LocalDeclarationStatement>(ParseStatement($"let {keyword} = 1")).Name.Value);
        Assert.Equal(keyword, Assert.IsType<LocalDeclarationStatement>(ParseStatement($"var {keyword}: Int")).Name.Value);

        var loop = Assert.IsType<ForStatement>(ParseStatement($"for {keyword} in {keyword} {{ }}"));
        Assert.Equal(keyword, loop.Variable.Value);
        AssertName(keyword, loop.Iterable);

        var destructuring = Assert.IsType<ForStatement>(ParseStatement($"for ({keyword}, {keyword}) in x {{ }}"));
        Assert.Equal([keyword, keyword], destructuring.Destructuring?.Names.Select(name => name.Value) ?? []);

        var attempt = Assert.IsType<TryExpression>(ParseOnlyExpression($"try {{ }} catch {keyword}: {keyword} {{ }}"));
        var clause = Assert.Single(attempt.CatchClauses);
        Assert.Equal(keyword, clause.Name?.Value);
        AssertType(keyword, clause.ExceptionType);
    }

    [Theory]
    [MemberData(nameof(SoftKeywords))]
    public void Lambda_DeclaresItAsAParameter(string keyword)
    {
        foreach (var parameters in new[] { keyword, $"{keyword}, x", $"{keyword}: {keyword}" })
        {
            var lambda = Assert.IsType<LambdaExpression>(ParseExpression($"{{ {parameters} -> {keyword} }}", out var diagnostics));

            Assert.Empty(diagnostics);
            Assert.Equal(keyword, lambda.Parameters[0].Name.Value);
            AssertName(keyword, Assert.IsType<ExpressionStatement>(Assert.Single(lambda.Statements)).Expression);
        }
    }

    [Theory]
    [MemberData(nameof(SoftKeywords))]
    public void Expressions_TakeItAsAName(string keyword)
    {
        var binary = Assert.IsType<BinaryExpression>(ParseExpression($"-{keyword} + {keyword}", out var diagnostics));
        Assert.Empty(diagnostics);
        AssertName(keyword, Assert.IsType<UnaryExpression>(binary.Left).Operand);
        AssertName(keyword, binary.Right);

        var ternary = Assert.IsType<TernaryExpression>(ParseExpression($"{keyword} ? {keyword} : {keyword}", out diagnostics));
        Assert.Empty(diagnostics);
        Assert.All([ternary.Condition, ternary.WhenTrue, ternary.WhenFalse], branch => AssertName(keyword, branch));

        AssertType(keyword, Assert.IsType<IsExpression>(ParseExpression($"x is {keyword}", out diagnostics)).Type);
        Assert.Empty(diagnostics);

        AssertType(keyword, Assert.IsType<KeyPathExpression>(ParseExpression($"\\{keyword}.{keyword}", out diagnostics)).Type);
        Assert.Empty(diagnostics);

        var text = Assert.IsType<InterpolatedStringExpression>(ParseExpression($"\"${keyword}${{{keyword}}}\"", out diagnostics));
        Assert.Empty(diagnostics);
        Assert.All(text.Parts, part => AssertName(keyword, Assert.IsType<InterpolatedStringInterpolation>(part).Expression));
    }

    [Theory]
    [MemberData(nameof(SoftKeywords))]
    public void NamedArgument_TakesItAsAName(string keyword)
    {
        var call = Assert.IsType<CallExpression>(ParseExpression($"F({keyword}: {keyword}, {keyword})", out var diagnostics));

        Assert.Empty(diagnostics);
        Assert.Equal(keyword, call.Arguments[0].Name?.Value);
        AssertName(keyword, call.Arguments[0].Expression);
        Assert.Null(call.Arguments[1].Name);
        AssertName(keyword, call.Arguments[1].Expression);
    }

    [Theory]
    [MemberData(nameof(SoftKeywords))]
    public void Label_TakesItAsAName(string keyword)
    {
        var loop = Assert.IsType<WhileStatement>(ParseStatement(
            $"{keyword}@ while true {{\nbreak@{keyword}\ncontinue@{keyword}\nreturn@{keyword} 1\n}}"));

        Assert.Equal(keyword, loop.Label?.Value);
        Assert.Collection(
            loop.Body.Statements.Select(statement => Assert.IsType<ExpressionStatement>(statement).Expression),
            e => Assert.Equal(keyword, Assert.IsType<BreakExpression>(e).Label?.Value),
            e => Assert.Equal(keyword, Assert.IsType<ContinueExpression>(e).Label?.Value),
            e => Assert.Equal(keyword, Assert.IsType<ReturnExpression>(e).Label?.Value));
    }

    [Theory]
    [MemberData(nameof(SoftKeywords))]
    public void Statement_StartingWithItAsAName_IsNoDeclaration(string keyword)
    {
        var assignment = Assert.IsType<AssignmentStatement>(ParseStatement($"{keyword} = 1"));
        AssertName(keyword, assignment.Target);
        Assert.IsType<AssignmentStatement>(ParseStatement($"{keyword}.x += 1"));
        Assert.IsType<AssignmentStatement>(ParseStatement($"{keyword}[0] = 1"));

        AssertName(keyword, ParseOnlyExpression(keyword));
        AssertName(keyword, Assert.IsType<CallExpression>(ParseOnlyExpression($"{keyword}(2)")).Callee);
        AssertName(keyword, Assert.IsType<MemberAccessExpression>(ParseOnlyExpression($"{keyword}.{keyword}")).Target);
        AssertName(keyword, Assert.IsType<UnaryExpression>(ParseOnlyExpression($"{keyword}++")).Operand);
        AssertName(keyword, Assert.IsType<BinaryExpression>(ParseOnlyExpression($"{keyword} < x")).Left);
        AssertName(keyword, Assert.IsType<IsExpression>(ParseOnlyExpression($"{keyword} is Int")).Expression);
    }

    [Theory]
    [MemberData(nameof(SoftKeywords))]
    public void Name_EndsItsStatementAtTheEndOfItsLine(string keyword)
    {
        var block = ParseBlock($"{keyword}\nfoo()\n{keyword}\nlet x = {keyword}\n{keyword} = 1", out var diagnostics);

        Assert.Empty(diagnostics);
        Assert.Collection(
            block.Statements,
            s => AssertName(keyword, Assert.IsType<ExpressionStatement>(s).Expression),
            s => Assert.IsType<CallExpression>(Assert.IsType<ExpressionStatement>(s).Expression),
            s => AssertName(keyword, Assert.IsType<ExpressionStatement>(s).Expression),
            s => Assert.Empty(Assert.IsType<LocalDeclarationStatement>(s).Modifiers),
            s => Assert.IsType<AssignmentStatement>(s));
    }

    [Theory]
    [MemberData(nameof(SoftKeywords))]
    public void WhenEntry_TakesItAsAName(string keyword)
    {
        var when = Assert.IsType<WhenExpression>(ParseOnlyExpression(
            $"when {keyword} {{\n{keyword} -> {keyword}\n{keyword}, x -> {keyword} = 1\nelse -> {keyword}\n}}"));

        AssertName(keyword, Assert.IsAssignableFrom<Expression>(when.Subject));
        AssertName(keyword, when.Entries[0].Body);
        AssertName(keyword, Assert.IsType<ExpressionWhenCondition>(when.Entries[1].Conditions[0]).Expression);
        Assert.IsType<AssignmentStatement>(when.Entries[1].Body);
        AssertName(keyword, when.Entries[2].Body);
    }

    [Theory]
    [MemberData(nameof(SoftKeywords))]
    public void FailedLocal_StillDeclaresIt(string keyword)
    {
        var block = ParseBlock($"let {keyword} = )", out var diagnostics);

        Assert.Single(diagnostics);
        var error = Assert.IsType<ErrorExpression>(Assert.IsType<ExpressionStatement>(Assert.Single(block.Statements)).Expression);
        Assert.Equal(keyword, error.Declaration?.Name?.Value);
    }

    [Fact]
    public void By_AfterABaseType_StartsADelegation()
    {
        var type = ParseDeclaration<ClassDeclaration>("class by(let by: by) : by by by { }");

        var delegation = Assert.IsType<InterfaceDelegation>(Assert.Single(type.DelegationSpecifiers));
        AssertType("by", delegation.Type);
        Assert.Equal(TokenKind.ByKeyword, delegation.ByKeyword?.Kind);
        AssertName("by", Assert.IsAssignableFrom<Expression>(delegation.DelegateTarget));
    }

    [Theory]
    [InlineData("class C :\n    extension by e { }")]
    [InlineData("class C : A,\n    extension by e { }")]
    [InlineData("class C : A,\n    extension\n    by e { }")]
    [InlineData("class C : A,\n    extension<Int> by e { }")]
    [InlineData("class C : A,\n    extension<Int, List<Int>> by e { }")]
    public void By_AfterABaseTypeNamedExtension_StartsADelegation(string source)
    {
        var delegation = Assert.IsType<InterfaceDelegation>(ParseDeclaration<ClassDeclaration>(source).DelegationSpecifiers[^1]);

        AssertType("extension", delegation.Type);
        Assert.Equal(TokenKind.ByKeyword, delegation.ByKeyword?.Kind);
        AssertName("e", Assert.IsAssignableFrom<Expression>(delegation.DelegateTarget));
    }

    [Fact]
    public void By_AfterAPropertysTypeNamedExtension_StartsADelegation()
    {
        var property = ParseDeclaration<PropertyDeclaration>("let x:\n    extension by e");

        AssertType("extension", property.Type);
        AssertName("e", Assert.IsAssignableFrom<Expression>(property.DelegateTarget));
    }

    /// <summary>
    /// After a base type of a class or object, or after a property's type, a <c>by</c>
    /// delegates, also on the next line (<see cref="ParserDeclarationHeaderTests"/>). After
    /// anything else, a base type with constructor arguments included, it is a name.
    /// </summary>
    [Theory]
    [InlineData("foo()")]
    [InlineData("class C")]
    [InlineData("class C : I { }")]
    [InlineData("class C : B(1)")]
    [InlineData("class C : I by x")]
    [InlineData("class C : I where T : J")]
    [InlineData("class C : I;")]
    [InlineData("object O : I;")]
    [InlineData("struct S : I")]
    [InlineData("struct S : I, J")]
    [InlineData("interface I : J")]
    [InlineData("extension Foo : I { }")]
    [InlineData("enum E : Int { A }")]
    [InlineData("func F(): Int")]
    [InlineData("var x")]
    [InlineData("let x = 1")]
    [InlineData("let x: Int = 1")]
    [InlineData("let x: Int by e")]
    [InlineData("let x: Int;")]
    public void By_AfterAnythingElse_IsAName(string statement)
    {
        foreach (var next in new[] { "by = 2", "by(2)", "by.x = 2" })
        {
            var block = ParseBlock($"{statement}\n{next}", out var diagnostics);

            Assert.Empty(diagnostics);
            Assert.Equal(2, block.Statements.Length);
            var expression = block.Statements[1] is AssignmentStatement assignment
                ? assignment.Target
                : Assert.IsType<CallExpression>(Assert.IsType<ExpressionStatement>(block.Statements[1]).Expression).Callee;
            AssertName("by", expression is MemberAccessExpression member ? member.Target : expression);
        }
    }

    [Theory]
    [InlineData("class C : I")]
    [InlineData("object O : A, I")]
    [InlineData("let x: Int")]
    [InlineData("var x: Int?")]
    public void By_AsANameAfterABaseTypeOrAPropertysType_NeedsBackticks(string declaration)
    {
        var escaped = ParseBlock($"{declaration}\n`by` = 2", out var diagnostics);
        Assert.Empty(diagnostics);
        AssertName("by", Assert.IsType<AssignmentStatement>(escaped.Statements[1]).Target);

        var delegating = ParseBlock($"{declaration}\nby = 2\nfoo()", out diagnostics);
        Assert.Equal("Unexpected '='", Assert.Single(diagnostics).Message);
        Assert.Equal(2, delegating.Statements.Length);
    }

    [Theory]
    [InlineData("extension Foo { }", "Foo")]
    [InlineData("extension extension { }", "extension")]
    [InlineData("extension by : Comparable { }", "by")]
    public void Extension_BeforeAType_StartsAnExtension(string source, string extended)
    {
        AssertType(extended, ParseDeclaration<ExtensionDeclaration>(source).ExtendedType);

        var statement = Assert.IsType<DeclarationStatement>(ParseStatement(source));
        AssertType(extended, Assert.IsType<ExtensionDeclaration>(statement.Declaration).ExtendedType);
    }

    // Type parameters are not parsed yet (V13), but they do start an extension.
    [Theory]
    [InlineData("extension<T> T { }")]
    [InlineData("extension<T, U> Map<T, U> { }")]
    [InlineData("extension<T : Comparable<T>> T { }")]
    [InlineData("extension<T, U : List<T>> Map<T, U> { }")]
    [InlineData("extension<T : A & (B) -> (C)> T { }")]
    public void Extension_BeforeTypeParameters_StartsAnExtension(string source)
    {
        ParseBlock(source, out var diagnostics);

        Assert.Equal("Expected type, got '<'", Assert.Single(diagnostics).Message);
    }

    [Theory]
    [InlineData("extension<Int>(2)")]
    [InlineData("extension<Int, List<Int>>(2)")]
    [InlineData("extension<Int, (Int) -> Int>(2)")]
    public void Extension_BeforeTypeArguments_IsAName(string source)
    {
        var call = Assert.IsType<CallExpression>(ParseOnlyExpression(source));

        Assert.NotNull(Assert.IsType<IdentifierExpression>(call.Callee).TypeArguments);
        AssertName("extension", call.Callee);
    }

    [Fact]
    public void Extension_InAComparison_IsAName()
    {
        var conjunction = Assert.IsType<BinaryExpression>(ParseOnlyExpression("extension < a && b > c"));

        AssertName("extension", Assert.IsType<BinaryExpression>(conjunction.Left).Left);
    }

    /// <summary>A keyword that starts a declaration is not the name the line before it lacks.</summary>
    [Theory]
    [InlineData("import System.", "Expected identifier after '.'")]
    [InlineData("import", "Expected identifier")]
    [InlineData("let x =", "Unexpected '{0}'")]
    [InlineData("let x = c ?", "Expected an expression after '?' in a ternary")]
    [InlineData("let x = c ? 1 :", "Expected an expression after ':' in a ternary")]
    [InlineData("let x:", "Expected type, got '{0}'")]
    [InlineData("let x: A.", "Expected identifier after '.'")]
    [InlineData("let x = a.", "Expected member name")]
    [InlineData("let x = \\A.", "Expected member name after '.' in key path")]
    [InlineData("func F():", "Expected type, got '{0}'")]
    [InlineData("func", "Expected function name")]
    public void DeclarationAfterAnIncompleteLine_StaysWhole(string line, string message)
    {
        foreach (var (keyword, declaration) in new[] { ("infix", "infix func G(x: Int): Int = x"), ("extension", "extension Foo { }") })
        {
            var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From($"{line}\n{declaration}\n")));
            var unit = parser.Parse();

            Assert.Equal(message.Replace("{0}", keyword, StringComparison.Ordinal), Assert.Single(parser.Diagnostics).Message);
            Assert.Contains(unit.Declarations, node => node is ErrorNode);
            if (unit.Declarations[^1] is FunctionDeclaration function)
                Assert.Equal(ModifierKind.Infix, Assert.Single(function.Modifiers).Kind);
            else
                AssertType("Foo", Assert.IsType<ExtensionDeclaration>(unit.Declarations[^1]).ExtendedType);
        }
    }

    [Theory]
    [InlineData("func )\nextension(2)\nfunc Main() { }", "Expected type, got '2'")]
    [InlineData("func )\nextension\n1\nfunc Main() { }", "Expected type, got '1'")]
    [InlineData("func )\nextension<in T> T { }\nfunc Main() { }", "Expected type, got '<'")]
    public void TopLevelRecovery_StopsAtExtension(string source, string second)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        var unit = parser.Parse();

        Assert.Equal(["Expected function name", second], parser.Diagnostics.Select(diagnostic => diagnostic.Message));
        Assert.Equal("Main", Assert.IsType<FunctionDeclaration>(unit.Declarations[^1]).Name.Value);
    }

    [Theory]
    [InlineData("infix func And(other: Bool): Bool { }", 1)]
    [InlineData("infix\nfunc And(other: Bool): Bool { }", 1)]
    [InlineData("infix public func infix(infix: Bool): Bool { }", 2)]
    [InlineData("public infix func infix(infix: Bool): Bool { }", 2)]
    public void Infix_BeforeAFunction_IsAModifier(string source, int modifiers)
    {
        var topLevel = ParseDeclaration<FunctionDeclaration>(source);
        var local = Assert.IsType<FunctionDeclaration>(Assert.IsType<DeclarationStatement>(ParseStatement(source)).Declaration);

        foreach (var function in new[] { topLevel, local })
        {
            Assert.Equal(modifiers, function.Modifiers.Length);
            Assert.Contains(function.Modifiers, modifier => modifier.Kind == ModifierKind.Infix);
        }
    }

    [Fact]
    public void Infix_OnTheLineOfAnotherDeclaration_IsItsModifier()
    {
        var local = Assert.IsType<LocalDeclarationStatement>(ParseStatement("infix let infix = 1"));

        Assert.Equal(ModifierKind.Infix, Assert.Single(local.Modifiers).Kind);
        Assert.Equal("infix", local.Name.Value);
    }

    [Theory]
    [InlineData("vararg: Int", false)]
    [InlineData("vararg vararg: Int", true)]
    [InlineData("vararg infix: Int", true)]
    [InlineData("vararg numbers: Int", true)]
    public void Vararg_BeforeAParameterName_IsAModifier(string parameter, bool isModifier)
    {
        var function = ParseDeclaration<FunctionDeclaration>($"func F({parameter}) {{ }}");
        var type = ParseDeclaration<ClassDeclaration>($"class C({parameter})");

        Assert.Equal(isModifier, Assert.Single(function.Parameters).VarargModifier is not null);
        Assert.Equal(isModifier, Assert.Single(type.PrimaryConstructor?.Parameters ?? []).VarargModifier is not null);
    }

    [Theory]
    [InlineData("a: vararg Int")]
    [InlineData("a: vararg ref Int")]
    [InlineData("a: ref vararg Int")]
    [InlineData("a: vararg (Int) -> Int")]
    public void Vararg_BeforeAParametersType_IsMisplaced(string parameter)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From($"func F({parameter}) {{ }}")));
        parser.Parse();

        Assert.Equal("Expected type, got 'vararg'", Assert.Single(parser.Diagnostics).Message);
    }

    /// <summary>
    /// <c>it</c> and <c>field</c> are names to the parser in their own contexts too. Without
    /// backticks they keep their keyword kind, which tells <c>it</c> from <c>`it`</c>.
    /// </summary>
    [Fact]
    public void ItAndField_KeepTheirKeywordKind_UnlessEscaped()
    {
        var lambda = Assert.IsType<LambdaExpression>(ParseExpression("{ it + `it` }", out var diagnostics));
        Assert.Empty(diagnostics);
        Assert.Empty(lambda.Parameters);
        var sum = Assert.IsType<BinaryExpression>(Assert.IsType<ExpressionStatement>(Assert.Single(lambda.Statements)).Expression);
        Assert.Equal(TokenKind.ItKeyword, Assert.IsType<IdentifierExpression>(sum.Left).Identifier.Kind);
        Assert.Equal(TokenKind.Identifier, Assert.IsType<IdentifierExpression>(sum.Right).Identifier.Kind);

        var type = ParseDeclaration<ClassDeclaration>("class C { var x: Int get() = field set(value) { field = 1 } }");
        var getter = Assert.IsType<PropertyDeclaration>(Assert.Single(type.Members)).Accessors?.Getter;
        var body = Assert.IsType<ExpressionFunctionBody>(getter?.Body);
        Assert.Equal(TokenKind.FieldKeyword, Assert.IsType<IdentifierExpression>(body.Expression).Identifier.Kind);
    }

    [Theory]
    [InlineData("func get() { }", "'get' is a keyword; write '`get`' to use it as a name")]
    [InlineData("func F(get: Int) { }", "'get' is a keyword; write '`get`' to use it as a name")]
    [InlineData("func F(vararg get: Int) { }", "'get' is a keyword; write '`get`' to use it as a name")]
    [InlineData("class C(infix in: Int)", "'in' is a keyword; write '`in`' to use it as a name")]
    [InlineData("func F() { let in = 1 }", "'in' is a keyword; write '`in`' to use it as a name")]
    [InlineData("func F() { x = in }", "Unexpected 'in'")]
    [InlineData("func F() { G(in: 1) }", "'in' is a keyword; write '`in`' to use it as a name")]
    [InlineData("func F() { break@in }", "'in' is a keyword; write '`in`' to use it as a name")]
    [InlineData("func F(x: in) { }", "Expected type, got 'in'")]
    [InlineData("import in", "'in' is a keyword; write '`in`' to use it as a name")]
    public void HardKeyword_IsNoName(string source, string message)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        parser.Parse();

        Assert.Equal(message, Assert.Single(parser.Diagnostics).Message);
    }
}

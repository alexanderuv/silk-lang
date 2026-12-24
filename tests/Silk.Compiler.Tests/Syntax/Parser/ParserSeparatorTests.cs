using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;
using Silk.Testing;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// Members of a type and top-level declarations end at a newline or a <c>;</c> (rule 4.3.7).
/// </summary>
public sealed class ParserSeparatorTests
{
    private const string Members = "Consecutive members on a line must be separated by ';' or a newline";
    private const string Declarations = "Consecutive declarations on a line must be separated by ';' or a newline";
    private const string Statements = "Consecutive statements on a line must be separated by ';' or a newline";
    private const string ExpectedMember = "Expected member declaration";

    /// <summary>
    /// Parses <paramref name="source"/>, asserts that it reports exactly <paramref name="expected"/>, each
    /// written <c>id offset text: message</c> with the offset and the text it is reported at, and that every
    /// token has exactly one owner.
    /// </summary>
    private static CompilationUnit Parse(string source, params string[] expected)
    {
        var text = SourceText.From(source);
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(text));
        var unit = parser.Parse();

        Assert.Equal(expected, parser.Diagnostics.Select(diagnostic
            => $"{diagnostic.Descriptor.Id} {diagnostic.Span.Start} {source.Substring(diagnostic.Span.Start, diagnostic.Span.Length)}: {diagnostic.Message}"));
        TokenOwnership.AssertEveryTokenHasOneOwner(text, unit);
        return unit;
    }

    private static IEnumerable<int> OffsetsOf(string source, char character)
        => Enumerable.Range(0, source.Length).Where(offset => source[offset] == character);

    [Fact]
    public void InterfaceMembers_OnOneLine_AreSeparatedByASemicolon()
    {
        const string source = "interface Shape { func Area(): Double; func Name(): String }";

        var type = Assert.IsType<InterfaceDeclaration>(Assert.Single(Parse(source).Declarations));

        Assert.Equal(["Area", "Name"], type.Members.Select(static member => Assert.IsType<FunctionDeclaration>(member).Name.Value));
        Assert.Equal(OffsetsOf(source, ';'), type.Semicolons.Select(static token => token.Span.Start));
    }

    [Theory]
    [InlineData("class C { let A: Int = 1; var B = 2 get() = field private set; init { }; init(n: Int) { }; func F() { }; class D; struct E { } }", 7)]
    [InlineData("struct S { let A: Int; func F() = 1; init() { A = 1 }; }", 3)]
    [InlineData("interface I { let A: Int; func F() = 1; func G(); }", 3)]
    [InlineData("object O { let A = 1; func F() { }; }", 2)]
    [InlineData("extension Int { func F() { }; func G() = 1; }", 2)]
    public void Semicolons_SeparateTheMembersOfEveryType_AndMayFollowTheLast(string source, int count)
    {
        var type = Assert.Single(Parse(source).Declarations);

        var (members, semicolons) = type switch
        {
            ClassOrStructDeclaration declaration => (declaration.Members, declaration.Semicolons),
            InterfaceDeclaration declaration => (declaration.Members, declaration.Semicolons),
            ObjectDeclaration declaration => (declaration.Members, declaration.Semicolons),
            _ => (Assert.IsType<ExtensionDeclaration>(type).Members, ((ExtensionDeclaration)type).Semicolons),
        };
        Assert.Equal(count, members.Length);
        Assert.All(members, static member => Assert.IsNotType<ErrorNode>(member));
        Assert.Equal(OffsetsOf(source, ';'), semicolons.Select(static token => token.Span.Start));
    }

    [Fact]
    public void Semicolons_SeparateTheMembersOfAnObjectExpression()
    {
        const string source = "let O = object { let A = 1; func F() { }; }";

        var property = Assert.IsType<PropertyDeclaration>(Assert.Single(Parse(source).Declarations));

        var literal = Assert.IsType<ObjectLiteralExpression>(property.Initializer);
        Assert.Equal(2, literal.Members.Length);
        Assert.Equal(OffsetsOf(source, ';'), literal.Semicolons.Select(static token => token.Span.Start));
    }

    [Theory]
    [InlineData("func F() { }; func G() = 1; let A = 1; class C; struct S { }; interface I { }; object O { }; enum E { A };", 8)]
    [InlineData("import A; func F() { }; public let X: Int = 1", 2)]
    [InlineData("func F() { }\n; func G() { }", 2)]
    [InlineData("func F() { }; // one\nfunc G() { };\n", 2)]
    public void Semicolons_SeparateTopLevelDeclarations_AndMayFollowTheLast(string source, int count)
    {
        var unit = Parse(source);

        Assert.Equal(count, unit.Declarations.Length);
        Assert.Equal(OffsetsOf(source, ';'), unit.Semicolons.Select(static token => token.Span.Start));
    }

    [Theory]
    [InlineData("class C { func F() { } func G() { } }", "func")]
    [InlineData("struct S { let A: Int let B: Int }", "let")]
    [InlineData("interface I { func F(): Int func G(): Int }", "func")]
    [InlineData("interface I { func F(): Int private func G(): Int = 1 }", "private")]
    [InlineData("object O { let A = 1 func F() { } }", "func")]
    [InlineData("extension Int { func F() = 1 func G() = 2 }", "func")]
    [InlineData("class C { init { } init(n: Int) { } }", "init")]
    [InlineData("class C { class D { } class E { } }", "class")]
    [InlineData("class C { func F() { } public\nfunc G() { } }", "public")]
    [InlineData("class C { func F() { } /* one */ func G() { } }", "func")]
    [InlineData("class C { let A: Int get() = 1 let B: Int }", "let")]
    public void TwoMembersOnALine_AreOneError_AndBothAreKept(string source, string at)
    {
        var type = Assert.Single(Parse(source, $"SILK1006 {source.LastIndexOf(at, StringComparison.Ordinal)} {at}: {Members}").Declarations);

        Assert.Equal(2, type.Children.Count(static child => child is Declaration));
        Assert.DoesNotContain(type.Children, static child => child is ErrorNode);
    }

    [Theory]
    [InlineData("func F() { } func G() { }", "func")]
    [InlineData("let A = 1 let B = 2", "let")]
    [InlineData("class A { } class B { }", "class")]
    [InlineData("class A { } public let N: Int = 1", "public")]
    [InlineData("func F() = 1 private\nfunc G() { }", "private")]
    [InlineData("enum E { A } infix func G() { }", "infix")]
    public void TwoDeclarationsOnALine_AreOneError_AndBothAreKept(string source, string at)
    {
        var unit = Parse(source, $"SILK1006 {source.LastIndexOf(at, StringComparison.Ordinal)} {at}: {Declarations}");

        Assert.Equal(2, unit.Declarations.Length);
        Assert.DoesNotContain(unit.Declarations, static declaration => declaration is ErrorNode);
    }

    [Fact]
    public void ThreeMembersOnALine_AreAnErrorAtEachWithoutASemicolon()
        => Parse("class C { let A = 1 let B = 2; let D = 3 let E = 4 }", $"SILK1006 20 let: {Members}", $"SILK1006 41 let: {Members}");

    /// <summary>
    /// A type without a body may lack more than the separator, so it is abandoned with what follows it.
    /// </summary>
    [Theory]
    [InlineData("class A class B { }", 8, Declarations)]
    [InlineData("class C { class A class B { } }", 18, Members)]
    [InlineData("func F() { class A class B { } }", 19, Statements)]
    public void TwoTypesOnALine_TheFirstWithoutABody_AreOneError(string source, int offset, string message)
        => Parse(source, $"SILK1006 {offset} class: {message}");

    [Theory]
    [InlineData("class C { ; }", 10, ";", 0)]
    [InlineData("struct S { ; func F() { } }", 11, ";", 1)]
    [InlineData("interface I { func F();; func G() }", 23, ";", 2)]
    [InlineData("object O { func F() { };\n;; }", 25, ";;", 1)]
    [InlineData("extension Int { ; }", 16, ";", 0)]
    public void SemicolonWithoutAMemberBeforeIt_IsAnError(string source, int offset, string text, int members)
    {
        var type = Assert.Single(Parse(source, $"SILK1014 {offset} {text}: {ExpectedMember}").Declarations);

        Assert.Equal(members, type.Children.Count(static child => child is FunctionDeclaration));
    }

    [Theory]
    [InlineData(";", 0, ";", 0)]
    [InlineData("; func F() { }", 0, ";", 1)]
    [InlineData("func F() { };; func G() { }", 13, ";", 2)]
    [InlineData("import A;; func F() { }", 9, ";", 1)]
    public void SemicolonWithoutADeclarationBeforeIt_IsAnError(string source, int offset, string text, int declarations)
        => Assert.Equal(declarations, Parse(source, $"SILK1002 {offset} {text}: Unexpected ';'").Declarations.Count(static node => node is Declaration));

    [Theory]
    [InlineData("class C { func F() { } foo }", 23, "foo")]
    [InlineData("class C { let A: Int; foo }", 22, "foo")]
    [InlineData("class C { func F() { }; foo; func G() { } }", 24, "foo;")]
    public void TextAfterAMember_StaysTheOnlyError(string source, int offset, string text)
        => Parse(source, $"SILK1014 {offset} {text}: {ExpectedMember}");

    [Theory]
    [InlineData("class C { func F(a); func G() { } }", "SILK1012 18 ): Expected ':' after parameter name", 0)]
    [InlineData("class C { enum E { A, 1 }; func G() { } }", "SILK1007 22 1: Expected enum member name", 1)]
    [InlineData("class C { enum E { A, 1 } func G() { } }", "SILK1007 22 1: Expected enum member name", 0)]
    public void MemberAfterABrokenOne_ReportsNothingMore(string source, string error, int semicolons)
    {
        var type = Assert.IsType<ClassDeclaration>(Assert.Single(Parse(source, error).Declarations));

        Assert.Equal(semicolons, type.Semicolons.Length);
        Assert.IsType<FunctionDeclaration>(type.Members[^1]);
    }

    /// <summary>
    /// The error is that the body cannot have the member, with or without a separator before it.
    /// </summary>
    [Theory]
    [InlineData("struct S { func F() { } extension Int { } }", "extension")]
    [InlineData("interface I { func F() object O { } }", "object")]
    [InlineData("extension Int { func F() { } private object O { } }", "object")]
    public void MemberThatTheBodyCannotHave_ReportsNoMissingSeparator(string source, string at)
        => Parse(source, $"SILK1014 {source.LastIndexOf(at, StringComparison.Ordinal)} {at}: {ExpectedMember}");

    [Fact]
    public void MemberThatTheBodyCannotHave_AfterATypeHeader_IsUnexpected()
        => Parse("interface I { class A object O { } }", "SILK1002 22 object: Unexpected 'object'");

    /// <summary>
    /// Text after a <c>;</c> that can only be the rest of the declaration before it abandons that one, so that
    /// nothing is reported about what it lacks.
    /// </summary>
    [Theory]
    [InlineData("func X(): Int;", "{ return 1 }")]
    [InlineData("func X(): Int;\n", "{ return 1 }")]
    [InlineData("func X(): Int;", "= 5")]
    [InlineData("func X();", ": Int { return 1 }")]
    [InlineData("func X();", ": Int = 1")]
    [InlineData("func X();", "-> Int { return 1 }")]
    [InlineData("func X<T>();", "where T : Any { }")]
    [InlineData("func X();", "; { }")]
    [InlineData("let X;", ": Int = 1")]
    [InlineData("var X;", "= 1")]
    public void RestOfADeclarationAfterASemicolon_AbandonsIt(string declaration, string rest)
    {
        var abandoned = $"{declaration} {rest}";
        var offset = declaration.Length + 1;
        var unexpected = rest.StartsWith("where", StringComparison.Ordinal) ? "where" : rest[..1];

        var topLevel = Parse($"{abandoned}\nfunc G() {{ }}", $"SILK1002 {offset} {rest}: Unexpected '{unexpected}'");
        var member = Parse($"class C {{\n{abandoned}\nfunc G() {{ }} }}", $"SILK1014 {offset + 10} {rest}: {ExpectedMember}");

        var type = Assert.IsType<ClassDeclaration>(Assert.Single(member.Declarations));
        foreach (var (nodes, semicolons) in new[] { (topLevel.Declarations, topLevel.Semicolons), (type.Members, type.Semicolons) })
        {
            Assert.Equal(2, nodes.Length);
            Assert.Equal("X", Assert.IsType<ErrorNode>(nodes[0]).Declaration?.Name?.Value);
            Assert.IsType<FunctionDeclaration>(nodes[1]);
            Assert.Empty(semicolons);
        }
    }

    [Theory]
    [InlineData("func X() = 1;", "{ }")]
    [InlineData("func X();", "- 1")]
    [InlineData("class X;", "{ }")]
    public void OtherTextAfterASemicolon_LeavesTheDeclarationBeforeIt(string declaration, string text)
    {
        var unit = Parse($"{declaration} {text}", $"SILK1002 {declaration.Length + 1} {text}: Unexpected '{text[0]}'");

        Assert.IsNotType<ErrorNode>(unit.Declarations[0]);
        Assert.Single(unit.Semicolons);
    }

    /// <summary>
    /// The <c>;</c> after a type hides none of what the lines show: that its <c>}</c> is not the member's.
    /// </summary>
    [Theory]
    [InlineData("class A { func F(): Int foo };\nfunc G(): Int = 1\nclass B { func F() { } } }")]
    [InlineData("class A { func F(): Int foo }\n;\nfunc G(): Int = 1\nclass B { func F() { } } }")]
    public void SemicolonAfterATypeWithABrokenMember_LeavesTheTypeClosed(string source)
    {
        var unit = Parse(source, $"SILK1014 24 foo: {ExpectedMember}", $"SILK1002 {source.Length - 1} }}: Unexpected '}}'");

        Assert.Equal("G", Assert.IsType<FunctionDeclaration>(unit.Declarations[1]).Name.Value);
    }

    [Fact]
    public void BracesAfterTheSemicolonOfAnImport_LeaveTheFunctionBeforeIt()
    {
        var unit = Parse("func F()\nimport A; { }",
            "SILK1018 9 import: An import must come before every other declaration", "SILK1002 19 { }: Unexpected '{'");

        Assert.IsType<FunctionDeclaration>(unit.Declarations[0]);
        Assert.Single(unit.Semicolons);
    }

    /// <summary>
    /// An <c>init</c> starts no declaration outside a type, so no separator is missing before it.
    /// </summary>
    [Fact]
    public void InitAfterATypeHeaderAtTheTopLevel_IsUnexpected()
        => Parse("class A init(n: Int) { }", "SILK1002 8 init: Unexpected 'init'");

    /// <summary>
    /// A semicolon in a block still ends a statement, also after a declaration.
    /// </summary>
    [Fact]
    public void Semicolons_SeparateLocalDeclarations()
    {
        var function = Assert.IsType<FunctionDeclaration>(Assert.Single(Parse("func F() { func G() { }; let a = 1; a }").Declarations));

        Assert.Equal(3, Assert.IsType<BlockFunctionBody>(function.Body).Block.Statements.Length);
    }
}

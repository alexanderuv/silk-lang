using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Tests.Helpers;
using Silk.Compiler.Text;
using Silk.Testing;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// The accessors of a property (rules 4.22.5 and 4.22.8): they follow its type or initializer without
/// braces, on the same line or on the next ones, in either order.
/// </summary>
public sealed class ParserPropertyTests
{
    private static (CompilationUnit Unit, string[] Errors) Parse(string source)
    {
        var text = SourceText.From(source);
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(text));
        var unit = parser.Parse();
        TokenOwnership.AssertEveryTokenHasOneOwner(text, unit);
        return (unit, [.. parser.Diagnostics.Select(diagnostic => $"{diagnostic.Descriptor.Id} {diagnostic.Span.Start}: {diagnostic.Message}")]);
    }

    private static PropertyDeclaration ParseMember(string property)
    {
        var (unit, errors) = Parse($"class C {{\n{property}\nfunc After() {{ }}\n}}");
        Assert.Empty(errors);
        var members = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members;
        Assert.Equal(2, members.Length);
        return Assert.IsType<PropertyDeclaration>(members[0]);
    }

    /// <summary>
    /// Describes an accessor by its modifiers, its keyword, its parameter and its kind of body.
    /// </summary>
    private static string? Describe(PropertyAccessor? accessor)
    {
        if (accessor is null)
            return null;

        var modifiers = string.Concat(accessor.Modifiers.Select(static modifier => $"{modifier.Kind} ".ToLowerInvariant()));
        var parentheses = accessor.OpenParen is null ? "" : $"({accessor.Parameter?.Name.Value}{(accessor.Parameter?.Type is null ? "" : ": T")})";
        var body = accessor.Body switch { null => "", ExpressionFunctionBody => " =", _ => " { }" };
        return $"{modifiers}{(accessor.IsGetter ? "get" : "set")}{parentheses}{body}";
    }

    [Theory]
    [InlineData("var A: Int get() = 1", "get() =", null)]
    [InlineData("var A: Int\n    get() = 1", "get() =", null)]
    [InlineData("var A: Int\n\n    get()\n    = 1", "get() =", null)]
    [InlineData("var A: Int get() { return 1 }", "get() { }", null)]
    [InlineData("var A: Int = 0 get() = field * 2", "get() =", null)]
    [InlineData("var A = 0\n    get() = field\n    set(value) { field = value }", "get() =", "set(value) { }")]
    [InlineData("var A = 0 set(v) { field = v } get() = field", "get() =", "set(v) { }")]
    [InlineData("var A: Int get() = B set(v: Int) { B = v }", "get() =", "set(v: T) { }")]
    [InlineData("var A: Int = 0 set(v) = F(v)", null, "set(v) =")]
    [InlineData("var A: Int = 0\n    private set", null, "private set")]
    [InlineData("var A: Int = 0 get set", "get", "set")]
    [InlineData("var A: Int = 0 get\n    mutating set(v) { }", "get", "mutating set(v) { }")]
    [InlineData("var A = F(1)\n    get() = 1", "get() =", null)]
    [InlineData("var A: Int = 0 set(field) { }", null, "set(field) { }")]
    [InlineData("var A: Int = 0 set(`set`) { }", null, "set(set) { }")]
    [InlineData("var A: Int = 0 set(vararg) { }", null, "set(vararg) { }")]
    public void Accessors_FollowTheTypeOrInitializer(string property, string? getter, string? setter)
    {
        var accessors = ParseMember(property).Accessors;

        Assert.NotNull(accessors);
        Assert.Null(accessors.OpenBrace);
        Assert.Equal((getter, setter), (Describe(accessors.Getter), Describe(accessors.Setter)));
        Assert.Equal(accessors.Accessors.OrderBy(static accessor => accessor.Span.Start), accessors.Children);
    }

    [Theory]
    [InlineData("var A: Int = 0")]
    [InlineData("let A: Int")]
    [InlineData("let A = 0")]
    [InlineData("let A: Int by B")]
    public void Property_HasNoAccessors_WhenNoneFollows(string property)
        => Assert.Null(ParseMember(property).Accessors);

    [Theory]
    [InlineData("var A: Int get() = 1 set(v) { }")]
    [InlineData("var A: Int set(v) { } get() = 1")]
    public void Span_CoversBothAccessors_WhicheverIsFirst(string property)
    {
        var declaration = ParseMember(property);

        Assert.Equal(property.Length, declaration.Span.Length);
        Assert.Equal(property.Length - "var A: Int ".Length, declaration.Accessors?.Span.Length);
    }

    [Fact]
    public void Accessors_AreParsedForTopLevelPropertiesAndLocals()
    {
        var (unit, errors) = Parse("var A: Int\n    get() = 1\nfunc F() {\n    let b: Int\n        get() = 1\n    F()\n}");

        Assert.Empty(errors);
        Assert.NotNull(Assert.IsType<PropertyDeclaration>(unit.Declarations[0]).Accessors);
        var body = Assert.IsType<BlockFunctionBody>(Assert.IsType<FunctionDeclaration>(unit.Declarations[1]).Body).Block;
        Assert.Equal(2, body.Statements.Length);
        Assert.NotNull(Assert.IsType<LocalDeclarationStatement>(body.Statements[0]).Accessors);
    }

    [Theory]
    [InlineData("var A: Int get() = B set(v) { B = v }")]
    [InlineData("var A: Int = 0 get private set")]
    [InlineData("subscript(i: Int): Int { get() = i set(v: Int) { F(v) } }")]
    public void PrettyPrinter_RoundTripsAccessors(string member)
    {
        var printed = Helpers.PrettyPrinter.Print(Parse($"class C {{ {member} }}").Unit);

        var (unit, errors) = Parse(printed);
        Assert.Empty(errors);
        Assert.Equal(printed, Helpers.PrettyPrinter.Print(unit));
        Assert.Contains(member.Split(' ')[0].Split('(')[0], printed, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("var A: Int get() = 1 get() = 2", "get() = 2", "SILK1023", "A property can have only one 'get'")]
    [InlineData("var A: Int\nset(v) { }\nget() = 1\nset(w) { let x = 1 }", "set(w)", "SILK1023", "A property can have only one 'set'")]
    [InlineData("var A: Int get { return 1 }", "{", "SILK1001", "Expected '(', got '{'")]
    [InlineData("var A: Int get = 1", "= 1", "SILK1001", "Expected '(', got '='")]
    [InlineData("var A: Int set { }", "{", "SILK1001", "Expected '(', got '{'")]
    [InlineData("var A: Int get()", "func After", "SILK1001", "Expected '{', got 'func'")]
    [InlineData("var A: Int get(x) = 1", "x)", "SILK1001", "Expected ')', got 'x'")]
    [InlineData("var A: Int set() { }", ") {", "SILK1007", "Expected parameter name")]
    [InlineData("var A: Int set(v: Int = 1) { }", "= 1", "SILK1001", "Expected ')', got '='")]
    [InlineData("var A: Int set(v, w) { }", ", w", "SILK1001", "Expected ')', got ','")]
    public void MalformedAccessors_AbandonOnlyTheProperty(string property, string at, string id, string message)
    {
        var source = $"class C {{\n{property}\nfunc After() {{ }}\nlet B: Int = 1\n}}";

        var (unit, errors) = Parse(source);

        Assert.Equal([$"{id} {source.IndexOf(at, "class C {".Length, StringComparison.Ordinal)}: {message}"], errors);
        var members = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members;
        Assert.Equal([typeof(ErrorNode), typeof(FunctionDeclaration), typeof(PropertyDeclaration)], members.Select(static member => member.GetType()));
        Assert.Equal("A", Assert.IsType<ErrorNode>(members[0]).Declaration?.Name?.Value);
    }

    /// <summary>
    /// The error says to remove the braces only where the property is right without them.
    /// </summary>
    [Theory]
    [InlineData("var A: Int { get() = 1 }", true)]
    [InlineData("var A: Int {\n  get() { return 1 }\n  set(v) { }\n}", true)]
    [InlineData("var A: Int { set(v) { F(\"${v}\") } get() = B.get }", true)]
    [InlineData("var A: Int = 0 { private set }", true)]
    [InlineData("var A = 0 { get() = field set(v: Int) { field = v } }", true)]
    [InlineData("var A: String = \"\" { get() = \"$field\" }", true)]
    [InlineData("let A: Int = 0 { get() = field }", true)]
    // More than the braces is wrong with these.
    [InlineData("var A: Int { get; set; }", false)]
    [InlineData("var A: Int = 0 { get, set }", false)]
    [InlineData("var A: Int { get() = 1 } = 0", false)]
    [InlineData("var A: Int = 0 { get private set } = 0", false)]
    [InlineData("var A: Int { get() = 1; set(v) { } }", false)]
    [InlineData("var A: Int { get { return 1 } set { } }", false)]
    [InlineData("var A: Int { get() => 1 }", false)]
    [InlineData("var A: Int { get(x) = 1 }", false)]
    [InlineData("var A: Int { get() = 1 set() { } }", false)]
    [InlineData("var A: Int { get() = 1 get() = 2 }", false)]
    [InlineData("var A: Int = 0 { get init }", false)]
    [InlineData("var A: Int { private get() = 1 }", false)]
    [InlineData("private var A: Int = 0 { private set }", false)]
    [InlineData("open var A: Int = 0 { private set }", false)]
    [InlineData("let A: Int { get() = 1 }", false)]
    [InlineData("let A: Int = 0 { set(v) { field = v } }", false)]
    [InlineData("var A: Int { private set }", false)]
    [InlineData("var A: Int = 0 { get() = 1 }", false)]
    [InlineData("var A { get() = 1 }", false)]
    public void AccessorsInBraces_AreAnErrorThatSaysToRemoveThemWhereThatIsEnough(string property, bool isEnough)
    {
        var source = $"class C {{\n{property}\nfunc After() {{ }}\n}}";

        var (unit, errors) = Parse(source);

        Assert.Equal(
            [$"SILK1022 {source.IndexOf('{', "class C {".Length)}: Property accessors are written without braces{(isEnough ? "; remove the '{' and '}' around them" : "")}"],
            errors);
        var members = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations)).Members;
        Assert.Equal([typeof(ErrorNode), typeof(FunctionDeclaration)], members.Select(static member => member.GetType()));
    }
}

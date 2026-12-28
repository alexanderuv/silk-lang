using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Nullable reference types and <c>null</c>: what converts to them, and what cannot be done with a value that may be null.
/// </summary>
public sealed class BinderNullableTypeTests
{
    private const string Declarations = """
        interface Shape { func Area(): Int }
        open class Square(var Tag: String?) : Shape { override func Area(): Int = 1 }
        class Tile : Square(null)
        func S(): String? = null
        func T(s: String) { }
        func C(): Bool = true
        func P(s: Shape?) { }

        """;

    private const int Line = 8;

    private const string OnlyInNull = "is already declared; overloads cannot differ only in whether a reference type is nullable";

    /// <summary>
    /// Binds the statements after <see cref="Declarations"/>; errors in them are in line <see cref="Line"/>, from column 15.
    /// </summary>
    private static void AssertErrorsIn(string statements, params string[] expected)
        => AssertErrors($"{Declarations}func Main() {{ {statements} }}", expected);

    [Theory]
    [InlineData("String?")]
    [InlineData("Any?")]
    [InlineData("Square?")]
    [InlineData("Shape?")]
    [InlineData("Exception?")]
    [InlineData("System.IO.Stream?")]
    [InlineData("IDisposable?")]
    public void ReferenceType_IsNullableEverywhere(string type)
    {
        var program = AssertNoDiagnostics($$"""
            {{Declarations}}interface I { let A: {{type}}
              func F(a: {{type}}): {{type}} }
            class K(let A: {{type}}) { var B: {{type}} = null }
            struct V(let A: {{type}}, var B: {{type}})
            let top: {{type}} = null
            func F(a: {{type}}, b: {{type}} = null): {{type}} { return a }
            func Main() { var x: {{type}} = null; x = F(null); F(x, V(x, null).A); K(x).B = null }
            """);

        var parameter = program.Functions.Single(static function => function.Symbol is { Name: "F", Parameters.Count: 2 }).Symbol.Parameters[0];
        Assert.IsType<NullableTypeSymbol>(parameter.Type);
        Assert.Equal(type[(type.LastIndexOf('.') + 1)..], parameter.Type.Name);
    }

    [Theory]
    [InlineData("let a: String? = \"a\"; let b: Any? = a")]
    [InlineData("let a: Square? = Tile(); let b: Shape? = a; let c: Any? = b")]
    [InlineData("let a: Any? = 5; let b: Any? = true; let c: IFormattable? = 1.5")]
    [InlineData("P(null); P(Square(\"a\")); let t: Tile? = null; P(t)")]
    [InlineData("let a: Shape? = C() ? Tile() : null; let b: Any? = if C() { 5 } else { S() }")]
    [InlineData("let a = C() ? S() : \"a\"; let b: String? = a")]
    public void Value_ConvertsToANullableType(string statements) => AssertErrorsIn(statements);

    [Theory]
    [InlineData("Print(S()); Print(null); Print(C() ? null : null)")]
    [InlineData("let a = \"${S()} ${null}\"; let b: Shape? = null; let c = \"$b\"")]
    [InlineData("let a = \"a\" + S() + null; var b = \"b\"; b += S(); b += null")]
    public void NullableValue_HasAText(string statements) => AssertErrorsIn(statements);

    /// <summary>
    /// Parentheses mean nothing in a type, and a second <c>?</c> changes nothing (rule 3.7.2).
    /// </summary>
    [Theory]
    [InlineData("(Int)", "Int")]
    [InlineData("((String))", "String")]
    [InlineData("(Int)?", "Int?")]
    [InlineData("(Int?)", "Int?")]
    [InlineData("((Int)?)", "Int?")]
    [InlineData("(Int?)?", "Int?")]
    [InlineData("((String?)?)?", "String?")]
    [InlineData("(System.IO.Stream?)?", "Stream?")]
    public void TypeInParentheses_IsTheTypeItself(string type, string expected)
    {
        var program = AssertNoDiagnostics($"func F(a: {type}): {type} {{ let b: {type} = a; return b }}\nfunc Main() {{ }}");

        var function = program.Functions.Single(static function => function.Symbol.Name == "F").Symbol;
        Assert.Equal(expected, function.Parameters[0].Type.Name);
        Assert.Equal(function.Parameters[0].Type, function.ReturnType);
    }

    [Fact]
    public void TypeInParentheses_IsTestedAndCastTo()
        => AssertErrorsIn("var a: Any = 5; a is (Int); a !is ((String)); let b: Int = a as (Int); a is (Int?); let c: Int? = a as ((Int)?)");

    [Theory]
    [InlineData("let a: Shape? = S()", "SILK2009 8:31: Cannot convert type 'String?' to 'Shape?'")]
    [InlineData("let a: Any? = 5; let b: Int = a", "SILK2009 8:45: Cannot convert type 'Any?' to 'Int'\n8:45: use 'as Int' to convert it")]
    [InlineData("let a: Int = null", "SILK2353 8:28: 'null' cannot be converted to 'Int'; only a nullable type can hold it")]
    [InlineData("if null { }", "SILK2353 8:18: 'null' cannot be converted to 'Bool'; only a nullable type can hold it")]
    public void NullableValue_ConvertsToNoOtherType(string statement, string error) => AssertErrorsIn(statement, error);

    [Theory]
    [InlineData("func F(a: Int = null) { }", "SILK2353 8:17: 'null' cannot be converted to 'Int'; only a nullable type can hold it")]
    [InlineData("func F() = null", "SILK2354 8:12: The type of 'F' cannot be inferred from 'null'; add a type annotation")]
    [InlineData("func F() = C() ? null : null", "SILK2354 8:12: The type of 'F' cannot be inferred from 'null'; add a type annotation")]
    [InlineData("let a = null", "SILK2354 8:9: The type of 'a' cannot be inferred from 'null'; add a type annotation")]
    [InlineData("class K { let A = null }", "SILK2354 8:19: The type of 'A' cannot be inferred from 'null'; add a type annotation")]
    [InlineData("class K : Shape { override func Area() = null }", "SILK2354 8:42: The type of 'Area' cannot be inferred from 'null'; add a type annotation")]
    [InlineData("func F(u: Unit?) { }", "SILK2356 8:11: 'Unit' cannot be made nullable")]
    [InlineData("func F(): Nothing? = null", "SILK2356 8:11: 'Nothing' cannot be made nullable")]
    [InlineData("func F() { 5 is Unit? }", "SILK2356 8:17: 'Unit' cannot be made nullable")]
    [InlineData("func F() { null as Nothing? }", "SILK2356 8:20: 'Nothing' cannot be made nullable")]
    [InlineData("func F(u: (Unit)?) { }", "SILK2356 8:11: 'Unit' cannot be made nullable")]
    [InlineData("func F(u: (Unit?)?) { }", "SILK2356 8:12: 'Unit' cannot be made nullable")]
    [InlineData("func F(u: (Unknown?)?) { }", "SILK2014 8:12: The type 'Unknown' could not be found")]
    [InlineData("func F(f: ((Int) -> Int)?) { }", "SILK2015 8:12: A function type is not yet supported by the compiler")]
    [InlineData("func F(n: Int?) { }\nfunc F(n: (Int?)?) { }", "SILK2054 9:6: Function 'F(Int?)' is already declared; overloads must differ in parameter types\n8:6: Previous declaration of 'F(n: Int?)'")]
    [InlineData("class K { override func Equals(other: (Any?)): Bool = true }", "SILK2358 8:25: 'K' overrides 'Equals' but not 'GetHashCode'; equal values must have equal hash codes")]
    [InlineData("struct V(let A: (V?)?)", "SILK2108 8:14: Struct 'V' contains itself: V -> V; use a class for a recursive structure")]
    [InlineData("class K : (Square) { }", "SILK2187 8:11: Cannot extend '(Square)' because the type is in parentheses")]
    [InlineData("func F(u: Unknown?) { }", "SILK2014 8:11: The type 'Unknown' could not be found")]
    [InlineData("struct V(let A: V?)", "SILK2108 8:14: Struct 'V' contains itself: V -> V; use a class for a recursive structure")]
    [InlineData("class K : Shape? { }", "SILK2187 8:11: Cannot extend 'Shape?' because no type can extend or implement a nullable type")]
    [InlineData("struct V : Square? { func F(): Square = self }", "SILK2187 8:12: Cannot extend 'Square?' because no type can extend or implement a nullable type")]
    [InlineData("class K : ((Square))(null) { func F(): Square = self }", "SILK2187 8:11: Cannot extend '(Square)' because the type is in parentheses")]
    [InlineData("class K : (String) { }", "SILK2187 8:12: Cannot extend 'String' because it is a sealed .NET class")]
    [InlineData("class K : (Nothing) { }", "SILK2187 8:12: Cannot extend 'Nothing' because .NET does not allow subclasses of it")]
    [InlineData("struct V : (Square) { func F(): Square = self }", "SILK2221 8:13: 'V' can list only interfaces, and 'Square' is not an interface")]
    [InlineData("struct V : (Shape?) { }", "SILK2187 8:13: Cannot extend 'Shape?' because no type can extend or implement a nullable type")]
    [InlineData("interface I : (Shape)? { }", "SILK2187 8:15: Cannot extend 'Shape?' because no type can extend or implement a nullable type")]
    [InlineData("class K : Any? { }", "SILK2187 8:11: Cannot extend 'Any?' because no type can extend or implement a nullable type")]
    [InlineData("class K : Square?(null) { func F() = Tag }", "SILK2187 8:11: Cannot extend 'Square?' because no type can extend or implement a nullable type")]
    [InlineData("class K : Unknown? { }", "SILK2014 8:11: The type 'Unknown' could not be found")]
    public void WrongDeclaration_IsOneError(string declaration, string error)
        => AssertErrors($"{Declarations}{declaration}\nfunc Main() {{ }}", error);

    /// <summary>
    /// A type has no static members of an interface, so one that is missing is an error of its own.
    /// </summary>
    [Fact]
    public void StaticMemberOfAStructThatListsANullableInterface_IsNotFound()
        => AssertErrors(
            $"{Declarations}struct V : Shape? {{ }}\nfunc Main() {{ V.G() }}",
            "SILK2187 8:12: Cannot extend 'Shape?' because no type can extend or implement a nullable type",
            "SILK2065 9:17: The type 'V' has no member named 'G'");

    [Theory]
    [InlineData("null.Length", 15)]
    [InlineData("null[0]", 15)]
    [InlineData("null()", 15)]
    [InlineData("-null", 16)]
    [InlineData("null + 1", 15)]
    [InlineData("null && true", 15)]
    [InlineData("null is String", 15)]
    [InlineData("when null { else -> { } }", 20)]
    [InlineData("for i in 0..<null { }", 28)]
    public void NullWithoutAType_IsOneError(string statement, int column)
        => AssertErrorsIn(statement, $"SILK2355 {Line}:{column}: 'null' has no type; write a value here instead");

    /// <summary>
    /// Nothing gives a type to a <c>null</c> that is discarded (rule 6.1). A conditional is one statement, unless its branches are.
    /// </summary>
    [Theory]
    [InlineData("null", 15)]
    [InlineData("((null))", 17)]
    [InlineData("null; null", 15, 21)]
    [InlineData("C() ? null : null", 15)]
    [InlineData("(C() ? null : (C() ? null : null))", 16)]
    [InlineData("C() ? return : null", 15)]
    [InlineData("(if C() { null } else { null })", 16)]
    [InlineData("(when { C() -> null; else -> null })", 16)]
    [InlineData("if C() { null }", 24)]
    [InlineData("if C() { null } else if C() { null } else { null }", 24, 45, 59)]
    [InlineData("if C() { null } else { T(\"a\") }", 24)]
    [InlineData("when { C() -> null; else -> { null } }", 29, 45)]
    [InlineData("when { C() -> (null); else -> C() ? null : null }", 30, 45)]
    [InlineData("while C() { null }", 27)]
    [InlineData("do { null } while C()", 20)]
    [InlineData("for i in 0..<2 { null }", 32)]
    [InlineData("let x: Int? = if C() { null; 1 } else { null }", 38)]
    [InlineData("let x: Int? = C() ? 1 : (when { C() -> { null; null }; else -> 2 })", 56)]
    public void DiscardedNull_IsOneErrorForEachStatement(string statements, params int[] columns)
        => AssertErrorsIn(statements, [.. columns.Select(static column => $"SILK2355 {Line}:{column}: 'null' has no type; write a value here instead")]);

    /// <summary>
    /// A <c>null</c> with a type can be discarded like any other value, and one that is no statement has the rules of its place.
    /// </summary>
    [Theory]
    [InlineData("S()")]
    [InlineData("C() ? 1 : null")]
    [InlineData("null as String?")]
    [InlineData("(if C() { null } else { 1 })")]
    [InlineData("let x: Int? = if C() { null } else { null }")]
    [InlineData("let x = when { C() -> null; else -> 1 }")]
    [InlineData("Print(C() ? null : null)")]
    public void NullWithAType_IsDiscarded(string statements) => AssertErrorsIn(statements);

    /// <summary>
    /// A statement of which a part has an error is not reported again for its value.
    /// </summary>
    [Theory]
    [InlineData("null ?? null", "SILK2355 8:15: 'null' has no type; write a value here instead")]
    [InlineData("null!!", "SILK2355 8:15: 'null' has no type; write a value here instead")]
    [InlineData("C() ? wrong : null", "SILK2001 8:21: The name 'wrong' does not exist in the current context")]
    [InlineData("wrong ? null : null", "SILK2001 8:15: The name 'wrong' does not exist in the current context")]
    [InlineData("(if wrong { null } else { null })", "SILK2001 8:19: The name 'wrong' does not exist in the current context")]
    [InlineData("(when { wrong -> null; else -> null })", "SILK2001 8:23: The name 'wrong' does not exist in the current context")]
    [InlineData("S() ? null : null", "SILK2029 8:15: A condition must be of type 'Bool', not 'String?'\n8:15: compare it with 'null', as in 'S() != null'")]
    [InlineData("C() ? T(\"a\") : null", "SILK2016 8:21: An expression of type 'Unit' does not produce a value")]
    [InlineData("let x = if C() { null }", "SILK2033 8:23: 'if' must have an 'else' branch when its value is used")]
    public void DiscardedNullInAnotherError_IsOneError(string statement, string error) => AssertErrorsIn(statement, error);

    [Theory]
    [InlineData("if C() null")]
    [InlineData("if C() null else null")]
    [InlineData("while C() null")]
    [InlineData("if C()\nC() ? null : null")]
    public void DiscardedNullWithoutBraces_IsOnlyASyntaxError(string statement)
        => AssertSyntaxErrors(1, $"{Declarations}func Main() {{ {statement} }}");

    /// <summary>
    /// The last statement of a block is not what its function returns, so without the <c>return</c> its value is discarded.
    /// </summary>
    [Fact]
    public void DiscardedNullInsteadOfAReturn_IsAnErrorBesideTheMissingOne()
        => AssertErrors($"{Declarations}func R(): String? {{ null }}\nfunc Main() {{ }}",
            "SILK2010 8:6: Function 'R' must return a value of type 'String?'\n8:21: write 'return' here to return this value",
            "SILK2355 8:21: 'null' has no type; write a value here instead");

    [Fact]
    public void DiscardedNullInAnotherBody_IsAnError()
        => AssertErrors(
            $"{Declarations}class K {{ init {{ null }}\nvar A: Int get() {{ null; return 1 }} set(value) {{ null }} }}\nfunc Main() {{ }}",
            "SILK2355 8:18: 'null' has no type; write a value here instead",
            "SILK2355 9:20: 'null' has no type; write a value here instead",
            "SILK2355 9:50: 'null' has no type; write a value here instead");

    [Fact]
    public void VariableWithoutAKnownType_CausesNoMoreErrors()
        => AssertErrorsIn("let x = null; x.F(); T(x); Print(x); x + 1", "SILK2354 8:23: The type of 'x' cannot be inferred from 'null'; add a type annotation");

    [Theory]
    [InlineData("Square(null).Tag.ToString()", "SILK2351 8:32: Cannot use 'ToString' on a value of type 'String?' because it may be null; use '?.', '!!' or copy it into a 'let' local and check the copy")]
    [InlineData("S() + \"a\"", "SILK2020 8:19: Operator '+' cannot be applied to operands of type 'String?' and 'String'\n8:15: 'String?' may be null; use '??' in parentheses, '!!' or check for null first")]
    [InlineData("if S() { }", "SILK2029 8:18: A condition must be of type 'Bool', not 'String?'\n8:18: compare it with 'null', as in 'S() != null'")]
    public void NullableValue_HasNoMembersOrOperators(string statement, string error) => AssertErrorsIn(statement, error);

    /// <summary>
    /// What is wrong with a use of null does not hide that the thing used is unknown, and the other way around.
    /// </summary>
    [Fact]
    public void ArgumentOfAnUnknownFunction_IsOneError()
        => AssertErrorsIn("Missing(null); Missing(C() ? null : 5)",
            "SILK2002 8:15: The function 'Missing' does not exist",
            "SILK2002 8:30: The function 'Missing' does not exist");

    [Theory]
    [InlineData("func F(a: Shape) { }\nfunc F(a: Shape?) { }", $"SILK2363 9:6: Function 'F' {OnlyInNull}\n8:6: Previous declaration of 'F(a: Shape)'")]
    [InlineData("func F(n: Int, a: String?) { }\nfunc F(m: Int, b: String) { }", $"SILK2363 9:6: Function 'F' {OnlyInNull}\n8:6: Previous declaration of 'F(n: Int, a: String?)'")]
    [InlineData("class K { func F(a: Any) { }\nfunc F(a: Any?) { } }", $"SILK2363 9:6: Function 'K.F' {OnlyInNull}\n8:16: Previous declaration of 'K.F(a: Any)'")]
    [InlineData("struct K { func F(a: Any) { }\nfunc F(a: Any?) { } }", $"SILK2363 9:6: Function 'K.F' {OnlyInNull}\n8:17: Previous declaration of 'K.F(a: Any)'")]
    [InlineData("interface K { func F(a: Any)\nfunc F(a: Any?) }", $"SILK2363 9:6: Function 'K.F' {OnlyInNull}\n8:20: Previous declaration of 'K.F(a: Any)'")]
    [InlineData("class K(a: String) {\ninit(a: String?) : self(a ?? \"\") { } }", $"SILK2363 9:1: Function 'K' {OnlyInNull}\n8:7: Constructor 'K(a: String)'")]
    [InlineData("class K(a: String)\nfunc K(a: String?) { }", $"SILK2363 9:6: Function 'K' {OnlyInNull}\n8:7: Constructor 'K(a: String)'")]
    [InlineData("class K { var A: Any? = null\nfunc set_A(value: Any) { } }", "SILK2103 9:6: Method 'set_A' has the same signature as an accessor of property 'A'")]
    [InlineData("struct V { func Equals(other: Any?): Bool = true }", "SILK2122 8:17: 'Equals' must be marked 'override' because it overrides 'Any.Equals'")]
    [InlineData("class K { func Equals(other: Any?): Bool = true }", "SILK2122 8:16: 'Equals' must be marked 'override' because it overrides 'Any.Equals'")]
    [InlineData("class K { override func Equals(other: Any?): Bool = true }", "SILK2358 8:25: 'K' overrides 'Equals' but not 'GetHashCode'; equal values must have equal hash codes")]
    public void MethodsThatDotNetCannotTellApart_AreAnError(string declarations, string error)
        => AssertErrors($"{Declarations}{declarations}\nfunc Main() {{ }}", error);

    /// <summary>
    /// The parameters keep their nullability. The type can lose the <c>?</c> of a reference type, but not that of a value type, and
    /// never gets one (rule 4.9.1).
    /// </summary>
    [Theory]
    [InlineData("func F(s: String): String? = null", "override func F(s: String?): String? = null", "SILK2125 2:31: 'F(String?)' overrides nothing; 'A' declares 'F(String)'")]
    [InlineData("func F(s: String?): Any? = null", "override func F(s: String): Any? = null", "SILK2125 2:31: 'F(String)' overrides nothing; 'A' declares 'F(String?)'")]
    [InlineData("func F(n: Int?) { }", "override func F(n: Int) { }", "SILK2125 2:31: 'F(Int)' overrides nothing; 'A' declares 'F(Int?)'")]
    [InlineData("func F(): String = \"\"", "override func F(): String? = null", "SILK2126 2:36: 'F' returns 'String?', but 'A.F' returns 'String'")]
    [InlineData("func F(): Any = \"\"", "override func F(): String? = null", "SILK2126 2:36: 'F' returns 'String?', but 'A.F' returns 'Any'")]
    [InlineData("func F(): Any = \"\"", "override func F() = true ? \"\" : null", "SILK2126 2:31: 'F' returns 'String?', but 'A.F' returns 'Any'")]
    [InlineData("func F(): String? = \"\"", "override func F(): Any? = null", "SILK2126 2:36: 'F' returns 'Any?', but 'A.F' returns 'String?'")]
    [InlineData("func F(): String? = \"\"", "override func F(): Any = 1", "SILK2126 2:36: 'F' returns 'Any', but 'A.F' returns 'String?'")]
    [InlineData("func F(): Int? = 1", "override func F(): Int = 1", "SILK2126 2:36: 'F' returns 'Int', but 'A.F' returns 'Int?'")]
    [InlineData("func F(): Int = 1", "override func F(): Int? = 1", "SILK2126 2:36: 'F' returns 'Int?', but 'A.F' returns 'Int'")]
    [InlineData("func F(): Any? = 1", "override func F(): Int = 1", "SILK2126 2:36: 'F' returns 'Int', but 'A.F' returns 'Any?'")]
    [InlineData("func F(): Any? = 1", "override func F(): Int? = 1", "SILK2126 2:36: 'F' returns 'Int?', but 'A.F' returns 'Any?'")]
    [InlineData("let F: String = \"\"", "override let F: String? = null", "SILK2126 2:33: 'F' returns 'String?', but 'A.F' returns 'String'")]
    [InlineData("var F: String? = null", "override var F: String = \"\"", "SILK2210 2:33: Property 'F' must have type 'String?' like 'A.F', because it has a setter")]
    [InlineData("var F: String = \"\"", "override var F: String? = null", "SILK2210 2:33: Property 'F' must have type 'String' like 'A.F', because it has a setter")]
    [InlineData("let F: String? = null", "override var F: String = \"\"", "SILK2210 2:33: Property 'F' must have type 'String?' like 'A.F', because it has a setter")]
    public void Override_ThatPromisesLess_IsAnError(string member, string @override, string error)
    {
        // The rest of the message, and the note, are those of any other type.
        var (_, diagnostics, text) = Analyze($"open class A {{ open {member} }}\nclass B : A() {{ {@override} }}\nfunc Main() {{ }}");
        var diagnostic = Assert.Single(diagnostics);
        var (line, column) = text.GetLineAndColumn(diagnostic.Span.Start);
        Assert.StartsWith(error, $"{diagnostic.Descriptor.Id} {line}:{column}: {diagnostic.Message}", StringComparison.Ordinal);
        Assert.Equal("'A.F' is declared here", Assert.Single(diagnostic.Notes).Message);
    }

    /// <summary>
    /// It is the same for an implementation, an explicit one and a default.
    /// </summary>
    [Theory]
    [InlineData("class C : I { override func F(): String? = null; override let P: Any = 1 }", "3:34: 'F' returns 'String?', but 'I.F' returns 'String'")]
    [InlineData("struct C : I { override func F(): String = \"\"; override let P: Any? = 1 }", "3:64: 'P' returns 'Any?', but 'I.P' returns 'Any'")]
    [InlineData("class C : I { override func I.F(): String? = null; override let P: Any = 1 }", "3:36: 'F' returns 'String?', but 'I.F' returns 'String'")]
    [InlineData("class C : I { override func F(): String = \"\"; override let I.P: String? = \"\" }", "3:65: 'P' returns 'String?', but 'I.P' returns 'Any'")]
    [InlineData("interface J : I { override func F(): String? = null }", "3:38: 'F' returns 'String?', but 'I.F' returns 'String'")]
    [InlineData("interface J : I { override func I.F(): String? = null }", "3:40: 'F' returns 'String?', but 'I.F' returns 'String'")]
    [InlineData("interface J : I { override func F(): String? }", "3:38: 'F' returns 'String?', but 'I.F' returns 'String'")]
    public void Implementation_ThatPromisesLess_IsAnError(string declaration, string error)
    {
        const string Before = "interface I { func F(): String; let P: Any }\n\n";
        var (_, diagnostics, text) = Analyze(Before + declaration + "\nfunc Main() { }");
        var diagnostic = Assert.Single(diagnostics);
        var (line, column) = text.GetLineAndColumn(diagnostic.Span.Start);
        Assert.Equal($"SILK2126 {error}; an override returns the same type or a reference type that is a subtype of it", $"{diagnostic.Descriptor.Id} {line}:{column}: {diagnostic.Message}");
    }

    /// <summary>
    /// A method that differs from an inherited one only in null is no overload of it (rule 4.17.1). A default of an interface is
    /// inherited as well.
    /// </summary>
    [Theory]
    [InlineData("open class A { func F(s: String) { } }\nclass B : A() { func F(s: String?) { } }", 2, 22, "A.F", "1:21: Previous declaration of 'A.F(s: String)'")]
    [InlineData("open class A { open func F(n: Int, s: String?) { } }\nopen class B : A()\nclass C : B() { func F(n: Int, s: String) { } }", 3, 22, "A.F", "1:26: Previous declaration of 'A.F(n: Int, s: String?)'")]
    [InlineData("open class A { protected func F(s: Any) { } }\nclass B : A() { func F(s: Any?) { } }", 2, 22, "A.F", "1:31: Previous declaration of 'A.F(s: Any)'")]
    [InlineData("interface I { func F(s: String) }\ninterface J : I { func F(s: String?) }", 2, 24, "I.F", "1:20: Previous declaration of 'I.F(s: String)'")]
    [InlineData("interface I { func F(s: String) { } }\ninterface J : I { func F(s: String?) }", 2, 24, "I.F",
        "1:20: Previous declaration of 'I.F(s: String)'\n2:24: To have both, implement 'I.F(s: String)' explicitly, as 'override func I.F'")]
    [InlineData("interface I { func F(s: String) { } }\nclass C : I { func F(s: String?) { } }", 2, 20, "I.F",
        "1:20: Previous declaration of 'I.F(s: String)'\n2:20: To have both, implement 'I.F(s: String)' explicitly, as 'override func I.F'")]
    [InlineData("interface I { func F(s: String) { } }\nstruct C : I { func F(s: String?) { } }", 2, 21, "I.F",
        "1:20: Previous declaration of 'I.F(s: String)'\n2:21: To have both, implement 'I.F(s: String)' explicitly, as 'override func I.F'")]
    [InlineData("interface I { func F(s: String?) { } }\ninterface J { func F(s: String) }\nclass A : I, J { override func F(s: String) { } }", 3, 32, "I.F",
        "1:20: Previous declaration of 'I.F(s: String?)'\n3:32: To have both, implement 'I.F(s: String?)' explicitly, as 'override func I.F'")]
    // An 'override' that implements an interface is no other method for .NET either.
    [InlineData("interface I { func F(s: String?) }\nopen class A { func F(s: String) { } }\nclass B : A(), I { override func F(s: String?) { } }", 3, 34, "A.F",
        "2:21: Previous declaration of 'A.F(s: String)'\n3:34: To have both, implement 'I.F(s: String?)' explicitly, as 'override func I.F'")]
    [InlineData("interface I { func F(s: String?) }\nabstract class A : I { open func F(s: String) { } }\nclass B : A() { override func F(s: String?) { } }", 3, 31, "A.F",
        "2:34: Previous declaration of 'A.F(s: String)'\n3:31: To have both, list 'I' and implement 'I.F(s: String?)' explicitly, as 'override func I.F'")]
    public void MethodThatDiffersFromAnInheritedOneInNull_IsAnError(string declarations, int line, int column, string inherited, string notes)
        => AssertErrors($"{declarations}\nfunc Main() {{ }}", $"SILK2363 {line}:{column}: Function '{inherited}' {OnlyInNull}\n{notes}");

    /// <summary>
    /// Which method a call means is not known after the error, so the calls have none.
    /// </summary>
    [Theory]
    [InlineData("open class A { func F(s: String) = 1 }\nclass B : A() { func F(s: String?) = \"\" }")]
    [InlineData("interface I { func F(s: String) = 1 }\nclass B : I { func F(s: String?) = \"\" }")]
    public void CallAfterThatError_HasNone(string declarations)
    {
        var (_, diagnostics, _) = Analyze($"{declarations}\nfunc Main() {{ let b = B(); let n: Int = b.F(null); let s: String = b.F(\"\"); b.F() }}");
        Assert.Equal("SILK2363", Assert.Single(diagnostics).Descriptor.Id);
    }

    /// <summary>
    /// A <c>private</c> method is not inherited, a type does not inherit what it implements explicitly, and value types with and
    /// without <c>?</c> are different types in .NET, too.
    /// </summary>
    [Theory]
    [InlineData("open class A { private func F(s: String) { } }\nclass B : A() { func F(s: String?) { } }")]
    [InlineData("open class A { open func F(n: Int) { } }\nclass B : A() { func F(n: Int?) { } }")]
    [InlineData("struct V\ninterface I { func F(v: V) }\ninterface J : I { func F(v: V?) }")]
    [InlineData("interface I { func F(s: String?) { } }\nclass C : I { func F(s: String) { }; override func I.F(s: String?) { } }")]
    [InlineData("interface I { func F(s: String?) { } }\nstruct C : I { func F(s: String) { }; override func I.F(s: String?) { } }")]
    [InlineData("interface I { func F(s: String?) { } }\ninterface J : I { func F(s: String) { }; override func I.F(s: String?) { } }")]
    [InlineData("interface I { func F(s: String?) }\nopen class A { open func F(s: String) { } }\nclass B : A(), I { override func I.F(s: String?) { } }")]
    [InlineData("interface I { func F(s: String?) }\ninterface J { func F(s: String) }\ninterface K : I, J")]
    // An override is no other method than the one that it overrides, and the interface had both already.
    [InlineData("interface I { func F(s: String?) }\ninterface J { func F(s: String) }\ninterface K : I, J { override func F(s: String) { } }")]
    [InlineData("interface W { func Write(format: String?, arg: Any?) { } }\nclass B : System.IO.StringWriter(), W")]
    public void MethodThatDiffersFromAnUnrelatedOneInNull_IsAnotherMethod(string declarations)
        => AssertNoDiagnostics($"{declarations}\nfunc Main() {{ }}");

    /// <summary>
    /// Two inherited members of which no type fits both cannot be in one class, and a use of them in an interface can mean each.
    /// </summary>
    [Fact]
    public void InheritedMembersThatNoTypeFits_AreAnError()
        => AssertErrors(
            """
            interface I { func F(): String?; var P: String? }
            interface J { func F(): Version; var P: String }
            interface K : I, J
            func G(k: K) { k.F(); k.P }
            class C : I, J
            open class A { func F(): String? = null; var P: String = "" }
            class B : A(), I { override func I.F(): String? = null }
            func Main() { }
            """,
            "SILK2227 4:18: 'F' is ambiguous between 'I.F' and 'J.F'; convert the value to one of these interfaces first\n1:20: 'I.F' is declared here\n2:20: 'J.F' is declared here",
            "SILK2227 4:25: 'P' is ambiguous between 'J.P' and 'I.P'; convert the value to one of these interfaces first\n2:38: 'J.P' is declared here\n1:38: 'I.P' is declared here",
            "SILK2225 5:14: 'C' cannot inherit both 'I.F' and 'J.F' because no return type fits both\n1:20: 'I.F' is declared here\n2:20: 'J.F' is declared here\n5:14: To have both, implement them explicitly, as 'override func I.F()' and 'override func J.F()'",
            "SILK2225 5:14: 'C' cannot inherit both 'I.P' and 'J.P' because no return type fits both\n1:38: 'I.P' is declared here\n2:38: 'J.P' is declared here\n5:14: To have both, implement them explicitly, as 'override var I.P: String?' and 'override var J.P: String'",
            "SILK2225 7:16: 'B' cannot inherit both 'A.P' and 'I.P' because no return type fits both\n6:46: 'A.P' is declared here\n1:38: 'I.P' is declared here");

    /// <summary>
    /// Two bodies whose types differ in null are a choice like any other two (rule 4.11).
    /// </summary>
    [Theory]
    [InlineData("interface C : I, J", 18)]
    [InlineData("class C : I, J", 14)]
    [InlineData("struct C : I, J", 15)]
    public void InheritedBodiesThatDifferInNull_MustBeOverridden(string declaration, int column)
        => AssertErrors(
            $"interface I {{ func F(): Any? }}\ninterface J {{ func F(): String? = null }}\n{declaration}\nfunc Main() {{ }}",
            $"SILK2267 3:{column}: 'C' inherits 'F' from both 'I' and 'J'; override it to choose one\n1:20: 'I.F' is declared here\n2:20: 'J.F' is declared here");

    /// <summary>
    /// What a .NET member says about null decides what it is given (V8-74), and which overloads are applicable.
    /// </summary>
    [Theory]
    [InlineData("Environment.CurrentDirectory = S()", "SILK2009 8:46: Cannot convert type 'String?' to 'String'\n8:46: 'String?' may be null; use '??', '!!' or check for null first")]
    [InlineData("Environment.CurrentDirectory = C() ? \"a\" : null", "SILK2353 8:58: 'null' cannot be converted to 'String'; only a nullable type can hold it")]
    [InlineData("Version(S())", "SILK2007 8:23: Argument for parameter 'version' of 'Version': cannot convert type 'String?' to 'String'\n8:23: 'String?' may be null; use '??', '!!' or check for null first")]
    public void NullForADotNetMemberThatDoesNotTakeIt_IsOneError(string statement, string error) => AssertErrorsIn(statement, error);

    [Theory]
    [InlineData("String.IsNullOrEmpty(S())")]
    [InlineData("String.IsNullOrEmpty(null)")]
    [InlineData("String.IsNullOrEmpty(C() ? \"a\" : S())")]
    [InlineData("var v: Version?; Version.TryParse(\"1\", &v)")]
    [InlineData("Console.WriteLine(S())")]
    public void NullForADotNetMemberThatTakesIt_IsAccepted(string statement)
        => AssertNoDiagnostics($"{Declarations}func Main() {{ {statement} }}");

    [Theory]
    [InlineData("override func Write(value: String?) { }")]
    [InlineData("override func ToString(): String = \"\"")]
    public void DotNetMethodWithANullableType_IsOverridden(string method)
        => AssertNoDiagnostics($"class W : System.IO.StringWriter() {{ {method} }}\nfunc Main() {{ }}");

    [Fact]
    public void InheritedMembersThatDifferByBoxing_AreLikeThoseOfAny()
        => AssertErrors(
            "interface I { func F(): Any?; let P: Any? }\ninterface J { func F(): Int; let P: Int }\ninterface K : I, J\nfunc G(k: K): Int = k.F() + k.P\nclass C : I, J { override func F(): Int = 1; override let I.P: Any? = null; override let P: Int = 2 }\nfunc Main() { }",
            "SILK2226 5:14: 'C' cannot implement 'I.F' because its type and the type of 'J.F' differ by boxing, which is not yet supported\n1:20: 'I.F' is declared here\n2:20: 'J.F' is declared here");

    [Fact]
    public void PrivateType_IsShownByItsNullableType()
        => AssertErrors(
            "private class Secret\npublic func F(): Secret? = null\nfunc Main() { }",
            "SILK2160 2:18: 'F' is 'public' but shows the type 'Secret', which is 'private'");

    [Fact]
    public void Variable_IsAssignedOnEveryPathOnce()
        => AssertErrorsIn(
            "let a: String?; if C() { a = null } else { a = \"a\" }; let b: String? = a; a = null; var c: String?; let d = c",
            "SILK2031 8:89: Cannot assign to 'a' because it is declared with 'let' and may already have been assigned",
            "SILK2030 8:123: Variable 'c' must be assigned before it is used");
}

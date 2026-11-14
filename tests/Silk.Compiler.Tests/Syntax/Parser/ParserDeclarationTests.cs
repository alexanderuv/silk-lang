using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;
using Xunit;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// Tests for declaration parsing (T111-T118 for User Story 2).
/// </summary>
public sealed class ParserDeclarationTests
{
    private static CompilationUnit Parse(string source)
    {
        var lexer = new Silk.Compiler.Lexer.Lexer(SourceText.From(source));
        var parser = new Silk.Compiler.Syntax.Parser(lexer);
        var result = parser.Parse();
        Assert.Empty(parser.Diagnostics);
        return result;
    }

    private static FunctionDeclaration ParseFunction(string source)
    {
        var unit = Parse(source);
        Assert.Single(unit.Declarations);
        return Assert.IsType<FunctionDeclaration>(unit.Declarations[0]);
    }

    #region T111: Simple Function Declaration Tests

    [Fact]
    public void Parse_SimpleFunction_NoParameters()
    {
        var func = ParseFunction("func Greet() { }");

        Assert.Equal("Greet", func.Name.Value);
        Assert.Empty(func.Modifiers);
        Assert.Null(func.TypeParameters);
        Assert.Empty(func.Parameters);
        Assert.Null(func.ReturnType);
        Assert.Empty(func.Constraints);
        Assert.NotNull(func.Body);
        Assert.IsType<BlockFunctionBody>(func.Body);
    }

    [Fact]
    public void Parse_SimpleFunction_WithReturnType()
    {
        var func = ParseFunction("func GetValue(): Int { }");

        Assert.Equal("GetValue", func.Name.Value);
        Assert.NotNull(func.ReturnType);
        var returnType = Assert.IsType<SimpleTypeSyntax>(func.ReturnType);
        Assert.Equal("Int", returnType.Name.Value);
    }

    [Fact]
    public void Parse_SimpleFunction_ExpressionBody()
    {
        var func = ParseFunction("func GetValue(): Int = 42");

        Assert.Equal("GetValue", func.Name.Value);
        Assert.NotNull(func.ReturnType);
        var body = Assert.IsType<ExpressionFunctionBody>(func.Body);
        var literal = Assert.IsType<LiteralExpression>(body.Expression);
        Assert.Equal(42, literal.Value);
    }

    [Fact]
    public void Parse_SimpleFunction_SingleParameter()
    {
        var func = ParseFunction("func Double(x: Int): Int = x * 2");

        Assert.Single(func.Parameters);
        var param = func.Parameters[0];
        Assert.Equal("x", param.Name.Value);
        var type = Assert.IsType<SimpleTypeSyntax>(param.Type);
        Assert.Equal("Int", type.Name.Value);
    }

    [Fact]
    public void Parse_SimpleFunction_MultipleParameters()
    {
        var func = ParseFunction("func Add(a: Int, b: Int): Int = a + b");

        Assert.Equal(2, func.Parameters.Count);
        Assert.Equal("a", func.Parameters[0].Name.Value);
        Assert.Equal("b", func.Parameters[1].Name.Value);
    }

    #endregion

    #region T112: External Parameter Labels Are Rejected

    private static (CompilationUnit Unit, IReadOnlyList<Diagnostic> Diagnostics) ParseWithDiagnostics(string source)
    {
        var lexer = new Silk.Compiler.Lexer.Lexer(SourceText.From(source));
        var parser = new Silk.Compiler.Syntax.Parser(lexer);
        var unit = parser.Parse();
        return (unit, [.. parser.Diagnostics]);
    }

    private static void AssertExternalParameterLabel(Diagnostic diagnostic, string source, string label)
    {
        Assert.Equal(DiagnosticDescriptors.Parser.ExternalParameterLabel, diagnostic.Descriptor);
        Assert.Equal(
            "External parameter labels are not supported; arguments are named by the parameter name",
            diagnostic.Message);
        var labelStart = source.IndexOf($"{label} ", source.IndexOf('(', StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Equal(new TextSpan(labelStart, label.Length), diagnostic.Span);
    }

    /// <summary>
    /// A parameter is only <c>name: Type</c>. Each source puts a label (an
    /// identifier, <c>_</c> or keyword) before a parameter name; the error is
    /// reported on the label alone and the parameter is still parsed under its name.
    /// </summary>
    [Theory]
    // Function parameters
    [InlineData("func Send(to recipient: String) { }", "to")]
    [InlineData("func Greet(_ name: String) { }", "_")]
    [InlineData("func F(a: Int, with value: Int) { }", "with")]
    [InlineData("func F(vararg _ values: Int) { }", "_")]
    [InlineData("func F(to ref x: Int) { }", "to")]
    [InlineData("func F(ref to x: Int) { }", "to")]
    // Keywords as labels: hard and soft
    [InlineData("func F(for x: Int) { }", "for")]
    [InlineData("func F(in x: Int) { }", "in")]
    [InlineData("func F(by x: Int) { }", "by")]
    [InlineData("func F(vararg by x: Int) { }", "by")]
    // init parameters
    [InlineData("class C { init(from source: Int) { } }", "from")]
    [InlineData("class C { init(_ value: Int) { } }", "_")]
    // struct primary constructor parameters
    [InlineData("struct P(at x: Int)", "at")]
    [InlineData("struct P(let _ x: Int)", "_")]
    // class primary constructor parameters
    [InlineData("class P(var named x: Int)", "named")]
    [InlineData("class P(_ x: Int)", "_")]
    // A label before or after modifiers and let/var in a primary constructor
    [InlineData("class P(to let x: Int)", "to")]
    [InlineData("class P(to private let x: Int)", "to")]
    [InlineData("class P(private let to x: Int)", "to")]
    // subscript parameters
    [InlineData("class C { subscript(at index: Int): Int { get = index } }", "at")]
    [InlineData("class C { subscript(_ index: Int): Int { get = index } }", "_")]
    public void Parse_ExternalParameterLabel_ReportsErrorOnLabel(string source, string label)
    {
        var (_, diagnostics) = ParseWithDiagnostics(source);

        AssertExternalParameterLabel(Assert.Single(diagnostics), source, label);
    }

    [Fact]
    public void Parse_ExternalParameterLabel_KeepsParameterUnderItsName()
    {
        var (unit, _) = ParseWithDiagnostics("func Send(to recipient: String = \"x\") { }");

        var func = Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
        var param = Assert.Single(func.Parameters);
        Assert.Equal("recipient", param.Name.Value);
        Assert.Equal("String", Assert.IsType<SimpleTypeSyntax>(param.Type).Name.Value);
        Assert.NotNull(param.DefaultValue);
    }

    [Fact]
    public void Parse_TwoExternalParameterLabels_ReportsEachLabel()
    {
        const string source = "func F(to a: Int, from b: Int) { }";
        var (unit, diagnostics) = ParseWithDiagnostics(source);

        Assert.Equal(2, diagnostics.Count);
        AssertExternalParameterLabel(diagnostics[0], source, "to");
        AssertExternalParameterLabel(diagnostics[1], source, "from");
        var func = Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
        Assert.Equal(["a", "b"], func.Parameters.Select(p => p.Name.Value));
    }

    [Fact]
    public void Parse_ExternalParameterLabelWithoutColon_ReportsLabelThenMissingColon()
    {
        const string source = "func F(to x Int) { }";
        var (_, diagnostics) = ParseWithDiagnostics(source);

        Assert.Equal(2, diagnostics.Count);
        AssertExternalParameterLabel(diagnostics[0], source, "to");
        Assert.Equal(DiagnosticDescriptors.Parser.ExpectedTokenAfter, diagnostics[1].Descriptor);
        Assert.Equal("Expected ':' after parameter name", diagnostics[1].Message);
        Assert.Equal(new TextSpan(source.IndexOf("Int", StringComparison.Ordinal), 3), diagnostics[1].Span);
    }

    /// <summary>
    /// Tokens before a parameter name that are not labels (modifiers, declaration keywords,
    /// <c>ref</c>, <c>self</c>, <c>super</c>, or a name missing its colon) never report
    /// <see cref="DiagnosticDescriptors.Parser.ExternalParameterLabel"/>.
    /// </summary>
    [Theory]
    // A modifier, declaration keyword, ref, self or super in label position
    [InlineData("func F(let x: Int) { }")]
    [InlineData("func F(var x: Int) { }")]
    [InlineData("func F(private x: Int) { }")]
    [InlineData("func F(public x: Int) { }")]
    [InlineData("func F(self x: Int) { }")]
    [InlineData("func F(super x: Int) { }")]
    [InlineData("func F(ref x: Int) { }")]
    [InlineData("func F(vararg xs: Int) { }")]
    // A missing colon, not a label
    [InlineData("func F(a Int) { }")]
    // A modifier or declaration keyword between an identifier and a function parameter name
    [InlineData("func F(x: Int, to private y: Int) { }")]
    [InlineData("func F(to let x: Int) { }")]
    // Primary constructor modifiers and let/var
    [InlineData("class C(private let x: Int)")]
    [InlineData("class C(let x: Int)")]
    [InlineData("struct S(var x: Int)")]
    public void Parse_NonLabelBeforeParameterName_DoesNotReportExternalParameterLabel(string source)
    {
        var (_, diagnostics) = ParseWithDiagnostics(source);

        Assert.DoesNotContain(diagnostics, d => d.Descriptor == DiagnosticDescriptors.Parser.ExternalParameterLabel);
    }

    #endregion

    #region T113: Default Parameter Value Tests

    [Fact]
    public void Parse_Function_DefaultParameterValue()
    {
        var func = ParseFunction("func Greet(name: String = \"World\") { }");

        Assert.Single(func.Parameters);
        var param = func.Parameters[0];
        Assert.NotNull(param.DefaultValue);
        var literal = Assert.IsType<LiteralExpression>(param.DefaultValue);
        Assert.Equal("World", literal.Value);
    }

    [Fact]
    public void Parse_Function_MultipleDefaultValues()
    {
        var func = ParseFunction("func Configure(width: Int = 100, height: Int = 200) { }");

        Assert.Equal(2, func.Parameters.Count);

        Assert.NotNull(func.Parameters[0].DefaultValue);
        var val1 = Assert.IsType<LiteralExpression>(func.Parameters[0].DefaultValue);
        Assert.Equal(100, val1.Value);

        Assert.NotNull(func.Parameters[1].DefaultValue);
        var val2 = Assert.IsType<LiteralExpression>(func.Parameters[1].DefaultValue);
        Assert.Equal(200, val2.Value);
    }

    [Fact]
    public void Parse_Function_DefaultValueExpression()
    {
        var func = ParseFunction("func Calculate(x: Int = 1 + 2) { }");

        Assert.Single(func.Parameters);
        var param = func.Parameters[0];
        Assert.NotNull(param.DefaultValue);
        var binary = Assert.IsType<BinaryExpression>(param.DefaultValue);
        Assert.Equal(BinaryOperatorKind.Add, binary.Operator.Kind);
    }

    #endregion

    #region T114: Generic Function Tests

    [Fact]
    public void Parse_Function_SingleTypeParameter()
    {
        var func = ParseFunction("func Identity<T>(value: T): T = value");

        Assert.NotNull(func.TypeParameters);
        Assert.Single(func.TypeParameters.Parameters);
        Assert.Equal("T", func.TypeParameters.Parameters[0].Name.Value);
    }

    [Fact]
    public void Parse_Function_MultipleTypeParameters()
    {
        var func = ParseFunction("func Swap<T, U>(a: T, b: U) { }");

        Assert.NotNull(func.TypeParameters);
        Assert.Equal(2, func.TypeParameters.Parameters.Count);
        Assert.Equal("T", func.TypeParameters.Parameters[0].Name.Value);
        Assert.Equal("U", func.TypeParameters.Parameters[1].Name.Value);
    }

    [Fact]
    public void Parse_Function_VariantTypeParameter()
    {
        var func = ParseFunction("func Transform<in T, out U>(value: T): U { }");

        Assert.NotNull(func.TypeParameters);
        Assert.Equal(2, func.TypeParameters.Parameters.Count);

        var tParam = func.TypeParameters.Parameters[0];
        Assert.True(tParam.IsContravariant);
        Assert.Equal("T", tParam.Name.Value);

        var uParam = func.TypeParameters.Parameters[1];
        Assert.True(uParam.IsCovariant);
        Assert.Equal("U", uParam.Name.Value);
    }

    #endregion

    #region T115: Function Body Tests

    [Fact]
    public void Parse_Function_BlockBody()
    {
        var func = ParseFunction("func DoSomething() { 42 }");

        var body = Assert.IsType<BlockFunctionBody>(func.Body);
        Assert.Single(body.Block.Statements);
    }

    [Fact]
    public void Parse_Function_ExpressionBodyWithString()
    {
        var func = ParseFunction("func GetMessage(): String = \"Hello\"");

        var body = Assert.IsType<ExpressionFunctionBody>(func.Body);
        var literal = Assert.IsType<LiteralExpression>(body.Expression);
        Assert.Equal("Hello", literal.Value);
    }

    [Fact]
    public void Parse_Function_NoBody()
    {
        var func = ParseFunction("func AbstractMethod(): Int");

        Assert.Null(func.Body);
    }

    #endregion

    #region T116: Type Constraint Tests

    [Fact]
    public void Parse_Function_SingleTypeConstraint()
    {
        var func = ParseFunction("func Sort<T>(items: T) where T: Comparable { }");

        Assert.Single(func.Constraints);
        var clause = func.Constraints[0];
        Assert.Single(clause.Constraints);
        var constraint = clause.Constraints[0];
        Assert.Equal("T", constraint.TypeParameter.Value);
        Assert.True(constraint.IsTypeConstraint);
        Assert.Single(constraint.TypeBounds);
        var type = Assert.IsType<SimpleTypeSyntax>(constraint.TypeBounds[0]);
        Assert.Equal("Comparable", type.Name.Value);
    }

    [Fact]
    public void Parse_Function_MultipleTypeBoundsWithAmpersand()
    {
        // Grammar: typeBound = type { "&" type }
        var func = ParseFunction("func Process<T>(value: T) where T: Hashable & Comparable { }");

        Assert.Single(func.Constraints);
        var clause = func.Constraints[0];
        Assert.Single(clause.Constraints);
        var constraint = clause.Constraints[0];
        Assert.Equal("T", constraint.TypeParameter.Value);
        Assert.Equal(2, constraint.TypeBounds.Length);
        Assert.Equal("Hashable", Assert.IsType<SimpleTypeSyntax>(constraint.TypeBounds[0]).Name.Value);
        Assert.Equal("Comparable", Assert.IsType<SimpleTypeSyntax>(constraint.TypeBounds[1]).Name.Value);
    }

    [Fact]
    public void Parse_Function_MultipleConstraintsInWhereClause()
    {
        // Grammar: typeConstraints = "where" typeConstraint { "," typeConstraint }
        var func = ParseFunction("func Process<T, U>(a: T, b: U) where T: Hashable, U: Comparable { }");

        Assert.Single(func.Constraints);
        var clause = func.Constraints[0];
        Assert.Equal(2, clause.Constraints.Count);
        Assert.Equal("T", clause.Constraints[0].TypeParameter.Value);
        Assert.Equal("Hashable", Assert.IsType<SimpleTypeSyntax>(clause.Constraints[0].TypeBounds[0]).Name.Value);
        Assert.Equal("U", clause.Constraints[1].TypeParameter.Value);
        Assert.Equal("Comparable", Assert.IsType<SimpleTypeSyntax>(clause.Constraints[1].TypeBounds[0]).Name.Value);
    }

    [Fact]
    public void Parse_Function_ClassConstraint()
    {
        var func = ParseFunction("func RefOnly<T>(value: T) where T: class { }");

        Assert.Single(func.Constraints);
        var clause = func.Constraints[0];
        Assert.Single(clause.Constraints);
        var constraint = clause.Constraints[0];
        Assert.Equal("T", constraint.TypeParameter.Value);
        Assert.True(constraint.IsClassConstraint);
    }

    [Fact]
    public void Parse_Function_StructConstraint()
    {
        var func = ParseFunction("func ValueOnly<T>(value: T) where T: struct { }");

        Assert.Single(func.Constraints);
        var clause = func.Constraints[0];
        Assert.Single(clause.Constraints);
        var constraint = clause.Constraints[0];
        Assert.Equal("T", constraint.TypeParameter.Value);
        Assert.True(constraint.IsStructConstraint);
    }

    [Fact]
    public void Parse_Function_MultipleWhereClauses()
    {
        var func = ParseFunction("func Compare<T, U>(a: T, b: U) where T: Comparable where U: Comparable { }");

        Assert.Equal(2, func.Constraints.Length);
        Assert.Equal("T", func.Constraints[0].Constraints[0].TypeParameter.Value);
        Assert.Equal("U", func.Constraints[1].Constraints[0].TypeParameter.Value);
    }

    [Fact]
    public void Parse_Function_ComplexConstraints()
    {
        // Multiple where clauses, multiple constraints per clause, multiple bounds with &
        var func = ParseFunction("func Complex<T, U, V>(a: T, b: U, c: V) where T: Hashable & Comparable, U: class where V: struct { }");

        Assert.Equal(2, func.Constraints.Length);

        // First where clause: T: Hashable & Comparable, U: class
        var clause1 = func.Constraints[0];
        Assert.Equal(2, clause1.Constraints.Count);

        var t = clause1.Constraints[0];
        Assert.Equal("T", t.TypeParameter.Value);
        Assert.Equal(2, t.TypeBounds.Length);
        Assert.Equal("Hashable", Assert.IsType<SimpleTypeSyntax>(t.TypeBounds[0]).Name.Value);
        Assert.Equal("Comparable", Assert.IsType<SimpleTypeSyntax>(t.TypeBounds[1]).Name.Value);

        var u = clause1.Constraints[1];
        Assert.Equal("U", u.TypeParameter.Value);
        Assert.True(u.IsClassConstraint);

        // Second where clause: V: struct
        var clause2 = func.Constraints[1];
        Assert.Single(clause2.Constraints);
        var v = clause2.Constraints[0];
        Assert.Equal("V", v.TypeParameter.Value);
        Assert.True(v.IsStructConstraint);
    }

    #endregion

    #region T117: Function Modifier Tests

    [Fact]
    public void Parse_Function_PublicModifier()
    {
        var func = ParseFunction("public func GetValue(): Int = 0");

        Assert.Single(func.Modifiers);
        Assert.Equal(ModifierKind.Public, func.Modifiers[0].Kind);
    }

    [Fact]
    public void Parse_Function_PrivateModifier()
    {
        var func = ParseFunction("private func Helper() { }");

        Assert.Single(func.Modifiers);
        Assert.Equal(ModifierKind.Private, func.Modifiers[0].Kind);
    }

    [Fact]
    public void Parse_Function_ProtectedModifier()
    {
        var func = ParseFunction("protected func OnInit() { }");

        Assert.Single(func.Modifiers);
        Assert.Equal(ModifierKind.Protected, func.Modifiers[0].Kind);
    }

    [Fact]
    public void Parse_Function_InternalModifier()
    {
        var func = ParseFunction("internal func Setup() { }");

        Assert.Single(func.Modifiers);
        Assert.Equal(ModifierKind.Internal, func.Modifiers[0].Kind);
    }

    [Fact]
    public void Parse_Function_OverrideModifier()
    {
        var func = ParseFunction("override func ToString(): String = \"\"");

        Assert.Single(func.Modifiers);
        Assert.Equal(ModifierKind.Override, func.Modifiers[0].Kind);
    }

    [Fact]
    public void Parse_Function_AbstractModifier()
    {
        var func = ParseFunction("abstract func Process()");

        Assert.Single(func.Modifiers);
        Assert.Equal(ModifierKind.Abstract, func.Modifiers[0].Kind);
    }

    [Fact]
    public void Parse_Function_FinalModifier()
    {
        var func = ParseFunction("final func Lock() { }");

        Assert.Single(func.Modifiers);
        Assert.Equal(ModifierKind.Final, func.Modifiers[0].Kind);
    }

    [Fact]
    public void Parse_Function_MultipleModifiers()
    {
        var func = ParseFunction("public override func ToString(): String = \"\"");

        Assert.Equal(2, func.Modifiers.Length);
        Assert.Equal(ModifierKind.Public, func.Modifiers[0].Kind);
        Assert.Equal(ModifierKind.Override, func.Modifiers[1].Kind);
    }

    [Fact]
    public void Parse_Function_MutatingModifier()
    {
        var func = ParseFunction("mutating func Update() { }");

        Assert.Single(func.Modifiers);
        Assert.Equal(ModifierKind.Mutating, func.Modifiers[0].Kind);
    }

    [Fact]
    public void Parse_Function_OperatorModifier()
    {
        var func = ParseFunction("operator func Plus(other: Self): Self { }");

        Assert.Single(func.Modifiers);
        Assert.Equal(ModifierKind.Operator, func.Modifiers[0].Kind);
    }

    [Fact]
    public void Parse_Function_InfixModifier()
    {
        var func = ParseFunction("infix func And(other: Bool): Bool { }");

        Assert.Single(func.Modifiers);
        Assert.Equal(ModifierKind.Infix, func.Modifiers[0].Kind);
    }

    #endregion

    #region T128: Class Declaration Tests

    private static ClassDeclaration ParseClass(string source)
    {
        var unit = Parse(source);
        Assert.Single(unit.Declarations);
        return Assert.IsType<ClassDeclaration>(unit.Declarations[0]);
    }

    [Fact]
    public void Parse_SimpleClass_Empty()
    {
        var cls = ParseClass("class Person { }");

        Assert.Equal("Person", cls.Name.Value);
        Assert.Empty(cls.Modifiers);
        Assert.Null(cls.TypeParameters);
        Assert.Null(cls.PrimaryConstructor);
        Assert.Empty(cls.DelegationSpecifiers.Items);
        Assert.Empty(cls.Constraints);
        Assert.Empty(cls.Members);
    }

    [Fact]
    public void Parse_Class_WithModifiers()
    {
        var cls = ParseClass("public abstract class Base { }");

        Assert.Equal(2, cls.Modifiers.Length);
        Assert.Equal(ModifierKind.Public, cls.Modifiers[0].Kind);
        Assert.Equal(ModifierKind.Abstract, cls.Modifiers[1].Kind);
    }

    [Fact]
    public void Parse_Class_WithTypeParameters()
    {
        var cls = ParseClass("class Container<T> { }");

        Assert.NotNull(cls.TypeParameters);
        Assert.Single(cls.TypeParameters.Parameters);
        Assert.Equal("T", cls.TypeParameters.Parameters[0].Name.Value);
    }

    [Fact]
    public void Parse_Class_NoBody()
    {
        var cls = ParseClass("class Marker");

        Assert.Equal("Marker", cls.Name.Value);
        Assert.Null(cls.OpenBrace);
        Assert.Null(cls.CloseBrace);
    }

    #endregion

    #region T129: Struct Declaration Tests

    private static StructDeclaration ParseStruct(string source)
    {
        var unit = Parse(source);
        Assert.Single(unit.Declarations);
        return Assert.IsType<StructDeclaration>(unit.Declarations[0]);
    }

    [Fact]
    public void Parse_SimpleStruct_Empty()
    {
        var str = ParseStruct("struct Point { }");

        Assert.Equal("Point", str.Name.Value);
        Assert.Empty(str.Modifiers);
        Assert.Null(str.TypeParameters);
        Assert.Null(str.PrimaryConstructor);
        Assert.Empty(str.DelegationSpecifiers.Items);
        Assert.Empty(str.Members);
    }

    [Fact]
    public void Parse_Struct_WithModifiers()
    {
        var str = ParseStruct("public struct Vector { }");

        Assert.Single(str.Modifiers);
        Assert.Equal(ModifierKind.Public, str.Modifiers[0].Kind);
    }

    [Fact]
    public void Parse_Struct_NoBody()
    {
        var str = ParseStruct("struct Empty");

        Assert.Equal("Empty", str.Name.Value);
        Assert.Null(str.OpenBrace);
        Assert.Null(str.CloseBrace);
    }

    #endregion

    #region T130: Primary Constructor Tests

    [Fact]
    public void Parse_Struct_PrimaryConstructor_Simple()
    {
        var str = ParseStruct("struct Point(x: Int, y: Int)");

        Assert.NotNull(str.PrimaryConstructor);
        Assert.Equal(2, str.PrimaryConstructor.Parameters.Count);
        Assert.Equal("x", str.PrimaryConstructor.Parameters[0].Name.Value);
        Assert.Equal("y", str.PrimaryConstructor.Parameters[1].Name.Value);
    }

    [Fact]
    public void Parse_Struct_PrimaryConstructor_WithProperties()
    {
        var str = ParseStruct("struct Point(let X: Int, let Y: Int)");

        Assert.NotNull(str.PrimaryConstructor);
        Assert.Equal(2, str.PrimaryConstructor.Parameters.Count);

        var param1 = str.PrimaryConstructor.Parameters[0];
        Assert.True(param1.IsProperty);
        Assert.True(param1.IsLet);
        Assert.Equal("X", param1.Name.Value);

        var param2 = str.PrimaryConstructor.Parameters[1];
        Assert.True(param2.IsProperty);
        Assert.True(param2.IsLet);
        Assert.Equal("Y", param2.Name.Value);
    }

    [Fact]
    public void Parse_Struct_PrimaryConstructor_VarProperty()
    {
        var str = ParseStruct("struct MutablePoint(var x: Int, var y: Int)");

        Assert.NotNull(str.PrimaryConstructor);
        var param = str.PrimaryConstructor.Parameters[0];
        Assert.True(param.IsProperty);
        Assert.True(param.IsVar);
    }

    [Fact]
    public void Parse_Struct_PrimaryConstructor_WithDefault()
    {
        var str = ParseStruct("struct Config(let value: Int = 10)");

        Assert.NotNull(str.PrimaryConstructor);
        Assert.Single(str.PrimaryConstructor.Parameters);
        var param = str.PrimaryConstructor.Parameters[0];
        Assert.NotNull(param.DefaultValue);
        var literal = Assert.IsType<LiteralExpression>(param.DefaultValue);
        Assert.Equal(10, literal.Value);
    }

    [Fact]
    public void Parse_Class_PrimaryConstructor()
    {
        var cls = ParseClass("class Person(let name: String, var age: Int)");

        Assert.NotNull(cls.PrimaryConstructor);
        Assert.Equal(2, cls.PrimaryConstructor.Parameters.Count);
    }

    #endregion

    #region T131: Inheritance/Delegation Tests

    [Fact]
    public void Parse_Class_ExtendsBase()
    {
        var cls = ParseClass("class Dog: Animal { }");

        Assert.NotNull(cls.Colon);
        Assert.Single(cls.DelegationSpecifiers);
        var spec = Assert.IsType<InterfaceDelegation>(cls.DelegationSpecifiers[0]);
        var baseType = Assert.IsType<SimpleTypeSyntax>(spec.Type);
        Assert.Equal("Animal", baseType.Name.Value);
    }

    [Fact]
    public void Parse_Class_ExtendsWithConstructorArgs()
    {
        var cls = ParseClass("class Dog(let name: String): Animal(name) { }");

        Assert.NotNull(cls.PrimaryConstructor);
        Assert.Single(cls.DelegationSpecifiers);
        var spec = Assert.IsType<ConstructorDelegation>(cls.DelegationSpecifiers[0]);
        Assert.Single(spec.Arguments);
    }

    [Fact]
    public void Parse_Class_MultipleInterfaces()
    {
        var cls = ParseClass("class MyClass: InterfaceA, InterfaceB { }");

        Assert.Equal(2, cls.DelegationSpecifiers.Count);
    }

    [Fact]
    public void Parse_Class_DelegationBy()
    {
        var cls = ParseClass("class Wrapper(let inner: Printable): Printable by inner { }");

        Assert.NotNull(cls.PrimaryConstructor);
        Assert.Single(cls.DelegationSpecifiers);
        var spec = Assert.IsType<InterfaceDelegation>(cls.DelegationSpecifiers[0]);
        Assert.NotNull(spec.ByKeyword);
        Assert.NotNull(spec.DelegateTarget);
    }

    #endregion

    #region T132: Interface Declaration Tests

    private static InterfaceDeclaration ParseInterface(string source)
    {
        var unit = Parse(source);
        Assert.Single(unit.Declarations);
        return Assert.IsType<InterfaceDeclaration>(unit.Declarations[0]);
    }

    [Fact]
    public void Parse_Interface_Empty()
    {
        var iface = ParseInterface("interface Printable { }");

        Assert.Equal("Printable", iface.Name.Value);
        Assert.Empty(iface.Modifiers);
        Assert.Null(iface.TypeParameters);
        Assert.Empty(iface.BaseInterfaces.Items);
        Assert.Empty(iface.Members);
    }

    [Fact]
    public void Parse_Interface_WithTypeParameter()
    {
        var iface = ParseInterface("interface Container<T> { }");

        Assert.NotNull(iface.TypeParameters);
        Assert.Single(iface.TypeParameters.Parameters);
        Assert.Equal("T", iface.TypeParameters.Parameters[0].Name.Value);
    }

    [Fact]
    public void Parse_Interface_ExtendsInterfaces()
    {
        var iface = ParseInterface("interface AdvancedPrintable: Printable, Serializable { }");

        Assert.Equal(2, iface.BaseInterfaces.Count);
    }

    #endregion

    #region T133: Object Declaration Tests

    private static ObjectDeclaration ParseObject(string source)
    {
        var unit = Parse(source);
        Assert.Single(unit.Declarations);
        return Assert.IsType<ObjectDeclaration>(unit.Declarations[0]);
    }

    [Fact]
    public void Parse_Object_Simple()
    {
        var obj = ParseObject("object Singleton { }");

        Assert.Equal("Singleton", obj.Name.Value);
        Assert.Empty(obj.Modifiers);
        Assert.Empty(obj.DelegationSpecifiers.Items);
        Assert.Empty(obj.Members);
    }

    [Fact]
    public void Parse_Object_WithInterface()
    {
        var obj = ParseObject("object Logger: Printable { }");

        Assert.Single(obj.DelegationSpecifiers);
    }

    #endregion

    #region T134: Extension Declaration Tests

    private static ExtensionDeclaration ParseExtension(string source)
    {
        var unit = Parse(source);
        Assert.Single(unit.Declarations);
        return Assert.IsType<ExtensionDeclaration>(unit.Declarations[0]);
    }

    [Fact]
    public void Parse_Extension_Simple()
    {
        var ext = ParseExtension("extension String { }");

        var extendedType = Assert.IsType<SimpleTypeSyntax>(ext.ExtendedType);
        Assert.Equal("String", extendedType.Name.Value);
        Assert.Empty(ext.Members);
    }

    [Fact]
    public void Parse_Extension_WithTypeParameters()
    {
        var ext = ParseExtension("extension List<T> { }");

        var extendedType = Assert.IsType<SimpleTypeSyntax>(ext.ExtendedType);
        Assert.Equal("List", extendedType.Name.Value);
        Assert.NotNull(extendedType.TypeArguments);
    }

    [Fact]
    public void Parse_Extension_WithInterface()
    {
        var ext = ParseExtension("extension Int: Comparable { }");

        Assert.Single(ext.Conformances);
    }

    #endregion

    #region T135: Enum Declaration Tests

    private static EnumDeclaration ParseEnum(string source)
    {
        var unit = Parse(source);
        Assert.Single(unit.Declarations);
        return Assert.IsType<EnumDeclaration>(unit.Declarations[0]);
    }

    [Fact]
    public void Parse_Enum_Simple()
    {
        var enm = ParseEnum("enum Color { Red, Green, Blue }");

        Assert.Equal("Color", enm.Name.Value);
        Assert.Equal(3, enm.Members.Count);
    }

    [Fact]
    public void Parse_Enum_WithExplicitValues()
    {
        var enm = ParseEnum("enum Status { Active = 1, Inactive = 0 }");

        Assert.Equal("Status", enm.Name.Value);
        Assert.Equal(2, enm.Members.Count);
    }

    #endregion

    #region T136: Property Declaration Tests

    [Fact]
    public void Parse_Class_WithProperty()
    {
        var cls = ParseClass("class Container { let value: Int = 0 }");

        Assert.Single(cls.Members);
        var prop = Assert.IsType<PropertyDeclaration>(cls.Members[0]);
        Assert.True(prop.IsLet);
        Assert.Equal("value", prop.Name.Value);
    }

    [Fact]
    public void Parse_Class_VarProperty()
    {
        var cls = ParseClass("class Container { var mutable: String }");

        Assert.Single(cls.Members);
        var prop = Assert.IsType<PropertyDeclaration>(cls.Members[0]);
        Assert.True(prop.IsVar);
        Assert.Equal("mutable", prop.Name.Value);
    }

    #endregion

    #region T137: Local Struct Tests

    [Fact]
    public void Parse_Function_LocalStruct()
    {
        // Local structs are parsed within function bodies
        var func = ParseFunction("func Test() { local struct Inner(let x: Int) }");

        Assert.NotNull(func.Body);
    }

    #endregion

    #region When Expression in Let Declaration

    [Fact]
    public void Parse_LetWithWhenExpressionComparison()
    {
        // This tests parsing a let declaration with a when expression that contains in-range condition
        var source = """
            let tier = when age {
                in 0..<13 -> "child"
                in 13..<20 -> "teen"
            }
            """;
        var lexer = new Silk.Compiler.Lexer.Lexer(SourceText.From(source));
        var parser = new Silk.Compiler.Syntax.Parser(lexer);
        var unit = parser.Parse();

        Assert.Single(unit.Declarations);
        Assert.Empty(parser.Diagnostics);
        var prop = Assert.IsType<PropertyDeclaration>(unit.Declarations[0]);
        Assert.IsType<WhenExpression>(prop.Initializer);
    }

    [Theory]
    [InlineData("let p1 = 1 + 2 * 3")]
    [InlineData("let p2 = 10 - 8 / 2")]
    [InlineData("let p3 = a < b && b < c")]
    [InlineData("let p4 = x > 0 || y > 0")]
    [InlineData("let p5 = a || b && c")]
    [InlineData("let p6 = x is Int && x > 0")]
    [InlineData("let p7 = a ?: b ?: c")]
    [InlineData("let p8 = -a + b")]
    [InlineData("let p9 = !a && b")]
    [InlineData("let p10 = a!!.b")]
    [InlineData("let p11 = arr[0].field")]
    public void Parse_PrecedenceExpressions(string source)
    {
        var lexer = new Silk.Compiler.Lexer.Lexer(SourceText.From(source));
        var parser = new Silk.Compiler.Syntax.Parser(lexer);
        var unit = parser.Parse();

        foreach (var d in parser.Diagnostics)
            System.Console.WriteLine($"Diagnostic: {d}");

        Assert.Empty(parser.Diagnostics);
    }

    [Fact]
    public void Parse_ChainedAssignmentIsNotValid()
    {
        // In Silk, assignments are statements, not expressions.
        // Therefore `var a = b = c = 0` should fail because `b = c = 0` is not a valid expression.
        var source = "var a = b = c = 0";
        var lexer = new Silk.Compiler.Lexer.Lexer(SourceText.From(source));
        var parser = new Silk.Compiler.Syntax.Parser(lexer);
        parser.Parse();

        // Parser should reject this - assignments are not expressions
        Assert.NotEmpty(parser.Diagnostics);
    }

    #endregion

    #region Loops.silk file tests

    [Fact]
    public void Parse_LoopsFile_TestForLoop()
    {
        ParseFunction("""
            func TestForLoop() {
                for i in 0..<10 {
                    print(i)
                }
            }
            """);
    }

    [Fact]
    public void Parse_LoopsFile_TestForWithType()
    {
        ParseFunction("""
            func TestForWithType(items: List<String>) {
                for item: String in items {
                    process(item)
                }
            }
            """);
    }

    [Fact]
    public void Parse_LoopsFile_TestWhileLoop()
    {
        ParseFunction("""
            func TestWhileLoop(condition: Bool) {
                while condition {
                    doWork()
                }
            }
            """);
    }

    [Fact]
    public void Parse_LoopsFile_TestDoWhileLoop()
    {
        ParseFunction("""
            func TestDoWhileLoop(success: Bool) {
                do {
                    attemptOperation()
                } while !success
            }
            """);
    }

    [Fact]
    public void Parse_LoopsFile_TestLabeledLoops()
    {
        ParseFunction("""
            func TestLabeledLoops(shouldBreakAll: Bool, shouldSkipInner: Bool) {
                outer@ for i in 0..<10 {
                    inner@ for j in 0..<10 {
                        if shouldBreakAll {
                            break@outer
                        }
                        if shouldSkipInner {
                            continue@inner
                        }
                        process(i, j)
                    }
                }
            }
            """);
    }

    [Fact]
    public void Parse_LoopsFile_TestBreakAndContinue()
    {
        ParseFunction("""
            func TestBreakAndContinue(items: List<Item>) {
                for item in items {
                    if item == null {
                        continue
                    }
                    if item.isTerminal {
                        break
                    }
                    process(item)
                }
            }
            """);
    }

    #endregion
}

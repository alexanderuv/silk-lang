using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Testing;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// What reads and assignments of .NET properties, fields and constants are bound as.
/// </summary>
public sealed class BinderMemberTests
{
    private const string Builder = "let sb = System.Text.StringBuilder()\n";
    private const string Vector = "var v = System.Numerics.Vector2()\n";

    [Fact]
    public void PropertyRead_IsACallOfItsGetter()
    {
        var read = Assert.IsType<BoundCallExpression>(BindLastInitializer($"{Builder}let n = sb.Length"));

        Assert.Equal("get_Length", read.Function.Name);
        Assert.Equal("sb", VariableOf(read.Receiver).Name);
        Assert.Empty(read.Arguments);
        Assert.Equal(TypeSymbol.Int, read.Type);

        Assert.Null(Assert.IsType<BoundCallExpression>(BindLastInitializer("let n = Environment.ExitCode")).Receiver);
    }

    /// <summary>
    /// A change of a struct in a .NET property is stored back, so the property must have a setter that
    /// can be called (rule 4.4.2).
    /// </summary>
    [Theory]
    [InlineData("FixedPlace", "property 'FixedPlace' has no setter")]
    [InlineData("InitPlace", "property 'InitPlace' can only be set while the object is created")]
    [InlineData("HiddenPlace", "the setter of property 'HiddenPlace' is private")]
    public void ChangeOfAStructInAPropertyThatCannotBeAssigned_IsAnErrorWithTheReason(string property, string reason)
    {
        var (program, _) = Bind($"func Main() {{ Traced().{property}.X = 1 }}", TestReferences.LoadCore(TestReferences.WithLibrary));

        var error = Assert.Single(program.Diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.CannotChangeMember, error.Descriptor);
        Assert.Equal($"Cannot change 'X' because {reason}", error.Message);
    }

    /// <summary>
    /// The initializer blocks and the constructors of a class set the <c>init</c> properties of its own object that it inherits
    /// from a .NET class, and no other code does (rule 4.7.3).
    /// </summary>
    [Theory]
    [InlineData("init { InitOnly = 1 }")]
    [InlineData("init { self.InitOnly += 1 }")]
    [InlineData("init(n: Int) : self() { super.InitOnly = n }")]
    [InlineData("init { InitPlace.X = 1 }")]
    [InlineData("init { Traced().InitOnly = 1 }", "Cannot assign to 'Traced.InitOnly' because it can only be set while the object is created")]
    [InlineData("init(other: C) : self() { other.InitOnly = 1 }", "Cannot assign to 'Traced.InitOnly' because it can only be set while the object is created")]
    [InlineData("init(other: C) : self() { other.InitPlace.X = 1 }", "Cannot change 'X' because property 'InitPlace' can only be set while the object is created")]
    [InlineData("func F() { InitOnly = 1 }", "Cannot assign to 'Traced.InitOnly' because it can only be set while the object is created")]
    [InlineData("func F() { self.InitPlace.X = 1 }", "Cannot change 'X' because property 'InitPlace' can only be set while the object is created")]
    [InlineData("let N: Int = if (true) { InitOnly = 1; 1 } else { 2 }", "Cannot assign to 'Traced.InitOnly' because it can only be set while the object is created")]
    public void InheritedInitProperty_IsAssignedOnlyByTheCodeThatCreatesItsObject(string member, params string[] errors)
    {
        var (program, _) = Bind($"class C() : Traced() {{ {member} }}\nfunc Main() {{ }}", TestReferences.LoadCore(TestReferences.WithLibrary));

        Assert.Equal(errors, program.Diagnostics.Select(static error => error.Message));
    }

    /// <summary>
    /// The default setter of a C# interface is never marked <c>readonly</c>, so the struct that it is used on says whether it
    /// may change it (rule 4.4). A struct without a <c>mutating</c> member is <c>readonly</c> (rule 4.5).
    /// </summary>
    [Theory]
    [InlineData("struct S(let N: Int) : System.IMixer")]
    [InlineData("struct S(let N: Int) : System.IMixer { func F() { Gain = 1 } }")]
    [InlineData("struct S(var N: Int) : System.IMixer", "Cannot change 'Gain' because 's' is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("struct S(let N: Int) : System.IMixer { mutating func F() { Gain = 1 } }", "Cannot change 'Gain' because 's' is declared with 'let'; declare it with 'var' to allow changes")]
    public void DefaultSetterOfAnInterface_ChangesOnlyAStructThatIsNotReadOnly(string declaration, params string[] errors)
    {
        var (program, _) = Bind($"{declaration}\nfunc Main() {{ let s = S(1); s.Gain = 5 }}", TestReferences.LoadCore(TestReferences.WithLibrary));

        Assert.Equal(errors, program.Diagnostics.Select(static error => error.Message));
    }

    /// <summary>
    /// A static member of a .NET interface that is used through an interface of the program needs no object (rule 5.5.11).
    /// </summary>
    [Theory]
    [InlineData("I.Name(1)", "Name")]
    [InlineData("I.Count", "get_Count")]
    public void StaticMemberOfAnExtendedInterface_IsCalledOnTheInterfaceThatDeclaresIt(string use, string method)
    {
        var (program, _) = Bind($"interface I : IStaticDeck\nfunc Main() {{ {use} }}", TestReferences.LoadCore(TestReferences.WithLibrary));

        Assert.Empty(program.Diagnostics);
        var call = Assert.IsType<BoundCallExpression>(Assert.IsType<BoundExpressionStatement>(Assert.Single(MainOf(program).Body!.Statements)).Expression);
        Assert.Null(call.Receiver);
        Assert.Equal(("IStaticDeck", method), (call.Function.ContainingType?.Name, call.Function.Name));
    }

    [Fact]
    public void FieldRead_KeepsTheField()
    {
        var read = Assert.IsType<BoundFieldExpression>(BindLastInitializer($"{Vector}let x = v.X"));
        Assert.Equal("X", read.Field.Name);
        Assert.Equal("v", VariableOf(read.Receiver).Name);
        Assert.Equal(TypeSymbol.Float, read.Type);

        var empty = Assert.IsType<BoundFieldExpression>(BindLastInitializer("let s = String.Empty"));
        Assert.Null(empty.Receiver);
    }

    [Fact]
    public void Constant_IsNotALiteral()
    {
        var constant = Assert.IsType<BoundFieldExpression>(BindLastInitializer("let n = Int.MaxValue"));
        Assert.True(constant.Field.IsConstant);
        Assert.Null(constant.ConstantValue);

        // It is not one for a default value either, so C# cannot see it (rule 10.5.1).
        var program = AssertNoDiagnostics("func F(a: Long = Int.MaxValue, b: Int = 1) { }\nfunc Main() { }");
        Assert.Equal([null, 1], program.Functions[0].DefaultConstants.Select(static constant => constant?.BoxedValue));
    }

    [Theory]
    [InlineData("var v = System.Numerics.Vector2()", "v.X", true, true)]
    [InlineData("let v = System.Numerics.Vector2()", "v.X", true, false)]
    [InlineData("", "System.Numerics.Vector2().X", false, false)]
    [InlineData("", "String.Empty", false, false)]
    [InlineData("", "Math.PI", false, false)]
    public void Field_IsAPlace_WhereItsStructIs(string before, string field, bool isPlace, bool isMutable)
    {
        var read = Assert.IsType<BoundFieldExpression>(BindLastInitializer($"{before}\nlet x = {field}"));

        Assert.Equal((isPlace, isMutable), (read.IsPlace, read.IsMutablePlace));
    }

    [Fact]
    public void PropertyAssignment_IsACallOfItsSetter()
    {
        var statement = Assert.IsType<BoundExpressionStatement>(BindMainBody($"{Builder}sb.Length = 5")[^1]);

        var call = Assert.IsType<BoundCallExpression>(statement.Expression);
        Assert.Equal("set_Length", call.Function.Name);
        Assert.Equal("sb", VariableOf(call.Receiver).Name);
        Assert.Equal(5, Assert.IsType<BoundLiteralExpression>(Assert.Single(call.Arguments)).Value.BoxedValue);
    }

    [Fact]
    public void FieldAssignment_ConvertsTheValue()
    {
        var assignment = Assert.IsType<BoundFieldAssignmentStatement>(BindMainBody($"{Vector}v.X = 5")[^1]);

        Assert.Equal("X", assignment.Field.Name);
        Assert.Equal("v", VariableOf(assignment.Receiver).Name);
        Assert.Equal(5f, Assert.IsType<BoundLiteralExpression>(assignment.Value).Value.BoxedValue);
    }

    [Fact]
    public void CompoundAssignment_StoresTheObject_AndReadsBeforeTheValue()
    {
        var block = Assert.IsType<BoundBlockStatement>(BindMainBody($"{Builder}sb.Length -= 2")[^1]);

        Assert.Equal(2, block.Statements.Count);
        var stored = Assert.IsType<BoundVariableDeclaration>(block.Statements[0]);
        Assert.Equal("sb", VariableOf(stored.Initializer).Name);
        var setter = Assert.IsType<BoundCallExpression>(Assert.IsType<BoundExpressionStatement>(block.Statements[1]).Expression);
        Assert.Same(stored.Variable, VariableOf(setter.Receiver));
        var difference = Assert.IsType<BoundBinaryExpression>(Assert.Single(setter.Arguments));
        var getter = Assert.IsType<BoundCallExpression>(difference.Left);
        Assert.Equal("get_Length", getter.Function.Name);
        Assert.Same(stored.Variable, VariableOf(getter.Receiver));
        Assert.NotSame(setter.Receiver, getter.Receiver);
    }

    [Fact]
    public void CompoundAssignment_OfAStaticMemberOrAStructVariable_StoresNothing()
    {
        Assert.IsType<BoundExpressionStatement>(BindMainBody("Environment.ExitCode += 1")[^1]);
        Assert.IsType<BoundFieldAssignmentStatement>(BindMainBody($"{Vector}v.X += 1f")[^1]);
    }

    [Theory]
    [InlineData("sb.Length--", "BoundCallExpression", "BoundUnaryExpression")]
    [InlineData("--sb.Length", "BoundUnaryExpression", "BoundVariableExpression")]
    public void Increment_HoldsTheValueItGives(string expression, string held, string assigned)
    {
        var block = Assert.IsType<BoundBlockExpression>(BindLastInitializer($"{Builder}let n = {expression}"));

        Assert.Equal(3, block.Statements.Count);
        var value = Assert.IsType<BoundVariableDeclaration>(block.Statements[1]);
        Assert.Equal(held, value.Initializer!.GetType().Name);
        var setter = Assert.IsType<BoundCallExpression>(Assert.IsType<BoundExpressionStatement>(block.Statements[2]).Expression);
        Assert.Equal(assigned, Assert.Single(setter.Arguments).GetType().Name);
        Assert.Same(value.Variable, VariableOf(block.Value));
    }

    [Fact]
    public void Increment_WhoseValueIsNotUsed_HoldsNone()
    {
        var statement = Assert.IsType<BoundExpressionStatement>(BindMainBody($"{Builder}sb.Length++")[^1]);

        var block = Assert.IsType<BoundBlockExpression>(statement.Expression);
        Assert.Equal(2, block.Statements.Count);
        Assert.Null(block.Value);
    }

    [Fact]
    public void Diagnostics_OfMembers_AreAtTheirNames()
    {
        AssertSingleError("func Main() { Print(Math.Max) }", DiagnosticDescriptors.Binder.FunctionUsedAsValue, 1, 26);
        AssertSingleError("func Main() { \"abc\".Length = 1 }", DiagnosticDescriptors.Binder.CannotAssignToMember, 1, 21);
        AssertSingleError("func Main() { let v = System.Numerics.Vector2(); v.X = 1f }", DiagnosticDescriptors.Binder.CannotChangeMember, 1, 52);
        AssertSingleError("func Main() { Math.PI() }", DiagnosticDescriptors.Binder.NotCallable, 1, 20);
    }

    [Fact]
    public void ValueThatMayBeNull_KeepsItsType_WhereItIsDiscarded()
    {
        var statement = Assert.IsType<BoundExpressionStatement>(BindMainBody("(Console.ReadLine())")[^1]);

        Assert.Equal(TypeSymbol.String, Assert.IsType<BoundCallExpression>(statement.Expression).Type);
    }

    [Fact]
    public void ValueThatMayBeNull_IsAnErrorAtTheMember_WhereItIsUsed()
    {
        AssertSingleError("func Main() { let x = Console.ReadLine() }", DiagnosticDescriptors.Binder.MemberMayBeNull, 1, 31);
        AssertSingleError("func Main() { Exception().InnerException.Message }", DiagnosticDescriptors.Binder.MemberMayBeNull, 1, 27);

        // An argument is bound several times to choose the overload.
        AssertSingleError("func Main() { Print(Math.Max(1, Console.ReadLine().Length)) }", DiagnosticDescriptors.Binder.MemberMayBeNull, 1, 41);
    }

    private static VariableSymbol VariableOf(BoundExpression? expression) => Assert.IsType<BoundVariableExpression>(expression).Variable;
}

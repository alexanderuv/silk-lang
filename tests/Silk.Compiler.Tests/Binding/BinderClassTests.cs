using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The classes that a program declares: their symbols, what the names in them mean, and the errors
/// about them (sections 4.3, 4.4 and 4.9). The forms that come later are each reported once.
/// </summary>
public sealed class BinderClassTests
{
    [Fact]
    public void Class_IsAReferenceTypeWithItsMembers()
    {
        var program = AssertNoDiagnostics("""
            namespace N
            class C(let A: Int, b: Long, var D: C) {
                func F(): Int = A
                func G(n: Int) = self
            }
            func Main() { }
            """);

        var type = Assert.IsType<ClassSymbol>(Assert.Single(program.Types).Symbol);
        Assert.Empty(program.Structs);
        Assert.Equal(("N", "C", false, "class"), (type.Namespace, type.Name, type.IsValueType, type.KindName));
        Assert.Equal(["A", "b", "D"], Assert.Single(type.Constructors).Parameters.Select(static parameter => parameter.Name));
        Assert.Equal([("A", false), ("D", true)], type.Properties.Select(static property => (property.Name, property.Setter is not null)));
        Assert.Same(type, type.Properties[1].Type);
        Assert.Equal<TypeSymbol>([TypeSymbol.Int, type], type.Methods.Select(static method => method.ReturnType));
        Assert.All(type.Methods, static method => Assert.False(method.IsMutating));
    }

    [Theory]
    [InlineData("Get()")]
    [InlineData("self.Get()")]
    [InlineData("other.Get()")]
    public void Method_IsCalledOnAReference(string call)
    {
        var program = AssertNoDiagnostics($$"""
            class C {
                func Get(): Int = 1
                func Use(other: C) { let n = {{call}} }
            }
            func Main() { }
            """);

        var declaration = Assert.IsType<BoundVariableDeclaration>(Assert.Single(program.Functions[1].Statements));
        var bound = Assert.IsType<BoundCallExpression>(declaration.Initializer);
        Assert.Equal(ReceiverPassing.Reference, bound.ReceiverPassing);
        Assert.False(bound.NeedsReceiverCopy);
        Assert.Equal(call.StartsWith("other", StringComparison.Ordinal), bound.Receiver is not BoundSelfExpression);
    }

    [Theory]
    [InlineData("self = C()", "SILK2128 3:1: Cannot assign to 'self' in a class")]
    [InlineData("self += 1", "SILK2128 3:1: Cannot assign to 'self' in a class")]
    [InlineData("self++", "SILK2128 3:1: Cannot assign to 'self' in a class")]
    [InlineData("self = 1", "SILK2128 3:1: Cannot assign to 'self' in a class")]
    public void AssigningSelf_IsReportedAtSelf(string statement, string error)
        => AssertErrors($"class C {{\nfunc F() {{\n{statement} }} }}\nfunc Main() {{ }}", error);

    [Theory]
    [InlineData("")]
    [InlineData("class D(n: Int) : C(n)")]
    public void SealedClass_IsNotYetSupported_AndIsReportedOnce(string subclass)
        => AssertErrors(
            $"sealed class C(let P: Int)\n{subclass}\nfunc Main() {{ C(1).P }}", "SILK2015 1:1: The modifier 'sealed' is not yet supported by the compiler");

    [Theory]
    [InlineData("abstract class", "open")]
    [InlineData("abstract class", "override")]
    [InlineData("abstract class", "abstract")]
    [InlineData("abstract class", "final override")]
    [InlineData("interface", "override")]
    [InlineData("struct", "override")]
    public void SubscriptWithAModifierThatApplies_IsReportedOnce(string type, string modifiers)
        => AssertErrors(
            $"{type} C {{\n{modifiers} subscript(i: Int): Int {{ get() = i }} }}\nfunc Main() {{ }}",
            "SILK2015 2:1: A subscript is not yet supported by the compiler");

    [Fact]
    public void Final_IsTheDefault_AndPublicToo()
        => AssertNoDiagnostics("public final class C(public final let P: Int) { public final func F(): Int = P }\nfunc Main() { C(1).F() }");

    [Theory]
    [InlineData("const class C(let P: Int)", "SILK2109 1:1: 'const' does not apply to a class")]
    [InlineData("local class C(let P: Int)", "SILK2109 1:1: 'local' does not apply to a class")]
    [InlineData("mutating class C(let P: Int)", "SILK2061 1:1: 'mutating' applies only to struct members")]
    [InlineData("protected class C(let P: Int)", "SILK2112 1:1: 'protected' applies only to members of a class")]
    [InlineData("class C(mutating let P: Int)", "SILK2061 1:9: 'mutating' applies only to struct members")]
    [InlineData("class C(mutating p: Int)", "SILK2061 1:9: 'mutating' applies only to struct members")]
    [InlineData("class C(abstract let P: Int)", "SILK2109 1:9: 'abstract' does not apply to a constructor parameter")]
    [InlineData("class C(final p: Int)", "SILK2109 1:9: 'final' does not apply to a constructor parameter without 'let' or 'var'")]
    [InlineData("class C(protected p: Int)", "SILK2109 1:9: 'protected' does not apply to a constructor parameter without 'let' or 'var'")]
    [InlineData("class C(p: Int) { mutating func F() { } }", "SILK2061 1:19: 'mutating' applies only to struct members")]
    [InlineData("class C(p: Int) { sealed func F() { } }", "SILK2109 1:19: 'sealed' does not apply to a method")]
    public void ModifierThatDoesNotApply_IsAnError(string declaration, string error)
        => AssertErrors($"{declaration}\nfunc Main() {{ C(1) }}", error);

    [Theory]
    [InlineData("subscript(i: Int): Int { get() = 1 }", "A subscript")]
    [InlineData("extension Int { func Twice(): Int = self * 2 }", "A nested extension block")]
    public void MemberThatIsNotYetSupported_IsReportedOnce_AndTheOthersAreChecked(string member, string description)
        => AssertErrors(
            $"class C {{\n{member}\nfunc F(): Int = \"\" }}\nfunc Main() {{ let c = C(); c.F() }}",
            $"SILK2015 2:1: {description} is not yet supported by the compiler",
            "SILK2009 3:17: Cannot convert type 'String' to 'Int'");

    [Theory]
    [InlineData("enum Inner { A }", "A nested enum")]
    [InlineData("object Inner { }", "A nested object")]
    public void TypeInAClass_IsReportedOnce_AndNotAtItsUses(string type, string description)
        => AssertErrors(
            $$"""
            class C {
            {{type}}
            func F(i: Inner): Inner = Inner(1, 2)
            }
            func G(i: C.Inner): Int = C.Inner(1).N
            func Main() { C().F(C.Inner(1)); C.Inner }
            """,
            $"SILK2015 2:1: {description} is not yet supported by the compiler");

    [Fact]
    public void SubscriptOfTheBody_IsNotReportedAtItsUses()
        => AssertErrors(
            "class C {\nsubscript(i: Int): Int { get() = 1 }\nfunc F(): Int = self[1] }\nfunc Main() { let c = C(); c[1] }",
            "SILK2015 2:1: A subscript is not yet supported by the compiler");

    [Fact]
    public void GenericClassAndConstraint_AreReported()
        => AssertErrors(
            "class C<T>(let P: T)\nclass D where Int : Any\nfunc F(c: C<Int>) { c.P; C(1) }\nfunc Main() { D() }",
            "SILK2015 1:8: A generic class is not yet supported by the compiler",
            "SILK2015 2:9: A constraint on a class is not yet supported by the compiler");

    [Fact]
    public void GenericMethodAndConstraint_AreReported()
        => AssertErrors(
            """
            class C {
                func F<T>(x: T): T where T : Any = x
                func G(x: Int): Int where Int : Any = x
                func H(x: Int): Int where Int : Any = ""
            }
            func Main() { C().F(1); C().F<Int>(1); C().G(1) + 1 }
            """,
            "SILK2015 2:11: A generic method is not yet supported by the compiler",
            "SILK2015 3:25: A constraint on a method is not yet supported by the compiler",
            "SILK2015 4:25: A constraint on a method is not yet supported by the compiler",
            "SILK2009 4:43: Cannot convert type 'String' to 'Int'");

    [Theory]
    [InlineData("operator", "An 'operator' method")]
    [InlineData("infix", "An 'infix' method")]
    public void OperatorAndInfixMethods_AreReportedOnce_AndNotAtTheirUses(string modifier, string description)
        => AssertErrors(
            $"class C {{\n{modifier} func Plus(o: C): C = o }}\nfunc Main() {{ var c = C(); c.Plus(c).Plus(c); c = C() }}",
            $"SILK2015 2:1: {description} is not yet supported by the compiler");

    [Fact]
    public void VarargOnAConstructorParameter_IsReported()
        => AssertErrors(
            "class C(vararg let P: Int, vararg q: Int)\nfunc Main() { C(1, 2, 3).P; C() }",
            "SILK2015 1:9: A 'vararg' parameter is not yet supported by the compiler",
            "SILK2015 1:28: A 'vararg' parameter is not yet supported by the compiler");

    [Fact]
    public void ClassInAFunction_IsReported_AndNotAtItsUses()
        => AssertErrors(
            "func Main() {\nlet a: A = A(1)\nclass A(let P: Int)\na.P\nA(2) }",
            "SILK2015 3:1: A class declared in a function is not yet supported by the compiler");

    [Fact]
    public void MethodWithoutABody_IsReportedOnce()
        => AssertErrors(
            "class C {\nfunc F(): Int }\nfunc Main() { let n: Int = C().F() }",
            "SILK2195 2:6: Method 'F' must have a body");

    [Theory]
    [InlineData("func Broken(x Int): Int = x")]
    [InlineData("let Broken: = 1")]
    public void MemberWithASyntaxError_LeavesTheOthersBound(string member)
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors($$"""
            class C {
                {{member}}
                func Wrong(): Int = ""
                func Use() { Broken; self.Broken; Broken(1).Other; Wrong() + 1 }
            }
            func Main() { let c = C(); c.Broken; c.Broken("a"); c.Wrong() + 1 }
            """);

        Assert.Equal(["Cannot convert type 'String' to 'Int'"], diagnostics.Select(static diagnostic => diagnostic.Message));
    }

    [Theory]
    [InlineData("init(x: Int)")]
    [InlineData("init(x Int) { }")]
    [InlineData("subscript(i Int): Int { get() = i }")]
    [InlineData("deinit { Unknown() }")]
    public void MemberWithoutANameAndWithASyntaxError_LeavesTheOthersBound(string member)
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors($$"""
            class C {
                {{member}}
                func Wrong(): Int = ""
            }
            func Main() { C().Wrong() + 1 }
            """);

        Assert.Equal(["Cannot convert type 'String' to 'Int'"], diagnostics.Select(static diagnostic => diagnostic.Message));
    }

    [Theory]
    [InlineData("class Broken(let X Int)")]
    [InlineData("object Broken : { }")]
    public void UsesOfANestedTypeWithASyntaxError_ReportNothing(string type)
        => AssertOnlySyntaxErrors($$"""
            class C {
                {{type}}
                func Use(b: Broken): Broken = Broken("a")
            }
            func Main() { let b: C.Broken = C.Broken(1); b.X; C().Use(b).X }
            """);

    [Theory]
    [InlineData("init(x: Int)", "C(1); C(\"a\", 2)")]
    [InlineData("subscript(i Int): Int { get() = i }", "let c = C(); c[0]; c[1] = 2")]
    public void UsesOfAConstructorOrSubscriptWithASyntaxError_ReportNothing(string member, string uses)
        => AssertOnlySyntaxErrors($"class C {{\n{member} }}\nfunc Main() {{ {uses} }}");

    [Fact]
    public void BaseTypes_AreReported_AndWhatMayBeInheritedIsNot()
        => AssertErrors(
            """
            class Base
            class C(x: Int) : Base(), I, J by x {
                func F(): Int { Inherited(); return self.Other }
            }
            func Take(b: Base) { }
            func Main() {
                let b: Base = C(1)
                Take(C(1))
                C(1).Inherited
                C.Static
                let n: Int = C(1)
            }
            """,
            "SILK2186 2:19: Class 'Base' is final and cannot be extended; declare it 'open' to allow subclasses",
            "SILK2014 2:27: The type 'I' could not be found",
            "SILK2015 2:32: Delegation with 'by' is not yet supported by the compiler",
            "SILK2009 11:18: Cannot convert type 'C' to 'Int'");

    [Theory]
    [InlineData("C() === Base()")]
    [InlineData("Base() !== C()")]
    [InlineData("C() == Base()")]
    [InlineData("C() + C()")]
    [InlineData("C() < 1")]
    [InlineData("-C()")]
    [InlineData("C().Own(\"\")")]
    [InlineData("C().Own()")]
    [InlineData("C.Own(1)")]
    [InlineData("C().Equals(1, 2)")]
    [InlineData("C().Own(if true { \"a\" } else { \"b\" })")]
    [InlineData("C().Own(true ? 1 : 3000000000)")]
    public void ExpressionThatMayUseABaseType_IsNotReported(string expression)
        => AssertErrors(
            $$"""
            class Base
            class C : Base() { func Own(n: Int) { Own("a"); self.Own(1, 2); Help(1) } }
            func Help(s: String) { }
            func Main() { {{expression}} }
            """,
            "SILK2186 2:11: Class 'Base' is final and cannot be extended; declare it 'open' to allow subclasses");

    [Fact]
    public void DefaultOfAConstructorParameter_MayUseAnInheritedStaticMember()
        => AssertErrors(
            "class C(let B: Bool = Foo(1), let D: Int = Bar, let E: Int = Help(1)) : Base()\nclass Base\nfunc Help(s: String): Int = 1\nfunc Main() { }",
            "SILK2186 1:73: Class 'Base' is final and cannot be extended; declare it 'open' to allow subclasses");

    [Theory]
    [InlineData("C.X", "SILK2067 3:17: 'C.X' is not static; use it through a value of type 'C'")]
    [InlineData("C.X = 3", "SILK2067 3:17: 'C.X' is not static; use it through a value of type 'C'")]
    [InlineData("C() === \"\"", "SILK2020 3:19: Operator '===' cannot be applied to operands of type 'C' and 'String'")]
    [InlineData("C() === 1", "SILK2020 3:19: Operator '===' cannot be applied to operands of type 'C' and 'Int'")]
    [InlineData("C() && true", "SILK2020 3:19: Operator '&&' cannot be applied to operands of type 'C' and 'Bool'")]
    public void ErrorThatABaseTypeCannotCause_IsReported(string statement, string error)
        => AssertErrors(
            $"class C(var X: Int = 1) : Base()\nclass Base\nfunc Main() {{ {statement} }}",
            "SILK2186 1:27: Class 'Base' is final and cannot be extended; declare it 'open' to allow subclasses",
            error);

    [Fact]
    public void CallThatDoesNotFit_InAClassWithoutBaseTypes_IsReported()
        => AssertErrors(
            "class C { func Own(n: Int) { Help(1); Own(\"\") } }\nfunc Help(s: String) { }\nfunc Main() { C() === \"\" }",
            "SILK2007 1:35: Argument for parameter 's' of 'Help': cannot convert type 'Int' to 'String'\n1:35: use a template to convert it, as in '\"${1}\"'",
            "SILK2007 1:43: Argument for parameter 'n' of 'C.Own': cannot convert type 'String' to 'Int'",
            "SILK2020 3:19: Operator '===' cannot be applied to operands of type 'C' and 'String'");

    [Theory]
    [InlineData("func ToString(): String = \"\"", "SILK2122 2:6: 'ToString' must be marked 'override' because it overrides 'Any.ToString'")]
    [InlineData("func GetHashCode(): Int = 1", "SILK2122 2:6: 'GetHashCode' must be marked 'override' because it overrides 'Any.GetHashCode'")]
    [InlineData("func Equals(other: Any): Bool = true", "SILK2125 2:6: 'Equals(Any)' overrides nothing; 'Any' declares 'Equals(Any?)'")]
    [InlineData("func GetType(): Int = 1", "SILK2129 2:6: 'GetType' would hide the inherited method 'Any.GetType'")]
    [InlineData("func Finalize() { }", "SILK2129 2:6: 'Finalize' would hide the inherited method 'Any.Finalize'")]
    [InlineData("func MemberwiseClone(): Any = self", "SILK2129 2:6: 'MemberwiseClone' would hide the inherited method 'Any.MemberwiseClone'")]
    [InlineData("func ReferenceEquals(a: Any, b: Any): Bool = true", "SILK2129 2:6: 'ReferenceEquals' would hide the inherited method 'Any.ReferenceEquals'")]
    [InlineData("func Equals(a: Any, b: Any): Bool = true", "SILK2129 2:6: 'Equals' would hide the inherited method 'Any.Equals'")]
    public void MethodWithTheSignatureOfOneOfAny_IsAnError(string method, string error)
        => AssertErrors($"class C {{\n{method} }}\nfunc Main() {{ C().ToString() }}", error);

    [Fact]
    public void MethodThatHidesOneOfAny_IsNotReportedAtItsUses() => AssertErrors("""
        class C {
            func Finalize() { }
            func ReferenceEquals(a: Any, b: Any): Int = 1
            func Use(): Int { Finalize(); self.Finalize(); return ReferenceEquals(1, 2) }
        }
        func Main() { C().Finalize(); C().ReferenceEquals(1, 2) + 1 }
        """,
        "SILK2129 2:10: 'Finalize' would hide the inherited method 'Any.Finalize'",
        "SILK2129 3:10: 'ReferenceEquals' would hide the inherited method 'Any.ReferenceEquals'");

    [Fact]
    public void MethodWithTheNameOfOneOfAny_AndOtherParameters_IsAnOverload() => AssertNoDiagnostics("""
        class C {
            func GetType(n: Int): Int = n
            func Finalize(n: Int): Int = n
            func MemberwiseClone(deep: Bool): C = self
            func ReferenceEquals(a: C, b: C): Int = 1
            func Equals(a: Int, b: Int): Int = 1
            func Use(): Int = GetType(1) + Finalize(1) + ReferenceEquals(self, self) + Equals(1, 2)
        }
        func Main() { C().MemberwiseClone(true).Finalize(2) }
        """);

    [Theory]
    [InlineData("Finalize")]
    [InlineData("MemberwiseClone")]
    [InlineData("ReferenceEquals")]
    public void PropertyWithTheNameOfAnotherMethodOfAny_IsAnError(string name) => AssertErrors(
        $"class C(let {name}: Int) {{ func Use(): Int = {name} + self.{name} }}\nfunc Main() {{ C(1).{name} + 1 }}",
        $"SILK2129 1:13: '{name}' would hide the inherited method 'Any.{name}'");

    [Theory]
    [InlineData("Finalize")]
    [InlineData("MemberwiseClone")]
    [InlineData("ReferenceEquals")]
    public void PropertyOfTheBodyWithTheNameOfAnotherMethodOfAny_IsAnError(string name) => AssertErrors(
        $$"""
        class C {
            var {{name}}: Int = 1
            var Other: Int
                get() = {{name}} + self.{{name}}
        }
        func Main() { C().{{name}} + 1 }
        """,
        $"SILK2129 2:9: '{name}' would hide the inherited method 'Any.{name}'");

    [Fact]
    public void NamesOfTheGeneratedMembersOfStructs_AreFreeInAClass()
        => AssertNoDiagnostics("class C(let Deconstruct: Int) { func Copy(): C = self\nfunc op_Equality(a: C, b: C): Bool = true }\nfunc Main() { C(1).Copy() }");

    [Theory]
    [InlineData("class C(let ToString: Int)", "SILK2121 1:13: A property cannot be named 'ToString', because every class has a member with that name")]
    [InlineData("class Program", "SILK2099 1:7: A type cannot be named 'Program', which is the .NET class that holds top-level functions and properties")]
    [InlineData("class C(let C: Int)", "SILK2102 1:13: A member cannot have the name of its type, 'C'")]
    [InlineData("class C(let P: Int) { func P() { } }", "SILK2003 1:28: A symbol named 'P' is already defined in this scope")]
    [InlineData("class C(p: Int) { func F(): Int = p }", "SILK2100 1:35: 'p' is only a constructor parameter; declare it with 'let' or 'var' to use it in members")]
    public void NameThatIsTaken_IsAnError(string declaration, string error)
        => AssertErrors($"{declaration}\nfunc Main() {{ }}", error);

    [Fact]
    public void AbandonedClass_DeclaresItsName()
        => AssertOnlySyntaxErrors("class Bad(let X Int)\nfunc F(b: Bad): Bad = b\nfunc Main() { let b: Bad = Bad(1); b.X; F(b); Bad.Y }");

    [Theory]
    [InlineData("class A(let X: Int) extends B { func F() { } }")]
    [InlineData("class A(\n    let X: Int\n) extends B\n{ func F() { } }")]
    [InlineData("class A(let X: Int) extends B")]
    [InlineData("class A(let X: Int)(let Y: Int) { func F() { } }")]
    [InlineData("class A private constructor(let X: Int) { func F() { } }")]
    [InlineData("class A<T> extends B { func F() { } }")]
    [InlineData("class A(let X: Int) : B with C { func F() { } }")]
    [InlineData("public struct A(let X: Int) extends B { func F() { } }")]
    public void UnexpectedTextAfterATypeHeader_AbandonsTheType_WhoseUsesReportNothing(string declaration)
    {
        AssertOnlySyntaxErrors($"class B\n{declaration}\nfunc Main() {{ let a: A = A(1); a.F(); A(1, 2).Y }}");
        AssertOnlySyntaxErrors($"class B\nclass Outer {{\n{declaration}\nfunc G() {{ A(1).F() }} }}\nfunc Main() {{ Outer.A(1).F(); Outer().G() }}");
    }

    [Theory]
    [InlineData("class A }")]
    [InlineData("class A\nfoo(1)")]
    [InlineData("class A\nfun G() { }")]
    [InlineData("class A\nimport { }")]
    [InlineData("class A import System; 1 { }")]
    [InlineData("class A { } extends B { func F() { } }")]
    public void UnexpectedTextThatDoesNotContinueATypeHeader_LeavesTheTypeBound(string declaration)
        => Assert.Equal(
            "SILK2065",
            Assert.Single(AnalyzeWithSyntaxErrors($"{declaration}\nfunc Main() {{ A().F() }}").Diagnostics).Descriptor.Id);

    [Theory]
    [InlineData("var X: Int\n    get() = 1 5\n    set(v) { }")]
    [InlineData("var X: Int get() { return 1 } set(v) { } 5")]
    public void UnexpectedTextAfterAnAccessor_AbandonsTheProperty_WhoseUsesReportNothing(string property)
    {
        AssertOnlySyntaxErrors($"class C {{\n{property}\n}}\nfunc Main() {{ C().X = 2; C().X.Y }}");
        AssertOnlySyntaxErrors($"class Outer {{\nstruct S {{\n{property}\n}}\n}}\nfunc Main() {{ var s = Outer.S(); s.X = 2 }}");
        AssertOnlySyntaxErrors($"{property}\nfunc Main() {{ X = 2 }}");
    }

    [Theory]
    [InlineData("let X: Int 1\nfunc H(a: Int) Int = a")]
    [InlineData("let X Int = 1\nfunc H(a: Int) -> Int { return a }")]
    [InlineData("var X: Int { return 1 }\nfunc H(a: Int); { }")]
    [InlineData("let X: Int 1\nfunc H(a: Int): Int = \"a\" 5")]
    public void UnexpectedTextAfterAPropertyOrFunctionHeader_AbandonsIt_AndItsUsesReportNothing(string members)
    {
        AssertOnlySyntaxErrors($"class C {{\n{members}\ninit() {{ }}\n}}\nfunc Main() {{ Print(C().H(1) + C().X) }}");
        AssertOnlySyntaxErrors($"class Outer {{\nstruct S {{\n{members}\ninit() {{ }}\n}}\n}}\nfunc Main() {{ Print(Outer.S().H(1) + Outer.S().X) }}");
        AssertOnlySyntaxErrors($"{members}\nfunc Main() {{ Print(H(1) + X) }}");
    }

    [Theory]
    [InlineData("func H(a: Int) Int = a")]
    [InlineData("func H(a: Int): Int; { return a }")]
    public void UnexpectedTextAfterAFunction_LeavesCallsOfItsOverloadsUnreported(string function)
    {
        AssertOnlySyntaxErrors($"class C {{\n{function}\nfunc H(a: String): String = a\n}}\nfunc Main() {{ Print(C().H(1)) }}");
        AssertOnlySyntaxErrors($"{function}\nfunc H(a: String): String = a\nfunc Main() {{ Print(H(1)) }}");
        AssertOnlySyntaxErrors($"{function}\nstruct H(let X: String)\nfunc Main() {{ Print(H(1)) }}");
    }

    [Theory]
    [InlineData("let init: Int = 1")]
    [InlineData("let class: Int = 1")]
    [InlineData("var func: Int = 1")]
    [InlineData("func init() { }")]
    [InlineData("func let() { }")]
    public void KeywordAsTheNameOfAMember_DeclaresNothingElse(string member)
    {
        var name = member.Split(' ', ':', '{')[1];
        AssertOnlySyntaxErrors($"class C {{\nlet A: Int\n{member}\ninit(a: Int) {{ A = a }}\n}}\nfunc Main() {{ C(1).A; C(1).{name} }}");
        AssertOnlySyntaxErrors($"class Outer {{\nstruct S {{\nlet A: Int\n{member}\ninit(a: Int) {{ A = a }}\n}}\n}}\nfunc Main() {{ Outer.S(1).A }}");
        AssertOnlySyntaxErrors($"{member}\nfunc Main() {{ }}");
    }

    [Theory]
    [InlineData("func init(a: Int) { A = a }", "C(1).A")]
    [InlineData("public func init(a: Int) { A = a }", "C(1).A")]
    [InlineData("let init(a: Int) { A = a }", "C(1).A")]
    [InlineData("func init { A = 1 }", "C().A")]
    [InlineData("func init", "C(1).A")]
    [InlineData("init: Int) { A = 1 }", "C(1).A")]
    [InlineData("func foo init(a: Int) { A = a }", "C(1).A")]
    [InlineData("func C.init(a: Int) { A = a }", "C(1).A")]
    [InlineData("C.init(a: Int) { A = a }", "C(1).A")]
    [InlineData("private self.init(a: Int) { A = a }", "C(1).A")]
    [InlineData("init() { A = 1 }\nself.subscript(i: Int): Int { return i }", "C()[0]")]
    [InlineData("func F(init(a: Int) { A = a }", "C(1).A")]
    [InlineData("let B = init(a: Int) { A = a }", "C(1).A")]
    [InlineData("let B: private init(a: Int) { A = a }", "C(1).A")]
    [InlineData("init() { A = 1 }\nfunc subscript(i: Int): Int { return 1 }", "C()[0]")]
    [InlineData("init() { A = 1 }\nfunc subscript<T>(i: T): Int { return 1 }", "C()[0]")]
    [InlineData("init() { A = 1 }\nfunc foo subscript(i: Int): Int { return 1 }", "C()[0]")]
    public void InitOrSubscriptInABrokenMember_MayStillDeclareOne(string member, string use)
    {
        AssertOnlySyntaxErrors($"class C {{\nlet A: Int\n{member}\n}}\nfunc Main() {{ Print({use}) }}");
        AssertOnlySyntaxErrors($"struct C {{\nlet A: Int\n{member}\n}}\nfunc Main() {{ Print({use}) }}");
    }

    [Theory]
    [InlineData("func F(init: Int) { }")]
    [InlineData("func F( { self.init(1) }")]
    public void InitThatDeclaresNoConstructor_LeavesTheUnassignedPropertyReported(string member)
        => Assert.Same(
            DiagnosticDescriptors.Binder.PropertyNotInitialized,
            Assert.Single(AnalyzeWithSyntaxErrors($"class C {{\nlet A: Int\n{member}\n}}\nfunc Main() {{ }}").Diagnostics).Descriptor);

    [Fact]
    public void InitInTheBracesOfABrokenProperty_DeclaresNoConstructor()
        => Assert.Same(
            DiagnosticDescriptors.Binder.TooManyArguments,
            Assert.Single(AnalyzeWithSyntaxErrors("class C {\nlet B Int = 1 { init(a: Int) { } }\n}\nfunc Main() { C(1) }").Diagnostics).Descriptor);

    [Theory]
    [InlineData(": self.init(1) { }")]
    [InlineData(": self { }")]
    [InlineData(": self(1 { }")]
    [InlineData(": super<Any>() { }")]
    [InlineData(": C(1) { }")]
    [InlineData(": self(1), self(2) { }")]
    [InlineData(": self.init(x: Int) { }")]
    [InlineData(": init(1) { }")]
    [InlineData(": init(x: Int) { }")]
    [InlineData(": private init(x: Int) { }")]
    [InlineData("=> init(x: Int) { }")]
    [InlineData("=> self.init(1)")]
    [InlineData("= self.init(1)")]
    public void ConstructorWithABrokenHeader_LeavesItsUsesUnreported(string call)
    {
        AssertOnlySyntaxErrors($"class C(let X: Int) {{\ninit(s: String){call}\n}}\nfunc Main() {{ Print(C(\"a\").X) }}");
        AssertOnlySyntaxErrors($"struct C(let X: Int) {{\ninit(s: String)\n{call}\n}}\nfunc Main() {{ Print(C(\"a\").X) }}");
    }

    [Fact]
    public void DeclarationAtTheErrorOfABrokenOne_StillDeclaresItsName()
    {
        AssertOnlySyntaxErrors("class C {\nlet A: let B: Int = 1\nfunc F(func G() { }\n}\nfunc Main() { C().B; C().G() }");
        AssertOnlySyntaxErrors("let a: let b: Int = 1\nfunc foo func Main() { Print(b) }");
    }

    [Fact]
    public void KeywordAsTheNameOfAParameter_LeavesTheUsesOfTheFunctionUnreported()
        => AssertOnlySyntaxErrors(
            "class C {\nfunc F(func: Int) { }\ninit(a: Int, class: Int) { }\n}\nfunc F(init: Int): Int = 1\nfunc Main() { C(1, 2).F(F(1)) }");

    [Fact]
    public void KeywordBeforeADeclaration_StillDeclaresItsName()
        => AssertOnlySyntaxErrors(
            "let var X: Int = 1\nfunc class Foo { }\nfunc Main() { let f: Foo = Foo()\nlet var y = 1\nPrint(X + y) }");

    [Theory]
    [InlineData("class C")]
    [InlineData("struct C")]
    public void LetOrVarOnAParameter_DeclaresNoProperty(string type)
    {
        const string members = "init(var Age: Int, let B: Int) { }\nvar Age: Int = 1\nfunc F(let a: Int): Int = a";
        AssertOnlySyntaxErrors($"{type} {{\n{members}\n}}\nfunc Main() {{ C(1, 2).F(1) }}");
        AssertOnlySyntaxErrors($"class Outer {{\n{type} {{\n{members}\n}}\n}}\nfunc Main() {{ Outer.C(1, 2).F(1) }}");
    }

    [Fact]
    public void LetOrVarOnAParameterOfATopLevelFunction_DeclaresNoProperty()
        => AssertOnlySyntaxErrors("func F(let a: Int, var b: Int): Int = a\nvar a: Int = 1\nfunc Main() { a = F(1, 2) }");

    [Fact]
    public void StructThatContainsItselfThroughAClass_IsNoCycle()
        => AssertNoDiagnostics("struct S(let C: C)\nclass C(var S: S, var Other: C)\nfunc Main() { }");

    [Fact]
    public void ClassNamedLikeABuiltInOrImportedType_HidesIt()
    {
        var program = AssertNoDiagnostics("""
            import System.Text
            class String(let N: Int)
            class StringBuilder(let N: Int)
            func F(s: String, b: StringBuilder): Int = s.N + b.N
            func Main() { }
            """);

        Assert.Equal(["String", "StringBuilder"], program.Types.Select(static type => type.Symbol.Name));
        Assert.Equal<TypeSymbol>(
            program.Types.Select(static type => type.Symbol),
            program.Functions.Single(static function => function.Symbol.Name == "F").Symbol.Parameters.Select(static parameter => parameter.Type));
    }

    [Fact]
    public void DefaultOfAMethod_CannotAssignAProperty()
        => AssertErrors(
            "class A(var Count: Int) {\nfunc F(n: Int = Count++) { } }\nfunc Main() { }",
            "SILK2087 2:17: Cannot change 'Count' because a default value cannot change 'self'");

    [Theory]
    [InlineData("a === b", "===", "A", "B")]
    [InlineData("a == b", "==", "A", "B")]
    [InlineData("a !== v", "!==", "A", "Version")]
    [InlineData("a === x", "===", "A", "Any")]
    public void ComparisonOfAnObject_ThatItsTypesDoNotAllow_IsAnError(string comparison, string op, string left, string right)
        => AssertErrors(
            $"class A\nclass B\nfunc F(a: A, b: B, v: System.Version, x: Any) {{\n{comparison} }}\nfunc Main() {{ }}",
            $"SILK2020 4:3: Operator '{op}' cannot be applied to operands of type '{left}' and '{right}'");
}

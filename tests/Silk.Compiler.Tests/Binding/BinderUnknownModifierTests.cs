using Silk.Compiler.Diagnostics;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Declarations after a word that Silk does not have, such as a misspelled or foreign modifier, which the parser has
/// reported. Nothing more is reported that depends on which modifier was meant.
/// </summary>
public sealed class BinderUnknownModifierTests
{
    [Theory]
    [InlineData("overide func Speak(): String = \"woof\"")]
    [InlineData("public overide func Speak(): String = \"woof\"")]
    [InlineData("overide public func Speak(): String = \"woof\"")]
    [InlineData("@Override func Speak(): String = \"woof\"")]
    [InlineData("new func Speak(): String = \"woof\"")]
    [InlineData("overide let Name: String = \"dog\"")]
    [InlineData("new let Sound: String = \"woof\"")]
    public void MemberAfterAnUnknownModifier_MayOverrideOrHide(string member)
        => AssertSyntaxErrors(1, $$"""
            open class Animal {
                open func Speak(): String = "..."
                open let Name: String = "animal"
                let Sound: String = "..."
            }
            class Dog : Animal() { {{member}} }
            func Main() { Print(Dog().Speak() + Dog().Name + Dog().Sound) }
            """);

    [Theory]
    [InlineData("virtual func Speak(): String = \"...\"", "override func Speak(): String = \"woof\"")]
    [InlineData("abstrct func Speak(): String", "override func Speak(): String = \"woof\"")]
    [InlineData("virtual let Speak: String = \"...\"", "override let Speak: String = \"woof\"")]
    [InlineData("abstrct let Speak: String", "override let Speak: String = \"woof\"")]
    [InlineData("abstrct let Speak: String", "")]
    [InlineData("lateinit var Speak: String", "")]
    public void MemberAfterAnUnknownModifier_MayBeOverriddenAndNeedsNoBody(string member, string overriding)
        => AssertSyntaxErrors(1, $"abstract class Animal {{ {member} }}\nclass Dog : Animal() {{ {overriding} }}\nfunc Main() {{ Print(Dog().Speak) }}");

    [Theory]
    [InlineData("class C : I { overide func I.F(): Int = 1 }")]
    [InlineData("class C : I { overide func F(): Int = 1 }")]
    [InlineData("struct C : I { overide func F(): Int = 1 }")]
    [InlineData("struct C : I { overide func I.F(): Int = 1 }")]
    [InlineData("interface J : I { overide func F(): Int = 1 }\nclass C : J")]
    [InlineData("interface J : I { overide func I.F(): Int = 1 }\nclass C : J")]
    [InlineData("struct C : I {\nvar X: Int = 0\noverride func F(): Int = 1\noveride func ToString(): String = \"C\"\n}")]
    public void MemberAfterAnUnknownModifier_MayImplementAnother(string declarations)
        => AssertSyntaxErrors(1, $"interface I {{ func F(): Int }}\n{declarations}\nfunc Main() {{ let i: I = C(); Print(i.F()) }}");

    [Fact]
    public void MethodAfterAnUnknownModifier_MayBeMutating()
        => AssertSyntaxErrors(1, """
            struct Counter {
                var Count: Int = 0
                mutating func Reset() { Count = 0 }
                mutatng func Add() { Count = Count + 1; self.Count += 1; Reset() }
            }
            func Main() { var c = Counter(); c.Add() }
            """);

    [Theory]
    [InlineData("static func Create(): Tool = Tool()")]
    [InlineData("static let Create: Tool = Tool()")]
    [InlineData("static var Create: Tool")]
    public void MemberAfterAnUnknownModifier_MayBeStatic(string member)
    {
        var use = member.Contains("func", StringComparison.Ordinal) ? "Create()" : "Create";
        foreach (var keyword in new[] { "class", "struct" })
            AssertSyntaxErrors(1, $"{keyword} Tool {{ {member} }}\nfunc Main() {{ let tool = Tool.{use} }}");
    }

    [Fact]
    public void ClassAfterAnUnknownModifier_MayBeStatic()
    {
        AssertSyntaxErrors(1, "static class Tools { func F(): Int = 1; let X: Int = 1 }\nfunc Main() { Print(Tools.F() + Tools.X) }");
        AssertSyntaxErrors(1, "static class Tools {\nfunc F(): Int = 1\nclass A { func G(): Int = F() }\n}\nfunc Main() { }");
    }

    [Theory]
    [InlineData("privte func F(h: Hidden) { }")]
    [InlineData("privte func F(): Hidden = Hidden()")]
    [InlineData("privte let H: Hidden = Hidden()")]
    [InlineData("privte init(h: Hidden) { }")]
    public void MemberAfterAnUnknownModifier_MayHaveAnyVisibility(string member)
        => AssertSyntaxErrors(1, $"private class Hidden\npublic class A {{ {member} }}\nfunc Main() {{ }}");

    [Theory]
    [InlineData("privte func F(h: Hidden) { }")]
    [InlineData("privte let H: Hidden = Hidden()")]
    [InlineData("privte class A(let H: Hidden)")]
    [InlineData("privte class A { func F(): Hidden = Hidden() }")]
    [InlineData("privte interface A { func F(): Hidden }")]
    [InlineData("publc class A\npublic func F(): A = A()")]
    [InlineData("extern func F(): Int")]
    [InlineData("lateinit var X: Int")]
    [InlineData("publc var X: Int = 1\ninternal set")]
    public void TopLevelDeclarationAfterAnUnknownModifier_AddsNoDiagnostic(string declaration)
        => AssertSyntaxErrors(1, $"private class Hidden\n{declaration}\nfunc Main() {{ }}");

    [Theory]
    [InlineData("opne class Animal", "")]
    [InlineData("opne class Animal { open func Speak(): String = \"...\" }", "override func Speak(): String = \"woof\"")]
    [InlineData("abstrct class Animal { abstract func Speak(): String }", "override func Speak(): String = \"woof\"")]
    [InlineData("abstrct class Animal { abstract let Name: String }", "override let Name: String = \"dog\"")]
    [InlineData("public abstrct class Animal { abstract func Speak(): String }", "override func Speak(): String = \"woof\"")]
    // An abstract class may leave out members that it inherits.
    [InlineData("abstrct class Animal : I", "override func F(): Int = 1")]
    [InlineData("abstract class Base { abstract func F(): Int }\nabstrct class Animal : Base()", "override func F(): Int = 1")]
    public void ClassAfterAnUnknownModifier_MayBeOpenOrAbstract(string declaration, string member)
        => AssertSyntaxErrors(1, $"interface I {{ func F(): Int }}\n{declaration}\nclass Dog : Animal() {{ {member} }}\nfunc Main() {{ let a: Animal = Dog() }}");

    [Fact]
    public void ClassAfterAnUnknownModifier_MayHaveASubclassWithAnyInterface()
        => AssertSyntaxErrors(1, "interface I\nopne class A\nfunc F(a: A): Bool = a is I\nfunc Main() { Print(F(A())) }");

    // It may also be final, so nothing is reported that only a class with subclasses can get wrong.
    [Fact]
    public void ClassAfterAnUnknownModifier_MayBeFinal()
        => AssertSyntaxErrors(1, """
            interface I { let X: Int; func F(): Int }
            data class A : I {
                override var X: Int = 1
                    private set
                let Y: Int
                init { Y = 1; F() }
                override func F(): Int = 1
            }
            func Main() { }
            """);

    [Fact]
    public void NestedClassAfterAnUnknownModifier_MayBeOpen()
        => AssertSyntaxErrors(1, "class A {\nstatic class B { open func F() { } }\nclass C : B() { override func F() { } }\n}\nfunc Main() { A.C().F() }");

    [Fact]
    public void NestedClassAfterAnUnknownModifier_MayHoldAnObjectOfTheOuterClass()
        => AssertSyntaxErrors(1, """
            class Items {
                var Size: Int = 0
                func Clear() { }
                inner class Node { func Remove() { Size -= 1; Clear() } }
            }
            func Main() { Items().Node().Remove() }
            """);

    [Fact]
    public void MethodAfterAnUnknownModifier_MayBeAnOperator()
        => AssertSyntaxErrors(1, "struct V(let X: Int) { oprator func Plus(other: V): V = other }\nfunc Main() { let v = V(1) + V(2) }");

    [Theory]
    [InlineData("overide func F(): Int = \"a\"")]
    [InlineData("overide func F(n: Missing) { }")]
    [InlineData("overide func F() { let n: Int = \"a\" }")]
    [InlineData("overide let X: Int = \"a\"")]
    [InlineData("static class B { func F(): Int = \"a\" }")]
    [InlineData("static class B { class C { func F() { Missing() } } }")]
    [InlineData("inner class B { func F() { Missing() } }")]
    [InlineData("overide func F() { }\nfunc G(): Int = \"a\"")]
    // Which modifier the other declarations lack is known.
    [InlineData("overide func F() { }\nfunc G(): Int")]
    [InlineData("overide\nfunc G(): Int")]
    [InlineData("overide; func G(): Int")]
    public void OtherErrorsBesideAnUnknownModifier_AreReported(string member)
        => Assert.Single(AnalyzeWithSyntaxErrors($"class A {{\n{member}\n}}\nfunc Main() {{ }}").Diagnostics);

    [Theory]
    [InlineData("opne class A { func F() { } }\nclass B : A() { override func F() { } }", "SILK2196")]
    [InlineData("opne class A : I", "SILK2186")]
    public void OtherErrorsOfAClassAfterAnUnknownModifier_AreReported(string declarations, string id)
        => Assert.Equal(id, Assert.Single(AnalyzeWithSyntaxErrors($"class I\n{declarations}\nfunc Main() {{ }}").Diagnostics).Descriptor.Id);

    [Fact]
    public void DeclarationAfterATypeWithoutASeparator_HasNoUnknownModifier()
        => Assert.Contains(
            AnalyzeWithSyntaxErrors("class A { var X: Int func F(): Int }\nfunc Main() { }").Diagnostics,
            static diagnostic => diagnostic.Descriptor == DiagnosticDescriptors.Binder.MethodMissingBody);
}

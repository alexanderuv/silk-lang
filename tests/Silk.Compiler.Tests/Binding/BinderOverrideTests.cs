using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The methods of a class that override one of a base class or of <c>Any</c>, and the modifiers that allow it
/// (rules 4.8 to 4.9.6 and 4.24).
/// </summary>
public sealed class BinderOverrideTests
{
    private const string Main = "\nfunc Main() { }";

    [Theory]
    [InlineData("open func F(): Int = 1", "override func F(): Int = 2")]
    [InlineData("open func F(): Int = 1", "final override func F(): Int = 2")]
    [InlineData("open func F(): Int = 1", "abstract override func F(): Int")]
    [InlineData("open func F(): Int = 1", "public override func F(): Int = 2")]
    [InlineData("open func F(n: Int, s: String) { }", "override func F(other: Int, name: String) { }")]
    [InlineData("open func F(n: Int = 1) { }", "override func F(n: Int) { }")]
    [InlineData("abstract func F(n: Int = 1, s: String)", "override func F(other: Int, name: String) { }")]
    [InlineData("abstract func F(): Int", "override func F() = 2")]
    [InlineData("open func F() = 1.5", "override func F() = 2.5")]
    [InlineData("open func F(): A = self", "override func F(): B = self")]
    [InlineData("open func F(): A = self", "override func F() = self")]
    [InlineData("open func F(): Any = 1", "override func F(): String = \"\"")]
    [InlineData("open func F(): System.IDisposable = System.IO.StringWriter()", "override func F(): System.IO.StringWriter = System.IO.StringWriter()")]
    [InlineData("protected open func F(): Int = 1", "override func F(): Int = 2")]
    [InlineData("protected open func F(): Int = 1", "protected override func F(): Int = 2")]
    [InlineData("internal open func F(): Hidden = Hidden()", "override func F(): Hidden = Hidden()")]
    [InlineData("internal open func F(): Hidden = Hidden()", "override func F() = Hidden()")]
    [InlineData("private func F(): Int = 1", "func F(): String = \"\"")]
    [InlineData("private func F(): Int = 1", "open func F(): String = \"\"")]
    [InlineData("open func F(): Int = 1", "func F(n: Int): Int = 2")]
    [InlineData("final func F(): Int = 1", "func G(): Int = F()")]
    [InlineData("open func Equals(n: Int): Bool = true", "override func Equals(n: Int): Bool = false")]
    public void OverrideThatFits_IsAccepted(string inBase, string inSubclass)
        => AssertNoDiagnostics($"public abstract class A {{ {inBase} }}\npublic abstract class B : A() {{ {inSubclass} }}\nclass Hidden{Main}");

    /// <summary>
    /// The note is at the <c>private</c> method with the parameter types of the override, also where a closer class has another
    /// overload, and otherwise at the closest one.
    /// </summary>
    [Theory]
    [InlineData("n: Int", "1:29: 'A.F' is declared here")]
    [InlineData("s: String", "2:35: 'B.F' is declared here")]
    [InlineData("b: Bool", "2:35: 'B.F' is declared here")]
    public void OverrideOfOneOfSeveralPrivateMethods_IsReportedWithANoteAtTheOneThatFits(string parameter, string note)
        => AssertErrors(
            $"open class A {{ private func F(n: Int) {{ }} }}\nopen class B : A() {{ private func F(s: String) {{ }} }}\nclass C : B() {{ override func F({parameter}) {{ }} }}{Main}",
            $"SILK2066 3:31: 'F' is private and cannot be used here\n{note}");

    /// <summary>
    /// The position is that of the member's name, or of the modifier or type at fault.
    /// </summary>
    [Theory]
    [InlineData("open func F() { }", "func F() { }", "SILK2122 3:6: 'F' must be marked 'override' because it overrides 'A.F'\n2:11: 'A.F' is declared here")]
    [InlineData("func F() { }", "override func F() { }", "SILK2196 3:15: Cannot override 'A.F' because it is not 'open'\n2:6: 'A.F' is declared here")]
    [InlineData("final func F() { }", "override func F() { }", "SILK2196 3:15: Cannot override 'A.F' because it is marked 'final'\n2:12: 'A.F' is declared here")]
    [InlineData("func F() { }", "override func G() { }", "SILK2124 3:15: 'G' overrides nothing; no base type of 'B' has a member named 'G'")]
    [InlineData("private func F() { }", "override func F() { }", "SILK2066 3:15: 'F' is private and cannot be used here\n2:14: 'A.F' is declared here")]
    [InlineData("private let F: Int = 1", "override func F() { }", "SILK2066 3:15: 'F' is private and cannot be used here\n2:13: 'A.F' is declared here")]
    [InlineData("private class F", "override func F() { }", "SILK2066 3:15: 'F' is private and cannot be used here\n2:15: 'A.F' is declared here")]
    [InlineData("private func F(s: String) { }\nprivate func F(n: Int) { }", "override func F(n: Int) { }", "SILK2066 4:15: 'F' is private and cannot be used here\n3:14: 'A.F' is declared here")]
    [InlineData("open func F(n: Int) { }", "override func F(s: String) { }", "SILK2125 3:15: 'F(String)' overrides nothing; 'A' declares 'F(Int)'\n2:11: 'A.F' is declared here")]
    [InlineData("func F() { }\nopen func F(n: Int) { }", "override func F(s: String) { }", "SILK2125 4:15: 'F(String)' overrides nothing; 'A' declares 'F(Int)'\n3:11: 'A.F' is declared here")]
    [InlineData("func F(n: Int) { }\nopen func F(n: Long) { }", "override func F(s: String) { }", "SILK2125 4:15: 'F(String)' overrides nothing; 'A' declares 'F(Long)'\n3:11: 'A.F' is declared here")]
    [InlineData("open func F() { }\nfunc F(n: Int) { }", "override func F(s: String) { }", "SILK2125 4:15: 'F(String)' overrides nothing; 'A' declares 'F(Int)'\n3:6: 'A.F' is declared here")]
    [InlineData("open func F(n: Long) { }\nfunc F(n: Int?) { }", "override func F(n: Int) { }", "SILK2125 4:15: 'F(Int)' overrides nothing; 'A' declares 'F(Int?)'\n3:6: 'A.F' is declared here")]
    [InlineData("let F: Int = 1", "override func F(): Int = 1", "SILK2129 3:15: 'F' would hide the inherited property 'A.F'\n2:5: 'A.F' is declared here")]
    [InlineData("class F", "override func F(): Int = 1", "SILK2129 3:15: 'F' would hide the inherited type 'A.F'\n2:7: 'A.F' is declared here")]
    [InlineData("open func F(): Int = 1", "override func F(): Long = 1L", "SILK2126 3:20: 'F' returns 'Long', but 'A.F' returns 'Int'; an override returns the same type or a reference type that is a subtype of it\n2:11: 'A.F' is declared here")]
    [InlineData("open func F(): Long = 1L", "override func F(): Int = 1", "SILK2126 3:20: 'F' returns 'Int', but 'A.F' returns 'Long'; an override returns the same type or a reference type that is a subtype of it\n2:11: 'A.F' is declared here")]
    [InlineData("open func F(): Any = 1", "override func F(): Int = 1", "SILK2126 3:20: 'F' returns 'Int', but 'A.F' returns 'Any'; an override returns the same type or a reference type that is a subtype of it\n2:11: 'A.F' is declared here")]
    [InlineData("open func F(): B = B()", "override func F(): A = self", "SILK2126 3:20: 'F' returns 'A', but 'A.F' returns 'B'; an override returns the same type or a reference type that is a subtype of it\n2:11: 'A.F' is declared here")]
    [InlineData("open func F(): Int = 1", "override func F() { }", "SILK2126 3:15: 'F' returns 'Unit', but 'A.F' returns 'Int'; an override returns the same type or a reference type that is a subtype of it\n2:11: 'A.F' is declared here")]
    [InlineData("open func F(): Double = 1.0", "override func F() = 1", "SILK2197 3:15: 'F' returns the inferred type 'Int', but 'A.F' returns 'Double'; add the return type ': Double'\n2:11: 'A.F' is declared here")]
    [InlineData("open func F() = 1.0", "override func F() = 1", "SILK2197 3:15: 'F' returns the inferred type 'Int', but 'A.F' returns 'Double'; add the return type ': Double'\n2:11: 'A.F' is declared here")]
    [InlineData("open func F(): UInt8 = 1", "override func F() = 1", "SILK2197 3:15: 'F' returns the inferred type 'Int', but 'A.F' returns 'UInt8'; add the return type ': UInt8'\n2:11: 'A.F' is declared here")]
    [InlineData("open func F(): Double = 1.0", "override func F() = \"\"", "SILK2126 3:15: 'F' returns 'String', but 'A.F' returns 'Double'; an override returns the same type or a reference type that is a subtype of it\n2:11: 'A.F' is declared here")]
    [InlineData("open func F() = 1", "override func F(): String = \"\"", "SILK2126 3:20: 'F' returns 'String', but 'A.F' returns 'Int'; an override returns the same type or a reference type that is a subtype of it\n2:11: 'A.F' is declared here")]
    [InlineData("protected open func F() { }", "public override func F() { }", "SILK2163 3:1: 'F' must be 'protected' like 'A.F'\n2:21: 'A.F' is declared here")]
    [InlineData("open func F() { }", "override internal func F() { }", "SILK2163 3:10: 'F' must be 'public' like 'A.F'\n2:11: 'A.F' is declared here")]
    [InlineData("open func F() { }", "private override func F() { }", "SILK2163 3:1: 'F' must be 'public' like 'A.F'\n2:11: 'A.F' is declared here")]
    [InlineData("open func F(n: Int) { }", "override func F(n: Int = 2) { }", "SILK2199 3:26: Parameter 'n' cannot have a default value in an override; the overridden member declares the defaults\n2:11: 'A.F' is declared here")]
    [InlineData("open func F(n: Int = 1) { }", "override func F(n: Int = 2) { }", "SILK2199 3:26: Parameter 'n' cannot have a default value in an override; the overridden member declares the defaults\n2:11: 'A.F' is declared here")]
    [InlineData("open func F() { }", "open override func F() { }", "SILK2162 3:6: 'open' and 'override' cannot be combined")]
    [InlineData("open func F(n: Missing) { }", "override func F(n: Int) { }", "SILK2014 2:16: The type 'Missing' could not be found")]
    [InlineData("open func F(): Missing = 1", "override func F(): Int = 1", "SILK2014 2:16: The type 'Missing' could not be found")]
    [InlineData("open func F(n: Int) { }", "override func F(n: Missing) { }", "SILK2014 3:20: The type 'Missing' could not be found")]
    public void OverrideThatDoesNotFit_IsReportedOnce(string inBase, string inSubclass, string error)
        => AssertErrors($"open class A {{\n{inBase} }}; class B : A() {{\n{inSubclass} }}{Main}", error);

    [Fact]
    public void ErrorAboutAnOverriddenMethod_HasANoteAtIt()
    {
        AssertErrors(
            "open class A { func F() { } }\nclass B : A() { override func F() { } }" + Main,
            "SILK2196 2:31: Cannot override 'A.F' because it is not 'open'\n1:21: 'A.F' is declared here");
    }

    [Fact]
    public void FinalOverride_CannotBeOverridden_ButAnotherOverrideCan()
        => AssertErrors(
            """
            open class A { open func F() { }
            open func G() { } }
            open class B : A() { final override func F() { }
            override func G() { } }
            open class C : B()
            class D : C() { override func F() { }
            override func G() { } }
            func Main() { D().F(); D().G() }
            """,
            "SILK2196 6:31: Cannot override 'B.F' because it is marked 'final'\n3:42: 'B.F' is declared here");

    [Theory]
    [InlineData("open final func F() { }", "SILK2162 2:6: 'open' and 'final' cannot be combined")]
    [InlineData("final open func F() { }", "SILK2162 2:7: 'final' and 'open' cannot be combined")]
    [InlineData("abstract open func F()", "SILK2162 2:10: 'abstract' and 'open' cannot be combined")]
    [InlineData("final abstract func F()", "SILK2162 2:7: 'final' and 'abstract' cannot be combined")]
    [InlineData("override open func ToString(): String = \"\"", "SILK2162 2:10: 'override' and 'open' cannot be combined")]
    [InlineData("private open func F() { }", "SILK2162 2:9: 'private' and 'open' cannot be combined")]
    [InlineData("abstract private func F()", "SILK2162 2:10: 'abstract' and 'private' cannot be combined")]
    [InlineData("open final let P: Int = 1", "SILK2162 2:6: 'open' and 'final' cannot be combined")]
    [InlineData("open override let P: Int = 1", "SILK2162 2:6: 'open' and 'override' cannot be combined")]
    [InlineData("open override func F() { }", "SILK2162 2:6: 'open' and 'override' cannot be combined")]
    [InlineData("private open let P: Int = 1", "SILK2162 2:9: 'private' and 'open' cannot be combined")]
    [InlineData("abstract func F() { }", "SILK2194 2:1: Abstract member 'F' cannot have a body")]
    [InlineData("open abstract func F(): Int { }", "SILK2162 2:6: 'open' and 'abstract' cannot be combined")]
    [InlineData("private abstract func F() { }", "SILK2162 2:9: 'private' and 'abstract' cannot be combined")]
    [InlineData("abstract func F(): Int { }", "SILK2194 2:1: Abstract member 'F' cannot have a body")]
    [InlineData("abstract func F(): Int = \"\"", "SILK2194 2:1: Abstract member 'F' cannot have a body")]
    [InlineData("abstract override func ToString() = 1", "SILK2194 2:1: Abstract member 'ToString' cannot have a body")]
    [InlineData("func F()", "SILK2195 2:6: Method 'F' must have a body or be marked 'abstract'")]
    public void ModifiersOrBodyThatDoNotFit_AreReportedOnce(string member, string error)
        => AssertErrors($"abstract class A {{\n{member} }}{Main}", error);

    [Fact]
    public void OpenPropertyOfThePrimaryConstructor_NeedsAClassThatCanBeExtended()
        => AssertErrors(
            "class A(\nopen let P: Int)" + Main,
            "SILK2192 2:1: 'P' is 'open', but class 'A' cannot be extended; declare the class 'open' or 'abstract'");

    [Theory]
    [InlineData("", "open func F() { }", "SILK2192 2:1: 'F' is 'open', but class 'A' cannot be extended; declare the class 'open' or 'abstract'")]
    [InlineData("final", "open func F() { }", "SILK2192 2:1: 'F' is 'open', but class 'A' cannot be extended; declare the class 'open' or 'abstract'")]
    [InlineData("", "open let P: Int = 1", "SILK2192 2:1: 'P' is 'open', but class 'A' cannot be extended; declare the class 'open' or 'abstract'")]
    [InlineData("", "abstract func F()", "SILK2193 2:1: 'F' is 'abstract', but class 'A' is not; declare the class 'abstract'")]
    [InlineData("", "abstract func F() { }", "SILK2193 2:1: 'F' is 'abstract', but class 'A' is not; declare the class 'abstract'")]
    [InlineData("open", "abstract func F(): Int", "SILK2193 2:1: 'F' is 'abstract', but class 'A' is not; declare the class 'abstract'")]
    [InlineData("", "abstract override func ToString(): String", "SILK2193 2:1: 'ToString' is 'abstract', but class 'A' is not; declare the class 'abstract'")]
    public void OpenOrAbstractMember_NeedsAClassThatCanBeExtended(string modifier, string member, string error)
        => AssertErrors($"{modifier} class A {{\n{member} }}\nfunc Main() {{ A().ToString() }}", error);

    [Theory]
    [InlineData("class B : A()", "'A.F()', 'A.G(Int, A): Double' and 'A.H(): String'")]
    [InlineData("class B : A() { override func G(n: Int, a: A): Double = 1.0 }", "'A.F()' and 'A.H(): String'")]
    [InlineData("class B : M()\nabstract class M : A() { override func F() { }\nabstract override func H(): String\nabstract func I() }", "'A.G(Int, A): Double', 'M.H(): String' and 'M.I()'")]
    public void ClassThatLeavesOutAbstractMethods_IsReportedAtItsName(string types, string members)
        => AssertErrors(
            $"{types}\nabstract class A {{ abstract func F()\nabstract func G(n: Int, a: A): Double\nabstract func H(): String }}\nfunc Main() {{ B() }}",
            $"SILK2198 1:7: 'B' does not implement {members}");

    /// <summary>
    /// An abstract member of a .NET class is left out only where neither the class nor one between overrides it.
    /// </summary>
    [Theory]
    [InlineData("System.IO.TextWriter()", "override var Encoding: System.Text.Encoding get() = System.Text.Encoding.UTF8", "TextWriter.Encoding: Encoding")]
    [InlineData("Microsoft.Win32.SafeHandles.SafeHandleZeroOrMinusOneIsInvalid(true)", "override func ReleaseHandle(): Bool = true", "SafeHandle.ReleaseHandle(): Bool")]
    public void ClassThatLeavesOutAnAbstractDotNetMember_IsReportedAtItsName(string baseClass, string member, string signature)
        => AssertErrors(
            $"class A : {baseClass}\nclass B : {baseClass} {{ {member} }}\nabstract class C : {baseClass} {{ {member} }}\nclass D : C(){Main}",
            $"SILK2198 1:7: 'A' does not implement '{signature}'");

    [Fact]
    public void AbstractOverride_MakesTheMethodAbstractAgain()
        => AssertErrors(
            "abstract class A { abstract override func ToString(): String }\nabstract class B : A()\nclass C : B()\nclass D : B() { override func ToString(): String = \"\" }" + Main,
            "SILK2198 3:7: 'C' does not implement 'A.ToString(): String'");

    /// <summary>
    /// An override is right once the overridden method has been corrected.
    /// </summary>
    [Theory]
    [InlineData("func F() { }", "SILK2122 2:27: 'F' must be marked 'override' because it overrides 'A.F'\n1:26: 'A.F' is declared here")]
    [InlineData("private override func F() { }", "SILK2163 2:22: 'F' must be 'public' like 'A.F'\n1:26: 'A.F' is declared here")]
    [InlineData("override func F(): Int = 1", "SILK2126 2:41: 'F' returns 'Int', but 'A.F' returns 'Unit'; an override returns the same type or a reference type that is a subtype of it\n1:26: 'A.F' is declared here")]
    [InlineData("override func F() = 1", "SILK2126 2:36: 'F' returns 'Int', but 'A.F' returns 'Unit'; an override returns the same type or a reference type that is a subtype of it\n1:26: 'A.F' is declared here")]
    [InlineData("override final open func F() { }", "SILK2162 2:37: 'override' and 'open' cannot be combined")]
    public void OverrideOfAMethodWithAnError_IsNotReported(string inMiddle, string error)
        => AssertErrors($"open class A {{ open func F() {{ }} }}\nopen class B : A() {{ {inMiddle} }}\nclass C : B() {{ override func F() {{ }} }}\nfunc Main() {{ C().F() }}", error);

    /// <summary>
    /// A method whose own declaration is reported is not compared with an override below it, which is compared with the
    /// method that the reported one would have overridden.
    /// </summary>
    [Theory]
    [InlineData("open func F(): Int = 1", "func F(): String = \"\"", "SILK2122 3:6: 'F' must be marked 'override' because it overrides 'A.F'\n2:11: 'A.F' is declared here")]
    [InlineData("open func F() = 1", "func F() = \"\"", "SILK2122 3:6: 'F' must be marked 'override' because it overrides 'A.F'\n2:11: 'A.F' is declared here")]
    [InlineData("open func F(): Int = 1", "final func F(): Int = 2", "SILK2122 3:12: 'F' must be marked 'override' because it overrides 'A.F'\n2:11: 'A.F' is declared here")]
    [InlineData("abstract func F(): Int", "abstract func F(): String", "SILK2122 3:15: 'F' must be marked 'override' because it overrides 'A.F'\n2:15: 'A.F' is declared here")]
    [InlineData("open func F(): Any = 1", "private override func F(): String = \"\"", "SILK2163 3:1: 'F' must be 'public' like 'A.F'\n2:11: 'A.F' is declared here", "Any")]
    [InlineData("func F(): Int = 1", "override func F(): String = \"\"", "SILK2196 3:15: Cannot override 'A.F' because it is not 'open'\n2:6: 'A.F' is declared here")]
    [InlineData("func F(): Int = 1", "override func F(): Int = 1", "SILK2196 3:15: Cannot override 'A.F' because it is not 'open'\n2:6: 'A.F' is declared here")]
    [InlineData("func F(): Int = 1", "func F(): Int = 2", "SILK2129 3:6: 'F' would hide the inherited method 'A.F'\n2:6: 'A.F' is declared here")]
    [InlineData("func F(): Int = 1", "open func F(): String = \"\"", "SILK2129 3:11: 'F' would hide the inherited method 'A.F'\n2:6: 'A.F' is declared here")]
    [InlineData("", "override func F(): String = \"\"", "SILK2124 3:15: 'F' overrides nothing; no base type of 'B' has a member named 'F'")]
    public void OverrideBelowAMethodWithAnError_IsNotReported(string inBase, string inMiddle, string error, string type = "Int")
    {
        AssertErrors($"abstract class A {{\n{inBase} }}; abstract class B : A() {{\n{inMiddle} }}; class C : B() {{ override func F(): {type} = 3 }}{Main}", error);

        // Neither is one further down, also where the type is inferred.
        AssertErrors(
            $"abstract class A {{\n{inBase} }}; abstract class B : A() {{\n{inMiddle} }}; open class C : B() {{ override func F(): {type} = 3 }}; class D : C() {{ override func F(){(type == "Int" ? "" : $": {type}")} = 4 }}{Main}",
            error);
    }

    /// <summary>
    /// An override that does not fit the first method either is not reported before the one in the middle is right.
    /// </summary>
    [Theory]
    [InlineData("func F(): String = \"\"", "SILK2122 2:27: 'F' must be marked 'override' because it overrides 'A.F'")]
    [InlineData("private override func F(): Int = 1", "SILK2163 2:22: 'F' must be 'public' like 'A.F'")]
    public void WrongOverrideBelowAMethodWithAnError_IsNotReported(string inMiddle, string error)
        => AssertErrors(
            $"open class A {{ open func F(): Int = 1 }}\nopen class B : A() {{ {inMiddle} }}\nclass C : B() {{ override func F(): String = \"\" }}\nclass D : B() {{ private override func F() = 1 }}{Main}",
            $"{error}\n1:26: 'A.F' is declared here");

    /// <summary>
    /// Only the first of two methods without <c>override</c> is reported.
    /// </summary>
    [Theory]
    [InlineData("func F(): String = \"\"")]
    [InlineData("final func F(): Int = 2")]
    public void MethodWithoutOverrideBelowAnother_IsNotReported(string inMiddle)
        => AssertErrors(
            $"open class A {{ open func F(): Int = 1 }}\nopen class B : A() {{\n{inMiddle} }}\nclass C : B() {{ func F(): Int = 3 }}{Main}",
            $"SILK2122 3:{inMiddle.IndexOf('F', StringComparison.Ordinal) + 1}: 'F' must be marked 'override' because it overrides 'A.F'\n1:26: 'A.F' is declared here");

    /// <summary>
    /// The comparison that waits for inferred types also stops below a reported method.
    /// </summary>
    [Fact]
    public void OverridesOfAnInferredTypeBelowAMethodWithAnError_AreNotReported()
        => AssertErrors(
            """
            open class A { open func F() = 1 }
            open class B : A() { func F(): Bool = true }
            open class C : B() { override func F() = "" }
            open class D : C() { override func F() = 2 }
            class E : D() { override func F(): Double = 1.0 }
            """ + Main,
            "SILK2122 2:27: 'F' must be marked 'override' because it overrides 'A.F'\n1:26: 'A.F' is declared here");

    /// <summary>
    /// A class that is not abstract has nothing to implement where the abstract method is wrong.
    /// </summary>
    [Fact]
    public void AbstractMethodWithAnError_IsNotMissing()
        => AssertErrors(
            "abstract class A { protected abstract func F(): Int }\nabstract class B : A() { public abstract override func F(): Int }\nclass C : B() { override func F(): Int = 1 }\nclass D : B()" + Main,
            "SILK2163 2:26: 'F' must be 'protected' like 'A.F'\n1:44: 'A.F' is declared here");

    /// <summary>
    /// Nothing is compared with a method whose name is taken, and the abstract method is not missing below it.
    /// </summary>
    [Theory]
    [InlineData("func F(): Int = 2")]
    [InlineData("func F(): String = \"\"")]
    [InlineData("override func F(): String = \"\"")]
    [InlineData("abstract func F(): String")]
    public void OverrideBelowAMethodWhoseNameIsTaken_IsNotReported(string inMiddle)
        => AssertErrors(
            $"abstract class A {{ abstract func F(): Int }}\nabstract class B : A() {{ let F: Int = 1\n{inMiddle} }}\nopen class C : B() {{ override func F() = \"\" }}\nclass D : C() {{ override func F(): Int = 3 }}\nclass E : B() {{ override func F(): Int = 3 }}{Main}",
            $"SILK2003 3:{inMiddle.IndexOf('F', StringComparison.Ordinal) + 1}: A symbol named 'F' is already defined in this scope");

    /// <summary>
    /// The first method may be one of .NET.
    /// </summary>
    [Fact]
    public void OverrideBelowAMethodThatShouldOverrideOneOfDotNet_IsNotReported()
        => AssertErrors(
            "open class B : System.IO.StringWriter() { func Flush(): Int = 1 }\nclass C : B() { override func Flush() { } }\nclass D : B() { func Flush() { } }" + Main,
            "SILK2122 1:48: 'Flush' must be marked 'override' because it overrides 'TextWriter.Flush'");

    /// <summary>
    /// The type of the overridden method is still being inferred when that of the override is known.
    /// </summary>
    [Fact]
    public void OverrideThatTheOverriddenMethodCalls_IsCheckedOnceBothTypesAreKnown()
        => AssertErrors(
            "open class A { open func F() = B().F().Length }\nclass B : A() { override func F() = \"a\" }" + Main,
            "SILK2126 2:31: 'F' returns 'String', but 'A.F' returns 'Int'; an override returns the same type or a reference type that is a subtype of it\n1:26: 'A.F' is declared here");

    /// <summary>
    /// The type of the overridden method is inferred first, and the overrides below a wrong one are compared with it.
    /// </summary>
    [Fact]
    public void OverrideOfAnInferredMethod_IsNotReportedAtItsUses_NorAtTheOverridesBelowIt()
        => AssertErrors(
            """
            class C : B() { override func F(): Double = 1.0 }
            open class B : A() { override func F(): String = "" }
            class D : A() { override func F() = "" }
            open class A { open func F() = 1.0 }
            func Main() { let d: Double = D().F(); let c: Double = C().F() }
            """,
            "SILK2126 2:41: 'F' returns 'String', but 'A.F' returns 'Double'; an override returns the same type or a reference type that is a subtype of it\n4:26: 'A.F' is declared here",
            "SILK2126 3:31: 'F' returns 'String', but 'A.F' returns 'Double'; an override returns the same type or a reference type that is a subtype of it\n4:26: 'A.F' is declared here");

    /// <summary>
    /// The method in the middle is compared before the ones below it, also where the type of the first one is known late.
    /// </summary>
    [Theory]
    [InlineData("1", "override func F(): String = \"\"", "SILK2126 2:41: 'F' returns 'String'")]
    [InlineData("1", "override func F(): Long = 2L", "SILK2126 2:41: 'F' returns 'Long'")]
    [InlineData("1", "override func F() = \"\"", "SILK2126 2:36: 'F' returns 'String'")]
    [InlineData("B().F().Length", "override func F() = \"\"", "SILK2126 2:36: 'F' returns 'String'")]
    [InlineData("B().F().Length", "override func F(): String = \"\"", "SILK2126 2:41: 'F' returns 'String'")]
    public void InferredOverrideBelowAWrongOne_IsNotReported(string body, string inMiddle, string error)
        => AssertErrors(
            $"open class A {{ open func F() = {body} }}\nopen class B : A() {{ {inMiddle} }}\nclass C : B() {{ override func F() = 2 }}\nclass D : B() {{ override func F() = \"\" }}\nfunc Main() {{ let n: Int = C().F() }}",
            $"{error}, but 'A.F' returns 'Int'; an override returns the same type or a reference type that is a subtype of it\n1:26: 'A.F' is declared here");

    /// <summary>
    /// The binder needs the types of these properties before it binds any body.
    /// </summary>
    [Theory]
    [InlineData("struct S { let P = B().F() }")]
    [InlineData("class S { var P = B().F(); func set_P(x: String) { } }")]
    public void OverrideOfAnInferredMethod_IsNotReportedAtAPropertyThatUsesIt(string type)
        => AssertErrors(
            $"open class A {{ open func F() = 1.0 }}\nclass B : A() {{ override func F() = \"\" }}\n{type}\nfunc Main() {{ let d: Double = S().P; let e: Double = B().F() }}",
            "SILK2126 2:31: 'F' returns 'String', but 'A.F' returns 'Double'; an override returns the same type or a reference type that is a subtype of it\n1:26: 'A.F' is declared here");

    /// <summary>
    /// The visibility is that of the overridden method, whatever the modifier says.
    /// </summary>
    [Fact]
    public void OverrideWithAWrongVisibility_IsNotReportedForTheTypesItShows()
        => AssertErrors(
            "public open class A { internal open func F(): H = H() }\npublic open class B : A() { public override func F(): H = H() }\npublic class C : B() { internal override func F(): H = H() }\nclass H" + Main,
            "SILK2163 2:29: 'F' must be 'internal' like 'A.F'\n1:42: 'A.F' is declared here");

    /// <summary>
    /// The method may be meant to be <c>abstract</c>.
    /// </summary>
    [Theory]
    [InlineData("override func F(): Int = 1")]
    [InlineData("override func F() = 1")]
    [InlineData("func F(): Int = 1")]
    public void OverrideOfAMethodWithoutABody_IsNotReported(string method)
        => AssertErrors(
            $"abstract class A {{ func F(): Int }}\nclass B : A() {{ {method} }}\nfunc Main() {{ let n: Int = B().F() }}",
            "SILK2195 1:25: Method 'F' must have a body or be marked 'abstract'");

    [Theory]
    [InlineData("private open func F() { }", "SILK2162 1:28: 'private' and 'open' cannot be combined")]
    [InlineData("private abstract func F()", "SILK2162 1:28: 'private' and 'abstract' cannot be combined")]
    public void OverrideOfAPrivateMethodThatIsMeantToBeOverridden_IsNotReported(string method, string error)
        => AssertErrors($"abstract class A {{ {method} }}\nclass B : A() {{ override func F() {{ }} }}{Main}", error);

    /// <summary>
    /// No method is linked to a <c>private</c> one with an error, so a call never finds two overrides of it.
    /// </summary>
    [Theory]
    [InlineData("private func F(): Int", "override func F(): Int = 2", "SILK2195 2:14: Method 'F' must have a body or be marked 'abstract'")]
    [InlineData("private func F(): Int", "let F: Int = 1; func F(): Int = 2", "SILK2195 2:14: Method 'F' must have a body or be marked 'abstract'", "SILK2003 4:22: A symbol named 'F' is already defined in this scope")]
    [InlineData("private func F(): Int", "class F { }; func F(): Int = 2", "SILK2195 2:14: Method 'F' must have a body or be marked 'abstract'", "SILK2003 4:19: A symbol named 'F' is already defined in this scope")]
    [InlineData("private override func F(): Int = 1", "override func F(): Int = 2", "SILK2124 2:23: 'F' overrides nothing; no base type of 'A' has a member named 'F'")]
    [InlineData("private final override func F(): Int = 1", "override func F(): Int = 2", "SILK2124 2:29: 'F' overrides nothing; no base type of 'A' has a member named 'F'")]
    [InlineData("let F: Int = 1; private func F(): Int = 1", "override func F(): Int = 2", "SILK2003 2:30: A symbol named 'F' is already defined in this scope")]
    [InlineData("class F { }; private func F(): Int = 1", "override func F(): Int = 2", "SILK2003 2:27: A symbol named 'F' is already defined in this scope")]
    [InlineData("let F: Int = 1; private func F(): Int = 1", "private override func F(): Int = 2", "SILK2003 2:30: A symbol named 'F' is already defined in this scope")]
    public void PrivateMethodWithAnError_IsLinkedToNoOverride(string method, string inMiddle, params string[] errors)
        => AssertErrors(
            $"open class A {{\n{method}\nopen class B : A() {{\n{inMiddle} }}\nopen class C : B() {{ override func F(): Int = 3\nfunc H(c: C): Int = c.F() }} }}{Main}",
            errors);

    /// <summary>
    /// The same holds for one that has the error because of its own base class.
    /// </summary>
    [Theory]
    [InlineData("Z", "private func F() { }", "SILK2129 2:14: 'F' would hide the inherited method 'Z.F'\n5:21: 'Z.F' is declared here")]
    [InlineData("Y", "private func F() { }", "SILK2129 2:14: 'F' would hide the inherited property 'Y.F'\n6:20: 'Y.F' is declared here")]
    [InlineData("Missing", "private override func F() { }", "SILK2014 1:16: The type 'Missing' could not be found")]
    [InlineData("System.IO.StringWriter", "private func Flush() { }", "SILK2122 2:14: 'Flush' must be marked 'override' because it overrides 'TextWriter.Flush'")]
    [InlineData("System.IO.StringWriter", "private override func Flush() { }", "SILK2163 2:1: 'Flush' must be 'public' like 'TextWriter.Flush'")]
    public void PrivateMethodThatDoesNotFitItsBaseClass_IsLinkedToNoOverride(string baseClass, string method, string error)
    {
        var name = method.Contains("Flush", StringComparison.Ordinal) ? "Flush" : "F";
        AssertErrors(
            $"open class A : {baseClass}() {{\n{method}\nopen class B : A() {{ override func {name}() {{ }} }}\nopen class C : B() {{ override func {name}() {{ }}; func H(c: C) {{ c.{name}() }} }} }}\nopen class Z {{ func F() {{ }} }}\nopen class Y {{ let F: Int = 1 }}{Main}",
            error);
    }

    /// <summary>
    /// How visible the overrides are meant to be is not known, and they still have the default values.
    /// </summary>
    [Theory]
    [InlineData("", "private func F(n: Int = 1): Hidden", "", "SILK2195 2:14: Method 'F' must have a body or be marked 'abstract'")]
    [InlineData("", "private func F(n: Int = 1): Hidden", "public ", "SILK2195 2:14: Method 'F' must have a body or be marked 'abstract'")]
    [InlineData(" : Missing()", "private override func F(n: Int): Hidden = Hidden()", "", "SILK2014 1:23: The type 'Missing' could not be found")]
    public void OverridesOfAPrivateMethodWithAnError_AreNotReportedForTheirVisibilityOrDefaults(string baseClass, string method, string modifier, string error)
    {
        var argument = baseClass.Length == 0 ? "" : "1";
        AssertErrors(
            $"public open class A{baseClass} {{\n{method}\npublic open class B : A() {{ {modifier}override func F(n: Int): Hidden = Hidden()\nfunc G() {{ F({argument}) }} }}\npublic open class C : B() {{ override func F(n: Int): Hidden = Hidden()\nfunc H() {{ F({argument}) }} }}\npublic class D : C() {{ private override func F(n: Int) = Hidden() }} }}\nclass Hidden{Main}",
            error);
    }

    /// <summary>
    /// No subclass sees a <c>private</c> method, so the error at its modifiers is the only one.
    /// </summary>
    [Fact]
    public void PrivateAbstractMethod_IsNotMissedInASubclass()
        => AssertErrors(
            "abstract class A { private abstract func F() }\nclass B : A()" + Main,
            "SILK2162 1:28: 'private' and 'abstract' cannot be combined");

    [Fact]
    public void AbstractMethodWithABodyThatGivesItsType_IsNotMissedInASubclass()
        => AssertErrors("abstract class A { abstract func F() = 1 }\nclass B : A()" + Main, "SILK2194 1:20: Abstract member 'F' cannot have a body");

    /// <summary>
    /// Another error of the class explains why the abstract method is not overridden, or the base class has the error.
    /// </summary>
    [Theory]
    [InlineData("class B : A() { func F() { } }", "SILK2122 2:22: 'F' must be marked 'override' because it overrides 'A.F'\n1:34: 'A.F' is declared here")]
    [InlineData("class B : A() { override func F(n: Int) { } }", "SILK2125 2:31: 'F(Int)' overrides nothing; 'A' declares 'F()'\n1:34: 'A.F' is declared here")]
    [InlineData("open class B : A()\nclass C : B()", "SILK2198 2:12: 'B' does not implement 'A.F()'")]
    [InlineData("class B : A(), Missing", "SILK2014 2:16: The type 'Missing' could not be found")]
    public void MissingOverride_IsNotReportedAfterItsCause(string types, string error)
        => AssertErrors($"abstract class A {{ abstract func F() }}\n{types}{Main}", error);

    [Theory]
    [InlineData("override func Finalize() { }", "Finalize", "Silk does not support finalizers")]
    [InlineData("override func MemberwiseClone(): Any = 1", "MemberwiseClone", "it is not virtual in .NET")]
    [InlineData("override func ReferenceEquals(a: Any, b: Any): Bool = true", "ReferenceEquals", "it is not virtual in .NET")]
    public void OtherMethodOfAny_CannotBeOverridden(string method, string name, string reason)
    {
        AssertErrors($"class C {{\n{method} }}\nfunc Main() {{ C().{name}() }}", $"SILK2196 2:15: Cannot override 'Any.{name}' because {reason}");
        AssertErrors($"struct S {{\n{method} }}\nfunc Main() {{ S().{name}() }}", $"SILK2196 2:15: Cannot override 'Any.{name}' because {reason}");
    }

    /// <summary>
    /// The error names the member that is most like the override: one that differs only in <c>?</c>, then one with as many
    /// parameters, then any other. Among equals, one that can be overridden comes first, then the closest base class, and then
    /// the interfaces as they are listed. A .NET one with a signature that Silk cannot show comes after those, and a static one last.
    /// </summary>
    [Theory]
    // Only '?' differs.
    [InlineData("class C : IFormattable", "override func ToString(a: String, b: IFormatProvider?)", "SILK2125 6:15: 'ToString(String, IFormatProvider?)' overrides nothing; 'IFormattable' declares 'ToString(String?, IFormatProvider?)'")]
    [InlineData("class C : I", "override func ToString(a: String)", "SILK2125 6:15: 'ToString(String)' overrides nothing; 'I' declares 'ToString(String?)'\n1:20: 'I.ToString' is declared here")]
    [InlineData("struct C : IFormattable", "override func ToString(a: String, b: IFormatProvider?)", "SILK2125 6:15: 'ToString(String, IFormatProvider?)' overrides nothing; 'IFormattable' declares 'ToString(String?, IFormatProvider?)'")]
    [InlineData("struct C : I", "override func ToString(a: String)", "SILK2125 6:15: 'ToString(String)' overrides nothing; 'I' declares 'ToString(String?)'\n1:20: 'I.ToString' is declared here")]
    [InlineData("interface C : IFormattable", "override func ToString(a: String, b: IFormatProvider?)", "SILK2125 6:15: 'ToString(String, IFormatProvider?)' overrides nothing; 'IFormattable' declares 'ToString(String?, IFormatProvider?)'")]
    [InlineData("interface C : I", "override func ToString(a: String)", "SILK2125 6:15: 'ToString(String)' overrides nothing; 'I' declares 'ToString(String?)'\n1:20: 'I.ToString' is declared here")]
    [InlineData("struct C : I", "override mutating func ToString(a: String)", "SILK2125 6:24: 'ToString(String)' overrides nothing; 'I' declares 'ToString(String?)'\n1:20: 'I.ToString' is declared here")]
    [InlineData("class C : B(), I", "override func F(a: String)", "SILK2125 6:15: 'F(String)' overrides nothing; 'I' declares 'F(String?)'\n1:56: 'I.F' is declared here")]
    [InlineData("class C : B(), K", "override func F(a: Long)", "SILK2125 6:15: 'F(Long)' overrides nothing; 'K' declares 'F(Long?)'\n2:20: 'K.F' is declared here")]
    [InlineData("class C : System.IO.StringWriter(), K", "override func Write(a: Int, b: Int)", "SILK2125 6:15: 'Write(Int, Int)' overrides nothing; 'K' declares 'Write(Int?, Int)'\n2:80: 'K.Write' is declared here")]
    // As many parameters.
    [InlineData("class C : I", "override func ToString(a: Int)", "SILK2125 6:15: 'ToString(Int)' overrides nothing; 'I' declares 'ToString(String?)'\n1:20: 'I.ToString' is declared here")]
    [InlineData("class C : B(), K", "override func F(a: Bool, b: Bool)", "SILK2125 6:15: 'F(Bool, Bool)' overrides nothing; 'K' declares 'F(Int, Int)'\n2:47: 'K.F' is declared here")]
    [InlineData("class C : B(), I", "override func F(a: Bool)", "SILK2125 6:15: 'F(Bool)' overrides nothing; 'B' declares 'F(Double)'\n4:32: 'B.F' is declared here")]
    [InlineData("struct C : K, I", "override func F(a: Bool)", "SILK2125 6:15: 'F(Bool)' overrides nothing; 'K' declares 'F(Long?)'\n2:20: 'K.F' is declared here")]
    [InlineData("interface C : I, K", "override func F(a: Bool)", "SILK2125 6:15: 'F(Bool)' overrides nothing; 'I' declares 'F(String?)'\n1:56: 'I.F' is declared here")]
    // Any other.
    [InlineData("class C : I", "override func ToString(a: Int, b: Int)", "SILK2125 6:15: 'ToString(Int, Int)' overrides nothing; 'Any' declares 'ToString()'")]
    [InlineData("class C : B(), I", "override func F()", "SILK2125 6:15: 'F()' overrides nothing; 'B' declares 'F(Double)'\n4:32: 'B.F' is declared here")]
    // One that Silk cannot show, or that is static.
    [InlineData("class C : System.Net.Mail.MailAddressCollection(), K", "override func Contains(a: Int)", "SILK2125 6:15: 'Contains(Int)' overrides nothing; 'K' declares 'Contains(Int, Int)'\n2:118: 'K.Contains' is declared here")]
    [InlineData("class C", "override func Equals(a: String, b: String)", "SILK2125 6:15: 'Equals(String, String)' overrides nothing; 'Any' declares 'Equals(Any?)'")]
    [InlineData("struct C", "override func Equals(a: String, b: String)", "SILK2125 6:15: 'Equals(String, String)' overrides nothing; 'Any' declares 'Equals(Any?)'")]
    public void OverrideOfNothing_NamesTheMemberThatIsMostLikeIt(string header, string method, string error)
        => AssertErrors(
            $$"""
            interface I { func ToString(a: String?): Int = 1; func F(a: String?): Int = 1 }
            interface K { func F(a: Long?): Int = 1; func F(a: Int, b: Int): Int = 1; func Write(a: Int?, b: Int): Int = 1; func Contains(a: Int, b: Int): Int = 1 }
            open class A { open func F(a: Int): Int = 1 }
            open class B : A() { open func F(a: Double): Int = 1 }
            {{header}} {
            {{method}}: Int = 1 }{{Main}}
            """,
            error);

    /// <summary>
    /// A method like one of <c>Any</c> that nobody can override is meant for the interface that has one too, which only an explicit
    /// implementation can be for (rule 4.10.6). The type has the name that it has in the program.
    /// </summary>
    [Theory]
    [InlineData("import System.Collections", "class", "IEqualityComparer", "IEqualityComparer")]
    [InlineData("import System.Collections", "struct", "IEqualityComparer", "IEqualityComparer")]
    [InlineData("import System.Collections", "class", "Comparer", "IEqualityComparer")]
    [InlineData("", "class", "System.Collections.IEqualityComparer", "System.Collections.IEqualityComparer")]
    public void OverrideOfAMethodOfAny_ThatAnInterfaceHasToo_SaysHowToImplementThat(string import, string kind, string listed, string written)
    {
        AssertErrors(Program(""), $"SILK2196 4:15: Cannot override 'Any.Equals' because it is not virtual in .NET\n4:15: to implement 'IEqualityComparer.Equals', write 'override func {written}.Equals(...)'");
        AssertNoDiagnostics(Program($"{written}."));

        string Program(string qualifier) => $$"""
            {{import}}
            interface Comparer : System.Collections.IEqualityComparer { }
            {{kind}} C(let N: Int) : {{listed}} {
            override func {{qualifier}}Equals(a: Any?, b: Any?): Bool = true
            override func GetHashCode(a: Any): Int = 1 }
            func Main() { }
            """;
    }

    /// <summary>
    /// Nothing is suggested that would be another error: the interface has an explicit implementation, or the type does not list it.
    /// </summary>
    [Fact]
    public void OverrideOfAMethodOfAny_ThatIsNotMeantForAnInterface_HasNoNote()
        => AssertErrors(
            """
            import System.Collections
            open class B : IEqualityComparer {
            override func IEqualityComparer.Equals(a: Any?, b: Any?): Bool = true
            override func Equals(a: Any?, b: Any?): Bool = true
            override func GetHashCode(a: Any): Int = 1 }
            open class D : IEqualityComparer {
            override func IEqualityComparer.Equals(a: Any?, b: Any?): Bool = true
            override func GetHashCode(a: Any): Int = 1 }
            class E : D() {
            override func Equals(a: Any?, b: Any?): Bool = true }
            func Main() { }
            """,
            "SILK2196 4:15: Cannot override 'Any.Equals' because it is not virtual in .NET",
            "SILK2196 10:15: Cannot override 'Any.Equals' because it is not virtual in .NET");

    [Theory]
    [InlineData("override func Equals(a: Any, b: Any): Bool = true", "SILK2196 2:15: Cannot override 'Any.Equals' because it is not virtual in .NET")]
    [InlineData("override func GetType(): Int = 1", "SILK2196 2:15: Cannot override 'Any.GetType' because it is not virtual in .NET")]
    [InlineData("override func Finalize(n: Int) { }", "SILK2125 2:15: 'Finalize(Int)' overrides nothing; 'Any' declares 'Finalize()'")]
    [InlineData("override func ToString(): Int = 1", "SILK2126 2:27: 'ToString' returns 'Int', but 'Any.ToString' returns 'String'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("override func GetHashCode() = \"\"", "SILK2126 2:15: 'GetHashCode' returns 'String', but 'Any.GetHashCode' returns 'Int'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("internal override func ToString(): String = \"\"", "SILK2163 2:1: 'ToString' must be 'public' like 'Any.ToString'")]
    [InlineData("override func Equals(other: Any): Bool = true", "SILK2125 2:15: 'Equals(Any)' overrides nothing; 'Any' declares 'Equals(Any?)'")]
    [InlineData("override func Equals(other: Any?): Bool = true", "SILK2358 2:15: 'C' overrides 'Equals' but not 'GetHashCode'; equal values must have equal hash codes")]
    public void OverrideOfAMethodOfAny_ThatDoesNotFit_IsReportedOnce_AndNotAtItsUses(string method, string error)
        => AssertErrors(
            $"open class C {{\n{method} }}\nclass D : C()\nfunc Main() {{ let s: String = C().ToString(); let h: Int = D().GetHashCode(); let t: System.Type = D().GetType(); let e: Bool = D().Equals(1) }}",
            error);

    /// <summary>
    /// The type decides, not how it is written.
    /// </summary>
    [Fact]
    public void OverrideOfEquals_IsKnownByItsParameterType()
    {
        AssertErrors(
            "import System\nclass A { override func Equals(o: Object?): Bool = true }\nclass B { override func Equals(o: System.Object?): Bool = true }\nfunc Main() { Print(A() == A()) }",
            "SILK2358 2:25: 'A' overrides 'Equals' but not 'GetHashCode'; equal values must have equal hash codes",
            "SILK2358 3:25: 'B' overrides 'Equals' but not 'GetHashCode'; equal values must have equal hash codes");
        AssertNoDiagnostics("class Any(let N: Int)\nopen class A { open func Equals(o: Any): Bool = false }\nclass B : A() { override func Equals(o: Any): Bool = true }" + Main);
    }

    /// <summary>
    /// A class that must implement an abstract <c>GetHashCode</c> has one error, and an abstract class that leaves it to others
    /// another one.
    /// </summary>
    [Theory]
    [InlineData("class", "SILK2198 2:7: 'D' does not implement 'A.GetHashCode(): Int'")]
    [InlineData("abstract class", "SILK2358 2:40: 'D' overrides 'Equals' but not 'GetHashCode'; equal values must have equal hash codes")]
    public void AbstractHashCode_IsLeftOutOnce(string kind, string error)
        => AssertErrors(
            $"abstract class A {{ abstract override func Equals(o: Any?): Bool; abstract override func GetHashCode(): Int }}\n{kind} D : A() {{ override func Equals(o: Any?): Bool = true }}{Main}",
            error);

    /// <summary>
    /// A <c>GetHashCode</c> that has been reported is there, so it is not reported as left out (rules 4.4.6 and 4.9.6).
    /// </summary>
    [Theory]
    [InlineData("override func GetHashCode(): Int = 1")]
    [InlineData("override func GetHashCode(seed: Int): Int = 1", "SILK2125 3:15: 'GetHashCode(Int)' overrides nothing; 'Any' declares 'GetHashCode()'")]
    [InlineData("func GetHashCode(): Int = 1", "SILK2122 3:6: 'GetHashCode' must be marked 'override' because it overrides 'Any.GetHashCode'")]
    [InlineData("override func GetHashCode(): Long = 1L", "SILK2126 3:30: 'GetHashCode' returns 'Long', but 'Any.GetHashCode' returns 'Int'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("override func GetHashCode<T>(): Int = 1", "SILK2015 3:26: A generic method is not yet supported by the compiler")]
    [InlineData("func GetHashCode(seed: Int): Int = 1", "SILK2358 2:15: 'C' overrides 'Equals' but not 'GetHashCode'; equal values must have equal hash codes")]
    [InlineData("override func Equals(other: Int): Bool = true", "SILK2125 3:15: 'Equals(Int)' overrides nothing; 'Any' declares 'Equals(Any?)'", "SILK2358 2:15: 'C' overrides 'Equals' but not 'GetHashCode'; equal values must have equal hash codes")]
    public void EqualsAndHashCode_AreOverriddenTogether(string member, params string[] errors)
    {
        foreach (var kind in new[] { "class", "struct" })
            AssertErrors($"{kind} C {{\noverride func Equals(other: Any?): Bool = true\n{member} }}{Main}", errors);
    }

    /// <summary>
    /// The methods of a .NET base class are overridden like those of a class of the program.
    /// </summary>
    [Theory]
    [InlineData("System.IO.StringWriter", "override func Flush(): Int = 1", "SILK2126 2:24: 'Flush' returns 'Int', but 'TextWriter.Flush' returns 'Unit'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("System.IO.StringWriter", "func Flush() { }", "SILK2122 2:6: 'Flush' must be marked 'override' because it overrides 'TextWriter.Flush'")]
    [InlineData("System.IO.StringWriter", "override func Dispose() { }", "SILK2196 2:15: Cannot override 'TextWriter.Dispose' because it is not virtual in .NET")]
    [InlineData("System.IO.StringWriter", "override func Encoding(): Int = 1", "SILK2129 2:15: 'Encoding' would hide the inherited property 'StringWriter.Encoding'")]
    [InlineData("System.IO.StringWriter", "override func Missing() { }", "SILK2124 2:15: 'Missing' overrides nothing; no base type of 'C' has a member named 'Missing'")]
    [InlineData("System.IO.StringWriter", "override func Finalize() { }", "SILK2196 2:15: Cannot override 'Any.Finalize' because Silk does not support finalizers")]
    public void MethodOfADotNetClass_IsReported(string baseClass, string method, string error)
        => AssertErrors($"class C : {baseClass}() {{\n{method} }}{Main}", error);

    /// <summary>
    /// What an override would override is not known when its class extends one that is not (rule 4.7.1).
    /// </summary>
    [Fact]
    public void OverrideInAClassWithAnUnknownBaseClass_IsNotReported()
        => AssertErrors(
            "open class A : Missing() { override func F(): Int = 1\noverride func GetType(): Int = 1\noverride func ToString(): String = \"\" }\nclass B : A() { override func F(): Int = 2\noverride func G() { } }\nfunc Main() { B().F(); B().G() }",
            "SILK2014 1:16: The type 'Missing' could not be found");

    /// <summary>
    /// The return type of either method may be inferred from a body that calls the other.
    /// </summary>
    [Fact]
    public void OverrideAndOverriddenMethod_CanBeInferredFromEachOther()
        => AssertErrors(
            """
            open class A { open func F() = B().F()
            open func G() = 1 }
            class B : A() { override func F() = "a"
            override func G() = A().G() }
            open class C { open func F() = D().F() }
            class D : C() { override func F() = C().F() }
            func Main() { let s: String = A().F() }
            """,
            "SILK2028 5:26: The return type of 'C.F' cannot be inferred because its body depends on it; add a return type annotation\n5:32: 'C.F' calls 'D.F' here",
            "SILK2028 6:31: The return type of 'D.F' cannot be inferred because its body depends on it; add a return type annotation\n6:37: 'D.F' calls 'C.F' here");

    [Fact]
    public void ProtectedOverride_CannotBeCalledFromOutside()
        => AssertErrors(
            "open class A { protected open func F(): Int = 1\nfunc Use(b: B): Int = b.F() }\nclass B : A() { override func F(): Int = 2\nfunc G(): Int = F() + self.F() }\nfunc Main() { B().F() }",
            "SILK2066 5:19: 'F' is protected and cannot be used here");

    [Fact]
    public void OverrideOfAMethodThatShowsALessVisibleType_IsReportedWithTheVisibilityItInherits()
        => AssertErrors(
            "public open class A { protected open func F(): Any = 1 }\npublic class B : A() { override func F(): Hidden = Hidden() }\nclass Hidden" + Main,
            "SILK2160 2:43: 'F' is 'protected' but shows the type 'Hidden', which is 'internal'");

    [Fact]
    public void CallThatFitsNoOverload_HasOneCandidateForAMethodAndItsOverrides()
    {
        var (_, diagnostics, _) = Analyze("open class A { open func F(n: Int) { }\nfunc F(s: String) { } }\nclass B : A() { override func F(m: Int) { } }\nfunc Main() { B().F(true) }");

        Assert.Equal(["Candidate: B.F(m: Int)", "Candidate: A.F(s: String)"], Assert.Single(diagnostics).Notes.Select(static note => note.Message));
    }

    /// <summary>
    /// An override may rename the parameters, and a named argument uses the names of the receiver's static type.
    /// </summary>
    [Theory]
    [InlineData("B().F(y: 1); a.F(x: 1)")]
    [InlineData("C().F(y: 1)")]
    [InlineData("B().F(x: 1)", "SILK2047 5:7: 'B.F' has no parameter named 'x'")]
    [InlineData("C().F(x: 1)", "SILK2047 5:7: 'B.F' has no parameter named 'x'")]
    [InlineData("a.F(y: 1)", "SILK2047 5:5: 'A.F' has no parameter named 'y'")]
    public void NamedArgument_UsesTheNamesOfTheStaticType(string calls, params string[] errors)
        => AssertErrors($"open class A {{ open func F(x: Int) {{ }} }}\nopen class B : A() {{ override func F(y: Int) {{ }} }}\nclass C : B()\nfunc Use(a: A) {{\n{calls} }}{Main}", errors);

    /// <summary>
    /// What an unknown base class, or one in a cycle, has is not known, so nothing that depends on it is reported. The
    /// other error is about the name of the type, where it is written again.
    /// </summary>
    [Theory]
    [InlineData("Missing", "SILK2014 1:16: The type 'Missing' could not be found", "SILK2014 11:12: The type 'Missing' could not be found")]
    [InlineData("B", "SILK2189 1:16: The base types of 'C' lead back to 'C'", "SILK2189 9:16: The base types of 'B' lead back to 'B'")]
    [InlineData("C", "SILK2189 1:16: The base types of 'C' lead back to 'C'")]
    public void UnknownOrCyclicBaseClass_IsTheOnlyErrorOfAClassThatUsesIt(string baseClass, params string[] errors)
        => AssertErrors(
            $$"""
            open class C : {{baseClass}}() {
                override func F(n: Int): Int = 1
                override func G() = Inherited(1, name: 2)
                override func ToString(): String = "$Name ${self.Other}"
                func H(n: Int = self.Count()): Int = H() + F(1) + F() + G()
                let P: Int = Inherited(H())
                class Nested { func I(c: C): Int = c.Inherited() }
            }
            open class B : C()
            func Main() {
                let b: {{baseClass}} = C()
                C().F(); C().Inherited(""); C().Name = 1; C.Shared()
            }
            """,
            errors);
}

using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The methods of a class that override one of a base class or of <c>Any</c>, and the modifiers that allow it
/// (rules 4.8 to 4.9.6 and 4.24).
/// </summary>
public sealed class BinderOverrideTests
{
    private const string Main = "\nfunc Main() { }";

    /// <summary>
    /// Asserts that <paramref name="source"/> has exactly the errors <paramref name="expected"/>, as
    /// <see cref="BinderTestHelper.AssertErrors"/> does, but without their notes, which one test checks.
    /// </summary>
    private static void AssertErrors(string source, params string[] expected)
    {
        var (_, diagnostics, text) = Analyze(source);
        Assert.Equal(expected.Order(StringComparer.Ordinal), diagnostics.Select(diagnostic =>
        {
            var (line, column) = text.GetLineAndColumn(diagnostic.Span.Start);
            return $"{diagnostic.Descriptor.Id} {line}:{column}: {diagnostic.Message}";
        }).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("open func F(): Int = 1", "override func F(): Int = 2")]
    [InlineData("open func F(): Int = 1", "final override func F(): Int = 2")]
    [InlineData("open func F(): Int = 1", "abstract override func F(): Int")]
    [InlineData("open func F(): Int = 1", "public override func F(): Int = 2")]
    [InlineData("open func F(n: Int, s: String) { }", "override func F(other: Int, name: String) { }")]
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
    /// The position is that of the member's name, or of the modifier or type at fault.
    /// </summary>
    [Theory]
    [InlineData("open func F() { }", "func F() { }", "SILK2122 3:6: 'F' must be marked 'override' because it overrides 'A.F'")]
    [InlineData("func F() { }", "override func F() { }", "SILK2196 3:15: Cannot override 'A.F' because it is not 'open'")]
    [InlineData("final func F() { }", "override func F() { }", "SILK2196 3:15: Cannot override 'A.F' because it is marked 'final'")]
    [InlineData("func F() { }", "override func G() { }", "SILK2124 3:15: 'G' overrides nothing; no base type of 'B' has a member named 'G'")]
    [InlineData("private func F() { }", "override func F() { }", "SILK2066 3:15: 'F' is private and cannot be used here")]
    [InlineData("open func F(n: Int) { }", "override func F(s: String) { }", "SILK2125 3:15: 'F(String)' overrides nothing; 'A' declares 'F(Int)'")]
    [InlineData("func F() { }\nopen func F(n: Int) { }", "override func F(s: String) { }", "SILK2125 4:15: 'F(String)' overrides nothing; 'A' declares 'F(Int)'")]
    [InlineData("let F: Int = 1", "override func F(): Int = 1", "SILK2129 3:15: 'F' would hide the inherited property 'A.F'")]
    [InlineData("class F", "override func F(): Int = 1", "SILK2129 3:15: 'F' would hide the inherited type 'A.F'")]
    [InlineData("open func F(): Int = 1", "override func F(): Long = 1L", "SILK2126 3:20: 'F' returns 'Long', but 'A.F' returns 'Int'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("open func F(): Long = 1L", "override func F(): Int = 1", "SILK2126 3:20: 'F' returns 'Int', but 'A.F' returns 'Long'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("open func F(): Any = 1", "override func F(): Int = 1", "SILK2126 3:20: 'F' returns 'Int', but 'A.F' returns 'Any'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("open func F(): B = B()", "override func F(): A = self", "SILK2126 3:20: 'F' returns 'A', but 'A.F' returns 'B'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("open func F(): Int = 1", "override func F() { }", "SILK2126 3:15: 'F' returns 'Unit', but 'A.F' returns 'Int'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("open func F(): Double = 1.0", "override func F() = 1", "SILK2197 3:15: 'F' returns the inferred type 'Int', but 'A.F' returns 'Double'; add the return type ': Double'")]
    [InlineData("open func F() = 1.0", "override func F() = 1", "SILK2197 3:15: 'F' returns the inferred type 'Int', but 'A.F' returns 'Double'; add the return type ': Double'")]
    [InlineData("open func F(): UInt8 = 1", "override func F() = 1", "SILK2197 3:15: 'F' returns the inferred type 'Int', but 'A.F' returns 'UInt8'; add the return type ': UInt8'")]
    [InlineData("open func F(): Double = 1.0", "override func F() = \"\"", "SILK2126 3:15: 'F' returns 'String', but 'A.F' returns 'Double'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("open func F() = 1", "override func F(): String = \"\"", "SILK2126 3:20: 'F' returns 'String', but 'A.F' returns 'Int'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("protected open func F() { }", "public override func F() { }", "SILK2163 3:1: 'F' must be 'protected' like 'A.F'")]
    [InlineData("open func F() { }", "override internal func F() { }", "SILK2163 3:10: 'F' must be 'public' like 'A.F'")]
    [InlineData("open func F() { }", "private override func F() { }", "SILK2163 3:1: 'F' must be 'public' like 'A.F'")]
    [InlineData("open func F(n: Int) { }", "override func F(n: Int = 2) { }", "SILK2199 3:26: Parameter 'n' cannot have a default value in an override; the overridden member declares the defaults")]
    [InlineData("open func F(n: Int = 1) { }", "override func F(n: Int = 2) { }", "SILK2199 3:26: Parameter 'n' cannot have a default value in an override; the overridden member declares the defaults")]
    [InlineData("open func F(n: Int = 1) { }", "override func F(n: Int) { }", "SILK2015 3:15: Overriding a method that has default values is not yet supported by the compiler")]
    [InlineData("open func F() { }", "open override func F() { }", "SILK2162 3:6: 'open' and 'override' cannot be combined")]
    [InlineData("open func F(n: Missing) { }", "override func F(n: Int) { }", "SILK2014 2:16: The type 'Missing' could not be found")]
    [InlineData("open func F(): Missing = 1", "override func F(): Int = 1", "SILK2014 2:16: The type 'Missing' could not be found")]
    [InlineData("open func F(n: Int) { }", "override func F(n: Missing) { }", "SILK2014 3:20: The type 'Missing' could not be found")]
    public void OverrideThatDoesNotFit_IsReportedOnce(string inBase, string inSubclass, string error)
        => AssertErrors($"open class A {{\n{inBase} }}\nclass B : A() {{\n{inSubclass} }}{Main}".Replace("}\nclass B : A() {\n", "} class B : A() {\n", StringComparison.Ordinal), error);

    [Fact]
    public void ErrorAboutAnOverriddenMethod_HasANoteAtIt()
    {
        BinderTestHelper.AssertErrors(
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
            "SILK2196 6:31: Cannot override 'B.F' because it is marked 'final'");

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
    [InlineData("private open let P: Int = 1", "SILK2162 2:9: 'private' and 'open' cannot be combined")]
    [InlineData("abstract func F() { }", "SILK2194 2:1: Abstract member 'F' cannot have a body")]
    [InlineData("func F()", "SILK2195 2:6: Method 'F' must have a body or be marked 'abstract'")]
    public void ModifiersOrBodyThatDoNotFit_AreReportedOnce(string member, string error)
        => AssertErrors($"abstract class A {{\n{member} }}{Main}", error);

    [Theory]
    [InlineData("", "open func F() { }", "SILK2192 2:1: 'F' is 'open', but class 'A' cannot be extended; declare the class 'open' or 'abstract'")]
    [InlineData("final", "open func F() { }", "SILK2192 2:1: 'F' is 'open', but class 'A' cannot be extended; declare the class 'open' or 'abstract'")]
    [InlineData("", "open let P: Int = 1", "SILK2192 2:1: 'P' is 'open', but class 'A' cannot be extended; declare the class 'open' or 'abstract'")]
    [InlineData("", "abstract func F()", "SILK2193 2:1: 'F' is 'abstract', but class 'A' is not; declare the class 'abstract'")]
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

    [Fact]
    public void AbstractOverride_MakesTheMethodAbstractAgain()
        => AssertErrors(
            "abstract class A { abstract override func ToString(): String }\nabstract class B : A()\nclass C : B()\nclass D : B() { override func ToString(): String = \"\" }" + Main,
            "SILK2198 3:7: 'C' does not implement 'A.ToString(): String'");

    /// <summary>
    /// An override is right once the overridden method has been corrected.
    /// </summary>
    [Theory]
    [InlineData("func F() { }", "SILK2122 2:27: 'F' must be marked 'override' because it overrides 'A.F'")]
    [InlineData("private override func F() { }", "SILK2163 2:22: 'F' must be 'public' like 'A.F'")]
    [InlineData("override final open func F() { }", "SILK2162 2:37: 'override' and 'open' cannot be combined")]
    public void OverrideOfAMethodWithAnError_IsNotReported(string inMiddle, string error)
        => AssertErrors($"open class A {{ open func F() {{ }} }}\nopen class B : A() {{ {inMiddle} }}\nclass C : B() {{ override func F() {{ }} }}\nfunc Main() {{ C().F() }}", error);

    [Theory]
    [InlineData("private open func F() { }", "SILK2162 1:28: 'private' and 'open' cannot be combined")]
    [InlineData("private abstract func F()", "SILK2162 1:28: 'private' and 'abstract' cannot be combined")]
    public void OverrideOfAPrivateMethodThatIsMeantToBeOverridden_IsNotReported(string method, string error)
        => AssertErrors($"abstract class A {{ {method} }}\nclass B : A() {{ override func F() {{ }} }}{Main}", error);

    /// <summary>
    /// No subclass sees a <c>private</c> method, so the error at its modifiers is the only one.
    /// </summary>
    [Fact]
    public void PrivateAbstractMethod_IsNotMissedInASubclass()
        => AssertErrors(
            "abstract class A { private abstract func F() }\nclass B : A()" + Main,
            "SILK2162 1:28: 'private' and 'abstract' cannot be combined");

    /// <summary>
    /// Another error of the class explains why the abstract method is not overridden, or the base class has the error.
    /// </summary>
    [Theory]
    [InlineData("class B : A() { func F() { } }", "SILK2122 2:22: 'F' must be marked 'override' because it overrides 'A.F'")]
    [InlineData("class B : A() { override func F(n: Int) { } }", "SILK2125 2:31: 'F(Int)' overrides nothing; 'A' declares 'F()'")]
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

    [Theory]
    [InlineData("override func Equals(a: Any, b: Any): Bool = true", "SILK2196 2:15: Cannot override 'Any.Equals' because it is not virtual in .NET")]
    [InlineData("override func GetType(): Int = 1", "SILK2196 2:15: Cannot override 'Any.GetType' because it is not virtual in .NET")]
    [InlineData("override func Finalize(n: Int) { }", "SILK2125 2:15: 'Finalize(Int)' overrides nothing; 'Any' declares 'Finalize()'")]
    [InlineData("override func ToString(): Int = 1", "SILK2126 2:27: 'ToString' returns 'Int', but 'Any.ToString' returns 'String'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("override func GetHashCode() = \"\"", "SILK2126 2:15: 'GetHashCode' returns 'String', but 'Any.GetHashCode' returns 'Int'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("internal override func ToString(): String = \"\"", "SILK2163 2:1: 'ToString' must be 'public' like 'Any.ToString'")]
    [InlineData("override func Equals(other: Any): Bool = true", "SILK2015 2:15: Overriding 'Equals' is not yet supported by the compiler")]
    [InlineData("override func Equals(other: Any?): Bool = true", "SILK2015 2:15: Overriding 'Equals' is not yet supported by the compiler")]
    public void OverrideOfAMethodOfAny_ThatDoesNotFit_IsReportedOnce_AndNotAtItsUses(string method, string error)
        => AssertErrors(
            $"open class C {{\n{method} }}\nclass D : C()\nfunc Main() {{ let s: String = C().ToString(); let h: Int = D().GetHashCode(); let t: System.Type = D().GetType(); let e: Bool = D().Equals(1) }}",
            error);

    /// <summary>
    /// The methods of a .NET base class other than those of <c>Any</c> cannot be overridden yet.
    /// </summary>
    [Theory]
    [InlineData("System.IO.StringWriter", "override func Flush() { }", "SILK2015 2:15: Overriding a method of a .NET class is not yet supported by the compiler")]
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
            "SILK2028 5:26: The return type of 'C.F' cannot be inferred because its body depends on it; add a return type annotation",
            "SILK2028 6:31: The return type of 'D.F' cannot be inferred because its body depends on it; add a return type annotation");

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
}

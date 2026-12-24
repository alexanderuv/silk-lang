using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The members of a class that would hide an inherited one (rule 4.9.4), and those that may have its name.
/// </summary>
public sealed class BinderHiddenMemberTests
{
    private const string Main = "\nfunc Main() { }";

    /// <summary>
    /// The error is at the name, and has a note at the inherited member.
    /// </summary>
    [Theory]
    [InlineData("func F() { }", "func F() { }", "method", "2:6")]
    [InlineData("func F() { }", "open func F() { }", "method", "2:6")]
    [InlineData("func F() { }", "private func F() { }", "method", "2:6")]
    [InlineData("protected func F() { }", "func F() { }", "method", "2:16")]
    [InlineData("internal func F() { }", "func F() { }", "method", "2:15")]
    [InlineData("final func F() { }", "func F() { }", "method", "2:12")]
    [InlineData("func F(n: Int, s: String) { }", "func F(a: Int, b: String): Int = 1", "method", "2:6")]
    [InlineData("func F(n: Int = 1) { }", "func F(n: Int) { }", "method", "2:6")]
    [InlineData("func F(s: String) { }\nfunc F(n: Int) { }", "func F(n: Int) { }", "method", "3:6")]
    [InlineData("let F: Int = 1", "let F: Int = 1", "property", "2:5")]
    [InlineData("let F: Int = 1", "var F: String = \"\"", "property", "2:5")]
    [InlineData("let F: Int = 1", "private let F: Int = 1", "property", "2:5")]
    [InlineData("protected var F: Int = 1", "var F: Int get() = 1", "property", "2:15")]
    [InlineData("let F: Int = 1", "func F() { }", "property", "2:5")]
    [InlineData("let F: Int = 1", "func F(n: Int): Int = n", "property", "2:5")]
    [InlineData("let F: Int = 1", "class F", "property", "2:5")]
    [InlineData("func F() { }", "let F: Int = 1", "method", "2:6")]
    [InlineData("open func F(n: Int) { }", "let F: Int = 1", "method", "2:11")]
    [InlineData("func F() { }", "class F", "method", "2:6")]
    [InlineData("func F() { }", "struct F(let N: Int)", "method", "2:6")]
    [InlineData("class F", "let F: Int = 1", "type", "2:7")]
    [InlineData("class F", "func F() { }", "type", "2:7")]
    [InlineData("protected struct F(let N: Int)", "var F: Int = 1", "type", "2:18")]
    public void MemberThatHidesAnInheritedOne_IsReported(string inBase, string inSubclass, string kind, string declaredAt)
    {
        var line = inBase.Count(static c => c == '\n') + 3;
        var error = $"SILK2129 {line}:{inSubclass.IndexOf('F', StringComparison.Ordinal) + 1}: 'F' would hide the inherited {kind} 'A.F'\n{declaredAt}: 'A.F' is declared here";
        AssertErrors($"open class A {{\n{inBase} }}; open class C : A() {{\n{inSubclass} }}{Main}", error);

        // A class between them changes nothing.
        AssertErrors($"open class A {{\n{inBase} }}; open class B : A(); open class C : B() {{\n{inSubclass} }}{Main}", error);
    }

    /// <summary>
    /// The parameter does not have to be a property.
    /// </summary>
    [Theory]
    [InlineData("let W: Double", "let W: Double", "W: Double", "let")]
    [InlineData("var W: Double", "private var W: Double", "W: Double", "var")]
    [InlineData("let W: Double", "let W: Double = 1.0", "W: Double", "let")]
    [InlineData("let W: Double", "let W: System.IO.Stream", "W: System.IO.Stream", "let")]
    public void PropertyOfThePrimaryConstructor_ThatHidesAnInheritedOne_SuggestsAPlainParameter(
        string inBase, string inSubclass, string parameter, string keyword)
        => AssertErrors(
            $"open class Rect(\n{inBase})\nclass Square(\n{inSubclass}) : Rect(1.0)" + Main,
            $"SILK2200 4:{inSubclass.IndexOf('W', StringComparison.Ordinal) + 1}: Property 'W' would hide 'Rect.W'; write '{parameter}' without '{keyword}' for a plain constructor parameter\n2:{inBase.IndexOf('W', StringComparison.Ordinal) + 1}: 'Rect.W' is declared here");

    /// <summary>
    /// A property that could override the inherited one must say so, whatever declares the two (rules 4.8 and 4.9), and
    /// one that cannot hides it. The error is the only one, also where the property is used.
    /// </summary>
    [Theory]
    [InlineData("open let F: Int = 1", "let F: Int = 2", null)]
    [InlineData("open var F: Int = 1", "open var F: Int get() = 2", null)]
    [InlineData("abstract let F: Int", "private let F: String = \"\"", null)]
    [InlineData("override let F: Int = 1", "var F: Int = 2", null)]
    [InlineData("abstract override let F: Int", "let F = 2", null)]
    [InlineData("final override let F: Int = 1", "let F: Int = 2", "property")]
    [InlineData("open let F: Int = 1", "func F(): Int = 2", "property")]
    [InlineData("override let F: Int = 1", "open func F(n: Int) { }", "property")]
    [InlineData("open let F: Int = 1", "class F", "property")]
    public void MemberWithTheNameOfAPropertyThatCanBeOverridden_IsReported(string inBase, string inSubclass, string? hidden)
    {
        var name = inSubclass.IndexOf('F', StringComparison.Ordinal) + 1;
        var error = hidden is null
            ? $"SILK2122 4:{name}: 'F' must be marked 'override' because it overrides 'A.F'"
            : $"SILK2129 4:{name}: 'F' would hide the inherited {hidden} 'A.F'";
        AssertErrors(
            $"abstract class R {{ {(inBase.Contains("override", StringComparison.Ordinal) ? "open let F: Int = 0" : "")} }}\nabstract class A : R() {{ {inBase} }}\nabstract class B : A() {{\n{inSubclass} }}\nclass C : B()\nfunc Use(c: C) {{ c.F }}{Main}",
            $"{error}\n2:{26 + inBase.IndexOf('F', StringComparison.Ordinal)}: 'A.F' is declared here");
    }

    /// <summary>
    /// The same holds in the primary constructor, where only a property that cannot be overridden is better a parameter.
    /// </summary>
    [Theory]
    [InlineData("open let F: Int", "let F: Int", "SILK2122 3:5: 'F' must be marked 'override' because it overrides 'A.F'\n1:23: 'A.F' is declared here")]
    [InlineData("open var F: Int", "private var F: Int", "SILK2122 3:13: 'F' must be marked 'override' because it overrides 'A.F'\n1:23: 'A.F' is declared here")]
    [InlineData("var F: Int", "private let F: Int", "SILK2200 3:13: Property 'F' would hide 'A.F'; write 'F: Int' without 'let' for a plain constructor parameter\n1:18: 'A.F' is declared here")]
    [InlineData("let F: Int", "override let F: Int", "SILK2196 3:14: Cannot override 'A.F' because it is not 'open'\n1:18: 'A.F' is declared here")]
    public void PropertyOfThePrimaryConstructor_WithTheNameOfAnInheritedOne_IsReported(string inBase, string inSubclass, string error)
        => AssertErrors($"open class A({inBase})\nclass B(\n{inSubclass}) : A(1){Main}", error);

    [Theory]
    [InlineData("func F() { }", "method", "1:21")]
    [InlineData("open func F() { }", "method", "1:26")]
    [InlineData("class F", "type", "1:22")]
    public void OverrideInThePrimaryConstructor_OfAMemberOfAnotherKind_IsReportedWithThatKind(string inBase, string kind, string declaredAt)
        => AssertErrors(
            $"open class A {{ {inBase} }}\nclass B(override let F: Int) : A() {{ func G() {{ F.Missing; F() }} }}\nfunc Use(b: B) {{ b.F.Missing }}{Main}",
            $"SILK2129 2:22: 'F' would hide the inherited {kind} 'A.F'\n{declaredAt}: 'A.F' is declared here");

    /// <summary>
    /// A name that hides a member in a class between them is reported there, and a class further down is compared with
    /// the property that was hidden.
    /// </summary>
    [Fact]
    public void ClassBelowAHiddenProperty_IsComparedWithThat()
        => AssertErrors(
            "open class A { open let F: Int = 1 }\nopen class B : A() { func F() { } }\nclass C : B() { let F: Int = 2 }\nclass D : B() { override let F: Int = 2 }" + Main,
            "SILK2129 2:27: 'F' would hide the inherited property 'A.F'\n1:25: 'A.F' is declared here",
            "SILK2122 3:21: 'F' must be marked 'override' because it overrides 'A.F'\n1:25: 'A.F' is declared here");

    [Fact]
    public void PropertyOfThePrimaryConstructor_ThatHidesAMemberOfAnotherKind_IsReportedWithThatKind()
        => AssertErrors(
            "open class A { func F() { } }\nclass B(let F: Int) : A()" + Main,
            "SILK2129 2:13: 'F' would hide the inherited method 'A.F'\n1:21: 'A.F' is declared here");

    /// <summary>
    /// What is not accessible is not inherited, a method with other parameters is an overload, and a parameter of the
    /// primary constructor without <c>let</c> or <c>var</c> is no member.
    /// </summary>
    [Theory]
    [InlineData("private func F(): Int = 1", "func F(): String = \"\"")]
    [InlineData("private func F() { }", "let F: Int = 1")]
    [InlineData("private let F: Int = 1", "let F: String = \"\"")]
    [InlineData("private let F: Int = 1", "func F() { }")]
    [InlineData("private class F", "let F: Int = 1")]
    [InlineData("private class F", "class F")]
    [InlineData("func F(n: Int) { }", "func F(s: String) { }")]
    [InlineData("func F(n: Int) { }", "func F() { }")]
    [InlineData("func F(n: Int = 1) { }", "func F() { }")]
    [InlineData("class F", "class F")]
    public void MemberThatHidesNothing_IsNotReported(string inBase, string inSubclass)
        => AssertNoDiagnostics($"open class A {{ {inBase} }}\nclass B(G: Int) : A() {{ {inSubclass}\nlet G: Int = G }}{Main}");

    [Fact]
    public void PlainParameter_CanHaveTheNameOfAnInheritedProperty()
        => AssertNoDiagnostics("open class Rect(let W: Double, let H: Double)\nclass Tile(W: Double) : Rect(W, W) { let Area: Double = W * H }" + Main);

    /// <summary>
    /// Which member a use means is not known, so nothing more is reported about it, whatever its type is.
    /// </summary>
    [Theory]
    [InlineData("func F(): Int = 1", "func F(): String = \"\"", "method", "1:21", "let n: Int = b.F(); let s: String = c.F(); b.F(1, 2)")]
    [InlineData("let F: Int = 1", "let F: String = \"\"", "property", "1:20", "let n: Int = b.F; let s: String = c.F; b.F = 2")]
    [InlineData("let F: Int = 1", "func F(): String = \"\"", "property", "1:20", "let n: Int = b.F; let s: String = c.F()")]
    [InlineData("func F(): Int = 1", "let F: String = \"\"", "method", "1:21", "let n: Int = b.F(); let s: String = c.F")]
    [InlineData("func F(): Int = 1", "class F", "method", "1:21", "let n: Int = b.F(); let f = B.F()")]
    public void UseOfAMemberThatHidesAnother_IsNotReported(string inBase, string inMiddle, string kind, string declaredAt, string uses)
        => AssertErrors(
            $"open class A {{ {inBase} }}\nopen class B : A() {{\n{inMiddle} }}\nclass C : B()\nfunc Use(b: B, c: C) {{ {uses} }}{Main}",
            $"SILK2129 3:{inMiddle.IndexOf('F', StringComparison.Ordinal) + 1}: 'F' would hide the inherited {kind} 'A.F'\n{declaredAt}: 'A.F' is declared here");

    /// <summary>
    /// The same holds for a use by the name alone, in the class and in those that extend it.
    /// </summary>
    [Theory]
    [InlineData("var F: Int = 1", "func F(): String = \"\"", "property", "1:20")]
    [InlineData("func F(): Int = 1", "var F: String = \"\"", "method", "1:21")]
    [InlineData("func F(): Int = 1", "func F(): String = \"\"", "method", "1:21")]
    public void UseByNameOfAMemberThatHidesAnother_IsNotReported(string inBase, string inMiddle, string kind, string declaredAt)
    {
        const string Uses = "func Read(): Int = F\nfunc Call(): Int = F()\nfunc Change() { F = 2; F++; F += 1; F.Length; self.F = 2; F(1, 2) }\nfunc Own(): Int = self.F()";
        AssertErrors(
            $"open class A {{ {inBase} }}\nopen class B : A() {{\n{inMiddle}\n{Uses} }}\nclass C : B() {{ {Uses.Replace("func ", "func In", StringComparison.Ordinal)} }}\nfunc Use(c: C) {{ let n: Int = c.F() }}{Main}",
            $"SILK2129 3:{inMiddle.IndexOf('F', StringComparison.Ordinal) + 1}: 'F' would hide the inherited {kind} 'A.F'\n{declaredAt}: 'A.F' is declared here");
    }

    /// <summary>
    /// A class nested in its base class sees the <c>private</c> members of that (rule 4.5.2), so it cannot hide them.
    /// </summary>
    [Theory]
    [InlineData("private func F() { }", "func F() { }", "SILK2129 3:6: 'F' would hide the inherited method 'A.F'\n2:14: 'A.F' is declared here")]
    [InlineData("private let F: Int = 1", "let F: Int = 1", "SILK2129 3:5: 'F' would hide the inherited property 'A.F'\n2:13: 'A.F' is declared here")]
    [InlineData("private class F", "let F: Int = 1", "SILK2129 3:5: 'F' would hide the inherited type 'A.F'\n2:15: 'A.F' is declared here")]
    [InlineData("private func F() { }", "override func F() { }", "SILK2196 3:15: Cannot override 'A.F' because it is not 'open'\n2:14: 'A.F' is declared here")]
    [InlineData("private let F: Int = 1", "override let F: Int = 1", "SILK2196 3:14: Cannot override 'A.F' because it is not 'open'\n2:13: 'A.F' is declared here")]
    [InlineData("private open let F: Int = 1", "let F: Int = 1", "SILK2162 2:9: 'private' and 'open' cannot be combined")]
    [InlineData("private open let F: Int = 1", "override let F: Int = 1", "SILK2162 2:9: 'private' and 'open' cannot be combined")]
    [InlineData("private open func F() { }", "override func F() { }", "SILK2162 2:9: 'private' and 'open' cannot be combined")]
    [InlineData("private open func F() { }", "func F() { }", "SILK2162 2:9: 'private' and 'open' cannot be combined")]
    public void PrivateMember_IsHiddenInAClassNestedInItsOwn(string inBase, string inNested, string error)
        => AssertErrors($"open class A {{\n{inBase}; class B : A() {{\n{inNested} }} }}{Main}", error);

    /// <summary>
    /// The first member is the one that a class further down would still hide once the one in the middle has another name.
    /// </summary>
    [Fact]
    public void MemberBelowOneThatHides_IsComparedWithTheFirstOne()
        => AssertErrors(
            "open class A { func F() { } }\nopen class B : A() { let F: Int = 1; let G: Int = 2 }\nclass C : B() { func F() { }; func G() { } }" + Main,
            "SILK2129 2:26: 'F' would hide the inherited method 'A.F'\n1:21: 'A.F' is declared here",
            "SILK2129 3:22: 'F' would hide the inherited method 'A.F'\n1:21: 'A.F' is declared here",
            "SILK2129 3:36: 'G' would hide the inherited property 'B.G'\n2:42: 'B.G' is declared here");

    /// <summary>
    /// An abstract member cannot be overridden beside another member of its name, which explains why it is left out, also
    /// in a class further down.
    /// </summary>
    [Theory]
    [InlineData("func F()", "class B : A() {\nlet F: Int = 1 }", "method", 5)]
    [InlineData("func F()", "class B : A() {\nclass F }", "method", 7)]
    [InlineData("func F(): Int", "class B(\nlet F: Int) : A()", "method", 5)]
    [InlineData("func F(): Int", "class B(\noverride let F: Int) : A()", "method", 14)]
    [InlineData("let F: Int", "class B : A() {\nclass F }", "property", 7)]
    [InlineData("let F: Int", "class B : A() {\nfunc F() { } }", "property", 6)]
    public void MemberThatHidesAnAbstractOne_IsTheOnlyError(string inBase, string subclass, string kind, int column)
    {
        var error = $"SILK2129 3:{column}: 'F' would hide the inherited {kind} 'A.F'\n1:{29 + inBase.IndexOf('F', StringComparison.Ordinal)}: 'A.F' is declared here";
        AssertErrors($"abstract class A {{ abstract {inBase} }}\n{subclass}{Main}", error);
        AssertErrors($"abstract class A {{ abstract {inBase} }}\nabstract {subclass}\nclass C{(subclass.Contains("class B(", StringComparison.Ordinal) ? " : B(1)" : " : B()")}{Main}", error);
    }

    /// <summary>
    /// The error at either member is the only one, because what the name should mean is not known.
    /// </summary>
    [Theory]
    [InlineData("func F()", "func F() { }", "SILK2195 2:6: Method 'F' must have a body or be marked 'abstract'")]
    [InlineData("func G() { }", "let GetType: Int = 1", "SILK2121 3:5: A property cannot be named 'GetType', because every class has a member with that name")]
    [InlineData("func G() { }", "let MemberwiseClone: Int = 1", "SILK2129 3:5: 'MemberwiseClone' would hide the inherited method 'Any.MemberwiseClone'")]
    public void MemberWithAnotherError_IsNotReportedAgain(string inBase, string inSubclass, string error)
        => AssertErrors($"abstract class A {{\n{inBase} }}; class B : A() {{\n{inSubclass} }}{Main}", error);

    /// <summary>
    /// The members of a class that is not known may be anything, but those of the classes before it are known.
    /// </summary>
    [Fact]
    public void ClassWithAnUnknownBaseClass_IsComparedWithTheKnownOnes()
        => AssertErrors(
            "open class A : Missing() { func F() { }; let P: Int = 1 }\nclass B : A() { func F() { }; let G: Int = 1; let P: Int = 1 }" + Main,
            "SILK2014 1:16: The type 'Missing' could not be found",
            "SILK2129 2:22: 'F' would hide the inherited method 'A.F'\n1:33: 'A.F' is declared here",
            "SILK2129 2:51: 'P' would hide the inherited property 'A.P'\n1:46: 'A.P' is declared here");

    /// <summary>
    /// The members of .NET are not in the program, so there is no note.
    /// </summary>
    [Theory]
    [InlineData("func Close() { }", "SILK2122 2:6: 'Close' must be marked 'override' because it overrides 'StringWriter.Close'")]
    [InlineData("func Dispose() { }", "SILK2129 2:6: 'Dispose' would hide the inherited method 'TextWriter.Dispose'")]
    [InlineData("func Synchronized(writer: System.IO.TextWriter): Int = 1", "SILK2129 2:6: 'Synchronized' would hide the inherited method 'TextWriter.Synchronized'")]
    [InlineData("let NewLine: String = \"\"", "SILK2129 2:5: 'NewLine' would hide the inherited property 'TextWriter.NewLine'")]
    [InlineData("func NewLine() { }", "SILK2129 2:6: 'NewLine' would hide the inherited property 'TextWriter.NewLine'")]
    [InlineData("let Null: Int = 1", "SILK2129 2:5: 'Null' would hide the inherited field 'TextWriter.Null'")]
    [InlineData("let CoreNewLine: Int = 1", "SILK2129 2:5: 'CoreNewLine' would hide the inherited field 'TextWriter.CoreNewLine'")]
    [InlineData("class Synchronized", "SILK2129 2:7: 'Synchronized' would hide the inherited method 'TextWriter.Synchronized'")]
    public void MemberThatHidesOneOfADotNetClass_IsReported(string member, string error)
        => AssertErrors($"class C : System.IO.StringWriter() {{\n{member} }}{Main}", error);

    /// <summary>
    /// The parameters of a method of a generic class have the types that the subclass gives it.
    /// </summary>
    [Theory]
    [InlineData("func Contains(item: MailAddress): Bool = true", "SILK2129 3:6: 'Contains' would hide the inherited method 'Collection.Contains'")]
    [InlineData("func RemoveAt(index: Int) { }", "SILK2129 3:6: 'RemoveAt' would hide the inherited method 'Collection.RemoveAt'")]
    [InlineData("func ClearItems() { }", "SILK2129 3:6: 'ClearItems' would hide the inherited method 'Collection.ClearItems'")]
    [InlineData("func SetItem(index: Int, item: MailAddress) { }", "SILK2122 3:6: 'SetItem' must be marked 'override' because it overrides 'MailAddressCollection.SetItem'")]
    public void MethodThatHidesOneOfAGenericDotNetClass_IsReported(string method, string error)
        => AssertErrors($"import System.Net.Mail\nclass C : MailAddressCollection() {{\n{method} }}{Main}", error);

    /// <summary>
    /// An override with other parameters than such a method, whose own ones may have no name in Silk.
    /// </summary>
    [Theory]
    [InlineData("Contains(item: Int)", "SILK2201 3:15: 'Contains(Int)' overrides nothing; 'Collection' declares 'Contains' with other parameters")]
    [InlineData("ClearItems(n: Int)", "SILK2125 3:15: 'ClearItems(Int)' overrides nothing; 'Collection' declares 'ClearItems()'")]
    [InlineData("Contains(item: MailAddress)", "SILK2196 3:15: Cannot override 'Collection.Contains' because it is not virtual in .NET")]
    [InlineData("InsertItem(item: Int)", "SILK2125 3:15: 'InsertItem(Int)' overrides nothing; 'MailAddressCollection' declares 'InsertItem(Int, MailAddress)'")]
    [InlineData("ClearItems()", "SILK2196 3:15: Cannot override 'Collection.ClearItems' because 'Collection' is generic, which is not yet supported")]
    [InlineData("SetItem(index: Int, item: Int)", "SILK2125 3:15: 'SetItem(Int, Int)' overrides nothing; 'MailAddressCollection' declares 'SetItem(Int, MailAddress)'")]
    public void OverrideOfAMethodOfAGenericDotNetClass_IsReported(string method, string error)
        => AssertErrors($"import System.Net.Mail\nclass C : MailAddressCollection() {{\noverride func {method} {{ }} }}{Main}", error);

    /// <summary>
    /// The method of .NET is shown also when a program cannot use it, if Silk has names for the types of its parameters.
    /// </summary>
    [Theory]
    [InlineData("ReadAsync(n: Int)", "'ReadAsync(Int)' overrides nothing; 'MemoryStream' declares 'ReadAsync(Array<UInt8>, Int, Int, CancellationToken)'")]
    [InlineData("BeginRead()", "'BeginRead()' overrides nothing; 'MemoryStream' declares 'BeginRead(Array<UInt8>, Int, Int, AsyncCallback, Any)'")]
    public void OverrideThatMatchesNoDotNetMethod_ShowsTheClosestOne(string method, string error)
        => AssertErrors($"class C : System.IO.MemoryStream() {{\noverride func {method} {{ }} }}{Main}", $"SILK2125 2:15: {error}");

    [Theory]
    [InlineData("func Contains(item: Any): Bool = true")]
    [InlineData("func Contains(item: C): Bool = true")]
    public void OverloadOfAMethodOfAGenericDotNetClass_IsNotReported(string method)
        => AssertNoDiagnostics($"import System.Net.Mail\nclass C : MailAddressCollection() {{\n{method} }}{Main}");

    [Theory]
    [InlineData("HResult: Int", "SILK2200 1:19: Property 'HResult' would hide 'Exception.HResult'; write 'HResult: Int' without 'let' for a plain constructor parameter")]
    [InlineData("Message: String", "SILK2122 1:19: 'Message' must be marked 'override' because it overrides 'Exception.Message'")]
    public void PropertyOfThePrimaryConstructor_WithTheNameOfOneOfADotNetClass_IsReported(string parameter, string error)
        => AssertErrors($"class MyError(let {parameter}) : System.Exception(\"\"){Main}", error);
}

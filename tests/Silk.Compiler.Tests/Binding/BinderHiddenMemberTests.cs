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
    /// An abstract method cannot be overridden beside another member of its name, which explains why it is left out.
    /// </summary>
    [Fact]
    public void MemberThatHidesAnAbstractMethod_IsTheOnlyError()
        => AssertErrors(
            "abstract class A { abstract func F() }\nclass B : A() { let F: Int = 1 }" + Main,
            "SILK2129 2:21: 'F' would hide the inherited method 'A.F'\n1:34: 'A.F' is declared here");

    /// <summary>
    /// The error at either member is the only one, because what the name should mean is not known.
    /// </summary>
    [Theory]
    [InlineData("open let F: Int = 1", "let F: Int = 1", "SILK2015 2:1: The modifier 'open' is not yet supported by the compiler")]
    [InlineData("abstract let F: Int", "let F: Int = 1", "SILK2015 2:1: The modifier 'abstract' is not yet supported by the compiler")]
    [InlineData("let F: Int = 1", "override let F: Int = 1", "SILK2015 3:1: The modifier 'override' is not yet supported by the compiler")]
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

    [Fact]
    public void PropertyOfThePrimaryConstructor_ThatHidesOneOfADotNetClass_SuggestsAPlainParameter()
        => AssertErrors(
            "class MyError(let Message: String) : System.Exception(Message)" + Main,
            "SILK2200 1:19: Property 'Message' would hide 'Exception.Message'; write 'Message: String' without 'let' for a plain constructor parameter");
}

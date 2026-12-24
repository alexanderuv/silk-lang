using Silk.Compiler.Diagnostics;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// <c>super.init(...)</c>, the call of the base constructor in a class that has only <c>init(...)</c> constructors (rule
/// 4.7.2), and the warning about members that run an override during construction (rule 4.7.4).
/// </summary>
public sealed class BinderBaseConstructorTests
{
    private const string Main = "\nfunc Main() { }";
    private const string Base = """
        open class Base(let N: Int, let S: String = "s")
        open class Empty
        open class Hidden { private init() { } }
        open class Either { init(a: Int = 1) { }; init(b: String = "") { } }

        """;

    private const string NotFirst = "'super.init(...)' must be the first statement of an 'init(...)' constructor";
    private const string InHeader = "A class with a primary constructor calls its base constructor in its header, not with 'super.init(...)'";
    private const string BeforeObject = "cannot be used in the arguments of the base constructor, which run before the object exists";

    [Theory]
    [InlineData("class C : Base { init(x: Int) { super.init(x) } }")]
    [InlineData("class C : Base { init(x: Int) { super.init(S: \"a\", N: x); Print(N) } }")]
    [InlineData("class C : Base { init(x: Int) { super<Base>.init(x) } }")]
    [InlineData("class C : Base { init(x: Int) { super@C.init(x) } }")]
    [InlineData("class C : Base { init(x: Int) { super.init(if x > 1 { 1 } else { x }) }; init() { self.init(1) } }")]
    [InlineData("class C : Empty { init(x: Int) { } }")]
    [InlineData("class C : Empty { init(x: Int) { super.init() } }")]
    [InlineData("class C : Either { init() { super.init(1) }; init(x: Int) { super.init(b: \"\") } }")]
    [InlineData("class C : Exception { init(m: String) { super.init(m) }; init() { } }")]
    [InlineData("open class P { protected init() { } }\nclass C : P { init() { }; init(x: Int) { super.init() } }")]
    [InlineData("open class P { init(x: Int = 1, y: String = \"\") { } }\nclass C : P { init() { } }")]
    [InlineData("class C : Base { init(x: Int) { super.init(x); `init`(1) }; func `init`(n: Int) { } }")]
    public void CallOfTheBaseConstructor_IsAllowed(string declaration) => AssertNoDiagnostics(Base + declaration + Main);

    [Theory]
    [InlineData("class C : Base { init() { Print(1); super.init(1) } }", $"SILK2241 5:43: {NotFirst}")]
    [InlineData("class C : Base { init() { super.init(1); super.init(1) } }", $"SILK2241 5:48: {NotFirst}")]
    [InlineData("class C : Base { init(b: Bool) { if b { super.init(1) } else { super.init(2) } } }", $"SILK2241 5:47: {NotFirst}", $"SILK2241 5:70: {NotFirst}")]
    [InlineData("class C : Base { init() { let a = super.init(1) } }", $"SILK2241 5:41: {NotFirst}")]
    [InlineData("class C : Base { init() { super.init(1) }; func F() { super.init(1) } }", $"SILK2241 5:61: {NotFirst}")]
    [InlineData("class C : Base { init() { super.init(1) }; init { super.init(1) } }", $"SILK2241 5:57: {NotFirst}")]
    [InlineData("class C : Base { init() { super.init(1) }; var A: Int get() { super.init(1); return 1 } }", $"SILK2241 5:69: {NotFirst}")]
    [InlineData("class C : Empty() { func F() { super.init() } }", $"SILK2241 5:38: {NotFirst}")]
    [InlineData("class C : Base { init(x: Int) { super.init(x) }; init() { self.init(1); super.init(1) } }", $"SILK2241 5:79: {NotFirst}")]
    [InlineData("class C(x: Int) : Base(x) { init() { super.init(1) } }", $"SILK2242 5:44: {InHeader}")]
    [InlineData("class C(x: Int) : Base(x) { init() { self.init(1); super.init(1) } }", $"SILK2242 5:58: {InHeader}")]
    [InlineData("class C(x: Int) : Base(x) { func F() { super.init(1) } }", $"SILK2242 5:46: {InHeader}")]
    [InlineData("class C(x: Int) : Base(x) { init { super.init(1) } }", $"SILK2242 5:42: {InHeader}")]
    [InlineData("class C { init() { super.init() } }", "SILK2243 5:26: 'C' has no base class whose constructor 'super.init(...)' could call")]
    [InlineData("class C(x: Int) { init() { super.init() } }", "SILK2243 5:34: 'C' has no base class whose constructor 'super.init(...)' could call")]
    [InlineData("class C { func F() { super.init() } }", "SILK2243 5:28: 'C' has no base class whose constructor 'super.init(...)' could call")]
    [InlineData("struct C { init() { super.init() } }", "SILK2243 5:27: 'C' has no base class whose constructor 'super.init(...)' could call")]
    [InlineData("func F() { super.init() }", "SILK2231 5:12: 'super' can only be used in a member of a class, struct or interface")]
    public void CallInTheWrongPlace_IsReportedOnce(string declaration, params string[] errors) => AssertErrors(Base + declaration + Main, errors);

    [Theory]
    [InlineData("super.init()", "SILK2050 6:23: No argument for parameter 'N' of 'Base'")]
    [InlineData("super.init(1, \"a\", 2)", "SILK2006 6:31: Too many arguments for 'Base': it takes 2")]
    [InlineData("super.init(\"a\")", "SILK2007 6:23: Argument for parameter 'N' of 'Base': cannot convert type 'String' to 'Int'")]
    [InlineData("super.init(Own)", $"SILK2191 6:23: 'Own' {BeforeObject}")]
    [InlineData("super.init(self.Own)", $"SILK2191 6:23: 'self' {BeforeObject}")]
    [InlineData("super.init(N)", $"SILK2191 6:23: 'N' {BeforeObject}")]
    [InlineData("super.init(super.N)", $"SILK2191 6:23: 'super' {BeforeObject}")]
    [InlineData("super.init(F())", $"SILK2191 6:23: 'F' {BeforeObject}")]
    [InlineData("super.init(if true { return } else { 1 })", "SILK2145 6:33: 'return' is not allowed in the arguments of a base constructor")]
    [InlineData("super.init<Int>(1)", "SILK2096 6:18: 'init' is a constructor and cannot have type arguments")]
    [InlineData("super<Empty>.init(1)", "SILK2233 6:18: 'C' does not list 'Empty' as a base type, so 'super<Empty>' is not available")]
    [InlineData("super@D.init(1)", "SILK2235 6:18: There is no enclosing type named 'D'")]
    [InlineData("super?.init(1)", "SILK2230 6:12: 'super' must be followed by '.' and a member")]
    [InlineData("(super).init(1)", "SILK2230 6:13: 'super' must be followed by '.' and a member")]
    [InlineData("let a = super.init", "SILK2065 6:26: The type 'Base' has no member named 'init'")]
    [InlineData("super.init(1) { 2 }", "SILK2015 6:26: A trailing lambda is not yet supported by the compiler")]
    [InlineData("super.init(Missing)", "SILK2001 6:23: The name 'Missing' does not exist in the current context")]
    public void WrongCall_IsReportedOnce(string call, string error)
        => AssertErrors($"{Base}class C : Base {{ let Own: Int = 1; func F(): Int = 1\n  init() {{ {call} }} }}{Main}", error);

    /// <summary>
    /// The call may be left out if the base class has a constructor that needs no arguments (rule 4.7.2).
    /// </summary>
    [Theory]
    [InlineData("class C : Base { init() { } }", "SILK2244 5:18: The constructor must call 'super.init(...)' because 'Base' has no accessible constructor without arguments")]
    [InlineData(
        "class C : Base { init() { Print(1) }; private init(x: Int) { }; init(b: Bool) { self.init() } }",
        "SILK2244 5:18: The constructor must call 'super.init(...)' because 'Base' has no accessible constructor without arguments",
        "SILK2244 5:47: The constructor must call 'super.init(...)' because 'Base' has no accessible constructor without arguments")]
    [InlineData("class C : Hidden { init() { } }", "SILK2244 5:20: The constructor must call 'super.init(...)' because 'Hidden' has no accessible constructor without arguments")]
    [InlineData("class C : Hidden { init() { super.init() } }", "SILK2066 5:35: 'Hidden' is private and cannot be used here")]
    [InlineData(
        "class C : Either { init() { } }",
        "SILK2056 5:20: The call to 'Either' is ambiguous between 2 overloads\n4:21: Candidate: Either(a: Int)\n4:43: Candidate: Either(b: String)")]
    public void OmittedCallWithoutOneConstructorForIt_IsReported(string declaration, params string[] errors) => AssertErrors(Base + declaration + Main, errors);

    /// <summary>
    /// The arguments belong into <c>super.init(...)</c>, so that one is missing there is not reported too.
    /// </summary>
    [Theory]
    [InlineData("class C : Base(1) { init(x: Int) { } }", "Base")]
    [InlineData("class C : Base(1) { init(x: Int) { super.init(x) }; init() { } }", "Base")]
    [InlineData("class C : Empty() { init(x: Int) { } }", "Empty")]
    public void ArgumentsInTheHeader_AreReportedOnce(string declaration, string name)
        => AssertErrors(Base + declaration + Main, $"SILK2240 5:11: 'C' calls its base constructor with 'super.init(...)'; list '{name}' without parentheses");

    [Theory]
    [InlineData("class C : Missing { init() { super.init(1) }; init(x: Int) { }; func F() { super.init() } }", "SILK2014 1:11: The type 'Missing' could not be found")]
    [InlineData("struct S : Missing { init() { super.init(1) } }", "SILK2014 1:12: The type 'Missing' could not be found")]
    public void BaseTypeThatIsNotKnown_IsTheOnlyError(string declaration, string error) => AssertErrors(declaration + Main, error);

    /// <summary>
    /// Code that the parser abandoned may have been the call, or the constructor that a call is for.
    /// </summary>
    [Theory]
    [InlineData("class C : Base { init() { super.init(1 } }")]
    [InlineData("open class B { init(x: Int { }; init(s: String) { } }\nclass C : B { init() { } }\nclass D : B { init() { super.init(1, 2) } }")]
    public void AbandonedCode_IsReportedOnlyByTheParser(string declarations) => AssertOnlySyntaxErrors(Base + declarations + Main);

    /// <summary>
    /// The initializers run in every constructor whose own call of the base constructor ends (rule 4.7.3).
    /// </summary>
    [Fact]
    public void BaseCallThatNeverEnds_MakesOnlyItsOwnConstructorUnreachable()
    {
        const string Endless = "if k > 0 { while true { }; 1 } else { while true { }; 2 }";
        var (_, diagnostics, text) = Analyze(
            $"{Base}class C : Base {{ let P: Int; let Q: Int = 1\ninit(k: Int) {{ super.init({Endless}) }}\ninit(k: Int64) {{ super.init({Endless}); P = 1 }}\ninit() {{ super.init(1); P = 2 }} }}{Main}");

        // In each argument the values after the loops, and then the rest of the body, if there is any.
        Assert.All(diagnostics, static diagnostic => Assert.Equal(DiagnosticDescriptors.Binder.UnreachableCode, diagnostic.Descriptor));
        Assert.Equal(
            [(6, "1"), (6, "2"), (7, "1"), (7, "2"), (7, "P = 1")],
            diagnostics.OrderBy(static diagnostic => diagnostic.Span.Start).Select(diagnostic => (text.GetLineAndColumn(diagnostic.Span.Start).Line, text.GetText(diagnostic.Span))));
    }

    // ---- Members that run an override during construction ----

    private const string Shape =
        "open class Shape(open let Id: Int) { open func Draw(n: Int = 1) { }; open var Level: Int = 1; open let Text: String = \"a\"; func Plain() { }; var Stored: Int = 1 }\n\n";

    /// <summary>
    /// A subclass supplies the member of an interface that an abstract class leaves out, and can override one that an
    /// <c>open</c> class implements.
    /// </summary>
    [Theory]
    [InlineData("abstract class C : I {\ninit() { F(); self.P } }", "3:10 F", "3:20 P")]
    [InlineData("abstract class C : I {\ninit { F(); P } }", "3:8 F", "3:13 P")]
    [InlineData("open class C : Shape, I {\ninit() { super.init(1); F(); P }; override func F(): Int = 1; override let P: Int = 1 }", "3:25 F", "3:30 P")]
    [InlineData("open class C : I {\ninit() { F(); P }; final override func F(): Int = 1; final override let P: Int = 1 }")]
    [InlineData("class C : I {\ninit() { F(); P }; override func F(): Int = 1; override let P: Int = 1 }")]
    public void InterfaceMemberThatASubclassCanSupply_IsAWarningDuringConstruction(string declaration, params string[] warnings)
        => AssertWarnings($"interface I {{ func F(): Int; let P: Int }}; open class Shape(n: Int)\n{declaration}{Main}", warnings);

    /// <summary>
    /// The names are those that the warnings are about, in source order.
    /// </summary>
    [Theory]
    [InlineData("init { Draw() }", "4:8 Draw")]
    [InlineData("init { self.Draw(2); (self).Draw() }", "4:13 Draw", "4:29 Draw")]
    [InlineData("init { Print(Id + self.Id) }", "4:14 Id", "4:24 Id")]
    [InlineData("init { Level = 1; Level += 1; self.Level++ }", "4:8 Level", "4:19 Level", "4:36 Level")]
    [InlineData("let A: Int = Id", "4:14 Id")]
    [InlineData("let A: String = \"$Text ${Level}\"", "4:18 Text", "4:26 Level")]
    [InlineData("init(n: Int) { super.init(1); Draw(n) }", "4:31 Draw")]
    [InlineData("init() { self.init(1); Draw() }\ninit(n: Int) { super.init(1) }", "4:24 Draw")]
    [InlineData("init { while Level > 1 { Draw(); if Id > 1 { break } } }", "4:14 Level", "4:26 Draw", "4:37 Id")]
    [InlineData("init { Print(ToString()); Print(GetHashCode()) }", "4:14 ToString", "4:33 GetHashCode")]
    [InlineData("override func Draw(n: Int) { }\ninit { Draw() }", "5:8 Draw")]
    [InlineData("open func Mine() { }\ninit { Mine() }", "5:8 Mine")]
    [InlineData("open var Own: Int\ninit { Own = 1; Own = 2 }", "5:17 Own")]
    [InlineData("open let Own: Int\ninit { Own = 1; Print(Own) }", "5:23 Own")]
    [InlineData("open var Own: Int = 1\ninit { Own = 2 }", "5:8 Own")]
    [InlineData("init { Plain(); Stored = 1; Stored++; Print(Stored) }")]
    [InlineData("init { super.Draw(); Print(super.Level); super.Level = 1; Print(super.ToString()) }")]
    [InlineData("init { let other = self; other.Draw(); Print(self); Print(\"${self}\"); Print(self == other) }")]
    [InlineData("init { Print(GetType()) }")]
    [InlineData("final override func Draw(n: Int) { }\ninit { Draw() }")]
    [InlineData("final override var Level: Int = 1\ninit { Level = 2; Level++; Print(Level) }")]
    [InlineData("func F() { Draw(); Level = 1 }")]
    public void MemberThatCanBeOverridden_IsAWarningDuringConstruction(string members, params string[] warnings)
    {
        var baseClass = members.Contains("super.init", StringComparison.Ordinal) ? "Shape" : "Shape(1)";
        var declaration = $"class C : {baseClass} {{\n{members}\n}}{Main}";

        AssertWarnings($"{Shape}open {declaration}", warnings);
        AssertWarnings($"{Shape}abstract {declaration}", warnings);

        // Nothing can override a member of a class that is final.
        if (!members.Contains("open ", StringComparison.Ordinal))
            AssertWarnings(Shape + declaration);
    }

    /// <summary>
    /// The setter that stores a changed copy back is not written in the source, and what is reported is the property.
    /// </summary>
    [Fact]
    public void StructInAPropertyThatCanBeOverridden_IsReportedOnceForEachChange()
        => AssertWarnings(
            """
            struct Item(var Count: Int) { mutating func Up() { Count += 1 } }
            open class C(open var It: Item) {
                init { It.Count = 1; self.It.Up(); It.Count++ }
            }
            func Main() { }
            """,
            "3:12 It",
            "3:31 It",
            "3:40 It");

    [Fact]
    public void VirtualMemberOfADotNetBaseClass_IsAWarning()
        => AssertWarnings(
            "open class C : System.IO.StringWriter() {\ninit { NewLine = \"a\"; Flush(); Print(Encoding); Print(GetHashCode()) } }" + Main,
            "2:8 NewLine",
            "2:23 Flush",
            "2:38 Encoding",
            "2:55 GetHashCode");

    /// <summary>
    /// A subscript has no name of its own and is reported at its bracket. An indexer that is not virtual gives no warning.
    /// </summary>
    [Fact]
    public void VirtualIndexerOfADotNetBaseClass_IsAWarning()
        => AssertWarnings(
            "open class C : System.Collections.ArrayList() {\ninit { self[0] = 1; (self)[1] = 2 } }\nopen class D : System.Collections.Specialized.NameValueCollection() {\ninit { self[\"a\"] = \"b\" } }" + Main,
            "2:12 [",
            "2:27 [");

    [Fact]
    public void IndexerBeforeTheObjectIsAssigned_IsOnlyAnError()
        => AssertErrors(
            "open class C : System.Collections.ArrayList() {\nlet A: Int\ninit { self[0] = 1; A = 1 } }" + Main,
            "SILK2144 3:8: 'self' cannot be used until property 'A' is assigned");

    [Theory]
    [InlineData("open class C { open func Draw() { }; init(x: Int) { return; Draw() } }")]
    [InlineData("open class C { open var P: Int; init() { while true { }; P = 1; P = 2 } }")]
    public void UseThatNeverRuns_IsOnlyUnreachable(string declaration)
        => Assert.Equal(DiagnosticDescriptors.Binder.UnreachableCode, Assert.Single(Analyze(declaration + Main).Diagnostics).Descriptor);

    [Fact]
    public void AssignmentOfAPropertyWhoseConstructorIsNotKnown_IsNoWarning()
        => AssertOnlySyntaxErrors("open class C { open var P: Int; init( { }; init(x: Int) { P = 1; P = 2 } }" + Main);

    /// <summary>
    /// A use of the object before every property is assigned is an error already (rule 4.6.3).
    /// </summary>
    [Fact]
    public void UseThatIsAnError_IsNoWarningToo()
        => AssertErrors(
            "open class C { open var A: Int\ninit { Print(A); A = 1 }\nopen func F() { }\ninit { }\nopen let B: Int\ninit { F(); B = 1 } }" + Main,
            "SILK2143 2:14: Property 'A' must be assigned before it is used",
            "SILK2144 6:8: 'F' cannot be used until property 'B' is assigned");

    private static void AssertWarnings(string source, params string[] expected)
    {
        var (_, diagnostics, text) = Analyze(source);
        Assert.All(diagnostics, static diagnostic =>
        {
            Assert.Equal("SILK2245", diagnostic.Descriptor.Id);
            Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        });
        Assert.Equal(expected, diagnostics.OrderBy(static diagnostic => diagnostic.Span.Start).Select(diagnostic =>
        {
            var (line, column) = text.GetLineAndColumn(diagnostic.Span.Start);
            var name = text.GetText(diagnostic.Span).TrimStart('$');
            Assert.Equal($"Using '{(name == "[" ? "subscript" : name)}' during construction runs a subclass's override before the subclass's own properties are assigned", diagnostic.Message);
            return $"{line}:{column} {name}";
        }));
    }
}

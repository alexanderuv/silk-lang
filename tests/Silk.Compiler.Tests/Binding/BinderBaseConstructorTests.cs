using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Testing;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// <c>super(...)</c>, the call of the base constructor in the header of a constructor, and the warning
/// about members that run an override during construction.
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

    private const string OutsideHeader = "A base constructor is called in the header of a constructor: 'init(...) : super(...)'";
    private const string OnlyInHeaders = "A base constructor is called only in the header of a constructor or a class";
    private const string InClass = "A base constructor is called in the header of the class: 'class C(...) : Base(...)'";
    private const string InClassHeader = "A class with a primary constructor calls its base constructor in the class header, not with ': super(...)'";
    private const string BeforeObject = "cannot be used in the arguments of the base constructor, which run before the object exists";

    [Theory]
    [InlineData("class C : Base { init(x: Int) : super(x) { } }")]
    [InlineData("class C : Base { init(x: Int)\n: super(x)\n{ } }")]
    [InlineData("class C : Base { init(x: Int) : super(S: \"a\", N: x) { Print(N) } }")]
    [InlineData("class C : Base { init(x: Int) : super(if x > 1 { 1 } else { x }) { }; init() : self(1) { } }")]
    [InlineData("class C : Empty { init(x: Int) { } }")]
    [InlineData("class C : Empty { init(x: Int) : super() { } }")]
    [InlineData("class C : Either { init() : super(1) { }; init(x: Int) : super(b: \"\") { } }")]
    [InlineData("class C : Exception { init(m: String) : super(m) { }; init() { } }")]
    [InlineData("open class P { protected init() { } }\nclass C : P { init() { }; init(x: Int) : super() { } }")]
    [InlineData("open class P { init(x: Int = 1, y: String = \"\") { } }\nclass C : P { init() { } }")]
    [InlineData("open class P { func `init`(n: Int) { } }\nclass C : P { init(x: Int) : super() { super.`init`(1) } }")]
    public void CallOfTheBaseConstructor_IsAllowed(string declaration) => AssertNoDiagnostics(Base + declaration + Main);

    /// <summary>
    /// A .NET constructor is told about the call that the program writes. One that it leaves out passes the default values.
    /// </summary>
    [Theory]
    [InlineData("class C : CallerInfoBase { init() { } }", 5, 0, "none", "no text")]
    [InlineData("class C : CallerInfoBase { init() : super() { } }", 5, 1, ".ctor", "no text")]
    [InlineData("class C : CallerInfoBase { init() : super(2) { } }", 2, 1, ".ctor", "2")]
    [InlineData("class C : CallerInfoBase() { }", 5, 1, ".ctor", "no text")]
    public void CallerInformation_IsPassedOnlyByACallThatIsWritten(string declaration, params object[] expected)
    {
        var (program, _) = Bind(declaration + Main, TestReferences.LoadCore(TestReferences.WithLibrary));

        Assert.Empty(program.Diagnostics);
        var statement = Assert.Single(Assert.Single(Assert.Single(program.Types).Constructors).Call!.Statements);
        var call = Assert.IsType<BoundCallExpression>(Assert.IsType<BoundExpressionStatement>(statement).Expression);
        Assert.Equal(expected, call.Arguments.Select(static argument => Assert.IsType<BoundLiteralExpression>(argument).Value.BoxedValue));
    }

    /// <summary>
    /// Only the call is reported: not that the header has none, and nothing about its arguments.
    /// </summary>
    [Theory]
    [InlineData("class C : Base { init() { super.init(1) } }", "5:33")]
    [InlineData("class C : Base { init() { super.init(N, Missing) } }", "5:33")]
    [InlineData("class C : Base { init() { Print(1); super.init(1) } }", "5:43")]
    [InlineData("class C : Base { init() { super.init(1); super.init(1) } }", "5:33", "5:48")]
    [InlineData("class C : Base { init(b: Bool) { if b { super.init(1) } else { super.init(2) } } }", "5:47", "5:70")]
    [InlineData("class C : Base { init() { let a = super.init(1) } }", "5:41")]
    [InlineData("class C : Base { init() { super<Base>.init(1) } }", "5:39")]
    [InlineData("class C : Base { init() { super@C.init(1) } }", "5:35")]
    [InlineData("class C : Base { init() { super?.init(1) } }", "5:34")]
    [InlineData("class C : Base { init() { (super).init(1) } }", "5:35")]
    [InlineData("class C : Base { init() { (super.init)(1) } }", "5:34")]
    [InlineData("class C : Base { init() { super.init<Int>(1) } }", "5:33")]
    [InlineData("class C : Base { init() { super.init(1) { 2 } } }", "5:33")]
    [InlineData("class C : Base { init() : super(1) { super.init(1) } }", "5:44")]
    [InlineData("class C : Base { init() : super(1) { }; init { super.init(1) } }", "5:54")]
    [InlineData("class C : Base { init(x: Int) : super(x) { }; init() : self(1) { super.init(1) } }", "5:72")]
    public void BaseConstructorCalledOutsideAHeader_IsReportedOnce(string declaration, params string[] positions)
        => AssertErrors(Base + declaration + Main, [.. positions.Select(static position => $"SILK2241 {position}: {OutsideHeader}")]);

    /// <summary>
    /// <c>super(...)</c> outside a header, as in Java and TypeScript, means what <c>super.init(...)</c> means there.
    /// </summary>
    [Theory]
    [InlineData("class C : Base { init() { super(1) } }", "5:27")]
    [InlineData("class C : Base { init() { super(N, Missing) } }", "5:27")]
    [InlineData("class C : Base { init() { Print(1); super(1); super(1) } }", "5:37", "5:47")]
    [InlineData("class C : Base { init(b: Bool) { if b { super(1) } else { super(2) } } }", "5:41", "5:59")]
    [InlineData("class C : Base { init() { let a = super(1) } }", "5:35")]
    [InlineData("class C : Base { init() { super<Base>(1) } }", "5:27")]
    [InlineData("class C : Base { init() { super@C(1) } }", "5:27")]
    [InlineData("class C : Base { init() { (super)(1) } }", "5:28")]
    [InlineData("class C : Base { init() { super(1) { 2 } } }", "5:27")]
    [InlineData("class C : Base { init() { super(1).F() } }", "5:27")]
    [InlineData("class C : Base { init() : super(1) { super(1) } }", "5:38")]
    [InlineData("class C : Base { init() : super(1) { }; init { super(1) } }", "5:48")]
    public void SuperCalledOutsideAHeader_IsReportedOnceAsACallOfTheBaseConstructor(string declaration, params string[] positions)
        => AssertErrors(Base + declaration + Main, [.. positions.Select(static position => $"SILK2241 {position}: {OutsideHeader}")]);

    /// <summary>
    /// Where the header of a constructor cannot have the call, the message says so, and what can be written instead.
    /// </summary>
    [Theory]
    [InlineData("class C : Base { init() : super(1) { }; func F() { super.init(1) } }", $"SILK2241 5:58: {OnlyInHeaders}; write 'super.' and a member to use one of the base class")]
    [InlineData("class C : Base { init() : super(1) { }; var A: Int get() { super.init(1); return 1 } }", $"SILK2241 5:66: {OnlyInHeaders}; write 'super.' and a member to use one of the base class")]
    [InlineData("class C : Empty() { func F() { super.init() } }", $"SILK2241 5:38: {OnlyInHeaders}; write 'super.' and a member to use one of the base class")]
    [InlineData("class C : Base { init() : super(1) { }; func F(n: Int = super(1)) { } }", $"SILK2241 5:57: {OnlyInHeaders}; write 'super.' and a member to use one of the base class")]
    [InlineData("class C : Base { init() : super(1) { }; var A: Int get() { super(1); return 1 } }", $"SILK2241 5:60: {OnlyInHeaders}; write 'super.' and a member to use one of the base class")]
    [InlineData("class C : Empty() { func F() { super() } }", $"SILK2241 5:32: {OnlyInHeaders}; write 'super.' and a member to use one of the base class")]
    [InlineData("class C { func F() { super.init() } }", $"SILK2241 5:28: {OnlyInHeaders}")]
    [InlineData("class C : Base { init() : super(1) { }; init(x: Int) : super(super(1)) { } }", $"SILK2241 5:62: {OnlyInHeaders}")]
    [InlineData("interface C { func F() { super() } }", $"SILK2241 5:26: {OnlyInHeaders}")]
    [InlineData("class C(x: Int) : Base(x) { init() { super.init(1) } }", $"SILK2241 5:44: {InClass}; write ': self(...)' in the header of this constructor")]
    [InlineData("class C(x: Int) : Base(x) { init() { super(1) } }", $"SILK2241 5:38: {InClass}; write ': self(...)' in the header of this constructor")]
    [InlineData("class C(x: Int) : Base(x) { init() : self(1) { super.init(1) } }", $"SILK2241 5:54: {InClass}")]
    [InlineData("class C { init() { super.init() } }", "SILK2243 5:26: 'C' has no base class whose constructor 'super(...)' could call")]
    [InlineData("struct C { init() { super.init() } }", "SILK2243 5:27: 'C' has no base class whose constructor 'super(...)' could call")]
    [InlineData("class C { init() { super() } }", "SILK2243 5:20: 'C' has no base class whose constructor 'super(...)' could call")]
    [InlineData("struct C { init() { super() } }", "SILK2243 5:21: 'C' has no base class whose constructor 'super(...)' could call")]
    [InlineData("struct C { init { super() } }", "SILK2243 5:19: 'C' has no base class whose constructor 'super(...)' could call")]
    [InlineData("class C : Empty() { init { super() } }", "SILK2241 5:28: A base constructor is called in the header of the class: 'class C : Empty(...)'")]
    [InlineData("class C : Empty() { let A: Int = super() }", $"SILK2241 5:34: {OnlyInHeaders}; write 'super.' and a member to use one of the base class")]
    public void BaseConstructorCalledWithoutAHeaderForIt_IsReportedOnce(string declaration, string error) => AssertErrors(Base + declaration + Main, error);

    /// <summary>
    /// Without parentheses, <c>super</c> stands for no call of a constructor.
    /// </summary>
    [Theory]
    [InlineData("super", "5:27")]
    [InlineData("super[0]", "5:27")]
    public void SuperWithoutParentheses_IsNoCallOfTheBaseConstructor(string statement, string position)
        => AssertErrors(
            $"{Base}class C : Base {{ init() {{ {statement} }} }}{Main}",
            "SILK2244 5:18: The constructor must have ': super(...)' because 'Base' has no accessible constructor without arguments",
            $"SILK2230 {position}: 'super' must be followed by '.' and a member");

    [Theory]
    [InlineData("super.init()")]
    [InlineData("super()")]
    public void BaseConstructorCalledOutsideAType_IsAnErrorAboutSuper(string call)
        => AssertErrors($"func F() {{ {call} }}{Main}", "SILK2231 1:12: 'super' can only be used in a member of a class, struct or interface");

    [Theory]
    [InlineData("class C(x: Int) : Base(x) { init() : super(1) { } }", $"SILK2242 5:38: {InClassHeader}")]
    [InlineData("class C(x: Int) : Base(x) { init() : super(Missing) { self.init(1) } }", $"SILK2242 5:38: {InClassHeader}", "SILK2150 5:60: A constructor is called in the header of another one: 'init(...) : self(...)'")]
    [InlineData("class C { init() : super() { } }", "SILK2243 5:20: 'C' has no base class whose constructor 'super(...)' could call")]
    [InlineData("class C(x: Int) { init() : super() { } }", "SILK2243 5:28: 'C' has no base class whose constructor 'super(...)' could call")]
    [InlineData("struct C { init() : super() { } }", "SILK2243 5:21: 'C' has no base class whose constructor 'super(...)' could call")]
    [InlineData("struct C(x: Int) { init() : super(1) { } }", "SILK2243 5:29: 'C' has no base class whose constructor 'super(...)' could call")]
    public void CallThatTheTypeCannotHave_IsReportedOnce(string declaration, params string[] errors) => AssertErrors(Base + declaration + Main, errors);

    [Theory]
    [InlineData("super()", "SILK2050 6:18: No argument for parameter 'N' of 'Base'")]
    [InlineData("super(1, \"a\", 2)", "SILK2006 6:26: Too many arguments for 'Base': it takes 2")]
    [InlineData("super(\"a\")", "SILK2007 6:18: Argument for parameter 'N' of 'Base': cannot convert type 'String' to 'Int'")]
    [InlineData("super(Own)", $"SILK2191 6:18: 'Own' {BeforeObject}")]
    [InlineData("super(self.Own)", $"SILK2191 6:18: 'self' {BeforeObject}")]
    [InlineData("super(N)", $"SILK2191 6:18: 'N' {BeforeObject}")]
    [InlineData("super(super.N)", $"SILK2191 6:18: 'super' {BeforeObject}")]
    [InlineData("super(F())", $"SILK2191 6:18: 'F' {BeforeObject}")]
    [InlineData("super(if true { return } else { 1 })", "SILK2145 6:28: 'return' is not allowed in the arguments of a base constructor")]
    [InlineData("super(Missing)", "SILK2001 6:18: The name 'Missing' does not exist in the current context")]
    [InlineData("super(later)", "SILK2001 6:18: The name 'later' does not exist in the current context")]
    public void WrongCall_IsReportedOnce(string call, string error)
        => AssertErrors($"{Base}class C : Base {{ let Own: Int = 1; func F(): Int = 1\n  init() : {call} {{ let later = 1 }} }}{Main}", error);

    /// <summary>
    /// Without a call, <c>super.init</c> is a property of that name and stands for no call of a constructor.
    /// </summary>
    [Theory]
    [InlineData("open class B { var `init`: Int = 7; init(z: String) { } }\nclass C : B { init() { Print(super.init) } }", "SILK2244 2:15: The constructor must have ': super(...)' because 'B' has no accessible constructor without arguments")]
    [InlineData("open class B { var `init`: Int = 7; init(z: String) { } }\nclass C : B { init() : super(\"\") { super.init = 1; Print(super.init) } }")]
    [InlineData(
        "open class B { init(z: String) { } }\nclass C : B { init() { let a = super.init } }",
        "SILK2244 2:15: The constructor must have ': super(...)' because 'B' has no accessible constructor without arguments",
        "SILK2065 2:38: The type 'B' has no member named 'init'")]
    public void InheritedPropertyNamedInit_IsNoCallOfTheBaseConstructor(string declarations, params string[] errors) => AssertErrors(declarations + Main, errors);

    /// <summary>
    /// The call may be left out if the base class has a constructor that needs no arguments.
    /// </summary>
    [Theory]
    [InlineData("class C : Base { init() { } }", "SILK2244 5:18: The constructor must have ': super(...)' because 'Base' has no accessible constructor without arguments")]
    [InlineData(
        "class C : Base { init() { Print(1) }; private init(x: Int) { }; init(b: Bool) : self() { } }",
        "SILK2244 5:18: The constructor must have ': super(...)' because 'Base' has no accessible constructor without arguments",
        "SILK2244 5:47: The constructor must have ': super(...)' because 'Base' has no accessible constructor without arguments")]
    [InlineData("class C : Hidden { init() { } }", "SILK2244 5:20: The constructor cannot call one of the base class because 'Hidden' has no accessible constructor")]
    [InlineData("class C : Hidden { init() : super() { } }", "SILK2066 5:29: 'Hidden' is private and cannot be used here")]
    [InlineData(
        "class C : Either { init() { } }",
        "SILK2056 5:20: The call to 'Either' is ambiguous between 2 overloads\n4:21: Candidate: Either(a: Int)\n4:43: Candidate: Either(b: String)")]
    public void OmittedCallWithoutOneConstructorForIt_IsReported(string declaration, params string[] errors) => AssertErrors(Base + declaration + Main, errors);

    /// <summary>
    /// The arguments belong into <c>super(...)</c>, so that one is missing there is not reported too.
    /// </summary>
    [Theory]
    [InlineData("class C : Base(1) { init(x: Int) { } }", "Base")]
    [InlineData("class C : Base(1) { init(x: Int) : super(x) { }; init() { } }", "Base")]
    [InlineData("class C : Empty() { init(x: Int) { } }", "Empty")]
    public void ArgumentsInTheHeader_AreReportedOnce(string declaration, string name)
        => AssertErrors(Base + declaration + Main, $"SILK2240 5:11: 'C' calls its base constructor with ': super(...)'; list '{name}' without parentheses");

    [Theory]
    [InlineData("class C : Missing { init() : super(1) { }; init(x: Int) { } }", "SILK2014 1:11: The type 'Missing' could not be found")]
    [InlineData("struct S : Missing { init() : super(1) { } }", "SILK2014 1:12: The type 'Missing' could not be found")]
    public void BaseTypeThatIsNotKnown_IsTheOnlyError(string declaration, string error) => AssertErrors(declaration + Main, error);

    /// <summary>
    /// Code that the parser abandoned may have been the call, or the constructor that a call is for.
    /// </summary>
    [Theory]
    [InlineData("class C : Base { init() : super(1 { } }")]
    [InlineData("class C : Base { init() { super.init(1 } }")]
    [InlineData("class C : Base { init() { super(1 } }")]
    [InlineData("open class B { init(x: Int { }; init(s: String) { } }\nclass C : B { init() { } }\nclass D : B { init() : super(1, 2) { } }")]
    public void AbandonedCode_IsReportedOnlyByTheParser(string declarations) => AssertOnlySyntaxErrors(Base + declarations + Main);

    /// <summary>
    /// The body runs only if the call in the header ends, and the initializers run in every constructor whose own call
    /// of the base constructor does.
    /// </summary>
    [Fact]
    public void HeaderThatNeverEnds_MakesOnlyTheRestOfItsOwnConstructorUnreachable()
    {
        const string Endless = "if k > 0 { while true { }; 1 } else { while true { }; 2 }";
        var (_, diagnostics, text) = Analyze(
            $"{Base}class C : Base {{ let P: Int; let Q: Int = 1\ninit(k: Int) : super({Endless}) {{ }}\ninit(k: Int64) : super({Endless}) {{ P = 1 }}\ninit() : super(1) {{ P = 2 }}\ninit(s: String, k: Int) : self({Endless}) {{ Print(P); Print(Q) }} }}{Main}");

        // In each argument the values after the loops, and then the rest of the body, if there is any.
        Assert.All(diagnostics, static diagnostic => Assert.Equal(DiagnosticDescriptors.Binder.UnreachableCode, diagnostic.Descriptor));
        Assert.Equal(
            [(6, "1"), (6, "2"), (7, "1"), (7, "2"), (7, "P = 1"), (9, "1"), (9, "2"), (9, "Print(P)")],
            diagnostics.OrderBy(static diagnostic => diagnostic.Span.Start).Select(diagnostic => (text.GetLineAndColumn(diagnostic.Span.Start).Line, text.GetText(diagnostic.Span))));
    }

    /// <summary>
    /// The body of a constructor is not reported again after a statement in its header that can't be reached for the same reason. The
    /// initializers are reported if the base call of another constructor never ends either and has no such statement.
    /// </summary>
    [Theory]
    [InlineData("super")]
    [InlineData("self")]
    public void StatementInAHeaderBehindAConditionThatNeverEnds_IsReportedInsteadOfTheBody(string target)
    {
        var (_, diagnostics, text) = Analyze($$"""
            func Fail(): Nothing {
                throw Exception("x")
            }
            open class B(n: Int) {
            }
            class C : B {
                let P: Int = 1
                init {
                    Print("initializer")
                }
                init(n: Int64) : super(1) {
                    Fail()
                }
                init(s: String) : {{target}}(if Fail() {
                    1
                } else {
                    2
                }) {
                    Print("body")
                }
            }
            class D : B {
                init {
                    Print("initializer")
                }
                init() : super(if Fail() {
                    1
                } else {
                    2
                }) {
                    Print("body")
                }
                init(s: String) : super(Int.Parse(Fail())) {
                    Print("other body")
                }
            }
            func Main() {
            }
            """);

        Assert.All(diagnostics, static diagnostic => Assert.Equal(DiagnosticDescriptors.Binder.UnreachableCode, diagnostic.Descriptor));
        Assert.Equal([(15, 9), (24, 9), (27, 9)], diagnostics.Select(diagnostic => text.GetLineAndColumn(diagnostic.Span.Start)).Order());
    }

    // ---- Members that run an override during construction ----

    private const string Shape =
        "open class Shape(open let Id: Int) { open func Draw(n: Int = 1) { }; open var Level: Int = 1; open let Text: String = \"a\"; func Plain() { }; var Stored: Int = 1 }\n\n";

    /// <summary>
    /// A subclass can override what a class that can be extended inherits from an interface.
    /// </summary>
    [Theory]
    [InlineData("open class C : I {\ninit() { F(); self.P; super.F() } }", "3:10 F", "3:20 P")]
    [InlineData("abstract class C : I {\nlet Q: Int = 1; init { Q; F() } }", "3:27 F")]
    [InlineData("class C : I {\ninit() { F(); P } }")]
    public void DefaultThatASubclassCanOverride_IsAWarningDuringConstruction(string declaration, params string[] warnings)
        => AssertWarnings($"interface I {{ func F(): Int = 1; var P: Int get() = 1 }}; open class Shape(n: Int)\n{declaration}{Main}", warnings);

    /// <summary>
    /// A subclass supplies the member of an interface that an abstract class leaves out, and can override one that an
    /// <c>open</c> class implements.
    /// </summary>
    [Theory]
    [InlineData("abstract class C : I {\ninit() { F(); self.P } }", "3:10 F", "3:20 P")]
    [InlineData("abstract class C : I {\ninit { F(); P } }", "3:8 F", "3:13 P")]
    [InlineData("open class C : Shape, I {\ninit() : super(1) { F(); P }; override func F(): Int = 1; override let P: Int = 1 }", "3:21 F", "3:26 P")]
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
    [InlineData("init(n: Int) : super(1) { Draw(n) }", "4:27 Draw")]
    [InlineData("init() : self(1) { Draw() }\ninit(n: Int) : super(1) { }", "4:20 Draw")]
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
        var baseClass = members.Contains(": super(", StringComparison.Ordinal) ? "Shape" : "Shape(1)";
        var declaration = $"class C : {baseClass} {{\n{members}\n}}{Main}";

        AssertWarnings($"{Shape}open {declaration}", warnings);
        AssertWarnings($"{Shape}abstract {declaration}", warnings);

        // Nothing can override a member of a class that is final.
        if (!members.Contains("open ", StringComparison.Ordinal))
            AssertWarnings(Shape + declaration);
    }

    /// <summary>
    /// A subclass can also override a <c>protected</c> member of a library, which is named as the program does.
    /// </summary>
    [Theory]
    [InlineData("Level = 1; Print(self.Level)", "2:8 Level", "2:30 Level")]
    [InlineData("Print(self[1]); self[1] = 2", "2:18 [", "2:28 [")]
    [InlineData("Rank = 1; Print(Build(\"\"))", "2:8 Rank", "2:24 Build")]
    [InlineData("Benches = 1; super.Level = 1")]
    public void ProtectedMemberOfAnotherLanguage_IsAWarningDuringConstruction(string code, params string[] warnings)
        => AssertWarnings($"import System; open class C : Workshop(\"\") {{\ninit {{ {code} }} }}{Main}", TestReferences.LoadCore(TestReferences.WithLibrary), warnings);

    /// <summary>
    /// The same is so for a library in Silk.
    /// </summary>
    [Fact]
    public void ProtectedPropertyOfALibrary_IsAWarningDuringConstruction()
    {
        using var library = new SilkLibrary("Lib", "public open class Base() { protected open var Level: Int = 1; public open var Open: Int = 1 }; func Main() { }");

        AssertWarnings($"open class C : Base() {{\ninit {{ Level = 3; Print(self.Level + Open) }} }}{Main}", TestReferences.LoadCore(library.Options), "2:8 Level", "2:30 Level", "2:38 Open");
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
    /// A use of the object before every property is assigned is an error already.
    /// </summary>
    [Fact]
    public void UseThatIsAnError_IsNoWarningToo()
        => AssertErrors(
            "open class C { open var A: Int\ninit { Print(A); A = 1 }\nopen func F() { }\ninit { }\nopen let B: Int\ninit { F(); B = 1 } }" + Main,
            "SILK2143 2:14: Property 'A' must be assigned before it is used",
            "SILK2144 6:8: 'F' cannot be used until property 'B' is assigned");

    private static void AssertWarnings(string source, params string[] expected) => AssertWarnings(source, TestReferences.Core, expected);

    private static void AssertWarnings(string source, CoreTypes core, params string[] expected)
    {
        var (_, diagnostics, text) = Analyze(source, core);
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

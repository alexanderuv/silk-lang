using System.Globalization;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Analysis;

/// <summary>
/// Flow analysis reports nothing about code that has a syntax or binding error in it, or that uses something whose type is unknown
/// because of an error elsewhere, and the errors about null in that code wait too.
/// </summary>
public sealed class CodeWithErrorsTests
{
    private const string Main = """

        func Main() {
        }
        """;

    // ---- What waits for the error ----

    [Fact]
    public void MisspelledCall_IsTheOnlyErrorOfItsFunction()
        => AssertReported("""
            func Size(text: String): Int {
                let n: Int
                Prnt(text)
                return n
            }
            """, "SILK2002 3:5");

    [Theory]
    [InlineData("func F(): Int {\n@\n}")]
    [InlineData("func F(): Nothing {\n@\n}")]
    [InlineData("func F() {\nvar n: Int\nPrint(n)\n@\n}")]
    [InlineData("func F() {\nlet n: Int\nn = 1\nn = 2\n@\n}")]
    [InlineData("func F() {\n@\nreturn\nPrint(1)\n}")]
    [InlineData("var P: Int\nget() {\n@\n}\nset(value) {\n}")]
    [InlineData("class C {\nlet P: Int\ninit {\n@\n}\n}")]
    [InlineData("class C {\nlet P: Int\ninit {\nPrint(P)\nP = 1\n@\n}\n}")]
    [InlineData("class C {\nlet P: Int\ninit {\nF()\nP = 1\n@\n}\nfunc F() {\n}\n}")]
    [InlineData("class C {\nlet P: Int\ninit {\nP = 1\nP = 2\n@\n}\n}")]
    [InlineData("class C {\nlet P: Int\ninit(n: Int) {\n@\n}\n}")]
    [InlineData("class C(let P: Int) {\ninit(): self(1) {\nP = 2\n@\n}\n}")]
    [InlineData("open class C {\ninit {\nF()\n@\n}\nopen func F() {\n}\n}")]
    public void ErrorInCode_IsTheOnlyOne(string code)
    {
        // The code has something to report without the error.
        Assert.NotEmpty(Reported($"{code.Replace("@\n", "", StringComparison.Ordinal)}{Main}"));

        var line = code[..code.IndexOf('@', StringComparison.Ordinal)].Count(static character => character == '\n') + 1;
        AssertReported(code.Replace("@", "missing", StringComparison.Ordinal), $"SILK2001 {line}:1");
        Assert.StartsWith("SILK1", Assert.Single(Reported($"{code.Replace("@", "let = 1", StringComparison.Ordinal)}{Main}")), StringComparison.Ordinal);
    }

    // ---- Each piece of code by itself ----

    [Theory]
    [InlineData("func F() {\n@\n}\nfunc G(): Int {\n}", "SILK2010 4:6")]
    [InlineData("func F(n: Int = @): Int {\n}", "SILK2010 1:6")]
    [InlineData("func F(n: Int = if true {\nlet x: Int\nx\n} else {\n1\n}) {\n@\n}", "SILK2030 3:1")]
    [InlineData("class C {\nvar P: Int\nget() {\n}\nset(value) {\n@\n}\n}", "SILK2142 3:1")]
    [InlineData("class C {\nlet P: Int\nfunc F() {\n@\n}\n}", "SILK2138 2:5")]
    [InlineData("class C {\nlet P: Int\nvar Q: Int\nget() {\nreturn @\n}\nset(value) {\n}\n}", "SILK2138 2:5")]
    [InlineData("class C {\nlet P: Int\ninit(n: Int = @) {\n}\n}", "SILK2146 3:1")]
    [InlineData("class C {\nlet P: Int = @\nfunc F(): Int {\n}\n}", "SILK2010 3:6")]
    [InlineData("open class C {\ninit {\n@\n}\n}\nclass D : C() {\nlet P: Int\n}", "SILK2138 7:5")]
    [InlineData("class C {\nlet P: Int = @\nclass D {\nlet Q: Int\n}\n}", "SILK2138 4:5")]
    [InlineData("let P: Int = @\nlet Q: Int = if true {\nlet x: Int\nx\n} else {\n1\n}", "SILK2030 4:1")]
    [InlineData("var P: Int = @\nget() {\nfield\n}", "SILK2142 2:1")]
    public void ErrorInOtherCode_LeavesTheRestReported(string code, string other)
        => Assert.Equal(["SILK2001", other], Reported($"{code.Replace("@", "missing", StringComparison.Ordinal)}{Main}")
            .Select(static error => error.StartsWith("SILK2001", StringComparison.Ordinal) ? "SILK2001" : error).Order(StringComparer.Ordinal));

    /// <summary>
    /// All the code that creates an object assigns its properties together, also the arguments for the base class and the constructors with
    /// <c>self(...)</c>.
    /// </summary>
    [Theory]
    [InlineData("class C {\nlet P: Int\nlet Q: Int = @\n}")]
    [InlineData("class C {\nlet P: Int\ninit {\n@\n}\ninit {\n}\n}")]
    [InlineData("open class B(let N: Int)\nclass C : B(@) {\nlet P: Int\n}")]
    [InlineData("class C {\nlet P: Int\ninit() {\n}\ninit(n: Int): self() {\n@\n}\n}")]
    [InlineData("class C {\nlet P: Int\ninit() {\n}\ninit(n: Int): self(@) {\n}\n}")]
    public void ErrorWhereAnObjectIsCreated_CountsForAllOfThatCode(string code)
        => Assert.StartsWith("SILK2001", Assert.Single(Reported($"{code.Replace("@", "missing", StringComparison.Ordinal)}{Main}")), StringComparison.Ordinal);

    /// <summary>
    /// The header of a type and the declarations of its properties say what the code that creates an object has to do.
    /// </summary>
    [Theory]
    [InlineData("class C : Missing {\nlet P: Int\n}", "SILK2014 1:11")]
    [InlineData("class C {\nlet P: Int\nvar Q: Itn\nget() = 1\n}", "SILK2014 3:8")]
    public void ErrorInTheHeaderOrAPropertyOfAType_CountsForTheCodeThatCreatesAnObject(string code, string error) => AssertReported(code, error);

    /// <summary>
    /// Unreachable code waits for the other errors about paths in the same code, and for no others.
    /// </summary>
    [Theory]
    [InlineData("class C {\nlet P: Int = if true {\nlet x: Int\nx\n} else {\n1\n}\ninit(n: Int) {\nreturn\nPrint(1)\n}\n}", "SILK2030 4:1")]
    [InlineData("class C {\nlet P: Int\ninit(n: Int) {\nP = 1\nreturn\nPrint(1)\n}\n}", "SILK2032 6:1")]
    [InlineData("func F(n: Int = if true {\nlet x: Int\nx\n} else {\n1\n}) {\nreturn\nPrint(1)\n}", "SILK2030 3:1", "SILK2032 8:1")]
    public void UnreachableCode_WaitsForTheErrorsOfTheSameCode(string code, params string[] errors) => AssertReported(code, errors);

    /// <summary>
    /// The one that is left out is the first that can't be reached.
    /// </summary>
    [Fact]
    public void InitializersAfterOneThatIsLeftOut_AreNotReportedAsUnreachable()
    {
        const string Source = """
            func Fail(): Nothing {
                throw Exception()
            }
            let A: Int = Fail()
            let B: Int = @
            let C: Int = 2
            """;

        AssertReported(Source.Replace("@", "missing", StringComparison.Ordinal), "SILK2001 5:14");
        AssertReported(Source.Replace("@", "1", StringComparison.Ordinal), "SILK2032 5:14");
    }

    [Fact]
    public void MissingMain_CountsForNoCode()
        => Assert.Equal(["SILK2004 1:1", "SILK2010 1:6"], Reported("func F(): Int {\n}"));

    /// <summary>
    /// The property may be one that is not assigned, and then it may be meant to be <c>abstract</c>.
    /// </summary>
    [Fact]
    public void OverrideOfAPropertyOfAClassWithAnError_IsReportedOnceThatIsFixed()
    {
        const string Source = """
            open class A {
                let Size: Int
                init {
                    @
                }
            }
            class B : A() {
                override let Size: Int = 1
            }
            """;

        AssertReported(Source.Replace("@", "missing", StringComparison.Ordinal), "SILK2001 4:9");
        AssertReported(Source.Replace("@", "Size = 1", StringComparison.Ordinal), "SILK2196 8:18");
        AssertReported(Source.Replace("init {", "init( {", StringComparison.Ordinal).Replace("@", "", StringComparison.Ordinal), "SILK1007 3:11");
    }

    /// <summary>
    /// The error about the override is not reported while the property has no value, so it holds back nothing either.
    /// </summary>
    [Fact]
    public void OverrideOfAPropertyWithoutAValue_LeavesItsClassChecked()
        => AssertReported("""
            open class A {
                let Size: Int
            }
            class B : A() {
                override let Size: Int = 1
                let P: Int
            }
            """, "SILK2138 2:9", "SILK2138 6:9");

    [Fact]
    public void OverrideOfAPropertyThatIsNotOpen_CountsForItsClass()
        => AssertReported("""
            open class A {
                var Size: Int
                    get() = 1
            }
            class B : A() {
                override var Size: Int
                    get() = 2
                let P: Int
            }
            """, "SILK2196 6:18");

    /// <summary>
    /// Code with an error may use any property, so nothing says which one to declare first.
    /// </summary>
    [Theory]
    [InlineData("1", true)]
    [InlineData("missing", false)]
    public void AdviceToDeclareAPropertyFirst_NeedsCodeWithoutAnError(string value, bool isGiven)
    {
        var source = $"let A: Int = B\nlet B: Int = F()\nfunc F(): Int {{\nreturn {value}\n}}{Main}";

        var (_, diagnostics, _) = Analyze(source);

        Assert.Equal(isGiven, Assert.Single(diagnostics, static diagnostic => diagnostic.Descriptor.Id == "SILK2176").Notes.Any());
    }

    // ---- Unknown types ----

    [Theory]
    [InlineData("func Fail(): Nothin {\nthrow Exception()\n}\nfunc F(): Int {\nFail()\n}", "SILK2014 1:14")]
    [InlineData("func Fail(message: Strng): Nothing {\nthrow Exception()\n}\nfunc F(): Int {\nFail(\"a\")\n}", "SILK2014 1:20")]
    [InlineData("func Show(n: Itn) {\n}\nfunc F(c: Bool): Int {\nShow(if c {\nreturn 1\n} else {\nreturn 2\n})\n}", "SILK2014 1:14")]
    [InlineData("class A {\nlet IsOn: Bol = true\nfunc F(): Int {\nwhen IsOn {\ntrue -> return 1\nfalse -> return 2\n}\n}\n}", "SILK2014 2:11")]
    [InlineData("class A {\nvar N: Itn = 1\n}\nfunc F(a: A): Int {\na.N = 5\n}", "SILK2014 2:8")]
    [InlineData("func F(): Int {\nG()\n}\nfunc G() = missing", "SILK2001 4:12")]
    [InlineData("class A {\nlet P: Int\nlet Q: Itn\n}", "SILK2014 3:8")]
    [InlineData("class A(let N: Itn) {\nfunc F(): Int {\nN = 5\n}\n}", "SILK2014 1:16")]
    [InlineData("class A {\nvar P: Itn\nget() {\nPrint(1)\n}\n}", "SILK2014 2:8")]
    [InlineData("class A<T> {\nfunc F(): T? {\n}\n}", "SILK2015 1:8")]
    public void CodeThatUsesAnUnknownType_WaitsForItsDeclaration(string code, string error) => AssertReported(code, error);

    [Fact]
    public void CodeThatUsesNothingOfAnUnknownType_IsChecked()
        => AssertReported("""
            class A {
                let P: Itn = 1
                func F(): Int {
                }
            }
            func G(a: A): Int {
            }
            """, "SILK2014 2:12", "SILK2010 3:10", "SILK2010 6:6");

    // ---- Errors about null ----

    /// <summary>
    /// Whatever would be no error if a value were not null waits.
    /// </summary>
    [Theory]
    [InlineData("x.Length")]
    [InlineData("x[0]")]
    [InlineData("n + 1")]
    [InlineData("-n")]
    [InlineData("n + l")]
    [InlineData("var m = n\nm++")]
    [InlineData("var m = n\nm += 1")]
    [InlineData("var m = null")]
    [InlineData("let m: Int = n")]
    [InlineData("let m: Int = null")]
    [InlineData("let m: String = x ?? null")]
    [InlineData("null.ToString()")]
    [InlineData("Math.Abs(n)")]
    [InlineData("throw null")]
    [InlineData("for i in 0...n {\n}")]
    [InlineData("when n {\nin 0...3 -> 1\nelse -> 2\n}")]
    [InlineData("let m = when b {\ntrue -> 1\nfalse -> 2\n}")]
    [InlineData("while b {\n}")]
    public void ErrorAboutNull_WaitsForTheOthersOfItsCode(string statements)
    {
        const string Start = "func F(x: String?, n: Int?, l: Long?, b: Bool?) {\n";
        Assert.NotEmpty(Reported($"{Start}{statements}\n}}{Main}"));
        AssertReported($"{Start}missing\n{statements}\n}}", "SILK2001 2:1");
        AssertReported($"{Start}if b != null {{\n{statements}\n}}\nmissing\n}}", $"SILK2001 {statements.Count(static character => character == '\n') + 5}:1");
        Assert.StartsWith("SILK1", Assert.Single(Reported($"{Start}{statements}\nlet = 1\n}}{Main}")), StringComparison.Ordinal);
    }

    /// <summary>
    /// These would be errors without null too, or are only warnings, which another error does not explain.
    /// </summary>
    [Theory]
    [InlineData("let m: Int = l", "SILK2009 3:14")]
    [InlineData("if l == 0 {\nreturn null\n}", "SILK2353 4:8")]
    [InlineData("if x {\n}", "SILK2029 3:4")]
    [InlineData("n.HasValue", "SILK2065 3:3")]
    [InlineData("\"\"!!.Length", "SILK2361 3:3")]
    [InlineData("1 == null", "SILK2362 3:1")]
    public void OtherDiagnosticThatMentionsNull_DoesNotWait(string statement, string diagnostic)
        => AssertReported($"func F(x: String?, n: Int?, l: Long?) {{\nmissing\n{statement}\n}}", "SILK2001 2:1", diagnostic);

    [Theory]
    [InlineData("func F() {\nmissing\n}\nfunc G(x: String?) {\nx.Length\n}", "SILK2351 5:3")]
    [InlineData("func F(n: Int = missing, m: Int = null) {\n}", "SILK2353 1:35")]
    [InlineData("func F(x: String?, n: Int = missing) {\nx.Length\n}", "SILK2351 2:3")]
    [InlineData("class C(let X: String?) {\nlet P: Int = missing\nfunc F() {\nX.Length\n}\n}", "SILK2351 4:3")]
    [InlineData("let P: Int = missing\nlet Q: Int = null", "SILK2353 2:14")]
    public void ErrorAboutNullInOtherCode_IsReported(string code, string aboutNull)
        => Assert.Equal(["SILK2001", aboutNull], Reported(code + Main).Select(static error => error.StartsWith("SILK2001", StringComparison.Ordinal) ? "SILK2001" : error));

    /// <summary>
    /// A declaration with an error counts for the code that uses it.
    /// </summary>
    [Theory]
    [InlineData("func Get(): Wrong {\n}\nfunc F(x: String?) {\nlet y = Get()\nx.Length\n}", "SILK2014 1:13")]
    [InlineData("func Set(n: Wrong) {\n}\nfunc F(x: String?) {\nSet(1)\nx.Length\n}", "SILK2014 1:13")]
    [InlineData("let P = missing\nfunc F(x: String?) {\nPrint(P)\nx.Length\n}", "SILK2001 1:9")]
    [InlineData("class C {\nvar P: Wrong\n}\nfunc F(c: C, x: String?) {\nc.P = 1\nx.Length\n}", "SILK2014 2:8")]
    [InlineData("class C {\nvar P: Wrong\n}\nfunc F(c: C, x: String?) {\nc.P.Go()\nx.Length\n}", "SILK2014 2:8")]
    [InlineData("class C : Wrong {\n}\nfunc F(c: C, x: String?) {\nc.Go()\nx.Length\n}", "SILK2014 1:11")]
    [InlineData("func F(x: String?) {\nlet n = Get()\nx.Length\n}\nfunc Get() = missing", "SILK2001 5:14")]
    [InlineData("func F(x: String?) = x.Length + Get()\nfunc Get() = missing", "SILK2001 2:14")]
    [InlineData("func F(x: String?) {\nGet()\nx.Length\n}\nfunc Get() = Other()\nfunc Other(): Wrong {\n}", "SILK2014 6:15")]
    [InlineData("func Other(): Wrong {\n}\nfunc Get() = Other()\nfunc F(x: String?) {\nGet()\nx.Length\n}", "SILK2014 1:15")]
    [InlineData("func F(x: String?) {\nPrint(P)\nx.Length\n}\nlet P = Q\nlet Q = missing", "SILK2001 6:9")]
    // The body of what it uses has two errors, one of them about null.
    [InlineData("let P = (null ?? 1) + missing\nfunc F(x: String?) {\nPrint(P)\nx.Length\n}", "SILK2001 1:23")]
    // Without null, the other argument would be the only error of the call.
    [InlineData("func F(n: Int?) {\nSystem.Math.Max(missing, n)\n}", "SILK2001 2:17")]
    [InlineData("func Set(d: System.DayOfWeek, n: Int) {\n}\nfunc Set(d: String, n: Int) {\n}\nfunc F(n: Int?) {\nSet(true ? .Monday : missing, n)\n}", "SILK2001 6:22")]
    public void ErrorAboutNullBesideAnUnknownType_WaitsForItsDeclaration(string code, string error) => AssertReported(code, error);

    /// <summary>
    /// A type that is unknown because of an error about null in the same code is no other error.
    /// </summary>
    [Theory]
    [InlineData("func F(x: String?) {\nlet y = x.Length\ny.Go()\nPrint(y)\nx.Trim()\n}\nfunc G() {\nmissing\n}", "SILK2351 2:11", "SILK2351 5:3", "SILK2001 8:1")]
    [InlineData("func F() {\nvar y = null\ny.Go()\ny = 1\nnull.Go()\n}\nfunc G() {\nmissing\n}", "SILK2354 2:9", "SILK2355 5:1", "SILK2001 8:1")]
    // What '.Monday' is a member of is not known without an overload, but it is no error.
    [InlineData("func Set(d: System.DayOfWeek, n: Int) {\n}\nfunc Set(d: String, n: Int) {\n}\nfunc F(x: String?, n: Int?) {\nSet(.Monday, n)\nx.Length\n}", "SILK2055 6:1", "SILK2351 7:3")]
    // An argument has an error about null too.
    [InlineData("func F(x: String?, n: Int?) {\nSystem.Math.Max(x.Length, n)\nx.Trim()\n}", "SILK2055 2:13", "SILK2351 2:19", "SILK2351 3:3")]
    [InlineData("func F(x: String?, n: Int?) {\nSystem.Math.Max(n, -n)\nx.Trim()\n}", "SILK2055 2:13", "SILK2021 2:20", "SILK2351 3:3")]
    [InlineData("func F(x: String?, n: Int?) {\nSystem.Math.Max(System.Math.Max(n, 1), n)\nx.Trim()\n}", "SILK2055 2:13", "SILK2055 2:29", "SILK2351 3:3")]
    // Each class uses a property of the other one whose type is unknown.
    [InlineData("class C {\nlet P = null\ninit {\nPrint(D().Q)\n}\n}\nclass D {\nlet Q = null\ninit {\nPrint(C().P)\n}\n}", "SILK2354 2:9", "SILK2354 8:9")]
    [InlineData("let P = null\nfunc F(x: String?) {\nPrint(P)\nx.Length\n}", "SILK2354 1:9", "SILK2351 4:3")]
    // The error in 'G' has nothing to do with the others.
    [InlineData("class C {\nlet P = null\ninit {\nPrint(P)\n}\n}\nfunc G() {\nmissing\n}", "SILK2354 2:9", "SILK2001 8:1")]
    [InlineData("class C(let X: String?) {\nlet P = X.Length\ninit {\nPrint(P)\n}\n}\nfunc G() {\nmissing\n}", "SILK2351 2:11", "SILK2001 8:1")]
    [InlineData("class C {\nlet P = null\ninit {\nPrint(D().Q)\n}\n}\nclass D {\nlet Q = null\ninit {\nPrint(C().P)\n}\n}\nfunc G() {\nmissing\n}", "SILK2354 2:9", "SILK2354 8:9", "SILK2001 14:1")]
    [InlineData("let P = null\nfunc F(x: String?) {\nPrint(P)\nP.Go()\nx.Length\n}\nfunc G() {\nmissing\n}", "SILK2354 1:9", "SILK2351 5:3", "SILK2001 8:1")]
    [InlineData("func F(x: String?) {\nPrint(Get() + 1)\nx.Length\n}\nfunc Get() = Other()\nfunc Other() = null\nfunc G() {\nmissing\n}", "SILK2351 3:3", "SILK2354 6:16", "SILK2001 8:1")]
    public void ErrorsThatAreAllAboutNull_AreAllReported(string code, params string[] errors) => AssertReported(code, errors);

    // ---- Syntax errors outside a declaration ----

    /// <summary>
    /// A <c>}</c> too many may belong to any function of the file.
    /// </summary>
    [Fact]
    public void BrokenTextAtTheTopLevel_CountsForTheWholeFile()
    {
        Assert.All(Reported("""
            func F(c: Bool): Int {
                while true {
                    if c {
                        Print(0)
                        }
                    }
                    return 1
                }
            }
            func G(): Int {
            }
            class C {
                let P: Int
                func H(): Int {
                }
            }
            """ + Main), static error => Assert.StartsWith("SILK1", error, StringComparison.Ordinal));
    }

    /// <summary>
    /// What follows the <c>}</c> too many looks like a declaration, but may belong to the code before it.
    /// </summary>
    [Theory]
    [InlineData("class C {\nlet P: Int\nfunc F() {\n}\n}\ninit {\nP = 1\n}\n}")]
    [InlineData("func F(a: Bool): Int {\nif a {\n}\n}\nval y = 2\nreturn y\n}")]
    public void DeclarationAfterABraceTooMany_CountsForTheWholeFile(string code)
        => Assert.All(Reported($"{code}\nfunc G(): Int {{\n}}{Main}"), static error => Assert.StartsWith("SILK1", error, StringComparison.Ordinal));

    /// <summary>
    /// In a type, the <c>}</c> may belong to any code of the type, also if the text looks like a constructor.
    /// </summary>
    [Theory]
    [InlineData("func Next(isFar: Bool): C {\nif isFar {\n}\n}\nnew C(2)\nreturn C(1)\n}")]
    [InlineData("func A(n: Int\nPrint(1)\n}")]
    [InlineData("init(n: Int\nPrint(1)\n}")]
    public void BrokenMemberWithABraceTooMany_CountsForTheWholeType(string member)
        => Assert.All(Reported($"class C {{\nlet P: Int\n{member}\nfunc Size(): Int {{\n}}\n}}{Main}"), static error => Assert.StartsWith("SILK1", error, StringComparison.Ordinal));

    /// <summary>
    /// The declarations beside a missing separator are complete.
    /// </summary>
    [Theory]
    [InlineData("let X: Int = 1 let Y: Int = 2\nfunc F(): Int {\n}", "SILK1006 1:16", "SILK2010 2:6")]
    [InlineData("class C {\nlet X: Int = 1 let Y: Int = 2\nlet P: Int\n}", "SILK1006 2:16", "SILK2138 3:5")]
    [InlineData("import System import System.Text\nfunc F(): Int {\n}", "SILK1006 1:15", "SILK2010 2:6")]
    public void MissingSeparatorBetweenDeclarations_CountsForNoCode(string code, params string[] errors) => AssertReported(code, errors);

    [Fact]
    public void BrokenTextInAType_CountsForTheDefaultValuesOfItsHeader()
        => AssertReported("class C(n: Int = if true {\nlet x: Int\nx\n} else {\n1\n}) {\n)\n}", "SILK1014 7:1");

    [Fact]
    public void BrokenTextInAType_CountsForAllOfItsCode()
        => AssertReported("""
            class C {
                let P: Int
                func F(): Int {
                }
                )
                class D {
                    let Q: Int
                    var R: Int
                        get() {
                        }
                        set(value) {
                        }
                }
            }
            func G(): Int {
            }
            """, "SILK1014 5:5", "SILK2010 15:6");

    /// <summary>
    /// The functions around a broken declaration that has a name are still checked, also when the error is found at the one after it.
    /// </summary>
    [Theory]
    [InlineData("let A: Int =\nfunc F(): Int {\n}", "SILK2010 2:6")]
    [InlineData("func A( {\n}\nfunc F(): Int {\n}", "SILK2010 3:6")]
    [InlineData("func F(): Int {\n}\nfunc A() {", "SILK2010 1:6")]
    [InlineData("class C {\nlet A: Int =\nfunc F(): Int {\n}\n}", "SILK2010 3:6")]
    [InlineData("class C {\nlet P: Int\nfunc F(): Int {\n}\nlet A: Int =\n}", "SILK2010 3:6")]
    [InlineData("class C {\nlet P: Int\nfunc F(): Int {\n}\ninit( {\n}\n}", "SILK2010 3:6")]
    public void BrokenDeclaration_LeavesTheFunctionsAroundItChecked(string code, params string[] others)
    {
        var errors = Reported($"{code}{(code.EndsWith('{') ? "" : Main)}").ToList();

        Assert.Single(errors, static error => error.StartsWith("SILK1", StringComparison.Ordinal));
        Assert.Equal(others, errors.Where(static error => error.StartsWith("SILK2", StringComparison.Ordinal) && !error.StartsWith("SILK2004", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// What a broken member was meant to be is not known, so it may assign the properties. The functions of the type are still checked.
    /// </summary>
    [Theory]
    [InlineData("let A: Int = try {\nP = 1\n2\n} catch (e: FormatException) {\nthrow\n}")]
    [InlineData("let A: Int = 1 +* 2")]
    [InlineData("let A Int = 1")]
    [InlineData("val A: Int = 1")]
    [InlineData("let A: class Int = 1")]
    [InlineData("let A: Int =\nfunc G( {\n}")]
    [InlineData("var A: Int\nget( {\nreturn 1\n}")]
    [InlineData("var A: Int\nget( {\nreturn 1\n}\nconstructor(n: Int) {\nP = n\n}")]
    [InlineData("func G( {\n}")]
    [InlineData("func G(x: class Int) {\n}\nconstructor(n: Int) {\nP = n\n}")]
    [InlineData("class D( {\n}")]
    public void BrokenMember_CountsForTheCodeThatCreatesAnObject(string member)
    {
        foreach (var type in new[] { "class", "struct" })
        {
            var errors = Reported($"{type} C {{\nlet P: Int\n{member}\nfunc F(): Int {{\n}}\n}}{Main}").Where(static error => !error.StartsWith("SILK1", StringComparison.Ordinal));

            Assert.StartsWith("SILK2010", Assert.Single(errors), StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("class C {\nlet P: Int\nclass D {\nlet Q: Int\nlet A: Int = 1 +* 2\n}\n}", "SILK2138 2:5")]
    [InlineData("let P: Int\nlet A: Int = 1 +* 2", "SILK2175 1:5")]
    [InlineData("interface I {\nlet P: Int\nlet A: = 1\nfunc F(): Int {\n}\n}", "SILK2010 4:6")]
    public void BrokenMember_CountsForNoCodeOutsideItsType(string code, string other)
        => Assert.Equal([other], Reported($"{code}{Main}").Where(static error => !error.StartsWith("SILK1", StringComparison.Ordinal)));

    [Theory]
    [InlineData("[A]")]
    [InlineData("@A")]
    [InlineData("@A\n[B(1)]")]
    public void Annotations_CountForTheDeclarationAfterThem(string text)
        => Assert.Equal(["SILK2010 1:6"], Reported($"func F(): Int {{\n}}\n{text}\nfunc G(): Int {{\n}}{Main}").Where(static error => !error.StartsWith("SILK1", StringComparison.Ordinal)));

    [Fact]
    public void WordThatIsNoModifier_CountsForTheDeclarationAfterIt()
        => AssertReported("""
            func F(): Int {
            }
            overide func G(): Int {
            }
            class C {
                let P: Int
                func H(): Int {
                }
                statik func I(): Int {
                }
                statik class D {
                    let Q: Int
                    func J(): Int {
                    }
                }
            }
            """, "SILK2010 1:6", "SILK1002 3:1", "SILK2138 6:9", "SILK2010 7:10", "SILK1014 9:5", "SILK1014 11:5", "SILK2010 13:14");

    /// <summary>
    /// Asserts that a compilation of <paramref name="code"/>, which has no <c>Main</c>, reports <paramref name="expected"/>, in source order.
    /// </summary>
    private static void AssertReported(string code, params string[] expected) => Assert.Equal(expected, Reported(code + Main));

    /// <summary>
    /// Gets the diagnostics of the parser, the binder and flow analysis for <paramref name="source"/> in source order, each written
    /// <c>id line:column</c>.
    /// </summary>
    private static IEnumerable<string> Reported(string source)
    {
        var text = SourceText.From(source);
        var parser = new Parser(new Silk.Compiler.Lexer.Lexer(text));
        var unit = parser.Parse();
        return parser.Diagnostics.Concat(Analyze(unit, parser.Diagnostics).Diagnostics).OrderBy(static diagnostic => diagnostic.Span.Start).Select(diagnostic =>
        {
            var (line, column) = text.GetLineAndColumn(diagnostic.Span.Start);
            return string.Create(CultureInfo.InvariantCulture, $"{diagnostic.Descriptor.Id} {line}:{column}");
        });
    }
}

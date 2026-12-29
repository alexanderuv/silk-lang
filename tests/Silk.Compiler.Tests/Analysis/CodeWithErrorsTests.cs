using System.Globalization;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Analysis;

/// <summary>
/// Flow analysis reports nothing about code that has a syntax or binding error in it, or that uses something whose type is unknown
/// because of an error elsewhere (rule 6.29).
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
    /// A name before a declaration, on its line, is no modifier of it, but may be meant as one.
    /// </summary>
    [Theory]
    [InlineData("func F(): class Int func G(): Int {\n}", "SILK1003 1:11")]
    [InlineData("let A: class Int func G(): Int {\n}", "SILK1003 1:8")]
    public void DeclarationAfterATypeWhereATypeIsDue_WaitsForTheError(string code, string error) => AssertReported(code, error);

    /// <summary>
    /// So does a type with one, where another type is due.
    /// </summary>
    [Theory]
    [InlineData("let A: class Int = 1 }")]
    [InlineData("func A(x: class Int }")]
    public void TypeWithABraceTooManyWhereATypeIsDue_CountsForTheWholeFile(string code)
        => Assert.All(Reported($"func F(): Int {{\n}}\n{code}\nfunc G(): Int {{\n}}{Main}"), static error => Assert.StartsWith("SILK1", error, StringComparison.Ordinal));

    /// <summary>
    /// In a type, the <c>}</c> may belong to any code of the type, also if the text looks like a constructor.
    /// </summary>
    [Theory]
    [InlineData("func Next(isFar: Bool): C {\nif isFar {\n}\n}\nnew C(2)\nreturn C(1)\n}")]
    [InlineData("func A(n: Int\nPrint(1)\n}")]
    [InlineData("init(n: Int\nPrint(1)\n}")]
    [InlineData("let A: class Int = 1\n}")]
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
    /// A broken declaration that has a name is one of its own, also when the error is found at the declaration after it. One of a property
    /// or constructor belongs to the code that creates an object.
    /// </summary>
    [Theory]
    [InlineData("let A: Int =\nfunc F(): Int {\n}", "SILK2010 2:6")]
    [InlineData("func A( {\n}\nfunc F(): Int {\n}", "SILK2010 3:6")]
    [InlineData("func F(): Int {\n}\nfunc A() {", "SILK2010 1:6")]
    [InlineData("class C {\nlet A: Int =\nfunc F(): Int {\n}\n}", "SILK2010 3:6")]
    [InlineData("class C {\nlet P: Int\nfunc F(): Int {\n}\nlet A: Int =\n}", "SILK2010 3:6")]
    [InlineData("class C {\nlet P: Int\nfunc F(): Int {\n}\ninit( {\n}\n}", "SILK2010 3:6")]
    public void BrokenDeclaration_IsOneOfItsOwn(string code, params string[] others)
    {
        var errors = Reported($"{code}{(code.EndsWith('{') ? "" : Main)}").ToList();

        Assert.Single(errors, static error => error.StartsWith("SILK1", StringComparison.Ordinal));
        Assert.Equal(others, errors.Where(static error => error.StartsWith("SILK2", StringComparison.Ordinal) && !error.StartsWith("SILK2004", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// The code that creates an object has the declarations of its properties in it, whether the parser understands them or not.
    /// </summary>
    [Theory]
    [InlineData("let A: Int = 1 +* 2")]
    [InlineData("let A: Int = Int.Parse(1 +* 2)")]
    [InlineData("let A: Int = 1 + get(1 +* 2)")]
    [InlineData("let A: Int = try {\nP = 1\n2\n} catch (e: FormatException) {\nthrow\n}")]
    [InlineData("let A: Int =")]
    [InlineData("let A Int = 1")]
    [InlineData("let A Int")]
    [InlineData("var A Int\nget() = 1")]
    [InlineData("let A: Int by get(1 +* 2)")]
    [InlineData("let A get = 1")]
    [InlineData("let A set Int = 1")]
    [InlineData("let A: = 1")]
    [InlineData("let A: class Int = 1")]
    [InlineData("public Int A = 1")]
    [InlineData("private A")]
    [InlineData("A: Int = 1")]
    [InlineData("val A: Int = 1")]
    [InlineData("val A: Int = 1\nfun G() {\n}")]
    [InlineData("fun G() {\n}\nval A: Int = 1")]
    [InlineData("var A: Int\nget( {\n}\nval B: Int = 1")]
    [InlineData("func G(x: class Int) {\n}\nval A: Int = 1")]
    public void BrokenProperty_CountsForTheCodeThatCreatesAnObject(string property) => AssertHoldsBackTheCreation(property);

    /// <summary>
    /// So does a constructor that the parser takes into the broken text of the member before it.
    /// </summary>
    [Theory]
    [InlineData("var A: Int\nget( {\n}\nconstructor(n: Int) {\nP = n\n}")]
    [InlineData("var A: Int\nget() = 1 +* 2\n(n: Int) {\nP = n\n}")]
    [InlineData("var A: Int\nget( init(n: Int) {\nP = n\n}")]
    [InlineData("var A: Int\nset(v: class Int) {\n}\nconstructor(n: Int) {\nP = n\n}")]
    [InlineData("func G(x: class Int) {\n}\nconstructor(n: Int) {\nP = n\n}")]
    [InlineData("func G(): class Int\n(n: Int) {\nP = n\n}")]
    public void ConstructorInABrokenMember_CountsForTheCodeThatCreatesAnObject(string member) => AssertHoldsBackTheCreation(member);

    /// <summary>
    /// Asserts that <paramref name="member"/>, which has a syntax error, holds back the error about the property before it, but not that
    /// about the function after it.
    /// </summary>
    private static void AssertHoldsBackTheCreation(string member)
    {
        foreach (var type in (ReadOnlySpan<string>)["class", "struct"])
        {
            var errors = Reported($"{type} C {{\nlet P: Int\n{member}\nfunc F(): Int {{\n}}\n}}{Main}").ToList();

            Assert.Equal(2, errors.Count);
            Assert.Single(errors, static error => error.StartsWith("SILK1", StringComparison.Ordinal));
            Assert.Single(errors, static error => error.StartsWith("SILK2010", StringComparison.Ordinal));
        }
    }

    /// <summary>
    /// Any other broken member counts by itself, and so does the accessor of a property.
    /// </summary>
    [Theory]
    [InlineData("func F( {\n}")]
    [InlineData("func F(\nn: Int\n{\n}")]
    [InlineData("func F(\nm: Int = (1),\nn: Int\n{\n}")]
    [InlineData("func F(\nm: Int = if true {\n1\n} else {\n2\n},\nn: Int\n{\n}")]
    [InlineData("func F(): Int = 1 +* 2")]
    [InlineData("[A] public F( {\n}")]
    [InlineData("func F(x: class Int) {\n}")]
    [InlineData("func F(\nx: class Int,\ny: Int\n) {\n}")]
    [InlineData("public Int F() {\n}")]
    [InlineData("class D( {\n}")]
    [InlineData("subscript( {\n}")]
    [InlineData("var A: Int\nget( {\nreturn 1\n}")]
    [InlineData("var A: Int get( {\nreturn 1\n}")]
    [InlineData("var A: Int = 1 get( {\nreturn 1\n}")]
    [InlineData("var A: Int\nget( {\n}\nfun G() {\n}")]
    [InlineData("var A: Int\nget {\nreturn 1\n}")]
    [InlineData("var A: Int\nget() = 1 +* 2")]
    [InlineData("var A: Int\nget() =")]
    [InlineData("var A: Int\nget() {\nreturn 1\n}\nprivate set(v {\n}")]
    [InlineData("var A: Int\nget() {\nlet = 1\nreturn 1\n}")]
    public void BrokenMemberThatCreatesNothing_LeavesTheCodeThatCreatesAnObjectChecked(string member)
    {
        var errors = Reported($"class C {{\nlet P: Int\n{member}\n}}{Main}").ToList();

        Assert.Equal(2, errors.Count);
        Assert.Equal("SILK2138 2:5", errors[0]);
        Assert.StartsWith("SILK1", errors[1], StringComparison.Ordinal);
    }

    /// <summary>
    /// The type around the one with the broken property creates its own objects, and each property at the top level has its own initializer.
    /// </summary>
    [Theory]
    [InlineData("class C {\nlet P: Int\nclass D {\nlet Q: Int\nlet A: Int = 1 +* 2\n}\n}", "SILK2138 2:5")]
    [InlineData("let P: Int\nlet A: Int = 1 +* 2", "SILK2175 1:5")]
    [InlineData("interface I {\nlet P: Int\nlet A: = 1\nfunc F(): Int {\n}\n}", "SILK2010 4:6")]
    public void BrokenProperty_CountsForNoOtherCode(string code, string other)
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

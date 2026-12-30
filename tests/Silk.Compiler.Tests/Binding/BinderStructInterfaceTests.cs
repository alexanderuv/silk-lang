using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Structs that implement interfaces: what implements a member, which defaults can be called on the struct,
/// and what <c>super</c> reaches.
/// </summary>
public sealed class BinderStructInterfaceTests
{
    private const string Main = "\nfunc Main() { }";

    // ---- Implementations ----

    [Theory]
    [InlineData("struct S : I { override func F(n: Int) { }; override let P: Int = 1 }")]
    [InlineData("struct S(override let P: Int) : I { override mutating func F(n: Int) { } }")]
    [InlineData("struct S(override var P: Int) : I, J { override func F(k: Int) { } }")]
    [InlineData("struct S(var N: Int) : J { override var P: Int get() = N mutating set(v) { N = v }\noverride func F(n: Int) { } }")]
    [InlineData("struct S(override let P: Int) : I { override func F(n: Int) { }; func F(s: String) { } }")]
    [InlineData("struct S(let F: Int)")]
    public void StructThatHasEveryMember_IsNoError(string declaration)
        => AssertNoDiagnostics($"interface I {{ func F(n: Int = 1); let P: Int }}\ninterface J {{ func F(n: Int); var P: Int }}\n{declaration}{Main}");

    [Theory]
    [InlineData("struct S : I", "SILK2198 2:8: 'S' does not implement 'I.F(Int)' and 'I.P: Int'")]
    [InlineData("struct S(override let P: Int) : I", "SILK2198 2:8: 'S' does not implement 'I.F(Int)'")]
    [InlineData("struct S(override let P: Int) : I { func F(n: Int) { } }", "SILK2122 2:42: 'F' must be marked 'override' because it overrides 'I.F'\n1:20: 'I.F' is declared here")]
    [InlineData("struct S(let P: Int) : I { override func F(n: Int) { } }", "SILK2122 2:14: 'P' must be marked 'override' because it overrides 'I.P'\n1:35: 'I.P' is declared here")]
    [InlineData("interface D { func G(): Int = 1 }; struct S : D { func G(): String = \"\" }", "SILK2122 2:56: 'G' would hide 'D.G'; give it another name\n2:20: 'D.G' is declared here")]
    [InlineData("struct S(override let P: Int) : I { override func F(n: Int = 1) { } }", "SILK2199 2:62: Parameter 'n' cannot have a default value in an override; the overridden member declares the defaults\n1:20: 'I.F' is declared here")]
    [InlineData("struct S(override let P: Int) : I { override func F(n: Int): Int = 1 }", "SILK2126 2:62: 'F' returns 'Int', but 'I.F' returns 'Unit'; an override returns the same type or a reference type that is a subtype of it\n1:20: 'I.F' is declared here")]
    [InlineData("struct S(override let P: String) : I { override func F(n: Int) { } }", "SILK2126 2:26: 'P' returns 'String', but 'I.P' returns 'Int'; an override returns the same type or a reference type that is a subtype of it\n1:35: 'I.P' is declared here")]
    [InlineData("struct S(override let P: Int) : I { override func F(n: Int) { }; override func G() { } }", "SILK2124 2:80: 'G' overrides nothing; no base type of 'S' has a member named 'G'")]
    [InlineData("struct S(override let P: Int) : I { override func F(n: Int) { }; override func F(s: String) { } }", "SILK2125 2:80: 'F(String)' overrides nothing; 'I' declares 'F(Int)'\n1:20: 'I.F' is declared here")]
    [InlineData("struct S(override let P: Int, override let Q: Int) : I { override func F(n: Int) { } }", "SILK2124 2:44: 'Q' overrides nothing; no base type of 'S' has a member named 'Q'")]
    [InlineData("struct S { override var P: Int = 1 }", "SILK2124 2:25: 'P' overrides nothing; no base type of 'S' has a member named 'P'")]
    [InlineData("struct S(override let P: Int, let F: Int) : I", "SILK2129 2:35: 'F' would hide the inherited method 'I.F'\n1:20: 'I.F' is declared here\n2:35: To have both, implement 'I.F' explicitly, as 'override func I.F(n: Int)'")]
    [InlineData("struct S(override let P: Int) : I { override private func F(n: Int) { } }", "SILK2163 2:46: 'F' must be 'public' like 'I.F'\n1:20: 'I.F' is declared here")]
    public void ImplementationThatDoesNotFit_IsReportedOnce(string declaration, string error)
        => AssertErrors($"interface I {{ func F(n: Int); let P: Int }}\n{declaration}{Main}", error);

    /// <summary>
    /// The setter of an interface property is part of what the struct implements.
    /// </summary>
    [Theory]
    [InlineData("struct S(override let P: Int) : J", "SILK2211 2:23: Property 'P' must be declared with 'var' because 'J.P' has a setter\n1:19: 'J.P' is declared here")]
    [InlineData("struct S : J { override var P: Int = 1\nprivate set }", "SILK2213 3:1: The setter of 'P' must be 'public' like that of 'J.P'; remove 'private'\n1:19: 'J.P' is declared here")]
    public void PropertyWithoutTheSetterOfTheInterface_IsAnError(string declaration, string error)
        => AssertErrors($"interface J {{ var P: Int }}\n{declaration}{Main}", error);

    /// <summary>
    /// What a class cannot inherit together, a struct cannot either.
    /// </summary>
    [Fact]
    public void TwoDefaultsForAMember_NeedAnOverride()
    {
        const string Interfaces = "interface A { func F() = 1 }\ninterface B { func F() = 2 }\n";
        const string Notes = "\n1:20: 'A.F' is declared here\n2:20: 'B.F' is declared here";
        AssertErrors($"{Interfaces}struct S : A, B{Main}", $"SILK2267 3:15: 'S' inherits 'F' from both 'A' and 'B'; override it to choose one{Notes}");
        AssertErrors($"{Interfaces}struct S : A, B {{ override func F() = super.F() }}{Main}", $"SILK2269 3:45: 'super.F' could mean 'A.F' or 'B.F'; name one with 'super<A>' or 'super<B>'{Notes}");
        AssertNoDiagnostics($"{Interfaces}struct S : A, B {{ override func F() = super<A>.F() + super<B>.F() }}{Main}");
    }

    /// <summary>
    /// The generated methods of a struct are among its members. One whose type does not fit leaves no other for the
    /// interface.
    /// </summary>
    [Theory]
    [InlineData("func Copy(X: Int): S")]
    [InlineData("func Copy(X: Int = 0): S", "SILK2268 2:24: 'Copy' takes default values from both 'S.Copy' and 'I.Copy'; only one of them may declare defaults\n1:20: 'I.Copy' is declared here")]
    [InlineData("func Equals(other: S): Bool")]
    [InlineData("func Copy(X: Int): Int", "SILK2226 2:24: 'S' cannot implement 'I.Copy' because its generated method 'Copy' returns 'S'\n1:20: 'I.Copy' is declared here")]
    [InlineData("func Copy(X: Int): Int = 1", "SILK2226 2:24: 'S' cannot implement 'I.Copy' because its generated method 'Copy' returns 'S'\n1:20: 'I.Copy' is declared here")]
    [InlineData("func Copy(X: String): Int", "SILK2198 2:8: 'S' does not implement 'I.Copy(String): Int'")]
    public void GeneratedMethod_ImplementsWhatItFits(string member, params string[] errors)
        => AssertErrors($"interface I {{ {member} }}\nstruct S(let X: Int) : I{Main}", errors);

    /// <summary>
    /// An <c>Equals</c> with other parameters than the generated ones follows the rules of any method. An
    /// error about it or another overload is the only one.
    /// </summary>
    [Theory]
    [InlineData("override func Equals(x: Int): Bool = x == N")]
    [InlineData("override mutating func Equals(x: Int): Bool { N = x; return true }")]
    [InlineData("func Equals(x: Int): Bool = true", "SILK2122 3:6: 'Equals' must be marked 'override' because it overrides 'I.Equals'\n1:20: 'I.Equals' is declared here")]
    [InlineData("override func Equals(x: Int): Int = 1", "SILK2126 3:31: 'Equals' returns 'Int', but 'I.Equals' returns 'Bool'; an override returns the same type or a reference type that is a subtype of it\n1:20: 'I.Equals' is declared here")]
    [InlineData("internal override func Equals(x: Int): Bool = true", "SILK2163 3:1: 'Equals' must be 'public' like 'I.Equals'\n1:20: 'I.Equals' is declared here")]
    [InlineData("override func Equals(x: Int = 1): Bool = true", "SILK2199 3:31: Parameter 'x' cannot have a default value in an override; the overridden member declares the defaults\n1:20: 'I.Equals' is declared here")]
    [InlineData("override func Equals(x: Any?): Bool = true\noverride func Equals(x: Int): Bool = true", "SILK2358 3:15: 'S' overrides 'Equals' but not 'GetHashCode'; equal values must have equal hash codes")]
    [InlineData("override func Equals(x: Any): Bool = true\noverride func Equals(x: Int): Bool = true", "SILK2376 3:25: Parameter 'x' must accept null like that of 'Any.Equals'")]
    public void OverloadOfEquals_IsCheckedLikeAnyMethod(string methods, params string[] errors)
        => AssertErrors(
            $"interface I {{ func Equals(x: Int): Bool }}\nstruct S(var N: Int) : I {{\n{methods} }}\nfunc Main() {{ var s = S(1)\nlet b: Bool = s.Equals(1) && s.Equals(s) && s == s }}",
            errors);

    /// <summary>
    /// A generated method uses the default values of the interface member that it implements, which can be only one that has
    /// some.
    /// </summary>
    [Fact]
    public void GeneratedMethod_HasTheDefaultValuesOfOneInterface()
    {
        const string First = "interface I { func Equals(other: E = E(1)): Bool }\n";
        AssertNoDiagnostics($"{First}struct E(let X: Int) : I {{ func T() = Equals() }}\nfunc Main() {{ E(1).Equals() }}");
        AssertErrors(
            $"{First}interface J {{ func Equals(other: E = E(2)): Bool }}\nstruct E(let X: Int) : I, J{Main}",
            "SILK2268 3:27: 'Equals' takes default values from both 'I.Equals' and 'J.Equals'; only one of them may declare defaults\n1:20: 'I.Equals' is declared here\n2:20: 'J.Equals' is declared here");
    }

    [Fact]
    public void DefaultValuesOfTwoInterfaces_AreReportedAtTheOverride()
        => AssertErrors(
            $"interface A {{ func F(k: Int = 1): Int }}\ninterface B {{ func F(k: Int = 2): Int }}\nstruct S : A, B {{ override func F(k: Int): Int = 1 }}{Main}",
            "SILK2268 3:33: 'F' takes default values from both 'A.F' and 'B.F'; only one of them may declare defaults\n1:20: 'A.F' is declared here\n2:20: 'B.F' is declared here");

    /// <summary>
    /// What the generated <c>Copy</c> takes is not known when the constructor has an error.
    /// </summary>
    [Theory]
    [InlineData("let X: Unknown", "SILK2014 2:17: The type 'Unknown' could not be found")]
    [InlineData("let X: Int, let X: Int", "SILK2003 2:26: A symbol named 'X' is already defined in this scope")]
    public void GeneratedCopyOfAConstructorWithAnError_IsNotReportedAsMissing(string parameters, string error)
        => AssertErrors($"interface I {{ func Copy(X: Int): S }}\nstruct S({parameters}) : I{Main}", error);

    [Fact]
    public void Struct_ConvertsOnlyToItsInterfaces()
        => AssertErrors(
            $$"""
            interface A
            interface B : A
            interface Other
            struct S : B
            func Use(s: S, b: B) {
                let a: A = s
                let wrong: Other = s
                let back: S = b
                let cast = b as S
                a == s
            }{{Main}}
            """,
            "SILK2009 7:24: Cannot convert type 'S' to 'Other'",
            "SILK2009 8:19: Cannot convert type 'B' to 'S'");

    // ---- Changes ----

    private const string Steps =
        """
        interface Steps { func Step(); func Twice() { Step(); Step() }; var Size: Int get() = 1 }
        struct Counter(var N: Int) : Steps { override mutating func Step() { N += 1 } }

        """;

    [Theory]
    [InlineData("let c = Counter(0); c.Step()", "SILK2105 4:23: Cannot call 'mutating' method 'Counter.Step' because 'c' is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("var c = Counter(0); c.Step()")]
    [InlineData("let s: Steps = Counter(0); s.Step(); s.Twice()")]
    [InlineData("let s: Steps = Counter(0); (s as Counter).N = 1", "SILK2087 4:43: Cannot change 'N' because it belongs to a temporary copy")]
    [InlineData("let s: Steps = Counter(0); (s as Counter).Step()", "SILK2105 4:43: Cannot call 'mutating' method 'Counter.Step' because it belongs to a temporary copy")]
    [InlineData("var c = Counter(0); (c as Steps).Twice(); (c as Steps).Step(); (c as Steps).Size")]
    public void Change_NeedsAStructThatMayChange_OrAnObject(string statements, params string[] errors)
        => AssertErrors($"{Steps}func Main() {{\n{statements} }}", errors);

    private static string Lost(string position, string member, string type = "Steps", string mutating = "Step", string note = "3:24", bool hasAdvice = true, string? typeInCode = null, string value = "it")
        => $"SILK2285 {position}: Calling the default '{type}.{member}' would change a copy of 'S', because its '{mutating}' is 'mutating'{(hasAdvice ? $"; convert {value} to '{typeInCode ?? type}' first and use that value" : "")}\n{note}: 'S.{mutating}' is declared here";

    /// <summary>
    /// A cast to an interface without <c>?</c> would throw for a receiver that is null.
    /// </summary>
    [Fact]
    public void AdviceForASafeCall_KeepsNull()
        => AssertErrors(
            """
            interface Steps { func Step(); func Twice() { Step(); Step() }; var Size: Int get() = 1 }
            struct S(var N: Int) : Steps {
            override mutating func Step() { N += 1 } }
            func F(s: S?, t: S?) {
            s?.Twice()
            s?.Size
            (t as Steps?)?.Twice()
            t!!.Twice() }
            func Main() { }
            """,
            Lost("5:4", "Twice", typeInCode: "Steps?"),
            Lost("6:4", "Size", typeInCode: "Steps?"),
            Lost("8:5", "Twice"));

    /// <summary>
    /// A default runs on a copy of the struct, and the <c>mutating</c> member that it may call changes only that.
    /// Whether the default does call it does not matter.
    /// </summary>
    [Fact]
    public void DefaultThatMayChangeACopy_IsAnError_HoweverItIsUsed()
        => AssertErrors(
            """
            interface Steps { func Step(); func Twice(n: Int = 1) { Step(); Step() }; var Size: Int get() = 1 set(v) { Step() } }
            struct S(var N: Int) : Steps {
            override mutating func Step() { N += 1 }
            mutating func Use(other: S) {
            Twice()
            self.Twice(2)
            super.Twice()
            super<Steps>.Twice()
            other.Twice()
            Size + other.Size
            Size = 1
            super.Size += 1
            Twice }
            }
            func Main() { var s = S(1); s.Twice(); s.Size = 2; (s as Steps).Twice() }
            """,
            Lost("5:1", "Twice", value: "'self'"),
            Lost("6:6", "Twice"),
            Lost("7:7", "Twice", value: "'self'"),
            Lost("8:14", "Twice", value: "'self'"),
            Lost("9:7", "Twice"),
            Lost("10:1", "Size", value: "'self'"),
            Lost("10:14", "Size"),
            Lost("11:1", "Size", value: "'self'"),
            Lost("12:7", "Size", value: "'self'"),
            "SILK2084 13:1: 'Steps.Twice' is a method and must be called",
            Lost("15:31", "Twice"),
            Lost("15:42", "Size"));

    /// <summary>
    /// Through the interface, a call would run what replaces the default that <c>super</c> means: an override of the struct or of
    /// another interface, or a generated method.
    /// </summary>
    [Theory]
    [InlineData("interface A { func Step() { } }", "struct S(var N: Int) : A { override mutating func Step() { super.Step() } }", "Step", "A", "2:51", "2:66")]
    [InlineData("interface A { func Step() { } }", "struct S(var N: Int) : A { override mutating func Step() { super<A>.Step() } }", "Step", "A", "2:51", "2:69")]
    [InlineData("interface A { var P: Int get() = 1 set(v) { } }", "struct S(var N: Int) : A { override var P: Int get() = super.P mutating set(v) { N = v } }", "P", "A", "2:41", "2:62")]
    public void DefaultThatIsReplaced_IsReportedOnSuperWithoutAdvice(string first, string second, string member, string type, string note, string position)
        => AssertErrors($"{first}\n{second}{Main}", Lost(position, member, type, member, note, hasAdvice: false));

    /// <inheritdoc cref="DefaultThatIsReplaced_IsReportedOnSuperWithoutAdvice"/>
    [Fact]
    public void DefaultThatAnotherInterfaceReplaces_IsReportedOnSuperWithoutAdvice()
        => AssertErrors(
            $$"""
            interface A { func Step(); func F() { Step() } }
            interface B : A { override func F() { } }
            struct S(var N: Int) : A, B { override mutating func Step() { N += 1 }
            func G() { super<A>.F() }
            func H() { super<B>.F() } }{{Main}}
            """,
            Lost("4:21", "F", "A", note: "3:54", hasAdvice: false),
            Lost("5:21", "F", "B", note: "3:54", value: "'self'"));

    /// <inheritdoc cref="DefaultThatIsReplaced_IsReportedOnSuperWithoutAdvice"/>
    [Fact]
    public void DefaultThatAGeneratedMethodReplaces_IsReportedOnSuperWithoutAdvice()
        => AssertErrors(
            $$"""
            interface I { func Equals(other: S): Bool = true; func Step() }
            struct S(var X: Int) : I { override mutating func Step() { X += 1 }
            func G() = super.Equals(self) }{{Main}}
            """,
            Lost("3:18", "Equals", "I", note: "2:51", hasAdvice: false));

    /// <summary>
    /// The default that runs can be in an interface that the code cannot see.
    /// </summary>
    [Fact]
    public void HiddenDefaultThatMayChangeACopy_IsAnError()
        => AssertErrors(
            """
            class Outer {
                interface V { func F(n: Int = 1): Int = n + 1 }
                private interface H : V { override func F(n: Int): Int { Step(); return n }; func Step() }
                struct S(var P: Int) : H { override mutating func Step() { P += 1 } }
            }
            func Main() { var n = Outer.S(3); n.F() }
            """,
            Lost("6:37", "F", "V", note: "4:55", typeInCode: "Outer.V"));

    /// <summary>
    /// Only the members of the interface with the default, and of those that it extends, matter.
    /// </summary>
    [Theory]
    [InlineData("var", "struct S(override var P: Int) : Top", "s.D()", "Top.D", "P", "5:23")]
    [InlineData("let", "struct S(override let P: Int) : Top", "s.D()")]
    [InlineData("let", "struct S(override var P: Int) : Top", "s.D()")]
    [InlineData("var", "struct S(var N: Int) : Top { override var P: Int get() = N mutating set(v) { N = v } }", "s.D()", "Top.D", "P", "5:43")]
    [InlineData("var", "struct S(var N: Int) : Top { override var P: Int get() = N set(v) { } }", "s.D()")]
    [InlineData("let", "struct S(var N: Int) : Top { override var P: Int get() = N\nmutating func Own() { N = 1 } }", "s.D()")]
    [InlineData("var", "struct S(override var P: Int) : Low", "s.D()", "Top.D", "P", "5:23")]
    [InlineData("var", "struct S(override var P: Int) : Low", "s.E()", "Low.E", "P", "5:23")]
    [InlineData("let", "struct S(override let P: Int, var N: Int) : Low { override mutating func Extra() { N = 1 } }", "s.D()")]
    [InlineData("let", "struct S(override let P: Int, var N: Int) : Low { override mutating func Extra() { N = 1 } }", "s.E()", "Low.E", "Extra", "5:74")]
    [InlineData("let", "struct S(override let P: Int, var N: Int) : Again { override mutating func Extra() { N = 1 } }", "s.D()", "Again.D", "Extra", "5:76")]
    [InlineData("let", "struct S(override let P: Int, var N: Int) : Low, Other { override mutating func Extra() { N = 1 } }", "s.O()")]
    [InlineData("var", "struct S(override var P: Int) : Low { override func D() { } }", "s.D()")]
    public void MutatingMember_CountsOnlyWhereTheDefaultMayCallIt(string property, string declaration, string call, string? member = null, string? mutating = null, string? note = null)
    {
        var line = declaration.Contains('\n', StringComparison.Ordinal) ? 7 : 6;
        string[] errors = member?.Split('.') is [var type, var name] ? [Lost($"{line}:20", name, type, mutating!, note!)] : [];
        AssertErrors(
            $$"""
            interface Top { {{property}} P: Int; func D() { } }
            interface Low : Top { func Extra() { }; func E() { } }
            interface Again : Low { override func D() { } }
            interface Other { func O() { } }
            {{declaration}}
            func Use(s: S) { {{call}} }{{Main}}
            """,
            errors);
    }

    /// <summary>
    /// A default can reach the members of an interface that extends its own through an override there, if that is what runs for
    /// the struct.
    /// </summary>
    [Theory]
    [InlineData("interface B : A { func Step(); override func G() { } }", "struct S(var N: Int) : B { override mutating func Step() { } }", "Step", "3:51")]
    [InlineData("interface B : A { func Step(); override var P: Int get() = 2 }", "struct S(var N: Int) : B { override mutating func Step() { } }", "Step", "3:51")]
    [InlineData("interface B : A { var Q: Int; override func G() { } }", "struct S(override var Q: Int) : B", "Q", "3:23")]
    [InlineData("interface X { func Step() }; interface B : A, X { override func G() { } }", "struct S(var N: Int) : B { override mutating func Step() { } }", "Step", "3:51")]
    [InlineData("interface B : A { func H() { }; override func G() { H() } }; interface C : B { func Step(); override func H() { Step() } }", "struct S(var N: Int) : C { override mutating func Step() { } }", "Step", "3:51")]
    [InlineData("interface B : A { func Step(); override func G() { } }; interface C : B { override func G() { super.G() } }", "struct S(var N: Int) : C { override mutating func Step() { } }", "Step", "3:51")]
    [InlineData("interface B : A { func Step() }", "struct S(var N: Int) : B { override mutating func Step() { } }")]
    [InlineData("interface B : A { func Step(); func G(n: Int) { } }", "struct S(var N: Int) : B { override mutating func Step() { } }")]
    [InlineData("interface B : A { func Step(); override func G() { } }", "struct S(var N: Int) : B { override mutating func Step() { }; override func G() { } }")]
    [InlineData("interface B : A { func Step(); override func G() }", "struct S(var N: Int) : B { override mutating func Step() { }; override func G() { } }")]
    [InlineData("interface B : A { func Step(); override func G() { } }; interface C : A { override func G() { } }", "struct S(var N: Int) : C { mutating func Step() { } }")]
    [InlineData("interface B : A { let Q: Int; override func G() { } }", "struct S(override var Q: Int) : B")]
    public void DefaultThatReachesAChangeThroughAnOverride_IsAnError(string interfaces, string declaration, string? mutating = null, string? note = null)
        => AssertErrors(
            $"interface A {{ func G() {{ }}; var P: Int get() = 1; func F() {{ }} }}\n{interfaces}\n{declaration}\nfunc Use(s: S) {{ s.F(); (s as A).F() }}{Main}",
            mutating is null ? [] : [Lost("4:20", "F", "A", mutating, note!)]);

    // ---- Default values ----

    private static string LostByDefaultValue(string position, string parameter, string mutating, string note)
        => $"SILK2290 {position}: The default value of '{parameter}' may change a copy of 'S', because 'S.{mutating}' is 'mutating'; pass an argument for it\n{note}: 'S.{mutating}' is declared here";

    /// <summary>
    /// The default values of an interface method are computed on a copy of the struct, so one that calls a <c>mutating</c>
    /// member, or may do so, cannot be used on it.
    /// </summary>
    [Theory]
    [InlineData("Next()", "Next")]
    [InlineData("self.Next() + 1", "Next")]
    [InlineData("if (Size > 0) { let x = Next(); x } else { 1 }", "Next")]
    [InlineData("Twice()", "Next")]
    [InlineData("Computed", "Next")]
    [InlineData("Hidden()", "Next")]
    [InlineData("With()", "Next")]
    [InlineData("With(k: Size)")]
    [InlineData("Use(I2())")]
    [InlineData("1")]
    [InlineData("Size")]
    [InlineData("Own()")]
    [InlineData("Other")]
    [InlineData("With(Next())", "Next")]
    [InlineData("With(k: 1) + Id(Next())", "Next")]
    [InlineData("(self).Size")]
    [InlineData("\"${ToString()} ${self.GetHashCode()}\".Length")]
    [InlineData("GetHashCode()")]
    public void DefaultValueThatMayChangeACopy_IsAnErrorWhereItIsUsed(string value, string? mutating = null)
        => AssertErrors(
            $$"""
            interface I { func Next(): Int; let Size: Int; var Other: Int; func Own(): Int; func With(k: Int = Next()): Int; func Twice() = Next() + Next()
            var Computed: Int get() = Next()
            private func Hidden() = Next()
            func F(m: Int, n: Int = {{value}}) }
            class I2 : I { override func Next() = 1; override let Size: Int = 1; override var Other: Int = 1; override func Own() = 1; override func With(k: Int) = 1; override func F(m: Int, n: Int) { } }
            struct S(override let Size: Int) : I {
            override mutating func Next(): Int { Other += 1; return Other }; override var Other: Int = 1
            override func Own() = 1; override func With(k: Int) = 1; override func F(m: Int, n: Int) { } }
            func Use(i: I): Int = i.Next(); func Id(n: Int) = n
            func Main() { var s = S(1); s.F(1, 2); s.F(n: 1, m: 2); (s as I).F(1); I2().F(1)
            s.F(1) }
            """,
            mutating is null ? [] : [LostByDefaultValue("11:3", "n", mutating, "7:24")]);

    /// <summary>
    /// What the default value calls is what the struct has for it: a default in another interface, or a method that has only
    /// the name of a <c>private</c> one.
    /// </summary>
    [Theory]
    [InlineData("interface A { func G(): Int; func F(n: Int = G()): Int }; interface B : A { func Step(); override func G() = 1 }", "")]
    [InlineData("interface A { func G(): Int; func F(n: Int = G()): Int }; interface B : A { func Step(); override func G() = 1 }", "override func G() = 2", false)]
    [InlineData("interface A { private func G() = 1; func F(n: Int = G()): Int; func Step() }; interface B : A", "func G() = 2")]
    [InlineData("interface A { func F(n: Int = F()): Int }; interface B : A { func Step() }", "", false)]
    public void DefaultValue_IsCheckedAgainstWhatRunsForTheStruct(string interfaces, string member, bool isError = true)
        => AssertErrors(
            $$"""
            {{interfaces}}
            struct S(var N: Int) : B {
            override mutating func Step() { N += 1 }
            override func F(n: Int) = n
            {{member}} }
            func Main() { S(1).F() }
            """,
            isError ? [LostByDefaultValue("6:20", "n", "Step", "3:24")] : []);

    /// <summary>It isn't known what the default value runs until the struct chooses one of the two defaults.</summary>
    [Fact]
    public void DefaultValueThatCallsOneOfTwoDefaults_IsNotReported()
        => AssertErrors(
            $$"""
            interface A { func G(): Int; func F(n: Int = G()): Int }
            interface B : A { func Step(); override func G() = 1 }
            interface C : A { override func G() = 2 }
            struct S(var N: Int) : B, C {
            override mutating func Step() { N += 1 }
            override func F(n: Int) = n }
            func Main() { S(1).F() }
            """,
            "SILK2267 4:27: 'S' inherits 'G' from both 'B' and 'C'; override it to choose one\n2:46: 'B.G' is declared here\n3:33: 'C.G' is declared here");

    /// <summary>
    /// What happens to <c>self</c> where it is not the receiver of a member is not followed, so any <c>mutating</c>
    /// implementation of the struct counts, whichever interface it is for and whether the default value reaches it or not.
    /// </summary>
    [Theory]
    [InlineData("(self as J).Step()")]
    [InlineData("(self as J).Size")]
    [InlineData("(self as S).Size")]
    [InlineData("Use(self)")]
    [InlineData("\"${self}\".Length")]
    [InlineData("(\"a\" + self).Length")]
    [InlineData("if (self is J) { 1 } else { 2 }")]
    [InlineData("if (self == self) { 1 } else { 2 }")]
    [InlineData("if (Equals(self)) { 1 } else { 2 }")]
    [InlineData("when (self) { is J -> 1; else -> 2 }")]
    [InlineData("((if (Size > 0) { self } else { self }) as J).Step()")]
    [InlineData("((when (Size) { 5 -> self; else -> self }) as J).Step()")]
    [InlineData("if (true) { let x = self; x.Size } else { 1 }")]
    [InlineData("if (true) { var x: Any = 1; x = self; (x as J).Step() } else { 1 }")]
    [InlineData("if (true) { (self as J).Q += 1; 1 } else { 1 }")]
    [InlineData("if (true) { Print(self); 1 } else { 1 }")]
    [InlineData("With(k: Use(self))")]
    [InlineData("With()")]
    public void SelfAsAValueInADefaultValue_IsAnErrorIfTheStructHasAMutatingImplementation(string value)
    {
        AssertErrors(Program("override mutating func Step(): Int { Q += 1; return Q }"), LostByDefaultValue("7:20", "n", "Step", "4:24"));
        AssertNoDiagnostics(Program("override func Step(): Int = 1; mutating func Own() { Q = 1 }", "let"));

        string Program(string step, string property = "var")
            => $$"""
            interface I { func F(n: Int = {{(property == "let" ? value.Replace("(self as J).Q += 1; ", "", StringComparison.Ordinal) : value)}}); let Size: Int; func With(k: Int = Use(self)): Int }
            interface J { func Step(): Int; {{property}} Q: Int; let Size: Int }
            struct S(override let Size: Int) : I, J { override func F(n: Int) { }; override func With(k: Int) = 1
            {{step}}
            override var Q: Int = 1 }
            func Use(value: Any) = 1
            func Main() { S(1).F() }
            """;
    }

    /// <summary>
    /// A property that implements a <c>let</c> of the interface is not one that its default can assign, whatever other
    /// interface has a <c>var</c> for it, and the message names the first of several members.
    /// </summary>
    [Theory]
    [InlineData("override var P: Int = 1")]
    [InlineData("override var P: Int = 1; override mutating func Step() { }", "Step", "4:49")]
    [InlineData("override var P: Int = 1; override var Q: Int = 1; override mutating func Step() { }", "Q", "4:39")]
    [InlineData("override mutating func Step() { }; override var P: Int = 1; override var Q: Int = 1", "Step", "4:24")]
    public void MutatingMember_IsTheFirstThatTheDefaultMayCall(string members, string? mutating = null, string? note = null)
        => AssertErrors(
            $$"""
            interface L { let P: Int; {{(members.Contains(" Q", StringComparison.Ordinal) ? "var Q: Int; " : "")}}{{(members.Contains("Step", StringComparison.Ordinal) ? "func Step(); " : "")}}func D() { } }
            interface V { var P: Int }
            struct S(let X: Int) : L, V {
            {{members}} }
            func Main() { S(1).D() }
            """,
            mutating is null ? [] : [Lost("5:20", "D", "L", mutating, note!)]);

    /// <summary>
    /// A generated method uses the default values of the interface, and so does a default that <c>super</c> reaches.
    /// </summary>
    [Fact]
    public void DefaultValueThatMayChangeACopy_IsReportedForAGeneratedMethodAndSuper()
        => AssertErrors(
            """
            interface I { func Equals(other: S = Make()): Bool; func Make(): S }
            interface A { func F(n: Int = if (self is I) { (self as I).Make().N } else { 1 }) { } }
            struct S(var N: Int) : I, A {
            override mutating func Make(): S { N += 1; return self }
            func T() { super.F(); super.F(1) } }
            func Main() { S(1).Equals(); S(1).Equals(S(1)) }
            """,
            LostByDefaultValue("5:18", "n", "Make", "4:24"),
            LostByDefaultValue("6:20", "other", "Make", "4:24"));

    /// <summary>
    /// The error is at each call that leaves the argument out, wherever that is, and names the parameter as the struct does.
    /// </summary>
    [Fact]
    public void DefaultValueThatMayChangeACopy_IsReportedAtEveryUse()
        => AssertErrors(
            $$"""
            interface I { func Next(): Int; func F(m: Int = 1, n: Int = Next(), o: Int = Next()): Int }
            struct S(var N: Int) : I {
            override func F(a: Int, b: Int, c: Int): Int = 1
            func G() = Get(
            ).F(b: 1)
            override mutating func Next(): Int { N += F()
            return self.F(1) + F(1, 2, 3) }
            }
            func Get() = S(1)
            class C(var P: S) {
            let Q: Int = P.F()
            init { P.F() }
            func H(n: Int = P.F()) { } }
            let Top: Int = Get().F()
            open class D(n: Int = Get().F()) {
            init(s: String, n: Int = Get().F()) : self(Get().F()) {
            Get().F() } }
            class E : D { init() : super(Get().F()) { } }{{Main}}
            """,
            LostByDefaultValue("5:3", "c", "Next", "6:24"),
            LostByDefaultValue("6:43", "b", "Next", "6:24"),
            LostByDefaultValue("7:13", "b", "Next", "6:24"),
            LostByDefaultValue("11:16", "b", "Next", "6:24"),
            LostByDefaultValue("12:10", "b", "Next", "6:24"),
            LostByDefaultValue("13:19", "b", "Next", "6:24"),
            LostByDefaultValue("14:22", "b", "Next", "6:24"),
            LostByDefaultValue("15:29", "b", "Next", "6:24"),
            LostByDefaultValue("16:32", "b", "Next", "6:24"),
            LostByDefaultValue("16:50", "b", "Next", "6:24"),
            LostByDefaultValue("17:7", "b", "Next", "6:24"),
            LostByDefaultValue("18:36", "b", "Next", "6:24"));

    // ---- Super ----

    [Theory]
    [InlineData("struct S : I { override func F() { }; func G() { super.F() } }", "SILK2234 2:56: Cannot call 'I.F' with 'super' because it is abstract")]
    [InlineData("struct S : I { override func F() { }; func G() { super<J>.D() } }", "SILK2233 2:56: 'S' does not list 'J' as a base type, so 'super<J>' is not available")]
    [InlineData("struct S : I { override func F() { }; func G() { super<S>.D() } }", "SILK2233 2:56: 'S' does not list 'S' as a base type, so 'super<S>' is not available")]
    [InlineData("struct S : I { override func F() { }; func G() = super.ToString() }", "SILK2286 2:56: In a struct, 'super' reaches only the defaults of interfaces, and 'ToString' is a member of 'Any'")]
    [InlineData("struct S : I { override func F() { }; func G() = super<I>.GetHashCode() }", "SILK2286 2:59: In a struct, 'super' reaches only the defaults of interfaces, and 'GetHashCode' is a member of 'Any'")]
    [InlineData("struct S : I { override func F() { }; func G() { super.Copy() } }", "SILK2065 2:56: The type 'Any' has no member named 'Copy'")]
    [InlineData("struct S { func G() { super.F() } }", "SILK2065 2:29: The type 'Any' has no member named 'F'")]
    [InlineData("struct S : I { override func F() { }; func G() { super } }", "SILK2230 2:50: 'super' must be followed by '.' and a member")]
    [InlineData("interface K : I { func G() { super.F() } }", "SILK2234 2:36: Cannot call 'I.F' with 'super' because it is abstract")]
    [InlineData("interface K : I { func G() { super<J>.D() } }", "SILK2233 2:36: 'K' does not list 'J' as a base type, so 'super<J>' is not available")]
    [InlineData("interface K : I { func G() = super.ToString() }", "SILK2286 2:36: In an interface, 'super' reaches only the defaults of interfaces, and 'ToString' is a member of 'Any'")]
    [InlineData("interface K : I { func G() = super.GetType() }", "SILK2286 2:36: In an interface, 'super' reaches only the defaults of interfaces, and 'GetType' is a member of 'Any'")]
    [InlineData("interface K : I { func G() { super.G() } }", "SILK2065 2:36: The type 'Any' has no member named 'G'")]
    [InlineData("interface K : I { override func D() { super.D(); super<I>.D() } }")]
    [InlineData("interface K : I { func G() { D(); super.D() } }")]
    public void Super_ReachesOnlyDefaults(string declaration, params string[] errors)
        => AssertErrors($"interface I {{ func F(); func D() {{ }} }}; interface J {{ func D() {{ }} }}\n{declaration}{Main}", errors);

    /// <summary>
    /// A default can read every property, so construction uses it only when they are all assigned.
    /// </summary>
    [Fact]
    public void DefaultInConstruction_NeedsEveryProperty()
        => AssertErrors(
            $$"""
            interface Named { let Name: String; func Show() = Name; var Size: Int get() = 1 }
            struct S : Named {
                override let Name: String
                let Other: Int
                init(n: String) {
                    Show()
                    Name = n
                    Size + 1
                    super.Show()
                    Other = 1
                    Show(); super.Size
                }
            }{{Main}}
            """,
            "SILK2144 6:9: 'Show' cannot be used until property 'Name' is assigned",
            "SILK2144 8:9: 'Size' cannot be used until property 'Other' is assigned",
            "SILK2144 9:15: 'Show' cannot be used until property 'Other' is assigned");
}

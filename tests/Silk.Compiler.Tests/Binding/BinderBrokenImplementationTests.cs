using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Members that have been reported, or that the parser abandoned, and that may be meant to implement or override a member of an
/// interface. That one is not reported as missing or as inherited from several interfaces then, nor are its uses as ambiguous.
/// </summary>
public sealed class BinderBrokenImplementationTests
{
    private const string Main = "\nfunc Main() { }";
    private const string TwoMethods = "interface A { func F(n: Int): String = \"1\" }\ninterface B { func F(n: Int): String = \"2\" }\n";
    private const string TwoDefaults = "interface A { func F(n: Int = 1) }\ninterface B { func F(n: Int = 2) }\n";
    private const string AmbiguousF = "'F' is ambiguous between 'A.F' and 'B.F'; convert the value to one of these interfaces first\n1:20: 'A.F' is declared here\n2:20: 'B.F' is declared here";
    private const string TwoProperties = "interface A { var P: Int get() = 1 }\ninterface B { var P: Int get() = 2 }\n";

    // ---- Beside members of several interfaces ----

    [Theory]
    [InlineData("class C : A, B { override func F(n: Unknown) = \"x\" }", "3:37")]
    [InlineData("struct C : A, B { override func F(n: Unknown) = \"x\" }", "3:38")]
    [InlineData("interface C : A, B { override func F(n: Unknown) = \"x\" }\nclass D : C\nstruct E : C", "3:41")]
    [InlineData("interface C : A, B { override func F(n: Unknown): String }\nabstract class D : C", "3:41")]
    [InlineData("class C : A, B { override func A.F(n: Unknown) = \"x\" }", "3:39")]
    [InlineData("struct C : A, B { override func A.F(n: Unknown) = \"x\" }", "3:40")]
    [InlineData("interface C : A, B { override func A.F(n: Unknown) = \"x\" }\nclass D : C\nstruct E : C", "3:43")]
    [InlineData("interface C : A { override func A.F(n: Unknown) = \"x\" }\nclass D : C, B", "3:40")]
    [InlineData("open class X { func F(n: Unknown) = \"x\" }\nclass C : X(), A, B", "3:26")]
    [InlineData("open class X { func F(n: Unknown) = \"x\" }\nopen class Y : X()\nclass C : Y(), A, B", "3:26")]
    [InlineData("open class X : A { override func F(n: Unknown) = \"x\" }\nclass C : X(), B", "3:39")]
    [InlineData("open class C : A, B { override func F(n: Unknown) = \"x\" }\nclass D : C()\nclass E : C(), A, B", "3:42")]
    public void MethodWithAnUnknownParameterType_IsReportedAlone(string types, string position)
    {
        var error = $"SILK2014 {position}: The type 'Unknown' could not be found";
        AssertErrors($"{TwoMethods}{types}{Main}", error);
        // No return type fits both.
        AssertErrors($"{TwoMethods.Replace("String = \"2\"", "Int = 2")}{types}{Main}", error);
        // Nor does one whose type is inferred.
        AssertErrors($"{TwoMethods.Replace(": String = \"1\"", " = \"1\"").Replace(": String = \"2\"", " = 2")}{types}{Main}", error);
    }

    [Theory]
    [InlineData("class C : A, B { override func F(n: ) = \"x\" }", "class C : A, B { override let P: = 1 }")]
    [InlineData("struct C : A, B { override func F(n: ) = \"x\" }", "struct C : A, B { override let P: = 1 }")]
    [InlineData("interface C : A, B { override func F(n: ) = \"x\" }\nclass D : C", "interface C : A, B { override var P: get() = 1 }\nclass D : C")]
    [InlineData("class C : A, B { override func A.F(n: ) = \"x\" }", "class C : A, B { override let A.P: = 1 }")]
    [InlineData("struct C : A, B { override func A.F(n: ) = \"x\" }", "struct C : A, B { override let A.P: = 1 }")]
    [InlineData("interface C : A, B { override func A.F(n: ) = \"x\" }\nstruct D : C", "interface C : A, B { override var A.P: get() = 1 }\nstruct D : C")]
    [InlineData("class C : A, B { override A.F(n: Int) = \"x\" }", "class C : A, B { override A.P: Int = 1 }")]
    [InlineData("open class X { func F(n: ) = \"x\" }\nclass C : X(), A, B", "open class X { let P: = 1 }\nclass C : X(), A, B")]
    [InlineData("open class X { func F(n: ) = \"x\" }\nopen class Y : X()\nclass C : Y(), A, B", "open class X { let P: = 1 }\nopen class Y : X()\nclass C : Y(), A, B")]
    public void MemberWithASyntaxError_IsReportedAlone(string method, string property)
    {
        AssertSyntaxErrors(1, $"{TwoMethods}{method}{Main}");
        AssertSyntaxErrors(1, $"{TwoMethods.Replace("String = \"2\"", "Int = 2")}{method}{Main}");
        AssertSyntaxErrors(1, $"{TwoProperties}{property}{Main}");
        AssertSyntaxErrors(1, $"{TwoProperties.Replace("Int get() = 2", "String get() = \"2\"")}{property}{Main}");
    }

    /// <summary>
    /// A type with an explicit default of each of two interfaces has to choose one too.
    /// </summary>
    [Theory]
    [InlineData("class C : L, R { override func F(n: Unknown) = 3 }", "4:37")]
    [InlineData("class C : L, R { override func I.F(n: Unknown) = 3 }", "4:39")]
    [InlineData("interface C : L, R { override func F(n: Unknown) = 3 }\nclass D : C", "4:41")]
    [InlineData("open class X { func F(n: Unknown) = 3 }\nclass C : X(), L, R", "4:26")]
    public void MemberMeantToSettleExplicitDefaults_IsReportedAlone(string types, string position)
        => AssertErrors(
            $"interface I {{ func F(n: Int): Int }}\ninterface L : I {{ override func I.F(n: Int) = 1 }}\ninterface R : I {{ override func I.F(n: Int) = 2 }}\n{types}{Main}",
            $"SILK2014 {position}: The type 'Unknown' could not be found");

    /// <summary>
    /// Nothing is ambiguous where the broken member may be the one that is meant.
    /// </summary>
    [Fact]
    public void UsesBesideABrokenMember_AreNotReported()
        => AssertErrors(
            $$"""
            {{TwoMethods}}class C : A, B { override func F(n: Unknown) = "x" }
            struct S : A, B { override func F(n: Unknown) = "x" }
            interface J : A, B { override func F(n: Unknown) = "x" }
            class D : J
            open class X { func F(n: Unknown) = "x" }
            class E : X(), A, B
            func Main() { Print(C().F(1)); Print(S().F(1)); Print((D() as J).F(1)); Print(D().F(1)); Print(E().F(1)) }
            """,
            "SILK2014 3:37: The type 'Unknown' could not be found",
            "SILK2014 4:38: The type 'Unknown' could not be found",
            "SILK2014 5:41: The type 'Unknown' could not be found",
            "SILK2014 7:26: The type 'Unknown' could not be found");

    /// <summary>
    /// The generated <c>Copy</c> of a struct has the parameters of the constructor.
    /// </summary>
    [Fact]
    public void GeneratedCopyWithAnUnknownParameterType_IsReportedAlone()
        => AssertErrors(
            $"interface A {{ func Copy(X: Int): Int = 1 }}\ninterface B {{ func Copy(X: Int): Int = 2 }}\nstruct S(let X: Unknown) : A, B{Main}",
            "SILK2014 3:17: The type 'Unknown' could not be found");

    /// <summary>
    /// The default values of several interfaces belong to the member that is meant to implement them, not to the inherited one.
    /// </summary>
    [Fact]
    public void DefaultValuesOfSeveralInterfaces_AreNotReportedBesideABrokenMember()
        => AssertErrors(
            $"interface A {{ func F(n: Int = 1) }}\ninterface B {{ func F(n: Int = 2) }}\nopen class X {{ func F(n: Int) {{ }} }}\nclass C : X(), A, B {{ func F(n: Unknown) {{ }} }}{Main}",
            "SILK2014 4:33: The type 'Unknown' could not be found");

    /// <summary>
    /// A member of another kind that hides both defaults has been reported, and the class must not be told to override them too.
    /// </summary>
    [Theory]
    [InlineData("class C : A, B { override let F: String = \"x\" }", "3:31")]
    [InlineData("class C : A, B { let F: String = \"x\" }", "3:22")]
    [InlineData("class C : A, B { class F }", "3:24")]
    [InlineData("struct C : A, B { let F: String = \"x\" }", "3:23")]
    [InlineData("interface C : A, B { override let F: String }\nclass D : C", "3:35")]
    public void MemberOfAnotherKind_IsReportedAlone(string types, string position)
        => AssertErrors(
            $"{TwoMethods}{types}{Main}",
            $"SILK2129 {position}: 'F' would hide the inherited method 'A.F'\n1:20: 'A.F' is declared here");

    /// <summary>
    /// A member that is only wrong beside a method of <c>Any</c> is not meant for one of an interface with other parameters.
    /// </summary>
    [Fact]
    public void MemberLikeOneOfAny_LeavesTheMissingMemberReported()
    {
        AssertErrors(
            $"interface I {{ func ToString(n: Int): String }}\nopen class X {{ func ToString() = \"x\" }}\nclass C : X(), I{Main}",
            "SILK2122 2:21: 'ToString' must be marked 'override' because it overrides 'Any.ToString'",
            "SILK2198 3:7: 'C' does not implement 'I.ToString(Int): String'");
        AssertErrors(
            $"interface I {{ func ToString(n: Int): String }}\ninterface J : I {{ func ToString() = \"x\" }}\nclass C : J{Main}",
            "SILK2129 2:24: 'ToString' would hide the inherited method 'Any.ToString'",
            "SILK2198 3:7: 'C' does not implement 'I.ToString(Int): String'");
    }

    [Theory]
    [InlineData("class C : A, B { override func F(n: String) = \"x\" }", "3:32")]
    [InlineData("struct C : A, B { override func F(n: String) = \"x\" }", "3:33")]
    [InlineData("interface C : A, B { override func F(n: String) = \"x\" }\nclass D : C", "3:36")]
    public void OverrideWithOtherParameters_IsReportedAlone(string types, string position)
        => AssertErrors(
            $"{TwoMethods}{types}{Main}",
            $"SILK2125 {position}: 'F(String)' overrides nothing; 'A' declares 'F(Int)'\n1:20: 'A.F' is declared here");

    /// <summary>
    /// A parameter of the constructor is a property only with <c>let</c> or <c>var</c>.
    /// </summary>
    [Theory]
    [InlineData("class C(override P: Int) : A, B", "3:9")]
    [InlineData("struct C(override P: Int) : A, B", "3:10")]
    [InlineData("open class X(override P: Int)\nclass C : X(1), A, B", "3:14")]
    [InlineData("interface I { let P: Int }; open class X(override P: Int); class C : X(1), I", "3:42")]
    public void ParameterMeantAsAProperty_IsReportedAlone(string types, string position)
        => AssertErrors(
            $"{TwoProperties}{types}{Main}",
            $"SILK2109 {position}: 'override' does not apply to a constructor parameter without 'let' or 'var'");

    [Theory]
    [InlineData("class C : A, B { override func G(n: Unknown) = \"x\" }", "3:37", "3:14: 'C'")]
    // One of an interface that extends neither overrides neither.
    [InlineData("interface J { func F(n: Unknown) = \"x\" }\nclass C : J, A, B", "3:25", "4:17: 'C'")]
    [InlineData("interface J : A { private func F(n: Unknown) = \"x\" }\nclass C : J, B", "3:37", "4:14: 'C'")]
    [InlineData("open class X { private func F(n: Unknown) = \"x\" }\nclass C : X(), A, B", "3:34", "4:19: 'C'")]
    public void DefaultsThatNoBrokenMemberIsMeantFor_AreStillReported(string types, string unknown, string conflict)
        => AssertErrors(
            $"{TwoMethods}{types}{Main}",
            $"SILK2014 {unknown}: The type 'Unknown' could not be found",
            $"SILK2267 {conflict} inherits 'F' from both 'A' and 'B'; override it to choose one\n1:20: 'A.F' is declared here\n2:20: 'B.F' is declared here");

    /// <summary>
    /// A broken overload is not meant for a member that a sound one beside it is for, unless it names the interface, and a method
    /// never is for a property.
    /// </summary>
    [Fact]
    public void ConflictThatABrokenMemberCannotSolve_IsStillReported()
    {
        var noCommonType = TwoMethods.Replace("String = \"2\"", "Int = 2");
        const string Conflict = "'C' cannot inherit both 'A.F' and 'B.F' because no return type fits both\n1:20: 'A.F' is declared here\n2:20: 'B.F' is declared here";
        AssertErrors(
            $"{noCommonType}class C : A, B {{ override func F(n: Unknown) = 1; override func F(n: Int) = 1 }}{Main}",
            "SILK2014 3:37: The type 'Unknown' could not be found",
            $"SILK2225 3:14: {Conflict}");
        AssertErrors(
            $"{noCommonType}class C : A, B {{ override func A.F(n: Unknown) = \"x\"; override func F(n: Int) = 1 }}{Main}",
            "SILK2014 3:39: The type 'Unknown' could not be found");
        AssertErrors(
            $"interface A {{ let P: String }}\ninterface B {{ let P: Int }}\nopen class X {{ func P(n: Unknown) = 1 }}\nclass C : X(), A, B{Main}",
            "SILK2014 3:26: The type 'Unknown' could not be found",
            "SILK2225 4:19: 'C' cannot inherit both 'A.P' and 'B.P' because no return type fits both\n1:19: 'A.P' is declared here\n2:19: 'B.P' is declared here");
        AssertErrorBesideSyntaxErrors(
            $"interface I {{ func F(n: Int): Int }}\nopen class X {{ func F(n: Int): String = \"a\"; func F(n: ): Int = 1 }}\nclass C : X(), I{Main}",
            "SILK2225 3:16: 'C' cannot inherit both 'X.F' and 'I.F' because no return type fits both");
    }

    [Theory]
    [InlineData("open class X { private func F(n: ): Int = 1 }\nclass C : X(), I")]
    [InlineData("interface J : I { private func F(n: ): Int = 1 }\nclass C : J")]
    [InlineData("open class X { private F(n: Int): Int = 1 }\nclass C : X(), I")]
    public void PrivateMemberWithASyntaxError_IsMeantForNoneInASubtype(string types)
        => AssertErrorBesideSyntaxErrors(
            $"interface I {{ func F(n: Int): Int }}\n{types}{Main}", "SILK2198 3:7: 'C' does not implement 'I.F(Int): Int'");

    /// <summary>
    /// The broken member of an interface is meant for those that it extends, and the class still inherits two others.
    /// </summary>
    [Fact]
    public void DefaultsBesideTheOneOfABrokenMember_AreStillReported()
    {
        const string Types = "interface A2 { func F(n: Int): String = \"3\" }\ninterface J : A2 { override func F(n: Unknown) = \"x\" }\nclass C : J, A, B";
        AssertErrors(
            $"{TwoMethods}{Types}{Main}",
            "SILK2014 4:39: The type 'Unknown' could not be found",
            "SILK2267 5:17: 'C' inherits 'F' from both 'A' and 'B'; override it to choose one\n1:20: 'A.F' is declared here\n2:20: 'B.F' is declared here");
        AssertErrors(
            $"{TwoMethods.Replace("String = \"2\"", "Int = 2")}{Types}{Main}",
            "SILK2014 4:39: The type 'Unknown' could not be found",
            "SILK2225 5:17: 'C' cannot inherit both 'A.F' and 'B.F' because no return type fits both\n1:20: 'A.F' is declared here\n2:20: 'B.F' is declared here");
    }

    // ---- Below a broken member that is meant for both of two interfaces ----

    /// <summary>
    /// The default values of both, and a use that could mean either, belong to the broken member.
    /// </summary>
    [Theory]
    [InlineData("interface J : A, B { override func F(n: Unknown) { } }", "SILK2014 3:41: The type 'Unknown' could not be found")]
    [InlineData("interface J : A, B { override func F(n: Unknown) }", "SILK2014 3:41: The type 'Unknown' could not be found")]
    [InlineData("interface J : A, B { override func F(n: String) { } }", "SILK2125 3:36: 'F(String)' overrides nothing; 'A' declares 'F(Int)'\n1:20: 'A.F' is declared here")]
    [InlineData("open class J : A, B { override func F(n: Unknown) { } }", "SILK2014 3:42: The type 'Unknown' could not be found")]
    public void DefaultValuesBelowABrokenMember_AreNotReported(string j, string error)
    {
        var listed = j.StartsWith("open class", StringComparison.Ordinal) ? "J()" : "J";
        AssertErrors(
            $$"""
            {{TwoDefaults}}{{j}}
            class C : {{listed}} { override func F(n: Int) { } }
            abstract class D : {{listed}} { func G() { F(); self.F() } }
            func G(j: J, d: D) { j.F(); d.F() }
            func Main() { C().F() }
            """,
            error);
    }

    [Theory]
    [InlineData("interface J : A, B { override func F(n: ) { } }")]
    [InlineData("interface J : A, B { override F(n: Int) { } }")]
    public void DefaultValuesBelowAMemberWithASyntaxError_AreNotReported(string j)
        => AssertSyntaxErrors(
            1, $"{TwoDefaults}{j}\nclass C : J {{ override func F(n: Int) {{ }} }}\nstruct S : J {{ override func F(n: Int) {{ }} }}\nfunc G(j: J) {{ j.F() }}\nfunc Main() {{ C().F(); S().F() }}");

    /// <summary>
    /// The class inherits its member, and the broken one is not of the first interface.
    /// </summary>
    [Fact]
    public void DefaultValuesOfAnInheritedMemberBelowABrokenOne_AreNotReported()
        => AssertErrors(
            $"{TwoDefaults}interface Z {{ func F(n: Int) }}\ninterface J : A, B {{ override func F(n: Unknown) {{ }} }}\nopen class X {{ func F(n: Int) {{ }} }}\nclass C : X(), Z, J{Main}",
            "SILK2014 4:41: The type 'Unknown' could not be found");

    /// <summary>
    /// With an explicit implementation of one, the other member has only the default values of the second.
    /// </summary>
    [Theory]
    [InlineData("class C : A, B { override func A.F(n: Unknown) { }; override func F(n: Int) { } }", "3:39")]
    [InlineData("open class X : A { override func A.F(n: Unknown) { } }\nclass C : X(), B { override func F(n: Int) { } }", "3:41")]
    [InlineData("abstract class X : A, B { override func A.F(n: Unknown) { } }\nclass C : X() { override func F(n: Int) { } }", "3:48")]
    public void DefaultValuesBesideABrokenExplicitImplementation_AreNotReported(string types, string position)
        => AssertErrors($"{TwoDefaults}{types}{Main}", $"SILK2014 {position}: The type 'Unknown' could not be found");

    /// <summary>
    /// The broken member is meant for one of the two only, or for neither.
    /// </summary>
    [Theory]
    [InlineData("interface J : A { override func F(n: Unknown) { } }\nclass C : J, B { override func F(n: Int) { } }", "3:38", "4:32", "A", "B")]
    [InlineData("interface J : A, B { override func G(n: Unknown) { } }\nclass C : J { override func F(n: Int) { } }", "3:41", "4:29", "A", "B")]
    [InlineData("interface J { func F(n: Unknown) { } }\nclass C : J, A, B { override func F(n: Int) { } }", "3:25", "4:35", "A", "B")]
    [InlineData("open class X { open func F(n: Unknown) { } }\nclass C : X(), A, B { override func F(n: Int) { } }", "3:31", "4:37", "A", "B")]
    [InlineData("open class X : A { override func F(n: Unknown) { } }\nclass C : X(), B { override func F(n: Int) { } }", "3:39", "4:34", "B", "A")]
    [InlineData("class C : A, B { override func F(n: Unknown) { }; override func F(n: Int) { } }", "3:37", "3:65", "A", "B")]
    [InlineData("interface J : A { override func F(n: Unknown) { } }\nopen class X { func F(n: Int) { } }\nclass C : X(), J, B", "3:38", "5:19", "A", "B")]
    public void DefaultValuesThatNoBrokenMemberIsMeantFor_AreStillReported(string types, string unknown, string conflict, string first, string second)
    {
        var positions = new Dictionary<string, string> { ["A"] = "1:20", ["B"] = "2:20" };
        AssertErrors(
            $"{TwoDefaults}{types}{Main}",
            $"SILK2014 {unknown}: The type 'Unknown' could not be found",
            $"SILK2268 {conflict}: 'F' takes default values from both '{first}.F' and '{second}.F'; only one of them may declare defaults\n{positions[first]}: '{first}.F' is declared here\n{positions[second]}: '{second}.F' is declared here");
    }

    /// <summary>
    /// The members have different types, or the names of their parameters say which arguments are meant.
    /// </summary>
    [Fact]
    public void OtherAmbiguousUsesOfABrokenMember_AreNotReported()
    {
        AssertErrors(
            $"interface A {{ func F(n: Int): Int }}\ninterface B {{ func F(n: Int): String }}\ninterface J : A, B {{ override func F(n: String): Int = 1 }}\nfunc G(j: J) {{ j.F(1) }}{Main}",
            "SILK2125 3:36: 'F(String)' overrides nothing; 'A' declares 'F(Int)'\n1:20: 'A.F' is declared here");
        AssertErrors(
            $"interface A {{ func F(a: Int, b: Int) }}\ninterface B {{ func F(b: Int, a: Int) }}\ninterface J : A, B {{ override func F(a: Int) {{ }} }}\nfunc G(j: J) {{ j.F(a: 1, b: 2) }}{Main}",
            "SILK2125 3:36: 'F(Int)' overrides nothing; 'A' declares 'F(Int, Int)'\n1:20: 'A.F' is declared here");
        foreach (var name in new[] { "P", "A.P" })
        {
            AssertSyntaxErrors(
                1, $"interface A {{ let P: Int }}\ninterface B {{ let P: String }}\ninterface J : A, B {{ override var {name}: get() = 1 }}\ninterface K : J {{ func G() {{ Print(P); Print(self.P) }} }}\nfunc G(k: K) {{ Print(k.P) }}{Main}");
        }
    }

    [Theory]
    [InlineData("interface J : A, B { override func F(n: Unknown) = \"x\" }\ninterface K : J { func G() = super.F(1) }\nclass C : J { func G() = super.F(1) }", "3:41")]
    [InlineData("open class X : A, B { override func F(n: Unknown) = \"x\" }\nclass C : X() { func G() = super.F(1) }", "3:42")]
    public void BrokenMemberOnSuper_IsReportedAlone(string types, string position)
        => AssertErrors($"{TwoMethods}{types}{Main}", $"SILK2014 {position}: The type 'Unknown' could not be found");

    [Fact]
    public void BrokenPropertyOnSuper_IsReportedAlone()
        => AssertSyntaxErrors(
            1, $"{TwoProperties}interface J : A, B {{ override var P: get() = 1 }}\ninterface K : J {{ func G() {{ Print(super.P) }} }}\nclass C : J {{ func G() {{ Print(super.P) }} }}{Main}");

    /// <summary>
    /// On <c>super</c> in its own type, the broken member is not meant.
    /// </summary>
    [Theory]
    [InlineData("interface C : A, B { override func F(n: Unknown): String = super.F(1) }", "3:41", "3:66")]
    [InlineData("class C : A, B { override func F(n: Unknown): String = super.F(1) }", "3:37", "3:62")]
    public void AmbiguousSuperInTheBrokenMemberItself_IsStillReported(string type, string unknown, string super)
        => AssertErrors(
            $"{TwoMethods}{type}{Main}",
            $"SILK2014 {unknown}: The type 'Unknown' could not be found",
            $"SILK2269 {super}: 'super.F' could mean 'A.F' or 'B.F'; name one with 'super<T>'\n1:20: 'A.F' is declared here\n2:20: 'B.F' is declared here");

    /// <summary>
    /// An override of one member can settle the use: with a type that fits the other too, with other names, or without a body.
    /// </summary>
    [Theory]
    [InlineData("interface A { func F(n: Int): Animal }; interface B { func F(n: Int): Named }", "override func F(n: Unknown): Dog", "k.F(1)", "4:38")]
    [InlineData("interface A { func F(a: Int, b: Int) }; interface B { func F(b: Int, a: Int) }", "override func F(b: Int, a: Unknown)", "k.F(a: 1, b: 2)", "4:46")]
    public void UsesThatABrokenOverrideOfOneMemberMaySettle_AreNotReported(string interfaces, string member, string use, string position)
        => AssertErrors(
            $"open class Animal; interface Named\nclass Dog : Animal(), Named\n{interfaces}\ninterface J : A {{ {member} }}\ninterface K : J, B\nabstract class C : J, B\nfunc G(k: K) {{ {use} }}\nfunc H(k: C) {{ {use} }}{Main}",
            $"SILK2014 {position}: The type 'Unknown' could not be found");

    [Fact]
    public void UsesThatABrokenPropertyOfOneInterfaceMaySettle_AreNotReported()
    {
        AssertSyntaxErrors(
            1, $"open class Animal; interface Named\ninterface A {{ let P: Animal }}\ninterface B {{ let P: Named }}\ninterface J : A {{ override let P: }}\ninterface K : J, B\nfunc G(k: K) {{ Print(k.P) }}{Main}");
        AssertSyntaxErrors(
            1, $"{TwoProperties}interface J : A {{ override let P: }}\nclass C : J, B {{ override let P: Int = 1; func G() {{ Print(super.P) }} }}{Main}");
    }

    [Theory]
    [InlineData("super.F(1)")]
    [InlineData("super.F()")]
    public void SuperThatABrokenOverrideOfOneMemberMaySettle_IsNotReported(string use)
        => AssertErrors(
            $"interface A {{ func F(n: Int = 1): Int = 1 }}\ninterface B {{ func F(n: Int = 2): Int = 2 }}\ninterface J : A {{ override func F(n: Unknown): Int }}\nabstract class C : J, B {{ func G(): Int = {use} }}{Main}",
            "SILK2014 3:38: The type 'Unknown' could not be found");

    /// <summary>
    /// An override of one member has its default values, so a call that needs them stays ambiguous, unless it names an argument and
    /// the override may have other names.
    /// </summary>
    [Fact]
    public void CallThatNeedsDefaultValues_IsReportedUnlessItNamesAnArgument()
        => AssertErrors(
            $"interface A {{ func F(a: Int = 1, b: Int = 1) }}\ninterface B {{ func F(a: Int = 2, b: Int = 2) }}\ninterface J : A {{ override func F(x: Int, y: Unknown) }}\ninterface K : J, B\nfunc G(k: K) {{ k.F(a: 1); k.F(1, b: 1); k.F(b: 1); k.F(1); k.F() }}{Main}",
            "SILK2014 3:46: The type 'Unknown' could not be found",
            $"SILK2227 5:54: {AmbiguousF}",
            $"SILK2227 5:62: {AmbiguousF}");

    [Fact]
    public void UseThatNoBrokenMemberCanSettle_IsStillReported()
    {
        AssertErrors(
            $"{TwoDefaults}interface J : A {{ override func F(n: Unknown) {{ }} }}\ninterface K : J, B\nfunc G(k: K) {{ k.F() }}{Main}",
            "SILK2014 3:38: The type 'Unknown' could not be found",
            $"SILK2227 5:18: {AmbiguousF}");
        AssertErrors(
            $"{TwoDefaults}interface J : A, B {{ override func G(n: Unknown) {{ }} }}\nfunc G(j: J) {{ j.F() }}{Main}",
            "SILK2014 3:41: The type 'Unknown' could not be found",
            $"SILK2227 4:18: {AmbiguousF}");
    }

    // ---- Calls by the parameter names of a broken override ----

    /// <summary>
    /// Once it is corrected, the override has the default values of what it overrides.
    /// </summary>
    [Theory]
    [InlineData("interface A { func F(a: Int, b: Int = 1) }", "interface J : A { override func F(x: Int, b: Unknown) }", "2:46")]
    [InlineData("interface A { func F(a: Int, b: Int = 1) }", "class J : A { override func F(x: Int, b: Unknown) { } }", "2:42")]
    [InlineData("interface A { func F(a: Int, b: Int = 1) }", "struct J : A { override func F(x: Int, b: Unknown) { } }", "2:43")]
    [InlineData("open class A { open func F(a: Int, b: Int = 1) { } }", "class J : A() { override func F(x: Int, b: Unknown) { } }", "2:44")]
    [InlineData("open class A { open func F(a: Int, b: Int = 1) { } }", "open class X : A() { override func F(m: Int, n: Int) { } }; class J : X() { override func F(x: Int, b: Unknown) { } }", "2:104")]
    [InlineData("interface A { func F(a: Int, b: Int = 1); func F(s: String) }", "interface J : A { override func F(x: Unknown, b: Int) }", "2:38")]
    public void CallThatOmitsAnArgumentOfABrokenOverride_IsNotReported(string a, string j, string position)
        => AssertErrors($"{a}\n{j}\nfunc G(j: J) {{ j.F(x: 1); j.F(1); j.F(x: 1, b: 2) }}{Main}", $"SILK2014 {position}: The type 'Unknown' could not be found");

    [Fact]
    public void CallThatOmitsAnArgumentOfABrokenOverride_IsNotReportedWithoutAReceiverOrOnSuper()
        => AssertErrors(
            $"open class A {{ open func F(a: Int, b: Int = 1) {{ }} }}\nopen class J : A() {{ override func F(x: Int, b: Unknown) {{ }}; func G() {{ F(x: 1); self.F(x: 1) }} }}\nclass K : J() {{ func H() {{ F(x: 1); super.F(x: 1) }} }}{Main}",
            "SILK2014 2:49: The type 'Unknown' could not be found");

    /// <summary>
    /// One that overrides nothing may be corrected by the types, the number or the order of its parameters.
    /// </summary>
    [Theory]
    [InlineData("x: Int, b: String", "j.F(x: 1); j.F(x: 1, b: 2)")]
    [InlineData("x: String", "j.F(x: 1); j.F(x: 1, b: 2)")]
    [InlineData("y: Int", "j.F(a: 1, y: 2)")]
    [InlineData("x: Int, b: Int, c: Int", "j.F(x: 1)")]
    [InlineData("c: Int, x: Int, b: Int", "j.F(x: 1); j.F(b: 1, x: 2)")]
    [InlineData("x: Int, c: Int, b: Int", "j.F(x: 1); j.F(x: 1, b: 2)")]
    [InlineData("p: String, x: Int, q: String, y: Int", "j.F(x: 1); j.F(y: 1, x: 2)")]
    [InlineData("y: String, x: Int", "j.F(x: 1); j.F(x: 1, y: 2)")]
    [InlineData("x: Int", "j.F(x: 1, y: 2)")]
    [InlineData("x: String, b: Int", "j.F(x: Main())", "SILK2016 3:23: An expression of type 'Unit' does not produce a value")]
    public void CallByTheNamesOfAnOverrideOfNothing_IsNotReported(string parameters, string calls, params string[] others)
        => AssertErrors(
            $"interface A {{ func F(a: Int, b: Int = 1) }}\ninterface J : A {{ override func F({parameters}) }}\nfunc G(j: J) {{ {calls} }}{Main}",
            [.. others, $"SILK2125 2:33: 'F({string.Join(", ", parameters.Split(", ").Select(static parameter => parameter.Split(": ")[1]))})' overrides nothing; 'A' declares 'F(Int, Int)'\n1:20: 'A.F' is declared here"]);

    [Fact]
    public void CallByTheNamesOfAnOverrideOfAMethodThatIsNotOpen_IsNotReported()
        => AssertErrors(
            $"open class A {{ func F(a: Int, b: Int = 1) {{ }} }}\nclass J : A() {{ override func F(x: Int, b: Int) {{ }} }}\nfunc G(j: J) {{ j.F(x: 1) }}{Main}",
            "SILK2196 2:31: Cannot override 'A.F' because it is not 'open'\n1:21: 'A.F' is declared here");

    /// <summary>
    /// The method that such an override is meant for may have default values, but it does not change the parameters otherwise.
    /// </summary>
    [Theory]
    [InlineData("j.F(x: 1); j.F(1); j.F(x: true ? 1 : 2)")]
    [InlineData("j.F(z: 1, b: 1)", "SILK2047 3:20: 'J.F' has no parameter named 'z'")]
    [InlineData("j.F(x: Main())", "SILK2016 3:23: An expression of type 'Unit' does not produce a value")]
    [InlineData("j.F(x: \"1\")", "SILK2007 3:23: Argument for parameter 'x' of 'J.F': cannot convert type 'String' to 'Int'")]
    public void CallThatOmitsAnArgumentOfAnOverrideOfNoKnownMethod_ReportsOnlyOtherErrors(string calls, params string[] others)
    {
        const string j = "class J : A() { override func F(x: Int, b: Int) { }; func H() { F(x: 1) } }";
        AssertErrors(
            $"open class A {{ private func F(a: Int, b: Int = 1) {{ }} }}\n{j}\nfunc G(j: J) {{ {calls} }}{Main}",
            [.. others, "SILK2066 2:31: 'F' is private and cannot be used here\n1:29: 'A.F' is declared here"]);
        AssertErrors(
            $"open class A\n{j}\nfunc G(j: J) {{ {calls} }}{Main}",
            [.. others, "SILK2124 2:31: 'F' overrides nothing; no base type of 'J' has a member named 'F'"]);
    }

    [Fact]
    public void CallThatOmitsAnArgumentOfAnOverrideOfNoKnownMethod_IsNotReportedBesideAnOverloadOrBelow()
    {
        AssertErrors(
            $"open class A\nclass J : A() {{ override func F(x: Int, b: Int) {{ }}; func F(s: String) {{ }} }}\nfunc G(j: J) {{ j.F(x: 1); j.F(1) }}{Main}",
            "SILK2124 2:31: 'F' overrides nothing; no base type of 'J' has a member named 'F'");
        AssertErrors(
            $"open class A\nopen class J : A() {{ override func F(x: Int, b: Int) {{ }} }}\nclass K : J() {{ override func F(k: Int, l: Int) {{ }} }}\nfunc G(k: K) {{ k.F(k: 1); k.F(1) }}{Main}",
            "SILK2124 2:36: 'F' overrides nothing; no base type of 'J' has a member named 'F'");
    }

    /// <summary>
    /// Another function that accepts the call is not the one that is meant, unless it would still be chosen.
    /// </summary>
    [Fact]
    public void CallOfABrokenOverrideThatAnotherFunctionAccepts_IsNotOneOfThat()
    {
        AssertErrors(
            $"open class A {{ open func F(a: Int, b: Int = 1): Int = 1 }}\nfunc F(x: Int): String = \"\"\nclass J : A() {{ override func F(x: Int, y: Unknown): Int = 1; func G() {{ let n: Int = F(x: 1) }} }}{Main}",
            "SILK2014 3:44: The type 'Unknown' could not be found");
        AssertErrors(
            $"interface A {{ func F(a: Int, b: Int = 1): Int; func F(x: Any): String }}\ninterface J : A {{ override func F(x: Int, y: Unknown): Int }}\nfunc G(j: J) {{ let n: Int = j.F(x: 1); let s: Int = j.F(x: \"\") }}{Main}",
            "SILK2014 2:46: The type 'Unknown' could not be found",
            "SILK2009 3:53: Cannot convert type 'String' to 'Int'");
        AssertErrors(
            $"interface A {{ func F(a: Any, b: Int = 1): Int; func F(x: Int): String }}\ninterface J : A {{ override func F(x: Any, y: Unknown): Int }}\nfunc G(j: J) {{ let n: Int = j.F(x: 1); let s: String = j.F(1, 2) }}{Main}",
            "SILK2014 2:46: The type 'Unknown' could not be found",
            "SILK2009 3:29: Cannot convert type 'String' to 'Int'",
            "SILK2009 3:56: Cannot convert type 'Int' to 'String'");
    }

    /// <summary>
    /// Only the names of the last override count.
    /// </summary>
    [Theory]
    [InlineData("open class A { open func F(a: Int, b: Int = 1) { } }", "open class J : A() { override func F(x: Int, y: Unknown) { } }", "class K : J() { override func F(k: Int, l: Int) { } }", "J.F")]
    [InlineData("interface A { func F(a: Int, b: Int = 1) }", "interface J : A { override func F(x: Int, y: Unknown) }", "interface K : J { override func F(k: Int, l: Int) }", "K.F")]
    public void CallByTheNamesOfABrokenOverrideAboveASoundOne_IsStillReported(string a, string j, string k, string name)
        => Assert.Equal(
            ["The type 'Unknown' could not be found", $"No overload of '{name}' accepts these arguments"],
            Analyze($"{a}\n{j}\n{k}\nfunc G(k: K) {{ k.F(x: 1) }}{Main}").Diagnostics.Select(static diagnostic => diagnostic.Message));

    [Fact]
    public void ArgumentWithoutAValueInACallByTheNamesOfABrokenOverride_IsReportedAlone()
        => AssertErrors(
            $"interface A {{ func F(a: Int, b: Int = 1) }}\ninterface J : A {{ override func F(x: Int, b: Unknown) }}\nfunc G(j: J) {{ j.F(x: Main()) }}{Main}",
            "SILK2014 2:46: The type 'Unknown' could not be found",
            "SILK2016 3:23: An expression of type 'Unit' does not produce a value");

    /// <summary>
    /// What such a call is used for, and an argument whose type depends on the parameter, are not reported either.
    /// </summary>
    [Fact]
    public void UsesOfACallByTheNamesOfABrokenOverride_AreNotReported()
        => AssertErrors(
            $"import System\ninterface A {{ func F(a: DayOfWeek, b: Int = 1): Int }}\ninterface J : A {{ override func F(x: DayOfWeek, b: Unknown): Int }}\nfunc G(j: J): Int {{ let n = j.F(x: .Monday); return n + j.F(x: true ? .Monday : .Friday) }}{Main}",
            "SILK2014 3:52: The type 'Unknown' could not be found");

    /// <summary>
    /// These fail however the override is corrected, or it is not meant for the method with the default value.
    /// </summary>
    [Theory]
    [InlineData("override func F(x: Int, b: Unknown)", "z: 1")]
    [InlineData("override func F(x: Int, b: Unknown)", "b: 1")]
    [InlineData("override func F(x: Int, b: Unknown)", "x: \"1\"")]
    [InlineData("override func F(x: Int, y: Unknown)", "x: 1, b: 2")]
    [InlineData("override func F(a: Int, b: Int); override func F(x: Int, y: Unknown)", "x: 1")]
    public void CallThatNoCorrectedOverrideAccepts_IsStillReported(string members, string arguments)
    {
        var errors = Analyze($"interface A {{ func F(a: Int, b: Int = 1) }}\ninterface J : A {{ {members} }}\nfunc G(j: J) {{ j.F({arguments}) }}{Main}").Diagnostics;
        Assert.Collection(
            errors,
            unknown => Assert.Equal("SILK2014", unknown.Descriptor.Id),
            call => Assert.Equal("SILK2055 No overload of 'J.F' accepts these arguments", $"{call.Descriptor.Id} {call.Message}"));
    }

    // ---- In an interface ----

    [Theory]
    [InlineData("override func F(n: Unknown): Int = 1", "SILK2014 2:38: The type 'Unknown' could not be found")]
    [InlineData("override func I.F(n: Unknown): Int = 1", "SILK2014 2:40: The type 'Unknown' could not be found")]
    [InlineData("override func F(n: Unknown): Int { return 1 }", "SILK2014 2:38: The type 'Unknown' could not be found")]
    [InlineData("override func F(n: String): Int = 1", "SILK2125 2:33: 'F(String)' overrides nothing; 'I' declares 'F(Int)'\n1:20: 'I.F' is declared here")]
    [InlineData("override func I.F(n: String): Int = 1", "SILK2313 2:35: 'I' has no member that 'I.F' could implement\n1:20: 'I.F' is declared here")]
    public void BrokenOverrideInAnInterface_IsReportedAlone(string member, string error)
        => AssertErrors(
            $$"""
            interface I { func F(n: Int): Int }
            interface J : I { {{member}} }
            class C : J
            struct S : J
            interface K : J
            open class B : K
            class D : B()
            abstract class E : J
            class F : E(), I
            func Main() { Print(C().F(1)); Print(S().F(1)) }
            """,
            error);

    [Theory]
    [InlineData("override func F(n: ): Int = 1", "override var P: get() = 1")]
    [InlineData("override func I.F(n: ): Int = 1", "override var I.P: get() = 1")]
    [InlineData("override F(n: Int): Int = 1", "override P: Int get() = 1")]
    [InlineData("override I.F(n: Int): Int = 1", "override I.P: Int get() = 1")]
    public void OverrideWithASyntaxErrorInAnInterface_IsReportedAlone(string method, string property)
    {
        AssertSyntaxErrors(1, $"interface I {{ func F(n: Int): Int }}\ninterface J : I {{ {method} }}\nclass C : J\nstruct S : J{Main}");
        AssertSyntaxErrors(1, $"interface I {{ let P: Int }}\ninterface J : I {{ {property} }}\nclass C : J\nstruct S : J{Main}");
    }

    [Theory]
    [InlineData("override var P: Unknown get() = 1", "2:35")]
    [InlineData("override var I.P: Unknown get() = 1", "2:37")]
    public void OverrideOfAnUnknownTypeInAnInterface_IsReportedAlone(string property, string position)
        => AssertErrors(
            $"interface I {{ let P: Int }}\ninterface J : I {{ {property} }}\nclass C : J\nstruct S : J{Main}",
            $"SILK2014 {position}: The type 'Unknown' could not be found");

    [Theory]
    [InlineData("class C : IDisposable { override func IDisposable.Dispose(n: Unknown) { } }", "2:62")]
    [InlineData("interface J : IDisposable { override func Dispose(n: Unknown) { } }\nclass C : J", "2:54")]
    [InlineData("interface J : IDisposable { override func IDisposable.Dispose(n: Unknown) { } }\nclass C : J", "2:66")]
    public void BrokenImplementationOfADotNetMember_IsReportedAlone(string types, string position)
        => AssertErrors($"import System\n{types}{Main}", $"SILK2014 {position}: The type 'Unknown' could not be found");

    [Theory]
    // One without a body leaves the member to the class, whatever is wrong with it.
    [InlineData("interface J : I { override func F(n: Unknown): Int }", "class C : J", "SILK2014 2:38: The type 'Unknown' could not be found")]
    [InlineData("interface J : I { override func F(n: String): Int }", "class C : J", "SILK2125 2:33: 'F(String)' overrides nothing; 'I' declares 'F(Int)'\n1:20: 'I.F' is declared here")]
    // No other type sees a private one, and one of an interface that does not extend 'I' overrides nothing of it.
    [InlineData("interface J : I { private func F(n: Unknown): Int = 1 }", "class C : J", "SILK2014 2:37: The type 'Unknown' could not be found")]
    [InlineData("interface J { func F(n: Unknown): Int = 1 }", "class C : J, I", "SILK2014 2:25: The type 'Unknown' could not be found")]
    [InlineData("interface J : I { var F: Int get() = 1 }", "class C : J", "SILK2129 2:23: 'F' would hide the inherited method 'I.F'\n1:20: 'I.F' is declared here")]
    [InlineData("interface J : I { override func G(n: Unknown): Int = 1 }", "class C : J", "SILK2014 2:38: The type 'Unknown' could not be found")]
    public void MemberThatNoBrokenOneInAnInterfaceIsMeantFor_IsStillMissing(string @interface, string type, string error)
        => AssertErrors(
            $"interface I {{ func F(n: Int): Int }}\n{@interface}\n{type}{Main}",
            error,
            "SILK2198 3:7: 'C' does not implement 'I.F(Int): Int'");

    // ---- In a base class ----

    [Theory]
    [InlineData("func F(n: ): Int = 1", "let P: = 1")]
    [InlineData("open func F(n: Int) Int { return 1 }", "open let P Int = 1")]
    [InlineData("public F(n: Int): Int = 1", "public P: Int = 1")]
    public void MemberWithASyntaxErrorInABaseClass_IsReportedAlone(string method, string property)
    {
        foreach (var subclass in new[] { "class C : B(), I", "open class M : B()\nclass C : M(), I", "abstract class M : B(), I\nclass C : M()" })
        {
            AssertSyntaxErrors(1, $"interface I {{ func F(n: Int): Int }}\nopen class B {{ {method} }}\n{subclass}{Main}");
            AssertSyntaxErrors(1, $"interface I {{ let P: Int }}\nopen class B {{ {property} }}\n{subclass}{Main}");
        }
    }

    // ---- Missing beside a broken one ----

    [Theory]
    [InlineData("class C : I { override func F(n: ): Int = 1 }", "3:7")]
    [InlineData("struct C : I { override func F(n: ): Int = 1 }", "3:8")]
    [InlineData("class C : I { override I.F(n: Int): Int = 1 }", "3:7")]
    [InlineData("interface J : I { override func F(n: ): Int = 1 }; class C : J", "3:58")]
    [InlineData("interface J : I { override I.F(n: Int): Int = 1 }; struct C : J", "3:59")]
    [InlineData("open class B { func F(n: ): Int = 1 }; class C : B(), I", "3:46")]
    public void MemberWithAnotherName_IsStillMissing(string types, string position)
        => AssertErrorBesideSyntaxErrors(
            $"interface I {{ func F(n: Int): Int\nfunc G(): Int; let P: Int }}\n{types}{Main}",
            $"SILK2198 {position}: 'C' does not implement 'I.G(): Int' and 'I.P: Int'");

    // ---- An explicit implementation without its keyword ----

    [Theory]
    [InlineData("override I.F(n: Int): Int = 1")]
    [InlineData("override I.F(n: Int): Int { return n }")]
    [InlineData("override I.F(\nn: Int\n): Int = 1")]
    [InlineData("public I.F(n: Int): Int = 1")]
    [InlineData("override Int I.F(n: Int) { return n }")]
    [InlineData("override func Int I.F(n: Int) { return n }")]
    [InlineData("override N.I.F(n: Int): Int = 1")]
    [InlineData("override I<Int>.F(n: Int): Int = 1")]
    [InlineData("override I.P: Int = 1", "let P: Int")]
    [InlineData("override Int I.P = 1", "let P: Int")]
    [InlineData("override I.P Int = 1", "let P: Int")]
    [InlineData("override let Int I.P = 1", "let P: Int")]
    [InlineData("override let I.P Int = 1", "let P: Int")]
    [InlineData("override I.P = 1", "let P: Int")]
    [InlineData("override I.P { get; set; }", "let P: Int")]
    [InlineData("override I.P: Int\nget() = 1", "let P: Int")]
    [InlineData("override I.P: Int\nget() = 1\nset(v) { }", "var P: Int")]
    public void ExplicitImplementationWithoutItsKeyword_IsReportedAlone(string member, string ofInterface = "func F(n: Int): Int")
    {
        foreach (var kind in new[] { "class", "struct" })
            AssertSyntaxErrors(1, $"namespace N\ninterface I {{ {ofInterface} }}\n{kind} C : I {{\n{member}\n}}{Main}");
    }

    /// <summary>
    /// Like one with its keyword, it is a declaration of its own, which ends a broken one before it, and has no name that a use
    /// could mean.
    /// </summary>
    [Fact]
    public void ExplicitImplementationsWithoutTheirKeywords_AreDeclarationsOfTheirOwn()
    {
        AssertSyntaxErrors(3, $"interface I {{ func F(): Int; let P: Int; func G(): Int }}\nclass C : I {{\nlet X: Int =\noverride I.F(): Int = 1\noverride I.P: Int = 1\noverride func G(): Int = 2\nfunc H(): Int = G() + X\n}}{Main}");
        AssertErrorBesideSyntaxErrors(
            $"class C {{\npublic String.F(): Int = 1\nfunc G(): Int = H()\n}}{Main}",
            "SILK2002 3:17: The function 'H' does not exist");
    }

    /// <summary>
    /// It is no accessor of the property before it, whose errors are still reported.
    /// </summary>
    [Theory]
    [InlineData("let X: Int\noverride I.F(n: Int): Int = 1", "SILK2138 3:5: Property 'X' must be assigned by an initializer or an 'init' block")]
    [InlineData("let X: Int; override I.F(n: Int): Int = 1", "SILK2138 3:5: Property 'X' must be assigned by an initializer or an 'init' block")]
    [InlineData("let X: Int = 1\noverride I.F(n: Int): Int = 1\nfunc G() { X = 2 }", "SILK2022 5:12: Cannot assign to 'X' because it is declared with 'let'; declare it with 'var' to allow changes")]
    public void ExplicitImplementationWithoutItsKeyword_IsNoAccessor(string members, string error)
        => AssertErrorBesideSyntaxErrors($"interface I {{ func F(n: Int): Int }}\nclass C : I {{\n{members}\n}}{Main}", error);

    /// <summary>
    /// Of several names in a row, any may be the declared one, also beside a type with a dot.
    /// </summary>
    [Theory]
    [InlineData("public X System.Int32 = 1")]
    [InlineData("public System.Int32 X = 1")]
    [InlineData("let X System.Int32 = 1")]
    [InlineData("let System.Int32 X = 1")]
    public void NameBesideATypeWithADot_IsDeclared(string property)
        => AssertSyntaxErrors(1, $"class C {{\n{property}\n}}\nfunc Main() {{ Print(C().X) }}");

    /// <summary>
    /// As with the keyword, the member may be meant to be one of the type, so its uses there report nothing. Outside a type, the
    /// name after the dot alone means nothing.
    /// </summary>
    [Fact]
    public void NameAfterTheInterfaceWithoutAKeyword_IsDeclaredOnlyInAType()
    {
        AssertSyntaxErrors(2, $"class C {{\nprivate Size.X(): Int = 1\nprivate Size.Y: Int = 1\n}}\nfunc Main() {{ Print(C().X()); Print(C().Y) }}");
        AssertErrorBesideSyntaxErrors("private Size.X(): Int = 1\nfunc Main() { X() }", "SILK2002 2:15: The function 'X' does not exist");
    }

    private static void AssertErrorBesideSyntaxErrors(string source, string expected)
    {
        var diagnostic = Assert.Single(AnalyzeWithSyntaxErrors(source).Diagnostics);
        var (line, column) = Silk.Compiler.Text.SourceText.From(source).GetLineAndColumn(diagnostic.Span.Start);
        Assert.Equal(expected, $"{diagnostic.Descriptor.Id} {line}:{column}: {diagnostic.Message}");
    }
}

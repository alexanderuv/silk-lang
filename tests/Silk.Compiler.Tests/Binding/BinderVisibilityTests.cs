using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Visibility: the modifiers that give it, where a declaration can be used, and which types it may
/// show (rules 4.5.1 to 4.5.7, 4.6.5 and 4.22.6).
/// </summary>
public sealed class BinderVisibilityTests
{
    // ---- What the modifiers mean ----

    [Theory]
    [InlineData("", "Internal")]
    [InlineData("public ", "Public")]
    [InlineData("internal ", "Internal")]
    [InlineData("private ", "Private")]
    public void TopLevelDeclaration_IsInternalByDefault(string modifier, string expected)
    {
        var program = AssertNoDiagnostics($"{modifier}class C\n{modifier}struct S\n{modifier}func Main() {{ }}");

        Assert.All(program.Types, type => Assert.Equal(expected, type.Symbol.Visibility.ToString()));
        Assert.Equal(expected, MainOf(program).Symbol.Visibility.ToString());
    }

    [Theory]
    [InlineData("", "Public")]
    [InlineData("public ", "Public")]
    [InlineData("internal ", "Internal")]
    [InlineData("protected ", "Protected")]
    [InlineData("private ", "Private")]
    public void Member_IsPublicByDefault(string modifier, string expected)
    {
        var program = AssertNoDiagnostics(
            $"class C {{\n{modifier}func F(): Int = 1\n{modifier}var P: Int = 1\n{modifier}init(n: Int) {{ }}\n{modifier}class N }}\nfunc Main() {{ }}");

        var type = program.Types[0].Symbol;
        var property = Assert.Single(type.Properties);
        Visibility[] visibilities =
        [
            Assert.Single(type.Methods).Visibility, property.Visibility, property.SetterVisibility, property.Getter.Visibility,
            property.Setter!.Visibility, Assert.Single(type.Constructors).Visibility, program.Types[1].Symbol.Visibility,
        ];
        Assert.All(visibilities, visibility => Assert.Equal(expected, visibility.ToString()));
    }

    [Fact]
    public void ConstructorParameter_GivesItsPropertyItsVisibility_AndThePrimaryConstructorIsPublic()
    {
        var program = AssertNoDiagnostics("class C(private let A: Int, internal var B: Int, protected let D: Int, let E: Int)\nfunc Main() { }");

        var type = Assert.Single(program.Types).Symbol;
        Assert.Equal(
            [Visibility.Private, Visibility.Internal, Visibility.Protected, Visibility.Public],
            type.Properties.Select(static property => property.Visibility));
        Assert.Equal(Visibility.Public, type.PrimaryConstructor!.Visibility);
    }

    [Theory]
    [InlineData("var P: Int = 1 private set", "Public", "Private")]
    [InlineData("var P: Int = 1 protected set", "Public", "Protected")]
    [InlineData("var P: Int = 1 internal set", "Public", "Internal")]
    [InlineData("internal var P: Int = 1 private set", "Internal", "Private")]
    [InlineData("protected var P: Int = 1 private set(v) { field = v } get() = field", "Protected", "Private")]
    public void Setter_MayBeLessVisibleThanItsProperty(string declaration, string getter, string setter)
    {
        var property = Assert.Single(Assert.Single(AssertNoDiagnostics($"class C {{\n{declaration} }}\nfunc Main() {{ }}").Types).Symbol.Properties);

        Assert.Equal(getter, property.Getter.Visibility.ToString());
        Assert.Equal(setter, property.Setter!.Visibility.ToString());
    }

    // ---- Modifiers that are errors ----

    [Theory]
    [InlineData("public var P: Int = 1 public set", "2:23", "public")]
    [InlineData("var P: Int = 1 public set", "2:16", "public")]
    [InlineData("internal var P: Int = 1 public set", "2:25", "internal")]
    [InlineData("internal var P: Int = 1 internal set", "2:25", "internal")]
    [InlineData("internal var P: Int = 1 protected set", "2:25", "internal")]
    [InlineData("protected var P: Int = 1 internal set", "2:26", "protected")]
    [InlineData("private var P: Int = 1 public set", "2:24", "private")]
    [InlineData("private var P: Int = 1 private set", "2:24", "private")]
    public void SetterThatIsNotLessVisible_IsAnError(string declaration, string position, string visibility)
        => AssertErrors(
            $"class C {{\n{declaration} }}\nfunc Main() {{ }}",
            $"SILK2161 {position}: The setter of 'P' must be less visible than the property, which is '{visibility}'");

    /// <summary>
    /// A declaration with two of them has the default, and so does what is protected where nothing can
    /// be, so that its uses report nothing more.
    /// </summary>
    [Theory]
    [InlineData("private public func F() { }", "SILK2162 1:9: 'private' and 'public' cannot be combined")]
    [InlineData("public private internal func F() { }", "SILK2162 1:8: 'public' and 'private' cannot be combined", "SILK2162 1:16: 'public' and 'internal' cannot be combined")]
    [InlineData("private public private func F() { }", "SILK2162 1:9: 'private' and 'public' cannot be combined", "SILK2107 1:16: The modifier 'private' is repeated")]
    [InlineData("protected func F() { }", "SILK2112 1:1: 'protected' applies only to members of a class")]
    [InlineData("private public class F", "SILK2162 1:9: 'private' and 'public' cannot be combined")]
    [InlineData("class F { private protected init() { } }", "SILK2162 1:19: 'private' and 'protected' cannot be combined")]
    [InlineData("class F { init() { }\nprivate public init { } }", "SILK2109 2:1: 'private' does not apply to an 'init' block", "SILK2162 2:9: 'private' and 'public' cannot be combined")]
    [InlineData("func F() { C().P }\nclass C(private internal let P: Int = 1)", "SILK2162 2:17: 'private' and 'internal' cannot be combined")]
    [InlineData("func F() { C().P = 1 }\nclass C { var P: Int = 1 private internal set }", "SILK2162 2:34: 'private' and 'internal' cannot be combined")]
    [InlineData("func F() { C().P = 1 }\nclass C { private protected var P: Int = 1 public set }", "SILK2162 2:19: 'private' and 'protected' cannot be combined")]
    [InlineData("func F() { S().M() }\nstruct S { protected func M() { } }", "SILK2112 2:12: 'protected' applies only to members of a class")]
    [InlineData("func F() { S(1).P }\nstruct S(protected let P: Int)", "SILK2112 2:10: 'protected' applies only to members of a class")]
    [InlineData("func F() { }\nclass C { private public enum E { A } }", "SILK2015 2:11: A nested enum is not yet supported by the compiler", "SILK2162 2:19: 'private' and 'public' cannot be combined")]
    public void VisibilityThatADeclarationCannotHave_IsReportedOnce(string declarations, params string[] expected)
        => AssertErrors($"{declarations}\nfunc Main() {{ F() }}", expected);

    /// <summary>Which visibility was meant is not known, so nothing is said about what is shown.</summary>
    [Theory]
    [InlineData("public private class A\npublic func F(): A = A()", "SILK2162 1:8: 'public' and 'private' cannot be combined")]
    [InlineData("protected class A { class B }\npublic func F(b: A.B) { }", "SILK2112 1:1: 'protected' applies only to members of a class")]
    [InlineData("private class A\npublic private func F(): A = A()", "SILK2162 2:8: 'public' and 'private' cannot be combined")]
    [InlineData("private class A\npublic private func F() = A()", "SILK2162 2:8: 'public' and 'private' cannot be combined")]
    [InlineData("private class A\nclass C { public private init(a: A) { } }", "SILK2162 2:18: 'public' and 'private' cannot be combined")]
    [InlineData("private class A\nclass C { public private let P: A = A() }", "SILK2162 2:18: 'public' and 'private' cannot be combined")]
    [InlineData("private class A\nclass C { public private let P = A() }", "SILK2162 2:18: 'public' and 'private' cannot be combined")]
    [InlineData("private class A\npublic private class C(let P: A) { class D { func F(): A = A() } }", "SILK2162 2:8: 'public' and 'private' cannot be combined")]
    public void TypeShownWithAnUnknownVisibility_IsNotReported(string declarations, string expected)
        => AssertErrors($"{declarations}\nfunc Main() {{ }}", expected);

    [Theory]
    [InlineData("private let", "SILK2109 1:15: 'private' does not apply to a local variable")]
    [InlineData("protected var", "SILK2109 1:15: 'protected' does not apply to a local variable")]
    [InlineData("const let", "SILK2109 1:15: 'const' does not apply to a local variable")]
    [InlineData("final let", "SILK2109 1:15: 'final' does not apply to a local variable")]
    [InlineData("mutating var", "SILK2061 1:15: 'mutating' applies only to struct members")]
    [InlineData("public public let", "SILK2109 1:15: 'public' does not apply to a local variable", "SILK2107 1:22: The modifier 'public' is repeated")]
    [InlineData("public private let", "SILK2109 1:15: 'public' does not apply to a local variable", "SILK2162 1:22: 'public' and 'private' cannot be combined")]
    public void ModifierOfALocal_IsAnError(string keyword, params string[] expected)
        => AssertErrors($"func Main() {{ {keyword} x = 1; Print(x) }}", expected);

    [Theory]
    [InlineData("private override func ToString(): String = \"\"", "SILK2163 2:1: 'ToString' must be 'public' like 'Any.ToString'")]
    [InlineData("override internal func GetHashCode() = 1", "SILK2163 2:10: 'GetHashCode' must be 'public' like 'Any.GetHashCode'")]
    [InlineData("protected override func ToString(): String = \"\"", "SILK2112 2:1: 'protected' applies only to members of a class")]
    [InlineData("private public override func ToString(): String = \"\"", "SILK2162 2:9: 'private' and 'public' cannot be combined")]
    public void OverrideInAStruct_IsPublicLikeWhatItOverrides(string method, string expected)
        => AssertErrors($"struct S {{\n{method} }}\nfunc Main() {{ S().ToString(); S().GetHashCode(); Print(S()) }}", expected);

    [Fact]
    public void PublicOverrideInAStruct_IsAccepted()
        => AssertNoDiagnostics("struct S { public override func ToString(): String = \"\" }\nfunc Main() { S().ToString() }");

    // ---- Where a member can be used ----

    private const string Members = """
        class C {
            private func F(): Int = 1
            private var P: Int = 1
            private class N { let V: Int = 1 }
            private struct T(let V: Int)
            var Q: Int = 1
                private set
            private init(n: Int) { }
            init() { }

        """;

    [Theory]
    [InlineData("func G(o: C): Int { o.P = o.F(); o.Q += 1; P++; Q = 1; return o.P + P + F() + C.N().V + N().V + C(1).Q }")]
    [InlineData("private func G(n: C.T = C.T(1), o: Int = F()): Int = n.V + o")]
    [InlineData("class Inner { func G(o: C) { o.F(); o.P = 1; o.Q++; let n: N = N(); let t: C.T = C.T(1); C(1) } }")]
    [InlineData("class Inner { struct Deep { func G(o: C) { o.F(); o.P = 1; o.Q++; N(); C(1) } } }")]
    public void PrivateMember_CanBeUsedInTheWholeBodyOfItsType(string member)
        => AssertNoDiagnostics($"{Members}{member} }}\nfunc Main() {{ }}");

    /// <summary>The default values of the primary constructor are part of the declaration (rule 4.5.2).</summary>
    [Fact]
    public void PrivateMember_CanBeUsedInTheHeaderOfItsType()
        => AssertNoDiagnostics(
            "class C(let A: Int = C.N().V) { private class N { let V: Int = 1 } }\nclass D(o: D, let A: Int = o.P) { private let P: Int = 1 }\nfunc Main() { }");

    [Theory]
    [InlineData("c.F()", "SILK2066 1:18: 'F' is private and cannot be used here")]
    [InlineData("c.F", "SILK2066 1:18: 'F' is private and cannot be used here")]
    [InlineData("C.F()", "SILK2066 1:18: 'F' is private and cannot be used here")]
    [InlineData("Print(c.P)", "SILK2066 1:24: 'P' is private and cannot be used here")]
    [InlineData("c.P()", "SILK2066 1:18: 'P' is private and cannot be used here")]
    [InlineData("c.P = 1", "SILK2066 1:18: 'P' is private and cannot be used here")]
    [InlineData("c.P += 1", "SILK2066 1:18: 'P' is private and cannot be used here")]
    [InlineData("c.P++", "SILK2066 1:18: 'P' is private and cannot be used here")]
    [InlineData("Int.TryParse(\"1\", &c.P)", "SILK2066 1:37: 'P' is private and cannot be used here")]
    [InlineData("C.N()", "SILK2066 1:18: 'N' is private and cannot be used here")]
    [InlineData("C.N().V", "SILK2066 1:18: 'N' is private and cannot be used here")]
    [InlineData("C.N", "SILK2066 1:18: 'N' is private and cannot be used here")]
    [InlineData("c.N", "SILK2066 1:18: 'N' is private and cannot be used here")]
    [InlineData("let n: C.N", "SILK2066 1:25: 'N' is private and cannot be used here")]
    [InlineData("let n: C.T = C.T(1)", "SILK2066 1:25: 'T' is private and cannot be used here", "SILK2066 1:31: 'T' is private and cannot be used here")]
    [InlineData("c.Q = 1", "SILK2085 1:18: Cannot assign to 'C.Q' because its setter is private")]
    [InlineData("c.Q *= 2", "SILK2085 1:18: Cannot assign to 'C.Q' because its setter is private")]
    [InlineData("--c.Q", "SILK2085 1:20: Cannot assign to 'C.Q' because its setter is private")]
    [InlineData("C(1)", "SILK2006 1:18: Too many arguments for 'C': it takes 0")]
    public void PrivateMember_CannotBeUsedElsewhere(string statement, params string[] expected)
        => AssertErrors($"func G(c: C) {{ {statement} }}\n{Members}}}\nfunc Main() {{ Print(C().Q) }}", expected);

    [Fact]
    public void EnclosingType_DoesNotSeeThePrivateMembersOfANestedOne()
        => AssertErrors(
            """
            class C {
                class N { private let V: Int = 1 }
                class M { func F(n: N): Int = n.V }
                func G(n: N): Int = n.V
            }
            func Main() { }
            """,
            "SILK2066 3:37: 'V' is private and cannot be used here",
            "SILK2066 4:27: 'V' is private and cannot be used here");

    [Fact]
    public void ProtectedMember_CanBeUsedOnlyInTheClass()
        => AssertErrors(
            """
            class C {
                protected func F(): Int = 1
                protected let P: Int = 1
                protected class N
                protected init(n: Int) { }
                var Q: Int = 1
                    protected set
                class M { func G(c: C): Int { c.Q = c.F(); C(1); C.N(); return c.P } }
            }
            func G(c: C) {
                c.F()
                c.P
                C.N()
                C(1)
                c.Q = 1
            }
            func Main() { }
            """,
            "SILK2066 11:7: 'F' is protected and cannot be used here",
            "SILK2066 12:7: 'P' is protected and cannot be used here",
            "SILK2066 13:7: 'N' is protected and cannot be used here",
            "SILK2066 14:5: 'C' is protected and cannot be used here",
            "SILK2085 15:7: Cannot assign to 'C.Q' because its setter is protected");

    [Fact]
    public void InternalMember_AndPrivateTopLevelDeclaration_CanBeUsedInTheWholeFile()
        => AssertNoDiagnostics(
            """
            private class C(internal var P: Int) {
                internal func F(): S = S(P)
                internal class N
            }
            private struct S(internal let V: Int)
            private func F(c: C): S { c.P = 1; C.N(); return c.F() }
            func Main() { Print(F(C(2)).V) }
            """);

    // ---- Candidates that are hidden ----

    [Theory]
    [InlineData("func F(x: Double) { }\nprivate func F(x: Int) { }", "C().F(1)")]
    [InlineData("init(x: Double) { }\ninit() { }\nprivate init(x: Int) { }", "C(1)")]
    public void HiddenCandidate_TakesNoPartInACall(string members, string call)
    {
        var program = AssertNoDiagnostics($"class C {{\n{members}\n}}\nfunc Main() {{ {call} }}");

        var statement = Assert.IsType<BoundExpressionStatement>(Assert.Single(MainOf(program).Statements));
        var function = Assert.IsType<BoundCallExpression>(statement.Expression).Function;
        Assert.Equal(TypeSymbol.Double, Assert.Single(function.Parameters).Type);
    }

    [Theory]
    // The error is about the ones that are visible.
    [InlineData("func F(x: String) { }\nprivate func F(x: Int) { }", "C().F(1)", "SILK2007 5:21: Argument for parameter 'x' of 'C.F': cannot convert type 'Int' to 'String'")]
    [InlineData("func F(x: String) { }\nfunc F(x: Bool) { }\nprivate func F(x: Int) { }", "C().F(1)",
        "SILK2055 6:19: No overload of 'C.F' accepts these arguments\n2:6: Candidate: C.F(x: String)\n3:6: Candidate: C.F(x: Bool)")]
    [InlineData("private func F(x: Bool) { }\nprotected func F(x: Int) { }", "C().F(1)", "SILK2066 5:19: 'F' is private and cannot be used here")]
    [InlineData("private init() { }", "C()", "SILK2066 4:15: 'C' is private and cannot be used here")]
    [InlineData("private init() { }", "C(1)", "SILK2066 4:15: 'C' is private and cannot be used here")]
    [InlineData("private init(x: Int) { }\nprotected init() { }", "C()", "SILK2066 5:15: 'C' is private and cannot be used here")]
    // Any has a method of the name that is visible.
    [InlineData("private func ToString(x: Int) { }", "C().ToString(1)", "SILK2006 4:28: Too many arguments for 'Any.ToString': it takes 0")]
    [InlineData("private func `init`(x: Int) { }", "C().init(1)", "SILK2066 4:19: 'init' is private and cannot be used here")]
    public void CallThatOnlyAHiddenCandidateFits_IsAnError(string members, string call, string expected)
        => AssertErrors($"class C {{\n{members}\n}}\nfunc Main() {{ {call} }}", expected);

    /// <summary>
    /// A use that means the second of two members with the same parameters, which has been reported, is not an error itself
    /// where the first one is hidden. The second one may have other parameter names, defaults or another return type.
    /// </summary>
    [Theory]
    [InlineData("func F(x: Int) { }", "C(\"\").F(1)")]
    [InlineData("func F(y: Int) { }", "C(\"\").F(y: 1)")]
    [InlineData("func F(y: Int = 1) { }", "C(\"\").F()")]
    [InlineData("func F(x: Int): Int = 1", "let n: Int = C(\"\").F(1)")]
    [InlineData("internal func F(x: Int) { }", "C(\"\").F(1)")]
    [InlineData("private func F(y: Int) { }\nfunc F(z: Int) { }\nprivate func F(a: Int) { }", "C(\"\").F(1)")]
    [InlineData("init(x: Int) { }", "C(1)")]
    [InlineData("init(y: Int) { }", "C(y: 1)")]
    [InlineData("init(y: Int = 1) { }", "C()")]
    [InlineData("private init(y: Int) { }\ninit(z: Int) { }\nprivate init(a: Int) { }", "C(1)")]
    [InlineData("protected init(x: Int) { }\ninit(y: Int) { }", "C(1)")]
    // In a subclass
    [InlineData("protected init(x: Int) { }", "Print(1)", "init() : super(1) { }")]
    [InlineData("protected func F(x: Int) { }", "Print(1)", "init() : super(\"\") { F(1); self.F(1); super.F(1) }")]
    [InlineData("open func F(x: Int) { }", "Print(1)", "init() : super(\"\") { }\noverride func F(x: Int) { }")]
    [InlineData("protected open func F(x: Int) { }", "Print(1)", "init() : super(\"\") { }\nprotected override func F(x: Int) { }")]
    public void UseOfADuplicateWhoseFirstDeclarationIsHidden_IsNotReported(string duplicates, string statement, string subclass = "init() : super(\"\") { }")
    {
        foreach (var other in new[] { "", "func F(s: String) { }" })
        {
            var (_, diagnostics, _) = Analyze($$"""
                open class C {
                init(s: String) { }
                private init(x: Int) { }
                private func F(x: Int) { }
                {{duplicates}}
                {{other}} }
                class D : C { {{subclass}} }
                func Main() { {{statement}} }
                """);

            Assert.NotEmpty(diagnostics);
            Assert.All(diagnostics, static diagnostic => Assert.Equal("SILK2054", diagnostic.Descriptor.Id));
        }
    }

    [Fact]
    public void OverrideOfADuplicateInAnInterface_IsNotReported()
        => AssertErrors(
            "interface I {\nprivate func F(x: Int): Int = 1\nfunc F(x: Int): Int }\nclass C : I { override func F(x: Int): Int = 2 }\nfunc Main() { C().F(1) }",
            "SILK2054 3:6: Function 'I.F(Int)' is already declared; overloads must differ in parameter types\n2:14: Previous declaration of 'I.F(x: Int)'");

    /// <summary>
    /// A duplicate that is hidden wherever the first one is changes nothing.
    /// </summary>
    [Theory]
    [InlineData("private init(x: Int) { }\nprivate init(y: Int) { }", "C(1)", "SILK2054", "SILK2007")]
    [InlineData("private func F(x: Int) { }\nprivate func F(y: Int) { }", "C(\"\").F(1)", "SILK2054", "SILK2007")]
    [InlineData("func F(x: Int) { }\nprivate func F(y: Int) { }", "C(\"\").F(true)", "SILK2054", "SILK2055")]
    public void DuplicateThatIsHiddenToo_LeavesTheErrorOfACall(string members, string call, params string[] ids)
    {
        var (_, diagnostics, _) = Analyze($"class C {{\ninit(s: String) {{ }}\nfunc F(s: String) {{ }}\n{members} }}\nfunc Main() {{ {call} }}");

        Assert.Equal(ids, diagnostics.Select(static diagnostic => diagnostic.Descriptor.Id));
    }

    [Fact]
    public void HiddenConstructor_LeavesTheFunctionOfTheName()
        => AssertErrors(
            "class C { private init(n: Int) { } }\nfunc C(s: String): Int = 1\nfunc Main() { C(\"\") + 1; C(1) }",
            "SILK2007 3:28: Argument for parameter 's' of 'C': cannot convert type 'Int' to 'String'");

    [Fact]
    public void SelfInit_SeesThePrivateConstructors()
        => AssertNoDiagnostics("class C { private init(n: Int) { }\ninit() : self(1) { } }\nfunc Main() { C() }");

    /// <summary>
    /// What a class inherits from a type that is reported, and a constructor that the parser abandoned,
    /// may be visible where the member that is known is not.
    /// </summary>
    [Fact]
    public void HiddenMemberOfAClassWithABaseType_IsNotReported()
        => AssertErrors(
            "class C : B() {\nprivate func F() { }\nprivate let P: Int = 1\nprivate class N }\nfunc G(c: C, n: C.N) { c.F(); c.P; C.N() }\nfunc Main() { }",
            "SILK2014 1:11: The type 'B' could not be found");

    [Fact]
    public void HiddenConstructorBesideAnAbandonedOne_IsNotReported()
        => AssertOnlySyntaxErrors("class C {\nprivate init(n: Int) { }\ninit( { }\n}\nfunc Main() { C(1) }");

    [Fact]
    public void Import_CannotNameAHiddenType()
        => AssertErrors(
            "namespace A\nimport A.C.N\nimport A.C.M.Deep as D\nclass C {\nprivate class N\nprotected class M { class Deep } }\nfunc Main() { N(); D() }",
            "SILK2066 2:12: 'N' is private and cannot be used here",
            "SILK2066 3:12: 'M' is protected and cannot be used here");

    // ---- Changes through a property ----

    [Fact]
    public void ChangeOfAStruct_NeedsASetterThatIsVisible()
        => AssertErrors(
            """
            struct P(var X: Int) { mutating func Up() { X += 1 } }
            struct Q(var Item: P)
            class C {
                var Item: P = P(1)
                    private set
                var Other: Q = Q(P(1))
                    protected set
                func F(c: C) { Item.X = 1; c.Item.Up(); c.Other.Item.X++ }
            }
            func G(c: C) {
                c.Item.X = 1
                c.Item.X++
                c.Item.Up()
                c.Other.Item.X = 1
                Print(c.Item.X)
            }
            func Main() { }
            """,
            "SILK2087 11:12: Cannot change 'X' because the setter of property 'Item' is private",
            "SILK2087 12:12: Cannot change 'X' because the setter of property 'Item' is private",
            "SILK2105 13:12: Cannot call 'mutating' method 'P.Up' because the setter of property 'Item' is private",
            "SILK2087 14:18: Cannot change 'X' because the setter of property 'Other' is protected");

    // ---- What a declaration shows ----

    [Theory]
    [InlineData("class A", "public func F(): A = A()", "1:18: 'F' is 'public' but shows the type 'A', which is 'internal'")]
    [InlineData("class A", "public func F() = A()", "1:13: 'F' is 'public' but shows the type 'A', which is 'internal'")]
    [InlineData("class A", "public func F(n: Int, a: A) { }", "1:26: 'F' is 'public' but shows the type 'A', which is 'internal'")]
    [InlineData("private class A", "func F(): A = A()", "1:11: 'F' is 'internal' but shows the type 'A', which is 'private'")]
    [InlineData("private struct A", "func F(a: A) { }", "1:11: 'F' is 'internal' but shows the type 'A', which is 'private'")]
    [InlineData("class A", "public class C(let P: A)", "1:23: 'C' is 'public' but shows the type 'A', which is 'internal'")]
    [InlineData("class A", "public class C(private let P: A)", "1:31: 'C' is 'public' but shows the type 'A', which is 'internal'")]
    [InlineData("class A", "public struct C(p: A)", "1:20: 'C' is 'public' but shows the type 'A', which is 'internal'")]
    [InlineData("class A", "public class C { init(a: A) { } }", "1:26: 'C' is 'public' but shows the type 'A', which is 'internal'")]
    [InlineData("class A", "public class C { let P: A = A() }", "1:25: 'P' is 'public' but shows the type 'A', which is 'internal'")]
    [InlineData("class A", "public class C { let P = A() }", "1:22: 'P' is 'public' but shows the type 'A', which is 'internal'")]
    [InlineData("class A", "public class C { func F(): A = A() }", "1:28: 'F' is 'public' but shows the type 'A', which is 'internal'")]
    [InlineData("class A", "public class C { protected func F(): A = A() }", "1:38: 'F' is 'protected' but shows the type 'A', which is 'internal'")]
    [InlineData("class A", "public class C { class N { func F(): A = A() } }", "1:38: 'F' is 'public' but shows the type 'A', which is 'internal'")]
    [InlineData("class A", "public class C { protected class N { func F(): A = A() } }", "1:48: 'F' is 'public' but shows the type 'A', which is 'internal'")]
    [InlineData("", "public class C { protected class N\ninternal func F(): N = N() }", "2:20: 'F' is 'internal' but shows the type 'N', which is 'protected'")]
    [InlineData("", "class C { protected class N\nfunc F(): N = N() }", "2:11: 'F' is 'public' but shows the type 'N', which is 'protected'")]
    [InlineData("", "class C { private class N\nprotected func F(): N = N() }", "2:21: 'F' is 'protected' but shows the type 'N', which is 'private'")]
    [InlineData("", "class C(let P: C.N) { private class N }", "1:16: 'C' is 'public' but shows the type 'N', which is 'private'")]
    // What limits a nested type may be a type around it.
    [InlineData("class A { class B }", "public func F(b: A.B) { }", "1:18: 'F' is 'public' but shows the type 'A', which is 'internal'")]
    [InlineData("", "class C { class M { private class N\nclass K { func F(): N = N() } } }", "2:21: 'F' is 'public' but shows the type 'N', which is 'private'")]
    [InlineData("", "public class A { private class N { class M }\nfunc F(): A.N.M = A.N.M() }", "2:11: 'F' is 'public' but shows the type 'N', which is 'private'")]
    // A subclass of W, which may be anywhere, sees Z but not P.
    [InlineData("", "public class A { protected class P\nclass W { protected func Z(): P = P() } }", "2:31: 'Z' is 'protected' but shows the type 'P', which is 'protected'")]
    public void TypeThatIsLessVisible_IsAnError(string type, string declaration, string expected)
        => AssertErrors($"{declaration}\n{type}\nfunc Main() {{ }}", $"SILK2160 {expected}");

    [Theory]
    [InlineData("class A\nfunc F(): A = A()")]
    [InlineData("class A\nclass C(let P: A) { func F() = P }")]
    [InlineData("class A\npublic class C { internal func F(): A = A()\nprivate let P: A = A() }")]
    [InlineData("class A\npublic class C { private class N { func F(): A = A() }\ninternal class M(let P: A) }")]
    [InlineData("private class A\nprivate func F(a: A): A = a")]
    [InlineData("private class A\nprivate class C(let P: A) { func F(): A = P }")]
    [InlineData("private class A\npublic class C { private func F(): A = A() }")]
    [InlineData("public class C { protected class N\nprotected func F(): N = N()\nprivate func G(): N = F()\nprivate class M { func F(): N = N() } }")]
    [InlineData("public class C { private class N\nprivate func F(): N = N()\nprivate class M(let P: N)\nclass K { private func F(): N = N() } }")]
    [InlineData("public class C { func F(): C = self\nprotected class N { func F(): N = self } }")]
    [InlineData("public class C(let P: System.Version) { func F(): String = \"\" }")]
    public void TypeThatIsVisibleWhereTheDeclarationIs_IsAccepted(string declarations)
        => AssertNoDiagnostics($"{declarations}\nfunc Main() {{ }}");

    [Fact]
    public void InferredType_IsReportedOnce_AlsoWhenAnOverloadIsTriedFirst()
        => AssertErrors(
            "class A\nfunc Main() { G(true ? F() : F()); C().P }\nfunc G(a: A) { }\nfunc G(n: Int) { }\npublic func F() = A()\npublic class C { let P = F() }",
            "SILK2160 5:13: 'F' is 'public' but shows the type 'A', which is 'internal'",
            "SILK2160 6:22: 'P' is 'public' but shows the type 'A', which is 'internal'");
}

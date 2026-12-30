using Silk.Compiler.Analysis;
using Silk.Compiler.Lowering;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The properties of a class that override one of a base class, and the <c>open</c> and <c>abstract</c> ones that allow it.
/// </summary>
public sealed class BinderPropertyOverrideTests
{
    private const string Main = "\nfunc Main() { }";
    private const string Returns = "an override returns the same type or a reference type that is a subtype of it";

    [Theory]
    [InlineData("open let P: Int = 1", "override let P: Int = 2")]
    [InlineData("open let P: Int = 1", "final override let P: Int = 2")]
    [InlineData("open let P: Int = 1", "public override let P: Int = 2")]
    [InlineData("open let P: Int = 1", "override let P = 2")]
    [InlineData("open let P = 1", "override let P = 2")]
    [InlineData("open let P: Int = 1", "override var P: Int get() = 2")]
    [InlineData("open let P: Int = 1", "override var P: Int = 2")]
    [InlineData("open let P: Int = 1", "abstract override var P: Int")]
    [InlineData("open let P: Int = 1", "final override var P: Int = 2\nprivate set")]
    [InlineData("open let P: Int = 1", "override var P: Int = 2\nprotected set")]
    [InlineData("open var P: Int get() = 1", "override let P: Int = 2")]
    [InlineData("open var P: Int = 1", "override var P: Int = 2")]
    [InlineData("open var P: Int = 1", "override var P: Int get() = 2 set(v) { }")]
    [InlineData("open var P: Int = 1\nprotected set", "override var P: Int = 2")]
    [InlineData("open var P: Int = 1\nprotected set", "override var P: Int = 2\nprotected set")]
    [InlineData("protected open var P: Int = 1", "override var P: Int = 2")]
    [InlineData("abstract let P: Int", "override let P: Int = 2")]
    [InlineData("abstract let P: Int", "override let P: Int; init { P = 1 }")]
    [InlineData("abstract let P: Int\nget", "override let P: Int = 2")]
    [InlineData("abstract var P: Int", "override var P: Int = 2")]
    [InlineData("abstract var P: Int\nget\nset", "override var P: Int = 2")]
    [InlineData("abstract var P: Int\nprotected set", "override var P: Int = 2")]
    [InlineData("open var P: A get() = self", "override var P: B get() = self")]
    [InlineData("open var P: Any get() = 1", "override let P: String = \"\"")]
    [InlineData("open var P: Any get() = 1", "override let P = \"\"")]
    [InlineData("internal open let P: Hidden = Hidden()", "override let P: Hidden = Hidden()")]
    [InlineData("internal open let P: Hidden = Hidden()", "override let P = Hidden()")]
    [InlineData("private let P: Int = 1", "let P: String = \"\"")]
    [InlineData("private let P: Int = 1", "open let P: String = \"\"")]
    public void PropertyThatFits_IsAllowed(string inBase, string inSubclass)
        => AssertNoDiagnostics($"public abstract class A {{\n{inBase} }}; public abstract class B : A() {{\n{inSubclass} }}; class Hidden{Main}");

    [Theory]
    [InlineData("open let P: Int = 1", "let P: Int = 2", "SILK2122 3:5: 'P' must be marked 'override' because it overrides 'A.P'\n2:10: 'A.P' is declared here")]
    [InlineData("abstract let P: Int", "let P: Int = 2", "SILK2122 3:5: 'P' must be marked 'override' because it overrides 'A.P'\n2:14: 'A.P' is declared here")]
    [InlineData("let P: Int = 1", "override let P: Int = 2", "SILK2196 3:14: Cannot override 'A.P' because it is not 'open'\n2:5: 'A.P' is declared here")]
    [InlineData("private let P: Int = 1", "override let P: Int = 2", "SILK2066 3:14: 'P' is private and cannot be used here\n2:13: 'A.P' is declared here")]
    [InlineData("func P() { }", "override let P: Int = 2", "SILK2129 3:14: 'P' would hide the inherited method 'A.P'\n2:6: 'A.P' is declared here")]
    [InlineData("class P", "override let P: Int = 2", "SILK2129 3:14: 'P' would hide the inherited type 'A.P'\n2:7: 'A.P' is declared here")]
    [InlineData("", "override let P: Int = 2", "SILK2124 3:14: 'P' overrides nothing; no base type of 'B' has a member named 'P'")]
    [InlineData("open var P: Int = 1", "override let P: Int = 2", "SILK2211 3:14: Property 'P' must be declared with 'var' because 'A.P' has a setter\n2:10: 'A.P' is declared here")]
    [InlineData("open var P: Int = 1", "override var P: Int get() = 2", "SILK2211 3:14: Property 'P' must have a setter because 'A.P' has one\n2:10: 'A.P' is declared here")]
    [InlineData("abstract var P: Int", "abstract override let P: Int", "SILK2211 3:23: Property 'P' must be declared with 'var' because 'A.P' has a setter\n2:14: 'A.P' is declared here")]
    [InlineData("open let P: Int = 1", "override let P: Long = 2L", $"SILK2126 3:17: 'P' returns 'Long', but 'A.P' returns 'Int'; {Returns}\n2:10: 'A.P' is declared here")]
    [InlineData("open let P: Any = 1", "override let P: Int = 2", $"SILK2126 3:17: 'P' returns 'Int', but 'A.P' returns 'Any'; {Returns}\n2:10: 'A.P' is declared here")]
    [InlineData("open let P: Double = 1.0", "override let P = 2", "SILK2126 3:14: 'P' returns 'Int', but 'A.P' returns 'Double'; an override returns the same type or a reference type that is a subtype of it\n2:10: 'A.P' is declared here")]
    [InlineData("open let P = 1.0", "override let P = 2", "SILK2126 3:14: 'P' returns 'Int', but 'A.P' returns 'Double'; an override returns the same type or a reference type that is a subtype of it\n2:10: 'A.P' is declared here")]
    [InlineData("open let P = 1.0", "override let P: Int = 2", $"SILK2126 3:17: 'P' returns 'Int', but 'A.P' returns 'Double'; {Returns}\n2:10: 'A.P' is declared here")]
    [InlineData("abstract var P: A", "abstract override var P: B", "SILK2126 3:26: 'P' returns 'B', but 'A.P' returns 'A'; a property with a setter has the same type\n2:14: 'A.P' is declared here")]
    [InlineData("abstract let P: A", "abstract override var P: B", "SILK2126 3:26: 'P' returns 'B', but 'A.P' returns 'A'; a property with a setter has the same type\n2:14: 'A.P' is declared here")]
    [InlineData("open var P: Any = 1", "override var P = \"\"", "SILK2126 3:14: 'P' returns 'String', but 'A.P' returns 'Any'; a property with a setter has the same type\n2:10: 'A.P' is declared here")]
    [InlineData("open var P = 1", "override var P = \"\"", "SILK2126 3:14: 'P' returns 'String', but 'A.P' returns 'Int'; a property with a setter has the same type\n2:10: 'A.P' is declared here")]
    [InlineData("protected open let P: Int = 1", "public override let P: Int = 2", "SILK2163 3:1: 'P' must be 'protected' like 'A.P'\n2:20: 'A.P' is declared here")]
    [InlineData("open let P: Int = 1", "private override let P: Int = 2", "SILK2163 3:1: 'P' must be 'public' like 'A.P'\n2:10: 'A.P' is declared here")]
    [InlineData("open var P: Int = 1", "override var P: Int = 2\nprotected set", "SILK2213 4:1: The setter of 'P' must be 'public' like that of 'A.P'; remove 'protected'\n2:10: 'A.P' is declared here")]
    [InlineData("open var P: Int = 1\nprotected set", "override var P: Int = 2\nprivate set", "SILK2213 5:1: The setter of 'P' must be 'protected' like that of 'A.P'\n2:10: 'A.P' is declared here")]
    [InlineData("open var P: Int = 1\nprotected set", "override var P: Int = 2\npublic set", "SILK2161 5:1: The setter of 'P' must be less visible than the property, which is 'public', or have no visibility of its own; remove 'public'")]
    [InlineData("protected open var P: Int = 1", "override var P: Int = 2\ninternal set", "SILK2161 4:1: The setter of 'P' must be less visible than the property, which is 'protected', or have no visibility of its own; remove 'internal'")]
    [InlineData("open let P: Int = 1", "override var P: Int = 2\nprivate set", "SILK2212 4:1: 'override' property 'P' cannot have a 'private' setter")]
    [InlineData("open let P: Int = 1", "abstract override var P: Int\nprivate set", "SILK2212 4:1: 'abstract' property 'P' cannot have a 'private' setter")]
    [InlineData("open let P: Unknown = 1", "override let P: Int = 2", "SILK2014 2:13: The type 'Unknown' could not be found")]
    [InlineData("open let P: Int = 1", "override let P: Unknown = 2", "SILK2014 3:17: The type 'Unknown' could not be found")]
    public void OverrideThatDoesNotFit_IsReportedOnce(string inBase, string inSubclass, string error)
        => AssertErrors($"abstract class A {{\n{inBase} }}; abstract class B : A() {{\n{inSubclass} }}{Main}", error);

    /// <summary>
    /// A property of the primary constructor overrides one like any other, and its type is written in the header.
    /// </summary>
    [Theory]
    [InlineData("open let P: Int = 1", "override let P: Int")]
    [InlineData("abstract let P: Int", "final override var P: Int")]
    [InlineData("open let P: Any = 1", "override let P: String")]
    [InlineData("let P: Int = 1", "override let P: Int", "SILK2196 3:14: Cannot override 'A.P' because it is not 'open'\n2:5: 'A.P' is declared here")]
    [InlineData("open let P: Int = 1", "let P: Int", "SILK2122 3:5: 'P' must be marked 'override' because it overrides 'A.P'\n2:10: 'A.P' is declared here")]
    [InlineData("open var P: Int = 1", "override let P: Int", "SILK2211 3:14: Property 'P' must be declared with 'var' because 'A.P' has a setter\n2:10: 'A.P' is declared here")]
    [InlineData("open var P: Any = 1", "override var P: String", "SILK2126 3:17: 'P' returns 'String', but 'A.P' returns 'Any'; a property with a setter has the same type\n2:10: 'A.P' is declared here")]
    [InlineData("open let P: Int = 1", "internal override let P: Int", "SILK2163 3:1: 'P' must be 'public' like 'A.P'\n2:10: 'A.P' is declared here")]
    [InlineData("", "override let P: Int", "SILK2124 3:14: 'P' overrides nothing; no base type of 'B' has a member named 'P'")]
    public void PropertyOfThePrimaryConstructor_CanOverride(string inBase, string parameter, params string[] errors)
        => AssertErrors($"abstract class A {{\n{inBase} }}; open class B(\n{parameter}) : A(){Main}", errors);

    [Theory]
    [InlineData("abstract let P: Int = 1", "SILK2194 2:1: Abstract member 'P' cannot have an initializer")]
    [InlineData("abstract let P = 1", "SILK2194 2:1: Abstract member 'P' cannot have an initializer")]
    [InlineData("abstract var P: Int get() = 1", "SILK2194 2:1: Abstract member 'P' cannot have a body")]
    [InlineData("abstract let P: Int get() = 1", "SILK2194 2:1: Abstract member 'P' cannot have a body")]
    [InlineData("abstract var P: Int get() = field set(v) { field = v }", "SILK2194 2:1: Abstract member 'P' cannot have a body")]
    [InlineData("abstract var P: Int = 1 get() = 2", "SILK2194 2:1: Abstract member 'P' cannot have a body", "SILK2194 2:1: Abstract member 'P' cannot have an initializer")]
    [InlineData("abstract let P", "SILK2130 2:14: Property 'P' must have a type annotation because it has no initializer")]
    [InlineData("abstract let P: Unit", "SILK2133 2:14: Property 'P' cannot have type 'Unit'")]
    [InlineData("abstract let P: Int\nset", "SILK2135 3:1: A 'let' property cannot have a setter; declare 'P' with 'var'")]
    [InlineData("abstract let P: Int\nprivate set", "SILK2135 3:9: A 'let' property cannot have a setter; declare 'P' with 'var'")]
    [InlineData("abstract var P: Int\nprivate set", "SILK2212 3:1: 'abstract' property 'P' cannot have a 'private' setter")]
    [InlineData("open var P: Int = 1\nprivate set", "SILK2212 3:1: 'open' property 'P' cannot have a 'private' setter")]
    [InlineData("protected open var P: Int = 1\nprivate set", "SILK2212 3:1: 'open' property 'P' cannot have a 'private' setter")]
    [InlineData("open let P: Int = 1\nprivate set", "SILK2135 3:9: A 'let' property cannot have a setter; declare 'P' with 'var'")]
    [InlineData("private open var P: Int = 1\nprivate set", "SILK2161 3:1: The setter of 'P' cannot be less visible than the property, which is 'private'; remove 'private'", "SILK2162 2:9: 'private' and 'open' cannot be combined")]
    [InlineData("abstract final var P: Int", "SILK2162 2:10: 'abstract' and 'final' cannot be combined")]
    public void OpenOrAbstractPropertyWithAWrongPart_IsReportedOnce(string property, params string[] errors)
        => AssertErrors($"abstract class A {{\n{property}\nfunc F(a: A) {{ a.P }} }}{Main}", errors);

    /// <summary>
    /// A modifier that applies only in a class has no other effect elsewhere.
    /// </summary>
    [Theory]
    [InlineData("abstract let P: Int = 1", "'abstract'")]
    [InlineData("abstract var P: Int get() = 1", "'abstract'")]
    [InlineData("open var P: Int = 1\nprivate set", "'open'")]
    public void OpenOrAbstractPropertyOutsideAClass_IsReportedOnce(string property, string modifier)
    {
        AssertErrors($"struct S {{\n{property}\n}}{Main}", $"SILK2109 2:1: {modifier} does not apply to a property");
        AssertErrors($"{property}{Main}", $"SILK2109 1:1: {modifier} does not apply to a property");
    }

    /// <summary>
    /// The <c>private</c> setter is the mistake, so what overrides it is as visible as it says.
    /// </summary>
    [Theory]
    [InlineData("override var P: Int = 2", "B().P = 3")]
    [InlineData("override var P: Int = 2\ninternal set", "B().P = 3")]
    [InlineData("override let P: Int = 2", "B().P")]
    public void OverrideOfAPropertyWithAPrivateSetter_IsNotReported(string member, string use)
        => AssertErrors(
            $"open class A {{\nopen var P: Int = 1\nprivate set\n}}\nclass B : A() {{\n{member}\n}}\nfunc Main() {{ {use} }}",
            "SILK2212 3:1: 'open' property 'P' cannot have a 'private' setter");

    /// <summary>
    /// An abstract property has no backing field that construction code could assign.
    /// </summary>
    [Theory]
    [InlineData("abstract class A {\nabstract let P: Int; init {\nP = 1 } }", 1)]
    [InlineData("abstract class A {\nabstract let P: Int; init {\nself.P = 1 } }", 6)]
    [InlineData("abstract class A {\nabstract let P: Int; init() {\nP = 1 } }", 1)]
    [InlineData("abstract class A : B() {\nabstract override let P: Int; init {\nP = 1 } }", 1)]
    public void AssignmentOfAnAbstractLetInConstructionCode_IsAnError(string type, int column)
        => AssertErrors(
            $"{type}\nopen class B {{ open let P: Int = 1 }}{Main}",
            $"SILK2022 3:{column}: Cannot assign to 'P' because it is declared with 'let'; declare it with 'var' to allow changes");

    [Fact]
    public void AbstractProperty_HasAccessorsWithoutBodies_AndNoBackingField()
    {
        var program = AssertNoDiagnostics("abstract class A {\nabstract let P: Int\nabstract var Q: Int\nprotected set\n}" + Main);

        var properties = Assert.Single(program.Types).Symbol.Properties;
        Assert.Equal([(false, false), (true, false)], properties.Select(static property => (property.HasSetter, property.HasBackingField)));
        Assert.Equal(["get_P", "get_Q", "set_Q", "Main"], program.Functions.Select(static function => function.Symbol.Name));
        Assert.All(program.Functions.SkipLast(1), static accessor => Assert.Null(accessor.Body));
    }

    /// <summary>
    /// The list has the abstract members of each class in source order, methods and properties together.
    /// </summary>
    [Fact]
    public void ClassThatLeavesOutAbstractMembers_IsReportedAtItsName()
        => AssertErrors(
            """
            class B : A()
            abstract class A {
                abstract func F()
                abstract let P: Int
                abstract func G()
                abstract var Q: A
                abstract let R: Int
                abstract let Wrong: Unknown
            }
            abstract class M : A() { override let P: Int = 1
                abstract override var Q: A }
            class N : M() { override let R: Int = 1
                override func F() { } }
            class O : M() { override var Q: A get() = self set(v) { }
                override func F() { }
                override func G() { }
                override let R: Int = 1 }
            func Main() { O().P }
            """,
            "SILK2198 1:7: 'B' does not implement 'A.F()', 'A.P: Int', 'A.G()', 'A.Q: A' and 'A.R: Int'",
            "SILK2014 8:25: The type 'Unknown' could not be found",
            "SILK2198 12:7: 'N' does not implement 'A.G()' and 'M.Q: A'");

    /// <summary>
    /// Another error of the class explains why the abstract property is not overridden.
    /// </summary>
    [Theory]
    [InlineData("let P: Int = 1", "SILK2122 2:21: 'P' must be marked 'override' because it overrides 'A.P'\n1:33: 'A.P' is declared here")]
    [InlineData("override func P() { }", "SILK2129 2:31: 'P' would hide the inherited property 'A.P'\n1:33: 'A.P' is declared here")]
    [InlineData("override let P: Long = 1L", $"SILK2126 2:33: 'P' returns 'Long', but 'A.P' returns 'Int'; {Returns}\n1:33: 'A.P' is declared here")]
    public void AbstractProperty_IsNotReportedAsMissingAfterItsCause(string member, string error)
        => AssertErrors($"abstract class A {{ abstract let P: Int }}\nclass B : A() {{ {member} }}{Main}", error);

    [Fact]
    public void OverridingParameterWithoutLetOrVar_ExplainsTheMissingProperty()
        => AssertErrors(
            "abstract class A { abstract let P: Int }\nclass B(override P: Int) : A()" + Main,
            "SILK2109 2:9: 'override' does not apply to a constructor parameter without 'let' or 'var'");

    [Fact]
    public void FinalOverride_CannotBeOverridden_ButAnotherOverrideCan()
        => AssertErrors(
            """
            open class A { open let P: Int = 1
            open let Q: Int = 1 }
            open class B : A() { final override let P: Int = 2
            override let Q: Int = 2 }
            class C : B() { override let P: Int = 3
            override let Q: Int = 3 }
            func Main() { C().P }
            """,
            "SILK2196 5:30: Cannot override 'B.P' because it is marked 'final'\n3:41: 'B.P' is declared here");

    /// <summary>
    /// A setter that an override adds belongs to the subclass, and one that is overridden keeps its visibility.
    /// </summary>
    [Fact]
    public void Setter_CanBeUsedOnlyWhereItIsDeclaredAndVisible()
        => AssertErrors(
            """
            open class A {
                open let Added: Int = 1
                open var Kept: Int = 1
                    protected set
                func Use(b: B) { b.Kept = 2; b.Kept++ }
            }
            class B : A() {
                override var Added: Int = 2
                override var Kept: Int = 2
                func Use() { Kept = 3; self.Kept += 1; Added = 3 }
            }
            func Main() {
                let b = B()
                let a: A = b
                b.Added = 4
                a.Added = 5
                b.Kept = 6
                a.Kept = 7
            }
            """,
            "SILK2022 16:7: Cannot assign to 'Added' because it is declared with 'let'; declare it with 'var' to allow changes",
            "SILK2085 17:7: Cannot assign to 'B.Kept' because its setter is protected",
            "SILK2085 18:7: Cannot assign to 'A.Kept' because its setter is protected");

    /// <summary>
    /// The code in a base class cannot use the override itself, only what it overrides.
    /// </summary>
    [Fact]
    public void ProtectedOverride_IsUsedThroughThePropertyThatTheCodeCanUse()
        => AssertErrors(
            "open class A { protected open var P: Int = 1\nfunc Use(b: B) { b.P = b.P + 1 } }\nclass B : A() { override var P: Int = 2 }\nfunc Main() { B().P }",
            "SILK2066 4:19: 'P' is protected and cannot be used here");

    [Fact]
    public void OverrideThatShowsALessVisibleType_IsReportedWithTheVisibilityItInherits()
        => AssertErrors(
            "public open class A { protected open var P: Any get() = 1\nprotected open var Q: Any get() = 1 }\npublic class B : A() { override let P: Hidden = Hidden()\noverride let Q = Hidden() }\nclass Hidden" + Main,
            "SILK2160 3:40: 'P' is 'protected' but shows the type 'Hidden', which is 'internal'",
            "SILK2160 4:14: 'Q' is 'protected' but shows the type 'Hidden', which is 'internal'");

    /// <summary>
    /// The initializer of either property may use the other one.
    /// </summary>
    [Fact]
    public void OverrideAndOverriddenProperty_CanBeInferredFromEachOther()
        => AssertErrors(
            """
            open class A { open let P = B().P.Length }
            class B : A() { override let P = "a" }
            open class C { open let P = D().P }
            class D : C() { override let P = C().P }
            """ + Main,
            $"SILK2126 2:30: 'P' returns 'String', but 'A.P' returns 'Int'; {Returns}\n1:25: 'A.P' is declared here",
            "SILK2131 3:25: The type of 'P' cannot be inferred because its initializer depends on it; add a type annotation\n3:33: 'P' uses 'P' here",
            "SILK2131 4:30: The type of 'P' cannot be inferred because its initializer depends on it; add a type annotation\n4:38: 'P' uses 'P' here");

    [Fact]
    public void OverrideBelowAWrongOne_IsComparedWithTheFirstProperty()
        => AssertErrors(
            "open class A { open let P: Int = 1 }\nopen class B : A() { override let P: String = \"\" }\nclass C : B() { override let P: Int = 2 }" + Main,
            $"SILK2126 2:38: 'P' returns 'String', but 'A.P' returns 'Int'; {Returns}\n1:25: 'A.P' is declared here");

    /// <summary>
    /// A property whose own declaration is reported is not compared with an override below it, which is compared with the
    /// property that the reported one would have overridden.
    /// </summary>
    [Theory]
    [InlineData("open let P: Int = 1", "let P: String = \"\"", "SILK2122 3:5: 'P' would hide 'A.P'; give it another name\n2:10: 'A.P' is declared here")]
    [InlineData("open let P = 1", "let P = \"\"", "SILK2122 3:5: 'P' must be marked 'override' because it overrides 'A.P'\n2:10: 'A.P' is declared here")]
    [InlineData("open let P: Int = 1", "var P: Int = 2", "SILK2122 3:5: 'P' must be marked 'override' because it overrides 'A.P'\n2:10: 'A.P' is declared here")]
    [InlineData("open let P: Int = 1", "final let P: Int = 2", "SILK2122 3:11: 'P' must be marked 'override' because it overrides 'A.P'\n2:10: 'A.P' is declared here")]
    [InlineData("abstract let P: Int", "abstract let P: String", "SILK2122 3:14: 'P' must be marked 'override' because it overrides 'A.P'\n2:14: 'A.P' is declared here")]
    [InlineData("open let P: Int = 1", "override var P: String = \"\"", "SILK2126 3:17: 'P' returns 'String', but 'A.P' returns 'Int'; a property with a setter has the same type\n2:10: 'A.P' is declared here")]
    [InlineData("open let P: Int = 1", "private override var P: Int = 2", "SILK2163 3:1: 'P' must be 'public' like 'A.P'\n2:10: 'A.P' is declared here")]
    [InlineData("let P: Int = 1", "override let P: String = \"\"", "SILK2196 3:14: Cannot override 'A.P' because it is not 'open'\n2:5: 'A.P' is declared here")]
    [InlineData("let P: Int = 1", "let P: Int = 1", "SILK2129 3:5: 'P' would hide the inherited property 'A.P'\n2:5: 'A.P' is declared here")]
    [InlineData("let P: Int = 1", "open var P: Int = 1", "SILK2129 3:10: 'P' would hide the inherited property 'A.P'\n2:5: 'A.P' is declared here")]
    [InlineData("", "override let P: String = \"\"", "SILK2124 3:14: 'P' overrides nothing; no base type of 'B' has a member named 'P'")]
    public void OverrideBelowAPropertyWithAnError_IsNotReported(string inBase, string inMiddle, string error)
    {
        AssertErrors($"abstract class A {{\n{inBase} }}; abstract class B : A() {{\n{inMiddle} }}; class C : B() {{ override let P: Int = 3 }}{Main}", error);

        // Neither is one further down, also where the type is inferred.
        AssertErrors(
            $"abstract class A {{\n{inBase} }}; abstract class B : A() {{\n{inMiddle} }}; open class C : B() {{ override let P: Int = 3 }}; class D : C() {{ override let P = 4 }}{Main}",
            error);
    }

    /// <summary>
    /// An override that does not fit the first property either is not reported before the one in the middle is right.
    /// </summary>
    [Theory]
    [InlineData("let P: Int = 2", "SILK2122 3:26: 'P' must be marked 'override' because it overrides 'A.P'")]
    [InlineData("override let P: Int = 2", "SILK2211 3:35: Property 'P' must be declared with 'var' because 'A.P' has a setter")]
    [InlineData("override var P: Int = 2\ninternal set", "SILK2213 4:1: The setter of 'P' must be 'protected' like that of 'A.P'")]
    public void WrongOverrideBelowAPropertyWithAnError_IsNotReported(string inMiddle, string error)
        => AssertErrors(
            $"open class A {{ open var P: Int = 1\nprotected set }}\nopen class B : A() {{ {inMiddle} }}\nclass C : B() {{ override let P: Int = 3 }}\nclass D : B() {{ override var P: Int = 3\ninternal set }}\nclass E : B() {{ override var P: String = \"\" }}{Main}",
            $"{error}\n1:25: 'A.P' is declared here");

    /// <summary>
    /// Only the first of two properties without <c>override</c> is reported.
    /// </summary>
    [Theory]
    [InlineData("let P: String = \"\"", "would hide 'A.P'; give it another name")]
    [InlineData("final let P: Int = 2", "must be marked 'override' because it overrides 'A.P'")]
    public void PropertyWithoutOverrideBelowAnother_IsNotReported(string inMiddle, string error)
        => AssertErrors(
            $"open class A {{ open let P: Int = 1 }}\nopen class B : A() {{\n{inMiddle} }}\nclass C : B() {{ let P: Int = 3 }}{Main}",
            $"SILK2122 3:{inMiddle.IndexOf('P', StringComparison.Ordinal) + 1}: 'P' {error}\n1:25: 'A.P' is declared here");

    /// <summary>
    /// The visibility of a setter does not come from the property in the middle, neither further down nor at a use.
    /// </summary>
    [Theory]
    [InlineData("open let P: Int = 1", "var P: Int = 2\ninternal set", "SILK2122 4:5: 'P' must be marked 'override' because it overrides 'A.P'")]
    [InlineData("open var P: Int = 1\nprotected set", "let P: Int = 2", "SILK2122 5:5: 'P' must be marked 'override' because it overrides 'A.P'")]
    [InlineData("open var P: Int = 1\nprotected set", "override let P: Int = 2", "SILK2211 5:14: Property 'P' must be declared with 'var' because 'A.P' has a setter")]
    [InlineData("", "override var P: Int = 2\ninternal set", "SILK2124 4:14: 'P' overrides nothing; no base type of 'B' has a member named 'P'")]
    public void SettersBelowAPropertyWithAnError_AreNotReported(string inBase, string inMiddle, string error)
    {
        var usesFirst = inBase.Contains("var", StringComparison.Ordinal);
        AssertErrors(
            $"open class A {{ {(usesFirst ? "func G(c: C) { c.P = 2 }" : "")}\n{inBase} }}\nopen class B : A() {{\n{inMiddle} }}\nopen class C : B() {{ override var P: Int = 3\nprotected set }}\nclass D : C() {{ override var P: Int = 4\nprotected set }}{Main}",
            inBase.Length == 0 ? error : $"{error}\n2:10: 'A.P' is declared here");
    }

    /// <summary>
    /// The name of the property in the middle is the mistake, or hides why it has another one.
    /// </summary>
    [Theory]
    [InlineData("open let X: Int = 1", "P", "open let P: String = \"\"", "SILK2102 2:31: A member cannot have the name of its type, 'P'")]
    [InlineData("let P: Int = 1", "B", "open let P: String = \"\"; func P(): Int = 1", "SILK2003 2:52: A symbol named 'P' is already defined in this scope")]
    [InlineData("open let X: Int = 1", "B", "func P(): Int = 1; open let P: String = \"\"", "SILK2003 2:50: A symbol named 'P' is already defined in this scope")]
    public void OverrideBelowAPropertyWithAnErrorInItsName_IsNotReported(string inBase, string middle, string inMiddle, string error)
        => AssertErrors(
            $"open class A {{ {inBase} }}\nopen class {middle} : A() {{ {inMiddle} }}\nclass C : {middle}() {{ override let P: Int = 1 }}{Main}",
            error);

    /// <summary>
    /// The first property may be one of .NET.
    /// </summary>
    [Fact]
    public void OverrideBelowAPropertyThatShouldOverrideOneOfDotNet_IsNotReported()
        => AssertErrors(
            "open class B : System.IO.StringWriter() { let Encoding: Int = 1 }\nclass C : B() { override let Encoding: System.Text.Encoding = System.Text.Encoding.UTF8 }\nclass D : B() { let Encoding: Int = 1 }" + Main,
            "SILK2122 1:47: 'Encoding' would hide 'StringWriter.Encoding'; give it another name");

    /// <summary>
    /// Which members the class inherits, or which setter the property has, is not known.
    /// </summary>
    [Fact]
    public void OverrideInAClassWithAnUnknownBaseClass_IsNotReported()
        => AssertErrors(
            "class A : Missing() { override let P: Int = 1\noverride var Q: Int = 1\nprivate set }" + Main,
            "SILK2014 1:11: The type 'Missing' could not be found");

    [Theory]
    [InlineData("open var P: Int = 1", "override var P: Int\nget() = 1\n@Inline set(v) { }")]
    [InlineData("open var P: Int\nget() = 1\n@Inline set(v) { }", "override let P: Int = 2")]
    public void OverrideWithABrokenAccessor_IsNotReportedForItsSetter(string inBase, string inSubclass)
        => AssertOnlySyntaxErrors($"open class A {{\n{inBase}\n}}\nclass B : A() {{\n{inSubclass}\n}}{Main}");

    [Theory]
    [InlineData("private open let P: Int = 1", "SILK2162 1:28: 'private' and 'open' cannot be combined")]
    [InlineData("private abstract let P: Int", "SILK2162 1:28: 'private' and 'abstract' cannot be combined")]
    public void OverrideOfAPrivatePropertyThatIsMeantToBeOverridden_IsNotReported(string property, string error)
        => AssertErrors($"abstract class A {{ {property} }}\nclass B : A() {{ override let P: Int = 2 }}{Main}", error);

    /// <summary>
    /// A property that its class never assigns may be meant to be abstract, so only that is reported, also where a subclass
    /// overrides it.
    /// </summary>
    [Theory]
    [InlineData("abstract", "let P: Int", "SILK2138 2:5: Property 'P' must be assigned by an initializer or an 'init' block, or be marked 'abstract'")]
    [InlineData("abstract", "var P: Int\nprotected set", "SILK2138 2:5: Property 'P' must be assigned by an initializer or an 'init' block, or be marked 'abstract'")]
    [InlineData("abstract", "let P: Int\ninit() { }", "SILK2146 3:1: This constructor must assign property 'P' on every path")]
    [InlineData("open", "let P: Int", "SILK2138 2:5: Property 'P' must be assigned by an initializer or an 'init' block")]
    [InlineData("abstract", "let P: Int\ninit() { Print(P) }", "SILK2143 3:16: Property 'P' must be assigned before it is used")]
    [InlineData("abstract", "let P: Int; init { Print(P) }", "SILK2143 2:26: Property 'P' must be assigned before it is used")]
    [InlineData("abstract", "let P: Int; let Q: Int = P", "SILK2143 2:26: Property 'P' must be assigned before it is used")]
    [InlineData("abstract", "var P: Int; init { P += 1 }", "SILK2143 2:20: Property 'P' must be assigned before it is used")]
    public void OverrideOfAnUnassignedProperty_IsNotReported(string modifier, string property, string error)
        => AssertErrors($"class B : A() {{ override {property[..3]} P: Int = 2 }}; {modifier} class A {{\n{property} }}{Main}", error);

    /// <summary>
    /// A property that its class assigns, on some paths or too late, is not meant to be abstract, and one that no error says is
    /// unassigned could hide the only error.
    /// </summary>
    [Theory]
    [InlineData("let P: Int; init { P = 1 }")]
    [InlineData("let P: Int; init { while true { } }")]
    [InlineData("let P: Int; init { if 1 > 0 { P = 1 } }", "SILK2138 2:5: Property 'P' must be assigned by an initializer or an 'init' block")]
    [InlineData("let P: Int; init { Print(P); self.P = 1 }", "SILK2143 2:26: Property 'P' must be assigned before it is used")]
    [InlineData("let Q: Int = P; let P: Int = 1", "SILK2143 2:14: Property 'P' must be assigned before it is used")]
    [InlineData("final let P: Int", "SILK2138 2:11: Property 'P' must be assigned by an initializer or an 'init' block")]
    public void OverrideOfAnotherPropertyThatIsNotOpen_IsReported(string property, params string[] errors)
    {
        var column = property.IndexOf("P:", StringComparison.Ordinal) + 1;
        var reason = property.StartsWith("final", StringComparison.Ordinal) ? "it is marked 'final'" : "it is not 'open'";
        AssertErrors(
            $"class B : A() {{ override let P: Int = 2 }}; abstract class A {{\n{property} }}{Main}",
            [$"SILK2196 1:30: Cannot override 'A.P' because {reason}\n2:{column}: 'A.P' is declared here", .. errors]);
    }

    /// <summary>
    /// The advice to mark an unassigned property <c>abstract</c> is given only where that is allowed, and says that it replaces <c>open</c>.
    /// </summary>
    [Theory]
    [InlineData("open let P: Int", ", or be marked 'abstract' instead of 'open'")]
    [InlineData("let P: Int", ", or be marked 'abstract'")]
    [InlineData("private let P: Int", "")]
    [InlineData("final let P: Int", "")]
    [InlineData("var P: Int\nprivate set", "")]
    [InlineData("var P: Int\nget() = field + 1", "")]
    [InlineData("let P: Int; init { if 1 > 0 { P = 1 } }", "")]
    public void UnassignedPropertyOfAnAbstractClass_CanBeMarkedAbstract(string property, string advice)
    {
        var (_, diagnostics, _) = Analyze($"abstract class A {{\n{property} }}{Main}");
        Assert.Equal($"SILK2138: Property 'P' must be assigned by an initializer or an 'init' block{advice}", Assert.Single(diagnostics).ToString());
    }

    /// <summary>
    /// The properties of a .NET base class are overridden like those of a class of the program.
    /// </summary>
    [Theory]
    [InlineData("override let Encoding: Int = 1", "SILK2126 2:24: 'Encoding' returns 'Int', but 'StringWriter.Encoding' returns 'Encoding'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("override var NewLine: String? = \"\"", "SILK2126 2:23: 'NewLine' returns 'String?', but 'TextWriter.NewLine' returns 'String'; a property with a setter has the same type")]
    [InlineData("let Encoding: Int = 1", "SILK2122 2:5: 'Encoding' would hide 'StringWriter.Encoding'; give it another name")]
    [InlineData("override let CoreNewLine: Int = 1", "SILK2129 2:14: 'CoreNewLine' would hide the inherited field 'TextWriter.CoreNewLine'")]
    [InlineData("override let Flush: Int = 1", "SILK2129 2:14: 'Flush' would hide the inherited method 'TextWriter.Flush'")]
    [InlineData("override let Missing: Int = 1", "SILK2124 2:14: 'Missing' overrides nothing; no base type of 'C' has a member named 'Missing'")]
    [InlineData("override let ToString: Int = 1", "SILK2121 2:14: A property cannot be named 'ToString', because every class has a member with that name")]
    public void PropertyOfADotNetClass_IsReported(string property, string error)
        => AssertErrors($"class C : System.IO.StringWriter() {{\n{property} }}{Main}", error);

    /// <summary>
    /// A subclass inherits a <c>protected</c> .NET property like a <c>public</c> one, so another property of its name hides
    /// it, or should override it if it is virtual.
    /// </summary>
    [Theory]
    [InlineData("let DesignMode: Int = 1", "SILK2129 2:5: 'DesignMode' would hide the inherited property 'Component.DesignMode'")]
    [InlineData("let Events: Int = 1", "SILK2129 2:5: 'Events' would hide the inherited property 'Component.Events'")]
    [InlineData("let CanRaiseEvents: Bool = true", "SILK2122 2:5: 'CanRaiseEvents' must be marked 'override' because it overrides 'Component.CanRaiseEvents'")]
    [InlineData("override let DesignMode: Bool = true", "SILK2196 2:14: Cannot override 'Component.DesignMode' because it is not virtual in .NET")]
    [InlineData("override let CanRaiseEvents: Int = 1", "SILK2126 2:30: 'CanRaiseEvents' returns 'Int', but 'Component.CanRaiseEvents' returns 'Bool'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("override public let CanRaiseEvents: Bool = true", "SILK2163 2:10: 'CanRaiseEvents' must be 'protected' like 'Component.CanRaiseEvents'")]
    public void PropertyWithTheNameOfAProtectedDotNetProperty_IsReported(string property, string error)
        => AssertErrors($"class C : System.ComponentModel.Component() {{\n{property} }}{Main}", error);

    /// <summary>
    /// The assignments that store in the field are those where the property is not assigned on every path.
    /// </summary>
    [Theory]
    [InlineData("open var P: Int", "P = 1; P = 2", 1)]
    [InlineData("open var P: Int", "self.P = 1; self.P += 2", 1)]
    [InlineData("open var P: Int", "if C { P = 1 }; P = 2; P = 3", 2)]
    [InlineData("open var P: Int", "if C { P = 1 } else { P = 2 }; P = 3", 2)]
    [InlineData("open var P: Int", "while C { P = 1; P = 2 }; P = 3", 2)]
    [InlineData("open var P: Int", "if C || (if C { P = 1; true } else { false }) { P = 2 } else { P = 3 }", 3)]
    [InlineData("open var P: Int", "do { P = 1; while C { P = 2 } } while C; P = 3", 1)]
    [InlineData("open var P: Int\nget() = field + 1", "P = 1; P = 2", 1)]
    [InlineData("open var P: Int = 0", "P = 1", 0)]
    [InlineData("var P: Int", "P = 1; P = 2", 0)]
    [InlineData("open let P: Int", "P = 1", 0)]
    public void FirstAssignmentsOfAnOpenProperty_AreFound(string property, string statements, int expected)
    {
        var (program, _) = Bind($"open class A(let C: Bool) {{\n{property}\ninit {{ {statements} }}\nfunc F() {{ self.G() }}\nfunc G() {{ }} }}{Main}");
        Assert.Empty(program.Diagnostics);

        // Each of the other assignments runs the override of a subclass, which is a warning.
        var flow = FlowAnalysis.Analyze(program, CodeWithErrors.None);
        Assert.All(flow.Diagnostics, static diagnostic => Assert.Equal("SILK2245", diagnostic.Descriptor.Id));
        Assert.Equal(expected, flow.FirstAssignments.Count);
    }

    /// <summary>
    /// A condition tells the paths apart, so the override also runs where only the paths to a branch have assigned the property.
    /// </summary>
    [Theory]
    [InlineData("if C && (if C { P = 1; true } else { false }) { P = 2 } else { P = 3 }", 49)]
    [InlineData("if true { P = 1 }; P = 2", 20)]
    public void SecondAssignmentAfterACondition_IsReported(string statements, int column)
    {
        var (_, diagnostics, text) = Analyze($"open class A(let C: Bool) {{\nopen var P: Int\ninit {{\n{statements} }} }}{Main}");

        var warning = Assert.Single(diagnostics);
        Assert.Equal("SILK2245", warning.Descriptor.Id);
        Assert.Equal((4, column), text.GetLineAndColumn(warning.Span.Start));
    }

    /// <summary>
    /// An abstract property has no field that could be read before the object is assigned, so reading it calls a member.
    /// </summary>
    [Fact]
    public void AbstractPropertyDuringConstruction_NeedsEveryPropertyAssigned()
        => AssertErrors(
            "abstract class A {\nabstract var P: Int\nlet Q: Int\ninit { P = 1; Q = 2 }\n}" + Main,
            "SILK2144 4:8: 'P' cannot be used until property 'Q' is assigned");
}

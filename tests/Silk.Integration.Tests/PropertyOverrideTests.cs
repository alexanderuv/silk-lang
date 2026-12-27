using Silk.Compiler;
using Silk.Testing;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Properties that a subclass overrides, and which accessors a use runs (rules 4.8 to 4.9.5 and 4.22.4).
/// </summary>
public sealed class PropertyOverrideTests
{
    /// <summary>
    /// The class of the object decides, not the static type, also where an inherited method uses the property.
    /// </summary>
    [Fact]
    public Task ReadAndAssignment_RunTheAccessorsOfTheObjectsOwnClass()
        => AssertRunsAsync(
            """
            class Last : Middle() { override var Count: Int = 100
                get() { Print("get"); return field }
                set(v) { Print("set $v"); field = v } }
            open class Middle : Counter()
            open class Counter {
                open var Count: Int = 1
                func Raise() { Count += 1; self.Count++ }
            }
            func Use(c: Counter): Int {
                c.Count = c.Count + 5
                c.Count += 10
                let old = c.Count++
                --c.Count
                c.Raise()
                return old
            }
            func Main() {
                Print(Use(Counter()))
                Print(Use(Middle()))
                Print(Use(Last()))
            }
            """,
            "16\n16\nget\nset 105\nget\nset 115\nget\nset 116\nget\nset 115\nget\nset 116\nget\nset 117\n115\n");

    /// <summary>
    /// A stored property overrides a computed one and the reverse, and a primary constructor can declare either.
    /// </summary>
    [Fact]
    public Task StoredAndComputedProperties_OverrideEachOther()
        => AssertRunsAsync(
            """
            abstract class Shape {
                abstract let Area: Double
                abstract var Label: String
                open let Sides: Int = 0
                open var Kind: String get() = "shape"
                func Describe(): String = "$Label: $Kind of $Area with $Sides sides"
            }
            class Square(let Side: Double, override var Label: String) : Shape() {
                override var Area: Double get() = Side * Side
                override let Sides: Int = 4
                override let Kind: String
                init { Kind = "square" }
            }
            open class Blob(override let Area: Double) : Shape() {
                var Names: String = ""
                override var Label: String
                    get() = "blob$Names"
                    set(v) { Names = "$Names,$v" }
                final override var Sides: Int get() = 1
            }
            func Main() {
                let shapes = Square(2.5, "S")
                let shape: Shape = shapes
                shape.Label += "!"
                Print(shape.Describe())
                let blob: Shape = Blob(3.0)
                blob.Label = "a"
                blob.Label = "b"
                Print(blob.Describe())
            }
            """,
            "S!: square of 6.25 with 4 sides\nblob,a,b: shape of 3 with 1 sides\n");

    /// <summary>
    /// The override has a field of its own, so both initializers run, and each class reads its own value.
    /// </summary>
    [Fact]
    public Task OverridingStoredProperty_HasItsOwnBackingField()
        => AssertRunsAsync(
            """
            func Log(text: String): String { Print(text); return text }
            open class A { open let Kind: String = Log("a") }
            class B : A() { override let Kind: String = Log("b") }
            func Main() {
                let a: A = B()
                Print(a.Kind)
            }
            """,
            "a\nb\nb\n");

    /// <summary>
    /// An assignment of an <c>open</c> property that is not yet assigned on every path stores in the field of the class, and
    /// every other one runs the setter of the override (rule 4.22.4), also where a branch or a loop decides.
    /// </summary>
    [Fact]
    public Task FirstAssignmentDuringConstruction_RunsNoOverride()
        => AssertRunsAsync(
            """
            open class A {
                open var X: Int
                open var Y: Int
                open var Z: Int = 5
                init {
                    X = 1
                    if X == 1 { Y = 10 }
                    Y = 20
                    X = 2
                    var i = 0
                    while i < 2 { Y = 30 + i; i++ }
                    Z = 6
                    self.X += 1
                }
                func Show(): String = "$X $Y $Z"
            }
            class B : A() {
                override var X: Int = 100
                    set(v) { Print("X $v"); field = v }
                override var Y: Int
                    get() = 7
                    set(v) { Print("Y $v") }
                override var Z: Int = 9
                    set(v) { Print("Z $v"); field = v }
            }
            open class C {
                open var P: Int
                init(n: Int) { P = n; P = n + 1 }
                init() : self(1) { P = 9 }
            }
            func Main() {
                Print(A().Show())
                Print(B().Show())
                Print("${C(4).P} ${C().P}")
            }
            """,
            "3 31 6\nX 2\nY 30\nY 31\nZ 6\nX 3\n100 7 9\n5 9\n");

    /// <summary>
    /// A condition decides on which paths a property is assigned (rule 6.7.1), and a literal one has one value. The override runs
    /// for the second assignment only where the first has run on every path.
    /// </summary>
    [Theory]
    [InlineData("if a && (if b { P = 1; true } else { false }) { P = 2 } else { P = 3 }", "set 2")]
    [InlineData("if a || (if b { P = 1; true } else { false }) { P = 2 } else { P = 3 }", "")]
    [InlineData("if !(a && (if b { P = 1; true } else { false })) { P = 2 } else { P = 3 }", "set 3")]
    [InlineData("if a && (if b { P = 1; true } else { false }) { }; P = 2", "")]
    [InlineData("if true { P = 1 }; P = 2", "set 2")]
    [InlineData("if a { P = 1 }; P = 2", "")]
    [InlineData("if false { P = 1 }; P = 2", "")]
    [InlineData("if false { } else { P = 1 }; P = 2; P = 3", "set 2, set 3")]
    public Task AssignmentAfterACondition_RunsTheOverrideWhereThePropertyIsAssigned(string statement, string trace)
        => AssertRunsAsync(
            $$"""
            open class A(a: Bool, b: Bool) {
                open var P: Int
                init { {{statement}} }
            }
            class B : A(true, true) {
                override var P: Int = 0
                    set(v) { Print("set $v"); field = v }
            }
            func Main() { B() }
            """,
            trace.Length == 0 ? "" : trace.Replace(", ", "\n", StringComparison.Ordinal) + "\n");

    /// <summary>
    /// Every way to change a property through the base type runs the getter and the setter of the override once each.
    /// </summary>
    [Theory]
    [InlineData("a.X = 5", "set 5")]
    [InlineData("a.X += 5", "get 1, set 6")]
    [InlineData("a.X++", "get 1, set 2")]
    [InlineData("--a.X", "get 1, set 0")]
    [InlineData("Print(a.X)", "get 1, 1")]
    [InlineData("Print(a.X++)", "get 1, set 2, 1")]
    [InlineData("a.S.N = 5", "get S(N=1), set S(N=5)")]
    [InlineData("a.S.N += 5", "get S(N=1), set S(N=6)")]
    [InlineData("a.S.Grow()", "get S(N=1), set S(N=2)")]
    public Task ChangeThroughTheBaseType_RunsEachAccessorOfTheOverrideOnce(string statement, string trace)
        => AssertRunsAsync(
            $$"""
            struct S(var N: Int) { mutating func Grow() { N++ } }
            abstract class A {
                abstract var X: Int
                open var S: S = S(0)
            }
            class B : A() {
                override var X: Int = 1
                    get() { Print("get $field"); return field }
                    set(v) { Print("set $v"); field = v }
                override var S: S = S(1)
                    get() { Print("get $field"); return field }
                    set(v) { Print("set $v"); field = v }
            }
            func Main() {
                let a: A = B()
                {{statement}}
            }
            """,
            trace.Replace(", ", "\n", StringComparison.Ordinal) + "\n");

    /// <summary>
    /// A property without a setter can be overridden by one of a subtype, also when the types are inferred. A call through
    /// each class runs the closest override.
    /// </summary>
    [Fact]
    public Task MoreSpecificType_IsThatOfTheOverride()
        => AssertRunsAsync(
            """
            open class Animal { open let Mate = Name() }
            open class Name { override func ToString(): String = "name" }
            class Long(let Size: Int) : Name() { override func ToString(): String = "long name" }
            open class Dog : Animal() {
                override let Mate = Long(9)
            }
            class Puppy : Dog() {
                override var Mate: Long get() = Long(3)
            }
            func Show(animal: Animal, dog: Dog) { Print("${animal.Mate} ${dog.Mate.Size}") }
            func Main() {
                Show(Animal(), Dog())
                Show(Dog(), Puppy())
                Show(Puppy(), Puppy())
            }
            """,
            "name 9\nlong name 3\nlong name 3\n");

    /// <summary>
    /// An override can add a setter although the interface member that the overridden property implements has a less specific
    /// type. It runs for that member all the same, also where a subclass lists the interface again, or has or leaves out a method
    /// named like the getter.
    /// </summary>
    [Fact]
    public Task SetterBelowAMoreSpecificType_RunsForTheInterface()
        => LibraryInterfaceTests.AssertRunsWithLibraryAsync(
            """
            public interface P { let W: Any }
            public interface M { func get_W(): Any = "M" }
            public open class A : P, M { override let W: String = "a" }
            public open class B : A() { override var W: String = "b" }
            public abstract class Abstract : P { override let W: String = "abstract" }
            public open class Concrete : Abstract()
            public open class Unlisted { open let W: String = "unlisted" }
            public open class Listed : Unlisted(), P
            public interface NeedsMethod { func get_W(): Any }
            public interface Default { var W: Any get() = "default" }
            public open class OfDefault : Default { override let W: String = "a" }
            public open class SetterOfDefault : OfDefault() { override var W: String = "k" }
            public abstract class LeavesMethod : SetterOfDefault(), NeedsMethod
            """,
            """
            open class C : A() { override var W: String = "c" }
            class C2 : C() { override var W: String = "c2" }
            class K : LeavesMethod() { override func get_W(): String = "method" }
            class D : Concrete() { override var W: String = "d" }
            open class E : Listed() { override var W: String = "e" }
            class F : E(), P
            class G : B(), P
            open class H : B(), P { override func get_W(): Any = "method" }
            class I : H(), P
            class J : B() { override func get_W(): Any = "method" }
            func Show(p: P) { Print(p.W) }
            func ShowBoth(p: P, m: M) { Print("${p.W} ${m.get_W()}") }
            func Main() {
                let c = C()
                c.W = "assigned"
                Show(c); Show(C2()); Show(D()); Show(E()); Show(F())
                ShowBoth(G(), G()); ShowBoth(H(), H()); ShowBoth(I(), I()); ShowBoth(J(), J())
                Print("${(K() as Default).W} ${(K() as NeedsMethod).get_W()}")
            }
            """,
            "assigned\nc2\nd\ne\ne\nb M\nb method\nb method\nb method\nk method\n");

    /// <summary>
    /// Where the overridden property hides one of .NET that has the type of the interface member, the override with a setter runs
    /// for that member in an abstract class as in any other. An abstract subclass can list the interface again, or one that overrides
    /// the member, also with a type that the property does not fit. A subclass of that one implements both explicitly.
    /// </summary>
    [Fact]
    public Task SetterThatOverridesAPropertyHidingAnother_RunsForTheInterfaceInAnAbstractClass()
        => LibraryInterfaceTests.AssertRunsWithLibraryAsync(
            """
            public interface P { let Origin: Any }
            public interface P2 : P { override let Origin: String }
            public interface Comparable : P { override let Origin: IComparable }
            public open class A : RemixTape(), P
            public abstract class Abstract : A() { override var Origin: String get() = "abstract" set(v) { } }
            public open class Concrete : A() { override var Origin: String get() = "concrete" set(v) { } }
            public abstract class ListsAgain : Concrete(), P
            public abstract class ListsOverride : Concrete(), P2
            public abstract class LeavesOut : Concrete(), Comparable
            """,
            """
            abstract class AbstractHere : A() { override var Origin: String get() = "here" set(v) { } }
            abstract class Below : Abstract() { override var Origin: String get() = "below" set(v) { } }
            class B : Abstract()
            class C : ListsAgain()
            class D : ListsOverride()
            class E : LeavesOut(), Comparable { override let Comparable.Origin: String = "explicit" }
            class F : Concrete()
            class G : AbstractHere()
            class H : Below()
            class I : Abstract() { override var Origin: String get() = "i" set(v) { } }
            func Show(p: P, a: A) { Print("${p.Origin} ${a.Origin}") }
            func Main() {
                Show(B(), B()); Show(C(), C()); Show(D(), D()); Show(E(), E())
                Show(F(), F()); Show(G(), G()); Show(H(), H()); Show(I(), I())
                Print("${(D() as P2).Origin} ${(E() as Comparable).Origin}")
            }
            """,
            "abstract abstract\nconcrete concrete\nconcrete concrete\nexplicit concrete\nconcrete concrete\nhere here\nbelow below\ni i\nconcrete explicit\n",
            TestReferences.WithLibrary);

    /// <summary>
    /// A class that lists the interface itself, or whose base class cannot be created, must implement the member, so a property
    /// with a setter needs its type, also below a class of a library.
    /// </summary>
    [Fact]
    public void SetterWithAMoreSpecificTypeThanTheInterface_IsReported()
    {
        using var library = new SilkLibrary(
            "Lib",
            """
            public interface P { let W: Any }
            public open class A : P { override let W: String = "a" }
            public abstract class B : P { override let W: String = "b" }
            public open class Unlisted { open let W: String = "u" }
            public open class WithSetter : Unlisted() { override var W: String = "w" }
            func Main() { }
            """);
        AssertDiagnostics(
            library.Options,
            """
            class C : A(), P { override var W: String = "c" }
            class D : B() { override var W: String = "d" }
            class E : WithSetter(), P
            func Main() { }
            """,
            "SILK2210 1:36: Property 'W' must have type 'Any' like 'P.W', because it has a setter",
            "SILK2210 2:33: Property 'W' must have type 'Any' like 'P.W', because it has a setter",
            "SILK2225 3:25: 'E' cannot inherit both 'WithSetter.W' and 'P.W' because no return type fits both");
    }

    /// <summary>
    /// An interface can override a property with one of a more specific type. An inherited property with a setter that has this
    /// type still does not fit the overridden one. If several do not fit, the one with the most specific type is reported.
    /// </summary>
    [Fact]
    public void InheritedSetterWithTheTypeOfAnOverrideInAnInterface_IsReportedForTheOverriddenProperty()
        => LibraryDefaultTests.AssertDiagnosticsAsInOneProgram(
            CompilationOptions.Default,
            """
            public interface P { let W: Any }
            public interface P2 : P { override let W: String }
            public interface Default : P { override var W: String get() = "default" }
            public interface Middle : P { override let W: System.IComparable }
            public interface P3 : Middle { override let W: String }
            public open class A { open var W: String = "a" }
            public open class Getter { open let W: String = "g" }
            public open class AddsSetter : Getter() { override var W: String = "s" }
            public abstract class LeavesOut : A(), P2
            public open class Implements : P { override let W: String = "i" }
            public open class AddsSetterToIt : Implements() { override var W: String = "s" }
            internal interface Hidden { let W: Any }
            internal interface Hidden2 : Hidden { override let W: String }
            public abstract class LeavesOutHidden : A(), Hidden2
            public interface Q { let W: Any }
            public interface Both : P, Q { override let W: String }
            public abstract class Explicit : A(), P, Q { override let P.W: String = "p"
                override let Q.W: String = "q" }
            """,
            """
            class B : A(), P2
            class C : AddsSetter(), P2
            class D : A(), P2, P
            class E : A(), Default
            class F : A(), P3
            open class G : A(), P2 { open func get_W(): Any = "method" }
            class H : LeavesOut()
            class I : A(), P2 { override var W: String = "i" }
            class J : System.IO.StringWriter(), HasText
            interface HasNewLine { let NewLine: Any }
            interface HasText : HasNewLine { override let NewLine: String }
            class K : AddsSetterToIt(), P3
            class L : LeavesOutHidden()
            class M : Explicit(), Both
            """,
            "SILK2225 1:16: 'B' cannot inherit both 'A.W' and 'P.W' because no return type fits both",
            "SILK2225 2:25: 'C' cannot inherit both 'AddsSetter.W' and 'P.W' because no return type fits both",
            "SILK2225 3:16: 'D' cannot inherit both 'A.W' and 'P.W' because no return type fits both",
            "SILK2225 4:16: 'E' cannot inherit both 'A.W' and 'P.W' because no return type fits both",
            "SILK2225 5:16: 'F' cannot inherit both 'A.W' and 'Middle.W' because no return type fits both",
            "SILK2225 6:21: 'G' cannot inherit both 'A.W' and 'P.W' because no return type fits both",
            "SILK2198 7:7: 'H' does not implement 'P.W: Any'",
            "SILK2210 8:37: Property 'W' must have type 'Any' like 'P.W', because it has a setter",
            "SILK2225 9:37: 'J' cannot inherit both 'TextWriter.NewLine' and 'HasNewLine.NewLine' because no return type fits both",
            "SILK2225 12:29: 'K' cannot inherit both 'AddsSetterToIt.W' and 'Middle.W' because no return type fits both",
            "SILK2198 13:7: 'L' does not implement 'Hidden.W: Any'",
            "SILK2198 14:7: 'M' does not implement 'Both.W: String'");

    /// <summary>
    /// The property of a C# class hides one that .NET would run for the overridden property of the interface, but not for its
    /// override.
    /// </summary>
    [Fact]
    public void InheritedSetterThatHidesAPropertyWithTheTypeOfTheInterface_IsReported()
        => LibraryDefaultTests.AssertDiagnosticsAsInOneProgram(
            TestReferences.WithLibrary,
            """
            public interface P { let Origin: Any }
            public interface P2 : P { override let Origin: String }
            public abstract class LeavesOut : RelabelledTape(), P2
            """,
            """
            class B : RelabelledTape(), P2
            class C : LeavesOut()
            class D : RelabelledTape(), P2 { override let P2.Origin: String = "d" }
            class E : RelabelledTape(), P
            class F : RemixTape(), P2
            """,
            "SILK2225 1:29: 'B' cannot inherit both 'RelabelledTape.Origin' and 'P.Origin' because no return type fits both",
            "SILK2198 2:7: 'C' does not implement 'P.Origin: Any'");

    /// <summary>
    /// The C# class implements the property of its own interface apart from the inherited one with a setter. An interface that
    /// joins it with another needs one member for both, so only the property of that interface is reported.
    /// </summary>
    [Fact]
    public void InheritedSetterBesideAnExplicitImplementationInDotNet_IsReportedForTheOverride()
        => LibraryDefaultTests.AssertDiagnosticsAsInOneProgram(
            TestReferences.WithLibrary,
            """
            public interface P { let Value: Any }
            public interface Both : P, IOrigin { override let Value: String }
            """,
            """
            class B : EditableOrigin(), Both
            class C : EditableOrigin(), Both { override let Both.Value: String = "c" }
            """,
            "SILK2198 1:7: 'B' does not implement 'Both.Value: String'");

    /// <summary>
    /// Such a class can implement the property of the interface explicitly. It needs nothing if a base class implements the
    /// overridden property already with one that the inherited property overrides.
    /// </summary>
    [Fact]
    public Task InheritedSetterWithTheTypeOfAnOverrideInAnInterface_RunsWhereTheOverriddenPropertyIsImplemented()
        => LibraryInterfaceTests.AssertRunsWithLibraryAsync(
            """
            public interface P { let W: Any }
            public interface P2 : P { override let W: String }
            public open class A { open var W: String = "a" }
            public open class Implements : P { override let W: String = "i" }
            public open class AddsSetter : Implements() { override var W: String = "s" }
            public abstract class LeavesOut : A(), P2
            """,
            """
            class B : A(), P2 { override let P2.W: String = "b" }
            class C : AddsSetter(), P2
            class D : LeavesOut(), P2 { override let P2.W: String = "d" }
            func Show(a: P2) { Print("${(a as P).W} ${a.W}") }
            func Main() { Show(B()); Show(C()); Show(D()); Print("${B().W} ${D().W}") }
            """,
            "b b\ns s\nd d\na a\n");

    /// <summary>
    /// A method can have the name that an accessor has in .NET. What each override overrides does not change by that, also
    /// further down.
    /// </summary>
    [Fact]
    public Task MethodNamedLikeAnAccessor_IsNotMixedUpWithIt()
        => AssertRunsAsync(
            """
            open class A { open var P: Int = 1
                open func get_Q(): Int = 1 }
            open class B : A() {
                open func get_P(): Int = 77
                open func set_P(value: Int) { Print("method $value") }
                open var Q: Int = 2
            }
            open class C : B() {
                override var P: Int = 5
                    set(v) { Print("P $v"); field = v }
                override func get_Q(): Int = 3
            }
            class D : C() {
                override var P: Int get() = 6 set(v) { Print("D $v") }
            }
            func Show(a: A, b: B, c: C) {
                a.P = 5
                b.set_P(8)
                Print("${a.P} ${b.P} ${c.P} ${b.get_P()} ${a.get_Q()} ${b.get_Q()} ${b.Q} ${c.Q}")
            }
            func Main() {
                Show(C(), C(), C())
                Show(D(), D(), D())
            }
            """,
            "P 5\nmethod 8\n5 5 5 77 3 3 2 2\nD 5\nmethod 8\n6 6 6 77 3 3 2 2\n");

    /// <summary>
    /// The same where the two members are in a library, also when an override in it already leads past the other one.
    /// </summary>
    [Fact]
    public async Task MethodNamedLikeAnAccessorInALibrary_IsNotMixedUpWithIt()
    {
        using var library = new SilkLibrary(
            "Shapes",
            """
            namespace Shapes
            public open class A { open var P: Int = 1
                open func get_Q(): Int = 1 }
            public open class B : A() {
                open func get_P(): Int = 77
                open func set_P(value: Int) { Print("method $value") }
                open var Q: Int = 2
            }
            public open class Past : B() {
                override var P: Int = 4
                override func get_Q(): Int = 4
            }
            func Main() { }
            """);
        await AssertRunsAsync(
            """
            import Shapes
            open class C : B() {
                override var P: Int = 5
                    set(v) { Print("P $v"); field = v }
                override func get_Q(): Int = 3
            }
            class D : C() {
                override var P: Int get() = 6 set(v) { Print("D $v") }
            }
            class E : Past() {
                override var P: Int get() = 7 set(v) { Print("E $v") }
                override func get_Q(): Int = 7
            }
            func Show(a: A, b: B) {
                a.P = 5
                b.set_P(8)
                Print("${a.P} ${b.P} ${b.get_P()} ${a.get_Q()} ${b.get_Q()} ${b.Q}")
            }
            func Main() {
                Show(C(), C())
                Show(D(), D())
                Show(E(), E())
            }
            """,
            "P 5\nmethod 8\n5 5 77 3 3 2\nD 5\nmethod 8\n6 6 77 3 3 2\nE 5\nmethod 8\n7 7 77 7 7 2\n",
            library.Options);
    }

    /// <summary>
    /// The method can be one that is not public, but .NET would find it all the same.
    /// </summary>
    [Theory]
    [InlineData("protected")]
    [InlineData("internal")]
    public async Task NonPublicMethodNamedLikeAnAccessorInALibrary_IsNotMixedUpWithIt(string visibility)
    {
        using var library = new SilkLibrary(
            "Shapes",
            $$"""
            namespace Shapes
            public open class A { open let P: Int = 1 }
            public open class B : A() {
                {{visibility}} open func get_P(): Int = 7
                func Show() { Print("${get_P()} $P") }
            }
            func Main() { }
            """);
        await AssertRunsAsync(
            """
            import Shapes
            class C : B() { override let P: Int = 2 }
            func Main() { C().Show() }
            """,
            "7 2\n",
            library.Options);
    }

    /// <summary>
    /// The base class uses the setter that it declares, also on an object of the subclass, and the override runs.
    /// </summary>
    [Fact]
    public Task ProtectedAccessors_RunTheOverrideFromTheBaseClass()
        => AssertRunsAsync(
            """
            open class A {
                open var Level: Int = 1
                    protected set
                protected open let Secret: String = "a"
                func Raise(b: B): Int { b.Level = 5; b.Level += 2; return b.Level }
                func Tell(b: B): String = b.Secret + Secret
            }
            class B : A() {
                override var Level: Int = 2
                    set(v) { Print("level $v"); field = v }
                override let Secret: String = "b"
            }
            func Main() {
                Print(A().Raise(B()))
                Print(A().Tell(B()))
            }
            """,
            "level 5\nlevel 7\n7\nba\n");

    /// <summary>
    /// Properties of the primary constructor are assigned before the base constructor runs, so its code already reads
    /// that of the subclass, and not one of the body (rule 4.7.4).
    /// </summary>
    [Fact]
    public Task PropertyOfThePrimaryConstructor_OverridesBeforeTheBaseConstructorRuns()
        => AssertRunsAsync(
            """
            abstract class A(open let Name: String, open var Size: Int) {
                abstract let Kind: Int
                init { Print("$Name $Size $Kind") }
            }
            class B(override let Name: String, override var Size: Int) : A("base", 1) {
                override let Kind: Int = 3
            }
            func Main() {
                let a: A = B("sub", 2)
                a.Size = 4
                Print("${a.Name} ${a.Size} ${a.Kind}")
            }
            """,
            "sub 2 0\nsub 4 3\n");
}

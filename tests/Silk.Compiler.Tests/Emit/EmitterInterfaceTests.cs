using System.Reflection;
using System.Reflection.Metadata;
using Silk.Testing;

namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// The .NET interfaces that those of the program become, and the methods of the classes and structs that implement them.
/// </summary>
public sealed class EmitterInterfaceTests
{
    private const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    private const MethodAttributes Inheritance
        = MethodAttributes.Virtual | MethodAttributes.NewSlot | MethodAttributes.Abstract | MethodAttributes.Final | MethodAttributes.CheckAccessOnOverride;
    private const MethodAttributes NewVirtual = MethodAttributes.Virtual | MethodAttributes.NewSlot;

    private const string Shapes = """
        public interface Named { let Name: String }
        interface Shape : Named, Marker { func Area(): Double; var Scale: Int }
        interface Marker
        class Outer { private interface Inner }
        class Square(override let Name: String) : Shape {
            override func Area(): Double = 4.0
            override var Scale: Int = 1
        }
        open class Base : Named {
            override var Name: String = ""
            final override func ToString(): String = Name
        }
        open class Closed : Named { final override let Name: String = "" }
        abstract class Later : Shape { func Own(): Double = Area() }
        class Sub : Base() { override var Name: String = "" }
        class Quiet : Base()
        class Again : Base(), Named
        func Main() { }
        """;

    [Fact]
    public void Interface_IsAbstract_AndHasNoBaseType() => WithTypes(Shapes, static type =>
    {
        const TypeAttributes Interface = TypeAttributes.Interface | TypeAttributes.Abstract;
        Assert.Equal(
            [Interface | TypeAttributes.Public, Interface, Interface, Interface | TypeAttributes.NestedPrivate],
            [type("Named").Attributes, type("Shape").Attributes, type("Marker").Attributes, type("Outer").GetNestedType("Inner", BindingFlags.NonPublic)!.Attributes]);
        Assert.Null(type("Shape").BaseType);
        Assert.Empty(type("Shape").GetConstructors(Declared));
        Assert.Empty(type("Shape").GetFields(Declared));
        Assert.Equal(["Scale"], type("Shape").GetProperties(Declared).Select(static property => property.Name));
        Assert.Equal(
            [("Area", NewVirtual | MethodAttributes.Abstract), ("get_Scale", NewVirtual | MethodAttributes.Abstract), ("set_Scale", NewVirtual | MethodAttributes.Abstract)],
            InheritanceOf(type("Shape")));
        Assert.All(type("Shape").GetMethods(Declared), static method => Assert.True(method.IsPublic));
    });

    [Fact]
    public void ClassWithInterfaces_ListsDirectAndInheritedOnes() => WithTypes(Shapes, static type =>
    {
        Assert.Equal(["Marker", "Named", "Shape"], InterfacesOf(type("Square")));
        Assert.Equal(["Marker", "Named"], InterfacesOf(type("Shape")));
        Assert.Equal(["Marker", "Named", "Shape"], InterfacesOf(type("Later")));
        Assert.Equal(["Named"], InterfacesOf(type("Quiet")));
        Assert.Equal(
            (TypeAttributes.Sealed, default, TypeAttributes.Abstract),
            (ExtensibilityOf(type("Square")), ExtensibilityOf(type("Base")), ExtensibilityOf(type("Later"))));

        static string[] InterfacesOf(Type type) => [.. type.GetInterfaces().Select(static @interface => @interface.Name).Order()];
        static TypeAttributes ExtensibilityOf(Type type) => type.Attributes & (TypeAttributes.Sealed | TypeAttributes.Abstract);
    });

    /// <summary>
    /// A method that only implements interface members is <c>final</c> unless a subclass can override it. The setter that
    /// <c>Base</c> adds to a <c>let</c> is like that of an <c>open</c> property.
    /// </summary>
    [Fact]
    public void MethodThatOnlyImplements_HasASlotOfItsOwn() => WithTypes(Shapes, static type =>
    {
        const MethodAttributes Final = NewVirtual | MethodAttributes.Final;
        Assert.Equal([("Area", Final), ("get_Name", Final), ("get_Scale", Final), ("set_Scale", Final)], InheritanceOf(type("Square")));
        Assert.Equal(
            [("ToString", MethodAttributes.Virtual | MethodAttributes.Final), ("get_Name", NewVirtual), ("set_Name", NewVirtual)],
            InheritanceOf(type("Base")));
        Assert.Equal([("get_Name", Final)], InheritanceOf(type("Closed")));
        Assert.Equal([("get_Name", MethodAttributes.Virtual), ("set_Name", MethodAttributes.Virtual)], InheritanceOf(type("Sub")));
        Assert.Equal([("Own", default)], InheritanceOf(type("Later")));
    });

    private const string LeavesOut = """
        public interface Wide { func Read(): Any; let Size: Int }
        public interface Narrow { func Read(): String; var Size: Int }
        class Secret
        interface Hidden { func Show(): Secret }
        public abstract class First : Wide, Hidden
        public abstract class Second : First(), Narrow
        public open class Third : Second(), Hidden {
            override func Read(): String = "a"
            override var Size: Int = 1
            override func Hidden.Show(): Secret = Secret()
        }
        class Fourth : Third() { override func Read(): String = "b" }
        public open class Default : First(), Given, Hidden { override func Hidden.Show(): Secret = Secret() }
        public interface Given : Wide {
            override func Read(): Any = 1
            override var Size: Int
                get() = 2
        }
        public open class Old { open func Read(): Any = 1 }
        public abstract class Over : Old(), Narrow
        public abstract class Done : Over() { override func Read(): String = "a" }
        abstract class NotPublic : Wide
        public abstract class Outer { private abstract class Inner : Wide; protected abstract class Shown : Wide }
        func Main() { }
        """;

    /// <summary>
    /// A class that another assembly can extend has an abstract member for each one that it leaves to its subclasses, unless
    /// these may not see a type in the signature. One with a more specific type overrides the other, as in C#.
    /// </summary>
    [Fact]
    public void AbstractClass_DeclaresTheMembersThatItLeavesOut() => WithTypes(LeavesOut, static type =>
    {
        const MethodAttributes Abstract = NewVirtual | MethodAttributes.Abstract;
        Assert.Equal([("Read", Abstract), ("get_Size", Abstract)], InheritanceOf(type("First")));
        Assert.Equal(["Size"], type("First").GetProperties(Declared).Select(static property => property.Name));
        Assert.Equal(
            [("Read", Abstract), ("get_Size", MethodAttributes.Virtual | MethodAttributes.Abstract), ("set_Size", Abstract)],
            InheritanceOf(type("Second")));
        Assert.Equal(typeof(string), type("Second").GetMethod("Read", Declared)!.ReturnType);
        Assert.Empty(InheritanceOf(type("NotPublic")));
        Assert.Empty(InheritanceOf(type("Outer").GetNestedType("Inner", BindingFlags.NonPublic)!));
        Assert.Equal([("Read", Abstract), ("get_Size", Abstract)], InheritanceOf(type("Outer").GetNestedType("Shown", BindingFlags.NonPublic)!));
        Assert.All(type("Second").GetMethods(Declared), static method =>
        {
            Assert.True(method.IsPublic);
            Assert.Contains(method.CustomAttributes, static attribute => attribute.AttributeType.Name == "CompilerGeneratedAttribute");
        });
    });

    /// <summary>
    /// A member that implements the interface one overrides the abstract one of the base class. A default of an interface
    /// does so with a bridge.
    /// </summary>
    [Fact]
    public void SubclassOfAnAbstractClass_OverridesTheMembersThatItLeavesOut() => WithTypes(LeavesOut, static type =>
    {
        Assert.Equal(
            [("Hidden.Show", NewVirtual | MethodAttributes.Final), ("Hidden.Show$super", default), ("Read", MethodAttributes.Virtual), ("Wide.Read$bridge", NewVirtual | MethodAttributes.Final), ("get_Size", MethodAttributes.Virtual), ("set_Size", MethodAttributes.Virtual)],
            InheritanceOf(type("Third")));
        Assert.Equal([("Read", MethodAttributes.Virtual), ("Wide.Read$bridge", NewVirtual | MethodAttributes.Final)], InheritanceOf(type("Fourth")));
        Assert.Equal(type("First"), type("Fourth").GetMethod("Read")!.GetBaseDefinition().DeclaringType!.BaseType);
        Assert.Equal(
            [("First.Read", NewVirtual | MethodAttributes.Final), ("First.get_Size", NewVirtual | MethodAttributes.Final), ("Hidden.Show", NewVirtual | MethodAttributes.Final), ("Hidden.Show$super", default)],
            InheritanceOf(type("Default")));
    });

    /// <summary>
    /// The abstract member can be more specific than one of a base class. What overrides that one in the program overrides the
    /// abstract one, too, so that C# code does not have to.
    /// </summary>
    [Fact]
    public void OverrideOfAMemberThatALeftOutOneNarrows_OverridesBoth() => WithTypes(LeavesOut, static type =>
    {
        Assert.Contains(("Read", NewVirtual | MethodAttributes.Abstract), InheritanceOf(type("Over")));
        Assert.Equal([("Read", MethodAttributes.Virtual)], InheritanceOf(type("Done")));
    });

    /// <summary>
    /// A class has its own row for an interface that it lists or declares an implementation for, also when its base class
    /// has one, and none for one that it only inherits.
    /// </summary>
    [Fact]
    public void ClassThatImplementsAMember_ListsTheInterfaceAgain() => MetadataTestHelper.Inspect(Shapes, static reader =>
    {
        Assert.Equal(1, CountOf("Base"));
        Assert.Equal(1, CountOf("Sub"));
        Assert.Equal(1, CountOf("Again"));
        Assert.Equal(0, CountOf("Quiet"));
        Assert.Equal(3, CountOf("Square"));
        Assert.Equal(2, CountOf("Shape"));

        int CountOf(string name) => MetadataTestHelper.FindType(reader, name).GetInterfaceImplementations().Count;
    });

    /// <summary>
    /// The rows are in the order of the source, each interface followed by those that it extends, and not in that of the
    /// declarations. Those that the source does not list are marked and come last.
    /// </summary>
    [Fact]
    public void Interfaces_AreInTheOrderOfTheSource() => MetadataTestHelper.Inspect(
        """
        interface Top { func T() { } }
        interface C { func F() }
        interface B : Top { func G() }
        interface A
        interface All : B, A, C
        open class Base : A, C, B { override func F() { }; override func G() { } }
        class Sub : Base(), A { override func G() { }; override func F() { } }
        struct S(let N: Int) : C, A { override func F() { } }
        func Main() { }
        """,
        static reader =>
        {
            Assert.Equal(["B", "Top", "A", "C"], RowsOf("All"));
            Assert.Equal(["A", "C", "B", "Top"], RowsOf("Base"));
            Assert.Equal(["A", "C (generated)", "B (generated)"], RowsOf("Sub"));
            Assert.Equal(["C", "A", "Equatable (generated)"], RowsOf("S"));

            IEnumerable<string> RowsOf(string name) => MetadataTestHelper.FindType(reader, name).GetInterfaceImplementations()
                .Select(reader.GetInterfaceImplementation)
                .Select(row => (row.Interface.Kind == HandleKind.TypeDefinition ? reader.GetString(reader.GetTypeDefinition((TypeDefinitionHandle)row.Interface).Name) : "Equatable")
                    + (row.GetCustomAttributes().Count == 0 ? "" : " (generated)"));
        });

    private const string Bridged = """
        interface Source { func Read(): Any; let Last: Any; var Count: Int }
        open class Reader { func Read(): Any = 1; let Last: Any = 2; var Count: Int = 3 }
        class Inherits : Reader(), Source
        class Narrows : Source {
            override func Read(): String = "a"
            override let Last: String = "b"
            override var Count: Int = 4
        }
        class Fits : Source {
            override func Read(): Any = "a"
            override let Last: Any = "b"
            override var Count: Int = 4
        }
        open class Opens { open func Read(): Any = 1; open let Last: Any = 2; open var Count: Int = 3 }
        class InheritsVirtual : Opens(), Source
        func Main() { }
        """;

    /// <summary>
    /// The runtime matches only a virtual method with exactly the signature of the interface. For any other, the class gets
    /// a generated method that implements the interface member explicitly.
    /// </summary>
    [Fact]
    public void MethodThatTheRuntimeWouldNotMatch_HasABridge() => WithTypes(Bridged, static type =>
    {
        Assert.Equal(["Source.Read$bridge", "Source.get_Count$bridge", "Source.get_Last$bridge", "Source.set_Count$bridge"], BridgesOf(type("Inherits")));
        Assert.Equal(["Source.Read$bridge", "Source.get_Last$bridge"], BridgesOf(type("Narrows")));
        Assert.Empty(BridgesOf(type("Fits")));
        Assert.Empty(BridgesOf(type("InheritsVirtual")));

        var bridge = type("Narrows").GetMethod("Source.Read$bridge", Declared)!;
        Assert.True(bridge.IsPrivate);
        Assert.Equal(NewVirtual | MethodAttributes.Final, bridge.Attributes & Inheritance);
        Assert.Equal(typeof(object), bridge.ReturnType);
        Assert.Equal(["CompilerGeneratedAttribute"], bridge.CustomAttributes.Select(static attribute => attribute.AttributeType.Name));

        var map = type("Narrows").GetInterfaceMap(type("Source"));
        Assert.Equal(
            [("Read", "Source.Read$bridge"), ("get_Count", "get_Count"), ("get_Last", "Source.get_Last$bridge"), ("set_Count", "set_Count")],
            map.InterfaceMethods.Zip(map.TargetMethods, static (member, target) => (member.Name, target.Name)).OrderBy(static pair => pair.Item1, StringComparer.Ordinal));

        static string[] BridgesOf(Type type) => [.. type.GetMethods(Declared)
            .Select(static method => method.Name)
            .Where(static name => name.Contains('.', StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)];
    });

    /// <summary>
    /// An abstract class that leaves out an override in an interface has no bridge to a member whose type does not fit that. One
    /// whose type fits keeps its bridge, also where it may be null and the override may not, because a C# subclass runs it.
    /// </summary>
    [Fact]
    public void AbstractClassBesideAnOverride_HasABridgeWhereTheTypeFits() => MetadataTestHelper.Inspect(
        """
        import System
        interface P { let Origin: Any }
        interface Fitting : P { override let Origin: String }
        interface TooSpecific : P { override let Origin: IComparable }
        open class A : RemixTape(), P
        abstract class Overrides : A() { override var Origin: String get() = "" set(v) { } }
        open class Setter : A() { override var Origin: String get() = "" set(v) { } }
        abstract class Fits : Setter(), Fitting
        abstract class LeavesOut : Setter(), TooSpecific
        interface NeverNull : IUnmarkedPlayer { override func Play(): String }
        abstract class MayBeNull : WornTape(), NeverNull
        interface Nullable { func Play(): String? }
        interface Never : Nullable { override func Play(): String }
        open class Silent { func Play(): String? = null }
        open class OpenSilent { open func Play(): String? = null }
        abstract class MayBeNullInSilk : Silent(), Never
        abstract class CanBeOverridden : OpenSilent(), Never
        func Main() { }
        """,
        static reader =>
        {
            Assert.Equal(["P.get_Origin$bridge"], BridgesOf("Overrides"));
            Assert.Equal(["P.get_Origin$bridge"], BridgesOf("Fits"));
            Assert.Empty(BridgesOf("LeavesOut"));
            Assert.Equal(["System.IUnmarkedPlayer.Play$bridge"], BridgesOf("MayBeNull"));
            Assert.Equal(["Nullable.Play$bridge"], BridgesOf("MayBeNullInSilk"));
            Assert.Empty(BridgesOf("CanBeOverridden"));

            IEnumerable<string> BridgesOf(string type) => MetadataTestHelper.FindType(reader, type).GetMethods()
                .Select(method => reader.GetString(reader.GetMethodDefinition(method).Name))
                .Where(static name => name.EndsWith("$bridge", StringComparison.Ordinal));
        },
        TestReferences.WithLibrary);

    private const string Defaults = """
        interface Top {
            func F(n: Int = 2, m: Int = n): Any = n
            func Quiet() = 1
            var P: Any get() = 1
            private func Own(n: Int = 1) = n
        }
        interface Left : Top {
            override func F(n: Int, m: Int): String = "left"
            override func Quiet(): Int
            override var P: Any
                get() = 2
                set(value) { }
        }
        interface Lower : Left { override func F(n: Int, m: Int): String = "lower" }
        class Uses : Lower {
            override func Quiet() = 3
            func Calls(left: Left) { left.F(); super.F(1, 2) }
        }
        func Main() { }
        """;

    /// <summary>
    /// A member with a body has a slot of its own, unless it is <c>private</c>. One that overrides an inherited member has
    /// none: a generated method gives the slot of that member another body, or none, and the property has no row.
    /// </summary>
    [Fact]
    public void MemberWithABody_IsVirtual_AndAnOverrideFillsTheSlotOfAnother() => WithTypes(Defaults, static type =>
    {
        const MethodAttributes Fills = MethodAttributes.Virtual | MethodAttributes.Final;
        Assert.Equal([("F", NewVirtual), ("Own", default), ("Own$default", default), ("Quiet", NewVirtual), ("get_P", NewVirtual)], InheritanceOf(type("Top")));
        Assert.Equal(
            [
                ("F$super", default), ("Quiet$super", default), ("Top.F", Fills), ("Top.Quiet", Fills | MethodAttributes.Abstract), ("Top.get_P", Fills),
                ("get_P$super", default), ("set_P", NewVirtual),
            ],
            InheritanceOf(type("Left")));
        Assert.Equal([("F$super", default), ("Top.F", Fills)], InheritanceOf(type("Lower")));
        Assert.Equal(["P"], type("Top").GetProperties(Declared).Select(static property => property.Name));
        Assert.Empty(type("Left").GetProperties(Declared));

        Assert.True(type("Top").GetMethod("Own", Declared)!.IsPrivate);
        Assert.True(type("Left").GetMethod("F$super", Declared)!.IsPublic);
        // Nothing calls the one of an override without a body, which tells another assembly what the signature is.
        Assert.True(type("Left").GetMethod("Quiet$super", Declared)!.IsPrivate);
        Assert.Equal(typeof(int), type("Left").GetMethod("Quiet$super", Declared)!.ReturnType);
        var fills = type("Left").GetMethod("Top.F", Declared)!;
        Assert.True(fills.IsPrivate);
        Assert.Equal(typeof(object), fills.ReturnType);
        Assert.Equal(["CompilerGeneratedAttribute"], fills.CustomAttributes.Select(static attribute => attribute.AttributeType.Name));
    });

    /// <summary>
    /// The method that fills in omitted arguments is beside the declaration that has the default values.
    /// </summary>
    [Fact]
    public void DefaultValues_AreFilledInByAStaticMethodOfTheInterface() => WithTypes(Defaults, static type =>
    {
        const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var fills = Assert.Single(type("Top").GetMethods(Static));
        Assert.Equal("F$default", fills.Name);
        Assert.True(fills.IsPublic);
        Assert.Equal([type("Top"), typeof(int).MakeByRefType(), typeof(int).MakeByRefType(), typeof(int)], fills.GetParameters().Select(static parameter => parameter.ParameterType));
        Assert.Empty(type("Left").GetMethods(Static));
        Assert.Equal([(true, 2), (false, DBNull.Value)], type("Top").GetMethod("F")!.GetParameters().Select(static parameter => (parameter.IsOptional, parameter.RawDefaultValue)));
    });

    /// <summary>
    /// An interface that a more visible class lists, the types that its overrides show, and the types around them that hide
    /// them, are visible in the whole assembly.
    /// </summary>
    [Theory]
    [InlineData("private interface I { func F(n: Int = 1) = n }; private class C : I", TypeAttributes.NestedPrivate)]
    [InlineData("private interface I; class C : I", TypeAttributes.NestedAssembly)]
    [InlineData("private interface I; private interface J : I; class C : J", TypeAttributes.NestedAssembly)]
    [InlineData("protected interface I; protected class C : I", TypeAttributes.NestedFamily)]
    [InlineData("protected interface I; class C : I", TypeAttributes.NestedFamORAssem)]
    [InlineData("internal interface I; class C : I", TypeAttributes.NestedAssembly)]
    [InlineData("interface I; class C : I", TypeAttributes.NestedPublic)]
    [InlineData("private class In { interface I }; class C : In.I", TypeAttributes.NestedPublic, TypeAttributes.NestedAssembly)]
    [InlineData("private class In { interface I; class C : I }", TypeAttributes.NestedPublic, TypeAttributes.NestedPrivate)]
    [InlineData("private open class In; private interface I : Top { override func F(): In = In() }; class C : I", TypeAttributes.NestedAssembly, TypeAttributes.NestedAssembly)]
    [InlineData("private open class In; private interface I : Top { override var P: In get() = In() }; class C : I", TypeAttributes.NestedAssembly, TypeAttributes.NestedAssembly)]
    [InlineData("private open class In; private interface I { private func G(): In = In() }; class C : I", TypeAttributes.NestedAssembly, TypeAttributes.NestedPrivate)]
    [InlineData("private interface I { func F(n: Int = 1) = n }; struct S : I", TypeAttributes.NestedAssembly)]
    [InlineData("private interface I; private struct S : I", TypeAttributes.NestedPrivate)]
    public void InterfaceOfAMoreVisibleClass_IsVisibleInTheAssembly(string members, TypeAttributes ofInterface, TypeAttributes? around = null)
        => WithTypes($"interface Top {{ func F(): Any = 1; var P: Any get() = 1 }}\nopen class Outer {{ {members} }}\nfunc Main() {{ }}", type =>
        {
            Assert.Equal(ofInterface, type("I").Attributes & TypeAttributes.VisibilityMask);
            if (around is { } ofClass)
                Assert.Equal(ofClass, type("In").Attributes & TypeAttributes.VisibilityMask);
        });

    /// <summary>
    /// A call of an override in an interface names the member that has the slot, and one on <c>super</c> the body itself.
    /// </summary>
    [Fact]
    public void CallOfAnOverrideInAnInterface_NamesWhatItOverrides()
        => ILReader.AssertInOrder(ILReader.Instructions(Defaults, "Calls"), "call F$default", "callvirt F", "castclass String", "call F$super");

    private const string Structs = """
        interface Top { func Quiet() { } }
        interface Source : Top {
            func Read(): Any
            func Step(by: Int = Count)
            let Last: Any
            let Name: Any
            var Count: Int
        }
        struct Words(override let Last: String, override let Name: Any, override var Count: Int) : Source {
            override mutating func Read(): String { Count += 1; return Last }
            override mutating func Step(by: Int) { Count += by }
            func Own() { }
        }
        struct Plain(let X: Int) : Top {
            func Calls() { Quiet() }
            func CallsSuper() { super.Quiet() }
        }
        func Changes(): Int { var words = Words("", 1, 1); words.Read(); words.Step(2); words.Count = 2; return words.Count }
        func Fills() { var words = Words("", 1, 1); words.Step() }
        func Converts(words: Words): Source = words
        func Main() { }
        """;

    /// <summary>
    /// A struct lists its interfaces after <c>IEquatable</c>, and a method of it implements a member as one of a class that
    /// cannot be extended does.
    /// </summary>
    [Fact]
    public void StructWithInterfaces_ImplementsThemAsASealedClassDoes() => WithTypes(Structs, static type =>
    {
        const MethodAttributes Final = NewVirtual | MethodAttributes.Final;
        Assert.Equal(["IEquatable`1", "Source", "Top"], type("Words").GetInterfaces().Select(static @interface => @interface.Name).Order(StringComparer.Ordinal));
        Assert.Equal(
            [
                ("Own", default), ("Read", Final), ("Source.Read$bridge", Final), ("Source.get_Last$bridge", Final), ("Step", Final),
                ("get_Count", Final), ("get_Last", Final), ("get_Name", Final), ("set_Count", Final),
            ],
            InheritanceOf(type("Words")).Where(static method => method.Name is not ("Copy" or "Copy$default" or "Equals" or "GetHashCode" or "ToString")));

        // A method that changes the struct is not marked 'readonly', and neither is the one that calls it for the interface.
        Assert.Equal(
            ["Read", "Source.Read$bridge", "Step", "set_Count"],
            type("Words").GetMethods(Declared)
                .Where(static method => !method.CustomAttributes.Any(static attribute => attribute.AttributeType.Name == "IsReadOnlyAttribute"))
                .Select(static method => method.Name).Order(StringComparer.Ordinal));
        Assert.Equal(typeof(object), type("Words").GetMethod("Source.Read$bridge", Declared)!.ReturnType);
        Assert.Contains(type("Plain").CustomAttributes, static attribute => attribute.AttributeType.Name == "IsReadOnlyAttribute");
    });

    /// <summary>
    /// A member of the struct itself runs on its address. A default of an interface runs on a boxed copy, which the runtime
    /// makes unless it is called on <c>super</c>.
    /// </summary>
    [Fact]
    public void CallOnAStruct_IsBoxedOnlyForSuper()
    {
        var changes = ILReader.Instructions(Structs, "Changes");
        // The one box is the argument for the property of type 'Any'.
        Assert.Equal(["box Int32"], changes.Where(static instruction => instruction.StartsWith("box", StringComparison.Ordinal)));
        ILReader.AssertInOrder(changes, "call Read", "call Step", "call set_Count", "call get_Count");

        Assert.Equal(["ldarg.0", "constrained. Plain", "callvirt Quiet", "ret"], ILReader.Instructions(Structs, "Calls"));
        Assert.Equal(["ldarg.0", "ldobj Plain", "box Plain", "call Quiet", "ret"], ILReader.Instructions(Structs, "CallsSuper"));
        ILReader.AssertInOrder(ILReader.Instructions(Structs, "Fills"), "ldobj Words", "box Words", "call Step$default", "call Step");
        Assert.Single(ILReader.Instructions(Structs, "Converts"), "box Words");
    }

    private const string Explicit = """
        interface Top { func F(): Any; let P: Any; func Other() }
        interface Low : Top { override func F(): String; var Q: Int }
        class Outer { interface A { func F(n: Int = 1): Int } }
        open class C : Low, Outer.A {
            override func Low.F(): String = "a"
            override func Outer.A.F(n: Int): Int = n
            func F() { }
            override let Top.P: String = "b"
            override var Low.Q: Int = 1
            override func Other() { }
        }
        interface I : Low { override func Low.F(): String = "i"; override var Low.Q: Int
            get() = 2
            set(v) { } }
        struct S : Outer.A { override func Outer.A.F(n: Int): Int = n }
        struct Changes(var N: Int) : Outer.A { override mutating func Outer.A.F(n: Int): Int { N += n; return N } }
        class Sub : C() { override func Other() { } }
        open class Like : C() { open func Q() { }; override func Other() { } }
        interface Two : Low { override func F(): String; }
        func Main() { }
        """;

    /// <summary>
    /// An explicit implementation is what a C# compiler emits: a <c>private</c> <c>final</c> method in a slot of its own, or in
    /// an interface in none, that is named after the interface and has the signature of the member. The property and its field
    /// have names like it.
    /// </summary>
    [Fact]
    public void ExplicitImplementation_IsPrivateAndNamedAfterTheInterface() => WithTypes(Explicit, static type =>
    {
        const MethodAttributes Final = NewVirtual | MethodAttributes.Final;
        Assert.Equal(
            [
                ("F", default), ("Low.F", Final), ("Low.F$super", default), ("Low.get_Q", Final), ("Low.get_Q$super", default),
                ("Low.set_Q", Final), ("Low.set_Q$super", default), ("Other", NewVirtual), ("Outer.A.F", Final), ("Outer.A.F$super", default),
                ("Top.get_P", Final), ("Top.get_P$super", default),
            ],
            InheritanceOf(type("C")));
        Assert.Equal(["Low.Q", "Top.P"], type("C").GetProperties(Declared).Select(static property => property.Name).Order(StringComparer.Ordinal));
        Assert.Equal(["<Low.Q>k__BackingField", "<Top.P>k__BackingField"], type("C").GetFields(Declared).Select(static field => field.Name).Order(StringComparer.Ordinal));
        foreach (var method in type("C").GetMethods(Declared).Where(static method => method.Name.Contains('.', StringComparison.Ordinal)))
        {
            // A class in another assembly may have to call the second method for each.
            Assert.Equal(method.Name.EndsWith("$super", StringComparison.Ordinal), method.IsPublic);
            Assert.Equal(!method.IsPublic, method.IsPrivate);
            Assert.True(method.IsHideBySig);
        }

        // The type of the member is the one of the slot that the runtime matches it with.
        Assert.Equal(typeof(object), type("C").GetMethod("Low.F", Declared)!.ReturnType);
        Assert.Equal(typeof(object), type("C").GetProperty("Top.P", Declared)!.PropertyType);
        Assert.Equal(typeof(string), type("C").GetField("<Top.P>k__BackingField", Declared)!.FieldType);
        Assert.Empty(type("C").GetMethod("Low.F", Declared)!.CustomAttributes);
        var parameter = Assert.Single(type("C").GetMethod("Outer.A.F", Declared)!.GetParameters());
        Assert.Equal(("n", false), (parameter.Name, parameter.IsOptional));

        const MethodAttributes Fills = MethodAttributes.Virtual | MethodAttributes.Final;
        Assert.Equal(
            [("Low.F", Fills), ("Low.F$super", default), ("Low.get_Q", Fills), ("Low.get_Q$super", default), ("Low.set_Q", Fills), ("Low.set_Q$super", default)],
            InheritanceOf(type("I")));
        // A type in another assembly may have to call it, and it has the type that the program says.
        var forwarder = type("I").GetMethod("Low.F$super", Declared)!;
        Assert.Equal((true, typeof(string)), (forwarder.IsPublic, forwarder.ReturnType));
        Assert.Equal(["CompilerGeneratedAttribute"], forwarder.CustomAttributes.Select(static attribute => attribute.AttributeType.Name));
        Assert.Equal(["Low.Q"], type("I").GetProperties(Declared).Select(static property => property.Name));

        Assert.Equal(["IsReadOnlyAttribute"], type("S").GetMethod("Outer.A.F", Declared)!.CustomAttributes.Select(static attribute => attribute.AttributeType.Name));
        Assert.Contains(type("S").CustomAttributes, static attribute => attribute.AttributeType.Name == "IsReadOnlyAttribute");
        Assert.Empty(type("Changes").GetMethod("Outer.A.F", Declared)!.CustomAttributes);
        Assert.DoesNotContain(type("Changes").CustomAttributes, static attribute => attribute.AttributeType.Name == "IsReadOnlyAttribute");
    });

    /// <summary>
    /// Another assembly reads from the name whether the class leaves the member out, inherits its body, or lists the interface too.
    /// </summary>
    [Fact]
    public void BridgeOfAnAbstractClass_IsNamedForWhatItLeadsTo() => MetadataTestHelper.Inspect(
        """
        public interface A { func F(): Any }
        public interface B { func F(): String }
        public interface V { var W: Any get() = "" }
        public interface G { func get_W(): Any }
        public abstract class ToAbstract : A, B
        public abstract class Listed : V, G
        public open class Base : V
        public abstract class Inherited : Base(), G
        func Main() { }
        """,
        static reader =>
        {
            Assert.Equal(["A.F$left -> F"], ImplementationsOf(reader, "ToAbstract"));
            Assert.Equal(["V.get_W$listed -> get_W"], ImplementationsOf(reader, "Listed"));
            Assert.Equal(["V.get_W$left -> get_W"], ImplementationsOf(reader, "Inherited"));
        });

    /// <summary>
    /// A class that lists an interface again keeps the explicit implementation of a base class, also where the property of that is
    /// never null and the setter of the C# interface takes null.
    /// </summary>
    [Fact]
    public void ExplicitImplementationInALibrary_HasBridgesWhateverTheSetterSaysAboutNull()
    {
        const string Library = """
            import System
            public open class E : NarrowSureSlot(), ISureTextSlot { override var ISureTextSlot.Slot: String = "e" }
            public open class H : E() { override var Slot: String = "h" }
            func Main() { }
            """;
        using var library = new SilkLibrary("Library", Library, TestReferences.WithLibrary);
        MetadataTestHelper.Inspect(
            """
            import System
            class Listed : H(), ISureTextSlot
            abstract class Abstract : H(), ISureTextSlot
            func Main() { }
            """,
            static reader =>
            {
                foreach (var type in (string[])["Listed", "Abstract"])
                {
                    Assert.Equal(
                        ["System.ISureTextSlot.get_Slot$left", "System.ISureTextSlot.set_Slot$left"],
                        MetadataTestHelper.FindType(reader, type).GetMethods().Select(method => NameOf(reader, method)).Where(static name => name.Contains('$', StringComparison.Ordinal)));
                }
            },
            library.Options);
    }

    /// <summary>
    /// The abstract method and the member of the base class have a slot each. A subclass that runs something else for the first
    /// has a bridge that gives the second back, and one that overrides both needs a bridge only where another one is in the way.
    /// </summary>
    [Fact]
    public void AbstractMemberBesideOneOfABaseClass_HasASlotOfItsOwn() => MetadataTestHelper.Inspect(
        """
        public interface I { func F(): String }
        public open class Base { open func F(): Any = "" }
        public abstract class Leaves : Base(), I
        public open class Overrides : Leaves() { override func F(): String = "" }
        public open class Explicit : Leaves(), I { override func I.F(): String = "" }
        public open class OverridesBase : Explicit() { override func F(): Any = "" }
        public open class Below : Explicit(), I { override func F(): String = "" }
        func Main() { }
        """,
        static reader =>
        {
            Assert.Equal(["Base.F -> F"], ImplementationsOf(reader, "Leaves"));
            Assert.Empty(ImplementationsOf(reader, "Overrides"));
            Assert.Equal(["Base.F -> F", "I.F -> F", "Leaves.F -> F"], ImplementationsOf(reader, "Explicit"));
            Assert.Empty(ImplementationsOf(reader, "OverridesBase"));
            Assert.Equal(["Base.F -> F"], ImplementationsOf(reader, "Below"));
        });

    /// <summary>
    /// Each has one <c>MethodImpl</c>, for a member that overrides no other. A subclass inherits it and gets nothing, unless it
    /// has a public method that the runtime might take for the member.
    /// </summary>
    [Fact]
    public void ExplicitImplementation_HasOneMethodImplementation()
    {
        MetadataTestHelper.Inspect($"namespace N\n{Explicit}", static reader =>
        {
            Assert.Equal(["N.Low.F -> F", "N.Low.get_Q -> get_Q", "N.Low.set_Q -> set_Q", "N.Outer.A.F -> F", "N.Top.get_P -> get_P"], ImplementationsOf(reader, "C"));
            Assert.Equal(["N.Low.F -> F", "N.Low.get_Q -> get_Q", "N.Low.set_Q -> set_Q"], ImplementationsOf(reader, "I"));
            Assert.Equal(["N.Outer.A.F -> F"], ImplementationsOf(reader, "S"));
            Assert.Empty(ImplementationsOf(reader, "Sub"));
            Assert.Empty(ImplementationsOf(reader, "Like"));
        });
        MetadataTestHelper.Inspect(
            """
            interface A { func F(): String; func G() }
            interface I : A { override func A.F(): String = "" }
            abstract class C : A { override func A.F(): String = "" }
            abstract class D : I
            open class OfC : C() { override func G() { }; open func F(): String = "" }
            open class OfD : D() { override func G() { }; open func F(): String = "" }
            open class Other : C() { override func G() { }; open func F(): Any = "" }
            abstract class Whole : A { override func A.F(): String = ""; override func A.G() { } }
            open class OfWhole : Whole() { open func F(): String = "" }
            interface W : A { override func A.F(): String = ""; override func A.G() { } }
            abstract class OfW : W
            open class OfOfW : OfW() { open func F(): String = "" }
            open class OfI : I { override func G() { } }
            open class OfOfI : OfI() { open func F(): String = "" }
            func Main() { }
            """,
            static reader =>
            {
                Assert.Equal(["A.F -> F"], ImplementationsOf(reader, "C"));
                Assert.Equal(["A.F$left -> F"], ImplementationsOf(reader, "OfC"));
                Assert.Equal(["A.F$left -> F"], ImplementationsOf(reader, "OfD"));
                Assert.Empty(ImplementationsOf(reader, "Other"));

                Assert.Equal(["A.F$left -> F"], ImplementationsOf(reader, "OfWhole"));
                // It does not list the interface for a bridge: the runtime would match its methods with the other members, too.
                Assert.Empty(MetadataTestHelper.FindType(reader, "OfWhole").GetInterfaceImplementations());
                Assert.Equal(["A.F$left -> F"], ImplementationsOf(reader, "OfOfW"));
                Assert.Empty(MetadataTestHelper.FindType(reader, "OfOfW").GetInterfaceImplementations());
                // Below a class that is not abstract, the runtime does not look again.
                Assert.Empty(ImplementationsOf(reader, "OfOfI"));
                Assert.Equal(["A.F", "A.F$super"], MethodsOf(reader, "C"));
                Assert.Equal(["A.F", "A.F$super"], MethodsOf(reader, "I"));
            });

        static string[] MethodsOf(MetadataReader reader, string type) =>
        [
            .. MetadataTestHelper.FindType(reader, type).GetMethods()
                .Select(method => NameOf(reader, method))
                .Where(static name => name.StartsWith("A.", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal),
        ];
    }

    /// <summary>
    /// An abstract class leaves out a member that its base class has a default for, so a bridge leads to its abstract member. The
    /// classes below that add nothing have neither a bridge nor a row for the interface, also in another assembly.
    /// </summary>
    [Fact]
    public void MemberLeftOutAgain_HasOneBridge()
    {
        const string Library = """
            public interface A { func F(): String; let P: String }
            public interface K : A { override func A.F() = "K"; override var A.P: String get() = "K" }
            public interface E { func F(): String; let P: String }
            public interface O : K, E { override func F(): String; override var P: String }
            public abstract class C0 : K, E
            public abstract class C1 : C0(), O
            public abstract class W : C1()
            """;
        const string Program = "\npublic abstract class W2 : W()\nfunc Main() { }";
        MetadataTestHelper.Inspect(Library + Program, static reader =>
        {
            Assert.Equal(["A.F$left", "A.get_P$left"], BridgesOf(reader, "C1"));
            AssertAddsNothing(reader, "W");
            AssertAddsNothing(reader, "W2");
        });
        using var library = new SilkLibrary("Lib", $"{Library}\nfunc Main() {{ }}");
        MetadataTestHelper.Inspect(Program, static reader => AssertAddsNothing(reader, "W2"), library.Options);

        static void AssertAddsNothing(MetadataReader reader, string type)
        {
            Assert.Empty(BridgesOf(reader, type));
            Assert.Empty(MetadataTestHelper.FindType(reader, type).GetInterfaceImplementations());
        }

        static string[] BridgesOf(MetadataReader reader, string type) =>
        [
            .. MetadataTestHelper.FindType(reader, type).GetMethods()
                .Select(method => NameOf(reader, method))
                .Where(static name => name.StartsWith("A.", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal),
        ];
    }

    private static string[] ImplementationsOf(MetadataReader reader, string type) =>
    [
        .. MetadataTestHelper.FindType(reader, type).GetMethodImplementations()
            .Select(reader.GetMethodImplementation)
            .Select(row => $"{NameOf(reader, row.MethodBody)} -> {NameOf(reader, row.MethodDeclaration)}")
            .Order(StringComparer.Ordinal),
    ];

    private static string NameOf(MetadataReader reader, EntityHandle method) => reader.GetString(reader.GetMethodDefinition((MethodDefinitionHandle)method).Name);

    private const string OfDotNet = """
        import System
        interface Tool : ICloneable { func End() { } }
        open class Page { func Dispose() { } }
        open class Same : ICloneable { override func Clone(): Any = 1 }
        class Narrow : Tool { override func Clone(): Narrow = self }
        class Inherits : Page(), IDisposable
        struct Value : IDisposable, ICloneable {
            override func Dispose() { }
            override func Clone(): Any = self
        }
        interface Quiet : IDisposable { override func Dispose() { } }
        interface Loud : IDisposable { override func Dispose() }
        class Error(override let Message: String) : Exception(Message)
        func Main() { }
        """;

    /// <summary>
    /// The methods that implement or override a .NET member are like those for a member of the program.
    /// </summary>
    [Fact]
    public void MembersOfDotNetTypes_AreImplementedLikeThoseOfTheProgram() => WithTypes(OfDotNet, static type =>
    {
        const MethodAttributes Bridge = NewVirtual | MethodAttributes.Final;
        Assert.Equal([typeof(ICloneable)], type("Tool").GetInterfaces());
        Assert.Equal([("Clone", NewVirtual)], InheritanceOf(type("Same")));
        Assert.Equal([("Clone", Bridge), ("System.ICloneable.Clone$bridge", Bridge)], InheritanceOf(type("Narrow")));
        Assert.Equal([("System.IDisposable.Dispose$bridge", Bridge)], InheritanceOf(type("Inherits")));
        Assert.Contains(("Dispose", Bridge), InheritanceOf(type("Value")));
        Assert.Contains(("Clone", Bridge), InheritanceOf(type("Value")));
        Assert.Equal([("Dispose$super", default), ("System.IDisposable.Dispose", MethodAttributes.Virtual | MethodAttributes.Final)], InheritanceOf(type("Quiet")));
        Assert.Equal(
            [("Dispose$super", default), ("System.IDisposable.Dispose", MethodAttributes.Virtual | MethodAttributes.Final | MethodAttributes.Abstract)],
            InheritanceOf(type("Loud")));
        Assert.Equal([("get_Message", MethodAttributes.Virtual)], InheritanceOf(type("Error")));

        var bridge = type("Narrow").GetMethod("System.ICloneable.Clone$bridge", Declared)!;
        Assert.Equal((true, typeof(object)), (bridge.IsPrivate, bridge.ReturnType));
        Assert.Equal(["CompilerGeneratedAttribute"], bridge.CustomAttributes.Select(static attribute => attribute.AttributeType.Name));
    });

    /// <summary>
    /// An explicit implementation of a .NET member is the method that a C# compiler emits.
    /// </summary>
    [Fact]
    public void ExplicitImplementationOfADotNetMember_IsWhatCSharpEmits()
    {
        const string Source = """
            import System
            class Stream : IDisposable, ICloneable {
                override func IDisposable.Dispose() { }
                func Dispose(n: Int) { }
                override func ICloneable.Clone(): String = ""
            }
            func Main() { }
            """;
        WithTypes(Source, static type =>
        {
            const MethodAttributes Final = NewVirtual | MethodAttributes.Final;
            Assert.Equal([("Dispose", default), ("System.ICloneable.Clone", Final), ("System.IDisposable.Dispose", Final)], InheritanceOf(type("Stream")));
            var dispose = type("Stream").GetMethod("System.IDisposable.Dispose", Declared)!;
            Assert.Equal((true, true), (dispose.IsPrivate, dispose.IsHideBySig));
            Assert.Empty(dispose.CustomAttributes);
            Assert.Equal(typeof(object), type("Stream").GetMethod("System.ICloneable.Clone", Declared)!.ReturnType);
            Assert.Equal([dispose], type("Stream").GetInterfaceMap(typeof(IDisposable)).TargetMethods);
        });
        MetadataTestHelper.Inspect(Source, static reader => Assert.Equal(
            ["System.ICloneable.Clone -> System.ICloneable.Clone", "System.IDisposable.Dispose -> System.IDisposable.Dispose"],
            MetadataTestHelper.FindType(reader, "Stream").GetMethodImplementations()
                .Select(reader.GetMethodImplementation)
                .Select(row => (
                    Body: reader.GetMethodDefinition((MethodDefinitionHandle)row.MethodBody),
                    Declaration: reader.GetMemberReference((MemberReferenceHandle)row.MethodDeclaration)))
                .Select(row => (row.Body, row.Declaration, Interface: reader.GetTypeReference((TypeReferenceHandle)row.Declaration.Parent)))
                .Select(row => $"{reader.GetString(row.Body.Name)} -> {reader.GetString(row.Interface.Namespace)}.{reader.GetString(row.Interface.Name)}.{reader.GetString(row.Declaration.Name)}")
                .Order(StringComparer.Ordinal)));
    }

    private static (string Name, MethodAttributes Attributes)[] InheritanceOf(Type type)
        => [.. type.GetMethods(Declared).Select(static method => (method.Name, method.Attributes & Inheritance)).OrderBy(static method => method.Name, StringComparer.Ordinal)];

    private static void WithTypes(string source, Action<Func<string, Type>> inspect)
        => ProgramRunner.WithLoadedProgram(source, program => inspect(name => program.Assembly.GetTypes().Single(type => type.Name == name)));
}

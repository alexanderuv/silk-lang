using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Tests.Binding;
using Silk.Testing;

namespace Silk.Compiler.Tests.Symbols;

/// <summary>
/// Every kind of symbol answers a question that all of them share as its declaration says: in the program, in an assembly
/// that Silk emitted from the same declaration, and in C#.
/// </summary>
public sealed class SharedAnswersTests : IDisposable
{
    private const string Source = """
        public open class Base(public open var Size: Int) {
            public init() : self(1) { }
            public func Plain(): Int = 1
            public open func Open(): Int = 1
            protected open var Kept: Int = 1
        }
        public open class Derived : Base() {
            public final override func Open(): Int = 2
            public override var Size: Int = 2
        }
        public open class Last : Base() { public final override var Size: Int = 3 }
        public interface Shape { func Area(): Int; let Sides: Int }
        public interface Flat : Shape { override var Sides: Int get() = 4 }
        public class Square : Shape { override func Shape.Area(): Int = 1; override let Shape.Sides: Int = 4 }
        public abstract class Idle : Shape { public abstract func Rest(): Int; public abstract let Name: String }
        public struct Point(public let X: Int) { public func Sum(): Int = X }
        public struct Counter(public var Count: Int)
        public class Nulls(public let Known: String, public let Maybe: String?, public let MaybeNumber: Int?)
        public abstract class Outer { public class Shown; protected open class Inner { public class Innermost } }
        func Main() { }
        """;

    private readonly SilkLibrary _library = new("Lib", Source);

    public void Dispose() => _library.Dispose();

    [Theory]
    [InlineData("Base", "Plain", "")]
    [InlineData("Base", "Open", "overridable")]
    [InlineData("Base", "get_Size", "special overridable of Size")]
    [InlineData("Base", "set_Size", "special overridable of Size")]
    [InlineData("Base", "get_Kept", "special overridable of Kept")]
    [InlineData("Base", "set_Kept", "special overridable of Kept")]
    [InlineData("Derived", "Open", "")]
    [InlineData("Derived", "get_Size", "special overridable of Size")]
    [InlineData("Shape", "Area", "overridable")]
    [InlineData("Shape", "get_Sides", "special overridable of Sides")]
    [InlineData("Flat", "get_Sides", "special overridable of Sides")]
    [InlineData("Point", "Sum", "")]
    [InlineData("Point", "get_X", "special of X")]
    public void Function_IsTheSameInTheProgramAndInALibrary(string type, string name, string expected)
    {
        var inProgram = FunctionOf(type, name);
        var inLibrary = MethodOf(TypeOf(_library.Options, "", type), name);

        Assert.Equal(expected, Describe(inProgram));
        Assert.Equal(expected, Describe(inLibrary));
    }

    [Theory]
    [InlineData("Counter", "set_Count", true)]
    [InlineData("Counter", "get_Count", false)]
    [InlineData("Point", "Sum", false)]
    [InlineData("Base", "set_Size", false)]
    [InlineData("Shape", "get_Sides", false)]
    public void ChangeOfAStruct_IsTheSameInTheProgramAndInALibrary(string type, string name, bool expected)
    {
        Assert.Equal(expected, FunctionOf(type, name).MayChangeStruct);
        Assert.Equal(expected, MethodOf(TypeOf(_library.Options, "", type), name).MayChangeStruct);
    }

    [Theory]
    [InlineData("Spot", "set_Y", true)]
    [InlineData("Spot", "Move", true)]
    [InlineData("Spot", "set_Last", false)]
    [InlineData("Spot", ".ctor", false)]
    [InlineData("SpotReference", "set_X", false)]
    [InlineData("Sum", "op_Addition", false)]
    [InlineData("Workshop", "set_Level", false)]
    [InlineData("IDisposable", "Dispose", true)]
    public void ChangeOfAStructOfAnotherLanguage(string type, string name, bool expected)
        => Assert.Equal(expected, MethodOf(TypeOf(TestReferences.WithLibrary, "System", type), name).MayChangeStruct);

    [Fact]
    public void AccessorOfAnExplicitImplementation_BelongsToItsProperty()
    {
        ValueMemberSymbol[] properties = [.. DeclaredType("Square").ExplicitMembers.OfType<PropertySymbol>(), .. TypeOf(_library.Options, "", "Square").ExplicitMembers.OfType<MetadataProperty>()];

        Assert.Equal(2, properties.Length);
        Assert.All(properties, static property => Assert.Same(property, property.GetMethod!.Property));
    }

    [Fact]
    public void Constructor_IsTheSameInTheProgramAndInALibrary()
    {
        FunctionSymbol[] constructors = [.. DeclaredType("Base").Constructors, .. TypeOf(_library.Options, "", "Base").Methods.Where(static method => method.Name == MetadataMethod.ConstructorName)];

        Assert.Equal(4, constructors.Length);
        Assert.All(constructors, static constructor => Assert.Equal("constructor special", Describe(constructor)));
    }

    [Theory]
    [InlineData("Signatures", "Same", "overridable")]
    [InlineData("Signatures", "get_Item", "special overridable of Item")]
    [InlineData("OtherSignatures", "Static", "static")]
    [InlineData("OtherSignatures", "Generic", "overridable <T>")]
    [InlineData("Sum", "op_Addition", "static special")]
    [InlineData("Environment", "get_CommandLine", "static special of CommandLine")]
    [InlineData("Workshop", "get_Benches", "special of Benches")]
    [InlineData("Workshop", "set_Level", "special overridable of Level")]
    [InlineData("Workshop", "get_Item", "special overridable of Item")]
    [InlineData("Workshop", "set_Rank", "special overridable of Rank")]
    public void FunctionOfAnotherLanguage(string type, string name, string expected)
        => Assert.Equal(expected, Describe(MethodOf(TypeOf(TestReferences.WithLibrary, "System", type), name)));

    [Theory]
    [InlineData("Base", "Plain", ModifierAdvice.NotOpen)]
    [InlineData("Base", "Open", null)]
    [InlineData("Base", "Size", null)]
    [InlineData("Derived", "Open", ModifierAdvice.MarkedFinal)]
    [InlineData("Last", "Size", ModifierAdvice.MarkedFinal)]
    public void ReasonNotToOverride_IsTheSameInTheProgramAndInALibrary(string type, string name, string? expected)
    {
        foreach (var members in new[] { DeclaredType(type).InstanceMembers, TypeOf(_library.Options, "", type).InstanceMembers })
        {
            var member = Assert.Single(members, member => member.Name == name);
            var accessors = member is ValueMemberSymbol property ? AccessorsOf(property) : [];
            Assert.All(accessors.Prepend(member), own => Assert.Equal((expected, expected == ModifierAdvice.MarkedFinal), (own.ReasonNotToOverride, own.IsFinal)));
        }
    }

    /// <summary>
    /// An indexer as a function is no accessor, but stands for its property and can be overridden as that can.
    /// </summary>
    [Theory]
    [InlineData("System.Collections", "ArrayList", "overridable of Item")]
    [InlineData("System.Collections", "IList", "overridable of Item")]
    [InlineData("System", "String", "of Chars")]
    public void IndexerOfAnotherLanguage(string @namespace, string type, string expected)
    {
        var indexer = Assert.Single(TypeOf(TestReferences.WithLibrary, @namespace, type).Indexers);
        Assert.Equal(expected, Describe(indexer));
        Assert.Equal(indexer.Property.ReasonNotToOverride, indexer.ReasonNotToOverride);
    }

    [Fact]
    public void FunctionWithoutADeclaration()
    {
        Assert.Equal("static", Describe(new FunctionSymbol("Main", [], TypeSymbol.Unit)));
        Assert.Equal("", Describe(new ArraySubscript(new ArrayTypeSymbol(TypeSymbol.Int))));
        Assert.Equal("", Describe(NumericConversion.Find(TypeSymbol.Int, "ToLong")!));
        Assert.Equal("constructor special", Describe(new ZeroValueConstructor(TypeOf(CompilationOptions.Default, "System", "DateTime"))));
    }

    [Fact]
    public void ExplicitMember_HasTheNameOfItsInterface()
    {
        foreach (var members in new[] { DeclaredType("Square").ExplicitMembers, TypeOf(_library.Options, "", "Square").ExplicitMembers })
            Assert.Equal(["Area of Shape", "Sides of Shape"], members.Select(static member => $"{member.ExplicitName?.Member} of {member.ExplicitName?.Interface}"));

        Assert.Null(FunctionOf("Base", "Open").ExplicitName);
    }

    [Fact]
    public void Property_KnowsTheOneThatItOverrides()
    {
        ValueMemberSymbol[] properties = [Assert.Single(DeclaredType("Derived").Properties), Assert.Single(TypeOf(_library.Options, "", "Derived").Properties)];

        Assert.All(properties, static property =>
        {
            Assert.Equal("Base", property.Overridden?.ContainingType?.Name);
            Assert.Null(property.Overridden?.Overridden);
        });
    }

    [Theory]
    [InlineData("Base", "Plain", "")]
    [InlineData("Derived", "Size", "")]
    [InlineData("Shape", "Area", "abstract")]
    [InlineData("Shape", "Sides", "abstract")]
    [InlineData("Idle", "Rest", "abstract")]
    [InlineData("Idle", "Name", "abstract")]
    [InlineData("Idle", "Area", "abstract left out")]
    [InlineData("Idle", "Sides", "abstract left out")]
    [InlineData("Square", "Area", "explicit")]
    [InlineData("Square", "Sides", "explicit")]
    public void Member_IsTheSameInTheProgramAndInALibrary(string type, string name, string expected)
    {
        var (inProgram, inLibrary) = (DeclaredType(type), TypeOf(_library.Options, "", type));
        IEnumerable<MemberSymbol> leftOut = inProgram is ClassSymbol @class ? @class.LeftOutMembers : [];

        Assert.Equal(expected, Describe(inProgram.InstanceMembers.Concat(inProgram.ExplicitMembers).Concat(leftOut)));
        Assert.Equal(expected, Describe(inLibrary.InstanceMembers.Concat(inLibrary.ExplicitMembers)));

        string Describe(IEnumerable<MemberSymbol> members)
        {
            var member = Assert.Single(members, member => member.SimpleName == name);
            string?[] answers =
            [
                member.IsAbstract ? "abstract" : null,
                member.IsLeftOut ? "left out" : null,
                member.IsExplicit ? "explicit" : null,
            ];
            return string.Join(' ', answers.OfType<string>());
        }
    }

    [Theory]
    [InlineData("Known", "never null")]
    [InlineData("Maybe", "may be null")]
    [InlineData("MaybeNumber", "never null")]
    public void PropertyAndItsGetter_SayTheSameAboutNull(string name, string expected)
    {
        foreach (var property in new ValueMemberSymbol?[] { DeclaredType("Nulls").FindProperty(name), TypeOf(_library.Options, "", "Nulls").FindProperty(name) })
        {
            Assert.Equal(expected, DescribeNull(property!));
            Assert.Equal(expected, DescribeNull(property!.GetMethod!));
        }
    }

    /// <summary>
    /// A member of another language that says nothing about null may return it.
    /// </summary>
    [Theory]
    [InlineData("System", "Environment", "GetEnvironmentVariable", "may be null")]
    [InlineData("System", "Object", "GetType", "never null")]
    [InlineData("System", "LegacyFiller", "Level", "may be null")]
    public void NullOfAnotherLanguage(string @namespace, string type, string name, string expected)
        => Assert.Equal(expected, DescribeNull(TypeOf(TestReferences.WithLibrary, @namespace, type).Methods.First(method => method.Name == name)));

    /// <summary>
    /// Neither is known of a value that there is not, or whose type has an error.
    /// </summary>
    [Fact]
    public void NullOfAMemberWithoutAKnownValue()
    {
        var broken = BinderTestHelper.Bind("class Broken { func Unknown(): Missing = 1; func Inferred() = Inferred(); let Lost = Lost }").Program.Types.Single().Symbol;

        Assert.Equal(3, broken.InstanceMembers.Count());
        Assert.All(broken.InstanceMembers, static member => Assert.Equal("", DescribeNull(member)));
        Assert.Equal("", DescribeNull(TypeOf(TestReferences.WithLibrary, "System", "Mailbox").FindProperty("Letter")!));
    }

    [Theory]
    [InlineData("Text", "never null")]
    [InlineData("Alias", "may be null")]
    public void NullOfAField(string name, string expected)
        => Assert.Equal(expected, DescribeNull(TypeOf(TestReferences.WithLibrary, "System", "ByReference").FindValueMember(name)!));

    [Fact]
    public void MethodsOfAMember_AreItselfOrItsAccessors()
    {
        var library = TypeOf(_library.Options, "", "Base");
        foreach (var (method, property) in new (MemberSymbol, MemberSymbol)[] { (FunctionOf("Base", "Open"), DeclaredType("Base").Properties[0]), (library.Methods.Single(static method => method.Name == "Open"), library.Properties[0]) })
        {
            Assert.Same(method, Assert.Single(method.Methods));
            Assert.Equal(["get_Size", "set_Size"], property.Methods.Select(static accessor => accessor.Name));
            Assert.True(property.HasSetter);
            Assert.False(method.HasSetter);
        }

        var indexer = Assert.Single(TypeOf(TestReferences.WithLibrary, "System", "Signatures").Indexers);
        Assert.Equal(indexer.Property.Methods, indexer.Methods);
        Assert.Equal("get_Item", indexer.GetMethod?.Name);
    }

    /// <summary>
    /// No class of a library has an interface of the program, also if it has one with the same declaration.
    /// </summary>
    [Fact]
    public void ClassOfALibrary_RunsNothingForAnInterfaceOfTheProgram()
    {
        var references = ReferenceSet.Load(_library.Options, new DiagnosticBag())!;
        var (square, shape) = (references.FindType("", "Square")!, references.FindType("", "Shape")!);
        FunctionSymbol inLibrary = shape.Methods.Single(static method => method.Name == "Area");
        var inProgram = FunctionOf("Shape", "Area");

        Assert.Equal((true, true, false, true), AnswersFor(inLibrary));
        Assert.Equal((false, false, false, false), AnswersFor(inProgram));

        (bool, bool, bool, bool) AnswersFor(FunctionSymbol slot)
            => (square.Implements(slot), square.HasBodyFor(slot), square.LeavesToSubclasses(slot), square.FindBodyOf(slot) is not null);
    }

    [Fact]
    public void ClassOfAnotherLanguage_RunsOnlyItsOwnMethods()
    {
        var references = ReferenceSet.Load(CompilationOptions.Default, new DiagnosticBag())!;
        var reader = references.FindType("System.IO", "TextReader")!;
        FunctionSymbol slot = Assert.Single(references.FindType("System", "IDisposable")!.Methods);
        FunctionSymbol dispose = reader.Methods.Single(static method => method.Name == "Dispose");

        Assert.True(reader.Runs(dispose, slot));
        Assert.False(reader.Runs(FunctionOf("Base", "Plain"), slot));
        Assert.False(reader.Runs(dispose, FunctionOf("Shape", "Area")));
    }

    [Fact]
    public void MemberName_IsTheKeywordOfAMemberWithoutAName()
    {
        var indexer = Assert.Single(TypeOf(TestReferences.WithLibrary, "System", "Signatures").Indexers);

        Assert.Equal(("init", "Base"), NamesOf(DeclaredType("Base").Constructors[0]));
        Assert.Equal(("Open", "Base.Open"), NamesOf(FunctionOf("Base", "Open")));
        Assert.Equal(("subscript", "Base.subscript"), NamesOf(indexer));
        Assert.Equal("subscript", indexer.Property.MemberName);
        Assert.Equal("Size", DeclaredType("Base").Properties[0].MemberName);

        static (string, string) NamesOf(FunctionSymbol function) => (function.MemberName, function.NameWith("Base"));
    }

    /// <summary>
    /// Only a member of another language can have something that Silk does not have.
    /// </summary>
    [Fact]
    public void Obstacles()
    {
        var signatures = TypeOf(TestReferences.WithLibrary, "System", "Signatures");
        var generic = signatures.Methods.Single(static method => method.Name == "Generic");

        Assert.Equal(MemberObstacle.GenericMethods, generic.Obstacle);
        Assert.NotNull(generic.DeclarationObstacle);
        Assert.Null(Assert.Single(signatures.Indexers).Obstacle);
        Assert.NotNull(Assert.Single(signatures.Indexers).DeclarationObstacle);
        foreach (var function in new[] { FunctionOf("Base", "Open"), TypeOf(_library.Options, "", "Base").Methods.Single(static method => method.Name == "Open") })
        {
            Assert.Null(function.Obstacle);
            Assert.Null(function.DeclarationObstacle);
        }
    }

    [Fact]
    public void SilkType_IsThePrimitiveTypeOfDotNet()
    {
        Assert.Same(TypeSymbol.Int, TypeOf(CompilationOptions.Default, "System", "Int32").SilkType);
        foreach (NamedTypeSymbol type in new NamedTypeSymbol[] { DeclaredType("Base"), TypeOf(_library.Options, "", "Base") })
            Assert.Same(type, type.SilkType);
    }

    [Theory]
    [InlineData("Base", "Public extensible: Plain Open Size")]
    [InlineData("Derived", "Public extensible: Open Size")]
    [InlineData("Shape", "Public extensible: Area Sides")]
    [InlineData("Square", "Public:  explicit Area Sides")]
    [InlineData("Point", "Public readonly: Sum X")]
    [InlineData("Counter", "Public: Count")]
    [InlineData("Outer", "Public abstract extensible: ")]
    [InlineData("Outer.Shown", "Public in Outer: ")]
    [InlineData("Outer.Inner", "Protected in Outer extensible: ")]
    [InlineData("Outer.Inner.Innermost", "Public in Inner: ")]
    public void Type_IsTheSameInTheProgramAndInALibrary(string name, string expected)
    {
        NamedTypeSymbol inProgram = Assert.Single(BinderTestHelper.AssertNoDiagnostics(Source).Types, type => type.Symbol.FullName == name).Symbol;
        var inLibrary = NestedTypeOf(_library.Options, "", name);

        // The library also has the methods that the compiler generates for a struct.
        Assert.Equal(expected, Describe(inProgram, []));
        Assert.Equal(expected, Describe(inLibrary, inProgram.IsValueType ? ["Copy", "Copy$default", "ToString", "Equals", "GetHashCode"] : []));
    }

    [Theory]
    [InlineData("Base", "Size", "public PropertyOrField")]
    [InlineData("Base", "Plain", "public Method")]
    [InlineData("Base", "Kept", "protected PropertyOrField")]
    [InlineData("Shape", "Area", "public Method")]
    [InlineData("Outer", "Shown", "public static NestedType")]
    [InlineData("Outer", "Inner", "protected static NestedType")]
    [InlineData("Derived", "Plain", "")]
    public void OwnMembers_AreTheSameInTheProgramAndInALibrary(string type, string name, string expected)
    {
        Assert.Equal(expected, DescribeOwn(DeclaredType(type), name));
        Assert.Equal(expected, DescribeOwn(TypeOf(_library.Options, "", type), name));
    }

    [Theory]
    [InlineData("Workshop", "Tools", "protected PropertyOrField")]
    [InlineData("Workshop", "Safe", "private protected PropertyOrField, unusable")]
    [InlineData("Workshop", "Count", "internal Method, unusable, without symbol")]
    [InlineData("Workshop", "Drawer", "private protected static NestedType, unusable")]
    [InlineData("Object", "Finalize", "protected Method, unusable, without symbol")]
    [InlineData("IBell", "Tested", "public static Event, without symbol")]
    [InlineData("ISafe", "Lean", "protected static Method; protected Method")]
    public void OwnMembersOfAnotherLanguage(string type, string name, string expected)
        => Assert.Equal(expected, DescribeOwn(TypeOf(TestReferences.WithLibrary, "System", type), name));

    private static string DescribeOwn(NamedTypeSymbol type, string name) => string.Join("; ", type.OwnMembersNamed(name).Select(member =>
    {
        Assert.Same(type, member.DeclaringType);
        return $"{member.VisibilityKeyword}{(member.IsStatic ? " static" : "")} {member.Kind}"
            + $"{(member.Visibility is null ? ", unusable" : "")}{(member.Symbol is null ? ", without symbol" : "")}";
    }));

    [Theory]
    [InlineData("System.DayOfWeek", "Public of another language enum: ")]
    [InlineData("System.DateTime", "Public of another language readonly")]
    [InlineData("System.IO.Stream", "Public of another language abstract extensible")]
    [InlineData("System.Environment", "Public of another language: ")]
    [InlineData("System.Environment.SpecialFolder", "Public in Environment of another language enum: ")]
    public void TypeOfAnotherLanguage(string name, string expected)
    {
        var dot = name.StartsWith("System.IO.", StringComparison.Ordinal) ? "System.IO".Length : "System".Length;

        Assert.StartsWith(expected, Describe(NestedTypeOf(CompilationOptions.Default, name[..dot], name[(dot + 1)..]), []));
    }

    /// <summary>
    /// A type of the program can use a <c>protected</c> one of a library where it extends the type around it.
    /// </summary>
    [Fact]
    public void UseOfATypeOfALibrary()
    {
        var workshop = TypeOf(TestReferences.WithLibrary, "System", "Workshop");
        var (bench, drawer) = (workshop.FindNestedType("Bench")!, workshop.FindNestedType("Drawer")!);
        var types = BinderTestHelper.Bind("import System; class Shed : Workshop(\"\"); class Other", TestReferences.LoadCore(TestReferences.WithLibrary)).Program.Types;
        var ofProgram = types.Select(static type => type.Symbol).ToDictionary(static type => type.Name);
        var benchOfProgram = ((MetadataTypeSymbol)((ClassSymbol)ofProgram["Shed"]).BaseType!).FindNestedType("Bench")!;

        Assert.True(bench.CanBeNamed);
        Assert.False(drawer.CanBeNamed);
        Assert.True(workshop.CanUse(bench));
        Assert.False(workshop.CanUse(drawer));
        Assert.True(ofProgram["Other"].CanUse(ofProgram["Shed"]));
        Assert.True(ofProgram["Shed"].CanUse(benchOfProgram));
        Assert.False(ofProgram["Other"].CanUse(benchOfProgram));
    }

    /// <summary>
    /// Writes what is true of <paramref name="type"/> and the names of its public members, without <paramref name="generated"/>.
    /// </summary>
    private static string Describe(NamedTypeSymbol type, IReadOnlyCollection<string> generated)
    {
        Assert.True(type.CanBeNamed);
        Assert.All(type.InstanceMembers.OfType<ValueMemberSymbol>(), property => Assert.Same(property, type.FindProperty(property.Name)));
        Assert.Null(type.FindProperty("Missing"));
        string?[] answers =
        [
            type.Visibility.ToString(),
            type.DeclaringType is { } outer ? $"in {outer.Name}" : null,
            type.IsFromSilk ? null : "of another language",
            type.IsEnum ? "enum" : null,
            type.IsAbstract ? "abstract" : null,
            type.MayBeExtended ? "extensible" : null,
            type.IsReadOnly ? "readonly" : null,
        ];
        var members = string.Join(' ', type.InstanceMembers
            .Where(static member => member.Visibility == Visibility.Public)
            .Select(static member => member.Name)
            .Except(generated));
        var @explicit = string.Concat(type.ExplicitMembers.Select(static member => $" {member.ExplicitName!.Member}"));
        return $"{string.Join(' ', answers.OfType<string>())}: {members}{(@explicit.Length == 0 ? "" : $" explicit{@explicit}")}";
    }

    /// <summary>
    /// Writes what is true of <paramref name="function"/>.
    /// </summary>
    private static string Describe(FunctionSymbol function)
    {
        Assert.Equal(function.Arity, function.TypeParameterNames.Length);
        Assert.Same(function.Property ?? (MemberSymbol)function, function.AccessedMember);
        string?[] answers =
        [
            function.IsStatic ? "static" : null,
            function.IsConstructor ? "constructor" : null,
            function.IsSpecialName ? "special" : null,
            function.CanBeOverridden ? "overridable" : null,
            function.Property is { } property ? $"of {property.Name}" : null,
            function.Arity > 0 ? $"<{string.Join(", ", function.TypeParameterNames)}>" : null,
        ];
        return string.Join(' ', answers.OfType<string>());
    }

    private static MetadataMethod MethodOf(MetadataTypeSymbol type, string name)
        => Assert.Single(type.Methods.Concat(type.ProtectedMethods).Concat(type.Properties.SelectMany(AccessorsOf).Cast<MetadataMethod>()).Distinct(), method => method.Name == name);

    private static string DescribeNull(MemberSymbol member)
    {
        var (isNeverNull, mayBeNull) = (member.IsNeverNull, member.MayBeNull(member.Type));
        Assert.False(isNeverNull && mayBeNull);
        return isNeverNull ? "never null" : mayBeNull ? "may be null" : "";
    }

    private static IEnumerable<FunctionSymbol> AccessorsOf(ValueMemberSymbol property)
        => new[] { property.GetMethod, property.SetMethod }.OfType<FunctionSymbol>();

    private static FunctionSymbol FunctionOf(string type, string name)
    {
        var declared = DeclaredType(type);
        return Assert.Single(declared.Methods.Concat(declared.Properties.SelectMany(AccessorsOf)), function => function.Name == name);
    }

    private static DeclaredTypeSymbol DeclaredType(string name)
        => Assert.Single(BinderTestHelper.AssertNoDiagnostics(Source).Types, type => type.Symbol.Name == name).Symbol;

    /// <summary>
    /// Finds a type by <paramref name="name"/>, with the types that it is nested in.
    /// </summary>
    private static MetadataTypeSymbol NestedTypeOf(CompilationOptions options, string @namespace, string name)
    {
        var names = name.Split('.');
        return names.Skip(1).Aggregate(TypeOf(options, @namespace, names[0]), static (outer, nested) => Assert.IsType<MetadataTypeSymbol>(outer.FindNestedType(nested)));
    }

    private static MetadataTypeSymbol TypeOf(CompilationOptions options, string @namespace, string name)
    {
        var diagnostics = new DiagnosticBag();
        var references = ReferenceSet.Load(options, diagnostics);
        Assert.Empty(diagnostics);
        var type = references?.FindType(@namespace, name);
        Assert.NotNull(type);
        return type;
    }
}

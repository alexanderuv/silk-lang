using System.Globalization;
using System.Reflection;
using System.Reflection.Metadata.Ecma335;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Testing;

namespace Silk.Compiler.Tests.References;

/// <summary>
/// Finding types and their members in the assemblies a program references.
/// </summary>
public sealed class ReferenceSetTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new();

    public void Dispose() => _directory.Dispose();

    private static ReferenceSet Load(params string[] referencePaths)
    {
        var diagnostics = new DiagnosticBag();
        var references = ReferenceSet.Load(CompilationOptions.Default with { ReferencePaths = [.. referencePaths] }, diagnostics);
        Assert.Empty(diagnostics);
        Assert.NotNull(references);
        return references;
    }

    private static MetadataTypeSymbol FindType(ReferenceSet references, string @namespace, string name)
    {
        var type = references.FindType(@namespace, name);
        Assert.NotNull(type);
        return type;
    }

    [Theory]
    [InlineData("System", "Guid", "Guid", 0, true)]
    [InlineData("System", "DayOfWeek", "DayOfWeek", 0, true)]
    [InlineData("System", "Enum", "Enum", 0, false)]
    [InlineData("System", "Object", "Object", 0, false)]
    [InlineData("System", "IFormatProvider", "IFormatProvider", 0, false)]
    [InlineData("System.Text", "StringBuilder", "StringBuilder", 0, false)]
    [InlineData("System.Collections.Generic", "Dictionary`2", "Dictionary", 2, false)]
    public void FindType_ReadsWhatTheTypeIs(string @namespace, string metadataName, string name, int arity, bool isValueType)
    {
        var type = FindType(Load(), @namespace, metadataName);

        Assert.Equal(@namespace, type.Namespace);
        Assert.Equal(metadataName, type.MetadataName);
        Assert.Equal(name, type.Name);
        Assert.Equal(arity, type.Arity);
        Assert.Equal(isValueType, type.IsValueType);
    }

    [Theory]
    [InlineData("System", "Nope")]
    [InlineData("System", "guid")]
    [InlineData("", "Guid")]
    [InlineData("System", "Environment.SpecialFolder")]
    // Declared by assemblies of the pack, but not public
    [InlineData("Microsoft.CodeAnalysis", "EmbeddedAttribute")]
    public void FindType_WithoutAPublicTypeOfThatName_FindsNothing(string @namespace, string name)
    {
        Assert.Null(Load().FindType(@namespace, name));
    }

    [Theory]
    [InlineData("Lib", "Secret", true)]
    [InlineData("Lib.Concealed", "Secret", true)]
    [InlineData("Lib", "Item", false)] // Public
    [InlineData("Lib", "Hidden", false)] // Nested
    [InlineData("Lib", "Nope", false)]
    public void HasInternalType_KnowsTheTypesThatAreNotPublic(string @namespace, string name, bool exists)
        => Assert.Equal(exists, Load(typeof(Library).Assembly.Location).HasInternalType(@namespace, name));

    [Theory]
    [InlineData("Lib", true)]
    [InlineData("Lib.Concealed", true)]
    [InlineData("AllHidden", true)] // Around the namespace of the type
    [InlineData("AllHidd", false)]
    [InlineData("Other", false)] // Public types only
    public void HasInternalNamespace_KnowsTheNamespacesOfTheTypesThatAreNotPublic(string @namespace, bool exists)
        => Assert.Equal(exists, Load(typeof(Library).Assembly.Location).HasInternalNamespace(@namespace));

    [Fact]
    public void ComparedTypes_AreThoseThatTheTypeItselfIsComparableWith()
    {
        var references = Load(typeof(Library).Assembly.Location);

        Assert.Same(FindType(references, "System", "Weight"), Assert.Single(FindType(references, "System", "Weight").ComparedTypes));
        Assert.Empty(FindType(references, "System", "Load").ComparedTypes); // It inherits the interface.
        Assert.Same(TypeSymbol.Int, Assert.Single(FindType(references, "System", "Int32").ComparedTypes));
        Assert.Empty(FindType(references, "System", "DayOfWeek").ComparedTypes);
    }

    [Fact]
    public void FindGenericNestedType_FindsAPublicTypeByItsNameWithoutArity()
    {
        var shape = FindType(Load(typeof(Library).Assembly.Location), "System", "Shape");

        Assert.Equal("Part`1", shape.FindGenericNestedType("Part")?.MetadataName);
        Assert.Equal("Several`2", shape.FindGenericNestedType("Several")?.MetadataName); // Several<T> is protected
        Assert.Null(shape.FindGenericNestedType("HiddenPart"));
        Assert.Null(shape.FindGenericNestedType("Name"));
    }

    [Fact]
    public void TypeForwardedByAnotherAssembly_IsTheSameType()
    {
        var references = Load();
        var type = FindType(references, "System", "Version");

        Assert.Equal("System.Runtime", type.Assembly.Name);
        Assert.Same(type, references.FindType("System.Runtime", "System", "Version"));
        Assert.Same(type, references.FindType("netstandard", "System", "Version"));
        Assert.Same(type, references.FindType("mscorlib", "System", "Version"));
        Assert.Null(references.FindType("System.Console", "System", "Version"));
        Assert.Null(references.FindType("Not.Referenced", "System", "Version"));
    }

    [Fact]
    public void Forwarders_InACycle_FindNothing()
    {
        var first = Write("First.dll", new TestAssembly("First") { Forwarders = [("Lib", "Thing", "Second")] });
        var second = Write("Second.dll", new TestAssembly("Second") { Forwarders = [("Lib", "Thing", "First")] });

        Assert.Null(Load(first, second).FindType("First", "Lib", "Thing"));
    }

    [Fact]
    public void TypeInAnotherModuleOfAnAssembly_IsNotFound()
    {
        var path = Write("Lib.dll", new TestAssembly("Lib") { Types = [("Lib", "Thing")], ModuleTypes = [("Lib", "Other")] });
        var references = Load(path);

        Assert.NotNull(references.FindType("Lib", "Lib", "Thing"));
        Assert.Null(references.FindType("Lib", "Lib", "Other"));
        Assert.Null(references.FindType("Lib", "Other"));
    }

    [Fact]
    public void ExtraReference_AddsItsPublicTypes()
    {
        var path = Write("Lib.dll", new TestAssembly("Lib") { Types = [("Lib", "Thing")] });

        Assert.Null(Load().FindType("Lib", "Thing"));
        Assert.Equal(path, FindType(Load(path), "Lib", "Thing").Assembly.Path);
    }

    [Fact]
    public void AssembliesWithOneName_TheHighestVersionIsUsed()
    {
        var older = Write("older.dll", LibOfVersion(1));
        var newer = Write("newer.dll", LibOfVersion(2));
        var sameAsNewer = Write("same.dll", LibOfVersion(2));

        Assert.Equal(newer, FindType(Load(older, newer, sameAsNewer), "Lib", "Thing").Assembly.Path);
        Assert.Equal(newer, FindType(Load(newer, older), "Lib", "Thing").Assembly.Path);

        static TestAssembly LibOfVersion(int major) => new("Lib") { Version = new Version(major, 0, 0, 0), Types = [("Lib", "Thing")] };
    }

    [Fact]
    public void TypeOfTheTarget_ComesBeforeOneOfTheSameNameInAnExtraReference()
    {
        var path = Write("Lib.dll", new TestAssembly("Lib") { Types = [("System", "String")] });

        Assert.Equal("System.Runtime", FindType(Load(path), "System", "String").Assembly.Name);
    }

    [Fact]
    public void Methods_AreReadWhenFirstUsed()
    {
        var type = FindType(Load(), "System.Text", "StringBuilder");
        Assert.False(type.HasReadMembers);

        Assert.Contains(type.Methods, method => method.Name == "Append");
        Assert.True(type.HasReadMembers);
    }

    [Fact]
    public void Methods_HaveSilkTypes()
    {
        var references = Load();
        var convert = FindType(references, "System", "Convert");

        // string? ToString(object? value, IFormatProvider? provider)
        var toString = Assert.Single(convert.Methods, method =>
            method.Name == "ToString" && method.ParameterTypes is [var first, _] && first == TypeSymbol.Any);
        Assert.True(toString.IsStatic);
        Assert.Same(convert, toString.DeclaringType);
        Assert.Same(references.FindType("System", "IFormatProvider"), toString.ParameterTypes[1]);
        Assert.Equal(new NullableTypeSymbol(TypeSymbol.String), toString.ReturnType);

        var fromBase64 = Assert.Single(convert.Methods, method => method.Name == "FromBase64String");
        Assert.Equal(new ArrayTypeSymbol(TypeSymbol.UInt8), fromBase64.ReturnType);
    }

    [Fact]
    public void Methods_TakeTypesOfOtherAssembliesFromTheirReferences()
    {
        // Console.SetOut(TextWriter), whose parameter type System.Console.dll only refers to
        var references = Load();
        var setOut = Assert.Single(FindType(references, "System", "Console").Methods, method => method.Name == "SetOut");

        Assert.Equal(TypeSymbol.Unit, setOut.ReturnType);
        Assert.Same(references.FindType("System.IO", "TextWriter"), Assert.Single(setOut.ParameterTypes));
    }

    [Fact]
    public void Methods_WithoutAnObstacle_HaveOnlyTypesSilkCanRepresent()
    {
        var concat = FindType(Load(), "System", "String").Methods.Where(method => method is { Name: "Concat", Obstacle: null }).ToList();

        // Those that take an IEnumerable<string> or a span have an obstacle.
        Assert.NotEmpty(concat);
        Assert.All(concat, method => Assert.All(method.ParameterTypes, type =>
            Assert.True(type is PrimitiveTypeSymbol, type.Name)));
    }

    [Theory]
    [InlineData("System", "Object", "MemberwiseClone", "ToString")]
    [InlineData("System.Text", "Encoding", ".ctor", "GetEncoding")]
    public void Methods_LeaveOutThoseThatAreNotPublic(string @namespace, string typeName, string leftOut, string kept)
    {
        var methods = FindType(Load(), @namespace, typeName).Methods;

        Assert.DoesNotContain(methods, method => method.Name == leftOut);
        Assert.Contains(methods, method => method.Name == kept);
    }

    [Theory]
    [InlineData("System.Runtime.CompilerServices", "RuntimeHelpers", "IsReferenceOrContainsReferences", "generic methods")]
    [InlineData("System", "Int32", "TryParse", null)]
    [InlineData("System", "Tuple", "Create", "generic methods")]
    [InlineData("System", "Environment", "GetFolderPath", null)] // A nested type of the same assembly
    [InlineData("System.Net", "WebHeaderCollection", "get_Keys", null)] // A nested type of another assembly
    [InlineData("System", "Environment", "Exit", null)]
    public void Obstacle_IsWhyNoProgramCanUseTheMethod(string @namespace, string typeName, string method, string? obstacle)
    {
        var methods = FindType(Load(), @namespace, typeName).Methods.Where(candidate => candidate.Name == method).ToList();

        Assert.NotEmpty(methods);
        Assert.Equal(obstacle, methods.MinBy(candidate => candidate.Obstacle?.Rank ?? -1)!.Obstacle?.Text);
    }

    [Theory]
    [InlineData("System", "ByReadOnlyReference", "Mixed", "in Int, Int, in Int")]
    [InlineData("System", "ByReadOnlyReference", "Variable", "in Int")] // A 'ref readonly' one
    [InlineData("System", "Int32", "TryParse", "String?, out Int")]
    [InlineData("System", "ByReference", "Add", "ref Int, Int")]
    [InlineData("System", "ByReference", "Marshalled", "ref Int")] // Marked [In, Out]
    public void Parameter_SaysHowItsVariableIsUsed(string @namespace, string typeName, string method, string parameters)
    {
        var core = TestReferences.LoadCore(TestReferences.WithLibrary);
        var candidates = FindType(core.References, @namespace, typeName).Methods.Where(candidate => candidate.Name == method);

        var found = Assert.Single(candidates, candidate => parameters == string.Join(", ", candidate.Parameters.Select(static p => p.ReferenceKind switch
        {
            ReferenceKind.None => p.Type.Name,
            var kind => $"{kind.ToString().ToLowerInvariant()} {p.Type.Name}",
        })));
        Assert.Null(found.Obstacle);
        Assert.All(found.Parameters, static parameter => Assert.False(parameter.HasDefault));
    }

    // A member that others hide is followed by "<" and the type of each of them.
    [Theory]
    [InlineData("Announcer", "Say", "Announcer(Any) | Speaker(String) Speaker(String, Int) | -")]
    [InlineData("Announcer", "Tell", "Announcer(Any) | Announcer(String) | -")] // An override
    [InlineData("Host", "Rename", "- | - | Host(Int, Int) | -")] // Overridden twice
    [InlineData("Announcer", "Hide", "Announcer(String) | Speaker(String)<Announcer | -")]
    [InlineData("Tile", "Move", "Tile(Int16, Int) | Figure(Int16, Int)<Tile | -")]
    [InlineData("Announcer", "HideByStatic", "Announcer(String) | Speaker(String)<Announcer | -")] // Hidden by a static one
    [InlineData("Host", "Restart", "Host(Any) | Host(String) | Speaker(String)<Host | -")] // An override of a method that hides another
    [InlineData("Announcer", "Self", "Announcer(Any) | Announcer(String) | -")] // An override that returns a more derived type
    [InlineData("TextReading", "Read", "TextReading(Any) | TextReading(String) | -")] // An override of a generic type's method
    [InlineData("Actor", "Act", "- | - | - | Performer(Any) Performer(String) | -")] // The override cannot be used
    [InlineData("Actor", "Tag", "- | - | GenericPerformer(?) | Actor(Any) Performer(String) | -")]
    [InlineData("Actor", "Say", "- | Actor(Any) | Actor(Int) | - | -")] // Overrides for two type arguments
    [InlineData("Announcer", "ByReference", "Announcer(Int) | Speaker(Int) | -")] // Only one is a 'ref' parameter
    [InlineData("Announcer", "ByReadOnlyReference", "Announcer(Int) | Speaker(Int) | -")]
    [InlineData("Announcer", "Generic", "Announcer(Int) | Speaker(Int) | -")]
    [InlineData("IFileSource", "Open", "IFileSource(String) | ISource(String)<IFileSource | -")]
    [InlineData("IAnySource", "Open", "- | IFileSource(String) ISource(String)<IFileSource | -")] // Hidden at the same level
    [InlineData("IAnySource", "Close", "IAnySource(Any) | ISource(String) | -")]
    [InlineData("IAnySource", "Connect", "- | INetSource(String) IPhone(String) | -")]
    [InlineData("ISource", "GetHashCode", "- | - | Object()")]
    [InlineData("DayOfWeek", "GetHashCode", "- | - | - | Enum()")]
    public void FindMembers_PlacesEachMemberWhereItIsFirstDeclared(string typeName, string name, string expected)
    {
        var core = TestReferences.LoadCore(TestReferences.WithLibrary);

        var levels = FindType(core.References, "System", typeName).LookupLevels
            .FindMembers(type => type.Methods.Where(method => method.Name == name))
            .Select(static level => level.IsEmpty ? "-" : string.Join(" ", level.Select(Describe).Order(StringComparer.Ordinal)));

        Assert.Equal(expected, string.Join(" | ", levels));

        static string Describe(MetadataMethod method)
            => $"{method.DeclaringType.Name}({string.Join(", ", method.ParameterTypes.Select(static type => type.Name))})"
            + string.Concat(method.Hiders.Select(static hider => $"<{hider.ContainingType?.Name}"));
    }

    [Theory]
    [InlineData("System", "ByReadOnlyReference", "Mixed", "in Int32&, Int32, in Int32&")]
    [InlineData("System", "Announcer", "ByReference", "Int32&")]
    [InlineData("System", "Dial", "Turn", "[System.Runtime]System.Nullable`1<Int32>")]
    [InlineData("System", "GenericPerformer`1", "Say", "!0")]
    [InlineData("System", "Environment", "GetFolderPath", "[System.Runtime]System.Environment+SpecialFolder")]
    [InlineData("System", "Buffer", "MemoryCopy", "Void*, Void*, Int64, Int64")]
    [InlineData("System", "Array", "Fill", "!!0[], !!0")]
    public void Parameters_AreIdentifiedByTheTypesInTheSignature(string @namespace, string typeName, string name, string expected)
    {
        var core = TestReferences.LoadCore(TestReferences.WithLibrary);

        var method = FindType(core.References, @namespace, typeName).Methods.First(method => method.Name == name);

        Assert.Equal(expected, string.Join(", ", method.IdentifyParameters([])));
    }

    /// <summary>
    /// The members that a type leaves without a body, with why no program can implement one. What an interface declares
    /// explicitly is a body for a member of another one.
    /// </summary>
    [Theory]
    [InlineData("Form", "Area, Corners")]
    [InlineData("PartialForm", "Corners")]
    [InlineData("FullForm", "")]
    [InlineData("Vehicle", "")]
    [InlineData("IGreeter", "Target")]
    [InlineData("ISilentGreeter", "")]
    [InlineData("IGauge", "Level, Unit, Raise")]
    [InlineData("IComparable", "CompareTo")]
    public void AbstractMembers_AreThoseThatATypeLeavesOut(string typeName, string expected)
    {
        var core = TestReferences.LoadCore(TestReferences.WithLibrary);

        var members = FindType(core.References, "System", typeName).AbstractMembers;

        Assert.Equal(expected, string.Join(", ", members.Select(static member => member.Name + (member.Obstacle is null ? "" : $": {member.Obstacle}"))));
        Assert.All(members, static member => Assert.True(member.IsAccessible));
    }

    [Theory]
    [InlineData("IGreeter", "")]
    [InlineData("ILoudGreeter", "IGreeter.get_Greeting")]
    [InlineData("IWorldGreeter", "IGreeter.get_Target")]
    [InlineData("ISilentGreeter", "abstract IGreeter.get_Greeting")]
    [InlineData("OpenWorker", "IWorker.Work")]
    [InlineData("Service", "")]
    public void ExplicitImplementations_AreThoseDeclaredExplicitly(string typeName, string expected)
    {
        var core = TestReferences.LoadCore(TestReferences.WithLibrary);

        var overridden = FindType(core.References, "System", typeName).ExplicitImplementations;

        Assert.Equal(expected, string.Join(", ", overridden.Select(static other => $"{(other.IsAbstract ? "abstract " : "")}{other.Overridden.DeclaringType.Name}.{other.Overridden.Name}")));
    }

    [Theory]
    [InlineData("ISecondIn", "Int")]
    [InlineData("ITextResources", "String, String")]
    public void ExplicitImplementations_AreFoundByTheirParameters(string typeName, string expected)
    {
        var core = TestReferences.LoadCore(TestReferences.WithLibrary);

        var overridden = Assert.Single(FindType(core.References, "System", typeName).ExplicitImplementations).Overridden;

        Assert.Equal(expected, string.Join(", ", overridden.ParameterTypes.Select(static type => type.ToString())));
    }

    [Theory]
    [InlineData("Worker", "IWorker.Work", true)]
    [InlineData("Service", "IService.Serve", true)]
    [InlineData("Grump", "IGreeter.get_Greeting", true)]
    [InlineData("Optimist", "IGreeter.get_Greeting", true)]
    [InlineData("Bold", "IGreeter.get_Greeting", false)]
    [InlineData("Hermit", "IGreeter.Greet", false)]
    [InlineData("Hermit", "IWorker.Work", false)]
    [InlineData("Sentry", "IService.Serve", false)]
    public void Implements_IsWhatTheClassDoesItself(string typeName, string method, bool expected)
    {
        var core = TestReferences.LoadCore(TestReferences.WithLibrary);
        var (@interface, name) = (method.Split('.')[0], method.Split('.')[1]);

        var type = FindType(core.References, "System", @interface);
        var member = type.Methods.Concat(type.Properties.Select(static property => property.GetMethod).OfType<MetadataMethod>()).First(other => other.Name == name);

        Assert.Equal(expected, FindType(core.References, "System", typeName).Implements(member));
    }

    [Fact]
    public void Parameters_AreIdentifiedWithTheTypeArgumentsOfABaseClass()
    {
        var core = TestReferences.LoadCore(TestReferences.WithLibrary);
        var generic = FindType(core.References, "System", "GenericPerformer`1");

        var arguments = FindType(core.References, "System", "Actor").LookupLevels.TypeArgumentsOf(generic);

        Assert.Equal<string>(["Int32"], arguments);
        Assert.Equal<string>(["Int32"], generic.Methods.Single(static method => method.Name == "Say").IdentifyParameters(arguments));
    }

    [Fact]
    public void FindMembers_PlacesIndexersAsItDoesMethods()
    {
        var core = TestReferences.LoadCore(TestReferences.WithLibrary);

        var levels = FindType(core.References, "System", "LegacyFiller").LookupLevels.FindMembers(static type => type.Indexers);

        // The override says nothing about null, unlike what it overrides.
        Assert.Equal(["LegacyFiller(Any?)", "LegacyFiller(Array<String?>?)"], levels.Take(2).Select(static level =>
        {
            var indexer = Assert.Single(level);
            return $"{indexer.DeclaringType.Name}({indexer.Parameters[0].Type.Name})";
        }));
        Assert.Empty(levels[2]);
    }

    [Theory]
    [InlineData("System.Text", "StringBuilder", "Class")]
    [InlineData("System", "Action", "Class")]
    [InlineData("System", "Enum", "AbstractClass")]
    [InlineData("System", "Math", "StaticClass")]
    [InlineData("System", "IDisposable", "Interface")]
    [InlineData("System", "Guid", "Struct")]
    [InlineData("System", "DayOfWeek", "Enum")]
    public void Kind_IsWhatTheTypeIsDeclaredAs(string @namespace, string name, string kind)
        => Assert.Equal(kind, FindType(Load(), @namespace, name).Kind.ToString());

    [Fact]
    public void Constructors_AreMethodsThatReturnTheTypeTheyCreate()
    {
        var references = Load();
        var builder = FindType(references, "System.Text", "StringBuilder");

        var constructor = Assert.Single(builder.Methods, static method => method is { IsConstructor: true, Parameters: [{ Name: "value" }, { Name: "capacity" }] });
        Assert.False(constructor.IsStatic);
        Assert.Same(builder, constructor.ReturnType);
        Assert.Equal("StringBuilder", constructor.DisplayName);

        // The constructors of a built-in type create that type, and a static constructor is not one.
        var text = FindType(references, "System", "String");
        Assert.All(text.Methods.Where(static method => method.IsConstructor), static method => Assert.Same(TypeSymbol.String, method.ReturnType));
        Assert.DoesNotContain(FindType(references, "System", "Math").Methods, static method => method.IsConstructor);
    }

    [Theory]
    [InlineData("System", "HashCode", "ToHashCode", false, false)]
    [InlineData("System", "Guid", "ToByteArray", false, true)] // The type is readonly
    [InlineData("System", "Object", "ToString", true, false)]
    [InlineData("System", "Object", "GetType", false, false)]
    public void Methods_SayWhetherTheyAreVirtualAndReadOnly(string @namespace, string type, string name, bool isVirtual, bool isReadOnly)
    {
        var method = FindType(Load(), @namespace, type).Methods.First(method => method.Name == name);

        Assert.Equal((isVirtual, isReadOnly), (method.IsVirtual, method.IsReadOnly));
    }

    // The framework's assemblies have an [AssemblyMetadata] too, with other keys.
    [Fact]
    public void OnlyAnAssemblyOfSilk_SaysWhichMembersAreMutating()
    {
        using var library = new SilkLibrary("Shapes", """
            namespace Shapes
            public struct Counter(var N: Int, let M: Int = 1) {
                mutating func Up(by: Int = 1) { N += by }
                func Get(): Int = N
            }
            func Main() { }
            """);
        var references = Load([.. library.Options.ReferencePaths]);
        var counter = FindType(references, "Shapes", "Counter");

        Assert.True(counter.Assembly.IsSilk);
        Assert.Equal(["set_N", "Up", "Up$default"], counter.Methods.Where(static method => method.IsMutating).Select(static method => method.Name));

        var hashCode = FindType(references, "System", "HashCode");
        Assert.False(hashCode.Assembly.IsSilk);
        Assert.DoesNotContain(hashCode.Methods, static method => method.IsMutating);
        Assert.Contains(hashCode.Methods, static method => method is { Name: "ToHashCode", IsReadOnly: false });
    }

    [Theory]
    [InlineData("System", "String", "Length", "Int", false, "public", null)]
    [InlineData("System", "Environment", "ExitCode", "Int", true, "public", "public")]
    [InlineData("System", "Library", "Calls", "Int", true, "public", "private")]
    [InlineData("System", "Traced", "WriteOnly", "Int", false, null, "public")]
    [InlineData("System", "Traced", "HiddenGetter", "Int", false, "private", "public")]
    [InlineData("System", "Traced", "HiddenSetter", "Int", false, "public", "protected")]
    [InlineData("System", "HalfTraced", "Value", "Int", false, "public", "public")] // Overrides only the setter
    public void Property_HasItsTypeAndAccessors(
        string @namespace, string typeName, string name, string type, bool isStatic, string? getter, string? setter)
    {
        var declaring = FindType(LoadLibrary(), @namespace, typeName);
        var property = Assert.IsType<MetadataProperty>(declaring.FindValueMember(name));

        Assert.Same(property, declaring.FindValueMember(name));
        Assert.Same(declaring, property.DeclaringType);
        Assert.Equal((type, isStatic, null), (property.Type.Name, property.IsStatic, property.Obstacle));
        Assert.Equal((getter, setter), (property.Getter?.Visibility, property.Setter?.Visibility));
        Assert.Equal((IsForPrograms(getter), IsForPrograms(setter)), (property.Getter?.Method is not null, property.Setter?.Method is not null));

        static bool IsForPrograms(string? visibility) => visibility is "public" or "protected";
    }

    [Fact]
    public void Accessors_AreTheMethodsOfTheTypeThatDeclaresThem()
    {
        var references = LoadLibrary();
        var half = FindType(references, "System", "HalfTraced");
        var property = Assert.IsType<MetadataProperty>(half.FindValueMember("Value"));

        Assert.Same(Assert.Single(half.Methods, static method => method.Name == "set_Value"), property.Setter?.Method);
        Assert.Same(
            Assert.Single(FindType(references, "System", "Traced").Methods, static method => method.Name == "get_Value"),
            property.Getter?.Method);
    }

    [Fact]
    public void InitSetter_IsMarked()
    {
        var traced = FindType(LoadLibrary(), "System", "Traced");

        Assert.True(((MetadataProperty)traced.FindValueMember("InitOnly")!).Setter?.Method?.IsInitOnly);
        Assert.False(((MetadataProperty)traced.FindValueMember("Narrow")!).Setter?.Method?.IsInitOnly);
    }

    [Theory]
    [InlineData("System", "Fields", "Total", "Long", true, false, false, false)]
    [InlineData("System", "Fields", "Name", "String", false, true, false, false)]
    [InlineData("System", "Fields", "Flag", "Int", false, false, true, false)]
    [InlineData("System", "Fields", "SharedFlag", "String", true, false, true, false)]
    [InlineData("System", "String", "Empty", "String", true, true, false, false)]
    [InlineData("System", "Math", "PI", "Double", true, false, false, true)]
    [InlineData("System", "DayOfWeek", "Friday", "DayOfWeek", true, false, false, true)]
    public void Field_HasItsTypeAndModifiers(
        string @namespace, string typeName, string name, string type, bool isStatic, bool isReadOnly, bool isVolatile, bool isConstant)
    {
        var field = Assert.IsType<MetadataField>(FindType(LoadLibrary(), @namespace, typeName).FindValueMember(name));

        Assert.Equal((type, isStatic, null), (field.Type.Name, field.IsStatic, field.Obstacle));
        Assert.Equal((isReadOnly, isVolatile, isConstant), (field.IsReadOnly, field.IsVolatile, field.IsConstant));
        Assert.Equal(isConstant, field.Constant is not null);
    }

    [Theory]
    [InlineData("Constants", "UInt64", ulong.MaxValue)]
    [InlineData("Constants", "Int8", sbyte.MinValue)]
    [InlineData("Constants", "Character", 'ñ')]
    [InlineData("Constants", "NoText", null)]
    [InlineData("DayOfWeek", "Friday", 5)] // Of the underlying type
    public void Constant_HasItsValue(string typeName, string name, object? value)
    {
        var field = Assert.IsType<MetadataField>(FindType(LoadLibrary(), "System", typeName).FindValueMember(name));

        Assert.True(field.IsConstant);
        Assert.Equal(value, field.Constant?.BoxedValue);
    }

    [Theory]
    [InlineData("Traced", "Reference", "'ref' returns")]
    [InlineData("Traced", "Function", "delegates")]
    [InlineData("Fields", "Items", "generic types")]
    public void Obstacle_IsWhyNoProgramCanUseThePropertyOrField(string typeName, string name, string obstacle)
        => Assert.Equal(obstacle, FindType(LoadLibrary(), "System", typeName).FindValueMember(name)?.Obstacle?.Text);

    [Fact]
    public void NativeInteger_IsATypeOfItsOwn_WhoseConstantsHave32Bits()
    {
        var references = LoadLibrary();
        var native = Assert.IsType<MetadataField>(FindType(references, "System", "Upcasts").FindValueMember("Native"));
        var unsigned = Assert.IsType<MetadataField>(FindType(references, "System", "Upcasts").FindValueMember("UnsignedNative"));

        Assert.Equal((TypeSymbol.NInt, SpecialType.Int, -7), (native.Type, native.Constant?.Type, native.Constant?.BoxedValue));
        Assert.Equal((TypeSymbol.NUInt, SpecialType.UInt32, uint.MaxValue), (unsigned.Type, unsigned.Constant?.Type, unsigned.Constant?.BoxedValue));
    }

    [Theory]
    [InlineData("Console", "ReadLine", nameof(ValueNullability.Nullable))]
    [InlineData("String", "Trim", nameof(ValueNullability.NotNull))]
    [InlineData("Person", "Find", nameof(ValueNullability.Nullable))]
    [InlineData("Person", "Self", nameof(ValueNullability.NotNull))] // [NotNull]
    [InlineData("Person", "Friend", nameof(ValueNullability.Nullable))] // [MaybeNull]
    [InlineData("Person", "Lines", nameof(ValueNullability.Nullable))]
    [InlineData("Person", "Parts", nameof(ValueNullability.NotNull))] // Only its elements may be null
    [InlineData("Person", "get_Age", nameof(ValueNullability.NotNull))]
    [InlineData("Person", "ToString", nameof(ValueNullability.NotNull))] // Always String
    [InlineData("Person", "GetType", nameof(ValueNullability.NotNull))]
    [InlineData("Object", "ToString", nameof(ValueNullability.NotNull))]
    [InlineData("Object", "GetHashCode", nameof(ValueNullability.NotNull))]
    [InlineData("Legacy", "Something", nameof(ValueNullability.Nullable))] // It says nothing
    [InlineData("Legacy", "Marked", nameof(ValueNullability.Nullable))]
    [InlineData("Silent", "ToString", nameof(ValueNullability.NotNull))]
    public void Method_SaysWhetherItMayReturnNull(string typeName, string name, string expected)
    {
        var type = FindType(LoadLibrary(), "System", typeName);

        Assert.Equal(expected, type.Methods.First(method => method.Name == name).ReturnNullability.ToString());
    }

    [Theory]
    [InlineData("Person", "Parts", "Array<String?>")]
    [InlineData("Person", "Lines", "Array<String>?")]
    [InlineData("Person", "Rows", "Array<Array<String?>>")]
    [InlineData("Person", "Pages", "Array<Array<String>?>")]
    [InlineData("Legacy", "Items", "Array<String?>?")] // It says nothing
    [InlineData("Arrays", "Numbers", "Array<Int>")]
    public void Method_SaysWhetherTheElementsItReturnsMayBeNull(string typeName, string name, string expected)
        => Assert.Equal(expected, FindType(LoadLibrary(), "System", typeName).Methods.First(method => method.Name == name).ReturnType.Name);

    [Theory]
    [InlineData("Person", "Count", "Array<String?>")]
    [InlineData("Person", "CountAll", "Array<String>")]
    [InlineData("Legacy", "Count", "Array<String?>?")]
    [InlineData("Arrays", "Join", "Array<Int>")]
    public void Parameter_SaysWhetherTheElementsItTakesMayBeNull(string typeName, string name, string expected)
        => Assert.Equal(expected, FindType(LoadLibrary(), "System", typeName).Methods.First(method => method.Name == name).Parameters[0].Type.Name);

    /// <summary>
    /// The attributes on the last parameter say after which results of a call the argument is not null.
    /// </summary>
    [Theory]
    [InlineData("IsPresent", nameof(CallResults.True))]
    [InlineData("IsMissing", nameof(CallResults.False))]
    [InlineData("Present", nameof(CallResults.Any))]
    [InlineData("Find", nameof(CallResults.True))]
    [InlineData("FindText", nameof(CallResults.True))]
    [InlineData("FindSurely", nameof(CallResults.True))]
    [InlineData("FindNumber", nameof(CallResults.True))]
    [InlineData("FindNoNumber", nameof(CallResults.None))]
    [InlineData("FindMaybe", nameof(CallResults.None))]
    [InlineData("FindOptional", nameof(CallResults.None))]
    [InlineData("FindUnmarked", nameof(CallResults.None))]
    [InlineData("Forget", nameof(CallResults.None))]
    [InlineData("Contradict", nameof(CallResults.False))]
    [InlineData("AnyOf", nameof(CallResults.None))]
    [InlineData("Same", nameof(CallResults.None))]
    public void Parameter_SaysAfterWhichResultsItsArgumentIsNotNull(string name, string expected)
        => Assert.Equal(expected, FindType(LoadLibrary(), "System", "Check").Methods.First(method => method.Name == name).Parameters[^1].NotNullAfter.ToString());

    [Fact]
    public void ParameterOfTheTypeOfATypeParameter_MayStandForOneThatMayBeNull()
        => Assert.Equal(CallResults.None, FindType(LoadLibrary(), "System.Collections.Generic", "Dictionary`2").Methods.First(static method => method.Name == "TryGetValue").Parameters[^1].NotNullAfter);

    [Theory]
    [InlineData("Person", "Nicknames", "Array<String?>")]
    [InlineData("Person", "Aliases", "Array<String?>")]
    [InlineData("Person", "Names", "Array<String>")]
    [InlineData("Person", "Titles", "Array<String>")]
    [InlineData("Legacy", "Names", "Array<String?>?")]
    [InlineData("Legacy", "Titles", "Array<String?>?")]
    public void PropertyOrField_SaysWhetherItsElementsMayBeNull(string typeName, string name, string expected)
        => Assert.Equal(expected, FindType(LoadLibrary(), "System", typeName).FindValueMember(name)?.Type.Name);

    [Theory]
    [InlineData("Person", "Alias", nameof(ValueNullability.Nullable))]
    [InlineData("Person", "Title", nameof(ValueNullability.NotNull))]
    [InlineData("Person", "Motto", nameof(ValueNullability.Nullable))] // [MaybeNull]
    [InlineData("Person", "Country", nameof(ValueNullability.NotNull))] // [NotNull]
    [InlineData("Person", "Score", nameof(ValueNullability.NotNull))]
    [InlineData("Person", "Species", nameof(ValueNullability.Nullable))]
    [InlineData("Person", "Nickname", nameof(ValueNullability.Nullable))]
    [InlineData("Person", "Name", nameof(ValueNullability.NotNull))] // [AllowNull]
    [InlineData("Person", "Email", nameof(ValueNullability.Nullable))] // [MaybeNull]
    [InlineData("Person", "Phone", nameof(ValueNullability.NotNull))] // [NotNull]
    [InlineData("Legacy", "Field", nameof(ValueNullability.Nullable))] // It says nothing
    [InlineData("Legacy", "Next", nameof(ValueNullability.Nullable))] // It says nothing
    [InlineData("Traced", "WriteOnly", nameof(ValueNullability.NotNull))]
    [InlineData("Exception", "InnerException", nameof(ValueNullability.Nullable))]
    [InlineData("Exception", "Message", nameof(ValueNullability.NotNull))]
    public void PropertyOrField_SaysWhetherItMayBeNull(string typeName, string name, string expected)
        => Assert.Equal(expected, FindType(LoadLibrary(), "System", typeName).FindValueMember(name)?.Nullability.ToString());

    [Theory]
    [InlineData("Flow", "Allowed", "String", "String?")]
    [InlineData("Flow", "Disallowed", "String?", "String")]
    [InlineData("Flow", "Maybe", "String?", "String")]
    [InlineData("Flow", "Never", "String", "String?")]
    [InlineData("Flow", "Items", "Array<String>", "Array<String>?")]
    [InlineData("Flow", "Count", "Int", "Int")]
    [InlineData("Flow", "Limit", "Int?", "Int?")]
    [InlineData("Flow", "AllowedField", "String?", "String?")] // The null that it takes stays in it
    [InlineData("Flow", "DisallowedField", "String?", "String")]
    [InlineData("Flow", "MaybeField", "String?", "String")]
    [InlineData("Flow", "NeverField", "String", "String?")]
    [InlineData("Flow", "TrustedField", "String", "String?")] // [NotNull] says what it gives
    [InlineData("Flow", "SharedField", "String?", "String?")]
    [InlineData("Flow", "CountField", "Int", "Int")]
    [InlineData("Flow", "ItemsField", "Array<String>?", "Array<String>?")]
    [InlineData("UnmarkedFlow", "AllowedField", "String?", "String?")]
    [InlineData("UnmarkedFlow", "Never", "String", "String?")]
    [InlineData("UnmarkedFlow", "Disallowed", "String?", "String")]
    [InlineData("UnmarkedFlow", "DisallowedField", "String?", "String")]
    [InlineData("FlowGetters", "Allowed", "String", "String?")] // The inherited setter has the attribute
    [InlineData("FlowGetters", "Open", "String", "String")]
    [InlineData("FlowSetter", "Closed", "String", "String?")]
    [InlineData("IStrictTextSink", "Slot", "String?", "String")] // It has no getter
    [InlineData("Legacy", "Next", "Legacy?", "Legacy?")]
    public void PropertyOrField_SaysWhatIsReadAndAssigned(string typeName, string name, string read, string assigned)
    {
        var member = FindType(LoadLibrary(), "System", typeName).FindValueMember(name);

        Assert.Equal((read, assigned), (member?.Type.Name, member?.AssignedType.Name));
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("M=2", true)]
    [InlineData("Inner=2", true)]
    [InlineData("Outer=2", true)]
    [InlineData("<module>=2", true)]
    [InlineData("<module>=1", false)]
    [InlineData("<module>=2 Outer=1", false)]
    [InlineData("Outer=1 Inner=0", true)]
    [InlineData("Outer=1 Inner=2 M=1", false)]
    [InlineData("Outer=1 Inner=1 M=2", true)]
    public void NullableContext_IsThatOfTheInnermostDeclarationThatHasOne(string contexts, bool mayReturnNull)
    {
        var references = Load(Write("Lib.dll", new TestAssembly("Lib")
        {
            Types = [("Lib", "Outer"), ("Lib", "Inner")],
            Nesting = (3, 2),
            Methods = [("M", [0x00, 0x00, 0x0E])], // static string M()
            NullableContexts = [.. contexts.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(static context =>
                context.Split('=') is [var owner, var value] ? (owner, byte.Parse(value, CultureInfo.InvariantCulture)) : default)],
        }));

        var inner = FindType(references, "Lib", "Outer").FindNestedType("Inner");
        var method = Assert.Single(inner!.Methods);
        Assert.Equal(mayReturnNull, method.MayReturnNull(method.ReturnType));
    }

    [Fact]
    public void FieldThatHoldsTheValueOfAnEnum_IsNotAMember()
    {
        var type = FindType(Load(), "System", "DayOfWeek");

        Assert.Null(type.FindOtherMember("value__"));
        Assert.Null(type.FindValueMember("value__"));
    }

    private static ReferenceSet LoadLibrary() => Load([.. TestReferences.WithLibrary.ReferencePaths]);

    [Fact]
    public void RequiredMembers_AreAnObstacleOnlyForConstructorsThatLeaveThemOut()
    {
        var references = Load([.. TestReferences.WithLibrary.ReferencePaths]);
        var box = FindType(references, "System", "RequiringBox");

        Assert.True(box.HasRequiredMembers);
        Assert.False(FindType(references, "System", "Box").HasRequiredMembers);
        Assert.Equal(
            [MemberObstacle.RequiredMembers, null],
            box.Methods.Where(static method => method.IsConstructor).OrderBy(static method => method.Parameters.Count).Select(static method => method.Obstacle));
        Assert.Null(Assert.Single(box.Methods, static method => method.Name == "Describe").Obstacle);
    }

    [Theory]
    [InlineData("Silent", "Obsolete", null)]
    [InlineData("Old", "Obsolete", "Use Silent.")]
    [InlineData("Removed", "ObsoleteAsError", "Gone.")]
    [InlineData("New", "Experimental", "LIB0002")]
    public void UsageNotices_AreReadFromTheAttributesOfAMethod(string method, string kind, string? text)
    {
        var dated = FindType(Load([.. TestReferences.WithLibrary.ReferencePaths]), "System", "Dated");

        var notice = Assert.Single(Assert.Single(dated.Methods, candidate => candidate.Name == method).UsageNotices);
        Assert.Equal((kind, text), (notice.Kind.ToString(), notice.Text));
        Assert.Empty(dated.UsageNotices);
    }

    [Theory]
    [InlineData(TestAssembly.AssemblyOwner)]
    [InlineData(TestAssembly.ModuleOwner)]
    public void UsageNotices_OfAType_IncludeThoseOfItsAssemblyAndModule(string owner)
    {
        var references = Load(Write("Lib.dll", new TestAssembly("Lib") { Types = [("Lib", "Thing"), ("Lib", "Inner")], Nesting = (3, 2), Experimental = (owner, "LIB1") }));

        var thing = FindType(references, "Lib", "Thing");
        Assert.Equal<UsageNotice>([new UsageNotice(UsageNoticeKind.Experimental, "LIB1")], thing.UsageNotices);
        Assert.Empty(Assert.IsType<MetadataTypeSymbol>(thing.FindNestedType("Inner")).UsageNotices);
    }

    [Fact]
    public void UsageNotices_LeaveOutTheMarkForOlderCompilersOnARefStruct()
    {
        var references = Load([.. TestReferences.WithLibrary.ReferencePaths]);
        var window = FindType(references, "System", "Window");
        var old = FindType(references, "System", "OldWindow");

        Assert.Equal(MemberObstacle.RefStructs, window.Obstacle);
        Assert.Empty(window.UsageNotices);
        Assert.Equal<UsageNotice>([new UsageNotice(UsageNoticeKind.ObsoleteAsError, "Use Window.")], old.UsageNotices);
    }

    [Theory]
    [InlineData("System", true)]
    [InlineData("System.Text", true)]
    [InlineData("Microsoft", true)] // Only the namespaces inside it have types
    [InlineData("system", false)]
    [InlineData("System.Nope", false)]
    [InlineData("Sys", false)]
    [InlineData("System.Text.StringBuilder", false)]
    public void HasNamespace_KnowsTheNamespacesOfPublicTypes_AndThoseAroundThem(string @namespace, bool exists)
        => Assert.Equal(exists, Load().HasNamespace(@namespace));

    [Theory]
    [InlineData("Guid", "System.Guid")]
    [InlineData("Lazy`1", "System.Lazy")]
    public void FullName_IsAsAProgramWritesIt(string name, string fullName)
        => Assert.Equal(fullName, FindType(Load(), "System", name).FullName);

    [Fact]
    public void NestedType_IsNamedByTheTypeAroundIt()
    {
        var references = Load();
        var environment = FindType(references, "System", "Environment");
        var getFolderPath = environment.Methods.First(method => method.Name == "GetFolderPath");

        var folder = Assert.IsType<MetadataTypeSymbol>(getFolderPath.ParameterTypes[0]);
        Assert.Equal(("System", "SpecialFolder"), (folder.Namespace, folder.MetadataName));
        Assert.Same(environment, folder.DeclaringType);
        Assert.Equal("System.Environment.SpecialFolder", folder.FullName);
        Assert.True(folder.IsValueType);
        Assert.Same(folder, environment.FindNestedType("SpecialFolder"));
    }

    [Fact]
    public void Obstacle_OfASignatureWithARequiredModifierOrVarargs()
    {
        // void M(int), where 0x08 is int; a modifier is followed by its type, here the TypeDef in row 2.
        var methods = MethodsOfThing(new TestAssembly("Lib")
        {
            Types = [("Lib", "Thing")],
            Methods =
            [
                ("Plain", [0x00, 0x01, 0x01, 0x08]),
                ("OptionalModifier", [0x00, 0x01, 0x01, 0x20, 0x08, 0x08]),
                ("RequiredModifier", [0x00, 0x01, 0x01, 0x1f, 0x08, 0x08]),
                ("Varargs", [0x05, 0x01, 0x01, 0x08]),
            ],
        });

        Assert.Equal(
            [null, null, "it uses a modifier or feature that this compiler does not know", "it uses '__arglist'"],
            methods.Select(method => method.Obstacle?.Text));
        Assert.All(methods, method => Assert.Equal(TypeSymbol.Int, Assert.Single(method.ParameterTypes)));
    }

    [Theory]
    [InlineData("InAttribute", "System.Runtime.InteropServices", true)]
    [InlineData("IsVolatile", "System.Runtime.CompilerServices", true)]
    [InlineData("IsExternalInit", "System.Runtime.CompilerServices", true)]
    [InlineData("IsConst", "System.Runtime.CompilerServices", false)]
    public void RequiredModifier_IsKnownOnlyIfItsMeaningIs(string modifier, string @namespace, bool isKnown)
    {
        // void M(int modreq(modifier)), the modifier being the TypeRef in row 1
        var method = Assert.Single(MethodsOfThing(new TestAssembly("Lib")
        {
            Types = [("Lib", "Thing")],
            TypeReferences = [("System.Runtime", @namespace, modifier)],
            Methods = [("M", [0x00, 0x01, 0x01, 0x1f, 0x05, 0x08])],
        }));

        Assert.Equal(isKnown, method.Obstacle is null);
    }

    [Theory]
    [InlineData("Future", false, true)]
    [InlineData("Future", true, false)]
    [InlineData("RefStructs", false, false)]
    [InlineData("RequiredMembers", false, false)]
    public void RequiredCompilerFeature_IsAnObstacleUnlessItIsKnownOrOptional(string feature, bool isOptional, bool isObstacle)
    {
        foreach (var owner in (ReadOnlySpan<string>)["M", "Thing", TestAssembly.ParameterOwner, TestAssembly.ModuleOwner, TestAssembly.AssemblyOwner])
        {
            var method = Assert.Single(MethodsOfThing(new TestAssembly("Lib")
            {
                Types = [("Lib", "Thing")],
                Methods = [("M", [0x00, 0x01, 0x01, 0x08])], // void M(int)
                RequiredFeature = (owner, feature, isOptional),
            }));

            Assert.Equal(isObstacle ? "it uses a modifier or feature that this compiler does not know" : null, method.Obstacle?.Text);
        }
    }

    [Theory]
    [InlineData(0x00)] // By itself
    [InlineData(0x1d)] // As the element of an array
    public void TypeThatIsNotReferenced_IsAnObstacleNamingItsAssembly(byte array)
    {
        // void M(T) or M(T[]), T being the TypeRef in row 1; 0x12 is a class.
        var method = Assert.Single(MethodsOfThing(new TestAssembly("Lib")
        {
            Types = [("Lib", "Thing")],
            TypeReferences = [("Other", "Other.Space", "Missing")],
            Methods = [("M", array == 0 ? [0x00, 0x01, 0x01, 0x12, 0x05] : [0x00, 0x01, 0x01, array, 0x12, 0x05])],
        }));

        Assert.Equal(MemberObstacle.MissingReference("Other.Space.Missing", "Other"), method.Obstacle);
    }

    [Fact]
    public void RequiredCompilerFeature_OfAType_AppliesToTheTypesNestedInIt()
    {
        var path = Write("Lib.dll", new TestAssembly("Lib")
        {
            Types = [("Lib", "Outer"), ("", "Inner")],
            Nesting = (3, 2),
            Methods = [("M", [0x00, 0x00, 0x01])],
            RequiredFeature = ("Outer", "Future", false),
        });

        var inner = FindType(Load(path), "Lib", "Outer").FindNestedType("Inner");

        Assert.NotNull(inner);
        Assert.Equal(MemberObstacle.UnknownFeature, Assert.Single(inner.Methods).Obstacle);
    }

    [Theory]
    [InlineData(new byte[] { 0x00, 0x00, 0x1d, 0x01 })] // void[] M()
    [InlineData(new byte[] { 0x00, 0x01, 0x01, 0x01 })] // void M(void)
    [InlineData(new byte[] { 0x00, 0x01, 0x01, 0x1d, 0x10, 0x08 })] // void M(ref int[]), an array of references
    [InlineData(new byte[] { 0x00, 0x01, 0x01, 0x45, 0x08 })] // void M(pinned int)
    [InlineData(new byte[] { 0x00, 0x01, 0x01, 0x12, 0x05 })] // void M(T), T being a reference nested in itself
    [InlineData(new byte[] { 0x00, 0x01, 0x01, 0x12, 0x08 })] // void M(T), T being a definition nested in itself
    public void SignatureNoValidAssemblyHas_MakesTheReferenceUnreadable(byte[] signature)
    {
        var assembly = new TestAssembly("Lib")
        {
            Types = [("Lib", "Loop"), ("Lib", "Thing")],
            Nesting = (2, 2),
            TypeReferences = [("", "", "Loop")],
            Methods = [("M", [.. signature])],
        };

        var exception = Assert.Throws<UnreadableReferenceException>(() => MethodsOfThing(assembly));
        Assert.EndsWith("Lib.dll", exception.Path, StringComparison.Ordinal);
    }

    /// <summary>
    /// The code of a method is read from the file only when it is needed, which may have changed until then.
    /// </summary>
    [Theory]
    [InlineData(false, "Could not find file")]
    [InlineData(true, "it is not a valid .NET assembly")]
    public void FileThatChangesBeforeAMethodBodyIsRead_MakesTheReferenceUnreadable(bool isOverwritten, string reason)
    {
        var path = _directory.Combine("Lib.dll");
        File.Copy(Assert.Single(TestReferences.WithLibrary.ReferencePaths), path);
        var method = FindType(Load(path), "System", "OpenWorker").Methods.Single(static method => method.Name == "Work");
        Assert.NotEmpty(method.DeclaringType.Assembly.ReadBody(method.Handle));

        if (isOverwritten)
            File.WriteAllText(path, "no assembly");
        else
            File.Delete(path);

        var exception = Assert.Throws<UnreadableReferenceException>(() => method.DeclaringType.Assembly.ReadBody(method.Handle));
        Assert.Equal(path, exception.Path);
        Assert.StartsWith(reason, exception.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void ModifierThatIsAConstructedType_IsNotKnown()
    {
        // void M(int modopt(S)), S being the TypeSpec in row 1, which the test assembly need not have
        var method = Assert.Single(MethodsOfThing(new TestAssembly("Lib")
        {
            Types = [("Lib", "Thing")],
            Methods = [("M", [0x00, 0x01, 0x01, 0x20, 0x06, 0x08])],
        }));

        Assert.Equal(MemberObstacle.UnknownFeature, method.Obstacle);
    }

    [Fact]
    public void TypeThatDerivesFromItself_MakesTheReferenceUnreadable()
    {
        var path = Write("Lib.dll", new TestAssembly("Lib")
        {
            Types = [("Lib", "Loop")],
            BaseType = MetadataTokens.TypeDefinitionHandle(2),
        });
        var derived = Write("Derived.dll", new TestAssembly("Derived")
        {
            Types = [("Lib", "Thing")],
            TypeReferences = [("Lib", "Lib", "Loop")],
            BaseType = MetadataTokens.TypeReferenceHandle(1),
        });
        var thing = FindType(Load(path, derived), "Lib", "Thing");

        // The error is about the type in the cycle, not the one that leads to it.
        var exception = Assert.Throws<UnreadableReferenceException>(() => thing.LookupLevels);
        Assert.Equal((path, "the type 'Lib.Loop' derives from itself"), (exception.Path, exception.Reason));
    }

    [Theory]
    [InlineData("Pawn", "INamed", "Object", "Pawn", "Piece")]
    [InlineData("Queen", "INamed", "IRanked", "Object", "Piece", "Queen")]
    [InlineData("Marker", "INamed", "IRanked", "Marker", "Object", "ValueType")]
    [InlineData("ILeaf", "IBranch", "ILeaf", "IRoot", "Object")]
    public void Supertypes_AreEveryTypeAboveTheType(string typeName, params string[] expected)
    {
        var supertypes = FindType(LoadLibrary(), "System", typeName).Supertypes;

        Assert.Equal(expected, supertypes.Types.Select(static type => type.MetadataName).Order(StringComparer.Ordinal));
        Assert.Null(supertypes.Missing);
    }

    [Fact]
    public void LookupLevels_AreTheTypeAndThoseItGetsMembersFrom()
    {
        var references = Load(typeof(Library).Assembly.Location);

        Assert.Equal([["Circle"], ["Shape"], ["Object"]], Names("Circle"));
        Assert.Equal([["GenericDerived"], ["GenericBase`1"], ["Object"]], Names("GenericDerived"));
        Assert.Equal([["ILeaf"], ["IBranch", "IRoot"], ["Object"]], Names("ILeaf"));

        IEnumerable<IEnumerable<string>> Names(string type)
            => FindType(references, "System", type).LookupLevels.Types.Select(static level => level.Select(static found => found.MetadataName));
    }

    [Theory]
    [InlineData("System.Runtime", "System", "AddedLater", "System.Runtime")]
    [InlineData("System.Core", "System", "AddedLater", "System.Core")]
    [InlineData("Forwarding", "Old", "Moved", "Gone")] // Forwarded to an assembly that is not referenced
    public void MissingType_IsDescribedByTheAssemblyThatShouldHaveIt(string assembly, string @namespace, string type, string expectedAssembly)
    {
        var forwarding = Write("Forwarding.dll", new TestAssembly("Forwarding") { Forwarders = [("Old", "Moved", "Gone")] });
        var library = Write("Lib.dll", new TestAssembly("Lib")
        {
            Types = [("Lib", "Thing")],
            TypeReferences = [(assembly, @namespace, type)],
            Methods = [("M", [0x00, 0x01, 0x01, 0x12, 0x05])],
        });

        var obstacle = Assert.Single(FindType(Load(forwarding, library), "Lib", "Thing").Methods).Obstacle;

        Assert.Equal(
            expectedAssembly == "Gone"
                ? MemberObstacle.MissingReference($"{@namespace}.{type}", expectedAssembly)
                : MemberObstacle.MissingFromReference($"{@namespace}.{type}", expectedAssembly),
            obstacle);
    }

    private IEnumerable<MetadataMethod> MethodsOfThing(TestAssembly assembly)
        => FindType(Load(Write("Lib.dll", assembly)), "Lib", "Thing").Methods;

    [Fact]
    public void AssemblyNames_AreComparedIgnoringCase()
    {
        var older = Write("older.dll", new TestAssembly("Lib") { Types = [("Lib", "Thing")] });
        var newer = Write("newer.dll", new TestAssembly("LIB") { Version = new Version(2, 0, 0, 0), Types = [("Lib", "Thing")] });

        var references = Load(older, newer);

        Assert.Equal(newer, FindType(references, "Lib", "Thing").Assembly.Path);
        Assert.Same(references.FindType("Lib", "Thing"), references.FindType("lib", "Lib", "Thing"));
    }

    [Fact]
    public void Identity_IsThatOfTheAssembly()
    {
        // The pack is signed with several keys, and AssemblyName computes tokens independently.
        var paths = ReferencePack.FindAssemblies(TargetFramework.Net10, ReferencePack.GetInstalledRoots(configuredRoot: null));
        HashSet<string> tokens = [];
        foreach (var path in paths)
        {
            var expected = AssemblyName.GetAssemblyName(path);
            var identity = ReferenceAssembly.Load(path).Identity;

            Assert.Equal(expected.Name, identity.Name);
            Assert.Equal(expected.Version, identity.Version);
            Assert.Equal("", identity.Culture);
            Assert.Equal(expected.GetPublicKeyToken(), identity.PublicKeyToken.ToArray());
            tokens.Add(Convert.ToHexString(identity.PublicKeyToken.AsSpan()));
        }

        Assert.True(tokens.Count > 1);
    }

    private string Write(string file, TestAssembly assembly)
    {
        var path = _directory.Combine(file);
        File.WriteAllBytes(path, assembly.Build());
        return path;
    }
}

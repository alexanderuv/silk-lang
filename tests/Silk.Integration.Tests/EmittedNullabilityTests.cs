using System.Reflection;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// What a program declares about null is what .NET callers read from the assembly (section 10.6 and runtime semantics 10.4).
/// </summary>
public sealed class EmittedNullabilityTests
{
    private const BindingFlags Declared
        = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private const string Source = """
        import System
        func Process(name: String, nickname: String?, count: Int?): String? = nickname
        func Box(a: Any, b: Any?, n: Int, d: DayOfWeek): Any = a
        func Fill(a: String?, b: String? = null, c: String = a ?? "c"): String? = b
        func Parts(p: Person) = p.Parts()
        func Rows(p: Person) = p.Rows()
        func Words() = "a b".Split(' ')
        func UnmarkedItems() = Legacy.Items()
        var Top: String? = null
        var Held = Legacy.Something()

        interface Finder {
            func Find(name: String?): Finder?
            let Best: Finder
            func Or(name: String?): Finder = Find(name) ?? Best
        }
        interface Sure : Finder { override func Or(name: String?): Finder = self }
        open class Dog(let Name: String, var Owner: Dog?) : Finder {
            override func Find(name: String?): Finder? = Owner
            override var Best: Finder get() = self
            open func Play(with: Dog?, at: String = Name): Any? = with
        }
        class Explicit : IQuietRadio {
            override func IQuietRadio.Play(): String = "played"
            override let IQuietRadio.Track: String? = null
        }
        public abstract class LeavesOut : IUnmarkedPlayer
        struct Tag(let Text: String, let Hint: String? = null, let N: Int? = null)
        func Main() { }
        """;

    /// <summary>A nullable type is written with <c>?</c>, also one that is inferred from a member without annotations.</summary>
    [Fact]
    public void Members_SayWhatTheyDeclareAboutNull() => WithLoadedProgram(
        Source,
        static program => Assert.Equal(
            """
            Program
              <Top>k__BackingField: String?
              <Held>k__BackingField: String?
              Top: String?
              Held: String?
              get_Top(): String?
              set_Top(String?): Void
              get_Held(): String?
              set_Held(String?): Void
              Process(String, String?, Int32?): String?
              Box(Object, Object?, Int32, DayOfWeek): Object
              Fill(String?, String?, String): String?
              Fill$default(String?, String?, String, Int32): String?
              Parts(Person): String?[]
              Rows(Person): String?[][]
              Words(): String[]
              UnmarkedItems(): String?[]?
              Main(): Void
            Finder
              Best: Finder
              get_Best(): Finder
              Find(String?): Finder?
              Or(String?): Finder
            Sure
              Or$super(String?): Finder
              Finder.Or(String?): Finder
            Dog
              <Name>k__BackingField: String
              <Owner>k__BackingField: Dog?
              Name: String
              Owner: Dog?
              Best: Finder
              init(String, Dog?)
              get_Name(): String
              get_Owner(): Dog?
              set_Owner(Dog?): Void
              get_Best(): Finder
              Find(String?): Finder?
              Play(Dog?, String): Object?
              Play$default(Dog, Dog?, ref String, Int32): Void
            Explicit
              <System.IQuietRadio.Track>k__BackingField: String?
              System.IQuietRadio.Track: String?
              init()
              System.IQuietRadio.get_Track(): String?
              System.IQuietRadio.Play(): String
            LeavesOut
              init()
              Play(): String?
            Tag
              <Text>k__BackingField: String
              <Hint>k__BackingField: String?
              <N>k__BackingField: Int32?
              Text: String
              Hint: String?
              N: Int32?
              init(String, String?, Int32?)
              init(ref Tag, String, String?, Int32?)
              init$default(String, ref String?, ref Int32?, Int32): Void
              get_Text(): String
              get_Hint(): String?
              get_N(): Int32?
              ToString(): String
              Copy(String, String?, Int32?): Tag
              Copy$default(String, String?, Int32?, Int32): Tag
              Equals(Tag): Boolean
              Equals(Object?): Boolean
              GetHashCode(): Int32
              op_Equality(Tag, Tag): Boolean
              op_Inequality(Tag, Tag): Boolean
            """,
            string.Join('\n', program.Assembly.GetTypes().SelectMany(static type => MembersOf(type).Prepend(type.Name)))),
        WithLibrary);

    /// <summary>A bridge says about null what the member says whose type it has, which need not be the one that it is for.</summary>
    [Fact]
    public void Bridges_SayWhatTheMemberSaysThatHasTheirType() => WithLoadedProgram(
        """
        import System
        public open class Heir : Legacy()
        public open class Idle { public open func Rest(): Any = 1 }
        public open class Rests : Idle() { override func Rest() = Legacy() }
        public interface Resting { func Rest(): Heir }
        public abstract class Leads : Rests(), Resting
        func Main() { }
        """,
        static program => Assert.Equal(
            ["  init()", "  Rest(): Heir", "  Rests.Rest(): Legacy", "  Idle.Rest(): Legacy"],
            MembersOf(program.Assembly.GetType("Leads")!)),
        WithLibrary);

    /// <summary>A null that a .NET caller passes against the annotations gets in. Silk emits no check, as C# emits none.</summary>
    [Fact]
    public void NullFromADotNetCaller_IsNotChecked() => WithLoadedProgram(
        """
        class Named(let Name: String) { func Rename(name: String): String = name }
        func Main() { }
        """,
        static program =>
        {
            var type = program.Assembly.GetType("Named", throwOnError: true)!;
            var named = Activator.CreateInstance(type, [null]);
            Assert.Null(type.GetProperty("Name")!.GetValue(named));
            Assert.Null(type.GetMethod("Rename")!.Invoke(named, [null]));
        });

    private static IEnumerable<string> MembersOf(Type type)
    {
        var context = new NullabilityInfoContext();
        return
        [
            .. type.GetFields(Declared).Select(field => $"  {field.Name}: {NameOf(context.Create(field))}"),
            .. type.GetProperties(Declared).Select(property => $"  {property.Name}: {NameOf(context.Create(property))}"),
            .. type.GetConstructors(Declared).Where(static constructor => !constructor.IsStatic).Select(constructor => $"  init({ParametersOf(constructor)})"),
            .. type.GetMethods(Declared).Select(method => $"  {method.Name}({ParametersOf(method)}): {NameOf(context.Create(method.ReturnParameter))}"),
        ];

        string ParametersOf(MethodBase method) => string.Join(", ", method.GetParameters().Select(parameter => NameOf(context.Create(parameter))));
    }

    private static string NameOf(NullabilityInfo info)
    {
        var type = info.Type.IsByRef ? info.Type.GetElementType()! : info.Type;
        var name = info.ElementType is { } element ? $"{NameOf(element)}[]" : (Nullable.GetUnderlyingType(type) ?? type).Name;
        if (info.Type.IsByRef)
            name = $"ref {name}";
        return info.ReadState switch
        {
            NullabilityState.Nullable => $"{name}?",
            NullabilityState.Unknown when type != typeof(void) => $"{name} (unknown)",
            _ => name,
        };
    }
}

using System.Runtime.CompilerServices;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A type that the program or a referenced assembly declares, such as a class or struct. It is equal only to itself, so
/// each declaration must have exactly one symbol.
/// </summary>
internal abstract class NamedTypeSymbol : TypeSymbol
{
    protected NamedTypeSymbol(string @namespace, string name, int arity = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(arity);
        Namespace = @namespace;
        Name = name;
        Arity = arity;
    }

    /// <summary>Gets the namespace that the type is declared in, or an empty string for the root one.</summary>
    public string Namespace { get; }

    public sealed override string Name { get; }

    /// <summary>Gets the name of the type with its namespace, as a program writes it.</summary>
    public virtual string FullName => Namespace.Length == 0 ? Name : $"{Namespace}.{Name}";

    /// <summary>Gets the number of type parameters.</summary>
    public int Arity { get; }

    /// <summary>
    /// Gets the type that values of this one have in Silk, such as <c>Int</c> for the .NET type <c>System.Int32</c>.
    /// </summary>
    public virtual TypeSymbol SilkType => this;

    /// <summary>Gets the type that this one is nested in, or <see langword="null"/> at the top level.</summary>
    public abstract NamedTypeSymbol? DeclaringType { get; }

    /// <summary>Gets where the type can be used, as far as the types around it can be.</summary>
    public abstract Visibility Visibility { get; }

    /// <summary>
    /// Gets whether some code of the program can name the type. For one of a library, that can be only the code in the
    /// subclasses of the type around it.
    /// </summary>
    public abstract bool CanBeNamed { get; }

    /// <summary>
    /// Gets whether a Silk compiler emits the type. One of another language has other rules, for example about null.
    /// </summary>
    public abstract bool IsFromSilk { get; }

    public abstract bool IsAbstract { get; }

    /// <summary>
    /// Gets whether another type can extend or implement this one, so that an object of it can have more types.
    /// </summary>
    public abstract bool MayBeExtended { get; }

    /// <summary>Gets whether this is a struct that none of its members changes.</summary>
    public abstract bool IsReadOnly { get; }

    /// <summary>
    /// Gets the methods and then the properties that the type itself declares and that are used on its objects. Of a
    /// type of a library, they are only the public ones.
    /// </summary>
    public abstract IEnumerable<MemberSymbol> InstanceMembers { get; }

    /// <summary>
    /// Gets the names of the members and nested types that the type itself declares, in any order. They include those
    /// that failed or that the code cannot use.
    /// </summary>
    public abstract IEnumerable<string> NamesOfMembers { get; }

    /// <summary>
    /// Gets what the type itself declares under a name, also if no code can use it. The nested types of one of the program are not there,
    /// because what their names mean is up to its scope.
    /// </summary>
    public abstract IEnumerable<OwnMember> OwnMembersNamed(string name);

    /// <summary>
    /// Gets the explicit implementations of interface members, the methods first. They are no members of the type: only
    /// a call through the interface runs them.
    /// </summary>
    public abstract IEnumerable<MemberSymbol> ExplicitMembers { get; }

    /// <summary>Gets the <see cref="InstanceMembers"/> of this interface that the types with it get too.</summary>
    public IEnumerable<MemberSymbol> PublicMembers => InstanceMembers.Where(static member => member.Visibility != Visibility.Private);

    public IEnumerable<MemberSymbol> DeclaredMembers => InstanceMembers.Concat(ExplicitMembers);

    /// <summary>Gets the public indexers that the type itself declares. A type of the program cannot.</summary>
    public virtual IEnumerable<MemberSymbol> Indexers => [];

    public IEnumerable<MemberSymbol> MembersOfInterfaces => AllInterfaces.SelectMany(static inherited => inherited.PublicMembers);

    /// <summary>Gets every interface that the type also has and whose members it inherits, each once.</summary>
    public abstract IEnumerable<NamedTypeSymbol> AllInterfaces { get; }

    /// <summary>
    /// Gets the class that this one extends, or <see langword="null"/> if it is <c>Any</c> or not known. A class of a
    /// library has one only if both are from Silk.
    /// </summary>
    public abstract NamedTypeSymbol? BaseClass { get; }

    /// <summary>
    /// Gets every interface that an object of the type has, also those from a .NET base class and the type itself if it
    /// is an interface of a library.
    /// </summary>
    public abstract IEnumerable<NamedTypeSymbol> InterfacesOfObject { get; }

    /// <summary>Gets the interfaces that a type of the program has from its .NET base class.</summary>
    public virtual IEnumerable<NamedTypeSymbol> InterfacesOfDotNetBase => [];

    /// <summary>Gets whether a type of the program has the interface from its .NET base class.</summary>
    public virtual bool HasDotNetInterface(NamedTypeSymbol? other) => false;

    /// <summary>
    /// Finds the member of this Silk interface that overrides a method or accessor of another interface.
    /// </summary>
    public MemberSymbol? FindOverrideOf(FunctionSymbol method)
        => DeclaredMembers.FirstOrDefault(own => own.Implemented.Any(other => other.Methods.Contains(method)));

    /// <summary>Finds a property among the <see cref="InstanceMembers"/>.</summary>
    public abstract ValueMemberSymbol? FindProperty(string name);

    /// <summary>
    /// Gets whether the type has or inherits a public property with the name. For a type of the program, those that it
    /// has only from an interface don't count.
    /// </summary>
    public abstract bool HasPublicProperty(string name);

    /// <summary>
    /// Gets whether a member of this interface hides one of the other as a <c>new</c> member of C# does. In Silk it
    /// overrides that one or is an error.
    /// </summary>
    public virtual bool HidesMembersOf(NamedTypeSymbol other) => false;

    /// <summary>
    /// Finds why no program can implement a method or event of this interface, or returns <see langword="null"/> if
    /// there is none that has the name and an obstacle.
    /// </summary>
    /// <param name="parameterCount">
    /// How many parameters the method has, or <see langword="null"/> to look only for an event.
    /// </param>
    public virtual string? FindObstacleToImplement(string name, int? parameterCount) => null;

    /// <summary>
    /// Gets whether the code in the declaration of the type, the header included, can use the other type. For a type of
    /// a library, that is whether any code of the program can.
    /// </summary>
    public abstract bool CanUse(NamedTypeSymbol other);

    public bool CanUseOwnerOf(MemberSymbol member) => member.ContainingType is not { } owner || CanUse(owner);

    /// <summary>
    /// Gets whether the type, or a base class of it in the program, can use the interface of the member or of one that
    /// the member overrides.
    /// </summary>
    public virtual bool Knows(MemberSymbol member) => member.Implemented.Prepend(member).Any(CanUseOwnerOf);

    public sealed override bool Equals(TypeSymbol? other) => ReferenceEquals(this, other);

    public sealed override int GetHashCode() => RuntimeHelpers.GetHashCode(this);
}

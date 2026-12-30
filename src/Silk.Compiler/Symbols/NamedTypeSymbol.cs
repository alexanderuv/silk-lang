using System.Runtime.CompilerServices;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A type declared by name, in Silk source or in a referenced assembly's metadata,
/// such as a class or struct. A generic one is a definition with
/// <see cref="Arity"/> type parameters, which a <see cref="ConstructedTypeSymbol"/>
/// applies to type arguments.
/// </summary>
/// <remarks>
/// A named type is equal only to itself: two declarations with the same name are
/// different types, so each declaration must have exactly one symbol. A type from metadata is a
/// <see cref="References.MetadataTypeSymbol"/>, and one that the program declares a
/// <see cref="DeclaredTypeSymbol"/>.
/// </remarks>
internal abstract class NamedTypeSymbol : TypeSymbol
{
    /// <summary>
    /// Creates the symbol of the type <paramref name="name"/> declared in
    /// <paramref name="namespace"/> with <paramref name="arity"/> type parameters.
    /// </summary>
    protected NamedTypeSymbol(string @namespace, string name, int arity = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(arity);
        Namespace = @namespace;
        Name = name;
        Arity = arity;
    }

    /// <summary>
    /// Gets the namespace the type is declared in, or an empty string for the global namespace.
    /// </summary>
    public string Namespace { get; }

    /// <inheritdoc/>
    public sealed override string Name { get; }

    /// <summary>
    /// Gets the name of the type with its namespace, as a program writes it.
    /// </summary>
    public virtual string FullName => Namespace.Length == 0 ? Name : $"{Namespace}.{Name}";

    /// <summary>
    /// Gets the number of type parameters (0 for a non-generic type).
    /// </summary>
    public int Arity { get; }

    /// <summary>
    /// Gets the type that values of this one have in Silk, such as <c>Int</c> for the .NET type <c>System.Int32</c>: the
    /// primitive type that it represents, or else the type itself.
    /// </summary>
    public virtual TypeSymbol SilkType => this;

    /// <summary>
    /// Gets the type that this one is nested in, or <see langword="null"/> for one at the top level.
    /// </summary>
    public abstract NamedTypeSymbol? DeclaringType { get; }

    /// <summary>
    /// Gets where the type can be used, as far as the types around it can be.
    /// </summary>
    public abstract Visibility Visibility { get; }

    /// <summary>
    /// Gets whether some code of the program can name the type. For one of a library, that can be only the code in the subclasses
    /// of the type around it.
    /// </summary>
    public abstract bool CanBeNamed { get; }

    /// <summary>
    /// Gets whether a Silk compiler emits the type. One of another language follows other rules, about null for example.
    /// </summary>
    public abstract bool IsFromSilk { get; }

    /// <summary>
    /// Gets whether this is a class of which only the subclasses have objects.
    /// </summary>
    public abstract bool IsAbstract { get; }

    /// <summary>
    /// Gets whether another type can extend or implement this one, so that an object of it can have more types than it says.
    /// </summary>
    public abstract bool MayBeExtended { get; }

    /// <summary>
    /// Gets whether this is a struct that none of its members changes.
    /// </summary>
    public abstract bool IsReadOnly { get; }

    /// <summary>
    /// Gets the methods, and then the properties, that the type itself declares and that are used on its objects. Of a type of
    /// a library, they are the public ones. The <see cref="ExplicitMembers"/> are not among them.
    /// </summary>
    public abstract IEnumerable<MemberSymbol> InstanceMembers { get; }

    /// <summary>
    /// Gets the names of the properties, fields, methods and nested types that the type itself declares, in any order, also of those that
    /// failed. The code may not be able to use all of them.
    /// </summary>
    public abstract IEnumerable<string> NamesOfMembers { get; }

    /// <summary>
    /// Gets the methods and properties of the type that implement those of an interface explicitly, the methods first. They
    /// are no members of the type: only a call through the interface runs them. No program can name those of another language.
    /// </summary>
    public abstract IEnumerable<MemberSymbol> ExplicitMembers { get; }

    /// <summary>Gets the <see cref="InstanceMembers"/> of this interface that the types which have it get too.</summary>
    public IEnumerable<MemberSymbol> PublicMembers => InstanceMembers.Where(static member => member.Visibility != Visibility.Private);

    /// <summary>Gets the <see cref="InstanceMembers"/>, and then the <see cref="ExplicitMembers"/>.</summary>
    public IEnumerable<MemberSymbol> DeclaredMembers => InstanceMembers.Concat(ExplicitMembers);

    /// <summary>Gets the public indexers that the type itself declares. A type of the program cannot declare any.</summary>
    public virtual IEnumerable<MemberSymbol> Indexers => [];

    /// <summary>Gets the <see cref="PublicMembers"/> of <see cref="AllInterfaces"/>.</summary>
    public IEnumerable<MemberSymbol> MembersOfInterfaces => AllInterfaces.SelectMany(static inherited => inherited.PublicMembers);

    /// <summary>
    /// Gets every interface that the values of the type also have and whose members they inherit, each once.
    /// </summary>
    public abstract IEnumerable<NamedTypeSymbol> AllInterfaces { get; }

    /// <summary>
    /// Gets the class that this one extends, or <see langword="null"/> if it is <c>Any</c> or not known. A class of a library has one only if
    /// both are from Silk.
    /// </summary>
    public abstract NamedTypeSymbol? BaseClass { get; }

    /// <summary>
    /// Gets the interfaces that an object of the type has: for a type of the program those of its .NET base class
    /// and then its own, and for one of another assembly those that it has, and itself if it is an interface.
    /// </summary>
    public abstract IEnumerable<NamedTypeSymbol> InterfacesOfObject { get; }

    /// <summary>
    /// Gets the interfaces that a type of the program has from its .NET base class.
    /// </summary>
    public virtual IEnumerable<NamedTypeSymbol> InterfacesOfDotNetBase => [];

    /// <summary>
    /// Gets whether a type of the program has <paramref name="other"/>, an interface, from its .NET base class.
    /// </summary>
    public virtual bool HasDotNetInterface(NamedTypeSymbol? other) => false;

    /// <summary>Finds the member of this interface of Silk that overrides <paramref name="method"/>, a method or accessor of another interface.</summary>
    public MemberSymbol? FindOverrideOf(FunctionSymbol method)
        => DeclaredMembers.FirstOrDefault(own => own.Implemented.Any(other => other.Methods.Contains(method)));

    /// <summary>
    /// Finds the one of <see cref="InstanceMembers"/> that is the property <paramref name="name"/>.
    /// </summary>
    public abstract ValueMemberSymbol? FindProperty(string name);

    /// <summary>
    /// Gets whether the type has a public property <paramref name="name"/>, its own or an inherited one. For a type of the
    /// program, those that it has only from an interface don't count.
    /// </summary>
    public abstract bool HasPublicProperty(string name);

    /// <summary>
    /// Gets whether a member of this interface hides one of <paramref name="other"/> with the same name and parameters, as a <c>new</c>
    /// member of C# does. In Silk it overrides that one, or is an error.
    /// </summary>
    public virtual bool HidesMembersOf(NamedTypeSymbol other) => false;

    /// <summary>
    /// Finds why no program can implement a member <paramref name="name"/> of this interface, a method with as many parameters as
    /// <paramref name="parameterCount"/> says, or an event.
    /// </summary>
    /// <returns>The reason (see <see cref="References.UndeclarableMember"/>), or <see langword="null"/> if there is no such member.</returns>
    public virtual string? FindObstacleToImplement(string name, int? parameterCount) => null;

    /// <summary>
    /// Gets whether the code in the declaration of the type, the header included, can use <paramref name="other"/>. For a type of a
    /// library, that is whether any code of the program can.
    /// </summary>
    public abstract bool CanUse(NamedTypeSymbol other);

    /// <summary>Gets whether the type <see cref="CanUse"/> the one that declares <paramref name="member"/>.</summary>
    public bool CanUseOwnerOf(MemberSymbol member) => member.ContainingType is not { } owner || CanUse(owner);

    /// <summary>
    /// Gets whether the type, or a base class of it in the program, can use the owner of <paramref name="member"/>, one of an
    /// interface that the type has, or of one that the member overrides.
    /// </summary>
    public virtual bool Knows(MemberSymbol member) => member.Implemented.Prepend(member).Any(CanUseOwnerOf);

    /// <inheritdoc/>
    public sealed override bool Equals(TypeSymbol? other) => ReferenceEquals(this, other);

    /// <inheritdoc/>
    public sealed override int GetHashCode() => RuntimeHelpers.GetHashCode(this);
}

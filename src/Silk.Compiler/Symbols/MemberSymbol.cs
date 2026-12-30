using System.Diagnostics;
using Silk.Compiler.Syntax.Nodes.Other;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A function, or something with a value that is no variable, such as a property or a field. One at the top level has no
/// containing type.
/// </summary>
internal abstract class MemberSymbol : ValueSymbol
{
    /// <summary>Gets the type that declares the member, or <see langword="null"/> if none does.</summary>
    public virtual NamedTypeSymbol? ContainingType => null;

    /// <summary>Gets the type that declares the member, as Silk names it. Only a member of a type can be asked.</summary>
    public TypeSymbol Owner => ContainingType?.SilkType ?? throw new UnreachableException($"No type declares '{Name}'.");

    /// <summary>Gets whether another assembly declares the member, so that the program has to take it as it is.</summary>
    public bool IsFromLibrary => ContainingType is not (null or DeclaredTypeSymbol);

    /// <summary>Gets whether no Silk compiler emitted the member, so that its nulls only mean what its own language checks.</summary>
    public bool IsOfOtherLanguage => ContainingType is { IsFromSilk: false };

    /// <summary>Gets the name in Silk, which for a constructor or an indexer is the keyword that declares one.</summary>
    public virtual string MemberName => Name;

    /// <summary>Gets the name in diagnostics, which for a method has that of its type before it.</summary>
    public virtual string DisplayName => Name;

    /// <summary>
    /// Gets the name of a member that implements one of an interface explicitly, or <see langword="null"/> for any other.
    /// </summary>
    public virtual ExplicitName? ExplicitName => null;

    /// <summary>Gets whether the member implements one of an interface explicitly.</summary>
    public bool IsExplicit => ExplicitName is not null;

    /// <summary>Gets the name without the interface before it.</summary>
    public string SimpleName => ExplicitName?.Member ?? Name;

    /// <summary>Gets the type of the value that the member has or returns. The first read of one that is not written infers it.</summary>
    public TypeSymbol Type => TypeSource?.Type ?? InferredType?.Type ?? WrittenType ?? throw new UnreachableException($"'{Name}' has no type.");

    /// <summary>Gets the type that the member was created with, or <see langword="null"/> if it has it from elsewhere.</summary>
    protected virtual TypeSymbol? WrittenType => null;

    /// <summary>Gets the type if it is inferred, or <see langword="null"/>.</summary>
    protected InferredType? InferredType { get; set; }

    /// <summary>
    /// Gets the member whose type this one has: the one that it implements explicitly without saying another type, or the one that
    /// it is generated for.
    /// </summary>
    protected MemberSymbol? TypeSource { get; set; }

    /// <summary>Gets whether the type is inferred, because the program does not write it.</summary>
    public bool IsTypeInferred => TypeSource is null && InferredType is not null;

    /// <summary>Gets whether a read of <see cref="Type"/> infers nothing.</summary>
    public bool IsTypeKnown => TypeSource?.IsTypeKnown ?? InferredType?.IsKnown ?? true;

    /// <summary>
    /// Gives the member the type of <paramref name="implemented"/>, which it implements explicitly, if its own would be inferred. Its
    /// value is then checked against it.
    /// </summary>
    public void TakeTypeOf(MemberSymbol implemented)
    {
        if (IsTypeInferred)
            TypeSource = implemented;
    }

    /// <summary>
    /// Gets whether the member says that its value is never a null reference (see <see cref="TypeSymbol.IsNeverNullReference"/>), so
    /// that one that may be does not fit it.
    /// </summary>
    public virtual bool IsNeverNull => Type.IsNeverNullReference;

    /// <summary>
    /// Gets whether the value is a reference that may be null (see <see cref="TypeSymbol.MayBeNullReference"/>).
    /// </summary>
    /// <param name="type">
    /// The type of the member, which may only just have been inferred. One of a library knows more than the type says, and does not
    /// need it.
    /// </param>
    public virtual bool MayBeNull(TypeSymbol type) => type.MayBeNullReference;

    /// <summary>
    /// Gets the method that reads the member, or <see langword="null"/> if it is no property, or one that a subclass
    /// cannot read.
    /// </summary>
    public virtual FunctionSymbol? GetMethod => null;

    /// <summary>
    /// Gets the method that assigns the member, or <see langword="null"/> if it is no property, or one that a subclass
    /// cannot assign.
    /// </summary>
    public virtual FunctionSymbol? SetMethod => null;

    /// <summary>Gets whether the member is a property with a setter, which an override needs too.</summary>
    public virtual bool HasSetter => SetMethod is not null;

    /// <summary>Gets the accessors of the member, or the member itself if it is a function.</summary>
    public virtual IEnumerable<FunctionSymbol> Methods => new[] { GetMethod, SetMethod }.OfType<FunctionSymbol>();

    /// <summary>Gets the methods that .NET matches for this member of an interface: its own, or those that they override.</summary>
    public IEnumerable<FunctionSymbol> Slots => Methods.SelectMany(static method => method.CalledThrough.DefaultIfEmpty(method));

    /// <summary>Gets whether the member is used without an object.</summary>
    public abstract bool IsStatic { get; }

    /// <summary>
    /// Gets the modifiers that the program writes. A member of a library has none, and neither has a constructor, because nothing can
    /// override it.
    /// </summary>
    public virtual IReadOnlyList<Modifier> Modifiers => [];

    /// <summary>
    /// Gets where the member can be used. An override has the visibility of what it overrides or implements, and any other modifier
    /// is an error.
    /// </summary>
    /// <remarks>Only a <c>public</c> member implements another, unless it does so explicitly: no code can name that one.</remarks>
    public virtual Visibility Visibility
        => IsExplicit ? Visibility.Private : Implemented.Count > 0 ? Visibility.Public : Overridden?.Visibility ?? DeclaredVisibility;

    /// <summary>Gets the visibility that the declaration gives the member.</summary>
    protected virtual Visibility DeclaredVisibility => Visibility.Public;

    /// <summary>Gets whether the member is <c>public</c> and used on an object.</summary>
    public bool IsPublicInstance => Visibility == Visibility.Public && !IsStatic;

    /// <summary>Gets whether the member has no body, so that subclasses or implementing types supply it.</summary>
    public virtual bool IsAbstract => IsMarkedInClass(ModifierKind.Abstract) || ContainingType is InterfaceSymbol && !IsExplicit && LacksBody;

    /// <summary>Gets whether the declaration has no body, so that the member of an interface is abstract.</summary>
    protected virtual bool LacksBody => false;

    /// <summary>Gets whether the program marks the member with <c>open</c>, so that a subclass can override it.</summary>
    public bool IsOpen => IsMarkedInClass(ModifierKind.Open);

    /// <summary>Gets whether the member is marked <c>final</c>, or .NET marks it so.</summary>
    /// <remarks>
    /// In the program that only makes a difference for an override. Beside <c>open</c> or <c>abstract</c> it is an error and does not
    /// count.
    /// </remarks>
    public virtual bool IsFinal => IsMarkedInClass(ModifierKind.Final) && !IsOpen && !IsAbstract;

    /// <summary>
    /// Gets whether the compiler adds the member to an abstract class for one of an interface that the class leaves to its
    /// subclasses.
    /// </summary>
    public virtual bool IsLeftOut => false;

    /// <summary>Gets whether the program marks the member with <c>override</c>, also where it implements one of an interface.</summary>
    public bool IsMarkedOverride => ContainingType is not null && IsMarked(ModifierKind.Override);

    /// <summary>
    /// Gets whether a subclass can override the member, or a type implement it if it is one of an interface. The program may still
    /// have no way to declare one like it (see <see cref="DeclarationObstacle"/>).
    /// </summary>
    /// <remarks>
    /// One that overrides or implements another counts as an <c>override</c> even where that modifier is missing, which is an error.
    /// </remarks>
    public virtual bool CanBeOverridden
        => (IsOpen || IsAbstract || IsMarkedOverride || Overridden is not null || Implemented.Count > 0 || IsForOthersInInterface) && !IsFinal;

    /// <summary>Gets why nothing in the program can override the member, or <see langword="null"/> if a member of a subclass can.</summary>
    public virtual string? ReasonNotToOverride => CanBeOverridden ? null : IsFinal ? ModifierAdvice.MarkedFinal : ModifierAdvice.NotOpen;

    /// <summary>Gets whether this is a member of an interface that not only the interface itself uses.</summary>
    protected virtual bool IsForOthersInInterface => ContainingType is InterfaceSymbol && Visibility != Visibility.Private;

    /// <summary>
    /// Gets the member of the closest base class that this one overrides, or <see langword="null"/> if there is none or it is not
    /// known.
    /// </summary>
    public virtual MemberSymbol? Overridden => null;

    /// <summary>
    /// Gets the interface members that this one implements, or overrides if it is one of an interface. One of a class may also
    /// override one of a base class.
    /// </summary>
    public virtual IReadOnlyList<MemberSymbol> Implemented => [];

    /// <summary>Gets why a program cannot use the member, or <see langword="null"/> if it can.</summary>
    public virtual MemberObstacle? Obstacle => null;

    /// <summary>
    /// Gets the <see cref="Obstacle"/> that a method or property has even if its type is not generic. Without one, only code that
    /// names that type is a problem.
    /// </summary>
    public virtual MemberObstacle? OwnObstacle => null;

    /// <summary>
    /// Gets why the kind or signature of the member keeps the program from overriding or implementing it, or
    /// <see langword="null"/> if they do not.
    /// </summary>
    public virtual string? DeclarationObstacle => null;

    /// <summary>Gets whether the program writes <paramref name="kind"/> for the member.</summary>
    protected bool IsMarked(ModifierKind kind) => Modifiers.Any(modifier => modifier.Kind == kind);

    // The modifiers that say what a subclass can override apply only in a class.
    private bool IsMarkedInClass(ModifierKind kind) => ContainingType is ClassSymbol && !IsExplicit && IsMarked(kind);
}

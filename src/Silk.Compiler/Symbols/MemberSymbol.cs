using System.Diagnostics;
using Silk.Compiler.Syntax.Nodes.Other;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A function, a property or a field. One at the top level has no containing type.
/// </summary>
internal abstract class MemberSymbol : ValueSymbol
{
    /// <summary>Gets the type that declares the member, or <see langword="null"/> if none does.</summary>
    public virtual NamedTypeSymbol? ContainingType => null;

    /// <summary>Gets the type that declares the member, as Silk names it. The member must have one.</summary>
    public TypeSymbol Owner => ContainingType?.SilkType ?? throw new UnreachableException($"No type declares '{Name}'.");

    public bool IsFromLibrary => ContainingType is not (null or DeclaredTypeSymbol);

    /// <summary>
    /// Gets whether no Silk compiler emitted the member, so that its nulls mean only what its own language checks.
    /// </summary>
    public bool IsOfOtherLanguage => ContainingType is { IsFromSilk: false };

    /// <summary>Gets the name in Silk, which for a constructor or indexer is the keyword that declares one.</summary>
    public virtual string MemberName => Name;

    /// <summary>Gets the name in diagnostics, which for a method has that of its type before it.</summary>
    public virtual string DisplayName => Name;

    /// <summary>Gets the name of a member that implements one of an interface explicitly.</summary>
    public virtual ExplicitName? ExplicitName => null;

    /// <summary>Gets whether the member implements one of an interface explicitly.</summary>
    public bool IsExplicit => ExplicitName is not null;

    /// <summary>Gets the name without the interface before it.</summary>
    public string SimpleName => ExplicitName?.Member ?? Name;

    /// <summary>Gets the type of the value that the member has or returns. The first read can infer it.</summary>
    public TypeSymbol Type => TypeSource?.Type ?? InferredType?.Type ?? WrittenType ?? throw new UnreachableException($"'{Name}' has no type.");

    /// <summary>Gets the type that the member was created with.</summary>
    protected virtual TypeSymbol? WrittenType => null;

    protected InferredType? InferredType { get; set; }

    /// <summary>
    /// Gets the member whose type this one has: the one that it implements explicitly without writing a type, or the
    /// one that it is generated for.
    /// </summary>
    protected MemberSymbol? TypeSource { get; set; }

    public bool IsTypeInferred => TypeSource is null && InferredType is not null;

    /// <summary>Gets whether a read of <see cref="Type"/> infers nothing.</summary>
    public bool IsTypeKnown => TypeSource?.IsTypeKnown ?? InferredType?.IsKnown ?? true;

    /// <summary>
    /// Gives the member the type of the one that it implements explicitly, if its own would be inferred. Its value is
    /// then checked against that type.
    /// </summary>
    public void TakeTypeOf(MemberSymbol implemented)
    {
        if (IsTypeInferred)
            TypeSource = implemented;
    }

    /// <summary>Gets whether a reference that may be null does not fit the member.</summary>
    public virtual bool IsNeverNull => Type.IsNeverNullReference;

    /// <summary>Gets whether the value is a reference that may be null.</summary>
    /// <param name="type">
    /// The type of the member, which may only just have been inferred. A member of a library knows more than that says.
    /// </param>
    public virtual bool MayBeNull(TypeSymbol type) => type.MayBeNullReference;

    /// <summary>Gets the getter of a property, or <see langword="null"/> if a subclass cannot read it.</summary>
    public virtual FunctionSymbol? GetMethod => null;

    /// <summary>Gets the setter of a property, or <see langword="null"/> if a subclass cannot assign it.</summary>
    public virtual FunctionSymbol? SetMethod => null;

    /// <summary>Gets whether the member is a property with a setter, which an override needs too.</summary>
    public virtual bool HasSetter => SetMethod is not null;

    /// <summary>Gets the accessors of the member, or the member itself if it is a function.</summary>
    public virtual IEnumerable<FunctionSymbol> Methods => new[] { GetMethod, SetMethod }.OfType<FunctionSymbol>();

    /// <summary>Gets the methods that .NET matches for this interface member: its own or those they override.</summary>
    public IEnumerable<FunctionSymbol> Slots => Methods.SelectMany(static method => method.CalledThrough.DefaultIfEmpty(method));

    public abstract bool IsStatic { get; }

    /// <summary>
    /// Gets the modifiers that the program writes. A constructor has none here, because nothing can override it.
    /// </summary>
    public virtual IReadOnlyList<Modifier> Modifiers => [];

    /// <summary>
    /// Gets where the member can be used. An override has the visibility of what it overrides or implements, and no
    /// code can name an explicit implementation.
    /// </summary>
    public virtual Visibility Visibility
        => IsExplicit ? Visibility.Private : Implemented.Count > 0 ? Visibility.Public : Overridden?.Visibility ?? DeclaredVisibility;

    protected virtual Visibility DeclaredVisibility => Visibility.Public;

    public bool IsPublicInstance => Visibility == Visibility.Public && !IsStatic;

    public virtual bool IsAbstract => IsMarkedInClass(ModifierKind.Abstract) || ContainingType is InterfaceSymbol && !IsExplicit && LacksBody;

    protected virtual bool LacksBody => false;

    public bool IsOpen => IsMarkedInClass(ModifierKind.Open);

    /// <summary>
    /// Gets whether the member is marked <c>final</c>, or .NET marks it so. Beside <c>open</c> or <c>abstract</c> that
    /// is an error and does not count.
    /// </summary>
    public virtual bool IsFinal => IsMarkedInClass(ModifierKind.Final) && !IsOpen && !IsAbstract;

    /// <summary>
    /// Gets whether the compiler adds the member to a class for one of an interface that the class leaves to its
    /// subclasses.
    /// </summary>
    public virtual bool IsLeftOut => false;

    /// <summary>Gets whether the member is marked <c>override</c>, or generated as if it were.</summary>
    public virtual bool IsMarkedOverride => ContainingType is not null && IsMarked(ModifierKind.Override);

    /// <summary>
    /// Gets whether another member may override or implement this one, if no <see cref="DeclarationObstacle"/> prevents
    /// it. An override counts as one also where its modifier is missing, which is an error.
    /// </summary>
    public virtual bool CanBeOverridden
        => (IsOpen || IsAbstract || IsMarkedOverride || Overridden is not null || Implemented.Count > 0 || IsForOthersInInterface) && !IsFinal;

    /// <summary>
    /// Gets why nothing in the program can override the member, or <see langword="null"/> if something can.
    /// </summary>
    public virtual string? ReasonNotToOverride => CanBeOverridden ? null : IsFinal ? ModifierAdvice.MarkedFinal : ModifierAdvice.NotOpen;

    /// <summary>Gets whether this is a member of an interface that not only the interface itself uses.</summary>
    protected virtual bool IsForOthersInInterface => ContainingType is InterfaceSymbol && Visibility != Visibility.Private;

    /// <summary>
    /// Gets the member of the closest base class that this one overrides, or <see langword="null"/> if it is not known.
    /// </summary>
    public virtual MemberSymbol? Overridden => null;

    /// <summary>Gets the interface members that this one implements, or overrides if it is in an interface.</summary>
    public virtual IReadOnlyList<MemberSymbol> Implemented => [];

    /// <summary>Gets why a program cannot use the member, or <see langword="null"/> if it can.</summary>
    public virtual MemberObstacle? Obstacle => null;

    /// <summary>
    /// Gets the <see cref="Obstacle"/> that the member has even if its type is not generic. Without one, only code that
    /// names that type is a problem.
    /// </summary>
    public virtual MemberObstacle? OwnObstacle => null;

    /// <summary>Gets why the program has no way to declare an override or implementation of the member.</summary>
    public virtual string? DeclarationObstacle => null;

    protected bool IsMarked(ModifierKind kind) => Modifiers.Any(modifier => modifier.Kind == kind);

    // The modifiers that say what a subclass can override apply only in a class.
    private bool IsMarkedInClass(ModifierKind kind) => ContainingType is ClassSymbol && !IsExplicit && IsMarked(kind);
}

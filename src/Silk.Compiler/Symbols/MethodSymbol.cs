using System.Collections.Immutable;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A method of a class, struct or interface, which the program declares in the body of the type or the compiler
/// generates. It is called on a value of the type, which is <c>self</c> in its body and in the
/// default values of its parameters.
/// </summary>
/// <param name="declaringType">The type that has the method.</param>
/// <param name="name">The method's name.</param>
/// <param name="parameters">The method's parameters.</param>
/// <param name="returnType">The return type.</param>
/// <param name="declaration">The declaration, or <see langword="null"/> for a generated method.</param>
/// <param name="visibility">The visibility of a generated method.</param>
/// <param name="isAbstract">Whether a generated method has no body.</param>
/// <param name="isMutating">Whether a generated method of a struct changes it.</param>
/// <param name="isOverride">Whether a generated method overrides another.</param>
/// <param name="explicitName">The name of a method that implements one of an interface explicitly, or <see langword="null"/>.</param>
internal sealed class MethodSymbol(
    DeclaredTypeSymbol declaringType,
    string name,
    IReadOnlyList<ParameterSymbol> parameters,
    TypeSymbol returnType,
    FunctionDeclaration? declaration = null,
    Visibility visibility = Visibility.Public,
    bool isAbstract = false,
    bool isMutating = false,
    bool isOverride = false,
    ExplicitName? explicitName = null)
    : FunctionSymbol(explicitName?.Name ?? name, parameters, returnType, intrinsic: null, declaration)
{
    /// <summary>
    /// The suffix of the name of a method with the body of an interface member, which code runs without dispatching.
    /// </summary>
    public const string ForwarderSuffix = "$super";

    /// <summary>
    /// The suffix of the name of a bridge in a class or struct that runs one of its members: a public one, or an explicit
    /// implementation that it declares for another interface.
    /// </summary>
    public const string BridgeSuffix = "$bridge";

    /// <summary>
    /// The suffix of the name of a bridge for an interface member that its class does not implement, but leaves to its
    /// subclasses, or to an explicit implementation or a default that it inherits. Another assembly reads from it that the
    /// class has no implementation.
    /// </summary>
    public const string LeavingSuffix = "$left";

    /// <summary>
    /// The suffix of the name of a bridge to a default or an explicit implementation that its class inherits, although the class
    /// lists the interface itself. Without the bridge, .NET would run one of its <see cref="ClassSymbol.LeftOutMembers"/>.
    /// </summary>
    public const string ListedSuffix = "$listed";

    /// <summary>Gets the type that has the method.</summary>
    public DeclaredTypeSymbol DeclaringType { get; } = declaringType;

    /// <inheritdoc/>
    public override DeclaredTypeSymbol EnclosingType => DeclaringType;

    /// <inheritdoc/>
    public override ExplicitName? ExplicitName { get; } = explicitName;

    /// <inheritdoc/>
    public override string MetadataName => ExplicitName is { } known ? known.InMetadata(known.Member) : Name;

    private readonly Visibility _declaredVisibility = declaration is null ? visibility : Visibility.Of(declaration.Modifiers, declaringType);

    /// <inheritdoc/>
    /// <remarks>
    /// An override has the visibility of the method that it overrides or implements, and any other modifier is an error.
    /// Only a <c>public</c> one implements another, unless it does so explicitly: no code can name that one.
    /// </remarks>
    public override Visibility Visibility => ExplicitName is not null ? Visibility.Private : Implemented.IsEmpty ? Overridden?.Visibility ?? _declaredVisibility : Visibility.Public;

    /// <inheritdoc/>
    public override bool IsMutating { get; } = isMutating || declaringType is StructSymbol && HasModifier(declaration, ModifierKind.Mutating);

    /// <inheritdoc/>
    public override bool IsMarkedOverride => HasModifier(Declaration, ModifierKind.Override);

    /// <summary>Gets whether the method is marked <c>override</c>, or generated as if it were.</summary>
    public bool IsOverride => isOverride || IsMarkedOverride;

    /// <inheritdoc/>
    public override bool IsLeftOut => IsGenerated && IsAbstract && DeclaringType is ClassSymbol;

    /// <summary>
    /// Gets whether the method is <c>open</c>, so that a subclass can override it.
    /// </summary>
    public bool IsOpen { get; } = declaringType is ClassSymbol && explicitName is null && HasModifier(declaration, ModifierKind.Open);

    /// <inheritdoc/>
    /// <remarks>
    /// The subclasses that can be created must override it. A method of an interface is one when it has no body.
    /// </remarks>
    public override bool IsAbstract { get; } = declaringType switch
    {
        _ when isAbstract => true,
        _ when explicitName is not null => false,
        ClassSymbol => HasModifier(declaration, ModifierKind.Abstract),
        InterfaceSymbol => declaration is { Body: null },
        _ => false,
    };

    /// <summary>
    /// Gets whether the method is <c>final</c>, which only makes a difference for an override. Beside
    /// <c>open</c> or <c>abstract</c> it is an error and does not count.
    /// </summary>
    public bool IsFinal => HasModifier(Declaration, ModifierKind.Final) && !IsOpen && !IsAbstract;

    /// <inheritdoc/>
    /// <remarks>
    /// One that overrides or implements another counts as an <c>override</c> even where that modifier is missing, which is
    /// an error.
    /// </remarks>
    public override bool CanBeOverridden
        => (IsOpen || IsAbstract || IsOverride || Overridden is not null || !Implemented.IsEmpty || IsPublicInInterface) && !IsFinal;

    /// <inheritdoc/>
    public override bool IsVirtual
        => ExplicitName is not null
            || _implementedByBridge is not null
            || IsOpen
            || IsAbstract
            || IsOverride
            || IsPublicInInterface;

    // Only the interface itself uses a 'private' one.
    private bool IsPublicInInterface => DeclaringType is InterfaceSymbol && Visibility != Visibility.Private && !IsForwarder;

    // One of the forwarders of the type runs the same method on every object.
    private bool IsForwarder { get; init; }

    private FunctionSymbol? _overridden;

    /// <inheritdoc/>
    /// <remarks>
    /// It is a <see cref="MethodSymbol"/> or a <see cref="References.MetadataMethod"/>, and <see langword="null"/> until
    /// <see cref="Override"/> has set it.
    /// </remarks>
    public override FunctionSymbol? Overridden => _overridden;

    private ImmutableArray<FunctionSymbol> _implemented = [];

    /// <inheritdoc/>
    /// <remarks>Each is a <see cref="MethodSymbol"/> or a <see cref="References.MetadataMethod"/>.</remarks>
    public override ImmutableArray<FunctionSymbol> Implemented => _implemented;

    /// <summary>
    /// Gets whether this is a method of an interface that overrides one of an extended interface. A call finds it at the level of that one.
    /// </summary>
    public bool IsOverrideInInterface => DeclaringType is InterfaceSymbol && !Implemented.IsEmpty;

    /// <inheritdoc/>
    public override ImmutableArray<FunctionSymbol> CalledThrough
        => DeclaringType is InterfaceSymbol && ExplicitName is null ? FindImplementedSlots() : [];

    private readonly FunctionSymbol? _implementedByBridge;

    /// <inheritdoc/>
    public override TypeSymbol MetadataReturnType => _implementedByBridge is not null ? ReturnType : base.MetadataReturnType;

    /// <inheritdoc/>
    /// <remarks>
    /// One of the <see cref="DeclaredTypeSymbol.Bridges"/> has the member that it is for. One that the program declares
    /// has all those that override nothing themselves (see <see cref="CalledThrough"/>).
    /// </remarks>
    public override ImmutableArray<FunctionSymbol> ExplicitlyImplemented
        => _implementedByBridge is not null ? [_implementedByBridge]
            : ExplicitName is not null ? FindImplementedSlots()
            : [];

    // Those of them that override nothing themselves.
    private ImmutableArray<FunctionSymbol> FindImplementedSlots() => [.. Implemented.Where(static method => method.Implemented.IsEmpty)];

    /// <summary>
    /// Creates one of the <see cref="DeclaredTypeSymbol.Bridges"/> of <paramref name="declaringType"/>, which implements
    /// <paramref name="member"/> whatever its own name is.
    /// </summary>
    /// <param name="declaringType">The type.</param>
    /// <param name="member">The member of an interface.</param>
    /// <param name="implementation">The method that it runs. In an interface, the member has no body if this has none.</param>
    public static MethodSymbol CreateBridge(DeclaredTypeSymbol declaringType, FunctionSymbol member, FunctionSymbol implementation)
    {
        var isInterface = declaringType is InterfaceSymbol;
        var suffix = isInterface ? ""
            : implementation.ContainingType is { IsInterface: true } || implementation.MetadataName.EndsWith(ForwarderSuffix, StringComparison.Ordinal) ? LeavingSuffix
            : BridgeSuffix;
        // The full name of the interface tells apart those of two that have the same name.
        return new(declaringType, $"{member.ContainingType?.FullName}.{member.Name}{suffix}", member, isInterface && implementation.IsAbstract, implementation.IsMutating);
    }

    /// <summary>
    /// Creates one of the <see cref="ClassSymbol.LeftOutBridges"/> of <paramref name="declaringType"/>, for
    /// <paramref name="member"/>, one of an interface or of a base class, that calls <paramref name="implementation"/>.
    /// </summary>
    public static MethodSymbol CreateLeftOutBridge(ClassSymbol declaringType, FunctionSymbol member, FunctionSymbol implementation)
    {
        var suffix = member.ContainingType is not { IsInterface: true } declaring ? ""
            : !implementation.IsAbstract && declaringType.Interfaces.Contains(declaring) ? ListedSuffix
            : LeavingSuffix;
        return new(declaringType, $"{member.ContainingType?.FullName}.{member.Name}{suffix}", member, isAbstract: false, isMutating: false);
    }

    /// <summary>
    /// Creates one of the <see cref="ClassSymbol.SlotBridges"/> of <paramref name="declaringType"/>, for
    /// <paramref name="overridden"/>, which calls <paramref name="overriding"/> and has its return type: .NET allows no other one.
    /// </summary>
    public static MethodSymbol CreateSlotBridge(ClassSymbol declaringType, FunctionSymbol overridden, FunctionSymbol overriding)
        => new(declaringType, $"{overridden.ContainingType?.FullName}.{overridden.Name}", overridden, isAbstract: false, isMutating: false, typeSource: overriding);

    /// <summary>
    /// Creates the abstract method of <paramref name="declaringType"/> for <paramref name="member"/>, one of an interface that
    /// the class leaves to its subclasses (see <see cref="ClassSymbol.LeftOutMembers"/>).
    /// </summary>
    public static MethodSymbol CreateLeftOut(ClassSymbol declaringType, FunctionSymbol member)
        => new(declaringType, member.Name, CopyParameters(member), member.ReturnType, isAbstract: true, isOverride: true) { ReturnTypeSource = member };

    /// <summary>
    /// Creates one of the <see cref="DeclaredTypeSymbol.Forwarders"/>, which calls <paramref name="implementation"/>, an
    /// explicit implementation, and can be called in other types, also in those of another assembly.
    /// </summary>
    public static MethodSymbol CreateForwarder(FunctionSymbol implementation)
        => new(
            implementation.EnclosingType!,
            implementation.MetadataName + ForwarderSuffix,
            CopyParameters(implementation),
            implementation.ReturnType)
        {
            IsForwarder = true,
            ReturnTypeSource = implementation,
        };

    private MethodSymbol(DeclaredTypeSymbol declaringType, string name, FunctionSymbol member, bool isAbstract, bool isMutating, FunctionSymbol? typeSource = null)
        : this(
            declaringType,
            name,
            CopyParameters(member),
            (typeSource ?? member).ReturnType,
            visibility: Visibility.Private,
            isAbstract: isAbstract,
            isMutating: isMutating)
    {
        _implementedByBridge = member;
        ReturnTypeSource = typeSource ?? member;
    }

    private static ParameterSymbol[] CopyParameters(FunctionSymbol function)
        => [.. function.Parameters.Select(static (parameter, i) => new ParameterSymbol(parameter.Name, parameter.Type, i))];

    /// <summary>
    /// Gets whether the compiler generates the method and the program does not declare it.
    /// </summary>
    public bool IsGenerated => Declaration is null;

    /// <inheritdoc/>
    public override string DisplayName => $"{DeclaringType.Name}.{Name}";

    /// <summary>
    /// Gets the method that declares the default values of this one: one that it overrides or implements, directly or not,
    /// or itself if none of those has any. Those of a <see cref="References.MetadataMethod"/> are the constants
    /// in its metadata.
    /// </summary>
    public FunctionSymbol DefaultsDeclaration => DefaultsDeclarations.FirstOrDefault(this);

    /// <inheritdoc/>
    public override IEnumerable<FunctionSymbol> DefaultsDeclarations
    {
        get
        {
            if (Overridden is { } overridden)
                return overridden.DefaultsDeclarations.Union(_defaultsOfImplemented);

            return !Implemented.IsEmpty ? _defaultsOfImplemented : HasDefaults ? [this] : [];
        }
    }

    // Those of the implemented methods, which are found once: each of them has those that it overrides itself in its list.
    private ImmutableArray<FunctionSymbol> _defaultsOfImplemented = [];

    /// <summary>
    /// Makes <paramref name="overridden"/>, which has the same parameter types, the method that this one overrides, and
    /// gives this one its default values. A <c>private</c> method, which only an error allows here, gives it no more than
    /// those: this one would be <c>private</c> too, so a class further down might not see it and override the same method.
    /// </summary>
    public void Override(FunctionSymbol overridden)
    {
        if (overridden.Visibility != Visibility.Private)
            _overridden = overridden;
        InheritDefaults(overridden);
    }

    /// <summary>
    /// Makes <paramref name="implemented"/> the interface methods that this one implements, or overrides if it is one of an
    /// interface, and gives this one the default values of <paramref name="defaults"/>, which declare those that it has from
    /// them.
    /// </summary>
    public void Implement(ImmutableArray<FunctionSymbol> implemented, ImmutableArray<FunctionSymbol> defaults)
    {
        _implemented = implemented;
        // A call names the interface member, and has its default values.
        if (ExplicitName is not null)
            return;

        _defaultsOfImplemented = defaults;
        foreach (var method in defaults)
            InheritDefaults(method);
    }

    private void InheritDefaults(FunctionSymbol overridden)
    {
        foreach (var (parameter, inherited) in Parameters.Zip(overridden.Parameters))
        {
            if (inherited.HasDefault)
                parameter.InheritDefault();
        }
    }

    private static bool HasModifier(FunctionDeclaration? declaration, ModifierKind kind)
        => declaration?.Modifiers.Any(modifier => modifier.Kind == kind) ?? false;
}

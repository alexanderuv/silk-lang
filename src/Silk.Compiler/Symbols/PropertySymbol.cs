using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.References;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A property that the program declares: a parameter of the primary constructor of a type, one in the
/// body of a type, or one at the top level (rule 4.22.7), which is static. Code uses it through its
/// accessors, except code inside a struct, which uses the backing field of one without custom accessors
/// (rule 4.4.2.2).
/// </summary>
internal sealed class PropertySymbol : ValueMemberSymbol
{
    private readonly TypeSymbol? _type;
    private readonly InferredType? _inferredType;
    private bool _isPlatformTypeInferred;
    // The interface property that has the type, if this one implements it explicitly and does not say another, or is generated for it.
    private ValueMemberSymbol? _typeSource;
    private readonly BackingFieldSymbol? _backingField;
    // What the modifiers of the property and of its setter say, or null for a setter without any.
    private readonly Visibility _declaredVisibility;
    private readonly Visibility? _declaredSetterVisibility;

    /// <summary>
    /// Creates the property that <paramref name="parameter"/>, one of the primary constructor of
    /// <paramref name="declaringType"/>, declares. Its accessors are generated.
    /// </summary>
    /// <param name="declaringType">The type that declares the property.</param>
    /// <param name="parameter">The parameter, with <c>let</c> or <c>var</c>.</param>
    /// <param name="type">The type of its value.</param>
    public PropertySymbol(DeclaredTypeSymbol declaringType, PrimaryConstructorParameter parameter, TypeSymbol type)
        : this(declaringType, parameter.Name, parameter.Modifiers, new PropertyShape(IsMutable: parameter.IsVar, HasSetter: parameter.IsVar, HasBackingField: true))
    {
        _type = type;
        TypeSyntax = parameter.Type;
    }

    /// <summary>
    /// Creates a property that the body of <paramref name="declaringType"/> or the top level declares.
    /// </summary>
    /// <param name="declaringType">The type that declares the property, or <see langword="null"/> at the top level.</param>
    /// <param name="declaration">The declaration.</param>
    /// <param name="shape">Which parts it has.</param>
    /// <param name="type">The type of its value.</param>
    /// <param name="explicitName">The name of a property that implements one of an interface explicitly, or <see langword="null"/>.</param>
    public PropertySymbol(DeclaredTypeSymbol? declaringType, PropertyDeclaration declaration, PropertyShape shape, TypeSymbol type, ExplicitName? explicitName = null)
        : this(declaringType, declaration, shape, explicitName)
        => _type = type;

    /// <summary>
    /// Creates a property that the body of <paramref name="declaringType"/> or the top level declares,
    /// whose type is inferred from its initializer on the first read of <see cref="Type"/>.
    /// </summary>
    /// <param name="declaringType">The type that declares the property, or <see langword="null"/> at the top level.</param>
    /// <param name="declaration">The declaration.</param>
    /// <param name="shape">Which parts it has.</param>
    /// <param name="inferType">Binds the property's initializer and returns its type; called once.</param>
    /// <param name="recordCycle">Records a cycle: a read of the type while it is being inferred.</param>
    /// <param name="explicitName">The name of a property that implements one of an interface explicitly, or <see langword="null"/>.</param>
    public PropertySymbol(
        DeclaredTypeSymbol? declaringType,
        PropertyDeclaration declaration,
        PropertyShape shape,
        Func<PropertySymbol, TypeSymbol> inferType,
        Action<PropertySymbol> recordCycle,
        ExplicitName? explicitName = null)
        : this(declaringType, declaration, shape, explicitName)
        => _inferredType = new InferredType(() => inferType(this), () => recordCycle(this));

    private PropertySymbol(DeclaredTypeSymbol? declaringType, PropertyDeclaration declaration, PropertyShape shape, ExplicitName? explicitName)
        : this(declaringType, declaration.Name, declaration.Modifiers, shape, explicitName)
    {
        Declaration = declaration;
        TypeSyntax = declaration.Type;

        // The setter of an interface property is as visible as the property, and a modifier that says otherwise is an error.
        if (declaringType is not InterfaceSymbol)
            _declaredSetterVisibility = Visibility.FindModifier(declaration.Accessors?.Setter?.Modifiers ?? [], declaringType)?.Kind.Visibility;
    }

    private PropertySymbol(DeclaredTypeSymbol? declaringType, Token name, IReadOnlyList<Modifier> modifiers, PropertyShape shape, ExplicitName? explicitName = null)
    {
        DeclaringType = declaringType;
        ExplicitName = explicitName;
        Name = explicitName?.Name ?? name.Value as string ?? "";
        DeclaredAt = name.Span;
        IsMutable = shape.IsMutable;
        HasSetter = shape.HasSetter;
        Modifiers = modifiers;
        _declaredVisibility = Visibility.Of(modifiers, declaringType);
        MayLackBackingField = shape.MayLackBackingField;
        _backingField = shape.HasBackingField ? new BackingFieldSymbol(this) : null;
    }

    /// <summary>
    /// Creates the abstract property of <paramref name="declaringType"/> for <paramref name="member"/>, one of an interface that
    /// the class leaves to its subclasses (see <see cref="ClassSymbol.LeftOutMembers"/>).
    /// </summary>
    public PropertySymbol(ClassSymbol declaringType, ValueMemberSymbol member)
    {
        DeclaringType = declaringType;
        Name = member.Name;
        DeclaredAt = declaringType.Declaration.Name.Span;
        IsMutable = member.HasSetter;
        HasSetter = member.HasSetter;
        Modifiers = [];
        IsLeftOut = true;
        _typeSource = member;
    }

    /// <summary>Gets the type that declares the property, or <see langword="null"/> for one at the top level.</summary>
    public DeclaredTypeSymbol? DeclaringType { get; }

    /// <inheritdoc/>
    public override NamedTypeSymbol? ContainingType => DeclaringType;

    /// <summary>
    /// Gets the declaration in the body of the type or at the top level, or <see langword="null"/> for a
    /// parameter of the primary constructor.
    /// </summary>
    public PropertyDeclaration? Declaration { get; }

    /// <summary>Gets the modifiers of the declaration or of the parameter.</summary>
    public IReadOnlyList<Modifier> Modifiers { get; }

    /// <summary>Gets the type as the program writes it, or <see langword="null"/> if it does not.</summary>
    public TypeSyntax? TypeSyntax { get; }

    /// <summary>Gets where the program names the property that it declares.</summary>
    public TextSpan DeclaredAt { get; }

    /// <inheritdoc/>
    public override string Name { get; }

    /// <summary>
    /// Gets the name of a property that implements one of an interface explicitly (rule 4.10.6), or <see langword="null"/>
    /// for any other.
    /// </summary>
    public ExplicitName? ExplicitName { get; }

    /// <summary>Gets the name of the property in .NET.</summary>
    public string MetadataName => MetadataNameOf("");

    /// <inheritdoc/>
    /// <remarks>The first read of a type that is not written infers it (see <see cref="InferredType"/>).</remarks>
    public override TypeSymbol Type => _typeSource?.Type ?? _inferredType?.Type ?? _type ?? throw new UnreachableException($"Property '{Name}' has no type.");

    /// <inheritdoc/>
    public override bool HasPlatformType => _typeSource?.HasPlatformType ?? _isPlatformTypeInferred;

    /// <summary>
    /// Records that the inferred type is a platform type, once when it is inferred.
    /// </summary>
    public void InferPlatformType() => _isPlatformTypeInferred = true;

    /// <summary>Gets whether the type is inferred from the initializer, because the program does not write it.</summary>
    public bool IsTypeInferred => _typeSource is null && _inferredType is not null;

    /// <summary>Gets whether a read of <see cref="Type"/> infers nothing.</summary>
    public bool IsTypeKnown => _typeSource is not null ? _typeSource is not PropertySymbol { IsTypeKnown: false } : _inferredType?.IsKnown ?? true;

    /// <summary>
    /// Gives this property, which implements <paramref name="implemented"/> explicitly, the type of that one if its own would
    /// be inferred (rule 4.10.6). The initializer is then checked against it.
    /// </summary>
    public void TakeTypeOf(ValueMemberSymbol implemented)
    {
        if (IsTypeInferred)
            _typeSource = implemented;
    }

    /// <inheritdoc/>
    /// <remarks>Only a property at the top level is static.</remarks>
    public override bool IsStatic => DeclaringType is null;

    /// <inheritdoc/>
    public override string KindName => "property";

    /// <summary>Gets whether the property is a <c>var</c> and not a <c>let</c>.</summary>
    public bool IsMutable { get; }

    /// <summary>
    /// Gets whether the property has a setter. A <c>let</c> has none, and neither has a <c>var</c>
    /// with only a getter that does not use a backing field.
    /// </summary>
    public override bool HasSetter { get; }

    /// <inheritdoc/>
    /// <remarks>
    /// An override has the visibility of the property that it overrides or implements, and any other modifier is an error
    /// (rule 4.9.2). Only a <c>public</c> one implements another, unless it does so explicitly: no code can name that one.
    /// </remarks>
    public override Visibility Visibility => ExplicitName is not null ? Visibility.Private : Implemented.IsEmpty ? Overridden?.Visibility ?? _declaredVisibility : Visibility.Public;

    /// <summary>
    /// Gets where the property can be assigned if it has a setter, which may be less visible than the
    /// property (rule 4.22.6).
    /// </summary>
    /// <remarks>
    /// A setter that overrides another has the visibility of that one (rule 4.9.5), unless that is <c>private</c>, which is
    /// an error there. One of an interface is <c>public</c>.
    /// </remarks>
    public override Visibility SetterVisibility
        => ExplicitName is not null ? Visibility.Private
            : Implemented.Any(static implemented => implemented.HasSetter) ? Visibility.Public
            : Overridden is { HasSetter: true, SetterVisibility: not Visibility.Private and var ofOverridden } ? ofOverridden
            : _declaredSetterVisibility is { } ofSetter && ofSetter.IsLessThan(Visibility) ? ofSetter
            : Visibility;

    /// <summary>Gets whether the property is declared <c>override</c>.</summary>
    public bool IsOverride => DeclaringType is not null && Modifiers.Any(static modifier => modifier.Kind == ModifierKind.Override);

    /// <summary>
    /// Gets whether the property is <c>open</c>, so that a subclass can override it (rule 4.8).
    /// </summary>
    public bool IsOpen => HasModifier(ModifierKind.Open);

    /// <summary>
    /// Gets whether the property is <c>abstract</c>, so that its accessors have no bodies and the subclasses that can
    /// be created must override it (rule 4.24). One of an interface is when it has no body (rule 4.10.1).
    /// </summary>
    public override bool IsAbstract => IsLeftOut || HasModifier(ModifierKind.Abstract) || DeclaringType is InterfaceSymbol && ExplicitName is null && !HasCustomAccessor;

    /// <summary>
    /// Gets whether the compiler adds the property for one of an interface (see <see cref="ClassSymbol.LeftOutMembers"/>).
    /// </summary>
    public bool IsLeftOut { get; }

    /// <summary>
    /// Gets whether the property is <c>final</c>, which only makes a difference for an override (rule 4.8). Beside
    /// <c>open</c> or <c>abstract</c> it is an error and does not count.
    /// </summary>
    public bool IsFinal => HasModifier(ModifierKind.Final) && !IsOpen && !IsAbstract;

    /// <summary>
    /// Gets whether a subclass can override the property (rule 4.8), or a class implement it if it is one of an interface.
    /// One that overrides or implements another counts as an <c>override</c> even where that modifier is missing, which is
    /// an error.
    /// </summary>
    public bool CanBeOverridden
        => (IsOpen || IsAbstract || IsOverride || Overridden is not null || !Implemented.IsEmpty || IsPublicInInterface) && !IsFinal;

    /// <summary>
    /// Gets whether the property can be marked <c>abstract</c>, in place of <c>open</c> if it is that, instead of getting a
    /// value: its class is <c>abstract</c>, and nothing else in its declaration rules that out (rules 4.8.1, 4.9.5 and 4.10.1).
    /// </summary>
    public bool CanBeMarkedAbstract
        => DeclaringType is ClassSymbol { IsAbstract: true }
            && !IsFinal
            && !HasCustomAccessor
            && Visibility != Visibility.Private
            && SetterVisibility != Visibility.Private;

    // Only the interface itself uses a 'private' one (rule 4.10.2).
    private bool IsPublicInInterface => DeclaringType is InterfaceSymbol && Visibility != Visibility.Private;

    /// <summary>
    /// Gets the property of the closest base class that this one, a property of a class, overrides, or one further out
    /// where that has an error of its own. It is <see langword="null"/> if there is none, and until <see cref="Override"/>
    /// has set it.
    /// </summary>
    /// <remarks>It is a <see cref="PropertySymbol"/> or a <see cref="References.MetadataProperty"/>.</remarks>
    public ValueMemberSymbol? Overridden { get; private set; }

    /// <summary>
    /// Makes <paramref name="overridden"/> the property that this one overrides.
    /// </summary>
    public void Override(ValueMemberSymbol overridden) => Overridden = overridden;

    private ImmutableArray<ValueMemberSymbol> _implemented = [];

    /// <inheritdoc/>
    /// <remarks>Each is a <see cref="PropertySymbol"/> or a <see cref="References.MetadataProperty"/>.</remarks>
    public override ImmutableArray<ValueMemberSymbol> Implemented => _implemented;

    /// <summary>
    /// Makes <paramref name="implemented"/> the interface properties that this one implements or overrides.
    /// </summary>
    public void Implement(ImmutableArray<ValueMemberSymbol> implemented) => _implemented = implemented;

    /// <summary>
    /// Gets whether the property has a setter that changes the struct it belongs to: a generated one,
    /// or one that is marked <c>mutating</c> (rule 4.22.2). No setter of a class is one, and one that is not
    /// known (<see cref="IsSetterUnknown"/>) may be none.
    /// </summary>
    public bool HasMutatingSetter
        => HasSetter
            && !IsSetterUnknown
            && DeclaringType is StructSymbol
            && (Declaration?.Accessors?.Setter is not { Body: not null } setter || setter.Modifiers.Any(static modifier => modifier.Kind == ModifierKind.Mutating));

    /// <summary>
    /// Gets whether the program writes the body of an accessor, which may do more than use the backing field.
    /// </summary>
    public bool HasCustomAccessor => Declaration?.Accessors is { Getter.Body: not null } or { Setter.Body: not null };

    /// <summary>
    /// Gets whether broken text after the property may be an accessor of it. Nothing that depends on which
    /// ones it has is reported then.
    /// </summary>
    public bool HasUnknownAccessors => Declaration is { HasUnknownAccessors: true };

    /// <summary>
    /// Gets whether the setter, if there is one, may be in broken text (<see cref="HasUnknownAccessors"/>).
    /// </summary>
    public bool IsSetterUnknown => HasUnknownAccessors && Declaration?.Accessors?.Setter is null;

    /// <summary>
    /// Gets the method that reads the property. It returns the property's type, which is known
    /// before the method is asked for.
    /// </summary>
    public AccessorSymbol Getter => field ??= new AccessorSymbol(this, "get_", [], KnownType, Declaration?.Accessors?.Getter);

    /// <summary>
    /// Gets the method that assigns the property, or <see langword="null"/> if it has none. The
    /// property's type is known before the method is asked for.
    /// </summary>
    public AccessorSymbol? Setter => HasSetter ? field ??= CreateSetter() : null;

    /// <inheritdoc/>
    public override FunctionSymbol GetMethod => Getter;

    /// <inheritdoc/>
    public override FunctionSymbol? SetMethod => Setter;

    /// <summary>Gets whether the property has a backing field.</summary>
    public bool HasBackingField => _backingField is not null;

    /// <summary>
    /// Gets whether the property has a backing field only because an accessor may use it: in code that the
    /// parser abandoned, which may be the accessor itself, or where the accessor declares the name <c>field</c>,
    /// which has been reported. Nothing that depends on there being one is reported then.
    /// </summary>
    public bool MayLackBackingField { get; }

    /// <summary>Gets the field that holds the value, which the property has if <see cref="HasBackingField"/>.</summary>
    public BackingFieldSymbol BackingField => _backingField ?? throw new UnreachableException($"Property '{Name}' has no backing field.");

    // The modifiers that say what a subclass can override apply only in a class (rule 4.8.1).
    private bool HasModifier(ModifierKind kind) => DeclaringType is ClassSymbol && ExplicitName is null && Modifiers.Any(modifier => modifier.Kind == kind);

    /// <summary>
    /// Gets the name in .NET of the property, or of the accessor whose name starts with <paramref name="prefix"/>.
    /// </summary>
    public string MetadataNameOf(string prefix) => ExplicitName is { } known ? known.InMetadata(prefix + known.Member) : prefix + Name;

    private TypeSymbol KnownType
    {
        get
        {
            Debug.Assert(IsTypeKnown, $"The type of property '{Name}' is not inferred yet.");
            return Type;
        }
    }

    private AccessorSymbol CreateSetter()
    {
        var syntax = Declaration?.Accessors?.Setter;
        var parameter = new ParameterSymbol(syntax?.Parameter?.Name.Value as string ?? AccessorSymbol.ValueParameterName, KnownType)
        {
            Nullability = HasPlatformType && syntax?.Parameter?.Type is null ? ValueNullability.Unannotated : ValueNullability.NotNull,
        };
        return new AccessorSymbol(this, "set_", [parameter], TypeSymbol.Unit, syntax);
    }
}

/// <summary>
/// Which parts a <see cref="PropertySymbol"/> has (rule 4.22.3).
/// </summary>
/// <param name="IsMutable">Whether it is a <c>var</c> and not a <c>let</c>.</param>
/// <param name="HasSetter">Whether it has a setter, generated or not.</param>
/// <param name="HasBackingField">Whether it has a backing field.</param>
/// <param name="MayLackBackingField">Whether it has one only because an accessor may use it.</param>
internal readonly record struct PropertyShape(bool IsMutable, bool HasSetter, bool HasBackingField, bool MayLackBackingField = false);

/// <summary>
/// The private field that holds the value of a <see cref="PropertySymbol"/>. The accessors that the
/// program writes use it as <c>field</c>. Code in the body of a struct uses the properties without
/// custom accessors through it, so that a struct in one is used in place.
/// </summary>
/// <param name="property">The property.</param>
internal sealed class BackingFieldSymbol(PropertySymbol property) : ValueMemberSymbol, IFieldSymbol
{
    /// <summary>Gets the property whose value the field holds.</summary>
    public PropertySymbol Property { get; } = property;

    /// <summary>Gets the name of the field in .NET.</summary>
    public override string Name => $"<{Property.MetadataName}>k__BackingField";

    /// <inheritdoc cref="ValueMemberSymbol.Type"/>
    public override TypeSymbol Type => Property.Type;

    /// <inheritdoc/>
    public override bool HasPlatformType => Property.HasPlatformType;

    /// <inheritdoc cref="ValueMemberSymbol.IsStatic"/>
    public override bool IsStatic => Property.IsStatic;

    /// <inheritdoc/>
    public override string KindName => "backing field";

    /// <inheritdoc/>
    public bool IsConstant => false;

    /// <summary>Gets whether only a constructor, the static one at the top level, assigns the field: the property is a <c>let</c>.</summary>
    public bool IsReadOnly => !Property.IsMutable;

    /// <inheritdoc/>
    public bool IsVolatile => false;
}

/// <summary>
/// The getter or setter of a <see cref="PropertySymbol"/>, which the compiler generates unless the
/// program writes its body or the property is <c>abstract</c>. It is an instance method, or a static one for a
/// property at the top level.
/// </summary>
/// <param name="property">The property.</param>
/// <param name="prefix">What the name of the method starts with, before that of the property.</param>
/// <param name="parameters">The parameters: none, or the value that a setter is given.</param>
/// <param name="returnType">The type of the value that a getter returns, or <c>Unit</c>.</param>
/// <param name="syntax">How the program writes the accessor, or <see langword="null"/> if it does not.</param>
internal sealed class AccessorSymbol(
    PropertySymbol property, string prefix, IReadOnlyList<ParameterSymbol> parameters, TypeSymbol returnType, PropertyAccessor? syntax)
    : FunctionSymbol(prefix + property.Name, parameters, returnType)
{
    /// <summary>The name in .NET of the parameter of every setter.</summary>
    public const string ValueParameterName = "value";

    /// <summary>Gets the property that the method reads or assigns.</summary>
    public PropertySymbol Property { get; } = property;

    /// <inheritdoc/>
    public override bool HasPlatformType => Property.HasPlatformType;

    /// <inheritdoc/>
    public override string MetadataName { get; } = property.MetadataNameOf(prefix);

    /// <summary>
    /// Gets the accessor as the program writes it, with a body, or <see langword="null"/> for a
    /// generated or <c>abstract</c> one (rule 4.22.5).
    /// </summary>
    public PropertyAccessor? Syntax { get; } = syntax is { Body: not null } && !property.IsAbstract ? syntax : null;

    /// <summary>Gets whether the compiler generates the body.</summary>
    public bool IsGenerated => Syntax is null && !Property.IsAbstract;

    /// <summary>
    /// Gets the accessor that this one overrides, or <see langword="null"/> if there is none, as for a setter that
    /// an override adds (rule 4.9.5).
    /// </summary>
    public override FunctionSymbol? Overridden => this == Property.Setter ? Property.Overridden?.SetMethod : Property.Overridden?.GetMethod;

    /// <summary>
    /// Gets whether the accessor implements one of an interface property. The setter that a <c>var</c> adds to a <c>let</c>
    /// of the interface does not.
    /// </summary>
    public bool ImplementsAnother => Property.Implemented.Any(implemented => this == Property.Getter ? implemented.GetMethod is not null : implemented.HasSetter);

    /// <inheritdoc/>
    public override bool IsAbstract => Property.IsAbstract;

    /// <inheritdoc/>
    public override ImmutableArray<FunctionSymbol> CalledThrough => Property is { DeclaringType: InterfaceSymbol, ExplicitName: null } ? FindImplementedSlots() : [];

    /// <inheritdoc/>
    public override ImmutableArray<FunctionSymbol> ExplicitlyImplemented
        => Property.ExplicitName is null ? [] : FindImplementedSlots();

    // Those of them that override nothing themselves. Finding the slots of each would take twice as long for every interface.
    private ImmutableArray<FunctionSymbol> FindImplementedSlots() =>
    [
        .. Property.Implemented
            .Select(implemented => this == Property.Getter ? implemented.GetMethod : implemented.SetMethod)
            .OfType<FunctionSymbol>()
            .Where(static accessor => accessor is AccessorSymbol declared ? !declared.ImplementsAnother : accessor.CalledThrough.IsEmpty),
    ];

    /// <inheritdoc/>
    /// <remarks>
    /// No subclass overrides a setter that an override adds when the property is <c>final</c> or the setter
    /// <c>private</c>, so it is not virtual then.
    /// </remarks>
    public override bool IsVirtual
        => Property.ExplicitName is not null || (Property.IsOpen || Property.IsAbstract || Property.IsOverride || Property.DeclaringType is InterfaceSymbol)
            && (Overridden is not null || ImplementsAnother || !Property.IsFinal && Visibility != Visibility.Private);

    /// <inheritdoc/>
    public override DeclaredTypeSymbol? EnclosingType => Property.DeclaringType;

    /// <inheritdoc/>
    public override Visibility Visibility => this == Property.Setter ? Property.SetterVisibility : Property.Visibility;

    /// <inheritdoc/>
    public override bool IsMutating => Property.HasMutatingSetter && this == Property.Setter;
}

using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.References;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A property that the program declares. Code uses it through its accessors, except that code in a struct uses the
/// backing field of one without custom accessors.
/// </summary>
internal sealed class PropertySymbol : ValueMemberSymbol
{
    private readonly BackingFieldSymbol? _backingField;
    private readonly Visibility? _declaredSetterVisibility;

    /// <summary>Creates the property that a parameter of the primary constructor declares.</summary>
    public PropertySymbol(DeclaredTypeSymbol declaringType, PrimaryConstructorParameter parameter, TypeSymbol type)
        : this(declaringType, parameter.Name, parameter.Modifiers, new PropertyShape(IsMutable: parameter.IsVar, HasSetter: parameter.IsVar, HasBackingField: true))
    {
        WrittenType = type;
        TypeSyntax = parameter.Type;
    }

    /// <summary>Creates a property that the body of a type or the top level declares.</summary>
    public PropertySymbol(DeclaredTypeSymbol? declaringType, PropertyDeclaration declaration, PropertyShape shape, TypeSymbol type, ExplicitName? explicitName = null)
        : this(declaringType, declaration, shape, explicitName)
        => WrittenType = type;

    /// <summary>
    /// Creates a property that the body of a type or the top level declares, whose type is inferred on the first read
    /// of <see cref="Type"/>.
    /// </summary>
    public PropertySymbol(
        DeclaredTypeSymbol? declaringType,
        PropertyDeclaration declaration,
        PropertyShape shape,
        Action<PropertySymbol, InferredType> inferType,
        ExplicitName? explicitName = null)
        : this(declaringType, declaration, shape, explicitName)
        => InferredType = new InferredType(type => inferType(this, type));

    private PropertySymbol(DeclaredTypeSymbol? declaringType, PropertyDeclaration declaration, PropertyShape shape, ExplicitName? explicitName)
        : this(declaringType, declaration.Name, declaration.Modifiers, shape, explicitName)
    {
        Declaration = declaration;
        TypeSyntax = declaration.Type;

        // The setter of an interface property is as visible as the property. Another modifier is an error.
        if (declaringType is not InterfaceSymbol)
            _declaredSetterVisibility = Visibility.FindModifier(declaration.Accessors?.Setter?.Modifiers ?? [], declaringType)?.Kind.Visibility;
    }

    private PropertySymbol(DeclaredTypeSymbol? declaringType, Token name, IReadOnlyList<Modifier> modifiers, PropertyShape shape, ExplicitName? explicitName = null)
    {
        DeclaringType = declaringType;
        ExplicitName = explicitName;
        Name = explicitName?.Name ?? name.Value as string ?? "";
        NameSpan = name.Span;
        IsMutable = shape.IsMutable;
        HasSetter = shape.HasSetter;
        Modifiers = modifiers;
        DeclaredVisibility = Visibility.Of(modifiers, declaringType);
        MayLackBackingField = shape.MayLackBackingField;
        _backingField = shape.HasBackingField ? new BackingFieldSymbol(this) : null;
    }

    /// <summary>
    /// Creates the abstract property that <paramref name="declaringType"/> has for <paramref name="member"/>, one of an interface that it leaves
    /// to its subclasses.
    /// </summary>
    public PropertySymbol(ClassSymbol declaringType, ValueMemberSymbol member)
    {
        DeclaringType = declaringType;
        Name = member.Name;
        NameSpan = declaringType.Declaration.Name.Span;
        IsMutable = member.HasSetter;
        HasSetter = member.HasSetter;
        Modifiers = [];
        _isLeftOut = true;
        TypeSource = member;
    }

    /// <summary>Gets the type that declares the property, or <see langword="null"/> at the top level.</summary>
    public DeclaredTypeSymbol? DeclaringType { get; }

    public override NamedTypeSymbol? ContainingType => DeclaringType;

    /// <summary>
    /// Gets the declaration, or <see langword="null"/> for a parameter of the primary constructor or a generated
    /// property.
    /// </summary>
    public PropertyDeclaration? Declaration { get; }

    /// <summary>Gets the <see cref="Declaration"/> of a property that is known to have one.</summary>
    public PropertyDeclaration GetDeclaration() => Declaration ?? throw new UnreachableException($"Property '{Name}' is a constructor parameter.");

    public override IReadOnlyList<Modifier> Modifiers { get; }

    /// <summary>Gets the type as the program writes it, if it does.</summary>
    public TypeSyntax? TypeSyntax { get; }

    public TextSpan NameSpan { get; }

    // Whether the class leaves the property out, so that the program doesn't declare it.
    private readonly bool _isLeftOut;

    public override TextSpan? DeclaredAt => _isLeftOut ? null : NameSpan;

    public override string Name { get; }

    public override ExplicitName? ExplicitName { get; }

    /// <summary>Gets the name of the property in .NET.</summary>
    public string MetadataName => MetadataNameOf("");

    protected override TypeSymbol? WrittenType { get; }

    public override bool IsStatic => DeclaringType is null;

    public override string KindName => "property";

    /// <summary>
    /// Gets the note on a <c>let</c> that may be null only because the .NET member that it has its type from says
    /// nothing about that. It is known once the type is inferred.
    /// </summary>
    public DiagnosticNote? NoteOnNull { get; set; }

    /// <summary>
    /// Gets whether an error hides how the property gets its first value, so that a missing one is not reported. It is
    /// known once the property is declared.
    /// </summary>
    public bool HasUnknownInitialization { get; set; }

    /// <summary>Gets whether the property is a <c>var</c> and not a <c>let</c>.</summary>
    public bool IsMutable { get; }

    /// <summary>
    /// Gets whether the property has a setter. A <c>var</c> with only a getter that does not use a backing field has
    /// none.
    /// </summary>
    public override bool HasSetter { get; }

    protected override Visibility DeclaredVisibility { get; } = Visibility.Public;

    /// <summary>
    /// Gets where the property can be assigned if it has a setter. One that overrides another has the visibility of
    /// that one, unless that is <c>private</c>, which is an error.
    /// </summary>
    public override Visibility SetterVisibility
        => ExplicitName is not null ? Visibility.Private
            : Implemented.Any(static implemented => implemented.HasSetter) ? Visibility.Public
            : Overridden is { HasSetter: true, SetterVisibility: not Visibility.Private and var ofOverridden } ? ofOverridden
            : _declaredSetterVisibility is { } ofSetter && ofSetter.IsLessThan(Visibility) ? ofSetter
            : Visibility;

    public override string? ReasonNotToAssign => ReasonWithoutSetter;

    public override bool IsMarkedOverride => _isLeftOut || base.IsMarkedOverride;

    public override bool IsAbstract => _isLeftOut || base.IsAbstract;

    protected override bool LacksBody => !HasCustomAccessor;

    private ValueMemberSymbol? _overridden;

    /// <summary>
    /// Gets the property that this one overrides: that of the closest base class, or one further out if that has an
    /// error.
    /// </summary>
    public override ValueMemberSymbol? Overridden => _overridden;

    public void Override(ValueMemberSymbol overridden) => _overridden = overridden;

    private IReadOnlyList<ValueMemberSymbol> _implemented = [];

    public override IReadOnlyList<ValueMemberSymbol> Implemented => _implemented;

    public void Implement(ImmutableArray<ValueMemberSymbol> implemented) => _implemented = implemented;

    /// <summary>
    /// Gets whether the property has a setter that changes its struct: a generated one, or one marked <c>mutating</c>.
    /// </summary>
    public bool HasMutatingSetter
        => HasSetter
            && DeclaringType is StructSymbol
            && (Declaration?.Accessors?.Setter is not { Body: not null } setter || setter.Modifiers.Any(static modifier => modifier.Kind == ModifierKind.Mutating));

    /// <summary>Gets whether the program writes the body of an accessor.</summary>
    public bool HasCustomAccessor => Declaration?.Accessors is { Getter.Body: not null } or { Setter.Body: not null };

    /// <summary>
    /// Gets the method that reads the property. The type of the property must be inferred before.
    /// </summary>
    public AccessorSymbol Getter => field ??= new AccessorSymbol(this, "get_", [], KnownType, Declaration?.Accessors?.Getter);

    /// <summary>
    /// Gets the method that assigns the property, if it has one. The type of the property must be inferred before.
    /// </summary>
    public AccessorSymbol? Setter => HasSetter ? field ??= CreateSetter() : null;

    public override FunctionSymbol GetMethod => Getter;

    public override FunctionSymbol? SetMethod => Setter;

    public bool HasBackingField => _backingField is not null;

    /// <summary>
    /// Gets whether an error hides if an accessor uses the backing field, which the property then has. No other error
    /// depends on that field then.
    /// </summary>
    public bool MayLackBackingField { get; }

    /// <summary>Gets the field that holds the value, which the property has if <see cref="HasBackingField"/>.</summary>
    public BackingFieldSymbol BackingField => _backingField ?? throw new UnreachableException($"Property '{Name}' has no backing field.");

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
        var parameter = new ParameterSymbol(syntax?.Parameter?.Name.Value as string ?? AccessorSymbol.ValueParameterName, KnownType);
        return new AccessorSymbol(this, "set_", [parameter], TypeSymbol.Unit, syntax);
    }
}

/// <summary>Which parts a <see cref="PropertySymbol"/> has.</summary>
internal readonly record struct PropertyShape(bool IsMutable, bool HasSetter, bool HasBackingField, bool MayLackBackingField = false);

/// <summary>
/// The private field that holds the value of a <see cref="PropertySymbol"/>. Code in a struct uses the properties
/// without custom accessors through it, so that a struct in one is used in place.
/// </summary>
internal sealed class BackingFieldSymbol : ValueMemberSymbol, IFieldSymbol
{
    public BackingFieldSymbol(PropertySymbol property)
    {
        Property = property;
        TypeSource = property;
    }

    public PropertySymbol Property { get; }

    public override string Name => $"<{Property.MetadataName}>k__BackingField";

    public override bool IsStatic => Property.IsStatic;

    public override string KindName => "backing field";

    public bool IsConstant => false;

    public bool IsReadOnly => !Property.IsMutable;

    public bool IsVolatile => false;
}

/// <summary>
/// The getter or setter of a <see cref="PropertySymbol"/>, which the compiler generates unless the program writes its
/// body or the property is <c>abstract</c>.
/// </summary>
/// <param name="prefix">What the name of the method starts with, before that of the property.</param>
internal sealed class AccessorSymbol(
    PropertySymbol property, string prefix, IReadOnlyList<ParameterSymbol> parameters, TypeSymbol returnType, PropertyAccessor? syntax)
    : FunctionSymbol(prefix + property.Name, parameters, returnType)
{
    /// <summary>The name in .NET of the parameter of every setter.</summary>
    public const string ValueParameterName = "value";

    public override PropertySymbol Property { get; } = property;

    public override bool IsSpecialName => true;

    public override string MetadataName { get; } = property.MetadataNameOf(prefix);

    /// <summary>Gets the accessor as the program writes it, if it writes one with a body.</summary>
    public PropertyAccessor? Syntax { get; } = syntax is { Body: not null } && !property.IsAbstract ? syntax : null;

    public bool IsGenerated => Syntax is null && !Property.IsAbstract;

    /// <summary>
    /// Gets the accessor that this one overrides. There is none for a setter that an override adds.
    /// </summary>
    public override FunctionSymbol? Overridden => this == Property.Setter ? Property.Overridden?.SetMethod : Property.Overridden?.GetMethod;

    /// <summary>
    /// Gets whether the accessor implements one of an interface property. The setter that a <c>var</c> adds to a
    /// <c>let</c> of the interface does not.
    /// </summary>
    public bool ImplementsAnother => Property.Implemented.Any(implemented => this == Property.Getter ? implemented.GetMethod is not null : implemented.HasSetter);

    public override bool IsAbstract => Property.IsAbstract;

    public override ImmutableArray<FunctionSymbol> CalledThrough => Property is { DeclaringType: InterfaceSymbol, ExplicitName: null } ? FindImplementedSlots() : [];

    public override ImmutableArray<FunctionSymbol> ExplicitlyImplemented
        => Property.ExplicitName is null ? [] : FindImplementedSlots();

    // Those that override nothing themselves. Finding the slots of each would take twice as long for every interface.
    private ImmutableArray<FunctionSymbol> FindImplementedSlots() =>
    [
        .. Property.Implemented
            .Select(implemented => this == Property.Getter ? implemented.GetMethod : implemented.SetMethod)
            .OfType<FunctionSymbol>()
            .Where(static accessor => accessor is AccessorSymbol declared ? !declared.ImplementsAnother : accessor.CalledThrough.IsEmpty),
    ];

    // No subclass can override a setter that an override adds if the property is 'final' or the setter 'private'.
    public override bool IsVirtual
        => Property.ExplicitName is not null || (Property.IsOpen || Property.IsAbstract || Property.IsMarkedOverride || Property.DeclaringType is InterfaceSymbol)
            && (Overridden is not null || ImplementsAnother || !Property.IsFinal && Visibility != Visibility.Private);

    public override bool IsFinal => Property.IsFinal;

    public override bool CanBeOverridden => Property.CanBeOverridden;

    public override DeclaredTypeSymbol? EnclosingType => Property.DeclaringType;

    public override Visibility Visibility => this == Property.Setter ? Property.SetterVisibility : Property.Visibility;

    public override bool IsMutating => Property.HasMutatingSetter && this == Property.Setter;
}

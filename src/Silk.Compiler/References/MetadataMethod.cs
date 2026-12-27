using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// A public or <c>protected</c> method or constructor of a type declared in a referenced assembly.
/// There is one instance per method, so methods are told apart by identity, apart from those that
/// <see cref="WithParametersOf"/> makes, which have the <see cref="Handle"/> of the method.
/// An override in an interface of a Silk assembly has the <see cref="Body"/> that .NET knows (see
/// <see cref="InterfaceOverrides"/>).
/// </summary>
/// <remarks>
/// A method that a program cannot use has an <see cref="MetadataFunction.Obstacle"/>. The types
/// of its signature are then those of <see cref="SignatureType.Type"/>.
/// </remarks>
internal sealed class MetadataMethod : MetadataFunction
{
    /// <summary>
    /// The name of a constructor in metadata.
    /// </summary>
    public const string ConstructorName = ".ctor";

    private ValueNullability? _returnNullability;
    private bool _isDeclarationObstacleKnown;
    private bool? _isLeftOut;

    // What IdentifyParameters returns when the declaring type has no type arguments.
    private ImmutableArray<string> _parameterIdentities;

    private MetadataMethod(
        MetadataTypeSymbol declaringType,
        MethodDefinitionHandle handle,
        string name,
        int arity,
        MethodAttributes attributes,
        bool isOverride,
        bool isReadOnly,
        ImmutableArray<ParameterSymbol> parameters,
        ImmutableArray<TypeSymbol> parameterTypes,
        TypeSymbol returnType,
        bool isInitOnly,
        MemberObstacle? ownObstacle)
        : base(name, parameters, returnType, declaringType, MemberObstacle.Worst(ownObstacle, declaringType.Arity > 0 ? MemberObstacle.GenericTypes : null))
    {
        OwnObstacle = ownObstacle;
        Handle = handle;
        Arity = arity;
        IsStatic = attributes.HasFlag(MethodAttributes.Static);
        IsProtected = (attributes & MethodAttributes.MemberAccessMask) != MethodAttributes.Public;
        IsVirtual = attributes.HasFlag(MethodAttributes.Virtual);
        IsAbstract = attributes.HasFlag(MethodAttributes.Abstract);
        IsFinal = attributes.HasFlag(MethodAttributes.Final);
        IsOverride = isOverride;
        IsSpecialName = attributes.HasFlag(MethodAttributes.SpecialName);
        IsReadOnly = isReadOnly;
        IsInitOnly = isInitOnly;
        ParameterTypes = parameterTypes;
    }

    private MetadataMethod(MetadataMethod method, MetadataMethod declaration)
        : base(method.Name, method.ParametersNamedBy(declaration), method.ReturnType, method.DeclaringType, method.Obstacle)
    {
        OwnObstacle = method.OwnObstacle;
        Handle = method.Handle;
        Arity = method.Arity;
        IsStatic = method.IsStatic;
        IsProtected = method.IsProtected;
        IsVirtual = method.IsVirtual;
        IsAbstract = method.IsAbstract;
        IsFinal = method.IsFinal;
        IsOverride = method.IsOverride;
        IsSpecialName = method.IsSpecialName;
        IsReadOnly = method.IsReadOnly;
        IsInitOnly = method.IsInitOnly;
        ParameterTypes = method.ParameterTypes;
        NamedBy = declaration;
        Body = method.Body;
        ExplicitName = method.ExplicitName;
        Implemented = method.Implemented;
        _slots = method._slots;
    }

    private MetadataMethod(
        MetadataMethod body, string name, ImmutableArray<FunctionSymbol> implemented, ImmutableArray<FunctionSymbol> slots, ExplicitName? explicitName, bool isAccessor)
        : base(isAccessor ? name : explicitName?.Name ?? name, ParametersWithDefaults(body, implemented), body.ReturnType, body.DeclaringType, body.Obstacle)
    {
        OwnObstacle = body.OwnObstacle;
        Handle = body.Handle;
        Arity = body.Arity;
        IsVirtual = true;
        // In an interface, the method of one without a body only has its signature.
        IsAbstract = body is { IsProtected: true, DeclaringType.IsInterface: true };
        IsReadOnly = body.IsReadOnly;
        IsSpecialName = isAccessor;
        ParameterTypes = body.ParameterTypes;
        Body = body;
        ExplicitName = explicitName;
        Implemented = implemented;
        _slots = slots;
    }

    // The interface members that .NET knows this override of an interface by.
    private readonly ImmutableArray<FunctionSymbol> _slots = [];

    /// <summary>
    /// Gets the method that has the body of this one, and its signature, if this overrides or explicitly implements a member of
    /// another interface in an interface of a Silk assembly, or does the latter in a class or struct of one, and otherwise
    /// <see langword="null"/>. Calls on <c>super</c> run it, except in a type that no class extends.
    /// </summary>
    public MetadataMethod? Body { get; }

    /// <inheritdoc/>
    public override string MetadataName => Body?.Name ?? Name;

    /// <summary>
    /// Gets the name of a member that a type of a Silk assembly declares to implement one of an interface explicitly
    /// (rule 4.10.6), or <see langword="null"/> for any other. An accessor has that of its property.
    /// </summary>
    public ExplicitName? ExplicitName { get; }

    /// <inheritdoc/>
    public override ImmutableArray<FunctionSymbol> Implemented { get; } = [];

    /// <inheritdoc/>
    public override ImmutableArray<FunctionSymbol> CalledThrough => ExplicitName is null ? _slots : [];

    /// <inheritdoc/>
    public override ImmutableArray<FunctionSymbol> ExplicitlyImplemented => ExplicitName is null ? [] : _slots;

    /// <inheritdoc/>
    public override IEnumerable<FunctionSymbol> DefaultsDeclarations
        => Implemented.IsEmpty ? base.DefaultsDeclarations : Implemented.SelectMany(static method => method.DefaultsDeclarations).Distinct();

    /// <summary>Gets the method's definition in the assembly of <see cref="MetadataFunction.DeclaringType"/>.</summary>
    public MethodDefinitionHandle Handle { get; }

    /// <summary>
    /// Gets the <see cref="MetadataFunction.Obstacle"/> that the method has whether or not
    /// <see cref="MetadataFunction.DeclaringType"/> is generic. Without one, only code that names that type is a problem.
    /// </summary>
    public MemberObstacle? OwnObstacle { get; }

    /// <summary>Gets whether only subclasses can call the method, because it is not public.</summary>
    public bool IsProtected { get; }

    /// <inheritdoc/>
    /// <remarks>A <c>protected internal</c> one is <c>protected</c> to another assembly (rule 4.9.2).</remarks>
    public override Visibility Visibility => IsProtected ? Visibility.Protected : Visibility.Public;

    /// <summary>Gets whether the method is called without an instance.</summary>
    public bool IsStatic { get; }

    /// <inheritdoc/>
    public override int Arity { get; }

    /// <summary>Gets the names of the type parameters of the method itself, <see cref="Arity"/> of them.</summary>
    public ImmutableArray<string> TypeParameterNames => DeclaringType.Assembly.Read(reader => ImmutableArray.CreateRange(
        reader.GetMethodDefinition(Handle).GetGenericParameters()
            .Select(handle => reader.GetString(reader.GetGenericParameter(handle).Name))));

    /// <summary>Gets whether a derived type can override the method, or could if it were not final.</summary>
    public override bool IsVirtual { get; }

    /// <summary>Gets whether the method has no body, so that only a call of an override can run.</summary>
    public override bool IsAbstract { get; }

    /// <summary>
    /// Gets whether this is a method or accessor that the compiler adds to an abstract class of a Silk assembly, for a member
    /// of an interface that the class leaves to its subclasses (runtime semantics 10.13).
    /// </summary>
    public bool IsLeftOut => _isLeftOut ??= IsAbstract
        && DeclaringType is { Kind: MetadataTypeKind.AbstractClass, Assembly.IsSilk: true }
        && DeclaringType.Assembly.Read(reader => MetadataAttributes.HasCompilerGenerated(reader, reader.GetMethodDefinition(Handle).GetCustomAttributes()));

    /// <summary>
    /// Gets whether no derived type can override the method though it <see cref="IsVirtual"/>: an override that is
    /// <c>sealed</c> in C#, or a method that is not virtual in C# but implements an interface member.
    /// </summary>
    public bool IsFinal { get; }

    /// <inheritdoc/>
    public override bool IsOverride { get; }

    /// <summary>
    /// Gets whether the method, or the struct it belongs to, is marked as one that does not
    /// change the struct.
    /// </summary>
    public bool IsReadOnly { get; }

    /// <summary>
    /// Gets whether the method changes the struct it is called on. Only an assembly of Silk says so,
    /// by not marking it (runtime semantics 11.4).
    /// </summary>
    public override bool IsMutating
        => DeclaringType is { Kind: MetadataTypeKind.Struct, Assembly.IsSilk: true } && !IsReadOnly && !IsStatic && !IsConstructor;

    /// <summary>
    /// Gets whether this is a constructor. Its <see cref="FunctionSymbol.ReturnType"/> is the
    /// type it creates.
    /// </summary>
    public bool IsConstructor => Name == ConstructorName;

    /// <summary>Gets the name of the member in Silk, which is <c>init</c> for a constructor (rule 5.5.8).</summary>
    public override string MemberName => IsConstructor ? "init" : Name;

    /// <summary>
    /// Gets what the method says about null for the value it returns. What <c>ToString()</c> and
    /// <c>GetType()</c> say does not count: on every type, they have the signatures of those of
    /// <c>Any</c> (section 3.1).
    /// </summary>
    public ValueNullability ReturnNullability => _returnNullability ??=
        ReturnType is { HasValue: true, IsValueType: false } && !IsConstructor && !HasSignatureOfAMemberOfAny
            ? DeclaringType.Assembly.Read(reader => NullableAnnotations.OfReturnValue(reader, Handle))
            : ValueNullability.NotNull;

    /// <summary>Gets whether the method returns a reference and says that it may be null.</summary>
    public bool MayReturnNull => ReturnNullability == ValueNullability.Nullable;

    /// <summary>
    /// Gets whether what the method returns is never null, as far as it says. A C# method can also say nothing about null, but
    /// an assembly of Silk has no annotations yet.
    /// </summary>
    public bool IsNeverNull => ReturnNullability == ValueNullability.NotNull || ReturnNullability == ValueNullability.Unannotated && DeclaringType.Assembly.IsSilk;

    /// <summary>
    /// Gets whether the method says that it may return null where it runs for <paramref name="member"/>, one of an interface with
    /// the same signature. For a type parameter, that depends on the type that <paramref name="member"/> has instead.
    /// </summary>
    public bool MayReturnNullFor(MetadataMethod member)
        => MayReturnNull
            || ReturnType == TypeSymbol.Error
                && member.ReturnType is { HasValue: true, IsValueType: false }
                && DeclaringType.Assembly.Read(reader => NullableAnnotations.OfReturnValue(reader, Handle)) == ValueNullability.Nullable;

    /// <summary>
    /// Gets whether the method says that it may store null in the variable passed for
    /// <paramref name="parameter"/>, a <c>ref</c> or <c>out</c> one (rules 10.1.1 and 10.1.3).
    /// </summary>
    public bool MayAssignNull(ParameterSymbol parameter)
        => !parameter.Type.IsValueType
            && DeclaringType.Assembly.Read(reader => NullableAnnotations.MayAssignNull(reader, Handle, parameter.Ordinal));

    /// <summary>
    /// Gets why no method of Silk can override or implement this one, or <see langword="null"/> if one can (see
    /// <see cref="UndeclarableMember"/>).
    /// </summary>
    public string? DeclarationObstacle
    {
        get
        {
            if (!_isDeclarationObstacleKnown)
                (field, _isDeclarationObstacleKnown) = (UndeclarableMember.FindObstacle(this), true);
            return field;
        }
    }

    /// <summary>
    /// Gets whether the signature says that null may be passed for <paramref name="parameter"/>.
    /// </summary>
    public bool AcceptsNull(ParameterSymbol parameter) => NullabilityOf(parameter) == ValueNullability.Nullable;

    /// <summary>
    /// Gets whether an override may take null for <paramref name="parameter"/>: the signature says that null may be passed, or
    /// says nothing about it (rule 4.9.1). An assembly of Silk has no annotations yet, although its types say it.
    /// </summary>
    public bool MayAcceptNull(ParameterSymbol parameter)
        => NullabilityOf(parameter) switch
        {
            ValueNullability.Nullable => true,
            ValueNullability.Unannotated => !DeclaringType.Assembly.IsSilk,
            _ => false,
        };

    private ValueNullability NullabilityOf(ParameterSymbol parameter)
        => parameter.Type.IsValueType
            ? ValueNullability.NotNull
            : DeclaringType.Assembly.Read(reader => NullableAnnotations.OfParameter(reader, Handle, parameter.Ordinal));

    /// <summary>Gets what a program that uses the method is told.</summary>
    public ImmutableArray<UsageNotice> UsageNotices
    {
        get
        {
            if (field.IsDefault)
                field = DeclaringType.Assembly.Read(reader => MetadataAttributes.ReadUsageNotices(reader, reader.GetMethodDefinition(Handle).GetCustomAttributes()));
            return field;
        }
    }

    /// <summary>
    /// Gets whether the method implements a constructor, an operator, or an accessor of a
    /// property or event, and so is not called by its name.
    /// </summary>
    public bool IsSpecialName { get; }

    /// <summary>
    /// Gets whether this is a setter that runs only while the object is created, an <c>init</c> one in C#.
    /// </summary>
    public bool IsInitOnly { get; }

    /// <summary>
    /// Gets the types of the parameters in the signature, in order. For a <c>params</c>
    /// parameter this is an array, while the <see cref="ParameterSymbol"/> has its element type.
    /// </summary>
    public ImmutableArray<TypeSymbol> ParameterTypes { get; }

    /// <summary>
    /// Gets whether Silk has no type for one of the parameters, so that the signature cannot be shown: the parameter has
    /// a type parameter or a type that no value can have (see <see cref="SignatureType"/>).
    /// </summary>
    public bool HasParameterWithoutSilkType
        => Parameters.Any(static parameter => parameter.Type == TypeSymbol.Error || parameter.Type == SignatureType.Unrepresentable);

    /// <inheritdoc/>
    public override string NameWith(string typeName) => IsConstructor ? typeName : base.NameWith(typeName);

    /// <summary>
    /// Gets whether this is a <c>ToString()</c> or <c>GetType()</c> as <c>Any</c> has it, the
    /// members of <c>Any</c> that return references.
    /// </summary>
    private bool HasSignatureOfAMemberOfAny => !IsStatic && Parameters is [] && (Name, ReturnType) switch
    {
        ("ToString", var type) => type == TypeSymbol.String,
        ("GetType", MetadataTypeSymbol type) => type is { Namespace: "System", MetadataName: "Type", DeclaringType: null },
        _ => false,
    };

    /// <summary>
    /// Reads the method <paramref name="handle"/> of <paramref name="declaringType"/>.
    /// </summary>
    /// <param name="reader">The metadata of the assembly of <paramref name="declaringType"/>.</param>
    /// <param name="handle">The method's definition.</param>
    /// <param name="declaringType">The type that declares the method.</param>
    /// <param name="provider">Turns the types of the signature into Silk types.</param>
    public static MetadataMethod Read(MetadataReader reader, MethodDefinitionHandle handle, MetadataTypeSymbol declaringType, SignatureTypeProvider provider)
    {
        var definition = reader.GetMethodDefinition(handle);
        var signature = definition.DecodeSignature(provider, genericContext: null);
        var types = signature.ParameterTypes;

        var obstacle = MemberObstacle.Worst(declaringType.UnknownFeatureObstacle, FindObstacle(reader, definition, signature.Header));
        obstacle = MemberObstacle.Worst(obstacle, signature.ReturnType.Obstacle);
        if (signature.ReturnType.IsByReference)
            obstacle = MemberObstacle.Worst(obstacle, MemberObstacle.RefReturns);

        var name = reader.GetString(definition.Name);
        var isConstructor = name == ConstructorName;
        var isAccessor = !isConstructor && definition.Attributes.HasFlag(MethodAttributes.SpecialName);
        if (isConstructor && MetadataAttributes.LeavesRequiredMembers(reader, definition.GetCustomAttributes()))
            obstacle = MemberObstacle.Worst(obstacle, MemberObstacle.RequiredMembers);

        // A parameter without a name or attributes may have no row of its own.
        var rows = new Parameter?[types.Length];
        CustomAttributeHandleCollection? returnAttributes = null;
        foreach (var parameterHandle in definition.GetParameters())
        {
            // Row 0 is for the return value.
            var row = reader.GetParameter(parameterHandle);
            if (row.SequenceNumber == 0)
                returnAttributes = row.GetCustomAttributes();
            else if (row.SequenceNumber <= rows.Length)
                rows[row.SequenceNumber - 1] = row;
        }

        var parameters = ImmutableArray.CreateBuilder<ParameterSymbol>(types.Length);
        for (var i = 0; i < types.Length; i++)
        {
            var type = types[i];
            if (type.Type == TypeSymbol.Unit)
                throw new BadImageFormatException("Only a return type is 'void'.");

            obstacle = MemberObstacle.Worst(obstacle, type.Obstacle);
            if (rows[i] is not { } row)
            {
                parameters.Add(new ParameterSymbol(
                    "", TypeOf(type.Type, attributes: null), i, referenceKind: type.IsByReference ? ReferenceKind.Ref : ReferenceKind.None));
                continue;
            }

            var attributes = row.GetCustomAttributes();
            if (MetadataAttributes.RequiresUnknownFeature(reader, attributes))
                obstacle = MemberObstacle.Worst(obstacle, MemberObstacle.UnknownFeature);

            // C# writes `[In, Out]` on a `ref` parameter that is marshalled both ways.
            var referenceKind = !type.IsByReference ? ReferenceKind.None
                : MetadataAttributes.HasReadOnlyReference(reader, attributes) ? ReferenceKind.In
                : (row.Attributes & (ParameterAttributes.In | ParameterAttributes.Out)) == ParameterAttributes.Out ? ReferenceKind.Out
                : ReferenceKind.Ref;

            // Only an array or a ReadOnlySpan makes a vararg parameter, and an indexer has none (rule 10.4.1).
            var varargType = i == types.Length - 1 && !isAccessor && MetadataAttributes.HasParams(reader, attributes) ? type.ElementType : null;
            if (varargType is not null)
                obstacle = MemberObstacle.Worst(obstacle, MemberObstacle.SeparateParamsArguments);

            // As in C#, a variable cannot be left out, even where the parameter is marked as optional.
            var takesVariable = referenceKind is ReferenceKind.Ref or ReferenceKind.Out;
            parameters.Add(new ParameterSymbol(
                reader.GetString(row.Name),
                varargType ?? TypeOf(type.Type, attributes),
                i,
                hasDefault: varargType is null && !takesVariable && row.Attributes.HasFlag(ParameterAttributes.Optional),
                isVararg: varargType is not null,
                referenceKind));
        }

        return new MetadataMethod(
            declaringType,
            handle,
            name,
            signature.GenericParameterCount,
            definition.Attributes,
            OverridesAnother(reader, definition),
            declaringType.IsReadOnly || MetadataAttributes.HasReadOnly(reader, definition.GetCustomAttributes()),
            parameters.MoveToImmutable(),
            [.. types.Select(static type => type.Type)],
            isConstructor ? declaringType.SilkType : Annotate(signature.ReturnType.Type, returnAttributes),
            signature.ReturnType.IsExternalInit,
            obstacle);

        TypeSymbol TypeOf(TypeSymbol type, CustomAttributeHandleCollection? attributes)
            => type == TypeSymbol.Any && TakesAnyOther(declaringType, name, definition, signature) ? new NullableTypeSymbol(type) : Annotate(type, attributes);

        TypeSymbol Annotate(TypeSymbol type, CustomAttributeHandleCollection? attributes)
            => NullableAnnotations.AnnotateElements(reader, type, attributes, () => NullableAnnotations.FindContext(reader, definition));
    }

    /// <summary>
    /// Gets whether the only parameter of a method is an <c>Any?</c>, whatever its annotations say: that of
    /// <c>Equals(other: Any?): Bool</c>, which every type has from <c>Any</c> (section 3.1), and that of <c>System.IComparable</c>,
    /// which programs can implement although the annotations of other parameters are not read yet.
    /// </summary>
    private static bool TakesAnyOther(MetadataTypeSymbol declaringType, string name, MethodDefinition definition, MethodSignature<SignatureType> signature)
        => signature is { ParameterTypes: [{ IsByReference: false }], GenericParameterCount: 0 }
            && !definition.Attributes.HasFlag(MethodAttributes.Static)
            && (name, signature.ReturnType.Type) switch
            {
                ("Equals", var type) => type == TypeSymbol.Bool,
                ("CompareTo", _) => declaringType is { Namespace: "System", MetadataName: "IComparable", DeclaringType: null },
                _ => false,
            };

    /// <inheritdoc/>
    public override ImmutableArray<string> IdentifyParameters(ImmutableArray<string> typeArguments)
    {
        if (!typeArguments.IsEmpty)
            return Identify();
        if (_parameterIdentities.IsDefault)
            _parameterIdentities = Identify();
        return _parameterIdentities;

        ImmutableArray<string> Identify() => DeclaringType.Assembly.Read(reader =>
        {
            var types = reader.GetMethodDefinition(Handle).DecodeSignature(DeclaringType.IdentityProvider, typeArguments).ParameterTypes;
            return ImmutableArray.CreateRange(types.Select((type, i) => Parameters[i].IsIn ? $"in {type}" : type));
        });
    }

    /// <summary>
    /// Gets whether the runtime takes this method for an override or implementation of <paramref name="other"/>, one of a
    /// type without type arguments, if it is virtual: the names and the whole signatures are the same.
    /// </summary>
    /// <param name="other">The other method.</param>
    /// <param name="typeArguments">The type arguments of <see cref="MetadataFunction.DeclaringType"/>, or none.</param>
    public bool HasSignatureOf(MetadataMethod other, ImmutableArray<string> typeArguments)
        => Name == other.Name
            && Arity == other.Arity
            && IsStatic == other.IsStatic
            && IdentifyModifiedReturnType(typeArguments) == other.IdentifyModifiedReturnType([])
            && IdentifyParameters(typeArguments).SequenceEqual(other.IdentifyParameters([]));

    /// <summary>
    /// Gets whether the parameters take references in the same way as those of <paramref name="other"/>: <c>ref</c>,
    /// <c>out</c>, <c>in</c> or not at all. The runtime does not tell <c>ref</c> from <c>out</c>, but C# does.
    /// </summary>
    public bool HasReferenceKindsOf(MetadataMethod other)
        => Parameters.Select(static parameter => parameter.ReferenceKind).SequenceEqual(other.Parameters.Select(static parameter => parameter.ReferenceKind));

    /// <summary>
    /// Gets the return type with its custom modifiers, which mark an <c>init</c> setter or a <c>ref readonly</c> return.
    /// </summary>
    private string IdentifyModifiedReturnType(ImmutableArray<string> typeArguments)
        => DeclaringType.Assembly.Read(reader => reader.GetMethodDefinition(Handle).DecodeSignature(DeclaringType.ModifiedIdentityProvider, typeArguments).ReturnType);

    /// <summary>
    /// Gets the signature as it is in metadata, with the types as <see cref="MetadataFunction.IdentifyParameters"/> writes them.
    /// </summary>
    /// <param name="typeArguments">The type arguments of <see cref="MetadataFunction.DeclaringType"/>, or none.</param>
    public MethodSignature<string> IdentifySignature(ImmutableArray<string> typeArguments)
        => DeclaringType.Assembly.Read(reader => reader.GetMethodDefinition(Handle).DecodeSignature(DeclaringType.IdentityProvider, typeArguments));

    /// <summary>
    /// Creates the member of a type of a Silk assembly that overrides or explicitly implements others and has
    /// <paramref name="body"/> as its <see cref="Body"/>.
    /// </summary>
    /// <param name="body">The method, which in an interface is not public if the member has no body.</param>
    /// <param name="name">The name of the method, or of the accessor.</param>
    /// <param name="implemented">The <see cref="Implemented"/>, which an accessor leaves to its property.</param>
    /// <param name="slots">Those that override nothing themselves, of which an accessor has the accessors.</param>
    /// <param name="explicitName">The <see cref="ExplicitName"/>.</param>
    /// <param name="isAccessor">Whether it is an accessor.</param>
    public static MetadataMethod CreateOverride(
        MetadataMethod body,
        string name,
        ImmutableArray<FunctionSymbol> implemented,
        ImmutableArray<FunctionSymbol> slots,
        ExplicitName? explicitName,
        bool isAccessor)
        => new(body, name, implemented, slots, explicitName, isAccessor);

    /// <summary>
    /// Gets the parameters of <paramref name="body"/>, optional where a method that <paramref name="implemented"/> has its
    /// default values from says so: the override does not repeat them (rule 4.9.3).
    /// </summary>
    private static ImmutableArray<ParameterSymbol> ParametersWithDefaults(MetadataMethod body, ImmutableArray<FunctionSymbol> implemented)
    {
        FunctionSymbol[] declarations = [.. implemented.SelectMany(static method => method.DefaultsDeclarations)];
        return [.. body.Parameters.Select((parameter, i) => new ParameterSymbol(
            parameter.Name, parameter.Type, i, declarations.Any(declaration => declaration.Parameters[i].HasDefault), referenceKind: parameter.ReferenceKind))];
    }

    /// <inheritdoc/>
    public override MetadataFunction WithParametersOf(MetadataFunction declaration) => new MetadataMethod(this, (MetadataMethod)declaration);

    /// <inheritdoc/>
    public override ParameterDefault ReadDefault(ParameterSymbol parameter) => (NamedBy ?? DefaultsSourceOf(parameter))?.ReadDefault(parameter) ?? DeclaringType.Assembly.Read(reader =>
    {
        var row = reader.GetMethodDefinition(Handle).GetParameters()
            .Select(reader.GetParameter)
            .First(row => row.SequenceNumber == parameter.Ordinal + 1);
        var attributes = row.GetCustomAttributes();
        var (callerInfo, argumentName) = MetadataAttributes.ReadCallerInfo(reader, attributes);
        return new ParameterDefault(
            callerInfo,
            argumentName,
            row.GetDefaultValue() is { IsNil: false } constant ? MetadataConstant.Read(reader, constant) : null,
            MetadataAttributes.ReadConstructorArguments(reader, attributes, parameter.Type.NonNullable));
    });

    // The method that an override in an interface has the default value from.
    private MetadataFunction? DefaultsSourceOf(ParameterSymbol parameter)
        => Body is null ? null : (MetadataFunction?)DefaultsDeclarations.FirstOrDefault(declaration => declaration.Parameters[parameter.Ordinal].HasDefault);

    /// <summary>
    /// Gets whether a method overrides one of a base type. A C# override that returns a more
    /// derived type is a new method in metadata, with an attribute that says what it is. A <c>static virtual</c> method of an
    /// interface overrides none, but hides others.
    /// </summary>
    public static bool OverridesAnother(MetadataReader reader, MethodDefinition definition)
        => definition.Attributes.HasFlag(MethodAttributes.Virtual)
            && !definition.Attributes.HasFlag(MethodAttributes.Static)
            && (!definition.Attributes.HasFlag(MethodAttributes.NewSlot)
                || MetadataAttributes.HasPreserveBaseOverrides(reader, definition.GetCustomAttributes()));

    /// <summary>
    /// Finds what keeps a program from using the method apart from the types in its signature.
    /// </summary>
    private static MemberObstacle? FindObstacle(MetadataReader reader, MethodDefinition definition, SignatureHeader header)
    {
        if (MetadataAttributes.RequiresUnknownFeature(reader, definition.GetCustomAttributes()))
            return MemberObstacle.UnknownFeature;

        // Only interfaces have static methods that are virtual, which IL can call only through a type parameter.
        if ((definition.Attributes & (MethodAttributes.Static | MethodAttributes.Virtual)) == (MethodAttributes.Static | MethodAttributes.Virtual))
            return MemberObstacle.StaticVirtual;

        return header.CallingConvention switch
        {
            SignatureCallingConvention.VarArgs => MemberObstacle.ArgList,
            SignatureCallingConvention.Default => header.IsGeneric ? MemberObstacle.GenericMethods : null,
            _ => MemberObstacle.UnknownFeature,
        };
    }
}

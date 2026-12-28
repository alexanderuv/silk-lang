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

    private bool _isDeclarationObstacleKnown;
    private bool? _isGeneratedBySilk;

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
        ValueNullability returnNullability,
        AnnotatedType annotatedValueType,
        ImmutableArray<AnnotatedType> annotatedParameters,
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
        IsNewSlot = attributes.HasFlag(MethodAttributes.NewSlot);
        IsOverride = isOverride;
        IsSpecialName = attributes.HasFlag(MethodAttributes.SpecialName);
        IsReadOnly = isReadOnly;
        IsInitOnly = isInitOnly;
        ParameterTypes = parameterTypes;
        ReturnNullability = returnNullability;
        AnnotatedValueType = annotatedValueType;
        AnnotatedParameters = annotatedParameters;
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
        IsNewSlot = method.IsNewSlot;
        IsSpecialName = method.IsSpecialName;
        IsReadOnly = method.IsReadOnly;
        IsInitOnly = method.IsInitOnly;
        ParameterTypes = method.ParameterTypes;
        ReturnNullability = method.ReturnNullability;
        AnnotatedValueType = method.AnnotatedValueType;
        AnnotatedParameters = method.AnnotatedParameters;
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
        ReturnNullability = body.ReturnNullability;
        AnnotatedValueType = body.AnnotatedValueType;
        AnnotatedParameters = body.AnnotatedParameters;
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
    public bool IsLeftOut => IsAbstract && DeclaringType is { Kind: MetadataTypeKind.AbstractClass } && IsGeneratedBySilk;

    /// <summary>
    /// Gets whether this is a method of a Silk assembly that the compiler adds and the source does not declare.
    /// </summary>
    public bool IsGeneratedBySilk => _isGeneratedBySilk ??= DeclaringType.Assembly.IsSilk
        && DeclaringType.Assembly.Read(reader => MetadataAttributes.HasCompilerGenerated(reader, reader.GetMethodDefinition(Handle).GetCustomAttributes()));

    /// <summary>
    /// Gets whether no derived type can override the method though it <see cref="IsVirtual"/>: an override that is
    /// <c>sealed</c> in C#, or a method that is not virtual in C# but implements an interface member.
    /// </summary>
    public bool IsFinal { get; }

    /// <inheritdoc/>
    public override bool IsOverride { get; }

    /// <summary>
    /// Gets whether a virtual method has a place of its own among those of its class. An override has one too if .NET could not
    /// tell by its signature what it overrides (see <see cref="OverridesAnother"/>).
    /// </summary>
    public bool IsNewSlot { get; }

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
    public ValueNullability ReturnNullability { get; }

    /// <summary>Gets whether what the method returns may be null only because the method says nothing about that (rule 7.16).</summary>
    public bool IsUnannotated => AnnotatedValueType.IsUnannotated;

    /// <summary>
    /// Gets the type that the signature of the method returns, or that a setter assigns, with what the method says about null.
    /// </summary>
    public AnnotatedType AnnotatedValueType { get; }

    /// <summary>
    /// Gets the types of the parameters with what the method says about null, to compare it with another (see
    /// <see cref="NullableAnnotations.ToCompare"/>).
    /// </summary>
    public ImmutableArray<AnnotatedType> AnnotatedParameters { get; }

    /// <summary>Gets whether the method returns a reference that may be null.</summary>
    public bool MayReturnNull => ReturnType.HasValue && ReturnNullability == ValueNullability.Nullable;

    /// <summary>
    /// Gets whether what the method returns is never null, as far as it says.
    /// </summary>
    public bool IsNeverNull => ReturnNullability == ValueNullability.NotNull;

    /// <summary>
    /// Gets whether the method may return null where it runs for <paramref name="member"/>, one of an interface with
    /// the same signature. For a type parameter, that depends on the type that <paramref name="member"/> has instead.
    /// </summary>
    /// <param name="member">The method or accessor of the interface.</param>
    /// <param name="valueType">The <see cref="AnnotatedValueType"/> with what the type arguments of the declaring type say about null.</param>
    public bool MayReturnNullFor(MetadataMethod member, AnnotatedType valueType)
        => MayReturnNull
            || ReturnType == TypeSymbol.Error
                && member.ReturnType is { HasValue: true, IsValueType: false }
                && valueType.Nullability == ValueNullability.Nullable;

    /// <summary>
    /// Gets whether the method does not implement <paramref name="member"/>, one of an interface with the same signature, because
    /// of what the two say about null for a variable (rule 4.10.3). An <c>out</c> one that this method may set to null has to be
    /// one that may be null, and a <c>ref</c> one has the same type in both. A setter of a property that is never null does not
    /// implement one that takes null, which would come back from the property. A member that no program can call gives it no null.
    /// If one of the two is from Silk, any other parameter of a reference type is nullable in both or in neither (rule 4.9.1).
    /// </summary>
    /// <param name="member">The method or accessor of the interface.</param>
    /// <param name="typeArguments">What the type arguments of the declaring type say about null, or none if they are not known.</param>
    public bool DiffersInVariables(MetadataMethod member, ImmutableArray<AnnotatedType> typeArguments)
    {
        if (member.Obstacle is not null || member.IsInitOnly)
            return false;

        var isSetter = member.IsSpecialName && member.DeclaringType.FindPropertyWith(member)?.SetMethod == member;
        foreach (var (i, expected) in member.AnnotatedParameters.Index())
        {
            var kind = member.Parameters[i].ReferenceKind;
            var isAssigned = isSetter && i == member.Parameters.Count - 1;
            if (kind is not (ReferenceKind.Ref or ReferenceKind.Out) && !isAssigned)
            {
                if ((DeclaringType.Assembly.IsSilk || member.DeclaringType.Assembly.IsSilk)
                    && Parameters[i].Type is NullableTypeSymbol != member.Parameters[i].Type is NullableTypeSymbol)
                {
                    return true;
                }

                continue;
            }

            var actual = AnnotatedParameters[i].WithNullsOf(typeArguments);
            // No property of Silk can say [AllowNull], so what only that attribute allows in the interface does not count for one.
            var isCompared = !DeclaringType.Assembly.IsSilk || expected.Declared == ValueNullability.Nullable;
            if (actual.DiffersInElements(expected)
                || (isAssigned ? isCompared && actual.TakesFewerNulls(expected) && IsNeverNull(actual) : actual.DiffersAsVariable(expected, isRef: kind == ReferenceKind.Ref)))
            {
                return true;
            }
        }

        return false;

        // The getter decides, which can have an attribute or belong to a property that this one overrides. Without one, the type does.
        bool IsNeverNull(AnnotatedType assigned)
            => (DeclaringType.FindPropertyWith(this)?.Getter?.Method is { } getter
                ? getter.AnnotatedValueType.WithNullsOf(getter.DeclaringType == DeclaringType ? typeArguments : []).Nullability
                : assigned.Declared) == ValueNullability.NotNull;
    }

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
        var context = NullableAnnotations.ContextOf(reader, definition, declaringType);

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
        var annotatedParameters = ImmutableArray.CreateBuilder<AnnotatedType>(types.Length);
        AnnotatedType? last = null;
        for (var i = 0; i < types.Length; i++)
        {
            var type = types[i];
            if (type.Type == TypeSymbol.Unit)
                throw new BadImageFormatException("Only a return type is 'void'.");

            obstacle = MemberObstacle.Worst(obstacle, type.Obstacle);
            if (rows[i] is not { } row)
            {
                last = TypeOf(type, attributes: null, takesVariable: type.IsByReference);
                annotatedParameters.Add(last);
                parameters.Add(CreateParameter("", last, i, type.IsByReference ? ReferenceKind.Ref : ReferenceKind.None));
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
            var isVararg = i == types.Length - 1 && !isAccessor && type.ElementType is not null && MetadataAttributes.HasParams(reader, attributes);
            if (isVararg)
                obstacle = MemberObstacle.Worst(obstacle, MemberObstacle.SeparateParamsArguments);

            // As in C#, a variable cannot be left out, even where the parameter is marked as optional.
            var takesVariable = referenceKind is ReferenceKind.Ref or ReferenceKind.Out;
            last = TypeOf(type, attributes, takesVariable);
            annotatedParameters.Add(takesVariable ? NullableAnnotations.ToCompare(reader, last, attributes) : last);
            parameters.Add(CreateParameter(
                reader.GetString(row.Name),
                isVararg ? last.Parts[0] : last,
                i,
                referenceKind,
                hasDefault: !isVararg && !takesVariable && row.Attributes.HasFlag(ParameterAttributes.Optional),
                isVararg,
                // The attributes of a vararg parameter are about its array.
                isVararg ? CallResults.None : NullableAnnotations.FindResultsWithoutNull(reader, last, attributes, takesVariable)));
        }

        // On every type, 'ToString()' and 'GetType()' have the signatures of those of 'Any' (section 3.1), whatever the annotations say.
        var returned = NullableAnnotations.OfValueRead(reader, signature.ReturnType, returnAttributes, context);
        if (isConstructor || !definition.Attributes.HasFlag(MethodAttributes.Static) && types is [] && IsMemberOfAny(name, signature.ReturnType.Type))
            returned = returned with { Nullability = ValueNullability.NotNull };

        // An accessor returns no value either, but only a call of a method can be the end of a path (rule 10.8.1).
        var neverReturns = returned.Type == TypeSymbol.Unit && !isConstructor && !isAccessor && MetadataAttributes.HasDoesNotReturn(reader, definition.GetCustomAttributes());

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
            isConstructor ? declaringType.SilkType : neverReturns ? TypeSymbol.Nothing : returned.Type,
            returned.Nullability,
            isAccessor && signature.ReturnType.Type == TypeSymbol.Unit && last is not null ? last : returned,
            annotatedParameters.MoveToImmutable(),
            signature.ReturnType.IsExternalInit,
            obstacle);

        // The parameter of 'Equals(other: Any?): Bool', which every type has from 'Any', accepts null too.
        AnnotatedType TypeOf(SignatureType type, CustomAttributeHandleCollection? attributes, bool takesVariable)
        {
            var annotated = NullableAnnotations.OfParameter(reader, type, attributes, context, takesVariable);
            return IsEqualsOfAny() ? annotated with { Nullability = ValueNullability.Nullable } : annotated;
        }

        bool IsEqualsOfAny()
            => name == "Equals"
                && types is [{ IsByReference: false, Type: var other }] && other == TypeSymbol.Any
                && signature.GenericParameterCount == 0
                && !definition.Attributes.HasFlag(MethodAttributes.Static)
                && signature.ReturnType.Type == TypeSymbol.Bool;

        static ParameterSymbol CreateParameter(
            string name, AnnotatedType type, int ordinal, ReferenceKind referenceKind, bool hasDefault = false, bool isVararg = false, CallResults notNullAfter = CallResults.None)
            => new(name, type.Type, ordinal, hasDefault, isVararg, referenceKind) { IsUnannotated = type.IsUnannotated, NotNullAfter = notNullAfter };
    }

    /// <summary>
    /// Gets whether <c>Any</c> has a method <paramref name="name"/> without parameters that returns <paramref name="type"/>, a
    /// reference type.
    /// </summary>
    private static bool IsMemberOfAny(string name, TypeSymbol type) => (name, type) switch
    {
        ("ToString", _) => type == TypeSymbol.String,
        ("GetType", MetadataTypeSymbol dotNet) => dotNet is { Namespace: "System", MetadataName: "Type", DeclaringType: null },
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

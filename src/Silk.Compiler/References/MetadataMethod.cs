using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// A public or <c>protected</c> method or constructor of a .NET type. There is one instance for each, so methods are
/// told apart by identity, except those that <see cref="WithParametersOf"/> makes, which share the
/// <see cref="Handle"/>.
/// </summary>
internal sealed class MetadataMethod : MetadataFunction
{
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
    /// Gets the emitted method with the body of this one, if this comes from the <see cref="InterfaceOverrides"/>.
    /// Calls on <c>super</c> run it, except in a type that no class extends.
    /// </summary>
    public MetadataMethod? Body { get; }

    public override string MetadataName => Body?.Name ?? Name;

    // Only a member of a Silk assembly has one. An accessor has that of its property.
    public override ExplicitName? ExplicitName { get; }

    public override IReadOnlyList<FunctionSymbol> Implemented { get; } = [];

    public override ImmutableArray<FunctionSymbol> CalledThrough => ExplicitName is null ? _slots : [];

    public override ImmutableArray<FunctionSymbol> ExplicitlyImplemented => ExplicitName is null ? [] : _slots;

    public override IEnumerable<FunctionSymbol> DefaultsDeclarations
        => Implemented.Count == 0 ? base.DefaultsDeclarations : Implemented.SelectMany(static method => method.DefaultsDeclarations).Distinct();

    /// <summary>Gets those of the <see cref="MemberSymbol.Slots"/> of a member that a library declares.</summary>
    public static IEnumerable<MetadataMethod> SlotsOf(MemberSymbol member) => member.Slots.OfType<MetadataMethod>();

    public MethodDefinitionHandle Handle { get; }

    public override MemberObstacle? OwnObstacle { get; }

    /// <summary>Gets whether only subclasses can call the method, because it is not public.</summary>
    public bool IsProtected { get; }

    public override Visibility Visibility => IsProtected ? Visibility.Protected : Visibility.Public;

    public override bool IsStatic { get; }

    public override int Arity { get; }

    public override ImmutableArray<string> TypeParameterNames => DeclaringType.Assembly.Read(reader => ImmutableArray.CreateRange(
        reader.GetMethodDefinition(Handle).GetGenericParameters()
            .Select(handle => reader.GetString(reader.GetGenericParameter(handle).Name))));

    /// <summary>Gets whether a derived type can override the method, or could if it were not final.</summary>
    public override bool IsVirtual { get; }

    public override bool IsAbstract { get; }

    public override bool IsLeftOut => IsAbstract && DeclaringType is { Kind: MetadataTypeKind.AbstractClass } && IsGeneratedBySilk;

    /// <summary>Gets whether the Silk compiler added the method and the source does not declare it.</summary>
    public bool IsGeneratedBySilk => _isGeneratedBySilk ??= DeclaringType.Assembly.IsSilk
        && DeclaringType.Assembly.Read(reader => MetadataAttributes.HasCompilerGenerated(reader, reader.GetMethodDefinition(Handle).GetCustomAttributes()));

    // A C# method is final if it is 'sealed', or if it implements an interface member without being virtual.
    public override bool IsFinal { get; }

    public override bool CanBeOverridden => IsVirtual && !IsFinal && !IsStatic;

    public bool IsFinalizer => this is { Name: "Finalize", Parameters: [], IsVirtual: true };

    public override string? ReasonNotToOverride => this switch
    {
        { IsFinalizer: true } => "Silk does not support finalizers",
        { IsVirtual: true, IsFinal: false } => DeclarationObstacle,
        // Silk marks only overrides as final in a class that can be extended. In metadata, one that only implements a
        // member of an interface is no override.
        { IsFinal: true } when IsOverride || DeclaringType.Assembly.IsSilk => ModifierAdvice.MarkedFinal,
        { DeclaringType.Assembly.IsSilk: true } => ModifierAdvice.NotOpen,
        _ => UndeclarableMember.NotVirtual,
    };

    public override bool IsOverride { get; }

    /// <summary>
    /// Gets whether a virtual method has a slot of its own. An override has one too if .NET could not tell by its
    /// signature what it overrides.
    /// </summary>
    public bool IsNewSlot { get; }

    /// <summary>
    /// Gets whether the method, or the struct it belongs to, is marked as one that does not change the struct.
    /// </summary>
    public bool IsReadOnly { get; }

    /// <summary>
    /// Gets whether the method changes the struct it is called on. Only an assembly of Silk says so, by not marking it.
    /// </summary>
    public override bool IsMutating
        => DeclaringType is { Kind: MetadataTypeKind.Struct, Assembly.IsSilk: true } && !IsReadOnly && !IsStatic && !IsConstructor;

    public override bool MayChangeStruct => DeclaringType switch
    {
        { Assembly.IsSilk: true } => IsMutating,
        { IsValueType: true } or { IsInterface: true } => !IsReadOnly && !IsStatic && !IsConstructor,
        _ => false,
    };

    public override bool IsConstructor => Name == ConstructorName;

    /// <summary>
    /// Gets what the method says about null for the value it returns. <c>ToString()</c> and <c>GetType()</c> never
    /// return null, whatever they say.
    /// </summary>
    public ValueNullability ReturnNullability { get; }

    /// <summary>
    /// Gets whether what the method returns may be null only because the method says nothing about that.
    /// </summary>
    public bool IsUnannotated => AnnotatedValueType.IsUnannotated;

    /// <summary>Gets the type that the method returns, or that a setter assigns.</summary>
    public AnnotatedType AnnotatedValueType { get; }

    /// <summary>
    /// Gets the types of the parameters, to compare them with those of another method (see
    /// <see cref="NullableAnnotations.ToCompare"/>).
    /// </summary>
    public ImmutableArray<AnnotatedType> AnnotatedParameters { get; }

    public override bool MayBeNull(TypeSymbol returnType) => IsMarkedNullable;

    private bool IsMarkedNullable => ReturnType.HasValue && ReturnNullability == ValueNullability.Nullable;

    public override bool IsNeverNull => ReturnNullability == ValueNullability.NotNull;

    /// <summary>
    /// Gets whether the method may return null where it runs for one of an interface with the same signature. For a
    /// type parameter, that depends on the type that the interface has instead.
    /// </summary>
    /// <param name="valueType">
    /// The <see cref="AnnotatedValueType"/> with what the type arguments of the declaring type say about null.
    /// </param>
    public bool MayReturnNullFor(MetadataMethod member, AnnotatedType valueType)
        => IsMarkedNullable
            || ReturnType == TypeSymbol.Error
                && member.ReturnType is { HasValue: true, IsValueType: false }
                && valueType.Nullability == ValueNullability.Nullable;

    /// <summary>
    /// Gets whether the method cannot implement one of an interface with the same signature, because of what their
    /// parameters say about null. For two members of another language, only a <c>ref</c>, an <c>out</c> and the value
    /// of a setter count.
    /// </summary>
    /// <param name="typeArguments">
    /// What the type arguments of the declaring type say about null, or none if they are not known.
    /// </param>
    public bool DiffersInVariables(MetadataMethod member, ImmutableArray<AnnotatedType> typeArguments)
    {
        // A member that no program can call gives this one no null.
        if (member.Obstacle is not null || member.IsInitOnly)
            return false;

        var isSetter = member.Property?.SetMethod == member;
        foreach (var (i, expected) in member.AnnotatedParameters.Index())
        {
            var kind = member.Parameters[i].ReferenceKind;
            var isAssigned = isSetter && i == member.Parameters.Count - 1;
            if (kind is not (ReferenceKind.Ref or ReferenceKind.Out) && !isAssigned)
            {
                if ((DeclaringType.Assembly.IsSilk || member.DeclaringType.Assembly.IsSilk)
                    && MemberSignatures.RefusesNull(Parameters[i], member.Parameters[i]))
                {
                    return true;
                }

                continue;
            }

            var actual = AnnotatedParameters[i].WithNullsOf(typeArguments);

            // A null that a setter takes would come back from a property that is never null. No property of Silk can
            // say [AllowNull], so what only that attribute allows in the interface does not count for one.
            var isCompared = !DeclaringType.Assembly.IsSilk || expected.Declared == ValueNullability.Nullable;
            if (actual.DiffersInElements(expected)
                || (isAssigned ? isCompared && actual.TakesFewerNulls(expected) && IsNeverNull(actual) : actual.DiffersAsVariable(expected, isRef: kind == ReferenceKind.Ref)))
            {
                return true;
            }
        }

        return false;

        // The getter decides, which can have an attribute or belong to a property that this one overrides. Without one,
        // the type does.
        bool IsNeverNull(AnnotatedType assigned)
            => (Property?.Getter?.Method is { } getter
                ? getter.AnnotatedValueType.WithNullsOf(getter.DeclaringType == DeclaringType ? typeArguments : []).Nullability
                : assigned.Declared) == ValueNullability.NotNull;
    }

    public override string? DeclarationObstacle
    {
        get
        {
            if (!_isDeclarationObstacleKnown)
                (field, _isDeclarationObstacleKnown) = (UndeclarableMember.FindObstacle(this), true);
            return field;
        }
    }

    public ImmutableArray<UsageNotice> UsageNotices
    {
        get
        {
            if (field.IsDefault)
                field = DeclaringType.Assembly.Read(reader => MetadataAttributes.ReadUsageNotices(reader, reader.GetMethodDefinition(Handle).GetCustomAttributes()));
            return field;
        }
    }

    public override bool IsSpecialName { get; }

    /// <summary>
    /// Gets whether a call can use the name for this method, unlike for an accessor or a constructor.
    /// </summary>
    public bool IsNamed(string name) => Name == name && !IsSpecialName;

    // An accessor has none if no other assembly can use it, or if it implements a member explicitly in another
    // language.
    public override MetadataProperty? Property => DeclaringType.FindPropertyWith(this);

    /// <summary>Gets whether this is a C# <c>init</c> setter.</summary>
    public bool IsInitOnly { get; }

    /// <summary>
    /// Gets the types of the parameters in the signature. For a <c>params</c> parameter this is an array, while the
    /// <see cref="ParameterSymbol"/> has its element type.
    /// </summary>
    public ImmutableArray<TypeSymbol> ParameterTypes { get; }

    /// <summary>
    /// Gets whether Silk has no type for one of the parameters, so that the signature cannot be shown.
    /// </summary>
    public bool HasParameterWithoutSilkType
        => Parameters.Any(static parameter => parameter.Type == TypeSymbol.Error || parameter.Type == SignatureType.Unrepresentable);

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

            // Only an array or a ReadOnlySpan makes a vararg parameter, and an indexer has none.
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

        // On every type, 'ToString()' and 'GetType()' have the signatures of those of 'Any', whatever the annotations
        // say.
        var returned = NullableAnnotations.OfValueRead(reader, signature.ReturnType, returnAttributes, context);
        if (isConstructor || !definition.Attributes.HasFlag(MethodAttributes.Static) && types is [] && IsMemberOfAny(name, signature.ReturnType.Type))
            returned = returned with { Nullability = ValueNullability.NotNull };

        // An accessor returns no value either, but only a call of a method can be the end of a path.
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
    /// Gets whether <c>Any</c> has a method with the name and no parameters that returns the reference type.
    /// </summary>
    private static bool IsMemberOfAny(string name, TypeSymbol type) => (name, type) switch
    {
        ("ToString", _) => type == TypeSymbol.String,
        ("GetType", MetadataTypeSymbol dotNet) => dotNet is { Namespace: "System", MetadataName: "Type", DeclaringType: null },
        _ => false,
    };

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
    /// Gets the return type as <see cref="IdentifyParameters"/> writes a type, but with its custom modifiers, which
    /// mark an <c>init</c> setter or a <c>ref readonly</c> return.
    /// </summary>
    public string IdentifyReturnType(ImmutableArray<string> typeArguments)
        => DeclaringType.Assembly.Read(reader => reader.GetMethodDefinition(Handle).DecodeSignature(DeclaringType.ModifiedIdentityProvider, typeArguments).ReturnType);

    /// <summary>
    /// Gets the signature as it is in metadata, with the types as <see cref="IdentifyParameters"/> writes them.
    /// </summary>
    public MethodSignature<string> IdentifySignature(ImmutableArray<string> typeArguments)
        => DeclaringType.Assembly.Read(reader => reader.GetMethodDefinition(Handle).DecodeSignature(DeclaringType.IdentityProvider, typeArguments));

    /// <summary>
    /// Creates the member of a type of a Silk assembly that overrides or explicitly implements others.
    /// </summary>
    /// <param name="body">The <see cref="Body"/>. In an interface, it is not public if the member is abstract.</param>
    /// <param name="implemented">The <see cref="Implemented"/>, which an accessor leaves to its property.</param>
    /// <param name="slots">The members, or for an accessor their accessors, that override nothing themselves.</param>
    public static MetadataMethod CreateOverride(
        MetadataMethod body,
        string name,
        ImmutableArray<FunctionSymbol> implemented,
        ImmutableArray<FunctionSymbol> slots,
        ExplicitName? explicitName,
        bool isAccessor)
        => new(body, name, implemented, slots, explicitName, isAccessor);

    /// <summary>
    /// Gets the parameters of <paramref name="body"/>, optional where the methods that it overrides say so, because the
    /// override does not repeat the default values.
    /// </summary>
    private static ImmutableArray<ParameterSymbol> ParametersWithDefaults(MetadataMethod body, ImmutableArray<FunctionSymbol> implemented)
    {
        FunctionSymbol[] declarations = [.. implemented.SelectMany(static method => method.DefaultsDeclarations)];
        return [.. body.Parameters.Select((parameter, i) => new ParameterSymbol(
            parameter.Name, parameter.Type, i, declarations.Any(declaration => declaration.Parameters[i].HasDefault), referenceKind: parameter.ReferenceKind))];
    }

    public override MetadataFunction WithParametersOf(MetadataFunction declaration) => new MetadataMethod(this, (MetadataMethod)declaration);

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

    public override bool Overrides(FunctionSymbol other) => other != this && other is MetadataMethod method && DeclaringType.RunTheSame(this, method);

    /// <summary>
    /// Gets whether a method overrides one of a base type, which a <c>static virtual</c> one never does. A C# override
    /// that returns a more derived type is a new method in metadata, with an attribute that says what it is.
    /// </summary>
    public static bool OverridesAnother(MetadataReader reader, MethodDefinition definition)
        => definition.Attributes.HasFlag(MethodAttributes.Virtual)
            && !definition.Attributes.HasFlag(MethodAttributes.Static)
            && (!definition.Attributes.HasFlag(MethodAttributes.NewSlot)
                || MetadataAttributes.HasPreserveBaseOverrides(reader, definition.GetCustomAttributes()));

    /// <summary>Finds what keeps a program from using the method apart from the types in its signature.</summary>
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

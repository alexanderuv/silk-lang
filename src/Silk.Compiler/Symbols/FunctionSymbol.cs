using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A function of the program or of .NET, also a constructor or accessor. This class itself is for top-level and
/// built-in ones.
/// </summary>
internal class FunctionSymbol(
    string name,
    IReadOnlyList<ParameterSymbol> parameters,
    TypeSymbol returnType,
    Intrinsic? intrinsic = null,
    FunctionDeclaration? declaration = null) : MemberSymbol
{
    public sealed override string Name { get; } = name;

    public override string MemberName => IsConstructor ? "init" : Name;

    /// <summary>
    /// Gets the name after that of the declaring type, such as <c>Math.Max</c>. A constructor is called by the name of
    /// the type alone.
    /// </summary>
    public string NameWith(string typeName) => IsConstructor ? typeName : $"{typeName}.{MemberName}";

    /// <summary>Gets the name of the method in .NET.</summary>
    public virtual string MetadataName => Name;

    public IReadOnlyList<ParameterSymbol> Parameters { get; } = parameters;

    /// <summary>
    /// Gets whether any parameter has a default value. A function of the program then gets a stub for calls that omit
    /// arguments, unless it has the defaults from a method that it overrides.
    /// </summary>
    public bool HasDefaults => Parameters.Any(static parameter => parameter.HasDefault);

    /// <summary>
    /// Gets whether this is a <c>mutating</c> method or a setter that counts as one, which is called only on a struct
    /// that may change. A method of a struct of another language may change it without saying so.
    /// </summary>
    public virtual bool IsMutating => false;

    /// <summary>
    /// Gets whether a call may change the struct of the function. One of another language may, unless it is
    /// <c>readonly</c>.
    /// </summary>
    public virtual bool MayChangeStruct => IsMutating;

    public override IEnumerable<FunctionSymbol> Methods => [this];

    /// <summary>Gets whether the function has a body in braces and no return type, and so returns nothing.</summary>
    public bool LacksReturnType => Declaration is { ReturnType: null, Body: BlockFunctionBody };

    public override IReadOnlyList<Modifier> Modifiers => Declaration?.Modifiers ?? [];

    protected override Visibility DeclaredVisibility { get; } = declaration is null ? Visibility.Public : Visibility.Of(declaration.Modifiers, declaringType: null);

    /// <summary>
    /// Gets the function of the closest base class that this one overrides. It is always <see langword="null"/> for one
    /// of a library, which only says that it overrides one.
    /// </summary>
    public override FunctionSymbol? Overridden => null;

    /// <summary>Gets whether this method or accessor overrides <paramref name="other"/>, directly or not.</summary>
    public virtual bool Overrides(FunctionSymbol other) => Overridden is { } overridden && (overridden == other || overridden.Overrides(other));

    public override bool IsStatic => ContainingType is null;

    /// <summary>
    /// Gets whether the function creates an object, whose type is then the <see cref="ReturnType"/>.
    /// </summary>
    public virtual bool IsConstructor => false;

    /// <summary>Gets whether the function is a method or accessor of a type.</summary>
    public bool IsMethod => ContainingType is not null && !IsConstructor;

    /// <summary>
    /// Gets whether .NET marks the function as one that is not called by its name, such as a constructor or accessor.
    /// </summary>
    public virtual bool IsSpecialName => IsConstructor;

    /// <summary>
    /// Gets the property that the function is an accessor of, or that it stands for as an indexer.
    /// </summary>
    public virtual ValueMemberSymbol? Property => null;

    /// <summary>Gets the member that the program names to use the function.</summary>
    public MemberSymbol AccessedMember => Property ?? (MemberSymbol)this;

    /// <summary>Gets the number of type parameters of the function itself, without those of its type.</summary>
    public virtual int Arity => 0;

    /// <summary>Gets the names of the type parameters that <see cref="Arity"/> counts.</summary>
    public virtual ImmutableArray<string> TypeParameterNames => [];

    public override IReadOnlyList<FunctionSymbol> Implemented => [];

    /// <summary>
    /// Gets the members that an override in an interface overrides and that override nothing themselves. In .NET it
    /// only gives them another body, so a call of it names one of them.
    /// </summary>
    public virtual ImmutableArray<FunctionSymbol> CalledThrough => [];

    /// <summary>
    /// Gets the interface members that this function implements whatever its own name is. .NET matches the first one
    /// with it by a <c>MethodImpl</c>.
    /// </summary>
    public virtual ImmutableArray<FunctionSymbol> ExplicitlyImplemented => [];

    /// <summary>
    /// Gets the return type in .NET. An explicit implementation has that of the interface member, because no code can
    /// call it for a more specific one, but it says itself whether it may return null.
    /// </summary>
    public virtual TypeSymbol MetadataReturnType
    {
        get
        {
            if (ExplicitlyImplemented is not [{ ReturnType.DotNetType: var type }, ..] || type == ReturnType.DotNetType)
                return ReturnType;
            return ReturnType is NullableTypeSymbol && !type.IsValueType ? new NullableTypeSymbol(type) : type;
        }
    }

    public virtual bool IsVirtual => false;

    /// <summary>
    /// Gets the function that this overrides only in .NET, because one of the two is of the
    /// <see cref="ClassSymbol.LeftOutMembers"/>. The binder sets it once the type of every member is known.
    /// </summary>
    public FunctionSymbol? OverriddenLeftOut { get; set; }

    /// <summary>
    /// Gets whether .NET runs this for the <see cref="Overridden"/> function because of one of the
    /// <see cref="ClassSymbol.LeftOutBridges"/>. The binder sets it with <see cref="OverriddenLeftOut"/>.
    /// </summary>
    public bool IsReachedByBridge { get; set; }

    /// <summary>Gets the function of a base class that this overrides in .NET, or <see langword="null"/>.</summary>
    public FunctionSymbol? OverriddenInDotNet => OverriddenLeftOut ?? (IsReachedByBridge ? null : Overridden);

    /// <summary>Gets whether this overrides a function whose return type in .NET is a supertype of its own.</summary>
    public bool HasMoreSpecificReturnType => Overridden is { } overridden && overridden.ReturnType.DotNetType != ReturnType.DotNetType;

    public TypeSymbol ReturnType => Type;

    protected override TypeSymbol WrittenType => returnType;

    /// <summary>
    /// Creates a function whose return type is inferred from its expression body on the first read of
    /// <see cref="ReturnType"/>.
    /// </summary>
    public static FunctionSymbol WithInferredReturnType(
        string name,
        IReadOnlyList<ParameterSymbol> parameters,
        FunctionDeclaration declaration,
        Action<FunctionSymbol, InferredType> inferReturnType,
        DeclaredTypeSymbol? declaringType = null,
        ExplicitName? explicitName = null)
    {
        var function = declaringType is null
            ? new FunctionSymbol(name, parameters, TypeSymbol.Error, intrinsic: null, declaration)
            : new MethodSymbol(declaringType, name, parameters, TypeSymbol.Error, declaration, explicitName: explicitName);
        function.InferredType = new InferredType(type => inferReturnType(function, type));
        return function;
    }

    /// <summary>Gets the type of the program whose members the function can use by their names alone.</summary>
    public virtual DeclaredTypeSymbol? EnclosingType => null;

    public override NamedTypeSymbol? ContainingType => EnclosingType;

    /// <summary>
    /// Gets every function that gives this one default values: itself, or those that it overrides or implements,
    /// directly or not. More than one is an error.
    /// </summary>
    public virtual IEnumerable<FunctionSymbol> DefaultsDeclarations => HasDefaults ? [this] : [];

    public bool HasOtherDefaultsThan(FunctionSymbol other) => !DefaultsDeclarations.SequenceEqual(other.DefaultsDeclarations);

    public bool HasFailedParameterType => Parameters.Any(static parameter => parameter.Type == TypeSymbol.Error);

    /// <summary>Gets whether a parameter has an unknown type or the name of another one.</summary>
    public bool HasFailedParameters => HasFailedParameterType || Parameters.DistinctBy(static parameter => parameter.Name).Count() < Parameters.Count;

    public virtual CallKind CallKind => Intrinsic is null ? CallKind.ThisAssembly : CallKind.Intrinsic;

    public Intrinsic? Intrinsic { get; } = intrinsic;

    /// <summary>
    /// Gets the <c>func</c> that declares it, if one does. A constructor or accessor of the program has its own syntax.
    /// </summary>
    public FunctionDeclaration? Declaration { get; } = declaration;

    /// <summary>Gets the <see cref="Declaration"/> of a function that is known to have one.</summary>
    public FunctionDeclaration GetDeclaration() => Declaration ?? throw new UnreachableException($"Function '{Name}' has no declaration.");

    public override TextSpan? DeclaredAt => Declaration?.Name.Span;
}

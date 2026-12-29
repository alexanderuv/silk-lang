using System.Collections.Immutable;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Text;

namespace Silk.Compiler.Symbols;

/// <summary>
/// Represents a function in the symbol table: one declared in the program or built in, or, as
/// a <see cref="References.MetadataMethod"/>, a .NET method. The constructors of a class or
/// struct, its methods and the accessors of its properties are <see cref="ConstructorSymbol"/>s,
/// <see cref="MethodSymbol"/>s and <see cref="AccessorSymbol"/>s.
/// </summary>
internal class FunctionSymbol(
    string name,
    IReadOnlyList<ParameterSymbol> parameters,
    TypeSymbol returnType,
    Intrinsic? intrinsic = null,
    FunctionDeclaration? declaration = null) : ValueSymbol
{
    /// <inheritdoc/>
    public sealed override string Name { get; } = name;

    /// <summary>
    /// Gets the name of this function in diagnostics.
    /// </summary>
    public virtual string DisplayName => Name;

    /// <inheritdoc/>
    public override string MemberName => IsConstructor ? "init" : Name;

    /// <summary>
    /// Gets the name with <paramref name="typeName"/>, that of the type that declares the function, such as <c>Math.Max</c>. A
    /// constructor is called by the name of the type alone.
    /// </summary>
    public string NameWith(string typeName) => IsConstructor ? typeName : $"{typeName}.{MemberName}";

    /// <summary>
    /// Gets the name of the method in .NET.
    /// </summary>
    public virtual string MetadataName => Name;

    /// <summary>
    /// Gets the parameters of this function.
    /// </summary>
    public IReadOnlyList<ParameterSymbol> Parameters { get; } = parameters;

    /// <summary>
    /// Gets whether any parameter has a default value, so the function is emitted
    /// with a <c>$default</c> stub that callers omitting arguments go through, or the
    /// constructor with an <c>init$default</c> that they call before it. An override has those of
    /// the method that it overrides, and no stub of its own.
    /// </summary>
    public bool HasDefaults => Parameters.Any(static parameter => parameter.HasDefault);

    /// <summary>
    /// Gets whether the function says that it never returns a null reference (see <see cref="TypeSymbol.IsNeverNullReference"/>), so
    /// that one that may does not fit it.
    /// </summary>
    public virtual bool IsNeverNull => ReturnType.IsNeverNullReference;

    /// <summary>
    /// Gets whether the function returns a reference that may be null (see <see cref="TypeSymbol.MayBeNullReference"/>).
    /// </summary>
    /// <param name="returnType">
    /// Its return type, which for a function of the program may only just have been inferred. One of a library knows more than the
    /// type says, and does not need it.
    /// </param>
    public virtual bool MayBeNull(TypeSymbol returnType) => returnType.MayBeNullReference;

    /// <summary>
    /// Gets whether this is a <c>mutating</c> method or setter of a struct, or a generated setter, which
    /// counts as one, so that it is called only on a struct that may change. It is <see langword="false"/>
    /// for a method of any other .NET struct, which may change it without saying so.
    /// </summary>
    public virtual bool IsMutating => false;

    /// <summary>
    /// Gets whether a call may change the struct that the function belongs to, or is a default for. Silk says so with
    /// <see cref="IsMutating"/>. A function of another language may, unless it is <c>readonly</c>.
    /// </summary>
    public virtual bool MayChangeStruct => IsMutating;

    /// <summary>
    /// Gets where the function can be used. A built-in or .NET function that is found is always <c>public</c>.
    /// </summary>
    public virtual Visibility Visibility { get; } = declaration is null ? Visibility.Public : Visibility.Of(declaration.Modifiers, declaringType: null);

    /// <summary>
    /// Gets the function of the closest base class that this one, a method or an accessor of a class, overrides, or
    /// <see langword="null"/> if there is none.
    /// </summary>
    /// <remarks>
    /// It is also <see langword="null"/> for a function of a library, which only says that it overrides one (see
    /// <see cref="References.MetadataFunction.IsOverride"/>). Its property does say which one that overrides.
    /// </remarks>
    public virtual FunctionSymbol? Overridden => null;

    /// <summary>
    /// Gets whether the function is called without an object. One that no type declares is static in .NET.
    /// </summary>
    public virtual bool IsStatic => ContainingType is null;

    /// <summary>
    /// Gets whether the function creates an object. Its <see cref="ReturnType"/> is then the type of that.
    /// </summary>
    public virtual bool IsConstructor => false;

    /// <summary>
    /// Gets whether .NET marks the function as one that is not called by its name: a constructor, an operator, or an accessor
    /// of a property or event.
    /// </summary>
    public virtual bool IsSpecialName => IsConstructor;

    /// <summary>
    /// Gets the property that the function reads or assigns as one of its accessors, or that it stands for as an indexer.
    /// It is <see langword="null"/> for every other function.
    /// </summary>
    public virtual ValueMemberSymbol? Property => null;

    /// <summary>
    /// Gets the member that the program names to use the function: the <see cref="Property"/> of an accessor, or the function
    /// itself.
    /// </summary>
    public ValueSymbol AccessedMember => Property ?? (ValueSymbol)this;

    /// <summary>
    /// Gets the number of type parameters that the function itself has.
    /// </summary>
    public virtual int Arity => 0;

    /// <summary>
    /// Gets the names of the type parameters of the function itself, <see cref="Arity"/> of them.
    /// </summary>
    public virtual ImmutableArray<string> TypeParameterNames => [];

    /// <summary>
    /// Gets whether this is an <c>abstract</c> member, which has no body.
    /// </summary>
    public virtual bool IsAbstract => false;

    /// <summary>
    /// Gets the interface methods that this one, a method, implements in the interfaces that its class or struct has, or
    /// overrides in those that its interface extends. One of a class may also override one of a base class.
    /// </summary>
    public virtual ImmutableArray<FunctionSymbol> Implemented => [];

    /// <summary>
    /// Gets the members that .NET calls this one through, if it is an override in an interface: those of the interfaces that
    /// this one extends which it overrides and which override nothing themselves. In .NET, an override in an interface only
    /// gives them another body, so a call of it names one of them. It is empty for every other function.
    /// </summary>
    public virtual ImmutableArray<FunctionSymbol> CalledThrough => [];

    /// <summary>
    /// Gets the interface members that this function implements whatever its own name is, of which .NET matches the first with
    /// it by a <c>MethodImpl</c>. It is empty for a function that .NET finds by its name.
    /// </summary>
    public virtual ImmutableArray<FunctionSymbol> ExplicitlyImplemented => [];

    /// <summary>
    /// Gets the return type of the method in .NET. One that implements an interface member explicitly has that of the member,
    /// also where its own is more specific, because no code can call it for its own. Whether it may return null is what it says
    /// itself.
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

    /// <summary>
    /// Gets whether .NET finds out at each call which method runs: the function can be overridden, or overrides or
    /// implements another.
    /// </summary>
    public virtual bool IsVirtual => false;

    /// <summary>
    /// Gets whether .NET lets a subclass override the function, or a class implement it if it is one of an interface. A program
    /// may still have no way to declare a function like it, such as one with type parameters (see
    /// <see cref="ValueSymbol.DeclarationObstacle"/>).
    /// </summary>
    public virtual bool CanBeOverridden => false;

    /// <summary>
    /// Gets the function of a base class that this overrides in .NET, but not in the program, because one of the two is of the
    /// <see cref="ClassSymbol.LeftOutMembers"/>, or <see langword="null"/>. It overrides the <see cref="Overridden"/> one, if
    /// there is one, itself. The binder sets it once the type of every member is known.
    /// </summary>
    public FunctionSymbol? OverriddenLeftOut { get; set; }

    /// <summary>
    /// Gets whether .NET runs this for the <see cref="Overridden"/> function because of a bridge (see
    /// <see cref="ClassSymbol.LeftOutBridges"/>), so that it overrides nothing itself there. The binder sets it with
    /// <see cref="OverriddenLeftOut"/>.
    /// </summary>
    public bool IsReachedByBridge { get; set; }

    /// <summary>Gets the function of a base class that this overrides in .NET, or <see langword="null"/>.</summary>
    public FunctionSymbol? OverriddenInDotNet => OverriddenLeftOut ?? (IsReachedByBridge ? null : Overridden);

    /// <summary>
    /// Gets whether this overrides a function that returns another type in .NET, of which its own is a subtype.
    /// </summary>
    public bool HasMoreSpecificReturnType => Overridden is { } overridden && overridden.ReturnType.DotNetType != ReturnType.DotNetType;

    // The return type if it is inferred, instead of the one that the constructor was given.
    private InferredType? _inferredReturnType;

    /// <summary>
    /// Gets the function whose return type this one has: the interface method that it implements explicitly, if it does not say
    /// another type, or the one that a generated method is made for. Otherwise it is <see langword="null"/>.
    /// </summary>
    protected FunctionSymbol? ReturnTypeSource { get; set; }

    /// <summary>
    /// Gets the return type of this function. For a function whose return type is
    /// inferred (<see cref="IsReturnTypeInferred"/>), the first read infers it by binding
    /// the body (see <see cref="InferredType"/>).
    /// </summary>
    public TypeSymbol ReturnType => ReturnTypeSource?.ReturnType ?? _inferredReturnType?.Type ?? returnType;

    /// <summary>
    /// Gets whether the return type is inferred from an expression body because the
    /// declaration has no return type annotation.
    /// </summary>
    public bool IsReturnTypeInferred => ReturnTypeSource is null && _inferredReturnType is not null;

    /// <summary>
    /// Gets whether <see cref="ReturnType"/> can be read without inferring it: it is written, or has been inferred.
    /// </summary>
    public bool IsReturnTypeKnown => ReturnTypeSource?.IsReturnTypeKnown ?? _inferredReturnType?.IsKnown ?? true;

    // The type of the calls as the body shows it, if the body returns something although no return type is declared.
    private InferredType? _shownType;

    /// <summary>
    /// Gets the type of a call of this function. It is the return type, but unknown if the declaration has none and the body returns a
    /// value or has a syntax error, or that of a function which this one overrides or implements: that is reported there, and once it is
    /// fixed, a call may have a value. The first read binds the body to find that out.
    /// </summary>
    public TypeSymbol TypeOfCalls => LacksReturnType && ReturnsUndeclaredValue() ? TypeSymbol.Error : ReturnType;

    /// <summary>
    /// Gets whether this function has a body in braces and no return type, so that it returns nothing.
    /// </summary>
    public bool LacksReturnType => Declaration is { ReturnType: null, Body: BlockFunctionBody };

    /// <summary>
    /// Gets whether the <see cref="TypeOfCalls"/> comes from the body.
    /// </summary>
    public bool IsTypeOfCallsInferred => _shownType is not null || IsReturnTypeInferred;

    /// <summary>
    /// Has <paramref name="infer"/> find out whether the body of this function, which <see cref="LacksReturnType"/>, returns a value or has a
    /// syntax error: the type is then unknown, and otherwise <c>Unit</c>, also if only calls of the function itself could show a value.
    /// </summary>
    public void InferTypeOfCalls(Action<FunctionSymbol, InferredType> infer)
        => _shownType = new InferredType(type => infer(this, type), typeOnCycle: TypeSymbol.Unit);

    // The implemented methods are those of all interfaces, also the ones that another of them overrides.
    private bool ReturnsUndeclaredValue()
        => ShowsUndeclaredValue
            || Implemented.Any(static implemented => implemented.ShowsUndeclaredValue)
            || Overridden?.ReturnsUndeclaredValue() is true;

    private bool ShowsUndeclaredValue => _shownType?.Type == TypeSymbol.Error;

    /// <summary>
    /// Gives this function, which implements <paramref name="implemented"/> explicitly, the return type of that one if its own
    /// would be inferred. The body is then checked against it.
    /// </summary>
    public void TakeReturnTypeOf(FunctionSymbol implemented)
    {
        if (IsReturnTypeInferred)
            ReturnTypeSource = implemented;
    }

    /// <summary>
    /// Creates a function whose return type is inferred from its expression body on the
    /// first read of <see cref="ReturnType"/>.
    /// </summary>
    /// <param name="name">The function's name.</param>
    /// <param name="parameters">The function's parameters.</param>
    /// <param name="declaration">The declaration, whose expression body gives the return type.</param>
    /// <param name="inferReturnType">Infers the return type (see <see cref="InferredType"/>).</param>
    /// <param name="declaringType">The type whose method it is, or <see langword="null"/> for a top-level function.</param>
    /// <param name="explicitName">The name of a method that implements one of an interface explicitly, or <see langword="null"/>.</param>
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
        function._inferredReturnType = new InferredType(type => inferReturnType(function, type));
        return function;
    }

    /// <summary>
    /// Gets the type of the program that this function is a member of, whose members have a
    /// meaning by their names alone in it, or <see langword="null"/> if there is none.
    /// </summary>
    public virtual DeclaredTypeSymbol? EnclosingType => null;

    /// <inheritdoc/>
    public override NamedTypeSymbol? ContainingType => EnclosingType;

    /// <summary>
    /// Gets every function that gives this one default values: itself, or for a method those that it overrides or
    /// implements, directly or not. More than one is an error.
    /// </summary>
    public virtual IEnumerable<FunctionSymbol> DefaultsDeclarations => HasDefaults ? [this] : [];

    /// <summary>
    /// Gets how the function is called.
    /// </summary>
    public virtual CallKind CallKind => Intrinsic is null ? CallKind.ThisAssembly : CallKind.Intrinsic;

    /// <summary>
    /// Gets which intrinsic this is, or <see langword="null"/> if it is a method.
    /// </summary>
    public Intrinsic? Intrinsic { get; } = intrinsic;

    /// <summary>
    /// Gets the syntax node for this function's declaration, if the program declares it.
    /// </summary>
    public FunctionDeclaration? Declaration { get; } = declaration;

    /// <summary>
    /// Gets where the program names what it declares, or <see langword="null"/> for a function that
    /// is built in, generated or a .NET one.
    /// </summary>
    public virtual TextSpan? DeclaredAt => Declaration?.Name.Span;
}

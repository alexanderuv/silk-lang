using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents a bound function call expression.
/// </summary>
/// <param name="syntax">The call's syntax.</param>
/// <param name="function">The function being called.</param>
/// <param name="arguments">The bound arguments, in source order.</param>
/// <param name="parameterForArgument">
/// For each argument, the index of the parameter it fills, or <see langword="null"/>
/// when argument <c>i</c> fills parameter <c>i</c> for every <c>i</c>. A map that does
/// is stored as <see langword="null"/>.
/// </param>
/// <param name="receiver">
/// The value an instance method is called on, or the <c>self</c> that a constructor initializes. It is
/// <see langword="null"/> for any other function.
/// </param>
/// <remarks>
/// A parameter that no argument fills takes its default. A <c>vararg</c> parameter, which
/// is reported as not yet supported, may be filled by several arguments or by none, so such
/// a call is bound but never emitted.
/// </remarks>
internal sealed class BoundCallExpression(
    SyntaxNode syntax,
    FunctionSymbol function,
    IReadOnlyList<BoundExpression> arguments,
    IReadOnlyList<int>? parameterForArgument = null,
    BoundExpression? receiver = null) : BoundExpression, ILoweredNode
{
    private BoundBlockExpression? _callOnCopies;

    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitCallExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitCallExpression(this);

    /// <summary>
    /// Gets the function being called.
    /// </summary>
    public FunctionSymbol Function { get; } = function;

    /// <summary>
    /// Gets the value the method is called on, which is evaluated before the arguments, or
    /// <see langword="null"/> if there is none.
    /// </summary>
    public BoundExpression? Receiver { get; } = receiver;

    /// <summary>
    /// Gets whether this is a call of a constructor that initializes the object that is being created,
    /// instead of creating one: <c>self(...)</c> in the header of a constructor or the call of a base constructor.
    /// </summary>
    public bool InitializesReceiver => Receiver is not null && Function.IsConstructor;

    /// <summary>
    /// Gets whether this is the <c>self(...)</c> in the header of a constructor, which leaves every property of the type assigned.
    /// </summary>
    public bool IsDelegation => InitializesReceiver && (Function as ConstructorSymbol)?.DeclaringType == Receiver?.Type;

    /// <summary>
    /// Gets whether the call is one on <c>super</c>, which runs <see cref="Function"/> itself, also where the class of
    /// the object overrides it.
    /// </summary>
    public bool IsSuperCall => Receiver is BoundSelfExpression { SuperType: not null };

    /// <summary>
    /// Gets the .NET property that the call reads, or <see langword="null"/> if it reads none.
    /// </summary>
    public MetadataProperty? Property { get; init; }

    /// <summary>
    /// Gets the property that the call reads, one of the program or of .NET, or <see langword="null"/> if it reads none.
    /// </summary>
    public ValueMemberSymbol? ReadProperty => Function is AccessorSymbol { Property: var declared } ? declared : Property;

    /// <summary>
    /// Gets the interface method that declares the default values of <see cref="Function"/>, if that is a member of a base
    /// class which implements the method only in the class that the call is made on, or if
    /// <see cref="HiddenOverride"/> has the values of that method. It is <see langword="null"/> for a function that has its
    /// own default values.
    /// </summary>
    public MethodSymbol? InheritedDefaults { get; init; }

    /// <summary>
    /// Gets the override of <see cref="Function"/> that a call on <c>super</c> runs, if the code cannot see the interface
    /// that it is in. It is <see langword="null"/> where <see cref="Function"/> itself runs.
    /// </summary>
    public MethodSymbol? HiddenOverride { get; init; }

    /// <summary>
    /// Gets, by the index of its parameter, after which results of the call each argument is not null that a .NET method says so
    /// about, or <see langword="null"/> if there is none.
    /// </summary>
    public IReadOnlyDictionary<int, CallResults>? ProvedParameters { get; init; }

    /// <summary>
    /// Gets how <see cref="Receiver"/> is passed.
    /// </summary>
    public ReceiverPassing ReceiverPassing { get; } = PassingOf(receiver, function);

    /// <summary>
    /// Gets whether <see cref="Receiver"/> must be stored in a local before the call: the method
    /// takes its address, but it is not in a place, or it is in one where it cannot change and
    /// the method may change it. The lowerer rewrites every call that does.
    /// </summary>
    public bool NeedsReceiverCopy
        => ReceiverPassing is ReceiverPassing.Address or ReceiverPassing.ConstrainedAddress
            && !(Receiver is { IsPlace: true } && (Receiver.IsMutablePlace || !MayChangeReceiver));

    /// <summary>
    /// Gets the bound arguments, in source order, which is the order they are evaluated
    /// in. One for a <c>ref</c> or <c>out</c> parameter is a variable, whose address is
    /// passed. They fill the parameters <see cref="ParameterForArgument"/> maps them to, or
    /// the leading parameters when it is <see langword="null"/>; each remaining
    /// parameter takes its default.
    /// </summary>
    public IReadOnlyList<BoundExpression> Arguments { get; } = arguments;

    /// <summary>
    /// Gets, for each argument, the index of the parameter it fills, or
    /// <see langword="null"/> when argument <c>i</c> fills parameter <c>i</c> for every <c>i</c>.
    /// </summary>
    public IReadOnlyList<int>? ParameterForArgument { get; } =
        FillsLeadingParameters(parameterForArgument) ? null : parameterForArgument;

    /// <summary>
    /// Returns the same call with other arguments and another receiver.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="parameterForArgument">The parameter that each fills, as in <see cref="ParameterForArgument"/>.</param>
    /// <param name="receiver">The receiver.</param>
    public BoundCallExpression With(IReadOnlyList<BoundExpression> arguments, IReadOnlyList<int>? parameterForArgument, BoundExpression? receiver)
        => new(Syntax, Function, arguments, parameterForArgument, receiver)
        {
            Property = Property,
            InheritedDefaults = InheritedDefaults,
            HiddenOverride = HiddenOverride,
            ProvedParameters = ProvedParameters,
        };

    /// <summary>
    /// Gets what the call runs as if it changes structs that properties hold (see <see cref="CallOnCopies"/>), or
    /// <see langword="null"/> if it changes none. It is always the same object, and takes the place of the call and its operands.
    /// </summary>
    public BoundBlockExpression? ToCallOnCopies() => _callOnCopies ??= CallOnCopies.Create(this);

    /// <summary>
    /// Gets the parameter that the argument at <paramref name="index"/> fills.
    /// </summary>
    public ParameterSymbol ParameterOf(int index) => Function.Parameters[ParameterForArgument?[index] ?? index];

    /// <summary>
    /// Gets the results of the call after which the argument at <paramref name="index"/> is known not to be null.
    /// </summary>
    public CallResults NotNullAfter(int index) => ProvedParameters?.GetValueOrDefault(ParameterForArgument?[index] ?? index) ?? CallResults.None;

    /// <summary>
    /// Gets whether each argument fills a later parameter than the argument before it,
    /// so evaluating the arguments in source order passes them in parameter order, with
    /// the zero values of skipped parameters passed between them. The lowerer rewrites
    /// every call that is not into one that is.
    /// </summary>
    public bool IsInParameterOrder { get; } = IsIncreasing(parameterForArgument);

    /// <summary>
    /// Gets whether the call leaves parameters to their defaults, and so goes through
    /// the function's <c>$default</c> stub, or that of a constructor.
    /// </summary>
    public bool UsesDefaults => Arguments.Count < Function.Parameters.Count;

    /// <inheritdoc/>
    public override TypeSymbol Type => InitializesReceiver ? TypeSymbol.Unit : Function.ReturnType;

    /// <summary>
    /// Gets whether the function returns <c>Nothing</c>, so that no code after the call runs.
    /// </summary>
    public bool NeverReturns => Type == TypeSymbol.Nothing;

    /// <summary>
    /// Gets whether the method may change the value it is called on: it belongs to a struct, and
    /// neither it nor the struct says that it does not. A method that the struct inherits is
    /// assumed not to, and the primitive types, whose methods are not all marked, never change. For a
    /// method or setter of a struct that the program declares it is <see langword="false"/> too, since
    /// the binder allows one that changes the struct only where the struct may change.
    /// </summary>
    private bool MayChangeReceiver
        => ReceiverPassing == ReceiverPassing.Address && Receiver?.Type is not PrimitiveTypeSymbol && Function is MetadataMethod { IsReadOnly: false };

    private static ReceiverPassing PassingOf(BoundExpression? receiver, FunctionSymbol function)
    {
        if (receiver is null)
            return ReceiverPassing.None;

        if (!receiver.Type.IsValueType)
            return ReceiverPassing.Reference;

        return function switch
        {
            // Only its default runs on a struct: any other member of an interface is one of the struct itself. A call on
            // 'super' does not dispatch, so it needs an object.
            { ContainingType.IsInterface: true } when receiver is BoundSelfExpression { SuperType: not null } => ReceiverPassing.Boxed,
            { EnclosingType: InterfaceSymbol } => ReceiverPassing.ConstrainedAddress,
            { ContainingType: null } => ReceiverPassing.Reference,
            { ContainingType.IsValueType: true } => ReceiverPassing.Address,
            { IsVirtual: true } => ReceiverPassing.ConstrainedAddress,
            _ => ReceiverPassing.Boxed,
        };
    }

    private static bool FillsLeadingParameters(IReadOnlyList<int>? parameterForArgument)
    {
        if (parameterForArgument is null)
            return true;

        for (var i = 0; i < parameterForArgument.Count; i++)
        {
            if (parameterForArgument[i] != i)
                return false;
        }

        return true;
    }

    private static bool IsIncreasing(IReadOnlyList<int>? parameterForArgument)
    {
        if (parameterForArgument is null)
            return true;

        for (var i = 1; i < parameterForArgument.Count; i++)
        {
            if (parameterForArgument[i] <= parameterForArgument[i - 1])
                return false;
        }

        return true;
    }
}

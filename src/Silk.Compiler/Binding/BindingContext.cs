using System.Collections.Immutable;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Binding;

/// <summary>
/// What the binder knows at one position in a function body: the scope names resolve
/// in, the function being bound and the loops around the position. Entering a block
/// or a loop makes a new context from the enclosing one; nothing is restored on leaving.
/// </summary>
/// <param name="Scope">The innermost scope at this position, where names are looked up and locals declared.</param>
/// <param name="Function">The function whose body is being bound, the target of <c>return</c>.</param>
/// <param name="Loops">The loops enclosing this position in the function, innermost first.</param>
internal sealed record BindingContext(Scope Scope, FunctionSymbol Function, ImmutableStack<LoopTarget> Loops)
{
    /// <summary>
    /// Gets the type whose members have a meaning by their names alone at this position, or
    /// <see langword="null"/> outside a type.
    /// </summary>
    public DeclaredTypeSymbol? EnclosingType => Function.EnclosingType;

    /// <summary>
    /// Gets the parameter of a constructor whose default value this position is inside, where
    /// there is no <c>self</c> yet (rule 4.16.4), or <see langword="null"/> anywhere else.
    /// </summary>
    public ParameterSymbol? ConstructorDefaultOf => Function is ConstructorSymbol ? DefaultOf : null;

    /// <summary>
    /// Gets the parameter whose default value this position is inside, or
    /// <see langword="null"/> in the body. A default is not part of the body: it cannot
    /// <c>return</c> from the function, and it sees only the parameters before its own.
    /// </summary>
    public ParameterSymbol? DefaultOf { get; private init; }

    /// <summary>
    /// Gets what this position is inside that runs in a constructor, or before <c>Main</c>, and cannot
    /// <c>return</c> from it (rule 4.6.4), as a message names it: a property initializer, an initializer
    /// block or the arguments of <c>self.init(...)</c> or of a base constructor. It is <see langword="null"/> anywhere else.
    /// </summary>
    public string? PlaceWithoutReturn { get; private init; }

    /// <summary>
    /// Gets the property whose initializer this position is inside, or <see langword="null"/> anywhere
    /// else. The code in one at the top level cannot name a property that is initialized later (rule 4.22.7).
    /// </summary>
    public PropertySymbol? InitializerOf { get; private init; }

    /// <summary>
    /// Gets the name of the member that this position is inside, as <c>[CallerMemberName]</c> gives it
    /// (rule 10.4.4): that of the property in an accessor or an initializer, and <c>.ctor</c> in the
    /// rest of a constructor, which an initializer block is part of.
    /// </summary>
    public string MemberName => InitializerOf?.Name ?? Function switch
    {
        AccessorSymbol accessor => accessor.Property.Name,
        ConstructorSymbol => MetadataMethod.ConstructorName,
        _ => Function.Name,
    };

    /// <summary>
    /// Gets the <c>self.init(...)</c> that the constructor whose body is bound starts with, or
    /// <see langword="null"/> if it does not delegate. No other call can be one (rule 4.6).
    /// </summary>
    public CallExpression? Delegation { get; private init; }

    /// <summary>
    /// Gets whether this position is inside the arguments of <see cref="Delegation"/>, which cannot use
    /// <c>self</c> because they run before the object exists (rule 4.6).
    /// </summary>
    public bool IsInDelegation { get; private init; }

    /// <summary>
    /// Gets whether this position is inside the arguments of the base constructor, in the header of a class
    /// or in <c>super.init(...)</c>, which cannot use <c>self</c> either (rule 4.7.2).
    /// </summary>
    public bool IsInBaseCall { get; private init; }

    /// <summary>
    /// Gets whether this position is in a type but has no <c>self</c>.
    /// </summary>
    public bool RunsBeforeObject => ConstructorDefaultOf is not null || IsInDelegation || IsInBaseCall;

    /// <summary>
    /// Gets whether the code at this position creates the object that is <c>self</c>, so that it may
    /// assign a <c>let</c> property of it (rule 4.6.3).
    /// </summary>
    public bool IsConstruction => Function is ConstructorSymbol && DefaultOf is null;

    /// <summary>
    /// Creates the context at the start of <paramref name="function"/>'s body: its
    /// <paramref name="scope"/>, where its parameters are declared, and no enclosing loop.
    /// </summary>
    /// <param name="function">The function whose body is bound.</param>
    /// <param name="scope">The function scope, holding the parameters.</param>
    public static BindingContext ForFunction(FunctionSymbol function, FunctionScope scope)
        => new(scope, function, ImmutableStack<LoopTarget>.Empty);

    /// <summary>
    /// Creates the context at the start of the body of <paramref name="constructor"/>, an additional one.
    /// </summary>
    /// <param name="constructor">The constructor.</param>
    /// <param name="scope">The function scope, holding the parameters.</param>
    /// <param name="delegation">The <c>self.init(...)</c> that the body starts with, or <see langword="null"/>.</param>
    public static BindingContext ForConstructor(ConstructorSymbol constructor, FunctionScope scope, CallExpression? delegation)
        => ForFunction(constructor, scope) with { Delegation = delegation };

    /// <summary>
    /// Creates the context of the arguments of <see cref="Delegation"/>.
    /// </summary>
    public BindingContext InDelegation() => this with { IsInDelegation = true, PlaceWithoutReturn = "the arguments of 'self.init(...)'" };

    /// <summary>
    /// Creates the context of the default value of <paramref name="parameter"/>, one of
    /// <paramref name="function"/>'s parameters, in <paramref name="scope"/>, where the
    /// parameters are declared.
    /// </summary>
    /// <param name="function">The function whose parameter has the default.</param>
    /// <param name="parameter">The parameter whose default is bound.</param>
    /// <param name="scope">The scope the default is bound in, holding the parameters.</param>
    public static BindingContext ForDefaultValue(FunctionSymbol function, ParameterSymbol parameter, FunctionScope scope)
        => new(scope, function, ImmutableStack<LoopTarget>.Empty) { DefaultOf = parameter };

    /// <summary>
    /// Creates the context of a property initializer or an initializer block of <paramref name="type"/>.
    /// It runs in every constructor that does not delegate, and the first one stands for all of them.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="scope">The scope it is bound in, holding the constructor parameters that it sees.</param>
    /// <param name="place">What it is, as a message names it.</param>
    /// <param name="property">The property that is initialized, or <see langword="null"/> for an initializer block.</param>
    public static BindingContext ForInitializer(DeclaredTypeSymbol type, FunctionScope scope, string place, PropertySymbol? property)
        => new(scope, type.Constructors[0], ImmutableStack<LoopTarget>.Empty) { InitializerOf = property, PlaceWithoutReturn = place };

    /// <summary>
    /// Creates the context of the arguments of the base constructor that the header of
    /// <paramref name="type"/> calls. They run in its primary constructor.
    /// </summary>
    /// <param name="type">The class.</param>
    /// <param name="scope">The scope they are bound in, holding the parameters of the primary constructor.</param>
    public static BindingContext ForBaseCall(ClassSymbol type, FunctionScope scope)
        => ForFunction(type.Constructors[0], scope).InBaseCall();

    /// <summary>
    /// Creates the context of the arguments of the base constructor that the constructor whose body is bound calls.
    /// </summary>
    public BindingContext InBaseCall() => this with { IsInBaseCall = true, PlaceWithoutReturn = "the arguments of a base constructor" };

    /// <summary>
    /// Creates the context of the initializer of <paramref name="property"/>, one at the top level. It
    /// runs in the static constructor of the class that holds the property in .NET.
    /// </summary>
    /// <param name="property">The property.</param>
    /// <param name="scope">The scope that the initializer is bound in, inside the top level.</param>
    /// <param name="place">What it is, as a message names it.</param>
    public static BindingContext ForTopLevelInitializer(PropertySymbol property, FunctionScope scope, string place)
        => new(scope, new FunctionSymbol(property.Name, [], TypeSymbol.Unit), ImmutableStack<LoopTarget>.Empty)
        {
            InitializerOf = property,
            PlaceWithoutReturn = place,
        };

    /// <summary>
    /// Creates the context of a nested block: a new scope inside <see cref="Scope"/>.
    /// </summary>
    public BindingContext WithBlockScope() => this with { Scope = new BlockScope(Scope) };

    /// <summary>
    /// Creates the context of a loop body, with <paramref name="loop"/> as the innermost loop.
    /// </summary>
    /// <param name="loop">The jump target of the loop being entered.</param>
    public BindingContext InLoop(LoopTarget loop) => this with { Loops = Loops.Push(loop) };
}

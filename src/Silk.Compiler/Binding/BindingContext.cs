using System.Collections.Immutable;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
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
    /// Gets what tests that run before this position prove about variables.
    /// </summary>
    public SmartCasts SmartCasts { get; init; } = SmartCasts.None;

    /// <summary>
    /// Gets how many times the code before this position always leaves, by a jump or a loop without an end. The program never gets here if
    /// it does. The code here is bound all the same, as if it did.
    /// </summary>
    public int ExitsBefore { get; init; }

    /// <summary>
    /// Gets whether this position is inside an argument, which may be bound in trials before the type that it is for is known.
    /// </summary>
    public bool IsInArgument { get; init; }

    /// <summary>
    /// Gets the loops around the innermost <c>finally</c> block that this position is in, which no jump in the block can go to,
    /// or <see langword="null"/> outside one.
    /// </summary>
    public ImmutableStack<LoopTarget>? LoopsAroundFinally { get; private init; }

    /// <summary>
    /// Gets whether the innermost <c>catch</c> or <c>finally</c> block around this position is a <c>catch</c>, whose exception a
    /// <c>throw</c> alone throws again.
    /// </summary>
    public bool IsInCatch { get; private init; }

    /// <summary>
    /// Gets the assignment, <c>&amp;</c> or call that this position is a part of, or <see langword="null"/> outside one. Of a call, only the
    /// callee counts.
    /// </summary>
    public EnclosingUse? Use { get; init; }

    /// <summary>
    /// Gets the operand of the <c>++</c> or <c>--</c> that this position is inside, or <see langword="null"/> outside one.
    /// </summary>
    public Expression? Incremented { get; init; }

    /// <summary>
    /// Gets the operand of the closest <c>!</c>, or comparison with <c>true</c> or <c>false</c>, around this position, if an odd number of
    /// them in a row, without those that leave it as it is, such as <c>== true</c>, negates it.
    /// </summary>
    public Expression? Negated { get; init; }

    /// <summary>
    /// Gets the innermost expression before this position that may be null and that no test rules that out for, but that is taken for not
    /// null here to see which errors are left then, or <see langword="null"/> if there is none. So arguments may be bound differently here.
    /// </summary>
    public Expression? AssumedPresent { get; init; }

    /// <summary>
    /// Gets the innermost <c>try</c> with a <c>finally</c> that has this position in its <c>try</c> or a <c>catch</c> block, so that a jump
    /// out of that runs the <c>finally</c>, or <see langword="null"/> if there is none.
    /// </summary>
    public TryExpression? TryWithFinally { get; init; }

    /// <summary>
    /// Gets the type whose members have a meaning by their names alone at this position, or
    /// <see langword="null"/> outside a type.
    /// </summary>
    public DeclaredTypeSymbol? EnclosingType => Function.EnclosingType;

    /// <summary>
    /// Gets the parameter of a constructor whose default value this position is inside, where
    /// there is no <c>self</c> yet, or <see langword="null"/> anywhere else.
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
    /// <c>return</c> from it, as a message names it: a property initializer, an initializer
    /// block or the arguments of <c>self(...)</c> or of a base constructor. It is <see langword="null"/> anywhere else.
    /// </summary>
    public string? PlaceWithoutReturn { get; private init; }

    /// <summary>
    /// Gets the property whose initializer this position is inside, or <see langword="null"/> anywhere
    /// else. The code in one at the top level cannot name a property that is initialized later.
    /// </summary>
    public PropertySymbol? InitializerOf { get; private init; }

    /// <summary>
    /// Gets the name of the member that this position is inside, as <c>[CallerMemberName]</c> gives it:
    /// that of the property in an accessor or an initializer, and <c>.ctor</c> in the
    /// rest of a constructor, which an initializer block is part of. It has no interface before it in a
    /// member that implements one of an interface explicitly.
    /// </summary>
    public string MemberName => (InitializerOf, Function) switch
    {
        ({ } property, _) => Binder.NameOf(property),
        (_, AccessorSymbol accessor) => Binder.NameOf(accessor.Property),
        (_, ConstructorSymbol) => MetadataMethod.ConstructorName,
        _ => Binder.NameOf(Function),
    };

    /// <summary>
    /// Gets whether this position is inside the arguments of <c>self(...)</c> in the header of a constructor,
    /// which cannot use <c>self</c> because they run before the object exists.
    /// </summary>
    public bool IsInDelegation { get; private init; }

    /// <summary>
    /// Gets whether this position is inside the arguments of the base constructor, in the header of a class
    /// or of a constructor, which cannot use <c>self</c> either.
    /// </summary>
    public bool IsInBaseCall { get; private init; }

    /// <summary>
    /// Gets whether this position is in a type but has no <c>self</c>.
    /// </summary>
    public bool RunsBeforeObject => ConstructorDefaultOf is not null || IsInDelegation || IsInBaseCall;

    /// <summary>
    /// Gets whether a local can be declared before the code at this position. A property initializer, a default value and the arguments of
    /// another constructor are only an expression.
    /// </summary>
    public bool CanDeclareLocal => InitializerOf is null && DefaultOf is null && !IsInDelegation && !IsInBaseCall;

    /// <summary>
    /// Gets whether the code at this position creates the object that is <c>self</c>, so that it may
    /// assign a <c>let</c> property of it.
    /// </summary>
    public bool IsConstruction => Function is ConstructorSymbol && DefaultOf is null;

    /// <summary>
    /// Gets whether this position is in the body of an <c>init(...)</c>, where a call of another constructor is a mistake for
    /// one in the header.
    /// </summary>
    public bool IsInConstructorBody => IsConstruction && PlaceWithoutReturn is null;

    /// <summary>
    /// Gets whether this position is in the body of a constructor or in an initializer block, which is part of one.
    /// </summary>
    public bool IsInBodyOrInitializerBlock => Function is ConstructorSymbol && !RunsBeforeObject && InitializerOf is null;

    /// <summary>
    /// Gets whether this position is in an initializer block or in the body of a constructor, which set the <c>init</c>
    /// properties that the class inherits from a .NET class.
    /// </summary>
    public bool CanSetInitProperties => IsInBodyOrInitializerBlock;

    /// <summary>
    /// Creates the context at the start of <paramref name="function"/>'s body: its
    /// <paramref name="scope"/>, where its parameters are declared, and no enclosing loop.
    /// </summary>
    /// <param name="function">The function whose body is bound.</param>
    /// <param name="scope">The function scope, holding the parameters.</param>
    public static BindingContext ForFunction(FunctionSymbol function, FunctionScope scope)
        => new(scope, function, ImmutableStack<LoopTarget>.Empty);

    /// <summary>
    /// Creates the context of the arguments of the <c>self(...)</c> in the header of the constructor that is bound.
    /// </summary>
    public BindingContext InDelegation() => this with { IsInDelegation = true, PlaceWithoutReturn = "the arguments of 'self(...)'" };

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
    /// Creates the context of the arguments of the base constructor that the header of the constructor that is bound calls.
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

    /// <summary>
    /// Creates the context of a <c>catch</c> block.
    /// </summary>
    public BindingContext InCatch() => this with { IsInCatch = true };

    /// <summary>
    /// Creates the context of a <c>finally</c> block.
    /// </summary>
    public BindingContext InFinally() => this with { LoopsAroundFinally = Loops, IsInCatch = false };

    /// <summary>
    /// Creates the context of an operand that has <paramref name="negated"/> as its <see cref="Negated"/>.
    /// </summary>
    public BindingContext InNegation(Expression? negated) => negated == Negated ? this : this with { Negated = negated };
}

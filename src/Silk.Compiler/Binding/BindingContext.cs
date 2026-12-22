using System.Collections.Immutable;
using Silk.Compiler.Symbols;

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
    /// Gets the property whose initializer this position is inside, or <see langword="null"/> anywhere
    /// else. The initializer runs in the constructor, which is then the <see cref="Function"/>, but it
    /// cannot <c>return</c> from it (rule 4.6.4).
    /// </summary>
    public PropertySymbol? InitializerOf { get; private init; }

    /// <summary>
    /// Creates the context at the start of <paramref name="function"/>'s body: its
    /// <paramref name="scope"/>, where its parameters are declared, and no enclosing loop.
    /// </summary>
    /// <param name="function">The function whose body is bound.</param>
    /// <param name="scope">The function scope, holding the parameters.</param>
    public static BindingContext ForFunction(FunctionSymbol function, FunctionScope scope)
        => new(scope, function, ImmutableStack<LoopTarget>.Empty);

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
    /// Creates the context of the initializer of <paramref name="property"/>.
    /// </summary>
    /// <param name="property">The property.</param>
    /// <param name="scope">The scope the initializer is bound in, holding the constructor parameters that it sees.</param>
    public static BindingContext ForInitializer(PropertySymbol property, FunctionScope scope)
        => new(scope, property.DeclaringType.Constructor, ImmutableStack<LoopTarget>.Empty) { InitializerOf = property };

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

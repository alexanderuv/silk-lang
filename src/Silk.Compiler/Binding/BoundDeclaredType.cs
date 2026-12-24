using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// How the objects of a class or struct of the program are created: its constructors, and what each
/// of them runs that does not leave this to another one (rule 4.6.2).
/// </summary>
/// <param name="symbol">The type.</param>
/// <param name="constructors">Its constructors, the primary one first.</param>
/// <param name="baseCall">The call of the base constructor in the header of a class, or <see langword="null"/>.</param>
/// <param name="initializers">The property initializers and initializer blocks, in source order.</param>
/// <param name="propertiesToAssign">The properties that must be assigned while an object is created.</param>
internal sealed class BoundDeclaredType(
    DeclaredTypeSymbol symbol,
    IReadOnlyList<BoundConstructor> constructors,
    BoundBlockStatement? baseCall,
    BoundBlockStatement initializers,
    ImmutableArray<PropertySymbol> propertiesToAssign)
{
    /// <summary>Gets the type.</summary>
    public DeclaredTypeSymbol Symbol { get; } = symbol;

    /// <summary>
    /// Gets the constructors: the primary one, which a type that declares none has too (rule 4.4.10),
    /// and then the additional ones, in source order.
    /// </summary>
    public IReadOnlyList<BoundConstructor> Constructors { get; } = constructors;

    /// <summary>
    /// Gets the call of the base constructor that the header of a class has (rule 4.7.2), which runs
    /// between the assignments of the primary constructor's properties and <see cref="Initializers"/>
    /// (rule 4.7.3). It is <see langword="null"/> for a struct, and for a class that extends only <c>Any</c>.
    /// </summary>
    public BoundBlockStatement? BaseCall { get; } = baseCall;

    /// <summary>
    /// Gets what runs once the primary constructor's properties have their values, and before the body
    /// of an additional constructor: each property initializer, which is stored in the backing field,
    /// and each initializer block, together in source order.
    /// </summary>
    public BoundBlockStatement Initializers { get; } = initializers;

    /// <summary>
    /// Gets the properties with a backing field, which must be assigned by the end of construction
    /// (rule 4.6.3), in source order. One is left out when an error that has been reported hides how
    /// it gets its value.
    /// </summary>
    public ImmutableArray<PropertySymbol> PropertiesToAssign { get; } = propertiesToAssign;

    /// <summary>
    /// Creates the same type with all of its code rewritten.
    /// </summary>
    /// <param name="rewriteBlock">Rewrites the call of the base constructor, the initializers and the body of a constructor.</param>
    /// <param name="rewriteDefaults">Rewrites the default values of the parameters of a constructor.</param>
    public BoundDeclaredType Rewrite(
        Func<BoundBlockStatement, BoundBlockStatement> rewriteBlock, Func<BoundCallable, IReadOnlyList<BoundExpression?>> rewriteDefaults)
        => new(
            Symbol,
            [
                .. Constructors.Select(constructor => new BoundConstructor(
                    constructor.Symbol, rewriteDefaults(constructor), constructor.DefaultConstants, rewriteBlock(constructor.Body), constructor.Delegates)),
            ],
            BaseCall is null ? null : rewriteBlock(BaseCall),
            rewriteBlock(Initializers),
            PropertiesToAssign);
}

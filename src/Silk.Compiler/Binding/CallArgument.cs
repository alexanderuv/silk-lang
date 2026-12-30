using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Binding;

/// <summary>An argument of a call, as the choice among overloads sees it.</summary>
internal sealed class CallArgument(Argument syntax, BoundExpression value, IReadOnlyList<TypeSymbol> valueTypes, Func<TypeSymbol, bool> convertsTo)
{
    /// <summary>Gets the argument as it is written.</summary>
    public Argument Syntax { get; } = syntax;

    /// <summary>Gets the value that the choice is made for, bound without the type of a parameter.</summary>
    public BoundExpression Value { get; } = value;

    /// <summary>Gets the types that the value may have, as far as the choice tells them apart.</summary>
    public IReadOnlyList<TypeSymbol> ValueTypes { get; } = valueTypes;

    /// <summary>Gets whether the argument has no type of its own though it has no error either, such as <c>.Monday</c>.</summary>
    public bool IsUntyped { get; init; }

    /// <summary>Gets whether the argument has an error, and not only no type of its own.</summary>
    public bool IsErroneous => Value.Type == TypeSymbol.Error && !IsUntyped;

    /// <summary>Gets whether the argument is marked with <c>&amp;</c>.</summary>
    public bool IsReference => Syntax.Ampersand is not null;

    /// <summary>Gets whether the argument converts implicitly to <paramref name="type"/>.</summary>
    public bool ConvertsTo(TypeSymbol type) => convertsTo(type);
}

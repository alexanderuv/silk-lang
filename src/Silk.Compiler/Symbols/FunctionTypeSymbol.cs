using System.Collections.Immutable;

namespace Silk.Compiler.Symbols;

/// <summary>
/// The type of a function value, such as <c>(Int, String) -&gt; Bool</c>.
/// </summary>
/// <remarks>
/// Function types are equal when their parameter types are equal in order and their
/// return types are equal.
/// </remarks>
internal sealed class FunctionTypeSymbol : TypeSymbol
{
    /// <summary>
    /// Creates the type of functions taking <paramref name="parameterTypes"/> and
    /// returning <paramref name="returnType"/>.
    /// </summary>
    public FunctionTypeSymbol(ImmutableArray<TypeSymbol> parameterTypes, TypeSymbol returnType)
    {
        if (parameterTypes.IsDefault)
            throw new ArgumentException("The parameter types are missing.", nameof(parameterTypes));

        ParameterTypes = parameterTypes;
        ReturnType = returnType;
    }

    /// <summary>
    /// Gets the parameter types, in order.
    /// </summary>
    public ImmutableArray<TypeSymbol> ParameterTypes { get; }

    /// <summary>
    /// Gets the return type.
    /// </summary>
    public TypeSymbol ReturnType { get; }

    /// <inheritdoc/>
    public override string Name => $"({string.Join(", ", ParameterTypes)}) -> {ReturnType.Name}";

    /// <inheritdoc/>
    public override bool Equals(TypeSymbol? other)
        => other is FunctionTypeSymbol function
            && ReturnType == function.ReturnType
            && ParameterTypes.SequenceEqual(function.ParameterTypes);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(ReturnType);
        foreach (var parameter in ParameterTypes)
            hash.Add(parameter);
        return hash.ToHashCode();
    }
}

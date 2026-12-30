using System.Collections.Immutable;

namespace Silk.Compiler.Symbols;

/// <summary>
/// The type of a function value, such as <c>(Int, String) -&gt; Bool</c>. Two with equal parameter and return types are
/// equal.
/// </summary>
internal sealed class FunctionTypeSymbol : TypeSymbol
{
    public FunctionTypeSymbol(ImmutableArray<TypeSymbol> parameterTypes, TypeSymbol returnType)
    {
        if (parameterTypes.IsDefault)
            throw new ArgumentException("The parameter types are missing.", nameof(parameterTypes));

        ParameterTypes = parameterTypes;
        ReturnType = returnType;
    }

    public ImmutableArray<TypeSymbol> ParameterTypes { get; }

    public TypeSymbol ReturnType { get; }

    public override string Name => $"({string.Join(", ", ParameterTypes)}) -> {ReturnType.Name}";

    public override bool Equals(TypeSymbol? other)
        => other is FunctionTypeSymbol function
            && ReturnType == function.ReturnType
            && ParameterTypes.SequenceEqual(function.ParameterTypes);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(ReturnType);
        foreach (var parameter in ParameterTypes)
            hash.Add(parameter);
        return hash.ToHashCode();
    }
}

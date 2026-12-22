using System.Collections.Immutable;
using Silk.Compiler.Text;

namespace Silk.Compiler.Symbols;

/// <summary>
/// The primary constructor of a <see cref="DeclaredTypeSymbol"/>, which is called by the name of the
/// type, or the <see cref="StructSymbol.CopyConstructor"/> of a struct. The
/// <see cref="FunctionSymbol.ReturnType"/> is the type.
/// </summary>
/// <param name="declaringType">The type.</param>
/// <param name="parameters">The parameters.</param>
/// <param name="properties">For each parameter, the property that it gives a value, or <see langword="null"/>.</param>
internal sealed class ConstructorSymbol(
    DeclaredTypeSymbol declaringType, IReadOnlyList<ParameterSymbol> parameters, ImmutableArray<PropertySymbol?> properties)
    : FunctionSymbol(declaringType.Name, parameters, declaringType)
{
    /// <summary>Gets the type that the constructor creates.</summary>
    public DeclaredTypeSymbol DeclaringType { get; } = declaringType;

    /// <inheritdoc/>
    public override DeclaredTypeSymbol EnclosingType => DeclaringType;

    /// <summary>
    /// Gets, for each parameter, the property that it gives a value, or <see langword="null"/> for
    /// a parameter that is not a member (rule 4.4.9).
    /// </summary>
    public ImmutableArray<PropertySymbol?> Properties { get; } = properties;

    /// <inheritdoc/>
    public override TextSpan? DeclaredAt => DeclaringType.Declaration.Name.Span;
}

using System.Collections.Immutable;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Text;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A constructor of a <see cref="DeclaredTypeSymbol"/>, primary or additional, which is called by the
/// name of the type, or the <see cref="StructSymbol.CopyConstructor"/> of a struct. The
/// <see cref="FunctionSymbol.ReturnType"/> is the type.
/// </summary>
/// <param name="declaringType">The type.</param>
/// <param name="parameters">The parameters.</param>
/// <param name="properties">For each parameter, the property that it gives a value, or <see langword="null"/>.</param>
/// <param name="syntax">The <c>init(...)</c> that declares it, or <see langword="null"/> if it is not an additional constructor.</param>
internal sealed class ConstructorSymbol(
    DeclaredTypeSymbol declaringType,
    IReadOnlyList<ParameterSymbol> parameters,
    ImmutableArray<PropertySymbol?> properties,
    ConstructorDeclaration? syntax = null)
    : FunctionSymbol(declaringType.Name, parameters, declaringType)
{
    /// <summary>Gets the type that the constructor creates.</summary>
    public DeclaredTypeSymbol DeclaringType { get; } = declaringType;

    /// <inheritdoc/>
    public override DeclaredTypeSymbol EnclosingType => DeclaringType;

    /// <inheritdoc/>
    public override bool IsConstructor => true;

    /// <summary>
    /// Gets, for each parameter, the property that it gives a value, or <see langword="null"/> for
    /// a parameter that is not a member.
    /// </summary>
    public ImmutableArray<PropertySymbol?> Properties { get; } = properties;

    /// <summary>
    /// Gets the <c>init(...)</c> that declares an additional constructor, or
    /// <see langword="null"/> for any other one.
    /// </summary>
    public ConstructorDeclaration? Syntax { get; } = syntax;

    /// <inheritdoc/>
    /// <remarks>The primary constructor is always <c>public</c>.</remarks>
    protected override Visibility DeclaredVisibility { get; } = syntax is null ? Visibility.Public : Visibility.Of(syntax.Modifiers, declaringType);

    /// <inheritdoc/>
    public override TextSpan? DeclaredAt => Syntax?.InitKeyword.Span ?? DeclaringType.Declaration.Name.Span;
}

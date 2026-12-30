using System.Collections.Immutable;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Text;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A constructor of a type of the program, primary or additional, or the <see cref="StructSymbol.CopyConstructor"/> of
/// a struct. It returns the type.
/// </summary>
internal sealed class ConstructorSymbol(
    DeclaredTypeSymbol declaringType,
    IReadOnlyList<ParameterSymbol> parameters,
    ImmutableArray<PropertySymbol?> properties,
    ConstructorDeclaration? syntax = null)
    : FunctionSymbol(declaringType.Name, parameters, declaringType)
{
    public DeclaredTypeSymbol DeclaringType { get; } = declaringType;

    public override DeclaredTypeSymbol EnclosingType => DeclaringType;

    public override bool IsConstructor => true;

    /// <summary>
    /// Gets, for each parameter, the property that it gives a value, or <see langword="null"/> if it is no property.
    /// </summary>
    public ImmutableArray<PropertySymbol?> Properties { get; } = properties;

    /// <summary>
    /// Gets the <c>init(...)</c> that declares an additional constructor, or <see langword="null"/> for any other one.
    /// </summary>
    public ConstructorDeclaration? Syntax { get; } = syntax;

    // The primary constructor is always 'public'.
    protected override Visibility DeclaredVisibility { get; } = syntax is null ? Visibility.Public : Visibility.Of(syntax.Modifiers, declaringType);

    public override TextSpan? DeclaredAt => Syntax?.InitKeyword.Span ?? DeclaringType.Declaration.Name.Span;
}

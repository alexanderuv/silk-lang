using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A method of a class or struct, which the program declares in the body of the type or the compiler
/// generates. It is called on a value of the type, which is <c>self</c> in its body and in the
/// default values of its parameters.
/// </summary>
/// <param name="declaringType">The type that has the method.</param>
/// <param name="name">The method's name.</param>
/// <param name="parameters">The method's parameters.</param>
/// <param name="returnType">The return type.</param>
/// <param name="declaration">The declaration, or <see langword="null"/> for a generated method.</param>
/// <param name="visibility">The visibility of a generated method.</param>
internal sealed class MethodSymbol(
    DeclaredTypeSymbol declaringType,
    string name,
    IReadOnlyList<ParameterSymbol> parameters,
    TypeSymbol returnType,
    FunctionDeclaration? declaration = null,
    Visibility visibility = Visibility.Public)
    : FunctionSymbol(name, parameters, returnType, intrinsic: null, declaration)
{
    /// <summary>Gets the type that has the method.</summary>
    public DeclaredTypeSymbol DeclaringType { get; } = declaringType;

    /// <inheritdoc/>
    public override DeclaredTypeSymbol EnclosingType => DeclaringType;

    private readonly Visibility _declaredVisibility = declaration is null ? visibility : Visibility.Of(declaration.Modifiers, declaringType);
    private readonly bool _hasVisibilityModifier = declaration?.Modifiers.Any(static modifier => modifier.Kind.Visibility is not null) ?? true;

    /// <inheritdoc/>
    /// <remarks>An override that does not say it has the visibility of the method it overrides (rule 4.9.2).</remarks>
    public override Visibility Visibility => Overridden is { } overridden && !_hasVisibilityModifier ? overridden.Visibility : _declaredVisibility;

    /// <inheritdoc/>
    public override bool IsMutating { get; } = declaringType is StructSymbol && HasModifier(declaration, ModifierKind.Mutating);

    /// <summary>
    /// Gets whether the method overrides one of a base type: it is declared <c>override</c>, or
    /// generated in place of one that is (rule 4.4.6).
    /// </summary>
    public bool IsOverride { get; init; } = HasModifier(declaration, ModifierKind.Override);

    /// <summary>
    /// Gets whether the method is <c>open</c>, so that a subclass can override it (rule 4.8).
    /// </summary>
    public bool IsOpen { get; } = declaringType is ClassSymbol && HasModifier(declaration, ModifierKind.Open);

    /// <summary>
    /// Gets whether the method is <c>abstract</c>, so that it has no body and the subclasses that can be created
    /// must override it (rule 4.24).
    /// </summary>
    public bool IsAbstract { get; } = declaringType is ClassSymbol && HasModifier(declaration, ModifierKind.Abstract);

    /// <summary>
    /// Gets whether the method is <c>final</c>, which only makes a difference for an override (rule 4.8). Beside
    /// <c>open</c> or <c>abstract</c> it is an error and does not count.
    /// </summary>
    public bool IsFinal => HasModifier(Declaration, ModifierKind.Final) && !IsOpen && !IsAbstract;

    /// <summary>
    /// Gets whether a subclass can override the method (rule 4.8). One that overrides another counts as an
    /// <c>override</c> even where that modifier is missing, which is an error.
    /// </summary>
    public bool CanBeOverridden => (IsOpen || IsAbstract || IsOverride || Overridden is not null) && !IsFinal;

    /// <summary>
    /// Gets the method of the closest base class that this one, a method of a class, overrides: a
    /// <see cref="MethodSymbol"/> or a <see cref="References.MetadataMethod"/>. It is <see langword="null"/> if there is none,
    /// and until <see cref="Override"/> has set it.
    /// </summary>
    public FunctionSymbol? Overridden { get; private set; }

    /// <summary>
    /// Gets whether this overrides a method that returns another type, of which its own is a subtype (rule 4.9.1).
    /// </summary>
    public bool HasMoreSpecificReturnType => Overridden is { } overridden && overridden.ReturnType != ReturnType;

    /// <summary>
    /// Gets whether the compiler generates the method and the program does not declare it.
    /// </summary>
    public bool IsGenerated => Declaration is null;

    /// <inheritdoc/>
    public override string DisplayName => $"{DeclaringType.Name}.{Name}";

    /// <summary>
    /// Makes <paramref name="overridden"/> the method that this one overrides.
    /// </summary>
    public void Override(FunctionSymbol overridden) => Overridden = overridden;

    private static bool HasModifier(FunctionDeclaration? declaration, ModifierKind kind)
        => declaration?.Modifiers.Any(modifier => modifier.Kind == kind) ?? false;
}

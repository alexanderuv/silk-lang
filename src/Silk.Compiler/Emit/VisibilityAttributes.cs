using System.Diagnostics;
using System.Reflection;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// The visibility of declarations in .NET, which has none for a file, so a <c>private</c> top-level
/// declaration is one of the assembly (rule 10.5.2).
/// </summary>
internal static class VisibilityAttributes
{
    /// <summary>
    /// Gets the accessibility of the method of <paramref name="function"/>.
    /// </summary>
    public static MethodAttributes Of(FunctionSymbol function) => function.Visibility switch
    {
        Visibility.Public => MethodAttributes.Public,
        Visibility.Internal => MethodAttributes.Assembly,
        Visibility.Protected => MethodAttributes.Family,
        Visibility.Private => function.EnclosingType is null ? MethodAttributes.Assembly : MethodAttributes.Private,
        _ => throw new UnreachableException($"Unexpected visibility '{function.Visibility}'."),
    };

    /// <summary>
    /// Gets the visibility of <paramref name="type"/>, which is that of a nested type if it is declared in a class. One that
    /// <see cref="DeclaredTypeSymbol.IsNeededInAssembly"/> is visible in the whole assembly.
    /// </summary>
    public static TypeAttributes Of(DeclaredTypeSymbol type) => type switch
    {
        { DeclaringType: null } => OfTopLevelType(isPublic: type.Visibility == Visibility.Public),
        { Visibility: Visibility.Public } => TypeAttributes.NestedPublic,
        { Visibility: Visibility.Internal } => TypeAttributes.NestedAssembly,
        { Visibility: Visibility.Protected } => type.IsNeededInAssembly ? TypeAttributes.NestedFamORAssem : TypeAttributes.NestedFamily,
        { Visibility: Visibility.Private } => type.IsNeededInAssembly ? TypeAttributes.NestedAssembly : TypeAttributes.NestedPrivate,
        _ => throw new UnreachableException($"Unexpected visibility '{type.Visibility}'."),
    };

    /// <summary>
    /// Gets the visibility of a type that is not nested.
    /// </summary>
    public static TypeAttributes OfTopLevelType(bool isPublic) => isPublic ? TypeAttributes.Public : TypeAttributes.NotPublic;
}

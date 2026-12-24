using System.Diagnostics;
using Silk.Compiler.Syntax.Nodes.Other;

namespace Silk.Compiler.Symbols;

/// <summary>
/// Where the program can use a declaration (section 4.3).
/// </summary>
internal enum Visibility
{
    /// <summary>Everywhere.</summary>
    Public,

    /// <summary>In the same assembly.</summary>
    Internal,

    /// <summary>In the class that declares it, its subclasses and the types nested in them.</summary>
    Protected,

    /// <summary>In the type that declares it, or for a top-level declaration in the file.</summary>
    Private,
}

/// <summary>
/// The visibility that modifiers give a declaration, and the comparison of two (rules 4.5.1 to 4.5.5).
/// </summary>
internal static class VisibilityExtensions
{
    extension(Visibility visibility)
    {
        /// <summary>Gets the modifier that the program writes for it.</summary>
        public string Keyword => visibility switch
        {
            Visibility.Public => "public",
            Visibility.Internal => "internal",
            Visibility.Protected => "protected",
            Visibility.Private => "private",
            _ => throw new UnreachableException($"Unexpected visibility '{visibility}'."),
        };

        /// <summary>
        /// Gets whether a setter with it is less visible than its property with <paramref name="other"/>
        /// (rule 4.22.6). Neither of <c>internal</c> and <c>protected</c> is less visible than the other.
        /// </summary>
        public bool IsLessThan(Visibility other) => other switch
        {
            Visibility.Public => visibility != Visibility.Public,
            Visibility.Private => false,
            _ => visibility == Visibility.Private,
        };

        /// <summary>
        /// Gets the visibility of a declaration with <paramref name="modifiers"/>: the one that is
        /// written, or else <c>internal</c> at the top level and <c>public</c> for a member.
        /// </summary>
        /// <param name="modifiers">The modifiers of the declaration.</param>
        /// <param name="declaringType">The type that it is a member of, or <see langword="null"/> at the top level.</param>
        public static Visibility Of(IEnumerable<Modifier> modifiers, DeclaredTypeSymbol? declaringType)
            => Visibility.FindModifier(modifiers, declaringType)?.Kind.Visibility ?? (declaringType is null ? Visibility.Internal : Visibility.Public);

        /// <summary>
        /// Finds the one of <paramref name="modifiers"/> that gives a declaration its visibility, or
        /// <see langword="null"/> if none does: also when they give several, or one that the declaration
        /// cannot have, which are errors.
        /// </summary>
        /// <param name="modifiers">The modifiers of the declaration.</param>
        /// <param name="declaringType">The type that it is a member of, or <see langword="null"/> at the top level.</param>
        public static Modifier? FindModifier(IEnumerable<Modifier> modifiers, DeclaredTypeSymbol? declaringType)
            => modifiers.Where(static modifier => modifier.Kind.Visibility is not null).DistinctBy(static modifier => modifier.Kind).ToList() is [var only]
                && (only.Kind != ModifierKind.Protected || declaringType is ClassSymbol)
                && (only.Kind != ModifierKind.Internal || declaringType is not InterfaceSymbol)
                ? only
                : null;

        /// <summary>
        /// Gets whether <paramref name="modifiers"/> give a declaration several visibilities, or one that
        /// it cannot have. These are errors, and which visibility was meant is not known.
        /// </summary>
        /// <param name="modifiers">The modifiers of the declaration.</param>
        /// <param name="declaringType">The type that it is a member of, or <see langword="null"/> at the top level.</param>
        public static bool IsUnknown(IReadOnlyList<Modifier> modifiers, DeclaredTypeSymbol? declaringType)
            => modifiers.Any(static modifier => modifier.Kind.Visibility is not null) && Visibility.FindModifier(modifiers, declaringType) is null;
    }

    extension(ModifierKind kind)
    {
        /// <summary>Gets the visibility that the modifier gives, or <see langword="null"/> if it is another modifier.</summary>
        public Visibility? Visibility => kind switch
        {
            ModifierKind.Public => Symbols.Visibility.Public,
            ModifierKind.Internal => Symbols.Visibility.Internal,
            ModifierKind.Protected => Symbols.Visibility.Protected,
            ModifierKind.Private => Symbols.Visibility.Private,
            _ => null,
        };
    }
}

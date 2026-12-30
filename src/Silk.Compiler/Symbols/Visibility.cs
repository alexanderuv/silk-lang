using System.Diagnostics;
using Silk.Compiler.Syntax.Nodes.Other;

namespace Silk.Compiler.Symbols;

/// <summary>Where the program can use a declaration.</summary>
internal enum Visibility
{
    Public,

    /// <summary>In the same assembly.</summary>
    Internal,

    /// <summary>In the class that declares it, its subclasses and the types nested in them.</summary>
    Protected,

    /// <summary>In the type that declares it, or for a top-level declaration in the file.</summary>
    Private,
}

internal static class VisibilityExtensions
{
    extension(Visibility visibility)
    {
        public string Keyword => visibility switch
        {
            Visibility.Public => "public",
            Visibility.Internal => "internal",
            Visibility.Protected => "protected",
            Visibility.Private => "private",
            _ => throw new UnreachableException($"Unexpected visibility '{visibility}'."),
        };

        /// <summary>
        /// Gets whether this is less visible than the other. Neither of <c>internal</c> and <c>protected</c> is less
        /// visible than the other.
        /// </summary>
        public bool IsLessThan(Visibility other) => other switch
        {
            Visibility.Public => visibility != Visibility.Public,
            Visibility.Private => false,
            _ => visibility == Visibility.Private,
        };

        /// <summary>
        /// Gets the visibility of a declaration: the one that is written, or else <c>internal</c> at the top level and
        /// <c>public</c> for a member.
        /// </summary>
        public static Visibility Of(IEnumerable<Modifier> modifiers, DeclaredTypeSymbol? declaringType)
            => Visibility.FindModifier(modifiers, declaringType)?.Kind.Visibility ?? (declaringType is null ? Visibility.Internal : Visibility.Public);

        /// <summary>
        /// Finds the modifier that gives a declaration its visibility. There is none either if it has several, or one
        /// that it cannot have, which are errors.
        /// </summary>
        public static Modifier? FindModifier(IEnumerable<Modifier> modifiers, DeclaredTypeSymbol? declaringType)
            => modifiers.Where(static modifier => modifier.Kind.Visibility is not null).DistinctBy(static modifier => modifier.Kind).ToList() is [var only]
                && (only.Kind != ModifierKind.Protected || declaringType is ClassSymbol)
                && (only.Kind != ModifierKind.Internal || declaringType is not InterfaceSymbol)
                ? only
                : null;

        /// <summary>
        /// Gets whether the modifiers give a declaration several visibilities, or one that it cannot have, which are
        /// errors.
        /// </summary>
        public static bool IsUnknown(IReadOnlyList<Modifier> modifiers, DeclaredTypeSymbol? declaringType)
            => modifiers.Any(static modifier => modifier.Kind.Visibility is not null) && Visibility.FindModifier(modifiers, declaringType) is null;
    }

    extension(ModifierKind kind)
    {
        /// <summary>Gets the visibility that the modifier gives, if it gives one.</summary>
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

using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;

namespace Silk.Compiler.Symbols;

/// <summary>
/// Which modifiers of a class or of one of its members exclude each other, what the messages advise to add, replace or
/// remove because of that, and why a missing <c>open</c> or a <c>final</c> rules out an override or a subclass.
/// </summary>
internal static class ModifierAdvice
{
    /// <summary>Why a member or class of Silk, also one of a library, cannot be overridden or extended.</summary>
    public const string NotOpen = "it is not 'open'";

    /// <summary>Why one that is declared <c>final</c> cannot.</summary>
    public const string MarkedFinal = "it is marked 'final'";

    /// <summary>
    /// Gets whether a declaration can have at most one of <paramref name="first"/> and <paramref name="second"/>. A class is
    /// never <c>override</c>, and a top-level one can be <c>private</c> and <c>open</c>.
    /// </summary>
    /// <param name="first">A modifier.</param>
    /// <param name="second">Another one.</param>
    /// <param name="isOnClass">Whether they are on a class, and not on a member of one.</param>
    public static bool ExcludeEachOther(ModifierKind first, ModifierKind second, bool isOnClass)
    {
        return IsExtensibility(first) && IsExtensibility(second) || !isOnClass && (Excludes(first, second) || Excludes(second, first));

        static bool IsExtensibility(ModifierKind kind) => kind is ModifierKind.Open or ModifierKind.Final or ModifierKind.Abstract;

        static bool Excludes(ModifierKind kind, ModifierKind other)
            => (kind, other) is (ModifierKind.Open, ModifierKind.Override or ModifierKind.Private) or (ModifierKind.Abstract, ModifierKind.Private);
    }

    /// <summary>
    /// Gets what follows the advice to mark <paramref name="type"/> <paramref name="added"/>, <c>open</c> or <c>abstract</c>: the
    /// modifier that it replaces, or nothing.
    /// </summary>
    public static string InsteadOnClass(ClassSymbol type, ModifierKind added)
        => InsteadOf(type.Declaration.Modifiers.Where(modifier => modifier.Kind != added && ExcludeEachOther(modifier.Kind, added, isOnClass: true)));

    /// <summary>
    /// Gets what follows the advice to mark a member with <paramref name="modifiers"/> <c>override</c>: the modifiers that it
    /// replaces, or nothing. An override has the visibility <paramref name="inherited"/>, that of what it overrides, and no other.
    /// </summary>
    public static string InsteadOfOverride(IEnumerable<Modifier> modifiers, Visibility inherited)
        => InsteadOf(modifiers.Where(modifier => modifier.Kind.Visibility is { } written
            ? written != inherited
            : ExcludeEachOther(modifier.Kind, ModifierKind.Override, isOnClass: false)));

    /// <summary>
    /// Gets the advice, for an error that a member of <paramref name="type"/> with <paramref name="modifiers"/> has no body or
    /// value, to mark it <c>abstract</c>, or <see langword="null"/> where that cannot be meant: the type is not an
    /// <c>abstract</c> class, or the member is <c>private</c> or <c>final</c>.
    /// </summary>
    public static string? ToMarkAbstract(DeclaredTypeSymbol? type, IReadOnlyList<Modifier> modifiers)
    {
        var excluded = modifiers.Where(static modifier => ExcludeEachOther(modifier.Kind, ModifierKind.Abstract, isOnClass: false)).ToList();
        return type is ClassSymbol { IsAbstract: true } && excluded.TrueForAll(static modifier => modifier.Kind == ModifierKind.Open)
            ? $"be marked 'abstract'{InsteadOf(excluded)}"
            : null;
    }

    /// <summary>
    /// Gets the same advice for <paramref name="property"/>, whose accessors can rule it out too.
    /// </summary>
    public static string? ToMarkAbstract(PropertySymbol property)
        => property.HasCustomAccessor || property.SetterVisibility == Visibility.Private ? null : ToMarkAbstract(property.DeclaringType, property.Modifiers);

    /// <summary>
    /// Gets the advice to remove <paramref name="written"/>, the visibility of the setter of <paramref name="property"/>, or
    /// nothing if another one may be meant: <paramref name="required"/>, that of the setter it overrides, or one that is less
    /// than that of the property. The setter of an override has the right one without a modifier.
    /// </summary>
    public static string RemoveFromSetter(PropertySymbol property, Visibility written, Visibility? required = null)
    {
        var isMeantToBeLess = required is { } inherited
            ? inherited != property.Visibility
            : !property.IsMarkedOverride && written != property.Visibility && written != Visibility.Public && property.Visibility != Visibility.Private;
        return isMeantToBeLess ? "" : $"; remove '{written.Keyword}'";
    }

    /// <summary>
    /// Gets what to remove from the constructor parameter that declares <paramref name="property"/> to make it a plain one.
    /// </summary>
    public static string RemoveFromParameter(PropertySymbol property) => $"{WordsOf(property.Modifiers)} {(property.IsMutable ? "var" : "let")}".TrimStart();

    private static string InsteadOf(IEnumerable<Modifier> replaced)
    {
        var words = WordsOf(replaced);
        return words.Length == 0 ? "" : $" instead of '{words}'";
    }

    private static string WordsOf(IEnumerable<Modifier> modifiers) => string.Join(' ', modifiers.Select(static modifier => modifier.Kind.ToString().ToLowerInvariant()).Distinct());
}

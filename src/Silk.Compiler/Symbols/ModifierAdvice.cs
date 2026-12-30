using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;

namespace Silk.Compiler.Symbols;

/// <summary>
/// Which modifiers of a class or member exclude each other, and what the messages advise to add, replace or remove.
/// </summary>
internal static class ModifierAdvice
{
    /// <summary>Why a member or class of Silk, also one of a library, cannot be overridden or extended.</summary>
    public const string NotOpen = "it is not 'open'";

    public const string MarkedFinal = "it is marked 'final'";

    /// <summary>
    /// Gets whether a declaration can have at most one of the modifiers. Unlike a member, a class can be <c>private</c>
    /// and <c>open</c>.
    /// </summary>
    public static bool ExcludeEachOther(ModifierKind first, ModifierKind second, bool isOnClass)
    {
        return IsExtensibility(first) && IsExtensibility(second) || !isOnClass && (Excludes(first, second) || Excludes(second, first));

        static bool IsExtensibility(ModifierKind kind) => kind is ModifierKind.Open or ModifierKind.Final or ModifierKind.Abstract;

        static bool Excludes(ModifierKind kind, ModifierKind other)
            => (kind, other) is (ModifierKind.Open, ModifierKind.Override or ModifierKind.Private) or (ModifierKind.Abstract, ModifierKind.Private);
    }

    /// <summary>
    /// Gets what follows the advice to mark a class <c>open</c> or <c>abstract</c>: the modifier that this replaces.
    /// </summary>
    public static string InsteadOnClass(ClassSymbol type, ModifierKind added)
        => InsteadOf(type.Declaration.Modifiers.Where(modifier => modifier.Kind != added && ExcludeEachOther(modifier.Kind, added, isOnClass: true)));

    /// <summary>
    /// Gets what follows the advice to mark a member <c>override</c>: the modifiers that this replaces. An override can
    /// have only the inherited visibility.
    /// </summary>
    public static string InsteadOfOverride(IEnumerable<Modifier> modifiers, Visibility inherited)
        => InsteadOf(modifiers.Where(modifier => modifier.Kind.Visibility is { } written
            ? written != inherited
            : ExcludeEachOther(modifier.Kind, ModifierKind.Override, isOnClass: false)));

    /// <summary>
    /// Gets the advice to mark a member without a body or value <c>abstract</c>, or <see langword="null"/> where that
    /// cannot be meant.
    /// </summary>
    public static string? ToMarkAbstract(DeclaredTypeSymbol? type, IReadOnlyList<Modifier> modifiers)
    {
        var excluded = modifiers.Where(static modifier => ExcludeEachOther(modifier.Kind, ModifierKind.Abstract, isOnClass: false)).ToList();
        return type is ClassSymbol { IsAbstract: true } && excluded.TrueForAll(static modifier => modifier.Kind == ModifierKind.Open)
            ? $"be marked 'abstract'{InsteadOf(excluded)}"
            : null;
    }

    /// <summary>Gets the same advice for a property, whose accessors can rule it out too.</summary>
    public static string? ToMarkAbstract(PropertySymbol property)
        => property.HasCustomAccessor || property.SetterVisibility == Visibility.Private ? null : ToMarkAbstract(property.DeclaringType, property.Modifiers);

    /// <summary>
    /// Gets the advice to remove the visibility that a setter has, or nothing if another one may be meant. The setter
    /// of an override has the right one without a modifier.
    /// </summary>
    /// <param name="required">The visibility of the setter that it overrides.</param>
    public static string RemoveFromSetter(PropertySymbol property, Visibility written, Visibility? required = null)
    {
        var isMeantToBeLess = required is { } inherited
            ? inherited != property.Visibility
            : !property.IsMarkedOverride && written != property.Visibility && written != Visibility.Public && property.Visibility != Visibility.Private;
        return isMeantToBeLess ? "" : $"; remove '{written.Keyword}'";
    }

    /// <summary>Gets what to remove from the constructor parameter of a property to make it a plain one.</summary>
    public static string RemoveFromParameter(PropertySymbol property) => $"{WordsOf(property.Modifiers)} {(property.IsMutable ? "var" : "let")}".TrimStart();

    private static string InsteadOf(IEnumerable<Modifier> replaced)
    {
        var words = WordsOf(replaced);
        return words.Length == 0 ? "" : $" instead of '{words}'";
    }

    private static string WordsOf(IEnumerable<Modifier> modifiers) => string.Join(' ', modifiers.Select(static modifier => modifier.Kind.ToString().ToLowerInvariant()).Distinct());
}

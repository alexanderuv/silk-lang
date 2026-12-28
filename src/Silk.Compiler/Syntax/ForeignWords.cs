using System.Collections.Frozen;

namespace Silk.Compiler.Syntax;

/// <summary>
/// The words of C# and Kotlin for what Silk has under another name. They are ordinary names in Silk, so a word only counts where an error is
/// reported anyway and no declaration has its name.
/// </summary>
internal static class ForeignWords
{
    /// <summary>The type of C# for a function that returns nothing, which has no return type in Silk.</summary>
    public const string Void = "void";

    private static readonly FrozenDictionary<string, string> Names = new Dictionary<string, string>
    {
        ["fun"] = "func",
        ["val"] = "let",
        ["using"] = "import",
        [AbandonedDeclaration.ConstructorWord] = "init",
        ["this"] = "self",
        ["base"] = "super",
        ["bool"] = "Bool",
        ["byte"] = "UInt8",
        ["sbyte"] = "Int8",
        ["short"] = "Int16",
        ["ushort"] = "UInt16",
        ["int"] = "Int",
        ["uint"] = "UInt32",
        ["long"] = "Long",
        ["ulong"] = "UInt64",
        ["nint"] = "NInt",
        ["nuint"] = "NUInt",
        ["float"] = "Float",
        ["double"] = "Double",
        ["decimal"] = "Decimal",
        ["char"] = "Char",
        ["string"] = "String",
        ["object"] = "Any",
    }.ToFrozenDictionary();

    /// <summary>
    /// Gets what Silk calls <paramref name="word"/>, a keyword or a type, or <see langword="null"/> if it is no word of another language.
    /// </summary>
    public static string? Find(string word) => Names.GetValueOrDefault(word);

    /// <summary>
    /// Gets the advice to write <paramref name="name"/>, one that <see cref="Find"/> gives.
    /// </summary>
    public static string Advice(string name) => $"Silk calls it '{name}'";
}

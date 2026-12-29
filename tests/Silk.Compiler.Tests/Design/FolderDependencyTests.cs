using System.Collections.Frozen;
using System.Text.RegularExpressions;
using Silk.Compiler.Tests.Helpers;

namespace Silk.Compiler.Tests.Design;

/// <summary>
/// Guards which folder of the compiler may use which. The files directly in <c>src/Silk.Compiler</c> are left out: they
/// put the phases together, or hold what every phase may use.
/// </summary>
public sealed class FolderDependencyTests
{
    /// <summary>
    /// The folders that each folder may use, from the first phase to the last.
    /// </summary>
    private static readonly FrozenDictionary<string, string[]> MayUse = new Dictionary<string, string[]>
    {
        ["Text"] = [],
        ["Diagnostics"] = ["Text"],
        ["Lexer"] = ["Diagnostics", "Text"],
        ["Syntax"] = ["Diagnostics", "Lexer", "Text"],
        ["Symbols"] = ["Diagnostics", "Lexer", "Syntax", "Text"],
        ["References"] = ["Diagnostics", "Symbols"],
        ["Binding"] = ["Diagnostics", "Lexer", "References", "Symbols", "Syntax", "Text"],
        ["Lowering"] = ["Binding", "References", "Symbols", "Syntax"],
        ["Analysis"] = ["Binding", "Diagnostics", "References", "Symbols", "Syntax", "Text"],
        ["Emit"] = ["Binding", "Lowering", "References", "Symbols"],
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>
    /// The files that use a folder which theirs may not use. Nothing may be added.
    /// </summary>
    private static readonly string[] Exceptions =
    [
        // The errors about the flow of a program are found in its lowered code.
        "Analysis/FlowAnalysis.cs uses Lowering",

        // A constant of a .NET library has the same class as one in Silk code, which is in Binding.
        "References/MetadataAttributes.cs uses Binding",
        "References/MetadataConstant.cs uses Binding",
        "References/MetadataField.cs uses Binding",
        "References/ParameterDefault.cs uses Binding",

        // The types and members of Silk code know which .NET ones they inherit from.
        "Symbols/ClassSymbol.cs uses References",
        "Symbols/DeclaredTypeSymbol.cs uses References",
        "Symbols/InterfaceMembers.cs uses References",
        "Symbols/InterfaceSymbol.cs uses References",
        "Symbols/PropertySymbol.cs uses References",
        "Symbols/StructSymbol.cs uses References",
    ];

    [Fact]
    public void Folders_UseOnlyTheFoldersTheyMay()
    {
        var patterns = MayUse.Keys.ToDictionary(static folder => folder, UseOf);
        var forbidden = CompilerSources.Files
            .Where(static file => file.Key.Contains('/'))
            .Select(static file => (Path: file.Key, Folder: FolderOf(file.Key), Code: Regex.Replace(file.Value, "//.*", "")))
            .SelectMany(file => MayUse.Keys
                .Except([file.Folder, .. MayUse[file.Folder]])
                .Where(folder => patterns[folder].IsMatch(file.Code))
                .Select(folder => $"{file.Path} uses {folder}"))
            .ToList();

        var added = forbidden.Except(Exceptions).ToList();
        Assert.True(added.Count == 0, $"These files may not use these folders, so move the code to where it belongs: {string.Join(", ", added)}.");
        var gone = Exceptions.Except(forbidden).ToList();
        Assert.True(gone.Count == 0, $"These exceptions are no longer needed, so delete them from {nameof(Exceptions)}: {string.Join(", ", gone)}.");
    }

    /// <summary>
    /// The test above finds a folder by its namespace, and has a row for each.
    /// </summary>
    [Fact]
    public void EveryFile_HasTheNamespaceOfItsFolder()
        => Assert.All(CompilerSources.Files.Where(static file => file.Key.Contains('/')), static file =>
        {
            Assert.Contains(FolderOf(file.Key), MayUse.Keys);
            Assert.Matches($@"(?m)^namespace Silk\.Compiler\.{FolderOf(file.Key)}[.;]", file.Value);
        });

    private static string FolderOf(string path) => path[..path.IndexOf('/')];

    /// <summary>
    /// Matches the namespace of <paramref name="folder"/>, which a <c>using</c> has, and the short form that needs none, such as
    /// <c>Lexer.Token</c>. That form counts only with a name that the namespace has, since a property may be called like a folder.
    /// </summary>
    private static Regex UseOf(string folder)
    {
        var prefix = $"Silk.Compiler.{folder}.";
        var names = typeof(Compilation).Assembly.GetTypes()
            .Select(static type => $"{type.Namespace}.{type.Name}")
            .Where(name => name.StartsWith(prefix, StringComparison.Ordinal))
            .Select(name => name[prefix.Length..].Split('.', '`')[0])
            .Distinct();
        return new Regex($@"\bSilk\.Compiler\.{folder}\b|(?<![\w.]){folder}\.({string.Join('|', names)})\b");
    }
}

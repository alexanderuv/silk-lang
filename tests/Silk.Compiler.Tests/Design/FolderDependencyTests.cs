using System.Collections.Frozen;
using System.Reflection;
using Silk.Compiler.Tests.Helpers;

namespace Silk.Compiler.Tests.Design;

/// <summary>
/// Guards which folder of the compiler may use which. The files directly in <c>src/Silk.Compiler</c> are left out: they
/// put the phases together, or hold what every phase may use.
/// </summary>
/// <remarks>
/// What a type uses is read from the compiled code, because the source needs no <c>using</c> to go from a bound node to its
/// syntax. Only a constant of another folder goes unseen, since the C# compiler puts its value in its place.
/// </remarks>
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
        ["References"] = ["Diagnostics", "Symbols", "Text"],
        ["Binding"] = ["Diagnostics", "Lexer", "References", "Symbols", "Syntax", "Text"],
        ["Lowering"] = ["Binding", "References", "Symbols", "Syntax", "Text"],
        ["Analysis"] = ["Binding", "Diagnostics", "Lexer", "References", "Symbols", "Syntax", "Text"],
        ["Emit"] = ["Binding", "Lowering", "References", "Symbols"],
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>
    /// The types that use a folder which theirs may not use. Nothing may be added.
    /// </summary>
    private static readonly string[] Exceptions =
    [
        // The errors about the flow of a program are found in its lowered code.
        "Analysis/FlowAnalysis uses Lowering",

        // A constructor without syntax is one that the compiler adds.
        "Emit/EmittedDeclaredType uses Syntax",

        // A constant of a .NET library has the same class as one in Silk code, which is in Binding.
        "References/MetadataAttributes uses Binding",
        "References/MetadataConstant uses Binding",
        "References/MetadataField uses Binding",
        "References/MetadataMethod uses Binding",
        "References/ParameterDefault uses Binding",

        // The types and members of Silk code know which .NET ones they inherit from.
        "Symbols/ClassSymbol uses References",
        "Symbols/DeclaredTypeSymbol uses References",
        "Symbols/InterfaceMembers uses References",
        "Symbols/InterfaceSymbol uses References",
        "Symbols/StructSymbol uses References",
    ];

    [Fact]
    public void Folders_UseOnlyTheFoldersTheyMay()
    {
        var types = typeof(Compilation).Assembly.GetTypes().Where(static type => FolderOf(type) is not null).ToList();
        var unknown = types.Select(FolderOf).Distinct().Where(static folder => !MayUse.ContainsKey(folder!)).ToList();
        Assert.True(unknown.Count == 0, $"Add a row to {nameof(MayUse)} with what each of these folders may use: {string.Join(", ", unknown)}.");

        var forbidden = types
            .SelectMany(static type => TypesUsedBy(type)
                .Select(FolderOf)
                .Where(folder => folder is not null && folder != FolderOf(type) && !MayUse[FolderOf(type)!].Contains(folder))
                .Select(folder => $"{FolderOf(type)}/{Outermost(type).Name} uses {folder}"))
            .Distinct()
            .ToList();

        var added = forbidden.Except(Exceptions).ToList();
        Assert.True(added.Count == 0, $"These types may not use these folders, so move the code to where it belongs: {string.Join(", ", added)}.");
        var gone = Exceptions.Except(forbidden).ToList();
        Assert.True(gone.Count == 0, $"These exceptions are no longer needed, so delete them from {nameof(Exceptions)}: {string.Join(", ", gone)}.");
    }

    /// <summary>
    /// The guards of the design find the folder of a type by its namespace.
    /// </summary>
    [Fact]
    public void EveryFile_HasTheNamespaceOfItsFolder()
        => Assert.All(CompilerSources.Files.Where(static file => file.Key.Contains('/')), static file =>
            Assert.Matches($@"(?m)^namespace Silk\.Compiler\.{file.Key[..file.Key.IndexOf('/')]}[.;]", file.Value));

    /// <summary>
    /// The folder of <paramref name="type"/>, or <see langword="null"/> when it is not in a folder of the compiler.
    /// </summary>
    private static string? FolderOf(Type type)
        => type.Assembly == typeof(Compilation).Assembly && type.Namespace?.Split('.') is ["Silk", "Compiler", var folder, ..] ? folder : null;

    private static Type Outermost(Type type) => type.DeclaringType is { } around ? Outermost(around) : type;

    /// <summary>
    /// Every type that the declaration of <paramref name="type"/> or its code uses, also when the source does not name it. What a
    /// method that it calls takes is left out, since an optional parameter is not in the source at all.
    /// </summary>
    private static IEnumerable<Type> TypesUsedBy(Type type)
    {
        var members = type.GetMembers(Instruction.Declared).Where(static member => member is not Type).ToList();
        return new[] { type.BaseType }.OfType<Type>()
            .Concat(type.GetInterfaces())
            .Concat(members.SelectMany(TypesOf))
            .Concat(members.OfType<MethodBase>().SelectMany(static method => method.GetParameters()).Select(static parameter => parameter.ParameterType))
            .Concat(Instruction.In(type).SelectMany(static instruction => TypesOf(instruction.Operand)))
            .SelectMany(PartsOf);
    }

    /// <summary>
    /// The types that code gets to see when it uses <paramref name="member"/>.
    /// </summary>
    private static IEnumerable<Type> TypesOf(MemberInfo member) => member switch
    {
        Type type => [type],
        FieldInfo field => [field.DeclaringType!, field.FieldType],
        MethodInfo method => [method.DeclaringType!, method.ReturnType, .. method.GetGenericArguments()],
        _ => member.DeclaringType is { } declaring ? [declaring] : [],
    };

    /// <summary>
    /// The types that <paramref name="type"/> is made of: an array has that of its elements, and a generic type its arguments.
    /// </summary>
    private static IEnumerable<Type> PartsOf(Type type)
        => type.HasElementType ? PartsOf(type.GetElementType()!) : type.GetGenericArguments().SelectMany(PartsOf).Prepend(type);
}

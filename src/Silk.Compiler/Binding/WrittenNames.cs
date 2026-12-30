using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.MemberNames;

namespace Silk.Compiler.Binding;

/// <summary>
/// The names of types in messages, as the program writes them or as the user can write them in a certain place. A message that only says
/// what a type is uses <see cref="TypeNames"/>.
/// </summary>
internal static class WrittenNames
{
    /// <summary>Gets a type as the program writes it. A name without type arguments has no spaces or backticks.</summary>
    public static string AsWritten(TypeSyntax type, SourceText source) => type switch
    {
        SimpleTypeSyntax { TypeArguments: null, Name.Value: string name } => name,
        QualifiedTypeSyntax qualified => $"{AsWritten(qualified.Left, source)}.{AsWritten(qualified.Right, source)}",
        _ => source.GetText(type.Span),
    };

    /// <summary>
    /// Gets the name that <see cref="NameIn"/> gives, with each keyword in backticks.
    /// </summary>
    public static string InCode(ProgramTypes types, TypeSymbol type, Scope scope) => TokenSpelling.InCode(NameIn(types, type, scope));

    /// <summary>
    /// Gets the shortest name that code in <paramref name="scope"/> can write for <paramref name="type"/>, such as <c>A</c>,
    /// <c>Outer.A</c>, an alias or the full name.
    /// </summary>
    public static string NameIn(ProgramTypes types, TypeSymbol type, Scope scope)
        => FindNameIn(types, type, scope) ?? TypeNames.FullNameOf(type);

    /// <summary>
    /// Finds the name that <see cref="NameIn"/> gives, or returns <see langword="null"/> if the code in
    /// <paramref name="scope"/> cannot use <paramref name="type"/>.
    /// </summary>
    /// <param name="types">The types of the program, and what the names of types mean.</param>
    /// <param name="type">The type.</param>
    /// <param name="scope">The scope that the name is written in.</param>
    /// <param name="isHidden">
    /// Gets whether something else has a simple name where the name is written, or <see langword="null"/> where only a type can be meant.
    /// </param>
    public static string? FindNameIn(ProgramTypes types, TypeSymbol type, Scope scope, Func<string, bool>? isHidden = null)
    {
        switch (type)
        {
            case ArrayTypeSymbol array:
                return FindNameIn(types, array.ElementType, scope, isHidden) is { } element ? array.NameOf(element) : null;
            case NullableTypeSymbol nullable:
                return FindNameIn(types, nullable.UnderlyingType, scope, isHidden) is { } underlying ? nullable.NameOf(underlying) : null;
        }

        if (LeadsTo(types, [type.Name], type, scope, isHidden))
            return type.Name;

        var names = TypeNames.FullNameOf(type).Split('.');
        for (var first = names.Length - 1; first >= 0; first--)
        {
            string[] shorter = names[first..];
            if (LeadsTo(types, shorter, type, scope, isHidden))
                return string.Join('.', shorter);

            // The type, or one around it, may be imported under another name.
            var imported = string.Join('.', names[..(first + 1)]);
            foreach (var alias in types.ImportedNamesOf(imported))
            {
                shorter[0] = alias;
                if (LeadsTo(types, shorter, type, scope, isHidden))
                    return string.Join('.', shorter);
            }
        }

        return null;
    }

    /// <summary>
    /// Gets whether <paramref name="names"/>, separated by dots, mean <paramref name="type"/>. The other parameters are those of
    /// <see cref="FindNameIn"/>.
    /// </summary>
    public static bool LeadsTo(ProgramTypes types, string[] names, TypeSymbol type, Scope scope, Func<string, bool>? isHidden)
        => isHidden?.Invoke(names[0]) is not true
            && types.FindTypeByName(names, types.LookUpType(names[0], scope), scope) is var (found, next)
            && next == names.Length
            && found is [.., { Type: var named }]
            && named == type;

    /// <summary>
    /// Gets <paramref name="type"/> as code in <paramref name="scope"/> can write it, or <see langword="null"/> if it cannot, as with an array.
    /// </summary>
    public static string? FindInCode(ProgramTypes types, TypeSymbol type, Scope scope)
        => type.NonNullable is not ArrayTypeSymbol && FindNameIn(types, type, scope) is { } name ? TokenSpelling.InCode(name) : null;

    /// <summary>
    /// Gets the parameters of <paramref name="member"/>, a method, or the type of a property, as code in the body of
    /// <paramref name="type"/>, one of <paramref name="types"/>, declares them.
    /// </summary>
    public static string ParametersOrTypeInCode(ProgramTypes types, MemberSymbol member, DeclaredTypeSymbol type)
    {
        var scope = types.BodyOf(type);
        return member is FunctionSymbol method
            ? $"({string.Join(", ", method.Parameters.Select(p => $"{VarargPrefix(p)}{TokenSpelling.InCode(p.Name)}: {ReferencePrefix(p)}{InCode(types, p.Type, scope)}"))})"
            : $": {InCode(types, member.Type, scope)}";
    }
}

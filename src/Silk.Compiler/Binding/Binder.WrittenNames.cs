using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// The names of types in the code that a message shows for the user to write, as the place where that goes can write them. A message that
/// only says what a type is uses <see cref="TypeNames"/>.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Gets <paramref name="type"/> as <see cref="NameIn"/> does, with each keyword in backticks.
    /// </summary>
    private string InCode(TypeSymbol type, Scope scope, BindingContext? expression = null) => TokenSpelling.InCode(NameIn(type, scope, expression));

    /// <summary>
    /// Gets the shortest name that code in <paramref name="scope"/> can write for <paramref name="type"/>, such as <c>A</c>,
    /// <c>Outer.A</c>, an alias or the full name.
    /// </summary>
    private string NameIn(TypeSymbol type, Scope scope, BindingContext? expression = null)
        => FindNameIn(type, scope, expression) ?? TypeNames.FullNameOf(type);

    /// <summary>
    /// Finds the name that <see cref="NameIn"/> gives, or returns <see langword="null"/> if the code in
    /// <paramref name="scope"/> cannot use <paramref name="type"/>.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="scope">The scope that the name is written in.</param>
    /// <param name="expression">
    /// The context of the expression that the name is in, before a dot, where a variable, parameter or property can hide it, or
    /// <see langword="null"/> where only a type can be meant.
    /// </param>
    private string? FindNameIn(TypeSymbol type, Scope scope, BindingContext? expression = null)
    {
        switch (type)
        {
            case ArrayTypeSymbol array:
                return FindNameIn(array.ElementType, scope, expression) is { } element ? array.NameOf(element) : null;
            case NullableTypeSymbol nullable:
                return FindNameIn(nullable.UnderlyingType, scope, expression) is { } underlying ? nullable.NameOf(underlying) : null;
        }

        if (LeadsTo([type.Name], type, scope, expression))
            return type.Name;

        var names = TypeNames.FullNameOf(type).Split('.');
        for (var first = names.Length - 1; first >= 0; first--)
        {
            string[] shorter = names[first..];
            if (LeadsTo(shorter, type, scope, expression))
                return string.Join('.', shorter);

            // The type, or one around it, may be imported under another name.
            var imported = string.Join('.', names[..(first + 1)]);
            foreach (var (alias, _) in _importedTypes.Where(import => import.Value.Any.FullName == imported).ToList())
            {
                shorter[0] = alias;
                if (LeadsTo(shorter, type, scope, expression))
                    return string.Join('.', shorter);
            }
        }

        return null;
    }

    /// <summary>
    /// Gets whether <paramref name="names"/>, separated by dots, mean <paramref name="type"/>. The other parameters are those of
    /// <see cref="FindNameIn"/>.
    /// </summary>
    private bool LeadsTo(string[] names, TypeSymbol type, Scope scope, BindingContext? expression)
        => (expression is null || LookUpName(names[0], expression) is not (VariableSymbol or ParameterSymbol or ValueMemberSymbol))
            && FindTypeByName(names, LookUpType(names[0], scope), scope) is var (found, next)
            && next == names.Length
            && found is [.., { Type: var named }]
            && named == type;

    /// <summary>
    /// Finds the name that leads to <paramref name="type"/> before a dot in the expression at <paramref name="context"/>, or returns
    /// <see langword="null"/> if none does. An array has the members of <c>System.Array</c>.
    /// </summary>
    private string? FindNameBeforeDot(NamedType type, BindingContext context)
        => FindNameIn(type is { Type: ArrayTypeSymbol, Definition: { } definition } ? NamedTypeOf(definition).Type : type.Type, context.Scope, context);

    /// <summary>
    /// Gets the scope that a type at <paramref name="span"/> is looked up in: that of the body of the innermost type around it.
    /// </summary>
    private Scope TypeScopeAt(TextSpan span)
        => BodyScopeOf(_typesInOrder.FindLast(type => type.Declaration.OpenBrace is { Span.End: var start } && start <= span.Start && span.End <= type.Declaration.Span.End));

    /// <summary>
    /// Gets the parameters of <paramref name="member"/>, a method, or the type of a property, as code in the body of
    /// <paramref name="type"/> declares them.
    /// </summary>
    private string ParametersOrTypeInCode(ValueSymbol member, DeclaredTypeSymbol type)
    {
        var scope = _bodyScopes[type];
        return member is FunctionSymbol method
            ? $"({string.Join(", ", method.Parameters.Select(p => $"{VarargPrefix(p)}{TokenSpelling.InCode(p.Name)}: {ReferencePrefix(p)}{InCode(p.Type, scope)}"))})"
            : $": {InCode(TypeOf(member), scope)}";
    }
}

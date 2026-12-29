using Silk.Compiler.Lexer;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Binding;

/// <summary>
/// Looks up names that stand alone in code: the value, function, type or namespace that one means there. It answers and reports nothing, so
/// it can be asked anywhere, also where code is only tried out.
/// </summary>
/// <param name="types">The types of the program, and the names of types.</param>
/// <param name="unknown">The members that are not known because of an error.</param>
/// <param name="members">The members of the types.</param>
/// <param name="core">The .NET types of the program's references.</param>
/// <param name="topLevelScope">The scope of the program outside of its types.</param>
internal sealed class NamesInScope(ProgramTypes types, UnknownMembers unknown, MembersOfTypes members, CoreTypes core, TopLevelScope topLevelScope)
{
    /// <summary>The name that means the backing field in an accessor.</summary>
    public const string FieldName = "field";

    /// <summary>
    /// Looks up the value that <paramref name="syntax"/> names, as <see cref="LookUpName"/> does. In an accessor, <c>field</c> is the backing
    /// field of the property, unless a local or parameter is declared with that name.
    /// </summary>
    public MemberLookup LookUpValue(IdentifierExpression syntax, BindingContext context)
        => context.Function is AccessorSymbol { Property: var property } && IsFieldKeyword(syntax.Identifier) && LookUpLocal(syntax.Name, context.Scope) is null
            ? new MemberLookup.Found(property.BackingField)
            : LookUpName(syntax.Name, context);

    /// <summary>
    /// Looks up the value <paramref name="name"/> in the levels around the code, innermost first: a local or parameter, a member of
    /// the type that the code is in, its own or an inherited one, and what the top level declares. A nested type cannot use the members of
    /// the types around it by their names alone, so the search passes over them. If nothing else has the name, one of them is what the
    /// program means, and the answer is unknown if that one failed.
    /// </summary>
    public MemberLookup LookUpName(string name, BindingContext context)
    {
        if (LookUpLocal(name, context.Scope) is { } local)
            return ValueOf(local);
        if (context.EnclosingType is { } type && members.LookUpMember(type, name, isStatic: context.RunsBeforeObject, context.Scope) is not MemberLookup.Missing and var member)
            return member;

        var outside = topLevelScope.LookupValue(name);
        if (outside is null && unknown.HasFailedAround(context.EnclosingType, name) && FindTypeOrNamespace(name, context.Scope) is null)
            return new MemberLookup.Unknown();

        return (outside is not null ? ValueOf(outside) : new MemberLookup.Missing(new MissingMember.NotFound()))
            with { MayBeHidden = unknown.MayHide(name, context) };

        static MemberLookup ValueOf(ValueSymbol value)
            => value is VariableSymbol { IsOfFailedDeclaration: true } ? new MemberLookup.Unknown() : new MemberLookup.Found(value);
    }

    /// <summary>
    /// Gets the local or parameter <paramref name="name"/> of the function that <paramref name="scope"/> is
    /// in, or <see langword="null"/> if it has none.
    /// </summary>
    private static ValueSymbol? LookUpLocal(string name, Scope scope)
    {
        for (var inner = scope; inner is BlockScope or FunctionScope; inner = inner.Parent)
        {
            if (inner.LookupLocalValueCandidates(name) is [var local, ..])
                return local;
        }

        return null;
    }

    /// <summary>
    /// Gets the lookup levels of the functions <paramref name="name"/> refers to, innermost
    /// first: the methods of the type that the code is in, those that it inherits from each class that it
    /// extends, from its interfaces and from <c>Any</c>, the program's top-level functions, and then the built-ins, without the
    /// levels that have none.
    /// </summary>
    /// <remarks>
    /// A local variable, parameter or property of the name is not a candidate, since no value can be
    /// called yet, so it hides no function: a level hides an outer one only through a
    /// candidate the call fits.
    /// </remarks>
    public List<FunctionLevel> LookupFunctionLevels(string name, BindingContext context)
    {
        List<FunctionLevel> levels = [];
        if (context.EnclosingType is { } type)
        {
            var own = FunctionsOf(types.MembersOf(type)).ToLookup(type.IsMethodOfAny);
            levels.Add(new(new(LookupLevel.Member), own[false].Where(static method => !MembersOfTypes.IsAtLevelOfOverridden(method))));

            // The first level is that of the type itself, and the last that of `Any`, whose methods are those
            // that the scope has, unless a .NET class has them already.
            var inherited = members.MethodsOf(NamedType.Of(type, core), name, isStatic: false, context.Scope);
            for (var i = 1; i < inherited.Count - 1; i++)
                levels.Add(new(new(LookupLevel.Inherited, i), inherited[i]));
            if (type is not ClassSymbol { DotNetBaseClass: not null })
                levels.Add(new(new(LookupLevel.Inherited, inherited.Count), own[true].Any() ? inherited[^1] : []));
        }

        levels.Add(new(new(LookupLevel.Program), FunctionsOf(topLevelScope)));
        levels.Add(new(new(LookupLevel.BuiltIn), FunctionsOf(topLevelScope.BuiltIns)));
        return levels.FindAll(static level => level.Functions.Any());

        IEnumerable<FunctionSymbol> FunctionsOf(Scope scope) => scope.LookupLocalValueCandidates(name).OfType<FunctionSymbol>();
    }

    /// <summary>
    /// Finds a type, or else the namespace, that the simple name <paramref name="name"/> refers to.
    /// </summary>
    public Meaning? FindTypeOrNamespace(string name, Scope scope)
        => types.LookUpType(name, scope)?.Types[0] ?? (types.HasNamespace(name) ? new NamespaceMeaning(name) : (Meaning?)null);

    /// <summary>
    /// Gets whether <paramref name="token"/>, a name in an accessor, is the keyword <c>field</c>, also as
    /// <c>$field</c> in a string. In backticks it is an ordinary name.
    /// </summary>
    public static bool IsFieldKeyword(Token token)
        => token.Kind == TokenKind.FieldKeyword || token is { Kind: TokenKind.InterpolatedIdentifier, Value: FieldName };
}

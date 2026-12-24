using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Lowering;

/// <summary>
/// The bodies of the generated methods that Silk code could express: the text form and <c>Copy</c> of a struct,
/// and the methods of a class or interface that implement interface members by calling the ones that .NET would not find. They
/// are lowered and emitted like the methods that the program declares.
/// </summary>
internal static class GeneratedMethods
{
    /// <summary>
    /// Creates the methods of <paramref name="type"/>, without <c>ToString</c> if the program declares it.
    /// </summary>
    public static IEnumerable<BoundFunction> Of(StructSymbol type)
    {
        if (type.ToStringMethod.IsGenerated)
            yield return CreateToString(type);
        yield return CreateCopy(type);
    }

    /// <summary>
    /// Creates <c>ToString</c>, which returns <c>"Point(X=$X, Y=$Y)"</c> (rule 3.12.2), with what the
    /// getters return. It is erroneous, as such a template is, if the type of a property is.
    /// </summary>
    private static BoundFunction CreateToString(StructSymbol type)
    {
        var syntax = type.Declaration;
        List<BoundExpression> parts = [];
        var before = $"{type.Name}(";
        PropertySymbol[] properties = [.. type.StoredProperties];
        foreach (var property in properties)
        {
            parts.Add(Text($"{before}{property.Name}="));
            parts.Add(property.Getter.IsGenerated ? Read(property, type) : new BoundCallExpression(syntax, property.Getter, [], receiver: Self(type)));
            before = ", ";
        }

        parts.Add(Text(properties.Length == 0 ? $"{before})" : ")"));
        BoundExpression text = properties.Any(static property => property.Type == TypeSymbol.Error)
            ? new BoundErrorExpression(syntax)
            : new BoundStringTemplateExpression(syntax, parts);
        return Create(type.ToStringMethod, syntax, text, defaults: []);

        BoundLiteralExpression Text(string text) => new(syntax, ConstantValue.Create(text));
    }

    /// <summary>
    /// Creates <c>Copy</c> (rule 4.4.8). The fields of a <c>let</c> can be assigned only in a
    /// constructor, so one that starts from <c>self</c> creates the copy. Without a property to
    /// replace, a copy is just <c>self</c>.
    /// </summary>
    private static BoundFunction CreateCopy(StructSymbol type)
    {
        var syntax = type.Declaration;
        var method = type.CopyMethod;
        BoundExpression copy = Self(type);
        if (type.CopyConstructor is { } constructor)
        {
            copy = new BoundCallExpression(
                syntax, constructor, [copy, .. method.Parameters.Select(parameter => new BoundParameterExpression(syntax, parameter))]);
        }

        return Create(method, syntax, copy, [.. type.ReplaceableProperties.Select(property => Read(property, type))]);
    }

    /// <summary>
    /// Creates a method for each of the <see cref="DeclaredTypeSymbol.Bridges"/> of <paramref name="type"/>, a class or an
    /// interface, which calls the member that implements the one of the interface (runtime semantics 10.13). In an interface
    /// it runs the override itself, and has no body if that has none.
    /// </summary>
    public static IEnumerable<BoundFunction> Bridges(DeclaredTypeSymbol type)
    {
        var syntax = type.Declaration;
        var isInterface = type is InterfaceSymbol;
        foreach (var (member, implementation) in type.Bridges)
        {
            // The full name of the interface tells apart those of two that have the same name.
            var method = new MethodSymbol(
                type,
                $"{member.EnclosingType?.FullName}.{member.Name}",
                [.. member.Parameters.Select(static (parameter, i) => new ParameterSymbol(parameter.Name, parameter.Type, i))],
                member.ReturnType,
                visibility: Visibility.Private)
            {
                ExplicitlyImplemented = member,
                IsAbstract = isInterface && implementation is MethodSymbol { IsAbstract: true } or AccessorSymbol { Property.IsAbstract: true },
            };
            var defaults = new BoundExpression?[method.Parameters.Count];
            if (method.IsAbstract)
            {
                yield return new BoundFunction(method, method.Parameters, body: null, defaults, new ConstantValue?[defaults.Length]);
                continue;
            }

            BoundExpression call = new BoundCallExpression(
                syntax,
                implementation,
                [.. method.Parameters.Select(parameter => new BoundParameterExpression(syntax, parameter))],
                receiver: new BoundSelfExpression(syntax, type, isMutable: false) { SuperType = isInterface ? type : null });
            if (call.Type != method.ReturnType)
                call = new BoundConversionExpression(call, method.ReturnType);
            yield return Create(method, syntax, call, defaults);
        }
    }

    private static BoundFunction Create(MethodSymbol method, SyntaxNode syntax, BoundExpression result, IReadOnlyList<BoundExpression?> defaults)
        => new(
            method,
            method.Parameters,
            new BoundBlockStatement(syntax, [new BoundExpressionStatement(syntax, new BoundReturnExpression(syntax, result))]),
            defaults,
            new ConstantValue?[defaults.Count]);

    /// <summary>
    /// Reads the backing field of <paramref name="property"/> of <c>self</c>, a <paramref name="type"/>.
    /// </summary>
    private static BoundFieldExpression Read(PropertySymbol property, StructSymbol type)
        => new(type.Declaration, property.BackingField, Self(type));

    private static BoundSelfExpression Self(StructSymbol type) => new(type.Declaration, type, isMutable: false);
}

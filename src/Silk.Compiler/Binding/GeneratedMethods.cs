using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// The bodies of the generated methods that Silk code could express: the text form and <c>Copy</c> of a struct,
/// and the methods of a type that implement interface members by calling the ones that .NET would not find. They
/// are lowered and emitted like the methods that the program declares.
/// </summary>
internal static class GeneratedMethods
{
    /// <summary>
    /// Creates the generated methods of <paramref name="types"/>, those of the structs first.
    /// </summary>
    public static IReadOnlyList<BoundFunction> Create(IReadOnlyList<BoundDeclaredType> types)
        => [.. types.Select(static type => type.Symbol).OfType<StructSymbol>().SelectMany(Of), .. types.SelectMany(static type => Bridges(type.Symbol))];

    /// <summary>
    /// Creates the methods of <paramref name="type"/>, without <c>ToString</c> if the program declares it.
    /// </summary>
    private static IEnumerable<BoundFunction> Of(StructSymbol type)
    {
        if (type.ToStringMethod.IsGenerated)
            yield return CreateToString(type);
        yield return CreateCopy(type);
    }

    /// <summary>
    /// Creates <c>ToString</c>, which returns <c>"Point(X=$X, Y=$Y)"</c>, with what the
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
            ? new BoundErrorExpression(syntax: null)
            : new BoundStringTemplateExpression(syntax, parts);
        return Create(type.ToStringMethod, syntax, text, defaults: []);

        BoundLiteralExpression Text(string text) => new(syntax, ConstantValue.Create(text));
    }

    /// <summary>
    /// Creates <c>Copy</c>. The fields of a <c>let</c> can be assigned only in a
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
    /// Creates a method for each of the <see cref="DeclaredTypeSymbol.Bridges"/> of <paramref name="type"/>, which calls the
    /// member that implements the one of the interface. In an interface it runs the override
    /// itself, and has no body if that has none. One in a class that keeps the default of an interface runs that. The
    /// <see cref="DeclaredTypeSymbol.Forwarders"/> come first. After them are the abstract methods and accessors of the
    /// <see cref="ClassSymbol.LeftOutMembers"/> of a class, and the methods for its <see cref="ClassSymbol.LeftOutBridges"/>
    /// and <see cref="ClassSymbol.SlotBridges"/>.
    /// </summary>
    private static IEnumerable<BoundFunction> Bridges(DeclaredTypeSymbol type)
    {
        var isInterface = type is InterfaceSymbol;
        foreach (var (method, implementation) in type.Forwarders)
            yield return CreateCall(method, implementation, isInterface ? type : null);
        foreach (var (member, implementation) in type.Bridges)
        {
            var method = MethodSymbol.CreateBridge(type, member, implementation);
            yield return method.IsAbstract ? WithoutBody(method) : CreateCall(method, implementation, SuperFor(type, implementation));
        }

        if (type is not ClassSymbol @class)
            yield break;

        foreach (var member in @class.LeftOutMembers)
        {
            IEnumerable<FunctionSymbol?> methods = member is PropertySymbol property ? [property.Getter, property.Setter] : [(MethodSymbol)member];
            foreach (var method in methods.OfType<FunctionSymbol>())
                yield return WithoutBody(method);
        }

        foreach (var (member, implementation) in @class.LeftOutBridges)
        {
            // One that leads to a member of a base class itself runs that again, instead of what a class between has for it.
            var super = member == implementation ? type : SuperFor(type, implementation);
            yield return CreateCall(MethodSymbol.CreateLeftOutBridge(@class, member, implementation), implementation, super);
        }

        foreach (var (overridden, overriding) in @class.SlotBridges)
            yield return CreateCall(MethodSymbol.CreateSlotBridge(@class, overridden, overriding), overriding, super: null);
    }

    /// <summary>
    /// Gets the type whose <c>super</c> a bridge of <paramref name="type"/> calls <paramref name="implementation"/> on, or
    /// <see langword="null"/> if it calls that on the object: a member of an interface would run what implements it.
    /// </summary>
    private static DeclaredTypeSymbol? SuperFor(DeclaredTypeSymbol type, FunctionSymbol implementation)
        => type is InterfaceSymbol || implementation is { IsVirtual: true, ContainingType.IsInterface: true } ? type : null;

    private static BoundFunction WithoutBody(FunctionSymbol method)
        => new(method, method.Parameters, body: null, NoDefaults(method), new ConstantValue?[method.Parameters.Count]);

    /// <summary>
    /// Creates <paramref name="method"/> with a call of <paramref name="implementation"/>, which has the same parameters. It
    /// is one on <c>super</c> if there is a <paramref name="super"/>.
    /// </summary>
    private static BoundFunction CreateCall(MethodSymbol method, FunctionSymbol implementation, TypeSymbol? super)
    {
        var type = method.DeclaringType;
        var syntax = type.Declaration;
        BoundExpression call = new BoundCallExpression(
            syntax,
            implementation,
            [.. method.Parameters.Select(parameter => new BoundParameterExpression(syntax, parameter))],
            receiver: new BoundSelfExpression(syntax, type, isMutable: false) { SuperType = super });
        if (call.Type != method.ReturnType)
            call = new BoundConversionExpression(call, method.ReturnType);
        return Create(method, syntax, call, NoDefaults(method));
    }

    private static BoundExpression?[] NoDefaults(FunctionSymbol method) => new BoundExpression?[method.Parameters.Count];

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

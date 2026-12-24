using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// Why a member of the program cannot override or implement one of .NET that a call may well be able to use: Silk cannot
/// declare such a member yet (rule 10.5.4). Each reason follows the word <c>because</c> in an error.
/// </summary>
internal static class UndeclarableMember
{
    /// <summary>The reason for an event.</summary>
    public const string Event = "Silk cannot declare events yet";

    /// <summary>The reason for an indexer.</summary>
    public const string Indexer = "Silk cannot declare indexers yet";

    /// <summary>The reason for a member that no type can override, whatever Silk can declare.</summary>
    public const string NotVirtual = "it is not virtual in .NET";

    /// <summary>The reason for a <c>static abstract</c> or <c>static virtual</c> member.</summary>
    public const string StaticAbstract = "Silk cannot declare static abstract members yet";

    /// <summary>
    /// Finds the reason for <paramref name="method"/>, a method or an accessor. A reason about what it is comes before one
    /// about the types in its signature.
    /// </summary>
    /// <returns>The reason, or <see langword="null"/> if a method of the program can have the signature.</returns>
    public static string? FindObstacle(MetadataMethod method)
    {
        if (method.IsStatic)
            return StaticAbstract;
        if (method is { DeclaringType.IsInterface: true, IsVirtual: false })
            return NotVirtual;
        if (method.Arity > 0)
            return "Silk cannot declare generic methods yet";
        if (method.IsInitOnly)
            return "Silk cannot declare 'init' setters yet";
        if (method.Parameters.Select(KeywordOf).FirstOrDefault(static keyword => keyword is not null) is { } keyword)
            return $"Silk cannot declare '{keyword}' parameters yet";
        if (method.DeclaringType.Arity > 0)
            return $"'{method.DeclaringType.Name}' is generic, which is not yet supported";
        if (Describe(method.Obstacle) is { } reason)
            return reason;

        return method.MayReturnNull
            || HasNullableElements(method.ReturnType)
            || method.Parameters.Any(parameter => HasNullableElements(parameter.Type) || method.AcceptsNull(parameter))
                ? Describe(MemberObstacle.NullableValues)
                : null;

        static string? KeywordOf(ParameterSymbol parameter) => parameter switch
        {
            { ReferenceKind: ReferenceKind.Ref } => "ref",
            { ReferenceKind: ReferenceKind.Out } => "out",
            { ReferenceKind: ReferenceKind.In } => "in",
            { IsVararg: true } => "params",
            _ => null,
        };
    }

    /// <summary>
    /// Gets the reason that <paramref name="obstacle"/>, which keeps programs from using a member, is for declaring one like
    /// it, or <see langword="null"/> if it is none.
    /// </summary>
    public static string? Describe(MemberObstacle? obstacle)
    {
        return obstacle?.Kind switch
        {
            null => null,
            MemberObstacleKind.NeedsReference => $"it needs the type '{obstacle.Text}' of the assembly '{obstacle.Assembly}', which is not referenced",
            MemberObstacleKind.NeedsOtherVersion => $"it needs the type '{obstacle.Text}', which the referenced version of the assembly '{obstacle.Assembly}' does not have",
            _ when obstacle == MemberObstacle.GenericTypes => SignatureHas("a generic type"),
            _ when obstacle == MemberObstacle.NullableValues => SignatureHas("a nullable type"),
            _ when obstacle == MemberObstacle.RefStructs => SignatureHas("a 'ref struct' type"),
            _ when obstacle == MemberObstacle.Delegates => SignatureHas("a delegate type"),
            _ when obstacle == MemberObstacle.RefReturns => "Silk cannot declare 'ref' returns yet",
            _ => obstacle.Text,
        };

        static string SignatureHas(string type) => $"its signature has {type}, which is not yet supported";
    }

    private static bool HasNullableElements(TypeSymbol type)
        => type is ArrayTypeSymbol array && (array.ElementNullability == ElementNullability.Nullable || HasNullableElements(array.ElementType));
}

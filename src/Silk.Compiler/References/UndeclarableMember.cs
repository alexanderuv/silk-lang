using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// Why a member of the program cannot override or implement one of .NET, although a call may be able to use it. Each
/// reason follows the word <c>because</c> in an error.
/// </summary>
internal static class UndeclarableMember
{
    public const string Event = "Silk cannot declare events yet";

    public const string Indexer = "Silk cannot declare indexers yet";

    public const string NotVirtual = "it is not virtual in .NET";

    public const string StaticAbstract = "Silk cannot declare static abstract members yet";

    /// <summary>
    /// Finds the reason for a method or an accessor, if there is one. What the method is comes before the types in its
    /// signature.
    /// </summary>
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
        return Describe(method.Obstacle);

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
    /// Gets why a program that cannot use a member because of the obstacle cannot declare one like it either.
    /// </summary>
    public static string? Describe(MemberObstacle? obstacle)
    {
        return obstacle?.Kind switch
        {
            null => null,
            MemberObstacleKind.NeedsReference => $"it needs the type '{obstacle.Text}' of the assembly '{obstacle.Assembly}', which is not referenced",
            MemberObstacleKind.NeedsOtherVersion => $"it needs the type '{obstacle.Text}', which the referenced version of the assembly '{obstacle.Assembly}' does not have",
            _ when obstacle == MemberObstacle.GenericTypes => SignatureHas("a generic type"),
            _ when obstacle == MemberObstacle.RefStructs => SignatureHas("a 'ref struct' type"),
            _ when obstacle == MemberObstacle.Delegates => SignatureHas("a delegate type"),
            _ when obstacle == MemberObstacle.RefReturns => "Silk cannot declare 'ref' returns yet",
            _ => obstacle.Text,
        };
    }

    private static string SignatureHas(string type) => $"its signature has {type}, which is not yet supported";
}

using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Other;

namespace Silk.Compiler.Binding;

/// <summary>
/// An import that makes nothing available, and why.
/// </summary>
/// <param name="Import">The import.</param>
internal abstract record FailedImport(ImportDirective Import)
{
    /// <summary>The program declares another type of the name.</summary>
    /// <param name="Import">The import.</param>
    public sealed record Duplicate(ImportDirective Import) : FailedImport(Import);

    /// <summary>Another import has the name.</summary>
    /// <param name="Import">The import.</param>
    /// <param name="Earlier">What that one imports.</param>
    public sealed record NameTaken(ImportDirective Import, NamedType Earlier) : FailedImport(Import);

    /// <summary>It gives another name to a namespace.</summary>
    /// <param name="Import">The import.</param>
    public sealed record NamespaceAlias(ImportDirective Import) : FailedImport(Import);

    /// <summary>One part of the name means nested types of two unrelated interfaces.</summary>
    /// <param name="Import">The import.</param>
    /// <param name="Index">The index of the part.</param>
    /// <param name="Nested">One of the types.</param>
    /// <param name="Other">The interface that has the other one.</param>
    public sealed record Ambiguous(ImportDirective Import, int Index, NamedType Nested, MetadataTypeSymbol Other) : FailedImport(Import);

    /// <summary>It names neither a type nor a namespace.</summary>
    /// <param name="Import">The import.</param>
    /// <param name="Type">The type that the most parts of the name lead to, or <see langword="null"/> if they lead to none.</param>
    /// <param name="Known">How many parts lead to it, or to a namespace.</param>
    /// <param name="IsMember">Whether the part after them names a member of <paramref name="Type"/>, one of the program.</param>
    /// <param name="Hidden">What has that name there, if an import cannot use it.</param>
    /// <param name="Unusable">What has that name there, if no program can use it yet, and why.</param>
    public sealed record NotFound(
        ImportDirective Import, NamedType? Type, int Known, bool IsMember, HiddenMember? Hidden, (NamedTypeSymbol Declaring, MemberObstacle Obstacle)? Unusable)
        : FailedImport(Import);
}

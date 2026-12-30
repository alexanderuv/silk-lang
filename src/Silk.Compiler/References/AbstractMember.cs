using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// An abstract member of a .NET class or interface, which a type of the program that has it must implement.
/// </summary>
/// <param name="DeclaringType">The type that declares it.</param>
/// <param name="Name">The name of the method, property or event in Silk.</param>
/// <param name="IsAccessible">
/// Whether a type of the program can implement it: every method of it that is abstract is <c>public</c>, or in a class
/// <c>protected</c>. A public member of a C# class implements a <c>protected</c> one of an interface too, which Silk does not
/// support.
/// </param>
/// <param name="Methods">The abstract method, or the abstract accessors, whatever their visibility is.</param>
/// <param name="Symbol">
/// The <see cref="MetadataMethod"/> or <see cref="MetadataProperty"/>, or <see langword="null"/> for an event or indexer and
/// for a member that is not accessible.
/// </param>
/// <param name="Obstacle">Why no member of the program can implement it (see <see cref="UndeclarableMember"/>), or <see langword="null"/>.</param>
internal sealed record AbstractMember(
    MetadataTypeSymbol DeclaringType, string Name, bool IsAccessible, ImmutableArray<MetadataMethod> Methods, MemberSymbol? Symbol, string? Obstacle);

using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// An abstract member of a .NET class or interface, which a type of the program that has it must implement.
/// </summary>
/// <param name="IsAccessible">
/// Whether each of the <paramref name="Methods"/> is <c>public</c>, or in a class <c>protected</c>. Unlike C#, Silk
/// cannot implement a <c>protected</c> member of an interface.
/// </param>
/// <param name="Methods">The abstract method or accessors, whatever their visibility is.</param>
/// <param name="Symbol">The member, if it is an accessible method or property.</param>
/// <param name="Obstacle">Why no member of the program can implement it, if none can.</param>
internal sealed record AbstractMember(
    MetadataTypeSymbol DeclaringType, string Name, bool IsAccessible, ImmutableArray<MetadataMethod> Methods, MemberSymbol? Symbol, string? Obstacle);

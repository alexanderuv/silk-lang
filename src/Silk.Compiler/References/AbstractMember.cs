namespace Silk.Compiler.References;

/// <summary>
/// An abstract method of a .NET class, or an accessor of an abstract property or event.
/// </summary>
/// <param name="Name">The name of the method, property or event.</param>
/// <param name="IsAccessible">Whether a subclass in another assembly can implement it: it is <c>public</c> or <c>protected</c>.</param>
internal sealed record AbstractMember(string Name, bool IsAccessible);

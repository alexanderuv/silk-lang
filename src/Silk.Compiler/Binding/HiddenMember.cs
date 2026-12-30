using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// A member that some code cannot use.
/// </summary>
/// <param name="Declaring">The type that declares it.</param>
/// <param name="Visibility">Its visibility as Silk writes it.</param>
/// <param name="Member">The member itself, or <see langword="null"/> if it is an accessor or has no symbol (see <see cref="OwnMember.Symbol"/>).</param>
internal sealed record HiddenMember(TypeSymbol Declaring, string Visibility, Symbol? Member);

using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// A use of a member that was looked up, for what is reported about it.
/// </summary>
/// <param name="Type">The type of the value, or the type itself, that the member is used through.</param>
/// <param name="Name">The name.</param>
/// <param name="Span">Where the program names the member.</param>
/// <param name="IsStatic">Whether it is used through the type itself.</param>
/// <param name="Context">The context of the use.</param>
internal readonly record struct MemberUse(NamedType Type, string Name, TextSpan Span, bool IsStatic, BindingContext Context);

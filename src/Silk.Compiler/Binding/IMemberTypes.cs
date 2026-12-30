using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// The types of methods and properties for <see cref="InheritedMembers"/> and <see cref="MemberChecks"/>. Where the type is not written, asking for it can infer it, which
/// binds a body.
/// </summary>
internal interface IMemberTypes
{
    /// <summary>
    /// Gets whether every declaration of the program is known, so that types can be inferred.
    /// </summary>
    bool CanInfer { get; }

    /// <summary>
    /// Gets the type of <paramref name="member"/>, a method or property, for an answer that depends on it. If the type is not
    /// written, this infers it, which binds the body. That also happens when the question is only which member a name means.
    /// </summary>
    TypeSymbol TypeOf(MemberSymbol member);

    /// <summary>
    /// Gets whether the types of <paramref name="members"/> are known or can be inferred now. While another type is being
    /// inferred, that could make a cycle.
    /// </summary>
    bool CanCompare(IEnumerable<MemberSymbol> members);
}

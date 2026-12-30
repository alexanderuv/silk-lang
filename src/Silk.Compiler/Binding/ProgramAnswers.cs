namespace Silk.Compiler.Binding;

/// <summary>
/// Who answers about the types and members of a program. They ask each other, so they are all there at once.
/// </summary>
/// <param name="Types">The types that the program declares, and the names of types.</param>
/// <param name="Unknown">The members that are not known because of an error.</param>
/// <param name="Inherited">The members that the types inherit.</param>
/// <param name="Members">The members of the types, by their names.</param>
/// <param name="Checks">The checks of the members.</param>
internal sealed record ProgramAnswers(
    ProgramTypes Types, UnknownMembers Unknown, InheritedMembers Inherited, MembersOfTypes Members, MemberChecks Checks);

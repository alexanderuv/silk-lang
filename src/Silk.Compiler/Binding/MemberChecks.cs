using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// Checks the members of the types against those that they inherit, once all are declared, and links each to what it overrides or implements.
/// </summary>
/// <remarks>
/// An override can have its type from its body, so some checks have to wait until that is inferred. What they keep until then is in the fields.
/// A few errors are taken back or held until more is known.
/// </remarks>
/// <param name="context">Where errors go, and what is known of a bound body.</param>
/// <param name="ofDeclarations">Where the errors about declarations go, also while a body is bound.</param>
/// <param name="source">The text of the program.</param>
/// <param name="types">The types of the program, and the names of types.</param>
/// <param name="unknown">The members that are not known because of an error.</param>
/// <param name="inheritedMembers">What the types inherit.</param>
/// <param name="runningMembers">What the types run for the members of their interfaces.</param>
/// <param name="membersOfTypes">The members of a type by their names.</param>
/// <param name="memberTypes">The types of the members.</param>
/// <param name="comparison">Compares what two members say.</param>
/// <param name="core">The .NET types of the program's references.</param>
internal sealed partial class MemberChecks(
    IMemberCheckContext context,
    DiagnosticBag ofDeclarations,
    SourceText source,
    ProgramTypes types,
    UnknownMembers unknown,
    InheritedMembers inheritedMembers,
    RunningMembers runningMembers,
    MembersOfTypes membersOfTypes,
    IMemberTypes memberTypes,
    MemberComparison comparison,
    CoreTypes core)
{
    private DiagnosticBag Diagnostics => context.Diagnostics;
}

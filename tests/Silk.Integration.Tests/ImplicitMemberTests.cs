using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Static members of the expected type, written with a leading dot (rule 5.5.13). The fixtures
/// <c>implicit-members.silk</c> and <c>errors/implicit-members.silk</c> have the usual uses and errors.
/// </summary>
public sealed class ImplicitMemberTests
{
    [Fact]
    public Task Operands_AreEvaluatedAsWritten_WhicheverGivesTheType() => AssertRunsAsync("""
        func Say(text: String): String {
            Print("say $text")
            return text
        }
        func Number(): Int {
            Print("number")
            return 1
        }
        func Main() {
            Print(.Parse(Say("1")) == Number())
            Print(Number() != .Parse(Say("1")))
        }
        """, "say 1\nnumber\ntrue\nnumber\nsay 1\nfalse\n");

    [Fact]
    public Task Overloads_InCallsInsideCalls_AreChosenByTheMember() => AssertRunsAsync("""
        func Show(day: DayOfWeek): String = "day $day"
        func Show(text: String): String = "text '$text'"
        func Show(n: Int): String = "Int $n"
        func Main() {
            Print(Show(Show(.Monday)))
            Print(Show(.Concat(Show(.Empty), Show(.MaxValue))))
            Print(Show(when Show(0) { "Int 0" -> .Friday; else -> .Sunday }))
        }
        """, "text 'day Monday'\ntext 'text ''Int 2147483647'\nday Friday\n");

    [Fact]
    public void MemberThatMayBeNull_IsNotYetSupported() => AssertDiagnostics(WithLibrary, """
        func Main() {
            let p: Person = .Current
        }
        """, "SILK2089 2:22: 'Person.Current' may return null, and nullable values are not yet supported by the compiler");
}

using System.Reflection;
using Silk.Testing;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Programs whose declarations are not all public (section 4.3): what they can use at run time, the errors
/// about what they cannot use or show, and what other assemblies see of them (rules 10.5.2 and 10.5.5).
/// </summary>
public sealed class VisibilityTests
{
    [Fact]
    public Task TypeNestedInAClass_UsesWhatTheClassHides() => AssertRunsAsync("""
        class Safe {
            private var Code: Int = 1
            var Tries: Int = 0
                private set
            private let Spot: Place = Place(1)
            private var Moved: Place = Place(2)
            private init(code: Int, step: Int = code + 1) { Code = code * step }
            init() { self.init(3) }
            private func Next(by: Int = Code): Int { Tries += 1; return Code + by }
            protected func Again(): Int = Next(1)

            private struct Place(var X: Int)
            private class Key(let Teeth: Int) { protected let Secret: Int = Teeth }
            class Opener {
                class Hand {
                    func Open(): String {
                        let safe = Safe(2)
                        let other = Safe(5, 6)
                        safe.Moved.X += other.Code
                        safe.Code++
                        safe.Tries = 10
                        return "${safe.Next()} ${safe.Again()} ${safe.Tries} ${safe.Moved.X} ${safe.Spot.X} ${Key(4).Teeth}"
                    }
                }
            }
        }
        func Main() {
            Print(Safe.Opener.Hand().Open())
            Print(Safe().Tries)
        }
        """, "14 8 12 32 1 4\n0\n");

    [Fact]
    public Task HiddenOverload_IsNotCalled() => AssertRunsAsync("""
        class A {
            let Text: String
            init(x: Double) { Text = "double" }
            private init(x: Int) { Text = "int" }
            func F(x: Double): String = "double"
            private func F(x: Int): String = "int"
            func Inside(): String = "${A(1).Text} ${F(1)}"
        }
        func Main() { Print("${A(1).Text} ${A(1).F(1)}, ${A(1).Inside()}") }
        """, "double double, int int\n");

    [Fact]
    public void ClassAroundANestedOne_CannotUseWhatItHides() => AssertDiagnostics("""
        class Outer {
            class Inner { private let V: Int = 1 }
            func Read(i: Inner): Int = i.V
        }
        func Main() { }
        """, "SILK2066 3:34: 'V' is private and cannot be used here");

    [Fact]
    public void OnlyConstructor_ThatIsPrivate_IsReportedByTheNameOfItsClass() => AssertDiagnostics(
        "class A { private init(x: Int) { } }\nfunc Main() { A(1) }",
        "SILK2066 2:15: 'A' is private and cannot be used here");

    [Fact]
    public void Declaration_ShowingALessVisibleType_IsAnErrorAtEveryLevel() => AssertDiagnostics("""
        class Shown
        private class Hidden
        public class C(let P: Shown) {
            protected class N
            protected func F(): Shown = Shown()
            internal func G(): N = N()
        }
        func H(): Hidden = Hidden()
        func Main() { }
        """,
        "SILK2160 3:23: 'C' is 'public' but shows the type 'Shown', which is 'internal'",
        "SILK2160 5:25: 'F' is 'protected' but shows the type 'Shown', which is 'internal'",
        "SILK2160 6:24: 'G' is 'internal' but shows the type 'N', which is 'protected'",
        "SILK2160 8:11: 'H' is 'internal' but shows the type 'Hidden', which is 'private'");

    [Theory]
    [InlineData("")]
    [InlineData("public ")]
    [InlineData("internal ")]
    [InlineData("private ")]
    public Task Main_RunsWhateverItsVisibility(string modifier)
        => AssertRunsAsync($"{modifier}func Main() {{ Print(1) }}", "1\n");

    [Fact]
    public void Program_IsHiddenWithoutAPublicFunction() => WithLoadedProgram("""
        public class Shown
        class Unmarked
        private class Hidden
        func F() { }
        func Main() { }
        """, static program =>
    {
        Assert.False(program.IsVisible);
        Assert.Equal(["Shown"], program.Assembly.GetExportedTypes().Select(static type => type.Name));
    });

    [Fact]
    public void OtherAssemblies_SeeThePublicMembers() => WithLoadedProgram("""
        public class Account(private let Id: Int, let Owner: String) {
            var Balance: Int = 0
                private set
            internal var Notes: Int = 0
            protected let Limit: Int = 5
            func Pay(amount: Int = 1) { Balance += amount; Note() }
            private func Note(by: Int = 1) { Notes += by }
            protected class Entry
            class Shown
            private init(id: Int) { self.init(id, "nobody") }
        }
        public func Open(owner: String): Account = Account(1, owner)
        private func Helper() { }
        func Main() { }
        """, static program =>
    {
        const BindingFlags Declared = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        Assert.True(program.IsPublic);
        Assert.Equal(["Open"], program.GetMethods(Declared).Select(static method => method.Name));

        var account = program.GetMethod("Open")!.Invoke(null, ["Ann"])!;
        var type = account.GetType();
        Assert.Equal(["Balance", "Owner"], type.GetProperties(Declared).Select(static property => property.Name).Order());
        Assert.Equal(["Pay", "Pay$default", "get_Balance", "get_Owner"], type.GetMethods(Declared).Select(static method => method.Name).Order(StringComparer.Ordinal));
        Assert.Equal(["Shown"], type.GetNestedTypes().Select(static nested => nested.Name));
        Assert.Equal(2, Assert.Single(type.GetConstructors()).GetParameters().Length);

        var balance = type.GetProperty("Balance")!;
        type.GetMethod("Pay")!.Invoke(account, [4]);
        Assert.Equal(4, balance.GetValue(account));
        Assert.Null(balance.GetSetMethod(nonPublic: false));
        Assert.True(balance.GetSetMethod(nonPublic: true)!.IsPrivate);
    });

    [Fact]
    public void WhatALibraryHides_CannotBeUsed()
    {
        using var library = new SilkLibrary("Bank", """
            namespace Bank

            public class Account {
                var Balance: Int = 1
                    private set
                var Limit: Int = 1
                    protected set
                internal let Notes: Int = 1
                private func Reset() { }
                protected class Entry
                func Pay(amount: Double): Int = 1
                internal func Pay(amount: Int): Int = 2
            }
            public struct Range(internal let From: Int, let To: Int)
            class Unmarked
            private class Hidden
            func Main() { }
            """);

        AssertDiagnostics(library.Options, """
            import Bank

            func Main() {
                let account = Account()
                account.Balance = 1
                account.Limit += 1
                account.Notes
                account.Reset()
                Account.Entry()
                Print(account.Pay(1))
                Range(1, 2).From
                Unmarked()
                let hidden: Hidden
            }
            """,
            "SILK2085 5:13: Cannot assign to 'Account.Balance' because its setter is private",
            "SILK2085 6:13: Cannot assign to 'Account.Limit' because its setter is protected",
            "SILK2066 7:13: 'Notes' is internal and cannot be used here",
            "SILK2066 8:13: 'Reset' is private and cannot be used here",
            "SILK2066 9:13: 'Entry' is protected and cannot be used here",
            "SILK2066 11:17: 'From' is internal and cannot be used here",
            "SILK2066 12:5: 'Unmarked' is internal and cannot be used here",
            "SILK2066 13:17: 'Hidden' is internal and cannot be used here");
    }
}

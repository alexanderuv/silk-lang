using Silk.Compiler.Diagnostics;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Smart casts of <c>self</c> and of stored <c>let</c> properties (rule 7.12): which of them are smart-cast, and through which values.
/// </summary>
public sealed class BinderSmartCastPropertyTests
{
    private const string Declarations = """
        interface Named { let Label: String? }
        struct Address(let City: String?, var Street: String?)
        open class Person(let Nick: String?, var Name: String?, let Home: Address, let Friend: Person?, let Pet: Any, var Work: Address) {
            let Age: Int? = 3; var Computed: String? get() = Nick; open let Open: String? = null
            let Extra: String? = null
                get() { return field }
        }
        class Guest(let Host: Person, let Room: Int?, let Title: String) : Person(null, null, Address(null, null), null, 1, Address(null, null)), Named {
            override let Open: String? = null; override let Label: String? = null
        }
        let Config: String? = "a"; var Setting: String? = "a"; struct Tile(var Side: Int, let Note: String?); abstract class Entry { abstract let Key: String? }
        func Find(): Person = Person(null, null, Address(null, null), null, 1, Address(null, null))
        func F(p: Person, q: Person, maybe: Person?, any: Any, guest: Guest, named: Named, home: Address, c: Bool, list: System.Collections.ArrayList, tile: Tile, entry: Entry) {
        """;

    /// <summary>
    /// Asserts the errors of <paramref name="statements"/>, which start line 14.
    /// </summary>
    private static void AssertErrorsIn(string statements, params string[] expected)
        => AssertErrors($"{Declarations}\n{statements} }}\nfunc Main() {{ }}", expected);

    // What the error advises: a check that would work, a copy, or neither where a note is about the check that is there.
    private const string Check = "'?.', '!!' or check for null first";
    private const string Copy = "'?.', '!!' or copy it into a 'let' local and check the copy";
    private const string None = "'?.' or '!!'";

    private static string MayBeNull(int column, string member, string type = "String?", int line = 14, string ways = None)
        => $"SILK2351 {line}:{column}: Cannot use '{member}' on a value of type '{type}' because it may be null; use {ways}";

    [Theory]
    [InlineData("if p.Nick != null { p.Nick.Length }")]
    [InlineData("if p.Nick == null { return }\nlet n: String = p.Nick")]
    [InlineData("if p.Age != null { p.Age + 1; let a: Int = p.Age }")]
    [InlineData("if p.Pet is Person && p.Pet.Nick != null { p.Pet.Nick.Length }")]
    [InlineData("if p.Home.City != null { p.Home.City.Length }")]
    [InlineData("if home.City != null { home.City.Length }")]
    [InlineData("if (p.Friend) != null && (p.Friend).Nick != null { (p.Friend.Nick).Length }")]
    [InlineData("let person = Find(); if person.Nick != null { person.Nick.Length }")]
    [InlineData("let person: Person; person = q; if person.Nick != null { person.Nick.Length }")]
    [InlineData("if maybe != null && maybe.Nick != null { maybe.Nick.Length }")]
    [InlineData("if maybe != null { if maybe.Friend == null { return }; if maybe.Friend.Home.City == null { return }; maybe.Friend.Home.City.Length }")]
    [InlineData("if any is Guest && any.Host.Nick != null { any.Host.Nick.Length }")]
    [InlineData("if guest.Nick != null { guest.Nick.Length; let same: Person = guest }")]
    [InlineData("if p is Guest { if p.Nick == null { return } } else { if p.Nick == null { return } }\np.Nick.Length")]
    [InlineData("if Config != null { Config.Length }")]
    public void StoredLetProperty_IsSmartCast(string statements) => AssertErrorsIn(statements);

    /// <summary>
    /// What may change, or give another value for each read, keeps its type (rules 7.13 to 7.15). A note says why, and a copy works.
    /// </summary>
    [Theory]
    [InlineData("p.Name", "'Name' is declared with 'var'")]
    [InlineData("p.Computed", "'Computed' has a custom getter")]
    [InlineData("p.Extra", "'Extra' has a custom getter")]
    [InlineData("p.Open", "'Open' is 'open'")]
    [InlineData("guest.Open", "'Open' is 'override'")]
    [InlineData("guest.Label", "'Label' is 'override'")]
    [InlineData("entry.Key", "'Key' is 'abstract'")]
    [InlineData("named.Label", "'Label' is declared in an interface")]
    [InlineData("Setting", "'Setting' is declared with 'var'")]
    [InlineData("Find().Nick", "it is the result of a call")]
    [InlineData("p.Work.City", "'Work' is declared with 'var'")]
    [InlineData("p.Home.Street", "'Street' is declared with 'var'")]
    [InlineData("changing.Nick", "'changing' is declared with 'var'")]
    [InlineData("changing.Home.City", "'changing' is declared with 'var'")]
    [InlineData("changing.Name", "'changing' is declared with 'var'")]
    [InlineData("maybe?.Nick", "it is a safe call")]
    [InlineData("maybe?.Friend!!.Name", "it is a safe call")]
    [InlineData("maybe?.Friend?.Computed", "it is a safe call")]
    [InlineData("(p as? Guest)!!.Nick", null)]
    public void OtherValue_KeepsItsType(string value, string? reason)
    {
        const string Start = "var changing = p; ";
        var note = reason is null ? "" : $"\n14:{Start.Length + 4}: '{value}' is not smart-cast because {reason}; copy it into a 'let' local and check the copy";
        AssertErrorsIn($"{Start}if {value} != null {{ {value}.Length }}", MayBeNull($"{Start}if {value} != null {{ {value}.".Length + 1, "Length", ways: reason is null ? Copy : None) + note);
        AssertErrorsIn($"{Start}let copy = {value}; if copy != null {{ copy.Length }}");
    }

    [Fact]
    public void PropertyOfAnotherValue_IsAnotherOne()
    {
        AssertErrorsIn("if p.Nick != null { q.Nick.Length }", MayBeNull(28, "Length", ways: Check));
        AssertErrorsIn("if p.Nick != null { if c { let p = q; p.Nick.Length }; p.Nick.Length }", MayBeNull(46, "Length", ways: Check));
        AssertErrorsIn("if maybe?.Nick != null { maybe.Nick }", MayBeNull(32, "Nick", "Person?", ways: Check));
        AssertErrorsIn("if p.Home.City != null { home.City.Length }", MayBeNull(36, "Length", ways: Check));
        AssertErrorsIn("if list.SyncRoot is String { list.SyncRoot.Length }", "SILK2065 14:44: The type 'Any' has no member named 'Length'\n"
            + "14:4: 'list.SyncRoot' is not smart-cast because 'SyncRoot' is declared in another assembly; copy it into a 'let' local and check the copy");
    }

    /// <summary>
    /// What <c>maybe!!</c> and <c>p as Guest</c> give is the variable itself, which they narrow (rule 7.12.1).
    /// </summary>
    [Theory]
    [InlineData("if maybe!!.Nick != null { maybe.Nick.Length }")]
    [InlineData("if (p as Guest).Nick == null { return }; p.Nick.Length")]
    [InlineData("maybe!!.Nick!!.Length; maybe.Nick.Length")]
    [InlineData("let x = maybe!!.Home.City ?? return; maybe.Home.City.Length")]
    [InlineData("p.Nick as String; p.Nick.Length")]
    [InlineData("if (tile as Tile).Note == null { return }; tile.Note.Length; (tile as Tile?)!!.Note.Length")]
    [InlineData("any as Tile; if any.Note == null { return }; (any as Tile).Note.Length")]
    public void PropertyOfAnAssertedValue_IsSmartCast(string statements) => AssertErrorsIn(statements);

    /// <summary>
    /// A property of <c>self</c> is the same one with and without <c>self</c>, except in a struct that may change meanwhile.
    /// </summary>
    [Fact]
    public void PropertyOfSelf_IsSmartCastWhereSelfCannotChange()
    {
        AssertErrors("""
            open class C(let Name: String?) {
                let Copy: String?
                init { Copy = Name; if Name != null { Name.Length; self.Copy; self.Name.Length } }
                func F(): Int { if Name == null { return 0 }; return self.Name.Length }
                func G(): Int = self.Name != null ? Name.Length : 0
                func H(other: C): Int = Name != null ? other.Name.Length : 0
            }
            class D(name: String?) : C(name) { func K(): Int = Name != null && super.Name.Length > 1 ? Name.Length : 0 }
            func Main() { }
            """, MayBeNull(55, "Length", line: 6, ways: Check));
    }

    [Fact]
    public void PropertyOfAStruct_IsSmartCastOutsideMutatingMembers()
        => AssertErrors("""
            struct S(let Name: String?) {
                var Size: Int get() = Name != null ? Name.Length : 0
                    mutating set(value) { if Name != null { Name.Length } }
                init(n: Int) : self("a") { if Name != null { self.Name.Length } }
                init { if self.Name != null { Name.Length } }
                func F(): Int = self.Name != null ? Name.Length : 0
                mutating func G() { if Name != null { Name.Length } }
                mutating func H(other: S) { if other.Name != null { other.Name.Length } }
                let Start: Int = Name != null ? Name.Length : 0
            }
            func Main() { }
            """,
            MayBeNull(54, "Length", line: 3) + SelfCanChange(34, 3), MayBeNull(60, "Length", line: 4) + SelfCanChange(35, 4),
            MayBeNull(40, "Length", line: 5) + SelfCanChange(15, 5, "self.Name"), MayBeNull(48, "Length", line: 7) + SelfCanChange(28, 7));

    private const string Replaceable = """
        interface Resettable { func Reset() }; interface Again : Resettable { func Twice() { Reset(); Reset() } }; interface Sized { var Size: Int }; interface Part { let Index: Int }
        struct Leaf(let Text: String?)
        struct Box(let Name: String?, let What: Any, let Inner: Leaf, let Next: Resettable?, var Note: String?) : Resettable { override mutating func Reset() { } }
        struct Explicit(let Name: String?) : Again { override mutating func Resettable.Reset() { self = Explicit(null) } }
        struct Setter(let Name: String?) : Sized { override var Size: Int get() = 1
            mutating set(value) { self = Setter(null) } }
        struct ExplicitSetter(let Name: String?) : Sized { override var Sized.Size: Int get() = 1
            mutating set(value) { self = ExplicitSetter(null) } }
        struct Steps(let Name: String?) : System.Collections.IEnumerator { override var Current: Any? get() = null
            override mutating func MoveNext(): Bool { self = Steps(null); return false }; override func Reset() { } }
        struct Kept(let Name: String?, let Inner: Box) : Resettable { override func Reset() { }; mutating func Clear() { self = Kept(null, Inner) } }
        struct Stored(let Name: String?) : Sized { override var Size: Int = 1 }
        struct Fixed(let Name: String?) : Sized { override var Size: Int get() = 1
            set(value) { Print(value) } }
        struct Hidden(let Name: String?) : Part { override var Index: Int get() = 1
            mutating set(value) { self = Hidden(null) } }
        class Holder(let Held: Resettable, let Direct: Box)
        func F(r: Resettable, q: Resettable, a: Any, n: Any?, again: Again, sized: Sized, part: Part, steps: System.Collections.IEnumerator, holder: Holder, box: Box, maybe: Box?) {
        """;

    /// <summary>
    /// A member that implements one of an interface can replace a struct in an object, with its <c>let</c> properties (rule 7.12). The
    /// declaration of the struct decides that, not what the member does.
    /// </summary>
    [Theory]
    [InlineData("r is Box", "r.Name")]
    [InlineData("a is Box", "a.Name")]
    [InlineData("n is Box", "n.Name")]
    [InlineData("a is Box", "a.Inner.Text")]
    [InlineData("r is Box", "(r as Box).Name")]
    [InlineData("holder.Held is Box", "holder.Held.Name")]
    [InlineData("again is Explicit", "again.Name", "Explicit")]
    [InlineData("a is Explicit", "a.Name", "Explicit")]
    [InlineData("sized is Setter", "sized.Name", "Setter")]
    [InlineData("sized is ExplicitSetter", "sized.Name", "ExplicitSetter")]
    [InlineData("steps is Steps", "steps.Name", "Steps")]
    [InlineData("r is Box", "r.Note")]
    public void PropertyOfAStructThatCanBeReplacedInItsObject_KeepsItsType(string test, string value, string type = "Box")
    {
        var start = $"if {test} && ";
        AssertErrorsInReplaceable($"{start}{value} != null {{ {value}.Length }}",
            MayBeNull($"{start}{value} != null {{ {value}.".Length + 1, "Length", line: 19) + CanBeReplaced(value, start.Length + 1, type));
        AssertErrorsInReplaceable($"if {test} {{ let copy = {value}; if copy != null {{ copy.Length }} }}");
    }

    [Theory]
    [InlineData("if r is Box { when r.Name { null -> { }; else -> r.Name.Length } }", 57, 29)]
    [InlineData("if r is Box { while r.Name != null { r.Name.Length } }", 45, 21)]
    [InlineData("if r is Box { if r.Name == null { return }; r.Name.Length }", 52, 18)]
    [InlineData("if r is Box { r.Name!!; r.Name.Length }", 32, 15)]
    [InlineData("when r { is Box -> if r.Name != null { r.Name.Length }; else -> { } }", 47, 23)]
    public void TestOfAPropertyThatCanBeReplaced_ProvesNothingOnAnyPath(string statement, int column, int note = 27)
        => AssertErrorsInReplaceable(statement, MayBeNull(column, "Length", line: 19) + CanBeReplaced("r.Name", note));

    [Fact]
    public void TestForATypeOfAPropertyThatCanBeReplaced_ProvesNothing()
    {
        AssertErrorsInReplaceable("if r is Box && r.What is String { r.What.Length }",
            "SILK2065 19:42: The type 'Any' has no member named 'Length'" + CanBeReplaced("r.What", 16));
        AssertErrorsInReplaceable("if r is Box && r.Next is Kept { r.Next.Inner }",
            "SILK2065 19:40: The type 'Resettable' has no member named 'Inner'" + CanBeReplaced("r.Next", 16));
        AssertErrors("""
            interface Resettable { func Reset(); func Show() { if self is Box && self.Name != null { Reset(); Print(self.Name.Length) } } }
            struct Box(let Name: String?) : Resettable { override mutating func Reset() { self = Box(null) } }
            func Main() { }
            """, MayBeNull(115, "Length", line: 1) + CanBeReplaced("self.Name", 70, line: 1));
    }

    /// <summary>
    /// Nothing replaces a struct without such a member, or one that is in no object, and an object never changes its type.
    /// </summary>
    [Theory]
    [InlineData("if r is Box { let b = r; if b.Name != null { b.Name.Length } }")]
    [InlineData("let b = r as Box; if b.Inner.Text != null { b.Inner.Text.Length }")]
    [InlineData("if r is Box { q.Reset(); let b: Box = r }")]
    [InlineData("if r is Kept && r.Name != null { q.Reset(); r.Name.Length }")]
    [InlineData("if a is Kept && a.Inner.Name != null { a.Inner.Name.Length }")]
    [InlineData("if sized is Stored && sized.Name != null { sized.Name.Length }")]
    [InlineData("if sized is Fixed && sized.Name != null { sized.Size = 2; sized.Name.Length }")]
    [InlineData("if part is Hidden && part.Name != null { part.Name.Length }")]
    [InlineData("if a is Leaf && a.Text != null { a.Text.Length }")]
    [InlineData("if holder.Direct.Name != null { holder.Direct.Name.Length }")]
    [InlineData("if a is Holder && a.Direct.Inner.Text != null { a.Direct.Inner.Text.Length }")]
    [InlineData("if box.Name != null { box.Name.Length }")]
    [InlineData("if maybe != null && maybe.Name != null { maybe.Name.Length }")]
    public void PropertyOfAStructThatStays_IsSmartCast(string statement) => AssertErrorsInReplaceable(statement);

    /// <summary>
    /// Asserts the errors of <paramref name="statement"/>, which is line 19.
    /// </summary>
    private static void AssertErrorsInReplaceable(string statement, params string[] expected)
        => AssertErrors($"{Replaceable}\n{statement} }}\nfunc Main() {{ }}", expected);

    private static string CanBeReplaced(string value, int column, string type = "Box", int line = 19)
        => $"\n{line}:{column}: '{value}' is not smart-cast because '{type}' has a 'mutating' member that can replace it; copy it into a 'let' local and check the copy";

    private static string SelfCanChange(int column, int line, string value = "Name")
        => $"\n{line}:{column}: '{value}' is not smart-cast because 'self' can change here; copy it into a 'let' local and check the copy";

    /// <summary>
    /// What an initializer proves about a constructor parameter holds only in itself, so the next one needs its own <c>!!</c>, which
    /// is no warning. What the header call of an <c>init</c> proves holds in its body (rule 7.12.1).
    /// </summary>
    [Fact]
    public void Initializer_KeepsWhatItProvesToItself()
    {
        const string Base = "open class Base(let Text: String)\n";
        AssertNoDiagnostics($$"""
            {{Base}}class P(name: String?) : Base(name!!) {
                let Size: Int = name!!.Length + name.Length
                let Upper = name!!.ToUpper()
                init { name!!; Print(name.Length) }
                init { Print(name!!) }
            }
            class Q : Base { init(name: String?) : super(name!!) { Print(name.Length) } }
            class R(let Size: Int) { init(name: String?) : self(name!!.Length) { Print(name.Length) } }
            func Main() { }
            """);
        AssertErrors($$"""
            {{Base}}class P(name: String?) : Base(name!!) {
                let Size: Int = name.Length
                let Next: Int = name!!.Length
                let Upper = name.ToUpper()
                init { name!! }
                init { Print(name.Length) }
            }
            func Main() { }
            """, MayBeNull(26, "Length", line: 3, ways: Check), MayBeNull(22, "ToUpper", line: 5, ways: Check), MayBeNull(23, "Length", line: 7, ways: Check));
    }

    /// <summary>
    /// The constructor of a class that an instance of a subclass runs can call what that class overrides.
    /// </summary>
    [Fact]
    public void OverridableMemberOfSmartCastSelf_IsStillAWarningInConstruction()
    {
        var (_, diagnostics, _) = Analyze("open class A { init { if self is B { self.Go() } }; open func Go() { } }\nclass B : A()\nfunc Main() { }");
        Assert.Equal(DiagnosticDescriptors.Binder.OverridableMemberInConstruction.Id, Assert.Single(diagnostics).Descriptor.Id);
    }

    [Fact]
    public void Self_IsSmartCast()
        => AssertErrors("""
            interface Shape { func Area(): Int = self is Square ? self.Side : 0 }
            class Square(let Side: Int) : Shape
            open class Animal {
                func Speak(): String { if self !is Dog { return "" }; self.Bark(); Feed(self); return self.Name }
                func Quiet() { if self is Dog { Bark() } }
            }
            class Dog(let Name: String) : Animal() { func Bark() { } }
            func Feed(dog: Dog) { }
            func Main() { }
            """, "SILK2002 5:37: The function 'Bark' does not exist");

    /// <summary>
    /// What assigns a property of <c>self</c>, or checks that it may be assigned, does not depend on a smart cast.
    /// </summary>
    [Fact]
    public void AssignmentThroughSmartCastSelf_FollowsTheRulesOfSelf()
    {
        const string Subclasses = "class B : A()\nfunc Main() { }";
        AssertNoDiagnostics($"open class A {{ var X: Int = 0; init {{ if self is B {{ self.X = 1; self.X += 1 }} }}; func F() {{ if self is B {{ self.X++ }} }} }}\n{Subclasses}");
        AssertErrors($"open class A {{ var X: Int = 0; func F(n: Int = if self is B {{ self.X = 3; 1 }} else {{ 0 }}): Int = n }}\n{Subclasses}",
            "SILK2087 1:68: Cannot change 'X' because a default value cannot change 'self'");
        AssertErrors($"open class A : System.Exception(\"a\") {{ func F(n: Int = if self is B {{ self.HelpLink = \"x\"; 1 }} else {{ 0 }}): Int = n }}\n{Subclasses}",
            "SILK2087 1:76: Cannot change 'HelpLink' because a default value cannot change 'self'");
        AssertErrors($"open class A {{ let Name: String; init {{ if self is B {{ self.Name = \"b\" }} else {{ self.Name = \"a\" }} }} }}\n{Subclasses}",
            "SILK2144 1:44: 'self' cannot be used until property 'Name' is assigned");
        AssertErrors($"open class A {{ let Name: String; init {{ Name = \"a\"; if self is B {{ self.Name = \"b\" }} }} }}\n{Subclasses}",
            "SILK2031 1:73: Cannot assign to 'Name' because it is declared with 'let' and may already have been assigned");
        AssertErrors("""
            interface I { func F() { if self is S { self.Side = 4; self.Grow() } }; func G(n: Int = if self is S { self.Side = 4; 1 } else { 0 }) { } }
            struct S(var Side: Int) : I { mutating func Grow() { Side += 1 } }
            func Main() { }
            """,
            "SILK2087 1:46: Cannot change 'Side' because it belongs to a copy of 'self'; copy 'self' into a 'var' first",
            "SILK2105 1:61: Cannot call 'mutating' method 'S.Grow' because it belongs to a copy of 'self'; copy 'self' into a 'var' first",
            "SILK2087 1:109: Cannot change 'Side' because a default value cannot change 'self'");
    }

    [Theory]
    [InlineData("if p.Pet is Address { p.Pet.Street = \"a\" }", "SILK2087 14:29: Cannot change 'Street' because 'Pet' is declared with 'let'; copy it into a 'var' first")]
    [InlineData("if p.Nick != null { p.Nick = \"a\" }", "SILK2022 14:23: Cannot assign to 'Nick' because it is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("if Config != null { Config() }", "SILK2058 14:21: 'Config' is a property of type 'String' and cannot be called")]
    [InlineData("if p.Nick is Wrong { p.Nick.X(1) }", "SILK2014 14:14: The type 'Wrong' could not be found")]
    public void Misuse_NamesTheProvedType(string statements, params string[] errors) => AssertErrorsIn(statements, errors);

    [Theory]
    [InlineData("if Nick == null return\n    Nick.Length")]
    [InlineData("if self.Friend.Nick == null return\n    self.Friend.Nick.Length")]
    public void AbandonedStatement_MayTestAProperty(string statements)
        => AssertOnlySyntaxErrors($"class P(let Nick: String?, let Friend: P) {{ func F() {{\n    {statements}\n}} }}\nfunc Main() {{ }}");
}

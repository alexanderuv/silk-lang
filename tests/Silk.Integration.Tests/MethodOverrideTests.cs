using Silk.Testing;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Methods that a subclass overrides, and which one a call runs (rules 4.8 to 4.9.6 and 4.24).
/// </summary>
public sealed class MethodOverrideTests
{
    /// <summary>
    /// The class of the object decides, not the static type, also where an inherited method makes the call.
    /// </summary>
    [Fact]
    public Task Call_RunsTheOverrideOfTheObjectsOwnClass()
        => AssertRunsAsync(
            """
            class Puppy : Dog("Bit") { override func Speak(): String = "Yip!" }
            open class Dog(name: String) : Animal(name) { override func Speak(): String = "Woof!" }
            open class Animal(let Name: String) {
                open func Speak(): String = "..."
                func Describe(): String = "$Name says ${Speak()} ${self.Speak()}"
            }
            func Show(a: Animal) { Print("${a.Speak()} ${a.Describe()}") }
            func Main() {
                Show(Animal("It"))
                Show(Dog("Buddy"))
                Show(Puppy())
                Print("${Dog("Rex").Describe()} ${Puppy().Speak()}")
            }
            """,
            "... It says ... ...\nWoof! Buddy says Woof! Woof!\nYip! Bit says Yip! Yip!\nRex says Woof! Woof! Yip!\n");

    /// <summary>
    /// The other overload stays callable, and a class in the middle that overrides nothing changes nothing.
    /// </summary>
    [Fact]
    public Task OverrideOfOneOverload_LeavesTheOtherOne()
        => AssertRunsAsync(
            """
            open class A {
                open func F(n: Int): String = "A Int"
                open func F(s: String): String = "A String"
            }
            open class B : A()
            class C : B() {
                override func F(s: String): String = "C String"
                func Use(): String = "${F(1)}, ${F("")}, ${self.F(1)}, ${self.F("")}"
            }
            func Main() {
                let c = C()
                let a: A = c
                Print("${c.F(1)}, ${c.F("")}, ${a.F("")}, ${c.Use()}")
                Print("${B().F(1)}, ${B().F("")}")
            }
            """,
            "A Int, C String, C String, A Int, C String, A Int, C String\nA Int, A String\n");

    /// <summary>
    /// The runtime knows a method by its whole signature, so each more specific return type is a method of its own,
    /// and a call through every one of the base classes still runs the last override (rule 4.9.1).
    /// </summary>
    [Fact]
    public Task OverrideWithAMoreSpecificReturnType_RunsThroughEveryBaseClass()
        => AssertRunsAsync(
            """
            abstract class Source {
                abstract func Make(): Any
                func Show(): String = "made ${Make()}"
            }
            open class Text : Source() { override func Make(): String = "text" }
            open class Upper : Text() { override func Make() = "UPPER" }
            abstract class Shape : Source() { abstract override func Make(): Source }
            open class Box : Shape() { override func Make(): Text = Text() }
            class Crate : Box() { final override func Make(): Upper = Upper() }
            func Main() {
                Print("${Text().Show()}, ${Upper().Show()}, ${Upper().Make().Length}")
                let crate = Crate()
                let box: Box = crate
                let shape: Shape = crate
                let source: Source = crate
                Print("${crate.Make().Show()}, ${box.Make().Show()}, ${shape.Make().Show()}, ${source.Make().ToString()}")
            }
            """,
            "made text, made UPPER, 5\nmade UPPER, made UPPER, made UPPER, Upper\n");

    /// <summary>
    /// Silk and .NET code see the overrides of <c>ToString</c> and <c>GetHashCode</c>, also when a .NET base class has
    /// overridden the method before.
    /// </summary>
    [Fact]
    public Task OverridesOfAny_AreUsedByPrintTextAndDotNet()
        => AssertRunsAsync(
            """
            open class Point(let X: Int) {
                override func ToString(): String = "P$X"
                override func GetHashCode(): Int = X * 31
            }
            open class Five : Point(5)
            class Loud : Five() { override func ToString() = "LOUD" }
            class Writer : System.IO.StringWriter() { override func ToString(): String = "writer" }
            func Main() {
                let p = Point(2)
                let any: Any = Loud()
                Print(p)
                Print("$p ${p.ToString()} $any ${any.ToString()} " + p)
                Print(System.String.Concat(p, Five()))
                Print("${any.GetHashCode()} ${Five().GetHashCode()}")
                let writer: System.IO.TextWriter = Writer()
                Print("$writer ${writer.ToString()} ${Writer().ToString()}")
            }
            """,
            "P2\nP2 P2 LOUD LOUD P2\nP2P5\n155 155\nwriter writer writer\n");

    /// <summary>
    /// The runtime has both methods as virtual and final, but only one was virtual in C#.
    /// </summary>
    [Fact]
    public void DotNetMethodThatIsFinal_CannotBeOverridden()
        => AssertDiagnostics(
            TestReferences.WithLibrary,
            """
            class Statue : System.Monument() {
                override func ToString(): String = "statue"
                override func CompareTo(other: Any): Int = 1
            }
            func Main() { Print(Statue()) }
            """,
            "SILK2196 2:19: Cannot override 'Monument.ToString' because it is marked 'final'",
            "SILK2196 3:19: Cannot override 'Monument.CompareTo' because it is not virtual in .NET");

    [Fact]
    public void DotNetMethodThatHidesOneOfAny_CannotBeOverriddenYet()
        => AssertDiagnostics(
            TestReferences.WithLibrary,
            "class Arrow : System.Signpost() { override func ToString(): String = \"arrow\" }\nfunc Main() { Arrow() }",
            "SILK2015 1:49: Overriding a method of a .NET class is not yet supported by the compiler");

    /// <summary>
    /// The <c>$default</c> method that fills in an argument, and an <c>internal</c> method, which .NET code cannot override.
    /// </summary>
    [Fact]
    public Task OpenMethodWithDefaultsOrLessVisibility_CanBeCalled()
        => AssertRunsAsync(
            """
            open class A(let Step: Int) {
                open func Next(n: Int = Step): Int = n + 1
                internal open func Inner(): String = "A"
            }
            class B : A(5) { override func Inner(): String = "B" }
            func Main() {
                let a: A = B()
                Print("${a.Next()} ${a.Next(1)} ${a.Inner()}")
            }
            """,
            "6 2 B\n");
}

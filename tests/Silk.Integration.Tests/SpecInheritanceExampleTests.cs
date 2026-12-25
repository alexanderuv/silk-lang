using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// The examples of sections 4.3, 4.4, 4.7, 4.10 and 10.5 of the language specification that show inheritance and interfaces,
/// with calls that show what their comments say. The lines marked <c>ERROR</c> are in tests of their own. Other tests run
/// "Calling the Base Constructor", "Explicit Implementation" and "Structs and Interfaces".
/// </summary>
public sealed class SpecInheritanceExampleTests
{
    // "Overriding Members", with the class that has the error left out
    private const string Rect = """
        open class Rect(let W: Double, let H: Double)
        class Tile(size: Double) : Rect(size, size) // OK: size is only a parameter
        """;

    // "Methods Named like Accessors"
    private const string Readers = """
        interface Reader { func get_Next(): Int = 0 }
        interface Counter { let Next: Int }
        """;

    // "Diamond Problem Resolution", with the interfaces only
    private const string Diamond = """
        interface A {
            func Test(): String = "A"
        }

        interface B {
            func Test(): String = "B"
        }
        """;

    // "Abstract Classes"
    private const string Shapes = """
        abstract class Shape {
            abstract func Area(): Double
            abstract func Perimeter(): Double

            func Describe(): String = "Area: ${Area()}, Perimeter: ${Perimeter()}"
        }

        class Circle(let Radius: Double) : Shape() {
            override func Area() = Math.PI * Radius * Radius
            override func Perimeter() = 2 * Math.PI * Radius
        }
        """;

    [Fact]
    public Task ClassInheritance() => AssertRunsAsync("""
        open class Animal(let Name: String) {
            open func Speak(): String = "..."
        }

        class Dog(name: String) : Animal(name) {
            override func Speak(): String = "Woof!"
        }

        func Main() {
            let animals: Animal = Dog("Rex")
            Print("${animals.Name} ${animals.Speak()} ${Animal("Tom").Speak()}")
        }
        """, "Rex Woof! ...\n");

    [Fact]
    public Task OverrideWithAMoreSpecificReturnType() => AssertRunsAsync("""
        open class Animal { open func Clone(): Animal = Animal() }
        class Dog : Animal() { override func Clone(): Dog = Dog() }

        func Main() {
            let dog: Dog = Dog().Clone()
            let animal: Animal = dog
            Print("$dog ${animal.Clone()}")
        }
        """, "Dog Dog\n");

    [Fact]
    public Task PlainParameter_HidesNoProperty() => AssertRunsAsync($$"""
        {{Rect}}
        func Main() { Print("${Tile(2.0).W} ${Tile(2.0).H}") }
        """, "2 2\n");

    [Fact]
    public void PropertyOfASubclass_HidesAnInheritedOne() => AssertDiagnostics($$"""
        {{Rect}}
        class Square(let W: Double) : Rect(W, W)
        func Main() { }
        """, "SILK2200 3:18: Property 'W' would hide 'Rect.W'; write 'W: Double' without 'let' for a plain constructor parameter");

    [Fact]
    public Task InterfaceImplementation() => AssertRunsAsync("""
        interface Drawable {
            func Draw()                          // Abstract method

            func GetColor(): String = "black"    // Default implementation
        }

        interface Named {
            let Name: String                    // Abstract property
        }

        class Circle(override let Name: String) : Drawable, Named {
            override func Draw() {
                Print("Drawing circle: $Name")
            }
        }

        func Main() {
            let circle = Circle("unit")
            circle.Draw()
            Print(circle.GetColor())
        }
        """, "Drawing circle: unit\nblack\n");

    [Fact]
    public Task InterfaceMembers() => AssertRunsAsync("""
        interface Named {
            let Name: String                 // abstract, needs a getter
            var Nick: String                 // abstract, needs a getter and a setter
            var Label: String                // default
                get() = "<$Name>"
        }

        class Person(override let Name: String, override var Nick: String) : Named

        func Main() {
            let named: Named = Person("Ann", "A")
            named.Nick += "!"
            Print("${named.Name} ${named.Nick} ${named.Label}")
        }
        """, "Ann A! <Ann>\n");

    [Fact]
    public Task OverrideInAnInterface() => AssertRunsAsync("""
        interface Top { func Name(): String = "top" }
        interface Left : Top { override func Name(): String = "left" }

        class C : Left

        func Main() {
            let top: Top = C()
            Print("${top.Name()} ${C().Name()}")
        }
        """, "left left\n");

    [Fact]
    public Task MethodNamedLikeAnAccessor_IsImplementedExplicitly() => AssertRunsAsync($$"""
        {{Readers}}
        class Lines : Reader, Counter {
            override let Next: Int = 1
            override func Reader.get_Next(): Int = 2
        }

        func Main() { Print("${Lines().Next} ${(Lines() as Reader).get_Next()}") }
        """, "1 2\n");

    [Fact]
    public void MethodNamedLikeAnAccessor_IsNotImplementedByTheProperty() => AssertDiagnostics($$"""
        {{Readers}}
        class Lines : Reader, Counter {
            override let Next: Int = 1
        }
        func Main() { }
        """, "SILK2330 4:18: The getter of 'Lines.Next' cannot implement the method 'Reader.get_Next'; implement it explicitly, as 'override func Reader.get_Next'");

    [Fact]
    public Task DiamondProblemResolution() => AssertRunsAsync($$"""
        {{Diamond}}

        class C : A, B {
            override func Test(): String = super<A>.Test() + super<B>.Test()
        }

        func Main() { Print(C().Test()) }
        """, "AB\n");

    [Fact]
    public void DiamondProblemResolution_WithoutTheOverride() => AssertDiagnostics($$"""
        {{Diamond}}
        class C : A, B
        func Main() { }
        """, "SILK2267 8:14: 'C' inherits 'Test' from both 'A' and 'B'; override it to choose one");

    [Fact]
    public Task AbstractClasses() => AssertRunsAsync($$"""
        {{Shapes}}

        func Main() {
            let shape: Shape = Circle(1.0)
            Print(shape.Describe())
        }
        """, "Area: 3.141592653589793, Perimeter: 6.283185307179586\n");

    /// <summary>
    /// What rules 4.23 and 4.24 do not allow.
    /// </summary>
    [Fact]
    public void AbstractClasses_CreatedOrLeftIncomplete() => AssertDiagnostics($$"""
        {{Shapes}}
        class Point : Shape() { override func Area() = 0.0 }
        func Main() { Shape() }
        """,
        "SILK2198 12:7: 'Point' does not implement 'Shape.Perimeter(): Double'",
        "SILK2075 13:15: Cannot create 'Shape' because it is an abstract class");

    [Fact]
    public Task MembersAndBaseClasses() => AssertRunsAsync("""
        open class Base {
            func M(text: String): String = "Base"
        }

        class Derived : Base() {
            func M(value: Any): String = "Derived"
        }

        func Main() { Print(Derived().M("hi")) }
        """, "Derived\n");

    [Fact]
    public Task MembersOfExtendingInterfaces() => AssertRunsAsync("""
        interface Shape { func Scale(by: Int): String = "Shape" }
        interface Solid : Shape { func Scale(by: Long): String = "Solid" }
        class Cube : Solid

        func Main() {
            let solid: Solid = Cube()
            Print("${solid.Scale(2)} ${Cube().Scale(2)}")
        }
        """, "Solid Solid\n");

    [Fact]
    public Task MethodOfSeveralInterfaces() => AssertRunsAsync("""
        interface Reader { func Open(path: String): Int }
        interface Writer { func Open(file: String): Int }
        interface Stream : Reader, Writer
        class File : Stream { override func Open(name: String): Int = name.Length }

        func Use(stream: Stream) {
            Print(stream.Open(path: "a"))
            Print(stream.Open(file: "ab"))
        }

        func Main() { Use(File()) }
        """, "1\n2\n");

    /// <summary>
    /// "Implementing .NET Types".
    /// </summary>
    [Fact]
    public Task DotNetTypes() => AssertRunsAsync("""
        class Resource(let Name: String) : System.IDisposable {
            override func Dispose() { Print("$Name closed") }
        }

        class MyError(message: String, let Code: Int) : System.Exception(message) {
            override var Message: String
                get() = "${super.Message} ($Code)"
        }

        func Main() {
            let resource: IDisposable = Resource("file")
            resource.Dispose()
            let error: Exception = MyError("failed", 7)
            Print(error.Message)
        }
        """, "file closed\nfailed (7)\n");
}

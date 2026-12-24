using Silk.Testing;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// The results of overloads, conditionals and comparisons of related classes and interfaces at run time (rules 4.17.2,
/// 5.5.4, 5.5.6, 5.9.2 and 5.10.5). The fixture <c>related-types.silk</c> uses them in a program.
/// </summary>
public sealed class RelatedTypeTests
{
    private const string Types = """
        interface Named { let Name: String }
        interface Shape { func Area(): Int
            func Twice(): Int = Area() * 2 }
        open class Animal(override let Name: String) : Named
        class Dog(name: String = "dog") : Animal(name)
        class Cat : Animal("cat")
        class Rect(let W: Int, let H: Int) : Shape, Named {
            override let Name: String = "rect"
            override func Area(): Int = W * H
        }
        class Circle(let R: Int) : Shape {
            override func Area(): Int = 3 * R * R
        }

        """;

    private const string StructTypes = $"{Types}struct Square(var Side: Int) : Shape {{ override func Area(): Int = Side * Side }}\n";

    private static Task AssertBodyRunsAsync(string body, string expectedOutput)
        => AssertRunsAsync($"{Types}func Main() {{\n{body}\n}}", expectedOutput);

    /// <summary>
    /// Functions, methods and constructors are chosen by the static type of the argument.
    /// </summary>
    [Fact]
    public Task Overload_IsChosenByTheStaticType() => AssertRunsAsync($$"""
        {{Types}}func Show(x: Any): String = "any"
        func Show(x: Named): String = "named"
        func Show(x: Animal): String = "animal"
        func Show(x: Dog): String = "dog"
        class Shows {
            let From: String
            init(x: Any) { From = "any" }
            init(x: Animal) { From = "animal" }
            func Show(x: Animal): String = "animal"
            func Show(x: Shape): String = "shape"
        }
        func Main() {
            let dog = Dog()
            let animal: Animal = dog
            let any: Any = dog
            Print("${Show(dog)} ${Show(animal)} ${Show(animal as Named)} ${Show(any)} ${Show(Cat())} ${Show(Rect(1, 1))} ${Show(1)}")
            Print("${Shows(dog).From} ${Shows(any).From} ${Shows(1).From} ${Shows(1).Show(dog)} ${Shows(1).Show(Circle(1))}")
            Print("${Show(any is Dog ? dog : animal)} ${Show(any is Dog ? dog : Cat())} ${Show(any is Dog ? dog : Rect(1, 1))}")
        }
        """, "dog animal named any animal named any\nanimal any any animal shape\nanimal animal named\n");

    [Fact]
    public Task Overloads_OfTwoInterfaces_AreToldApartByACast() => AssertRunsAsync($$"""
        {{Types}}func Show(x: Named): String = "named ${x.Name}"
        func Show(x: Shape): String = "shape ${x.Area()}"
        func Main() {
            let rect = Rect(2, 3)
            Print("${Show(rect as Named)} ${Show(rect as Shape)}")
        }
        """, "named rect shape 6\n");

    /// <summary>
    /// The object is the one that its branch gives, whichever type the conditional has.
    /// </summary>
    [Fact]
    public Task Conditional_GivesTheObjectOfItsBranch() => AssertBodyRunsAsync("""
        let dog = Dog()
        let animal: Animal = Cat()
        for i in 0..<2 {
            let isFirst = i == 0
            let a = if isFirst { dog } else { animal }
            let b = isFirst ? animal : dog
            let c = when i { 0 -> dog; else -> animal }
            Print("${a.Name} ${b.Name} ${c.Name} ${a === dog} ${b === animal} ${c === a}")
        }
        """, "dog cat dog true true true\ncat dog cat false false true\n");

    /// <summary>
    /// The type that is expected of a conditional can come from a local, a parameter, a return type, a property, an
    /// assignment, a default value or the arguments of a base constructor.
    /// </summary>
    [Fact]
    public Task Conditional_ConvertsItsBranchesToTheTypeThatItsUseExpects() => AssertRunsAsync($$"""
        {{Types}}open class Holder(let First: Shape, let Pet: Animal) {
            var Second: Shape = First.Area() > 2 ? Rect(1, 1) : Circle(1)
            func Swap(c: Bool) { Second = c ? Circle(3) : Rect(3, 3) }
            override func ToString(): String = "${First.Area()} ${Second.Area()} ${Pet.Name}"
        }
        class Chosen(c: Bool) : Holder(c ? Rect(1, 2) : Circle(1), if c { Dog() } else { Cat() })
        var Last: Shape = true ? Rect(4, 4) : Circle(4)
        func AreaOf(shape: Shape = true ? Rect(1, 9) : Circle(1)): Int = shape.Area()
        func Both(first: Shape, factor: Int, second: Shape): Int = first.Area() * factor + second.Area()
        func Choose(c: Bool): Shape { return if c { Rect(1, 1) } else { Circle(1) } }
        func Early(n: Int): Shape = when n { 0 -> Rect(1, 5); 1 -> { return Circle(5) }; else -> n > 5 ? Rect(1, n) : Circle(n) }
        func Main() {
            for i in 0..<2 {
                let c = i == 0
                let chosen = Chosen(c)
                Print(chosen)
                chosen.Swap(c)
                Print(chosen)
                Print("${Choose(c).Area()} ${AreaOf()} ${AreaOf(c ? Rect(2, 2) : Circle(2))} ${(c ? Choose(c) : Circle(9)).Twice()}")
                // Named arguments run in the order they are written in, but are passed in that of the parameters.
                Print(Both(second: c ? Rect(1, 1) : Circle(1), factor: 10, first: when { c -> Circle(1); else -> Rect(1, 2) }))
                let any: Any = c ? 1 : Dog()
                Print("${any is Int} ${any is Dog}")
                let text: Any = when { c -> Rect(1, 1); else -> "text" }
                Print(text)
            }
            Print("${Last.Area()} ${Early(0).Area()} ${Early(1).Area()} ${Early(2).Area()} ${Early(7).Area()}")
        }
        """, """
        2 3 dog
        2 27 dog
        1 9 4 2
        31
        true false
        Rect
        3 1 cat
        3 9 cat
        3 9 12 486
        23
        false true
        text
        16 5 75 12 7

        """);

    /// <summary>
    /// A class and a struct meet in a conditional of an interface, which boxes the struct.
    /// </summary>
    [Fact]
    public Task ClassAndStruct_MeetInAConditional() => AssertRunsAsync("""
        class Tile : Piece()
        func Choose(c: Bool): INamed = c ? Tile() : Marker(3)
        func ChooseAny(c: Bool): Any = when { c -> Tile(); else -> Marker(3) }
        func Main() {
            Print("${Choose(true).Name} ${Choose(false).Name}")
            Print("${ChooseAny(true) is Tile} ${(ChooseAny(false) as Marker).Rank}")
        }
        """, "Piece Marker\ntrue 3\n", WithLibrary);

    [Fact]
    public Task Equality_OfRelatedObjects_ComparesThem() => AssertBodyRunsAsync("""
        let dog = Dog()
        let animal: Animal = dog
        let named: Named = dog
        Print("${dog == animal} ${animal == dog} ${dog != animal} ${animal != dog} ${named == dog} ${animal == named}")
        let other: Animal = Dog()
        Print("${dog == other} ${other == dog} ${dog != other} ${other != dog} ${named == other} ${other == named}")
        """, "true true false false true true\nfalse false true true false false\n");

    /// <summary>
    /// <c>Loose</c> equals everything, while <c>Pebble</c> inherits an <c>Equals</c> that compares references.
    /// </summary>
    [Fact]
    public Task Equality_CallsEqualsOfTheLeftOperand() => AssertRunsAsync("""
        class Pebble : Strict()
        func Main() {
            let loose = Loose()
            let strict: Strict = Pebble()
            Print("${loose == strict} ${strict == loose} ${loose != strict} ${strict != loose}")
            Print(when loose { strict -> "equal"; else -> "different" })
            Print(when strict { loose -> "equal"; else -> "different" })
        }
        """, "true false false true\nequal\ndifferent\n", WithLibrary);

    [Fact]
    public Task When_ComparesItsSubjectWithValuesOfRelatedTypes() => AssertRunsAsync($$"""
        {{Types}}struct Point(let X: Int)
        let Rex: Dog = Dog("Rex")
        func Know(animal: Animal): String = when animal { Rex -> "Rex"; Dog("Rex") -> "another Rex"; else -> animal.Name }
        func Kind(x: Any): String = when x {
            1, 2 -> "small"
            3L -> "long three"
            2.5 -> "two and a half"
            "a" -> "letter"
            'a' -> "char"
            true -> "yes"
            Point(1) -> "point"
            Rex -> "Rex"
            else -> "else"
        }
        func Main() {
            Print("${Know(Rex)} ${Know(Dog("Rex"))} ${Know(Cat())}")
            Print("${Kind(1)}, ${Kind(2)}, ${Kind(3)}, ${Kind(3L)}, ${Kind(2.5)}, ${Kind("a")}, ${Kind('a')}")
            Print("${Kind(true)}, ${Kind(false)}, ${Kind(Point(1))}, ${Kind(Point(2))}, ${Kind(Rex)}, ${Kind(Cat())}")
        }
        """, "Rex Rex cat\nsmall, small, else, long three, two and a half, letter, char\nyes, else, point, else, Rex, else\n");

    /// <summary>
    /// An object is the same one through its class, its base class and its interfaces, and an object of a class that does
    /// not have the interface is not.
    /// </summary>
    [Fact]
    public Task ReferenceEquality_IsThatOfTheObject_WhateverItsType() => AssertBodyRunsAsync("""
        let dog = Dog()
        let animal: Animal = dog
        let named: Named = dog
        Print("${dog === dog} ${dog === animal} ${animal === dog} ${dog === named} ${named === dog} ${animal === named} ${dog !== animal}")
        let shape: Shape = Rect(1, 1)
        let alike: Animal = Dog()
        Print("${animal === shape} ${shape === animal} ${named === shape} ${dog === alike} ${animal !== shape}")
        """, "true true true true true true false\nfalse false false false true\n");

    /// <summary>Each conversion of a struct to an interface makes an object of its own, and they are equal.</summary>
    [Fact]
    public Task ReferenceEquality_OfTwoConversionsOfOneStruct_IsFalse() => AssertRunsAsync("""
        func Main() {
            let marker = Marker(1)
            let first: INamed = marker
            let second: INamed = marker
            let copy = first
            Print("${first === second} ${first == second} ${first === copy} ${marker == first}")
        }
        """, "false true true true\n", WithLibrary);

    /// <summary>
    /// A struct of the program is boxed where it meets a class, also when the interface is the type of the other branch
    /// and not an expected one.
    /// </summary>
    [Fact]
    public Task StructOfTheProgram_MeetsAClassInAConditional() => AssertRunsAsync(StructTypes + """
        func Choose(c: Bool): Shape = c ? Rect(1, 2) : Square(3)
        func Main() {
            let rect: Shape = Rect(1, 1)
            for i in 0..<2 {
                let c = i == 0
                var square = Square(4)
                let a: Shape = if c { square } else { Rect(2, 5) }
                let b: Shape = when i { 0 -> Rect(2, 5); else -> square }
                let d: Any = c ? square : Rect(1, 1)
                let e = c ? square : rect
                square.Side = 9
                Print("${Choose(c).Area()} ${a.Area()} ${b.Area()} ${d is Square} ${e.Area()}")
            }
        }
        """, "2 16 10 true 16\n9 10 16 false 1\n");

    /// <summary>
    /// Two conversions of a struct give two objects, which are equal, and the struct is compared with both by its value.
    /// </summary>
    [Fact]
    public Task StructOfTheProgram_IsEqualToButNotTheSameAsItsOtherConversion() => AssertRunsAsync(StructTypes + """
        func Show(x: Any): String = "any"
        func Show(x: Shape): String = "shape"
        func Main() {
            let square = Square(2)
            let first: Shape = square
            let second: Shape = square
            let same = first
            Print("${first === second} ${first !== second} ${first === same} ${first == second}")
            Print("${square == first} ${first == square} ${first == Square(3)}")
            Print(when first { Square(3) -> "three"; square -> "two"; else -> "none" })
            Print("${Show(square)} ${Show(square as Any)}")
        }
        """, "false true true true\ntrue true false\ntwo\nshape any\n");
}

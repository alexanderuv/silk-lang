using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// The properties that the body of a class declares: what they store, and the accessors
/// that the program writes for them.
/// </summary>
public sealed class ClassPropertyTests
{
    [Fact]
    public Task StoredProperty_HasAnAnnotationAnInitializerOrBoth() => AssertRunsAsync("""
        class Person(let Name: String) {
            let Kind = "person"
            var Age: Int = 0
            var Greeting = "Hi $Name"
            let Big: Long = 5
            let Small: Byte = 5
            let Wide: Double = if Name == "Ada" { 1 } else { 2.5 }
        }
        func Main() {
            let p = Person("Ada")
            p.Age += 36
            p.Greeting = p.Greeting + "!"
            Print("${p.Kind} ${p.Age} ${p.Greeting} ${p.Big} ${p.Small} ${p.Wide}")
            let long: Long = p.Big
            let byte: Byte = p.Small
            Print(Person("Bob").Age)
        }
        """, "person 36 Hi Ada! 5 5 1\n0\n");

    [Fact]
    public Task Initializers_RunOncePerObject_InSourceOrder_AndSeeWhatIsAssignedBefore() => AssertRunsAsync("""
        class A(start: Int, let Step: Int) {
            let First: Int = Trace(start)
            let Second = Trace(First + Step)
            let Third = Trace(self.Second + (self).Step)
        }
        func Trace(n: Int): Int { Print(n); return n }
        func Main() {
            let a = A(1, 10)
            Print(a.First + a.Third)
            A(5, 0)
        }
        """, "1\n11\n21\n22\n5\n5\n5\n");

    [Fact]
    public Task ConstructorParameter_HidesThePropertyOfItsNameInInitializers() => AssertRunsAsync("""
        class P(name: String, count: Int = 2) {
            let name: String = name + "!"
            let count = count * 2
            func Show() { Print("$name $count") }
        }
        func Main() { P("Ada").Show() }
        """, "Ada! 4\n");

    [Fact]
    public Task Initializer_TakesConditionalsAndCalls_AndADotNetExceptionPassesThrough() => AssertRunsAsync("""
        import System.Text.StringBuilder
        class A(n: Int) {
            let Size = when n { 0 -> "none"; 1, 2 -> "few"; else -> "many" }
            let Text = StringBuilder("x").Append(n).ToString()
            let Sum = if n > 1 {
                var total = 0
                for i in 1...n { total += i }
                total
            } else { 0 }
        }
        class B { let N = Int.Parse("4") }
        func Main() {
            let a = A(4)
            Print("${a.Size} ${a.Text} ${a.Sum} ${A(0).Size} ${B().N}")
        }
        """, "many x4 10 none 4\n");

    [Fact]
    public Task Getter_RunsOnEveryRead_AndSeesTheCurrentState() => AssertRunsAsync("""
        class Rectangle(var Width: Int, let Height: Int) {
            var Area: Int
                get() = Width * Height
            var Half: Int
                get() {
                    Print("half")
                    if Area > 10 { return Area / 2 }
                    return 0
                }
        }
        func Main() {
            let r = Rectangle(2, 3)
            Print(r.Area)
            r.Width = 10
            Print(r.Area)
            Print(r.Half + r.Half)
        }
        """, "6\n30\nhalf\nhalf\n30\n");

    [Theory]
    [InlineData("var Limit: Int = 1 get() = field set(value) { field = value }")]
    [InlineData("var Limit: Int = 1\n    get() = field\n    set(v: Int) { field = v }")]
    [InlineData("var Limit: Int = 1\n\n    set(limit) { field = limit }\n    get() { return field }")]
    [InlineData("var Limit = 1 set(v) = Store(v) get\nvar Stored: Int = 0\nfunc Store(n: Int) { Stored = n }", "1")]
    [InlineData("var Limit = 1\n    get\n    set")]
    [InlineData("var Limit = 1 get")]
    [InlineData("var Limit = 1 set")]
    public Task Accessors_MayBeWrittenInAnyOrderAndLayout(string property, string after = "7") => AssertRunsAsync($$"""
        class A {
            {{property}}
        }
        func Main() {
            let a = A()
            Print(a.Limit)
            a.Limit = 7
            Print(a.Limit)
        }
        """, $"1\n{after}\n");

    [Fact]
    public Task CustomSetter_KeepsTheOldValue_WhenItDoesNotAssignField() => AssertRunsAsync("""
        class Rectangle {
            var Scale: Double = 1.0
                set(value) {
                    if value > 0 { field = value }
                }
        }
        func Main() {
            let r = Rectangle()
            r.Scale = 2.5
            r.Scale = -1.0
            Print(r.Scale)
        }
        """, "2.5\n");

    [Fact]
    public Task Field_IsAVariableInBothAccessors() => AssertRunsAsync("""
        struct Counter(var Count: Int) {
            mutating func Add(n: Int) { Count += n }
        }
        class A {
            var Reads: Int = 0
                get() { field += 1; return field }
                set(v) { field = v * 10; field++ }
            var Held: Counter = Counter(0)
                get() {
                    field.Count += 1
                    field.Add(10)
                    return field
                }
            var Text: String = "a"
                get() = "$field ${field.Length}"
        }
        func Main() {
            let a = A()
            Print("${a.Reads} ${a.Reads}")
            a.Reads = 5
            Print(a.Reads)
            Print("${a.Held.Count} ${a.Held.Count}")
            Print(a.Text)
        }
        """, "1 2\n52\n11 22\na 1\n");

    [Fact]
    public Task FieldOfALet_IsReadByItsGetter() => AssertRunsAsync("""
        struct Pair(let A: Int, let B: Int) { func Sum(): Int = A + B }
        class C {
            let E: Int = 1 get() = field + 1
            let P: Pair = Pair(1, 2) get() { Print(field.Sum() + field.A); return field }
        }
        func Main() {
            let c = C()
            Print(c.E)
            Print(c.P.B)
        }
        """, "2\n4\n2\n");

    [Theory]
    [InlineData("var A: Int = 0", "a.A = 3; Print(a.A)", "3\n")]
    [InlineData("var A: Int = 4\nvar B: Int\nget() = A * 2", "Print(a.B); a.A = 5; Print(a.B)", "8\n10\n")]
    [InlineData("var C: Int = 0\nget() = field * 2", "a.C = 3; Print(a.C)", "6\n")]
    [InlineData("var A: Int = 0\nvar D: Int\nget() = A\nset(v) { A = v }", "a.D = 3; Print(a.A)", "3\n")]
    [InlineData("let E: Int = 1\nget() = field + 1", "Print(a.E)", "2\n")]
    public Task GeneratedPartsOfAProperty_FollowFromItsAccessors(string members, string statements, string output)
        => AssertRunsAsync($"class T {{\n{members}\n}}\nfunc Main() {{\nlet a = T()\n{statements}\n}}", output);

    [Fact]
    public Task NameOfThePropertyInItsAccessor_RunsTheAccessorAgain() => AssertRunsAsync("""
        class A {
            var Limit: Int = 0
                set(value) {
                    Print("set $value")
                    if value > 10 { Limit = 10 } else { field = value }
                }
            var Depth: Int = 3
                get() {
                    if field == 0 { return 0 }
                    field -= 1
                    return self.Depth + 1
                }
        }
        func Main() {
            let a = A()
            a.Limit = 99
            Print(a.Limit)
            Print(a.Depth)
        }
        """, "set 99\nset 10\n10\n3\n");

    [Fact]
    public Task Field_IsAnOrdinaryName_OutsideAccessors() => AssertRunsAsync("""
        class Named {
            var field: Int = 1
            var Twice: Int = 5
                get() = self.field * 2 + field
            func Add(n: Int): Int { let sum = field + n; return sum }
        }
        class Called(let N: Int) {
            func field(): Int = N
            func Use(): Int = field()
        }
        func field(field: Int): Int = field + 1
        func Main() {
            let field = 1
            Print(field)
            Print(Named().Twice)
            Print(Named().Add(4))
            Print(Called(8).Use())
            for field in 1...1 { Print("$field") }
            Other()
        }
        func Other() { Print(field(6)) }
        """, "1\n7\n5\n8\n1\n7\n");

    [Fact]
    public Task PropertyNamedField_HasAccessorsOfItsOwn() => AssertRunsAsync("""
        class A {
            var field: Int = 1
                get() = field * 10
                set(v) { field = v + 1 }
        }
        func Main() { let a = A(); a.field = 4; Print(a.field) }
        """, "50\n");

    [Fact]
    public Task TypeOfAProperty_IsInferredThroughLaterPropertiesAndFunctions() => AssertRunsAsync("""
        func Main() {
            Print(First().ToInt() + 1)
            Print(A().Text.Length)
        }
        func First() = A().Number
        class A {
            let Text = Name() + "!"
            let Number = B().Value
            func Same() = Number
        }
        func Name() = "abc"
        class B { let Value = 41L }
        """, "42\n4\n");

    [Fact]
    public Task PropertiesOfAnObject_AreUsedLikeThoseOfTheConstructor() => AssertRunsAsync("""
        struct Item(var Count: Int)
        class Box {
            var Item: Item = Item(1)
            var N: Int = 1
            var Text = "a"
        }
        func Get(b: Box): Box { Print("get"); return b }
        func Main() {
            let b = Box()
            b.Item.Count += 4
            Print(b.Item.Count)
            Get(b).N += 2
            Print("${b.N++} ${++b.N}")
            b.Text += "b"
            Print(b.Text)
        }
        """, "5\nget\n3 5\nab\n");

    [Fact]
    public Task AccessorBody_HasLocalsLoopsAndNamedArguments() => AssertRunsAsync("""
        class A(let N: Int) {
            var Sum: Int
                get() {
                    var total = 0
                    for i in 1...N {
                        if i == 3 { continue }
                        total = Add(b: i, a: total)
                    }
                    return total
                }
            var Kind: String
                get() = when N { 1 -> "one"; else -> "more" }
            func Add(a: Int, b: Int = 1): Int = a + b
        }
        func Main() { Print("${A(4).Sum} ${A(1).Kind} ${A(2).Kind}") }
        """, "7 one more\n");

    [Fact]
    public void Errors_InPropertyDeclarations() => AssertDiagnostics("""
        class A {
            var A1 get() = 1
            let A2
            let A3: Unit = Print(1)
            let A4 = Print(1)
            let A5: Int get() = 1
            let A6: Int = 0 set(v) { field = v }
            var A7: Int = 1 get() = 2
            var A8: Int set(v) { field = v }
            let A9: Int
            var B1: Byte = 300
            var B2: Int = "a"
            var B3: Int = 0 set(v: Long) { field = 1 }
            let B4: Int = 1 get() { field = 2; return field }
            var B5: Int = 0 set(v) { return 1 }
            var B6: Int get() { if A9 > 1 { return 1 } }
            var B7: Int get() { return }
            let B8: Int = if true { return } else { 1 }
        }
        func Main() { A() }
        """,
        "SILK2130 2:9: Property 'A1' must have a type annotation because it has no initializer",
        "SILK2130 3:9: Property 'A2' must have a type annotation because it has no initializer",
        "SILK2133 4:9: Property 'A3' cannot have type 'Unit'",
        "SILK2133 5:9: Property 'A4' cannot have type 'Unit'",
        "SILK2134 6:5: Property 'A5' is computed and must be declared with 'var'",
        "SILK2135 7:21: A 'let' property cannot have a setter; declare 'A6' with 'var'",
        "SILK2136 8:19: Property 'A7' cannot have an initializer because it has no backing field",
        "SILK2137 9:9: Property 'A8' must have an initializer because it has a backing field and a custom setter",
        "SILK2012 11:20: Integer literal '300' is out of range for type 'UInt8'",
        "SILK2009 12:19: Cannot convert type 'String' to 'Int'",
        "SILK2139 13:28: The setter's parameter must have the property's type 'Int'",
        "SILK2141 14:29: Cannot assign to 'field' because property 'B4' is declared with 'let'",
        "SILK2009 15:37: Cannot convert type 'Int' to 'Unit'",
        "SILK2142 16:17: The getter of 'B6' must return a value of type 'Int'",
        "SILK2142 17:25: The getter of 'B7' must return a value of type 'Int'",
        "SILK2145 18:29: 'return' is not allowed in a property initializer");

    [Fact]
    public void Errors_InUsesOfProperties() => AssertDiagnostics("""
        struct S(var X: Int)
        class A {
            var Computed: S get() = S(1)
            let Fixed: S = S(1)
            let E: S = S(1) get() { field.X = 2; return field }
            var Called: Int = 1 get() = field(2)
        }
        func Main() {
            let a = A()
            a.Computed = S(2)
            a.Computed.X = 2
            a.Fixed = S(2)
            a.Fixed.X = 2
            a.Fixed()
            a.Missing
        }
        """,
        "SILK2087 5:35: Cannot change 'X' because 'E' is declared with 'let'; declare it with 'var' to allow changes",
        "SILK2058 6:33: 'field' is a backing field of type 'Int' and cannot be called",
        "SILK2085 10:7: Cannot assign to 'A.Computed' because it has no setter",
        "SILK2087 11:16: Cannot change 'X' because property 'Computed' has no setter",
        "SILK2022 12:7: Cannot assign to 'Fixed' because it is declared with 'let'; declare it with 'var' to allow changes",
        "SILK2087 13:13: Cannot change 'X' because 'Fixed' is declared with 'let'; declare it with 'var' to allow changes",
        "SILK2058 14:7: 'Fixed' is a property of type 'S' and cannot be called",
        "SILK2065 15:7: The type 'A' has no member named 'Missing'");

    [Fact]
    public void MalformedAccessors_AreReportedAlone() => AssertDiagnostics("""
        class C {
            var A: Int { get() = 1 }
            var B: Int get() = 1 get() = 2
            var D: Int get { return 1 }
            var E: Int = 0 set { }
            var F: Int = "a"
            func G(): Int = A + B + D + E + F + H
            var H: Int = 0 set() { }
            var I: Int = 0 set(v) { } set(v) { }
            var J: Int get()
            var K: Int = "x"
        }
        func Main() { C().A = 2 }
        """,
        "SILK1014 2:16: Expected member declaration, got '{'",
        "SILK1023 3:26: A property can have only one 'get'",
        "SILK1001 4:20: Expected '(', got '{'",
        "SILK1001 5:24: Expected '(', got '{'",
        "SILK1007 8:24: Expected parameter name, got ')'",
        "SILK1023 9:31: A property can have only one 'set'",
        "SILK1001 11:5: Expected '{', got 'var'");

    [Fact]
    public void VisibilityOfAGetter_IsAnError() => AssertDiagnostics("""
        class C {
            var P: Int = 1
                private get
        }
        func Main() { }
        """, "SILK2109 3:9: 'private' does not apply to a getter");

    [Fact]
    public void InitializerThatUsesWhatIsNotAssigned_IsAnError() => AssertDiagnostics("""
        class A {
            let First: Int = 1
            let Own: Int = Own
            let Early: Int = self.Later
            let Later: Int = First
            let Called: Int = F() + self.F()
            let Computed: Int = Area
            let Whole: A = self
            let Text: String = ToString()
            var Area: Int get() = 1
            func F(): Int = 1
        }
        func Main() { A() }
        """,
        "SILK2143 3:20: Property 'Own' must be assigned before it is used",
        "SILK2143 4:27: Property 'Later' must be assigned before it is used",
        "SILK2144 6:23: 'F' cannot be used until property 'Called' is assigned",
        "SILK2144 6:34: 'F' cannot be used until property 'Called' is assigned",
        "SILK2144 7:25: 'Area' cannot be used until property 'Computed' is assigned",
        "SILK2144 8:20: 'self' cannot be used until property 'Whole' is assigned",
        "SILK2144 9:24: 'ToString' cannot be used until property 'Text' is assigned");

    [Fact]
    public void TypesInferredFromOneAnother_AreAnErrorAtEach() => AssertDiagnostics("""
        class C {
            let A = B
            let B = self.A
            let Own = Own
            let Value = F()
            let Fine = 1
        }
        func F() = C().Value
        func Main() { Print(C().Fine + C().A) }
        """,
        "SILK2131 2:9: The type of 'A' cannot be inferred because its initializer depends on it; add a type annotation",
        "SILK2131 3:9: The type of 'B' cannot be inferred because its initializer depends on it; add a type annotation",
        "SILK2131 4:9: The type of 'Own' cannot be inferred because its initializer depends on it; add a type annotation",
        "SILK2131 5:9: The type of 'Value' cannot be inferred because its initializer depends on it; add a type annotation",
        "SILK2028 8:6: The return type of 'F' cannot be inferred because its body depends on it; add a return type annotation");

    /// <summary>A property that is not static means nothing after its type, so nothing depends on it there.</summary>
    [Theory]
    [InlineData("let Full = Config.Full + \"/\"", "SILK2067 2:19: 'Config.Full' is not static; use it through a value of type 'Config'")]
    [InlineData(
        "let A = Config.B; let B = Config.A",
        "SILK2067 2:16: 'Config.B' is not static; use it through a value of type 'Config'",
        "SILK2067 2:34: 'Config.A' is not static; use it through a value of type 'Config'")]
    public void PropertyUsedThroughItsTypeInItsOwnInitializer_IsReportedOnce(string properties, params string[] errors)
        => AssertDiagnostics(
            $$"""
            class Config {
            {{properties}}
            }
            func Main() { }
            """,
            errors);

    [Fact]
    public void FieldDeclaredInAnAccessor_IsAnError_AndNothingFollowsFromIt() => AssertDiagnostics("""
        class A {
            var X: Int
                get() { let field = 1; return field }
            var Y: Int = 0
                set(field) { Print(field) }
            var Z: Int = 0
                get() { for field in 1...2 { Print("$field"); field = 2 }; return field }
            var W: Int = 0
                get() { var field: Int; field += 1; field.Missing; return field }
                set(field) { field = field }
            let V: Int = 0
                get() { let field = 2; field = 3; return "$field" }
        }
        func Main() { A() }
        """,
        "SILK2140 3:21: 'field' is a keyword inside a property accessor and cannot be declared",
        "SILK2140 5:13: 'field' is a keyword inside a property accessor and cannot be declared",
        "SILK2140 7:21: 'field' is a keyword inside a property accessor and cannot be declared",
        "SILK2140 9:21: 'field' is a keyword inside a property accessor and cannot be declared",
        "SILK2140 10:13: 'field' is a keyword inside a property accessor and cannot be declared",
        "SILK2140 12:21: 'field' is a keyword inside a property accessor and cannot be declared");

    [Fact]
    public void Locals_AreCheckedInAccessorsBlocksAndConstructors() => AssertDiagnostics("""
        class A {
            var P: Int
                get() { let n: Int; n = 1; n = 2; return n }
                set(v) { var n: Int; Print(n) }
            init { let n: Int; Print(n); n = 1; n = 2 }
            init(n: Int) { let m: Int; Print(m); m = 1; m = 2 }
        }
        var Top: Int
            get() { let n: Int; n = 1; n = 2; return n }
        func Main() { }
        """,
        "SILK2031 3:36: Cannot assign to 'n' because it is declared with 'let' and may already have been assigned",
        "SILK2030 4:36: Variable 'n' must be assigned before it is used",
        "SILK2030 5:30: Variable 'n' must be assigned before it is used",
        "SILK2031 5:41: Cannot assign to 'n' because it is declared with 'let' and may already have been assigned",
        "SILK2030 6:38: Variable 'm' must be assigned before it is used",
        "SILK2031 6:49: Cannot assign to 'm' because it is declared with 'let' and may already have been assigned",
        "SILK2031 9:32: Cannot assign to 'n' because it is declared with 'let' and may already have been assigned");

    [Fact]
    public void UnreachableCode_IsReportedInAccessorsBlocksAndConstructors() => AssertDiagnostics("""
        class A {
            var P: Int
                get() {
                    return 1
                    Print(1)
                }
                set(v) {
                    return
                    Print(v)
                }
            init {
                if P > 5 {
                    while true {
                    }
                    Print(1)
                }
            }
            init(n: Int) {
                return
                Print(2)
            }
        }

        var Top: Int
            get() {
                return 1
                Print(3)
            }

        func Main() {
        }
        """,
        "SILK2032 5:13: Unreachable code",
        "SILK2032 9:13: Unreachable code",
        "SILK2032 15:13: Unreachable code",
        "SILK2032 20:9: Unreachable code",
        "SILK2032 27:9: Unreachable code");

    [Fact]
    public Task ArrayProperties_AreInferred_ReadAndAssigned() => AssertRunsAsync("""
        class C {
            let P = "a b".Split(" ")
            var Q = "c d e".Split(" ")
            init { Q[0] = "z"; Print("${P.Length} ${Q[0]}") }
        }
        func Main() {
            let c = C()
            c.Q = c.P
            c.Q[1] = "y"
            Print(c.P[1])
        }
        """, "2 z\ny\n");
}

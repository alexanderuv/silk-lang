using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The symbols of the structs that a program declares, and the errors about struct forms and uses
/// of structs that are invalid or not yet supported.
/// </summary>
public sealed class BinderStructTests
{
    private const string Declarations = """
        struct Point(let X: Int, var Y: Int)
        struct Holder(var P: System.Drawing.Point)
        func MakeHolder() = Holder(System.Drawing.Point(1, 2))

        """;

    [Fact]
    public void LetAndVarParameters_BecomeProperties_InOrder()
    {
        var program = AssertNoDiagnostics("namespace A.B\nstruct S(let X: Int, y: Long, var Z: String)\nstruct Empty\nfunc Main() { }");

        Assert.Equal(["A.B.S", "A.B.Empty"], program.Structs.Select(static type => type.FullName));
        var type = program.Structs[0];
        Assert.True(type.IsValueType);
        Assert.Equal(["X", "y", "Z"], Assert.Single(type.Constructors).Parameters.Select(static parameter => parameter.Name));
        Assert.Equal<TypeSymbol>([TypeSymbol.Int, TypeSymbol.Long, TypeSymbol.String], Assert.Single(type.Constructors).Parameters.Select(static parameter => parameter.Type));
        Assert.Equal<TypeSymbol>(type, Assert.Single(type.Constructors).ReturnType);
        Assert.Equal([("X", "get_X", null), ("Z", "get_Z", "set_Z")],
            type.Properties.Select(static property => (property.Name, property.Getter.Name, property.Setter?.Name)));
        Assert.Equal<PropertySymbol?>([type.Properties[0], null, type.Properties[1]], Assert.Single(type.Constructors).Properties);
        Assert.Empty(Assert.Single(program.Structs[1].Constructors).Parameters);
    }

    [Fact]
    public void PropertyRead_IsACallOfItsGetter()
    {
        var program = AssertNoDiagnostics("struct S(let X: Int)\nfunc Main() { let x = S(1).X }");

        var declaration = Assert.IsType<BoundVariableDeclaration>(Assert.Single(MainOf(program).Body.Statements));
        var read = Assert.IsType<BoundCallExpression>(declaration.Initializer);
        Assert.Same(program.Structs[0].Properties[0].Getter, read.Function);
        Assert.Equal(ReceiverPassing.Address, read.ReceiverPassing);
        var creation = Assert.IsType<BoundCallExpression>(read.Receiver);
        Assert.Same(Assert.Single(program.Structs[0].Constructors), creation.Function);
        Assert.Null(creation.Receiver);
    }

    [Theory]
    [InlineData("struct S\nstruct S(let X: Int)", "2:8")]
    [InlineData("struct S(let X: Int)\nstruct Other\nstruct S", "3:8")]
    public void StructDeclaredTwice_IsReportedAtTheSecond_AndNotAtItsUses(string declarations, string position)
        => AssertErrors(
            $$"""
            {{declarations}}
            struct Holder(let Held: S)
            func F(s: S): S = s
            func Main() {
                let s: S = F(S(1, 2, 3))
                Print(s.Z)
                s.W()
                S.X
                let t = S
                Holder(S("a"))
            }
            """,
            $"SILK2003 {position}: A symbol named 'S' is already defined in this scope");

    [Fact]
    public void CallOfANameThatAFunctionAndTwoStructsHave_IsNotReported()
        => AssertErrors(
            "struct S\nstruct S\nfunc S(n: Int): Int = n\nfunc Main() { S(true) }",
            "SILK2003 2:8: A symbol named 'S' is already defined in this scope");

    [Fact]
    public void StructDeclaredTwiceInANamespace_IsNotReportedAtAUseOfItsFullName()
        => AssertErrors(
            """
            namespace A.B
            struct S
            struct S
            func Main() {
                let s: A.B.S = A.B.S(1)
                A.B.S.X
            }
            """,
            "SILK2003 3:8: A symbol named 'S' is already defined in this scope");

    [Theory]
    [InlineData("struct Box<T>(let V: T)", "1:11: A generic struct")]
    [InlineData("struct Box : IDisposable", "1:14: An interface on a struct")]
    [InlineData("struct Box { func F<T>(x: T): T = x }", "1:20: A generic method")]
    [InlineData("struct Box { func F(x: Int): Int where Int : Any = x }", "1:34: A constraint on a method")]
    [InlineData("struct Box { func F(vararg n: Int) { } }", "1:21: A 'vararg' parameter")]
    [InlineData("struct Box { func F(n: ref Int) { } }", "1:24: A 'ref' parameter")]
    [InlineData("struct Box { let F = \"a b\".Split(\" \") }", "1:18: An array property in a struct body")]
    [InlineData("struct Box { subscript(i: Int): Int { get() = i } }", "1:14: A subscript")]
    [InlineData("struct Box(vararg V: Int)", "1:12: A 'vararg' parameter")]
    [InlineData("local struct Box", "1:1: A 'local struct'")]
    [InlineData("struct Box(let V: System.Text.Json.Utf8JsonReader)", "1:19: A 'ref struct' type")]
    public void FormThatIsNotYetSupported_IsReportedOnce(string declaration, string error)
        => AssertErrors($"{declaration}\nfunc F(b: Box) {{ }}\nfunc Main() {{ }}", $"SILK2015 {error} is not yet supported by the compiler");

    [Fact]
    public void MemberThatIsNotYetSupported_IsNotReportedAgainAtItsUses()
        => AssertErrors(
            """
            struct Box {
                func F<T>(x: T) { }
                var P = "a b".Split(" ")
                func Use(): Int {
                    F(1)
                    P = P + self.P
                    P()
                    return P
                }
            }
            func Main() {
                Box().F(1)
                Print(Box().P)
            }
            """,
            "SILK2015 2:11: A generic method is not yet supported by the compiler",
            "SILK2015 3:9: An array property in a struct body is not yet supported by the compiler");

    [Fact]
    public void StructsThatContainEachOther_AreReportedAtEachProperty_ButNotOneThatOnlyLeadsToThem()
        => AssertErrors(
            """
            struct Outer(let A: First)
            struct First(let N: Int, let B: Second)
            struct Second(let C: First, let D: Int)
            func Main() { }
            """,
            "SILK2108 2:30: Struct 'First' contains itself: First -> Second -> First; use a class for a recursive structure",
            "SILK2108 3:19: Struct 'Second' contains itself: Second -> First -> Second; use a class for a recursive structure");

    [Fact]
    public void StructsInAndAroundACycle_AreReportedOnlyWhereTheyAreOnIt()
        => AssertErrors(
            """
            struct A(let B1: B, let Leaf1: Leaf, let D1: D)
            struct B(let C1: C, let Again: C)
            struct C(let A1: A, let Leaf2: Leaf)
            struct D(let E1: E)
            struct E(let D2: D, let E2: E)
            struct Leaf(let N: Int)
            func Main() { }
            """,
            [.. new[]
            {
                "1:14: Struct 'A' contains itself: A -> B -> C -> A",
                "2:14: Struct 'B' contains itself: B -> C -> A -> B",
                "2:25: Struct 'B' contains itself: B -> C -> A -> B",
                "3:14: Struct 'C' contains itself: C -> A -> B -> C",
                "4:14: Struct 'D' contains itself: D -> E -> D",
                "5:14: Struct 'E' contains itself: E -> D -> E",
                "5:25: Struct 'E' contains itself: E -> E",
            }.Select(static error => $"SILK2108 {error}; use a class for a recursive structure")]);

    [Fact]
    public void PathOfAStructThatContainsItself_IsTheShortest()
        => AssertErrors(
            """
            struct A(let Long: B, let Short: C)
            struct B(let Next: C)
            struct C(let Next: B, let Back: A)
            func Main() { }
            """,
            [.. new[]
            {
                "1:14: Struct 'A' contains itself: A -> B -> C -> A",
                "1:27: Struct 'A' contains itself: A -> C -> A",
                "2:14: Struct 'B' contains itself: B -> C -> B",
                "3:14: Struct 'C' contains itself: C -> B -> C",
                "3:27: Struct 'C' contains itself: C -> A -> C",
            }.Select(static error => $"SILK2108 {error}; use a class for a recursive structure")]);

    [Fact]
    public void VarargParameterOfItsOwnStruct_IsNotACycle()
        => AssertErrors(
            "struct Tree(let Name: String, vararg let Children: Tree)\nfunc Main() { }",
            "SILK2015 1:31: A 'vararg' parameter is not yet supported by the compiler");

    [Fact]
    public void SecondPropertyOfANameOnACycle_IsReportedOnlyAsADuplicate()
        => AssertErrors(
            "struct S(let X: S, let X: S)\nfunc Main() { }",
            "SILK2003 1:24: A symbol named 'X' is already defined in this scope",
            "SILK2108 1:14: Struct 'S' contains itself: S -> S; use a class for a recursive structure");

    [Fact]
    public void MethodOfAStruct_CanTakeAndReturnTheStruct()
        => AssertNoDiagnostics("struct S(let X: Int) { func F(other: S = S(1)): S = other }\nfunc Main() { S(1).F().F(S(2)) }");

    [Fact]
    public void LongChainOfStructs_IsCheckedInLinearTime()
    {
        // The allocated bytes stand in for the time, because they do not depend on how busy the
        // machine is: following the parts of a struct allocates. The first chain loads what every
        // compilation shares.
        const int Count = 500;
        BindChainOfStructs(Count);

        var few = AllocatedBytes(Count);
        var many = AllocatedBytes(10 * Count);

        // Ten times the structs allocate about 10 times as much, and a search from each one would
        // allocate almost 100 times as much.
        Assert.InRange((double)many / few, 5, 20);

        static long AllocatedBytes(int count)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            BindChainOfStructs(count);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }

    [Fact]
    public void LongChainOfStructs_DoesNotOverflowTheStack() => BindChainOfStructs(50_000);

    [Theory]
    [InlineData("struct G<T>(let X: T)\nstruct G(let X: Int)", "1:9")]
    [InlineData("struct G(let X: Int)\nstruct G<T>(let X: T)", "2:9")]
    [InlineData("struct G<T>(let X: T)\nstruct G<T, U>(let X: T)", "1:9", "2:9")]
    public void StructsWithDifferentNumbersOfTypeParameters_DoNotClash(string declarations, params string[] positions)
        => AssertErrors(
            $"{declarations}\nfunc Main() {{ Print(G(1).X) }}",
            [.. positions.Select(static position => $"SILK2015 {position}: A generic struct is not yet supported by the compiler")]);

    [Fact]
    public void GenericStructDeclaredTwice_IsReported()
        => AssertErrors(
            "struct G<T>\nstruct G<U>\nfunc Main() { }",
            "SILK2015 1:9: A generic struct is not yet supported by the compiler",
            "SILK2015 2:9: A generic struct is not yet supported by the compiler",
            "SILK2003 2:8: A symbol named 'G' is already defined in this scope");

    [Fact]
    public void PublicModifier_IsAccepted() => AssertNoDiagnostics("public struct S(public let X: Int)\nfunc Main() { }");

    [Fact]
    public void MutatingStructOrParameter_IsAnError()
        => AssertErrors(
            "mutating struct S(mutating var X: Int)\nfunc Main() { }",
            "SILK2061 1:1: 'mutating' applies only to struct members",
            "SILK2061 1:19: 'mutating' applies only to struct members");

    [Fact]
    public void ErroneousParameter_IsReportedOnlyWhereItIsDeclared()
        => AssertErrors(
            """
            struct S(let A: Missing, let B: Unit, let A: Int)
            func Main() {
                let s = S(1, 2, 3)
                Print(s.A)
                s.A()
                s.B.Length
            }
            """,
            "SILK2014 1:17: The type 'Missing' could not be found",
            "SILK2059 1:33: Parameter 'B' cannot have type 'Unit'",
            "SILK2003 1:43: A symbol named 'A' is already defined in this scope");

    [Theory]
    [InlineData("p === p", "SILK2020 5:3: Operator '===' cannot be applied to operands of type 'Point' and 'Point'")]
    [InlineData("p < p", "SILK2020 5:3: Operator '<' cannot be applied to operands of type 'Point' and 'Point'")]
    [InlineData("p + p", "SILK2020 5:3: Operator '+' cannot be applied to operands of type 'Point' and 'Point'")]
    [InlineData("p == 1", "SILK2020 5:3: Operator '==' cannot be applied to operands of type 'Point' and 'Int'")]
    [InlineData("\"\" != p", "SILK2020 5:4: Operator '!=' cannot be applied to operands of type 'String' and 'Point'")]
    [InlineData("p == MakeHolder()", "SILK2020 5:3: Operator '==' cannot be applied to operands of type 'Point' and 'Holder'")]
    [InlineData("var v = p; v++", "SILK2021 5:13: Operator '++' cannot be applied to an operand of type 'Point'")]
    [InlineData("var v = p; --v", "SILK2021 5:12: Operator '--' cannot be applied to an operand of type 'Point'")]
    [InlineData("let e = p.Equals", "SILK2084 5:11: 'Point.Equals' is a method and must be called")]
    [InlineData("Point.GetHashCode()", "SILK2067 5:7: 'Point.GetHashCode' is not static; use it through a value of type 'Point'")]
    [InlineData("p.GetHashCode(1)", "SILK2006 5:15: Too many arguments for 'Point.GetHashCode': it takes 0")]
    [InlineData("Int.TryParse(\"5\", &p.Y)", "SILK2093 5:20: '&' needs a variable, and a property is not one")]
    [InlineData("p[0]", "SILK2090 5:2: A value of type 'Point' cannot be indexed")]
    [InlineData("p.Y<Int>.Z", "SILK2096 5:3: 'Y' is a property and cannot have type arguments")]
    public void InvalidUse_IsReported(string statement, string error)
        => AssertErrors($"{Declarations}func Main() {{ let p = Point(1, 2)\n{statement} }}", error);

    [Fact]
    public void CallThatNoGeneratedEqualsFits_ListsThem()
        => AssertErrors(
            $"{Declarations}func Main() {{\nMakeHolder().Equals() }}",
            """
            SILK2055 5:14: No overload of 'Holder.Equals' accepts these arguments
            5:14: Candidate: Holder.Equals(other: Holder)
            5:14: Candidate: Holder.Equals(obj: Any)
            """);

    [Fact]
    public void ConstructorAndFunctionsOfItsName_AreCandidatesTogether()
        => AssertErrors(
            """
            struct P(let A: Int)
            func P(text: String): P = P(1)
            func Main() { P(true) }
            """,
            """
            SILK2055 3:15: No overload of 'P' accepts these arguments
            2:6: Candidate: P(text: String)
            1:8: Candidate: P(A: Int)
            """);

    [Theory]
    [InlineData("struct P(let A: Int, let B: Int)\nfunc P(a: Int, b: Int): Int = 1", "2:6", "1:8: Constructor 'P(A: Int, B: Int)'")]
    [InlineData("class P(let A: Int, let B: Int)\nfunc P(a: Int, b: Int): Int = 1", "2:6", "1:7: Constructor 'P(A: Int, B: Int)'")]
    [InlineData("func P(a: Int, b: Int): Int = 1\nstruct P(let A: Int, b: Int = A)", "2:8", "1:6: Previous declaration of 'P(a: Int, b: Int)'")]
    [InlineData("func P(a: Int, b: Int): Int = 1\nclass P(let A: Int, b: Int = A)", "2:7", "1:6: Previous declaration of 'P(a: Int, b: Int)'")]
    public void FunctionAndConstructorOfItsNameWithTheSameParameterTypes_AreDuplicates(string declarations, string second, string first)
        => AssertErrors(
            $"{declarations}\nfunc Main() {{ let p: P = P(1, 2) }}",
            $"""
            SILK2054 {second}: Function 'P(Int, Int)' is already declared; overloads must differ in parameter types
            {first}
            """);

    [Theory]
    [InlineData("func P(a: Int): Int = 1\nfunc P(b: Int): Int = 2\nclass P(let A: Int)", "2:6", "3:7", "1:6: Previous declaration of 'P(a: Int)'")]
    [InlineData("func P(a: Int): Int = 1\nclass P(let A: Int)\nfunc P(b: Int): Int = 2", "2:7", "3:6", "1:6: Previous declaration of 'P(a: Int)'")]
    [InlineData("class P(let A: Int)\nfunc P(a: Int): Int = 1\nfunc P(b: Int): Int = 2", "2:6", "3:6", "1:7: Constructor 'P(A: Int)'")]
    public void EachLaterDuplicate_IsReportedAtItsDeclaration(string declarations, string second, string third, string first)
        => AssertErrors(
            $"{declarations}\nfunc Main() {{ P(1) }}",
            $"SILK2054 {second}: Function 'P(Int)' is already declared; overloads must differ in parameter types\n{first}",
            $"SILK2054 {third}: Function 'P(Int)' is already declared; overloads must differ in parameter types\n{first}");

    [Fact]
    public void FunctionBeforeTheConstructorThatDuplicatesIt_IsStillBound_AndItsUsesReportNothing()
        => AssertErrors(
            """
            func P(a: Int): Int = ""
            class P(let A: Int)
            func P(): Int = 1
            func Main() { let n: Int = P(1); let p: P = P(1); P(true ? 1 : 2) + 1; P(A: 1).A; P() + 1; P(1, 2) }
            """,
            "SILK2009 1:23: Cannot convert type 'String' to 'Int'",
            "SILK2054 2:7: Function 'P(Int)' is already declared; overloads must differ in parameter types\n1:6: Previous declaration of 'P(a: Int)'",
            "SILK2055 4:92: No overload of 'P' accepts these arguments\n1:6: Candidate: P(a: Int)\n3:6: Candidate: P()\n2:7: Candidate: P(A: Int)");

    [Fact]
    public void FunctionWithoutParameters_IsADuplicateOfAnImplicitConstructor()
        => AssertErrors(
            "struct Empty\nfunc Empty(): Int = 1\nfunc Main() { let e: Empty = Empty() }",
            """
            SILK2054 2:6: Function 'Empty()' is already declared; overloads must differ in parameter types
            1:8: Constructor 'Empty()'
            """);

    [Theory]
    [InlineData("struct Main", "func Main() { }", "Main()", "Main()")]
    [InlineData("struct Main", "func Main() { }\nfunc Main(n: Int) { }", "Main()", "Main()")]
    [InlineData("struct Main(let N: Int)", "func Main(n: Int) { }", "Main(Int)", "Main(N: Int)")]
    public void MainWithTheSignatureOfAStructsConstructor_IsOnlyADuplicate(string declaration, string functions, string function, string constructor)
        => AssertErrors(
            $"{declaration}\n{functions}",
            $"""
            SILK2054 2:6: Function '{function}' is already declared; overloads must differ in parameter types
            1:8: Constructor '{constructor}'
            """);

    [Theory]
    [InlineData("let A: Int, let B: Int = C, let C: Int = 1", "1:35: The default value of 'B' can refer only to parameters declared before it, not to 'C'")]
    [InlineData("let A: Int, let B: Int = B", "1:35: The default value of 'B' can refer only to parameters declared before it, not to 'B'")]
    [InlineData("a: Int = b, b: Int = 1", "1:19: The default value of 'a' can refer only to parameters declared before it, not to 'b'")]
    public void DefaultThatRefersToALaterParameter_IsAnError(string parameters, string error)
        => AssertErrors($"struct S({parameters})\nfunc Main() {{ S(1) }}", $"SILK2057 {error}");

    [Theory]
    [InlineData("self.X", 1)]
    [InlineData("XOf(self)", 5)]
    [InlineData("self.Get()", 1)]
    [InlineData("if true { self.X = 1; 1 } else { 2 }", 11)]
    [InlineData("if true { self = S(1); 1 } else { 2 }", 11)]
    [InlineData("self.Up()", 1)]
    [InlineData("if self == self { 1 } else { 2 }", 4, 12)]
    public void SelfInTheDefaultOfAConstructorParameter_IsAnError(string value, params int[] columns)
        => AssertErrors(
            $"struct S(let X: Int, y: Int =\n{value}) {{ func Get(): Int = X\nmutating func Up(): Int = 1 }}\nfunc XOf(s: S): Int = s.X\nfunc Main() {{ S(1) }}",
            [.. columns.Select(static column => $"SILK2120 2:{column}: The default value of constructor parameter 'y' cannot use 'self'")]);

    [Theory]
    [InlineData("Get()", "Get", "3:6")]
    [InlineData("Up()", "Up", "4:15")]
    [InlineData("GetHashCode()", "GetHashCode", "2:1")]
    [InlineData("ToString().Length", "ToString", "2:1")]
    [InlineData("Copy().X", "Copy", "2:1")]
    public void MethodCalledByItsNameInTheDefaultOfAConstructorParameter_IsAnErrorThatSaysWhy(string value, string method, string declaredAt)
        => AssertErrors(
            $"struct S(let X: Int, y: Int =\n{value}) {{\nfunc Get(): Int = 1\nmutating func Up(): Int = 1 }}\nfunc Get(): Int = 1\nfunc Main() {{ S(1) }}",
            $"""
            SILK2120 2:1: The default value of constructor parameter 'y' cannot use 'self'
            {declaredAt}: 'S.{method}' is a method, so calling it by its name alone uses 'self'
            """);

    [Fact]
    public void CycleOfInferredTypes_NamesAFunctionBesideAConstructorByItsParameters()
        => AssertErrors(
            """
            struct P(let X: Int)
            func P(a: String) = H()
            func H() = P("a")
            func Main() { }
            """,
            """
            SILK2028 2:6: The return type of 'P' cannot be inferred because its body depends on it; add a return type annotation
            2:21: 'P(String)' calls 'H' here
            """,
            """
            SILK2028 3:6: The return type of 'H' cannot be inferred because its body depends on it; add a return type annotation
            3:12: 'H' calls 'P(String)' here
            """);

    [Fact]
    public void DefaultOfAConstructorParameter_IsCheckedOnce_AsAnInitializerIs()
        => AssertErrors(
            """
            struct S(let A: Int = "", let B: Int = return 1, let C: Int = Missing, let D: Missing = 1, let E: Int = Get)
            { func Get(): Int = 1 }
            func Main() { S(); S(1); S(1, 2) }
            """,
            "SILK2001 1:63: The name 'Missing' does not exist in the current context",
            "SILK2014 1:79: The type 'Missing' could not be found",
            "SILK2051 1:23: Default value of parameter 'A' of 'S': cannot convert type 'String' to 'Int'",
            "SILK2052 1:40: 'return' is not allowed in a default value",
            "SILK2084 1:105: 'S.Get' is a method and must be called");

    [Fact]
    public void ConstantsOfConstructorDefaults_AreRecorded()
    {
        var program = AssertNoDiagnostics("struct S(let A: Int, b: Long = 1, let C: Int = A)\nstruct Empty\nfunc Main() { S(1) }");

        Assert.Equal(["S", "Empty"], program.Types.Select(static type => type.Symbol.Name));
        Assert.Equal([null, 1L, null], program.Types[0].Constructors[0].DefaultConstants.Select(static constant => constant?.BoxedValue));
        Assert.Equal([false, true, true], program.Types[0].Constructors[0].Defaults.Select(static value => value is not null));
        Assert.Empty(program.Types[1].Constructors[0].Defaults);
    }

    [Fact]
    public void DefaultOfAConstructorParameter_IsFlowAnalyzed()
        => AssertErrors(
            "struct S(let X: Int = if true { let n: Int; n } else { 1 })\nfunc Main() { S() }",
            "SILK2030 1:45: Variable 'n' must be assigned before it is used");

    [Fact]
    public void UnassignedStruct_CannotBeRead()
        => AssertErrors("struct S(let X: Int)\nfunc Main() { let s: S\nPrint(s.X) }", "SILK2030 3:7: Variable 's' must be assigned before it is used");

    /// <summary>
    /// Binds <paramref name="count"/> structs that each contain the next one, and one that ends the
    /// chain, asserting that there are no errors.
    /// </summary>
    private static void BindChainOfStructs(int count)
    {
        var source = string.Join('\n', Enumerable.Range(0, count).Select(static i => $"struct S{i}(let N: S{i + 1})"));
        AssertNoDiagnostics($"{source}\nstruct S{count}\nfunc Main() {{ }}");
    }
}

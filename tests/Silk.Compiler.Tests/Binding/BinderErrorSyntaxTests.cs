using Silk.Compiler.Analysis;
using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lowering;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;
using Silk.Testing;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Binding after syntax errors. The parser already reported its error nodes, so binding
/// them reports nothing more. One rule decides what they contribute: an abandoned
/// construct that reached a declared name still declares it, typed <c>Error</c>;
/// everything else from it contributes nothing.
/// </summary>
public sealed class BinderErrorSyntaxTests
{
    // ---- What an abandoned construct contributes ----

    [Fact]
    public void AbandonedStatement_AddsNoDiagnostic()
    {
        AssertOnlySyntaxErrors("""
            func Main() {
                Print(1 +)
            }
            """);
    }

    [Theory]
    [InlineData("func F(: Int) { }\nfunc Main() { }")]
    [InlineData("func () { }\nfunc Main() { }")]
    [InlineData("import\nfunc Main() { }")]
    public void AbandonedTopLevelConstruct_AddsNoDiagnostic(string source)
    {
        AssertOnlySyntaxErrors(source);
    }

    [Theory]
    [InlineData("let x = )\nPrint(x)")]
    [InlineData("let x: = 1\nPrint(x + 1)")]
    [InlineData("var x = )\nx = 1\nPrint(x + 1)")]
    // A local function the parser abandoned declares its name too.
    [InlineData("func g( { }\ng(1)")]
    // So does one after a modifier that belongs only on a parameter.
    [InlineData("ref var x: Int = 1\nx = 2\nPrint(x + 1)")]
    [InlineData("vararg let x = 1\nPrint(x)")]
    [InlineData("private ref let x = 1\nPrint(x)")]
    [InlineData("ref func g() { }\ng()")]
    public void UseOfAbandonedLocal_AddsNoDiagnostic(string body)
    {
        AssertOnlySyntaxErrors($$"""
            func Main() {
            {{body}}
            }
            """);
    }

    [Theory]
    [InlineData("let x = )")]
    [InlineData("var x = )")]
    public void UseOfAbandonedTopLevelVariable_AddsNoDiagnostic(string declaration)
    {
        AssertOnlySyntaxErrors($$"""
            {{declaration}}
            func Main() {
                Print(x)
            }
            """);
    }

    [Theory]
    [InlineData("let x Int = 1")]
    [InlineData("var x: Int { return 1 }")]
    [InlineData("let x: Int = \"a\" 5")]
    [InlineData("func x() -> Int { return 1 }")]
    [InlineData("let x init = 1")]
    public void UnexpectedTextAfterALocalDeclaration_AbandonsIt(string declaration)
        => AssertOnlySyntaxErrors($"func Main() {{\n{declaration}\nPrint(x)\n}}");

    [Fact]
    public void AbandonedLetWithoutAValue_CanBeAssigned()
        => AssertOnlySyntaxErrors("func Main() {\nlet x: Int 1\nx = 2\nlet y: )\ny = 2\n}");

    [Theory]
    [InlineData("by = 2")]
    [InlineData("by += 2")]
    [InlineData("by.A = 2")]
    public void AssignmentAfterALet_ThatStartsWithBy_GivesItNoValue(string assignment)
        => AssertOnlySyntaxErrors($"func Main() {{\nvar by = 1\nlet x: Int?\n{assignment}\nx = by\n}}");

    [Theory]
    [InlineData("func Total: Int = 1", "Total = 2")]
    [InlineData("func Total: Int = 1", "Total += 2")]
    [InlineData("func Total: Int = 1", "Total++")]
    [InlineData("func Total: Int = 1", "let n: Int = --Total")]
    [InlineData("", "func total: Int = 1\ntotal = 2")]
    public void AssignmentToTheNameOfAnAbandonedFunction_AddsNoDiagnostic(string declaration, string body)
    {
        // It may have been meant as a 'var'.
        AssertOnlySyntaxErrors($"{declaration}\nfunc Main() {{\n{body}\n)\n}}");
        AssertOnlySyntaxErrors($"{declaration}\nclass A {{\ninit {{\n{body}\n)\n}}\n}}\nfunc Main() {{ }}");
    }

    [Theory]
    [InlineData("let Total: Int { get { n = 1 } }")]
    [InlineData("let Total(n: Int = 1)")]
    [InlineData("let Total[n = 1]: Int")]
    [InlineData("let Total: Int get() = 1 )")]
    [InlineData("let Total: Int\nprivate set(v) = 1 )")]
    [InlineData("let Total: Int get = 1")]
    [InlineData("let Total: Int\nset = 1")]
    public void AbandonedLetWithAnEqualsSignOnlyInBracketsOrAnAccessor_HasNoValue(string declaration)
        => AssertOnlySyntaxErrors($"{declaration}\nfunc Main() {{ Total = 2 }}");

    /// <summary>
    /// The binder compares the interface members that an abstract class leaves out with one another. One with a parameter whose
    /// type the parser lost still counts as itself, so binding ends.
    /// </summary>
    [Theory]
    [InlineData("class S(", "public abstract class A : I")]
    [InlineData("class S(let X: Int", "public abstract class A : I")]
    [InlineData("class Q class S", "public abstract class A : I")]
    [InlineData("class S(", "public abstract class A : I { override func F(s: S) { } }")]
    [InlineData("class S(", "public abstract class A : I, J")]
    [InlineData("class S(", "public abstract class A : I; public abstract class B : A(), J; class C : B() { override func F(s: S) { } }")]
    public async Task InterfaceMethodWithLostParameterType_LeftOutByAbstractClass_AddsNoDiagnostic(string broken, string classes)
        => await Task.Run(() => AssertOnlySyntaxErrors($$"""
            {{broken}}
            interface I { func F(s: S) }
            interface J { func F(s: S); func G(s: S, i: Int): Int }
            {{classes}}
            func Main() { }
            """)).WaitAsync(TimeSpan.FromSeconds(30));

    // ---- A declaration with its type before its name ----

    [Theory]
    [InlineData("let Int X = 5")]
    [InlineData("var Int X")]
    [InlineData("var Int X: Int = 5")]
    [InlineData("let Int? X = 5")]
    [InlineData("let Int[] X = [1]")]
    [InlineData("let Int?[]? X = [1]")]
    [InlineData("let Int?? X = 5")]
    [InlineData("let List<Int??>?? X = [1]")]
    [InlineData("let List<Int> X = [1]")]
    [InlineData("let Unknown<String, (Int) -> List<Int?>>[] X = 5")]
    [InlineData("let Unknown<Int?.() -> Int> X = 5")]
    [InlineData("let System.Text.StringBuilder X = 5")]
    [InlineData("let Unknown X = 5")]
    [InlineData("var let Int X = 5")]
    [InlineData("const Int X = 5")]
    [InlineData("private final List<Int> X = 5;")]
    [InlineData("var Int X { get; set; }")]
    [InlineData("public Int X { get; private set; }")]
    [InlineData("public Int X => 5")]
    // The type may come after the name too, without its ':'.
    [InlineData("let X Int = 5")]
    [InlineData("let X Unknown = 5")]
    [InlineData("let X List<Int> = 5")]
    // So may words that Silk does not have.
    [InlineData("public static Int X = 5")]
    [InlineData("private readonly Int X = 1")]
    [InlineData("const static Int X = 5")]
    [InlineData("public static readonly List<Int> X = 5")]
    [InlineData("public static List<Int>[]? X = 5")]
    [InlineData("public static volatile transient System.Random X = 5")]
    [InlineData("public static X = 5")]
    [InlineData("public static Unknown X = 5")]
    [InlineData("public virtual Int X { get; set; }")]
    [InlineData("public virtual Int X => 5")]
    [InlineData("public static override Int X = 5")]
    [InlineData("public static ref Int X = 5")]
    [InlineData("let static Int X = 5")]
    [InlineData("var static readonly Int X")]
    [InlineData("var static Int X { get; set; }")]
    [InlineData("let static X: Int = 5")]
    [InlineData("let static X Int = 5")]
    [InlineData("let static Int X by lazy { 5 }")]
    [InlineData("public static Int X by lazy { 5 }")]
    // What was meant may be 'let X: Int by lazy', or 'let X = a shl 4'.
    [InlineData("let X Int by lazy { 5 }")]
    [InlineData("let X Int get() = 5")]
    [InlineData("let X a shl 4")]
    [InlineData("let X Int shl 4")]
    [InlineData("let X a.b shl 4")]
    [InlineData("let X Int? shl 4")]
    [InlineData("var X Int[] shl")]
    [InlineData("let X List<Int> shl")]
    // A word and a modifier after a keyword do not end it.
    [InlineData("let static readonly private Int X = 5")]
    [InlineData("var static volatile internal Int X = 5")]
    public void UseOfAVariableWithItsTypeBeforeItsName_AddsNoDiagnostic(string declaration)
    {
        foreach (var keyword in new[] { "class", "struct" })
        {
            AssertOnlySyntaxErrors($"{keyword} A {{\n{declaration}\nfunc F(): Int = X + self.X\n}}\nfunc Main() {{ Print(A().X) }}");
        }

        AssertOnlySyntaxErrors($"{declaration}\nfunc Main() {{ Print(X + 1) }}");
        AssertOnlySyntaxErrors($"func Main() {{\n{declaration}\nPrint(X + 1)\n}}");
    }

    [Theory]
    [InlineData("func Int F() { return 1 }")]
    [InlineData("func Int F(): Int = 1")]
    [InlineData("func Int? F() { return 1 }")]
    [InlineData("func Int?? F() { return 1 }")]
    [InlineData("func List<Int??> F() { return [1] }")]
    [InlineData("func Int[] F() {\nreturn [1]\n}")]
    [InlineData("func List<Int> F() { return [1] }")]
    [InlineData("func Unknown<Int, List<Int>> F(Int a, Int b) { return 1 }")]
    [InlineData("func void F() { }")]
    [InlineData("private func Int F() { return 1 }")]
    [InlineData("public Int F() {\nlet x = 1\nreturn x\n}")]
    [InlineData("internal List<Int> F(Int a) { return [a] }")]
    [InlineData("public infix Int F(A b) { return 1 }")]
    [InlineData("func F Int() { return 1 }")]
    [InlineData("func Int F { return 1 }")]
    [InlineData("func F<T> Int { return 1 }")]
    // Words that Silk does not have.
    [InlineData("public static Int F() { return 1 }")]
    [InlineData("public static void F() {\nlet x = 1\n}")]
    [InlineData("public static async List<Int> F() => 1")]
    [InlineData("public virtual T F<T>(T a) { return a }")]
    [InlineData("public static T F<T : Any>(T a) { return a }")]
    [InlineData("public static override Int F() { return 1 }")]
    [InlineData("public static infix Int F(A b) { return 1 }")]
    [InlineData("func static Int F() { return 1 }")]
    [InlineData("func static private Int F() { return 1 }")]
    [InlineData("func static F(): Int { return 1 }")]
    [InlineData("func static F<T>(a: T): T = a")]
    [InlineData("func static F<T> Int { return 1 }")]
    [InlineData("func static F System.Int32 { return 1 }")]
    [InlineData("func let static Int F() { return 1 }")]
    [InlineData("func F Int throws { return 1 }")]
    [InlineData("func F Int? throws { return 1 }")]
    [InlineData("func F System.Random throws { return 1 }")]
    public void UseOfAFunctionWithItsTypeBeforeItsName_AddsNoDiagnostic(string declaration)
    {
        foreach (var keyword in new[] { "class", "struct" })
        {
            AssertOnlySyntaxErrors($"{keyword} A {{\n{declaration}\nfunc G() {{ F(); self.F() }}\n}}\nfunc Main() {{ Print(A().F()) }}");
        }

        AssertOnlySyntaxErrors($"{declaration}\nfunc Main() {{ Print(F()) }}");
        AssertOnlySyntaxErrors($"func Main() {{\n{declaration}\nPrint(F())\n}}");
    }

    [Fact]
    public void DeclarationsWithoutKeywordsAfterEachOther_AllDeclareTheirNames()
    {
        const string Declarations = """
            public Int X = 1;
            public Int Y = 2; public Int Z = 3
            private List<Int> F(Int a) {
                return [a]
            }
            public Int G() { return 1 }
            """;
        AssertOnlySyntaxErrors($"class A {{\n{Declarations}\n}}\nfunc Main() {{ let a = A()\nPrint(a.X + a.Y + a.Z + a.F(1) + a.G()) }}");
        AssertOnlySyntaxErrors($"{Declarations}\nfunc Main() {{ Print(X + Y + Z + F(1) + G()) }}");
    }

    [Fact]
    public void DeclarationsThatStartWithAWordBeforeTheirModifiers_AllDeclareTheirNames()
    {
        const string Declarations = """
            static public Int X = 1
            static private readonly Int Y = 2; static public List<Int> Z = 3
            static public Int F(Int a) {
                return 1
            }
            public Int G() { return 1 }
            static public Int H() { return 1 }
            """;
        AssertOnlySyntaxErrors($"class A {{\n{Declarations}\n}}\nfunc Main() {{ let a = A()\nPrint(a.X + a.Y + a.Z + a.F(1) + a.G() + a.H()) }}");
        AssertOnlySyntaxErrors($"{Declarations}\nfunc Main() {{ Print(X + Y + Z + F(1) + G() + H()) }}");
    }

    // ---- A member with a word that Silk does not have, or without a keyword ----

    [Theory]
    [InlineData("fun Q()", "Q()")]
    [InlineData("fun Q(): Int = 1", "Q()")]
    [InlineData("fun Q(n: Int): Int {\nlet x = n\nreturn x\n}", "Q(1)")]
    [InlineData("void Q() { }", "Q()")]
    [InlineData("List<Int> Q() { return [1] }", "Q()")]
    [InlineData("fun Q { }", "Q()")]
    [InlineData("val Q: Int", "Q")]
    [InlineData("val Q = 1", "Q")]
    [InlineData("val Q", "Q")]
    [InlineData("val Q;", "Q")]
    [InlineData("Int Q = 1", "Q")]
    [InlineData("Int? Q = 1", "Q")]
    [InlineData("static Q: Int = 1", "Q")]
    [InlineData("Q: Int", "Q")]
    [InlineData("Q: Int = 1", "Q")]
    // Each member of a run is declared, also after a broken one that has a modifier or a keyword.
    [InlineData("val P: Int = 1\nfun Q(\nn: Int\n): Int {\nreturn n\n}", "Q(A().P)")]
    [InlineData("P: Int; Q: Int", "Q + A().P")]
    [InlineData("open fun P(): Int = 1\nfun Q(): Int = 1", "Q() + A().P()")]
    [InlineData("func P() Int { return 1 }\nval Q: Int = 1", "Q + A().P()")]
    // So is a name that is also that of a type.
    [InlineData("val Config: Config", "Config")]
    [InlineData("val Version = 1", "Version")]
    [InlineData("fun Random(): Int = 1", "Random()")]
    [InlineData("private val Version: Int = 1", "Version")]
    [InlineData("private val Config = Config()", "Config")]
    [InlineData("open fun Config(): Config = Config()", "Config()")]
    public void UseOfAMemberWithoutASilkKeyword_AddsNoDiagnostic(string member, string use)
    {
        foreach (var type in new[] { "class A", "struct A" })
            AssertSyntaxErrors(1, $"class Config\n{type} {{\n{member}\nfunc G() {{ Print({use}); Print(self.{use}) }}\n}}\nfunc Main() {{ Print(A().{use}) }}");
        AssertSyntaxErrors(1, $"class Config\ninterface I {{\n{member}\n}}\nfunc F(i: I) {{ Print(i.{use.Replace("A()", "i", StringComparison.Ordinal)}) }}\nfunc Main() {{ }}");
    }

    [Theory]
    [InlineData("fun Q(): Int = 1", "Q()")]
    [InlineData("fun Q(n: Int): Int {\nlet x = n\nreturn x\n}", "Q(1)")]
    [InlineData("void Q() { }", "Q()")]
    [InlineData("val Q: Int = 3", "Q")]
    [InlineData("val Q = 3", "Q")]
    [InlineData("val Q", "Q")]
    [InlineData("val Q;", "Q")]
    [InlineData("Int Q = 1", "Q")]
    [InlineData("Q: Int = 1", "Q")]
    [InlineData("val Version = 1", "Version")]
    [InlineData("fun P(): Int = 1\nval Q: Int = P()", "Q + P()")]
    [InlineData("func P() Int { return 1 }\nval Q: Int = 1", "Q + P()")]
    public void UseOfATopLevelDeclarationWithoutASilkKeyword_AddsNoDiagnostic(string declaration, string use)
    {
        AssertSyntaxErrors(1, $"{declaration}\nfunc Main() {{ Print({use}) }}");
        AssertSyntaxErrors(1, $"func Main() {{ Print({use}) }}\n{declaration}");
    }

    [Theory]
    [InlineData("fun Main() { Print(\"hi\") }")]
    [InlineData("fun Main() {\nPrint(\"hi\")\n}")]
    [InlineData("fun Main(args: String[]) { }")]
    [InlineData("void Main() { }")]
    [InlineData("val X: Int = 1\nfun Main() { Print(X) }")]
    public void MainWithoutASilkKeyword_IsNotMissing(string source) => AssertSyntaxErrors(1, source);

    [Theory]
    [InlineData("fun q(): Int = 1", "q()")]
    [InlineData("fun q(n: Int): Int {\nlet x = n\nreturn x\n}", "q(1)")]
    [InlineData("val q: Int = 3", "q")]
    [InlineData("val q = 3", "q")]
    [InlineData("val q", "q")]
    [InlineData("val q;", "q")]
    [InlineData("Int q = 1", "q")]
    [InlineData("String q = \"a\"", "q")]
    [InlineData("q: Int = 1", "q")]
    [InlineData("int q()\n{\nreturn 1\n}", "q()")]
    [InlineData("static func q(): Int\n{\nreturn 1\n}", "q()")]
    [InlineData("static let q = 1", "q")]
    [InlineData("static readonly let q = 1", "q")]
    [InlineData("static func q(): Int = 1", "q()")]
    [InlineData("final val q = 1", "q")]
    public void UseOfALocalDeclarationWithoutASilkKeyword_AddsNoDiagnostic(string declaration, string use)
    {
        AssertSyntaxErrors(1, $"func Main() {{\n{declaration}\nPrint({use})\n}}");
        AssertSyntaxErrors(1, $"class A {{\nfunc F() {{\nif true {{\n{declaration}\nPrint({use})\n}}\n}}\n}}\nfunc Main() {{ }}");
    }

    [Theory]
    [InlineData("class Node(val Value: Int)")]
    [InlineData("class Node(val Value: Int) { }")]
    [InlineData("struct Node(val Value: Int) { }")]
    public void MemberWithoutASilkKeyword_AfterABrokenNestedType_IsDeclared(string type)
        => AssertSyntaxErrors(1, $"class A {{\n{type}\nfun F(): Int = 1\nval X: Int = 1\n}}\nfunc Main() {{ Print(A().F() + A().X); A.Node(1) }}");

    [Theory]
    [InlineData("fun Area(): Double", "override func Area(): Double = 2.0")]
    [InlineData("Area: Double", "override let Area: Double = 2.0")]
    [InlineData("func Area(): Double", "fun Area(): Double = 2.0")]
    [InlineData("let Area: Double", "val Area: Double = 2.0")]
    public void MemberWithoutASilkKeyword_MayBeOverriddenOrImplementAnother(string member, string implementation)
        => AssertSyntaxErrors(1, $"interface Shape {{ {member} }}\nclass Rect : Shape {{ {implementation} }}\nfunc Main() {{ let s: Shape = Rect() }}");

    [Theory]
    [InlineData("constructor(n: Int) : super(n) { }")]
    [InlineData("constructor(\nn: Int\n) : super(n) {\nPrint(n)\n}")]
    [InlineData("private constructor(n: Int) : super(n) { }")]
    [InlineData("(n: Int) : super(n) { }")]
    [InlineData("fun F() { }\nconstructor(n: Int) : super(n) { }")]
    public void ConstructorWithoutInit_MayBeCalled(string constructor)
    {
        AssertSyntaxErrors(1, $"open class A(let N: Int)\nclass B : A {{\n{constructor}\n}}\nfunc Main() {{ Print(B(1).N) }}");
        foreach (var keyword in new[] { "class", "struct" })
            AssertSyntaxErrors(1, $"{keyword} B {{\nlet N: Int\nfunc G() {{ }}\n{constructor}\n}}\nfunc Main() {{ B(1); Print(B(1, 2).N) }}");
    }

    // ---- A declaration with tokens before its name that cannot start one ----

    [Theory]
    // Invalid characters and operators.
    [InlineData("let $X: Int = 1", "X")]
    [InlineData("var #X: Int = 1", "X")]
    [InlineData("let $%$ X = 1", "X")]
    [InlineData("let *X: Int = 1", "X")]
    [InlineData("let -X = 1", "X")]
    [InlineData("let @X: Int { get; set; }", "X")]
    [InlineData("let ) ] X: Int = 1", "X")]
    [InlineData("let <X: Int = 1", "X")]
    [InlineData("let ?.X by lazy { 1 }", "X")]
    [InlineData("let :X: Int = 1", "X")]
    [InlineData("let :X = 1", "X")]
    [InlineData("let -> X = 1", "X")]
    [InlineData("private let $X: Int\nget() = 1", "X")]
    [InlineData("let private $X: Int = 1", "X")]
    [InlineData("let $private X: Int = 1", "X")]
    [InlineData("var let $X: Int = 1", "X")]
    [InlineData("let $Int X = 1", "X")]
    // Literals. A string or a character has a name itself.
    [InlineData("let 2nd: Int = 1", "nd")]
    [InlineData("let 1.5 X = 1", "X")]
    [InlineData("let \"X\": Int = 1", "X")]
    [InlineData("let \"X\" = 1", "X")]
    [InlineData("let \"$X\" = 1", "X")]
    [InlineData("let \"\"\"X\"\"\" = 1", "X")]
    [InlineData("let 'X' = 1", "X")]
    [InlineData("let \"X\" Int = 1", "X")]
    [InlineData("let \"a\" X = 1", "X")]
    [InlineData("let \"a ${1} b\" X = 1", "X")]
    // Keywords that are not the name.
    [InlineData("let if X = 1", "X")]
    [InlineData("let true X: Int = 1", "X")]
    // Brackets before the name are no part of it.
    [InlineData("let [Int] X = [1]", "X")]
    [InlineData("let (a: Int) X = 1", "X")]
    [InlineData("let <T> X: Int = 1", "X")]
    // After other words.
    [InlineData("let static $X: Int = 1", "X")]
    [InlineData("let Int* X = 1", "X")]
    [InlineData("let Int *X = 1", "X")]
    [InlineData("let static \"X\": Int = 1", "X")]
    [InlineData("let List<Int>? &X = [1]", "X")]
    [InlineData("let extern \"C\" X: Int", "X")]
    public void UseOfAVariableWithStrayTokensBeforeItsName_AddsNoDiagnostic(string declaration, string name)
        => AssertOnlySyntaxErrorsForUses(declaration, name);

    [Theory]
    [InlineData("let X, Y: Int")]
    [InlineData("var X, Y: Int = 5")]
    [InlineData("let X = 1, Y = 2")]
    [InlineData("let X: Int, Y: Int")]
    [InlineData("let X: List<Int> = [1, 2], Y: Int = F(1, 2)")]
    [InlineData("let X: Unknown<Int, String>, Y: Int")]
    [InlineData("let X = 1 < 2, Y = 2")]
    [InlineData("let X = 1 < 2, Z: List<Int> = [1], Y = 2")]
    [InlineData("let X = a < b, List<Int> Y")]
    [InlineData("let X = \"a, ${F(1, 2)}\", Y = 2")]
    [InlineData("let X by lazy { 1 }, Y = 2")]
    [InlineData("let X Int by lazy { 1 }, Y = 2")]
    [InlineData("let X, Z, Y")]
    [InlineData("let X, Y { get; set; }")]
    [InlineData("let Int X, Y")]
    [InlineData("let Int X, Int Y")]
    [InlineData("let Int X, List<Int>? Y")]
    [InlineData("let X, Y by lazy { 1 }")]
    [InlineData("let X, Y get() = 1")]
    [InlineData("let X, private Y: Int")]
    [InlineData("let X, $Y: Int")]
    [InlineData("let $X, \"Y\": Int")]
    [InlineData("let (X, Y) = 5")]
    [InlineData("let (X: Int, Y: Int) = 5")]
    [InlineData("let (Int X, Int Y) = 5")]
    [InlineData("let (let X, let Y) = 5")]
    [InlineData("let private (X, Y) = 5")]
    [InlineData("let private {X, Y} = 5")]
    [InlineData("let var (X, Y) = 5")]
    [InlineData("var let (X, Y) = 5")]
    [InlineData("let let (X, Y) = 5")]
    [InlineData("let ((X, Z), Y) = 5")]
    [InlineData("let [X, Y] = 5")]
    [InlineData("let {X, Y} = 5")]
    public void UsesOfTheVariablesInAList_AddNoDiagnostic(string declaration)
    {
        AssertOnlySyntaxErrorsForUses(declaration, "X");
        AssertOnlySyntaxErrorsForUses(declaration, "Y");
    }

    [Theory]
    [InlineData("func (a: Int) F() { }")]
    [InlineData("func (a: Int) F(): Int { return 1 }")]
    [InlineData("func (a *Int) F() { }")]
    [InlineData("func (a: Map<Int, (Int) -> Int>) F() { }")]
    [InlineData("func (let a: Int) F() { }")]
    [InlineData("func () Int F() { }")]
    [InlineData("func (a: Int) $F() { }")]
    [InlineData("func (F() { }")]
    [InlineData("private func (a: Int) F() { }")]
    [InlineData("func private (a: Int) F() { }")]
    [InlineData("func <T> F(a: T) { }")]
    [InlineData("func <T : Comparable<T>> F(a: T): T = a")]
    [InlineData("func [T] F(a: T) { }")]
    [InlineData("func *F() { }")]
    [InlineData("func $F(): Int = 1")]
    [InlineData("func : F() { }")]
    [InlineData("func \"F\"() { }")]
    [InlineData("func self.F() { }")]
    [InlineData("func if F() { }")]
    [InlineData("func let $F() { }")]
    [InlineData("func static $F() { }")]
    [InlineData("func Int* F() { }")]
    [InlineData("func extern \"C\" F() { }")]
    [InlineData("func static \"F\"() { }")]
    [InlineData("func -> F() { }")]
    public void UseOfAFunctionWithStrayTokensBeforeItsName_AddsNoDiagnostic(string declaration)
        => AssertOnlySyntaxErrorsForUses(declaration, "F()");

    [Theory]
    [InlineData("class $T { }")]
    [InlineData("class 2T(let X: Int) { }")]
    [InlineData("class \"T\" { }")]
    [InlineData("class <U> T { }")]
    [InlineData("class (let X: Int) T { }")]
    [InlineData("class $T(\nlet X: Int\n) {\nfunc G() { }\n}")]
    [InlineData("struct *T { let X: Int }")]
    [InlineData("struct $T(let X: Int)")]
    [InlineData("interface $T { }")]
    [InlineData("object $T { }")]
    [InlineData("enum $T { A }")]
    public void UseOfATypeWithStrayTokensBeforeItsName_AddsNoDiagnostic(string declaration)
    {
        AssertOnlySyntaxErrors($"{declaration}\nfunc F(t: T) {{ Print(t) }}\nfunc Main() {{ T(1).X = T() }}");
        AssertOnlySyntaxErrors($"class A {{\n{declaration}\nfunc F(t: T) {{ Print(t) }}\n}}\nfunc Main() {{ A.T(1).X = A.T() }}");
        AssertOnlySyntaxErrors($"func Main() {{\n{declaration}\nT(1).X = T()\n}}");
    }

    [Theory]
    [InlineData("func $Main() { }")]
    [InlineData("func (a: Int) Main() { }")]
    [InlineData("func \"Main\"() { }")]
    public void MainWithStrayTokensBeforeItsName_IsNotMissing(string main) => AssertOnlySyntaxErrors(main);

    /// <summary>
    /// The name after a <c>:</c> where the declared one is due is the declared one, unless it can be the type.
    /// </summary>
    [Theory]
    [InlineData("let : Config: Int = 1", "Config")]
    [InlineData("func : Config() { }", "Config(1, 2)")]
    [InlineData("let : Total = 1", "Total")]
    public void NameAfterAColonThatIsNotTheType_IsDeclared(string declaration, string use)
        => AssertSyntaxErrors(1, $"class Config(let N: Int)\n{declaration}\nfunc Main() {{ Print({use}) }}");

    [Theory]
    [InlineData("let $X: Int", false)]
    [InlineData("let X, Y = 5", false)]
    [InlineData("let X = 5, Y: Int", false)]
    [InlineData("let $var X = 5", false)]
    [InlineData("let (var X, Y) = 5", false)]
    [InlineData("let (Y, var X) = 5", false)]
    [InlineData("let Y = 1, var X = 2", false)]
    [InlineData("var $X = 5", false)]
    public void AssignmentToALetWithStrayTokens_IsReportedWhenItHasAValue(string declaration, bool isReported)
    {
        // At the top level, 'let $var X' is two declarations.
        var (_, diagnostics) = AnalyzeWithSyntaxErrors($"func Main() {{\n{declaration}\nX = 2\n}}");

        Assert.Equal(isReported ? [DiagnosticDescriptors.Binder.CannotAssignToLet] : [], diagnostics.Select(static diagnostic => diagnostic.Descriptor));
    }

    /// <summary>
    /// Asserts that <paramref name="use"/>, of what <paramref name="declaration"/> declares, adds no diagnostic to
    /// the syntax errors in a class, in a struct, at the top level and in a function.
    /// </summary>
    private static void AssertOnlySyntaxErrorsForUses(string declaration, string use)
    {
        foreach (var keyword in new[] { "class", "struct" })
        {
            AssertOnlySyntaxErrors($"{keyword} A {{\n{declaration}\nfunc G() {{ Print(self.{use}); Print({use}) }}\n}}\nfunc Main() {{ Print(A().{use}) }}");
        }

        AssertOnlySyntaxErrors($"{declaration}\nfunc Main() {{ Print({use}) }}");
        AssertOnlySyntaxErrors($"func Main() {{\n{declaration}\nPrint({use})\n}}");
    }

    // ---- A declaration after a stray token ----

    [Theory]
    [InlineData("( let x = 1")]
    [InlineData("( var x = 1")]
    [InlineData("[ let x = 1")]
    [InlineData("[ var x = 1")]
    [InlineData("(let x = 1)")]
    [InlineData("(var x: Int = 1)")]
    [InlineData("[let x = 1]")]
    public void UseOfALocalAfterAStrayOpenBracketOrInBrackets_AddsNoDiagnostic(string declaration)
        => AssertSyntaxErrors(1, $"func Main() {{\n{declaration}\nPrint(x)\n}}");

    [Theory]
    [InlineData("(var X: Int = 0)", "X")]
    [InlineData("[private var X: Int = 0]", "X")]
    [InlineData("((let X: Int, let Y: Int))", "X")]
    [InlineData("(func F(): Int = 1)", "F()")]
    [InlineData("(func F(): Int { return 1 })", "F()")]
    [InlineData("private (var X: Int = 0)", "X")]
    [InlineData("public final [func F(): Int = 1]", "F()")]
    public void UseOfADeclarationInBrackets_AddsNoDiagnostic(string declaration, string use)
    {
        AssertOnlySyntaxErrors($"class A {{\n{declaration}\nfunc G() {{ Print(self.{use}); Print({use}) }}\n}}\nfunc Main() {{ Print(A().{use}) }}");
        AssertOnlySyntaxErrors($"{declaration}\nfunc Main() {{ Print({use}) }}");
    }

    [Theory]
    [InlineData("( class B { }")]
    [InlineData(". class B { }")]
    [InlineData("(class B { })")]
    [InlineData("private ( class B { }")]
    [InlineData("private (class B { })")]
    public void UseOfATypeAfterAStrayTokenOrInBrackets_AddsNoDiagnostic(string type)
        => AssertOnlySyntaxErrors($"{type}\nfunc F(b: B) {{ Print(b) }}\nfunc Main() {{ F(B()) }}");

    [Theory]
    [InlineData("( init(n: Int) { N = n }")]
    [InlineData(". init(n: Int) { N = n }")]
    [InlineData("(init(n: Int) { N = n })")]
    [InlineData("private ( init(n: Int) { N = n }")]
    [InlineData("private . init(n: Int) { N = n }")]
    [InlineData("private (init(n: Int) { N = n })")]
    public void ConstructorAfterAStrayTokenOrInBrackets_MayBeCalled(string constructor)
        => AssertOnlySyntaxErrors($"class A {{\nlet N: Int\n{constructor}\n}}\nfunc Main() {{ Print(A(1).N) }}");

    [Theory]
    [InlineData("private (")]
    [InlineData("private [")]
    [InlineData("private ?[")]
    [InlineData("private .")]
    [InlineData("private ?.")]
    [InlineData("public final (")]
    [InlineData("private ( .")]
    [InlineData("( private (")]
    [InlineData("private ( private")]
    public void UseOfADeclarationAfterModifiersAndAStrayToken_AddsNoDiagnostic(string text)
    {
        AssertSyntaxErrors(1, $"class A {{\n{text} var X: Int = 0\nfunc G() {{ X = 1; Print(self.X) }}\n}}\nfunc Main() {{ Print(A().X) }}");
        AssertSyntaxErrors(1, $"class A {{\n{text} func F(a: Int): Int {{ return a }}\nfunc G(): Int = F(1)\n}}\nfunc Main() {{ A().F(1) }}");
        AssertSyntaxErrors(1, $"class A {{\n{text} init(n: Int) {{ }}\n}}\nfunc Main() {{ A(1) }}");
        AssertSyntaxErrors(1, $"{text} class B {{ }}\nfunc Main() {{ let b: B = B(); Print(b) }}");
        AssertSyntaxErrors(1, $"{text} let X: Int = 0\nfunc Main() {{ Print(X) }}");
        AssertSyntaxErrors(1, $"{text} func Main() {{ }}");
    }

    [Theory]
    [InlineData("class A {\noverride ( func ToString(): String = \"a\"\n}")]
    [InlineData("class A {\nprivate class K { }\nprivate ( let P: K = K()\n}")]
    [InlineData("abstract class A {\nabstract . func F(): Int\n}\nclass B : A() {\noverride func F(): Int = 1\n}")]
    [InlineData("open class A {\nopen ( func F(): Int = 1\n}\nclass B : A() {\noverride func F(): Int = 1\n}")]
    [InlineData("open ( class A { }\nclass B : A() { }")]
    public void ModifiersBeforeAStrayToken_AddNoDiagnostic(string source) => AssertSyntaxErrors(1, $"{source}\nfunc Main() {{ }}");

    // ---- A type's keyword before the name of a type ----

    [Theory]
    [InlineData("let A: class Int = 1")]
    [InlineData("let A: struct Int = 1")]
    [InlineData("let A: interface Int = 1")]
    [InlineData("let A: private class Int = 1")]
    [InlineData("let A: class Int")]
    [InlineData("let A: class Int { get; }")]
    [InlineData("let A: class List<Int> = [1]")]
    [InlineData("let A: List<class Int> = [1]")]
    [InlineData("let A: (String, class Int) -> Int = 1")]
    [InlineData("func F(x: class Int) { }")]
    [InlineData("func F(x: String, y: struct Int): Int { return y }")]
    [InlineData("func F(): struct Int { return 1 }")]
    [InlineData("let A = 1 as class Int")]
    [InlineData("let A = 1 as? class Int")]
    [InlineData("let A = 1 is class Int")]
    [InlineData("func F(x: ref class Int) { }")]
    [InlineData("func F(x: class Int): class Int { return x }")]
    [InlineData("func F(x: class Int, y: struct Int) { }")]
    [InlineData("let A: class Int = 1 as class Int")]
    [InlineData("let A: (class Int) -> private class Int")]
    public void TypeKeywordBeforeTheNameOfAType_HidesNoErrorsOfOtherMembers(string declaration)
    {
        foreach (var keyword in new[] { "class", "struct", "interface" })
            AssertOnlyMismatch($"{keyword} C {{\n{declaration}\nfunc Last(): Int = \"bad\"\n}}\nfunc Main() {{ }}");
        AssertOnlyMismatch($"class C {{\nclass D {{\n{declaration}\n}}\nfunc Last(): Int = \"bad\"\n}}\nfunc Main() {{ }}");
        AssertOnlyMismatch($"{declaration}\nfunc Last(): Int = \"bad\"\nfunc Main() {{ }}");
    }

    [Theory]
    [InlineData("class D { }\nclass C {\nlet A: class D = 1\nfunc Last(): D = \"bad\"\n}")]
    [InlineData("class C {\nlet A: class D = 1\nfunc Last(): D = \"bad\"\n}\nclass D { }")]
    [InlineData("class C {\nlet A: class D = 1\nfunc Last(): D = \"bad\"\nclass D { }\n}")]
    [InlineData("extension class Int { }\nfunc Last(): Int = \"bad\"")]
    [InlineData("class C {\nlet A: class Exception = 1\nfunc Last(): Exception = \"bad\"\n}")]
    public void TypeKeywordBeforeTheNameOfADeclaredType_HidesNoErrorsOfItsUses(string source)
        => AssertOnlyMismatch($"{source}\nfunc Main() {{ }}");

    [Theory]
    [InlineData("class C {\nlet A: class D { }\nlet B: D = D()\n}\nfunc Main() { C.D() }")]
    [InlineData("struct C {\nlet A: class D { }\nlet B: D = D()\n}\nfunc Main() { }")]
    [InlineData("class C : D() {\nlet A: class E { }\n}\nlet A: class D { }\nfunc Main() { let d: D = D() }")]
    [InlineData("let A: class D { let X: Int = 1 } , class E { }\nfunc Main() { E() }")]
    [InlineData("class C : B.Q() {\nlet A: class E { }\n}\nclass B {\nlet Z: class Q { }\n}\nfunc Main() { }")]
    [InlineData("class P : B() {\nclass C : Q() {\nlet A: class E { }\n}\n}\nopen class B {\nlet Z: class Q { }\n}\nfunc Main() { }")]
    [InlineData("import C.D\nclass C {\nlet A: class D { }\n}\nfunc Main() { }")]
    [InlineData("namespace N\nimport N.D\nlet A: class D { }\nfunc Main() { }")]
    [InlineData("import D.X\nlet A: class D { }\nfunc Main() { }")]
    [InlineData("import A.D\nlet g: class C { }\nopen class A : C() { }\nfunc Main() { }")]
    [InlineData("import System.Text.StringBuilder\nlet A: class StringBuilder = 1\nfunc Main() { StringBuilder().Append(1) }")]
    [InlineData("open class B {\nopen class D { }\n}\nclass C : B() {\nlet A: class D = 1\nlet E: D = D()\n}\nfunc Main() { }")]
    public void TypeAfterAMissingType_IsDeclared(string source) => AssertOnlySyntaxErrors(source);

    [Theory]
    [InlineData("let A: class Int = 1, var B: Int = 2", "B")]
    [InlineData("let A: class Int, func B(): Int = 2", "B()")]
    [InlineData("let A: (class Int, let B: Int = 2", "B")]
    [InlineData("let A: class Int = 1, let B: class Int = 2", "B")]
    public void DeclarationOnTheLineAfterATypeKeywordBeforeAType_IsDeclared(string declarations, string use)
    {
        AssertOnlySyntaxErrors($"class C {{\n{declarations}\nfunc F(): Int = {use}\n}}\nfunc Main() {{ }}");
        AssertOnlySyntaxErrors($"{declarations}\nfunc Main() {{ Print({use}) }}");
    }

    private static void AssertOnlyMismatch(string source)
        => Assert.Same(DiagnosticDescriptors.Binder.TypeMismatch, Assert.Single(AnalyzeWithSyntaxErrors(source).Diagnostics).Descriptor);

    // ---- A declaration with a modifier but without its keyword ----

    [Theory]
    [InlineData("private X: Int = 1")]
    [InlineData("public X: Int")]
    [InlineData("public X = 1")]
    [InlineData("public X { get; set; }")]
    [InlineData("private final X: List<Int> = [1]")]
    [InlineData("private X: Int get() = 1")]
    [InlineData("private X: Int\nget() = 1\nprivate set(v) { Print(v) }")]
    [InlineData("private X: Int get() { return 1 } private set(v) { Print(v) }")]
    public void UseOfAVariableWithAModifierButWithoutItsKeyword_AddsNoDiagnostic(string declaration)
    {
        foreach (var keyword in new[] { "class", "struct" })
        {
            AssertSyntaxErrors(1, $"{keyword} A {{\n{declaration}\nfunc F(): Int {{ X = 2; return X + self.X }}\n}}\nfunc Main() {{ Print(A().X) }}");
        }

        AssertSyntaxErrors(1, $"{declaration}\nfunc Main() {{ X = 2; Print(X + 1) }}");
    }

    [Theory]
    [InlineData("public F(): Int = 1")]
    [InlineData("public F() { }")]
    [InlineData("private F(a: Int): Int { return a }")]
    [InlineData("private F(\nprivate a: Int,\nb: Int\n): Int { return a }")]
    [InlineData("public F<T>(a: T): T = a")]
    [InlineData("private infix F(a: Int): Int = a")]
    [InlineData("infix F(a: Int): Int = a")]
    [InlineData("override F(): Int = 1")]
    public void UseOfAFunctionWithAModifierButWithoutItsKeyword_AddsNoDiagnostic(string declaration)
    {
        foreach (var keyword in new[] { "class", "struct" })
        {
            AssertSyntaxErrors(1, $"{keyword} A {{\n{declaration}\nfunc G() {{ F(); self.F() }}\n}}\nfunc Main() {{ Print(A().F()) }}");
        }

        AssertSyntaxErrors(1, $"{declaration}\nfunc Main() {{ Print(F()) }}");
    }

    [Theory]
    [InlineData("public B(n: Int) { N = n }")]
    [InlineData("private B(Int n) { N = n }")]
    [InlineData("public B(n: Int) : this() { }")]
    [InlineData("func B(Int n) { N = n }")]
    // An 'init' on the line of its error belongs to it.
    [InlineData("public B(n: Int): Foo, init() { }")]
    [InlineData("public B(n: Int) -> init() { }")]
    [InlineData("public B(n: Int) => init()")]
    [InlineData("public B(n: Int) init() { }")]
    [InlineData("private readonly B(n: Int) => init()")]
    [InlineData("public B<T>(n: T) => init()")]
    [InlineData("func B(n Int) => init()")]
    // So does one after the ':' that follows its parameters, wherever the error is.
    [InlineData("public B(n: Int): private init() { }")]
    [InlineData("public B(\nn: Int\n): private init() { }")]
    [InlineData("public B(n: Int): init() { }")]
    [InlineData("private readonly B(n: Int): init() { }")]
    [InlineData("func B(n Int): init() { }")]
    [InlineData("public B(\nn: Int\n): init() { }")]
    [InlineData("func init(\nn: Int\n): init() { }")]
    [InlineData("public B<T>(n: T) { }")]
    [InlineData("private final B(n: Int) { N = n }")]
    [InlineData("private readonly B(n: Int) { N = n }")]
    public void MemberWithoutItsKeywordNamedLikeItsType_IsABrokenConstructor(string declaration)
    {
        foreach (var keyword in new[] { "class", "struct" })
        {
            AssertSyntaxErrors(1, $"{keyword} B {{\nlet N: Int\n{declaration}\n}}\nfunc Main() {{ B(1); B(1, 2); Print(B().N) }}");
            AssertSyntaxErrors(1, $"{keyword} B(let N: Int) {{\nlet M: Int\n{declaration}\n}}\nfunc Main() {{ B(1); B(1, 2); Print(B().M) }}");
        }

        AssertSyntaxErrors(1, $"class A {{\nclass B {{\nlet N: Int\n{declaration}\n}}\n}}\nfunc Main() {{ A.B(1) }}");
    }

    [Theory]
    [InlineData("private X: Int = 1", "Print(X); X = 2")]
    [InlineData("private X(): Int = 1", "Print(X())")]
    [InlineData("let y =\nprivate X: Int = 1", "Print(X)")]
    [InlineData("let y =\nprivate Int X = 1", "Print(X)")]
    public void UseOfALocalWithoutItsKeyword_AddsNoDiagnostic(string declaration, string uses)
        => AssertSyntaxErrors(1, $"func Main() {{\n{declaration}\n{uses}\n}}");

    [Theory]
    [InlineData("class A private F(): Int = 1", "F()")]
    [InlineData("class A private F<T>(a: T): T = a", "F(1)")]
    [InlineData("class A(let X: Int) private F(n: Int) { }", "F(1); Print(A(1).X)")]
    [InlineData("class A private X: Int = 1", "X")]
    public void DeclarationWithoutItsKeywordAfterATypeHeader_IsDeclared(string declaration, string use)
        => AssertSyntaxErrors(1, $"{declaration}\nfunc Main() {{ {use} }}");

    [Fact]
    public void ConstructorAfterTheHeaderOfALocalType_AbandonsTheType()
        => AssertSyntaxErrors(1, "func Main() {\nclass L private constructor(let X: Int)\nlet l = L(1)\nPrint(l.X)\n}");

    [Theory]
    [InlineData("func X(Int n)\n{\nPrint(Missing)\n}", "X()")]
    [InlineData("func X() foo\n{\nPrint(Missing)\n}", "X()")]
    [InlineData("class X N: Int)\n{\nfunc F(): Int = N\n}", "Print(X(1).F())")]
    [InlineData("struct X N: Int)\n{\nfunc F(): Int = N\n}", "Print(X(1).F())")]
    [InlineData("class X let N: Int\n{\nfunc F(): Int = N\n}", "Print(X(1).F())")]
    public void BodyOnTheLineAfterABrokenLocalHeader_AddsNoDiagnostic(string declaration, string use)
        => AssertSyntaxErrors(1, $"func Main() {{\n{declaration}\n{use}\n}}");

    [Theory]
    [InlineData("private infix: Int = 1", "infix")]
    [InlineData("private vararg: Int = 1", "vararg")]
    [InlineData("private field: Int = 1", "field")]
    [InlineData("private infix(a: Int): Int = a", "infix(1)")]
    public void SoftKeywordAfterAModifier_IsDeclared(string declaration, string use)
        => AssertSyntaxErrors(1, $"class A {{\n{declaration}\n}}\nfunc Main() {{ Print(A().{use}) }}");

    [Theory]
    [InlineData("func Unit Main() { }")]
    [InlineData("public Main() { }")]
    [InlineData("public static void Main() { }")]
    [InlineData("static public void Main() { }")]
    [InlineData("func void Main() { }")]
    [InlineData("public Int Main() { return 0 }")]
    public void MainWithItsTypeBeforeItsName_IsNotMissing(string source) => AssertOnlySyntaxErrors(source);

    [Theory]
    [InlineData("public String F(String a) { return a }")]
    [InlineData("public String F<T>(T a) { return a }")]
    [InlineData("func String F(a: String) { return a }")]
    public void CallOfAFunctionNamedLikeOneWithItsTypeBeforeItsName_AddsNoDiagnostic(string declaration)
        => AssertOnlySyntaxErrors($"func F(a: Int): Int = a\n{declaration}\nfunc Main() {{ Print(F(\"a\")) }}");

    [Theory]
    [InlineData("let Int by = 5", "by")]
    [InlineData("let Int by: Int = 5", "by")]
    [InlineData("public Int by", "by")]
    [InlineData("func Int by() { return 1 }", "by()")]
    [InlineData("internal Int by() { return 1 }", "by()")]
    [InlineData("internal static Int by() { return 1 }", "by()")]
    [InlineData("let static Int by = 5", "by")]
    public void DeclarationNamedByAfterItsType_DeclaresItsName(string declaration, string use)
        => AssertOnlySyntaxErrors($"class A {{\n{declaration}\n}}\n{declaration}\nfunc Main() {{\nPrint(A().{use})\nPrint({use})\n}}");

    [Theory]
    [InlineData("let Config Config = Config(1)")]
    [InlineData("let Config by lazy { Config(1) }")]
    [InlineData("let Config Int = 1")]
    [InlineData("public static Config Config = Config(1)")]
    [InlineData("public static Config? Config = Config(1)")]
    [InlineData("let static Config Config = Config(1)")]
    [InlineData("let static Config[] Config = Config(1)")]
    [InlineData("let Config Config shl 4")]
    [InlineData("let Config Int shl 4")]
    public void VariableNamedLikeAType_StillDeclaresItsName(string declaration)
        => AssertOnlySyntaxErrors($"class Config(let N: Int)\n{declaration}\nclass A {{\n{declaration}\n}}\nfunc Main() {{ Print(Config.Nope); Print(A().Config) }}");

    [Theory]
    [InlineData("let W: Int static private Int T = 2")]
    [InlineData("var W: Int static private Int T = 2")]
    public void TextThatStartsWithAWordAfterAProperty_AbandonsIt(string declaration)
        => AssertOnlySyntaxErrors($"class A {{\n{declaration}\n}}\nfunc Main() {{ Print(A().W) }}");

    [Fact]
    public void TextThatStartsWithAWordAfterATypeHeader_AbandonsTheType()
        => AssertOnlySyntaxErrors("class C\nclass B extends private C\nfunc Main() { B(1) }");

    [Theory]
    [InlineData("class A let N: Int) { func F(): Int = 1 }", "A(1).F()")]
    [InlineData("struct A let X: Int, let Y: Int) { }", "A(1, 2).X")]
    [InlineData("class A private let N: Int { }", "A(1)")]
    [InlineData("class A N: Int, let M: Int) { }", "A(1, 2)")]
    [InlineData("class A let N: Int = 1", "N")]
    [InlineData("class A var N: Int { get() = 5 }", "N")]
    [InlineData("class A private Int N = 5", "N")]
    [InlineData("class A public Int F(Int a, Int b) { }", "A(F(1, 2))")]
    [InlineData("class A let N: Int = Config.get(1), let M: Int) { }", "A(1, 2)")]
    public void DeclarationKeywordAfterATypeHeader_AbandonsTheType(string declaration, string use)
    {
        AssertOnlySyntaxErrors($"{declaration}\nfunc Main() {{ Print({use}) }}");
        AssertOnlySyntaxErrors($"func Main() {{\n{declaration}\nPrint({use})\n}}");
        AssertOnlySyntaxErrors($"class Outer {{\n{declaration}\nfunc G() {{ Print({use}) }}\n}}\nfunc Main() {{ }}");
    }

    [Theory]
    [InlineData("enum A let N: Map<Int, Int> = 1")]
    [InlineData("enum A let N: Int { get() = 1 }")]
    public void DeclarationWhereTheBodyOfATypeIsDue_IsDeclared(string declaration)
        => AssertOnlySyntaxErrors($"{declaration}\nfunc Main() {{ Print(N) }}");

    [Theory]
    [InlineData("var let Calls: Int = 0")]
    [InlineData("let var Calls: Int = 0")]
    [InlineData("private var let Calls: Int = 0")]
    [InlineData("var private let Calls: Int = 0")]
    [InlineData("var let Int Calls = 0")]
    [InlineData("var let let Calls: Int = 0")]
    [InlineData("let var let Calls: Int = 0")]
    [InlineData("var var private let Calls: Int = 0")]
    public void AssignmentToADeclarationWithBothLetAndVar_AddsNoDiagnostic(string declaration)
    {
        AssertOnlySyntaxErrors($"{declaration}\nfunc Main() {{\nCalls += 1\nCalls = 2\n}}");
        AssertOnlySyntaxErrors($"class A {{\n{declaration}\nfunc F() {{ Calls += 1 }}\n}}\nfunc Main() {{ A().Calls = 1 }}");
        AssertOnlySyntaxErrors($"func Main() {{\n{declaration}\nCalls += 1\nCalls = 2\n}}");
    }

    [Fact]
    public void LocalNamedFieldAfterItsTypeInAnAccessor_IsDeclared()
        => AssertOnlySyntaxErrors("class A {\nvar X: Int get() {\nlet Int field = 1\nreturn field\n}\n}\nfunc Main() { }");

    [Fact]
    public void KeywordAsTheNameAfterTwoKeywords_LeavesTheNextLineToItsDeclaration()
        => AssertOnlySyntaxErrors("let var infix\nfunc Main() { Print(infix) }");

    // ---- An abandoned declaration named 'field' ----

    [Theory]
    [InlineData("let field x = 1")]
    [InlineData("var field x = 1")]
    [InlineData("func field x() { }")]
    [InlineData("func field: Int = 1")]
    [InlineData("let field: = 1")]
    public void FieldInAnAccessor_IsTheBackingField_BesideAnAbandonedDeclarationOfThatName(string abandoned)
    {
        const string Valid = "var X: Int = 1 get() = field set(v) { field = v }";
        const string Invalid = "var X: Int = 1 set(v) { field = \"a\" }";
        AssertOnlySyntaxErrors($"{abandoned}\nclass A {{ {Valid} }}\nfunc Main() {{ }}");
        AssertOnlySyntaxErrors($"{abandoned}\n{Valid}\nfunc Main() {{ }}");
        AssertOnlySyntaxErrors($"class A {{\n{abandoned}\n{Valid}\n}}\nfunc Main() {{ }}");

        // It has the type of the property, not that of the abandoned declaration.
        AssertTypeMismatch($"{abandoned}\nclass A {{ {Invalid} }}\nfunc Main() {{ }}");
        AssertTypeMismatch($"class A {{\n{abandoned}\n{Invalid}\n}}\nfunc Main() {{ }}");

        static void AssertTypeMismatch(string source)
            => Assert.Same(DiagnosticDescriptors.Binder.TypeMismatch, Assert.Single(AnalyzeWithSyntaxErrors(source).Diagnostics).Descriptor);
    }

    [Theory]
    [InlineData("let field = )\nfield = v")]
    [InlineData("let field = )\nif true { field = v }")]
    [InlineData("func field x() { }\nfield = \"a\"")]
    public void AbandonedLocalNamedFieldInAnAccessor_CanBeAssigned(string body)
    {
        // Nothing can have the name there, as for a local that is not broken.
        AssertOnlySyntaxErrors($"class A {{\nvar X: Int = 1 set(v) {{\n{body}\n}}\n}}\nfunc Main() {{ }}");
    }

    [Theory]
    [InlineData("var X: Int get() {\nlet field = )\nreturn field\n}")]
    [InlineData("var X: Int get() {\nfunc field x() { }\nreturn field\n}")]
    [InlineData("var X: Int get() {\nfor field in ) { }\nreturn field\n}")]
    [InlineData("var X: Int set(v) {\nlet field = )\nfield = v\n}")]
    public void AbandonedLocalNamedFieldInAnAccessor_LeavesUnknownHowThePropertyGetsItsValue(string property)
    {
        AssertOnlySyntaxErrors($"class A {{\n{property}\n}}\nfunc Main() {{ }}");
        AssertOnlySyntaxErrors($"{property}\nfunc Main() {{ }}");
    }

    [Theory]
    [InlineData("get() {\nlet field = )\nreturn field\n}")]
    [InlineData("get() {\nfor field in ) { }\nreturn field\n}")]
    [InlineData("get() = other set(v) {\nlet field = )\nfield = v\n}")]
    public void AbandonedLocalNamedFieldInAnAccessor_LeavesUnknownWhetherAStructHoldsTheValue(string accessors)
    {
        AssertOnlySyntaxErrors($"struct S(let A: Int) {{\nvar X: S {accessors.Replace("other", "S(1)", StringComparison.Ordinal)}\n}}\nfunc Main() {{ }}");
        AssertOnlySyntaxErrors($"struct S {{\nvar X = [1] {accessors.Replace("other", "[2]", StringComparison.Ordinal)}\n}}\nfunc Main() {{ }}");
    }

    [Fact]
    public void FieldUsedInOneAccessor_BesideAnAbandonedLocalOfThatNameInTheOther_IsTheBackingField()
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors(
            "struct S(let A: Int) {\nvar X: S get() = field set(v) {\nlet field = )\n}\n}\nfunc Main() { }");

        Assert.Same(DiagnosticDescriptors.Binder.StructContainsItself, Assert.Single(diagnostics).Descriptor);
    }

    [Theory]
    [InlineData("class A { func field( { }")]
    [InlineData("func field x() { }\nclass A {")]
    public void CallOfFieldInAnAccessor_BesideAnAbandonedFunctionOfThatName_IsReported(string start)
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors($"{start}\nvar X: Int = 1 get() = field()\n}}\nfunc Main() {{ }}");

        Assert.Same(DiagnosticDescriptors.Binder.NotCallable, Assert.Single(diagnostics).Descriptor);
    }

    [Theory]
    [InlineData("let field = )")]
    [InlineData("for field in ) { }")]
    [InlineData("let y = other.field )")]
    [InlineData("return field + )")]
    public void FieldOnlyInAnAbandonedStatement_LeavesUnknownWhetherThePropertyIsStored(string statement)
        => AssertOnlySyntaxErrors($$"""
            class A(let other: B) {
                var X: Int get() {
                    {{statement}}
                    return 1
                }
                func F() { X = 2 }
            }
            struct S(let other: B) {
                var X: S get() {
                    {{statement}}
                    return S(B(1))
                }
                var Items = [1] get() {
                    {{statement}}
                    return [2]
                }
            }
            class B(let field: Int)
            var Y: Int get() {
                {{statement}}
                return 1
            }
            func Main() { }
            """);

    // ---- An abandoned member with the name of a property ----

    [Theory]
    [InlineData("func Up( { }")]
    [InlineData("let Up String = \"a\"")]
    public void PropertyNamedLikeAnAbandonedMember_NeedsNoAssignment(string abandoned)
    {
        // The assignment may mean the abandoned one.
        foreach (var assignment in new[] { "Up = \"a\"", "self.Up = \"a\"", "Up = \"a\"\nF()\nPrint(Up)", "if true { (self).Up = \"a\" }" })
        {
            foreach (var keyword in new[] { "class", "struct" })
            {
                AssertOnlySyntaxErrors($"{keyword} P {{\nlet Up: String\n{abandoned}\ninit {{\n{assignment}\n}}\nfunc F() {{ }}\n}}\nfunc Main() {{ }}");
                AssertOnlySyntaxErrors($"{keyword} P {{\n{abandoned}\nvar Up: String\ninit(n: Int) {{\n{assignment}\n}}\nfunc F() {{ }}\n}}\nfunc Main() {{ }}");
            }
        }
    }

    [Fact]
    public void PropertyNamedLikeAMemberThatIsNotSupported_NeedsNoAssignment()
        => AssertErrors(
            "class P {\nlet Up: String\nfunc Up<T>(x: Int) { }\ninit { Up = \"a\" }\n}\nfunc Main() { }",
            "SILK2015 3:8: A generic method is not yet supported by the compiler");

    [Fact]
    public void AbandonedLocalWithANameInScope_DeclaresNothing()
    {
        AssertOnlySyntaxErrors("""
            func Main() {
                let x = 1
                let x = )
                Print(x + 1)
            }
            """);
    }

    [Fact]
    public void CallToAbandonedFunction_AddsNoDiagnostic()
    {
        AssertOnlySyntaxErrors("""
            func F(: Int) { }
            func Main() {
                F(1)
            }
            """);
    }

    [Fact]
    public void CallOfADeclaredFunctionNamedLikeAnAbandonedOne_AddsNoDiagnostic()
    {
        // The call may mean the abandoned one, as a call of a method does.
        AssertOnlySyntaxErrors("""
            func F(: Int) { }
            func F() { }
            func Main() {
                F(1)
            }
            """);
    }

    // ---- A local function that the parser abandoned ----

    [Theory]
    [InlineData("func G(a Int, b: Int) { }")]
    [InlineData("func G() Int { return 1 }")]
    [InlineData("func Int G() { return 1 }")]
    [InlineData("private Int G() { return 1 }")]
    [InlineData("func G(: Int) { }")]
    [InlineData("func let G(a: Int, b: Int) { }")]
    [InlineData("func var Int G() { return 1 }")]
    // Without its parameters, the name before the dot is that of the return type.
    [InlineData("func G System.Int32 { return 1 }")]
    [InlineData("func G System.Nullable<Int> { return 1 }")]
    [InlineData("func G<T> System.Int32 = 1")]
    public void AbandonedLocalFunction_HidesWhatHasItsNameFurtherOut(string function)
    {
        var uses = $$"""
            {{function}}
            G(1, 2)
            G<Int>(1, 2)
            let sum: Int = G(1, 2) + G
            G.Size
            G = 3
            if true { Print("${G(1, 2)}") }
            """;
        AssertOnlySyntaxErrors($"func Main() {{\n{uses}\n}}");
        AssertOnlySyntaxErrors($"func G(a: String) {{ }}\nfunc Main() {{\n{uses}\n}}");
        AssertOnlySyntaxErrors($"class G(a: String) {{ }}\nfunc Main() {{\n{uses}\n}}");
        AssertOnlySyntaxErrors($"class A {{\nfunc G(a: String) {{ }}\nfunc F() {{\n{uses}\n}}\n}}\nfunc Main() {{ }}");
        AssertOnlySyntaxErrors($"class A {{\nlet G: String = \"a\"\ninit {{\n{uses}\n}}\n}}\nfunc Main() {{ }}");
    }

    [Fact]
    public void CallOfAnAbandonedLocalFunctionNamedLikeABuiltIn_AddsNoDiagnostic()
        => AssertOnlySyntaxErrors("func Main() {\nfunc Print(a Int, b: Int) { }\nPrint(1, 2)\n}");

    [Theory]
    [InlineData("let G = 1\nfunc G(a Int, b: Int) { }\nG(1, 2)")]
    [InlineData("let G = )\nfunc G(a Int, b: Int) { }\nG(1, 2)")]
    // A value that cannot be called hides no function.
    [InlineData("func G(a Int, b: Int) { }\nif true {\nlet G = 1\nG(1, 2)\n}")]
    public void CallOfAnAbandonedLocalFunctionNamedLikeAVariable_AddsNoDiagnostic(string body)
        => AssertOnlySyntaxErrors($"func G(a: Int) {{ }}\nfunc Main() {{\n{body}\n}}");

    [Fact]
    public void CallInAnotherFunctionThanAnAbandonedLocalOne_IsReported()
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors("""
            func G(a: Int) { }
            func F() { func G(a Int, b: Int) { } }
            func Main() { G(1, 2) }
            """);

        Assert.Same(DiagnosticDescriptors.Binder.TooManyArguments, Assert.Single(diagnostics).Descriptor);
    }

    [Theory]
    [InlineData("func G System.Int32 { return 1 }")]
    [InlineData("func G System.Nullable<Int> { return 1 }")]
    public void AbandonedFunctionWithoutParametersBeforeADottedType_IsDeclared(string function)
    {
        AssertOnlySyntaxErrors($"{function}\nfunc Main() {{ G() }}");
        AssertOnlySyntaxErrors($"class A {{\n{function}\nfunc F() {{ G() }}\n}}\nfunc Main() {{ A().G() }}");
    }

    [Fact]
    public void AbandonedLocalFunctionNamedMain_IsNotTheEntryPoint()
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors("func F() {\nfunc Main( { }\n}");

        Assert.Same(DiagnosticDescriptors.Binder.MissingMainFunction, Assert.Single(diagnostics).Descriptor);
    }

    [Theory]
    [InlineData("func Main( { }")]
    [InlineData("public func Main( { }")]
    [InlineData("import func Main() { }")]
    [InlineData("func Main() 5")]
    public void AbandonedMain_IsDeclared(string source)
    {
        AssertOnlySyntaxErrors(source);
    }

    [Theory]
    [InlineData("class A {\n    func F() {\n        Print(1)\n}\nfunc Main() { }")]
    [InlineData("func F() {\n    Print(1)\nfunc Main() { }")]
    [InlineData("func F() {\n    let x =")]
    [InlineData("class A(x: Int {\n    func F() { }\nfunc Main() { }")]
    [InlineData("func F() {\n    Print({ 1)\n}\nfunc Main() { }")]
    [InlineData("func Main(x: Int) { }\nclass A {\nfunc Main() { }")] // The one in A may be the entry point.
    public void FileThatEndsInAnUnclosedBody_ReportsNoMissingMain(string source) => AssertOnlySyntaxErrors(source);

    /// <summary>
    /// The declarations after a missing <c>}</c> are read as part of the open body, so a use before it may mean one of them.
    /// </summary>
    [Theory]
    [InlineData("func G() { }", "G()")]
    [InlineData("func G(a: Int): Int {\n    return a\n}", "let x: Int = G(1) + 1")]
    [InlineData("private func G() = 1", "Print(G())")]
    [InlineData("private\nfunc G() = 1", "Print(G())")]
    [InlineData("func G<T>(a: T) { }", "G(1)")]
    [InlineData("func Print(a: Int, b: Int) { }", "Print(1, 2)")]
    [InlineData("let X: Int = 1", "Print(X + 1)")]
    [InlineData("let X = 1, Y = 2", "Print(X + Y)")]
    [InlineData("var X: Int = 1", "X = 2")]
    [InlineData("var X: Int\n    get() { return 1 }\n    set(v) { }", "X = 2")]
    [InlineData("class B(let X: Int) { }", "let b: B = B(1)\n    Print(b.X)")]
    [InlineData("open class B { }", "Print(B() == B())")]
    [InlineData("struct B { }", "B()")]
    [InlineData("interface B { }", "let b: B = 1")]
    [InlineData("object B { let X: Int = 1 }", "Print(B.X)")]
    [InlineData("enum B { X }", "Print(B.X)")]
    // Another declaration before it, on its line or not closed either.
    [InlineData("class C { }\nfunc H() { }; func G() { }", "G()")]
    [InlineData("func H() {\nfunc G() { }", "G()")]
    [InlineData("class C {\nlet X: Int = 1\nfunc G() { }", "G()")]
    [InlineData("func G() {", "G()")]
    // A broken one, or one in text that is skipped.
    [InlineData("func G(a Int) { }", "G(1)")]
    [InlineData("public X: Int = 1", "Print(X)")]
    [InlineData("public Int X = 1", "Print(X)")]
    [InlineData("func H( {\nfunc G() { }", "G()")]
    [InlineData("Print(1) func G() { }", "G()")]
    public void DeclarationAfterAMissingCloseBrace_IsKnownBeforeIt(string declaration, string use)
    {
        string[] unclosed =
        [
            "class A {\n    func F() {\n        Print(1)\n}",
            "class A {\n    func F() { }\n",
            "struct A {\n    let Z: Int = 1\n",
            "func F() {\n    Print(1)\n",
            "func F() {\n    if true {\n        Print(1)\n}",
            "let F = {\n    Print(1)\n",
        ];
        foreach (var body in unclosed)
            AssertOnlySyntaxErrors($"func Main() {{\n    {use}\n}}\n{body}\n{declaration}\n");
    }

    /// <summary>
    /// What such a type declares is not known, so a type that inherits from it lacks nothing.
    /// </summary>
    [Theory]
    [InlineData("class C : I { }")]
    [InlineData("struct C : I { }")]
    [InlineData("class C : B(), I { override func G() { } }")]
    [InlineData("class C : A(), I { }")]
    [InlineData("class C : A.I { }")]
    [InlineData("interface J : I { func Z() }\nclass C : J { override func Z() { } }")]
    public void TypeThatInheritsFromOneDeclaredAfterAMissingCloseBrace_AddsNoDiagnostic(string type)
    {
        var start = $"{type}\nfunc Main() {{\n    let i: I = C()\n    i.F()\n    C().F()\n}}\n";
        AssertOnlySyntaxErrors($"{start}class A {{\n    func H() {{\n}}\ninterface I {{\n    func F()\n}}\nopen class B {{ }}\n");

        // The interface itself never closes.
        AssertOnlySyntaxErrors($"{start}open class A {{ }}\nopen class B {{ open func G() {{ }} }}\ninterface I {{\n    func F()\n".Replace("A.I", "I", StringComparison.Ordinal));
    }

    /// <summary>
    /// Branches without a common type are right where an <c>Object</c> is taken, and in <c>Print</c>.
    /// </summary>
    [Theory]
    [InlineData("true ? 1 : \"a\"")]
    [InlineData("if true { 1 } else { \"a\" }")]
    [InlineData("when 1 { 1 -> 1; else -> \"b\" }")]
    [InlineData("true ? 1 : (true ? \"a\" : 'c')")]
    public void CallOfANameDeclaredAfterAMissingCloseBrace_TakesMixedBranches(string argument)
    {
        AssertOnlySyntaxErrors($"func Main() {{ Print({argument}) }}\nclass A {{ func Print() {{\n}}\n");
        AssertOnlySyntaxErrors($"func Main() {{ G({argument}); B({argument}); X({argument}); X.F({argument}) }}\nfunc F() {{\nfunc G() {{ }}\nclass B {{ }}\nlet X: Int = 1\n");
        AssertOnlySyntaxErrors($"func Main() {{ G({argument}) }}\nfunc G(a: Object $) {{ }}\n");
    }

    [Theory]
    [InlineData("import System.Text.StringBuilder", "class StringBuilder { }", "StringBuilder().Append(1)")]
    [InlineData("import B.C", "class B { class C { } }", "C()")]
    public void ImportOfANameDeclaredAfterAMissingCloseBrace_AddsNoDiagnostic(string import, string declaration, string use)
        => AssertOnlySyntaxErrors($"{import}\nfunc Main() {{ {use} }}\nclass A {{\n    func F() {{\n}}\n{declaration}\n");

    /// <summary>
    /// Which of the declarations a use means is not known, so an assignment that is right for one of them is not reported.
    /// </summary>
    [Fact]
    public void AssignmentToANameDeclaredAfterAMissingCloseBrace_AddsNoDiagnostic()
        => AssertOnlySyntaxErrors("func Main() { x = 2 }\nfunc F() {\n    let x = 1\n    if x > 1 {\n}\nvar x: Int = 0\n");

    [Theory]
    [InlineData("func Main(x: Int): Int = x")]
    [InlineData("func Main(x: Int): String = \"a\"\nfunc Main(x: String) { }")]
    [InlineData("let Main: Int = 1")]
    public void DeclarationNamedLikeAnAbandonedMain_IsNotCheckedAsTheEntryPoint(string other)
    {
        // The abandoned Main may be the entry point.
        AssertOnlySyntaxErrors($"func Main() -> Int {{ return 0 }}\n{other}");
        AssertOnlySyntaxErrors($"{other}\nfunc Main() 5");
    }

    /// <summary>
    /// A <c>;</c> before the rest of a function or property reports nothing about what the declaration lacks.
    /// </summary>
    [Theory]
    [InlineData("func X(): Int; { return 1 }")]
    [InlineData("func X(): Int; = 5")]
    [InlineData("func X(); : Int { return 1 }")]
    [InlineData("func X(); -> Int = 1")]
    [InlineData("func X();; { }")]
    public void RestOfAFunctionAfterASemicolon_ReportsNothingMore(string function)
    {
        AssertOnlySyntaxErrors($"class A {{\n{function}\n}}\nfunc Main() {{ Print(A().X()) }}");
        AssertOnlySyntaxErrors($"{function}\nfunc Main() {{ Print(X()) }}");
    }

    [Theory]
    [InlineData("var X; : Int = 1")]
    [InlineData("var X; = 1")]
    [InlineData("var X: Int; = 1")]
    [InlineData("var X: Int get() = 1; set(v) { }")]
    [InlineData("var X: Int get() = 1; private set")]
    public void RestOfAPropertyAfterASemicolon_ReportsNothingMore(string property)
    {
        AssertOnlySyntaxErrors($"class A {{\n{property}\n}}\nfunc Main() {{ Print(A().X); A().X = 2 }}");
        AssertOnlySyntaxErrors($"{property}\nfunc Main() {{ Print(X); X = 2 }}");
    }

    // ---- A broken line that may be an accessor of the property before it ----

    [Theory]
    [InlineData("static get() = 1")]
    [InlineData("public static get() = 1")]
    [InlineData("static public get() = 1")]
    [InlineData("public Int get() = 1")]
    [InlineData("public List<Int>? get() = 1")]
    [InlineData("func get() = 1")]
    [InlineData("public func get(): Int = 1")]
    [InlineData("func static get() = 1")]
    [InlineData("let get() = 1")]
    [InlineData("var set(v) { }")]
    [InlineData("subscript get() = 1")]
    [InlineData("[A] set(v) { }")]
    [InlineData("@Inline set(v) { }")]
    [InlineData("@Inline(1) set(v) { }")]
    [InlineData("@Inline\nget() = 1")]
    [InlineData("@Inline\npublic func get() = 1")]
    [InlineData("5\nprivate Y: Int")]
    [InlineData("[A] public func get() = 1")]
    [InlineData("static func get() = 1")]
    [InlineData("func get() = 1 let Q: Int = 1")]
    [InlineData("; get() = 1")]
    [InlineData("; get() = 1; let Q: Int = 1")]
    [InlineData("; getter() = 1; let Q: Int = 1")]
    [InlineData("foo; let Q: Int = 1")]
    [InlineData("; private set")]
    [InlineData(") get() = 1")]
    [InlineData("getter() = 1")]
    [InlineData("Get() = 1")]
    [InlineData("{ 1 }")]
    [InlineData("foo")]
    [InlineData("let = 5")]
    [InlineData("func () = 1")]
    [InlineData("let : Int = 5")]
    [InlineData("func -> Int { }")]
    [InlineData("let $set(v) { }")]
    [InlineData("var *set(value) { field = value }")]
    [InlineData("let $get(): Int = 1")]
    [InlineData("func $get() = 1")]
    [InlineData("func \"get\"() = 1")]
    [InlineData("var \"set\"(v) { }")]
    [InlineData("let : Int get() = 1")]
    public void BrokenLineAfterAProperty_LeavesItsAccessorsUnknown(string line)
    {
        foreach (var property in new[] { "var X: Int", "let X: Int", "var X: Int = 1" })
        {
            foreach (var keyword in new[] { "class", "struct" })
            {
                AssertOnlySyntaxErrors($$"""
                    {{keyword}} A {
                    {{property}}
                    {{line}}
                    }
                    func Main() {
                        let a = A()
                        a.X = 2
                        a.X += 1
                        Print(a.X)
                    }
                    """);
            }

            AssertOnlySyntaxErrors($$"""
                {{property}}
                {{line}}
                func Main() {
                    X = 2
                    X += 1
                    Print(X)
                }
                """);
        }
    }

    [Theory]
    [InlineData("var X: Int")]
    [InlineData("var X: Int = 1")]
    [InlineData("var X = 1")]
    [InlineData("var X: Int\nset(v) { }")]
    public void PropertyWithUnknownAccessors_HasAnUnknownType(string property)
        => AssertOnlySyntaxErrors($$"""
            class A {
            {{property}}
            static get() = 1
            }
            func Main() {
                let s: String = A().X
            }
            """);

    [Theory]
    [InlineData("class A {\nvar X: Int\nset(v) { field = v }\nstatic get() = 1\n}\nfunc Main() { A().X = 1 }")]
    [InlineData("class A {\nvar X: Int\nget() = 1\n@Inline set(v) { }\n}\nfunc Main() { A().X = 1 }")]
    [InlineData("var X: Int = 1\nget() = 1\npublic func set(v) { }\nfunc Main() { X = 1 }")]
    [InlineData("class A {\nvar X: Int\n[A]\n}\nfunc Main() { }")]
    [InlineData("class A {\nvar X: Int\n[A get() = 1\nfunc F() { }\n}\nfunc Main() { }")]
    [InlineData("struct A {\nvar X: Int\nget() = 1\n@Inline(1 set(v) { }\nfunc F() { }\n}\nfunc Main() {\nvar a = A()\na.X = 2\n}")]
    [InlineData("var X: Int\n[A set(v) { }\nfunc Main() { }")]
    [InlineData("class A {\nvar X: Int func get() = 1\n}\nfunc Main() { }")]
    [InlineData("var X: Int func get() = 1\nfunc Main() { }")]
    [InlineData("class A {\nlet X: Int\nstatic get() = 1\nfunc set_X(v: Int) { }\n}\nfunc Main() { }")]
    [InlineData("class A {\nvar X: Int\nstatic get() = 1\nfunc set_X(v: Int) { }\n}\nfunc Main() { }")]
    [InlineData("class A {\nvar X: Int\nstatic get() = 1\ninit() { Print(X) }\n}\nfunc Main() { }")]
    [InlineData("class A {\nvar X: Int\nstatic get() = 1\ninit() { F() }\nfunc F() { }\n}\nfunc Main() { }")]
    [InlineData("struct A {\nvar X: Int\n@Inline set(v) { }\nfunc F() { X = 2 }\n}\nfunc Main() { }")]
    [InlineData("struct P {\nvar N: Int = 1\n}\nstruct A {\nvar X: P\n@Inline set(v) { }\nfunc F() { X.N = 2 }\n}\nfunc Main() { }")]
    [InlineData("struct A {\nvar X: A\nstatic get() = A()\n}\nfunc Main() { }")]
    [InlineData("let A: Int = X\nlet X: Int\nstatic get() = 1\nfunc Main() { }")]
    public void PropertyWithUnknownAccessors_ReportsNothingThatDependsOnThem(string source) => AssertOnlySyntaxErrors(source);

    [Fact]
    public void FunctionNamedLikeABrokenAccessor_IsDeclared()
    {
        AssertOnlySyntaxErrors("""
            class A {
                let X: Int = 1
                func get(): Int = X
            }
            func Main() {
                Print(A().get())
            }
            """);
    }

    [Fact]
    public void AbandonedDeclaration_KeepsErrorsInOtherDeclarations()
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors("""
            func F(: Int) { }
            func Main() {
                let x: Int = "text"
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Same(DiagnosticDescriptors.Binder.TypeMismatch, diagnostic.Descriptor);
    }

    // ---- An error expression where a value is used ----
    // The parser abandons the whole statement on an error, so these trees are built by
    // hand: the identifier ERR in the source is replaced with an error expression.

    [Theory]
    [InlineData("Print(ERR + 1)")]
    [InlineData("Print(1 + ERR)")]
    [InlineData("Print(-ERR)")]
    [InlineData("Print(!ERR)")]
    [InlineData("Print(ERR)")]
    [InlineData("Print(ERR == \"a\")")]
    [InlineData("let x: Int = ERR")]
    [InlineData("let x: String = ERR + 1")]
    [InlineData("let x = ERR")]
    [InlineData("let x = ERR\nPrint(x + 1)")]
    [InlineData("var x = ERR\nx = 2\nPrint(x)")]
    public void ErrorExpression_AsOperandArgumentOrInitializer_AddsNoDiagnostic(string body)
    {
        var unit = WithErrorExpressions($$"""
            func Main() {
            {{body}}
            }
            """);
        DiagnosticBag syntaxDiagnostics = [];
        syntaxDiagnostics.Report(DiagnosticDescriptors.Parser.UnexpectedToken, unit.Declarations[0].Span, "ERR");
        Assert.Empty(Analyze(unit, syntaxDiagnostics).Diagnostics);
    }

    /// <summary>
    /// Parses <paramref name="source"/>, which must have no syntax errors and one function,
    /// and replaces each identifier <c>ERR</c> in its statements with an error expression.
    /// </summary>
    private static CompilationUnit WithErrorExpressions(string source)
    {
        var parser = new Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        var unit = parser.Parse();
        Assert.Empty(parser.Diagnostics);

        var function = Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
        var block = Assert.IsType<BlockFunctionBody>(function.Body).Block;
        var body = new BlockFunctionBody(new Block(block.OpenBrace, [.. block.Statements.Select(Splice)], block.Semicolons, block.CloseBrace));
        var spliced = new FunctionDeclaration(
            function.Modifiers, function.FuncKeyword, function.ExplicitInterface, function.Name, function.TypeParameters, function.OpenParen,
            function.Parameters, function.CloseParen, function.Colon, function.ReturnType, function.Constraints, body);
        return new CompilationUnit(unit.Source, unit.NamespaceDirective, unit.Imports, unit.Semicolons, [spliced], unit.EndOfFile);
    }

    private static Statement Splice(Statement statement) => statement switch
    {
        ExpressionStatement s => new ExpressionStatement(Splice(s.Expression), s.Semicolon),
        LocalDeclarationStatement s => new LocalDeclarationStatement(
            s.Modifiers, s.Keyword, s.Name, s.Colon, s.Type, s.EqualsToken,
            s.Initializer is null ? null : Splice(s.Initializer), s.ByKeyword, s.DelegateTarget, s.Accessors),
        _ => statement,
    };

    private static Expression Splice(Expression expression) => expression switch
    {
        IdentifierExpression { Name: "ERR" } e => new ErrorExpression(e.Span, "Expected expression", []),
        BinaryExpression e => new BinaryExpression(Splice(e.Left), e.Operator, Splice(e.Right)),
        UnaryExpression e => new UnaryExpression(e.Kind, Splice(e.Operand), e.OperatorTokens, e.IsPostfix),
        CallExpression e => new CallExpression(
            e.Callee,
            e.OpenParen,
            new SeparatedList<Argument>(
                [.. e.Arguments.Select(a => new Argument(a.Name, a.Colon, a.Ampersand, Splice(a.Expression)))],
                e.Arguments.Separators),
            e.CloseParen,
            e.TrailingLambda),
        _ => expression,
    };
}

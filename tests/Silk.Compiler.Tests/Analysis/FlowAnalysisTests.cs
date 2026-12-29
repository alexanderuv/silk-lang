using Silk.Compiler.Analysis;
using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Tests.Lowering;
using Silk.Compiler.Text;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Analysis;

/// <summary>
/// Flow analysis of the lowered program: reachability (missing returns and
/// unreachable code), definite assignment, and single assignment of <c>let</c>.
/// </summary>
public sealed class FlowAnalysisTests
{
    // ---- Lowered nodes ----

    [Fact]
    public void RightOperandOfACoalesce_MayNotRun()
    {
        var (bound, text) = Bind("""
            func Main() {
                var x: Int
                var y: Int
                let s = if Environment.HasShutdownStarted { "a" } else { x = y; "b" }
                Print(x)
            }
            """);
        Assert.Empty(bound.Diagnostics);
        var program = NodeReplacer.Lower(bound, forIf: static conditional => new BoundCoalesceExpression(
            conditional.Syntax, conditional.Then, conditional.Else ?? throw new InvalidOperationException("The conditional has two branches.")));

        var diagnostics = FlowAnalysis.Analyze(program).Diagnostics.ToList();

        // y is read in the operand, and what the operand assigns to x is not certain after it.
        Assert.All(diagnostics, static diagnostic => Assert.Equal(DiagnosticDescriptors.Binder.UnassignedVariable.Id, diagnostic.Descriptor.Id));
        Assert.Equal([(4, 66), (5, 11)], diagnostics.Select(diagnostic => text.GetLineAndColumn(diagnostic.Span.Start)));
    }

    // ---- Construction ----

    /// <summary>
    /// The base constructor has run, so inherited properties can be used before those of the class have their values
    /// (rule 4.7.3). What can use the whole object cannot.
    /// </summary>
    [Theory]
    [InlineData("Print(Read + self.Read + Written); Written = 2; self.Written += 1; Written++; Print(Computed + self.Computed)")]
    [InlineData("Print(\"$NewLine${self.NewLine}${Encoding}\")")]
    [InlineData("Print(Missing())", "SILK2144 5:7: 'Missing' cannot be used until property 'A' is assigned")]
    [InlineData("self.Missing()", "SILK2144 5:6: 'Missing' cannot be used until property 'A' is assigned")]
    [InlineData("Computed = 1", "SILK2144 5:1: 'Computed' cannot be used until property 'A' is assigned")]
    [InlineData("self.Computed += 1", "SILK2144 5:6: 'Computed' cannot be used until property 'A' is assigned")]
    [InlineData("NewLine = \"\"", "SILK2144 5:1: 'NewLine' cannot be used until property 'A' is assigned")]
    [InlineData("Flush()", "SILK2144 5:1: 'Flush' cannot be used until property 'A' is assigned")]
    [InlineData("let b: Base = self", "SILK2144 5:15: 'self' cannot be used until property 'A' is assigned")]
    public void InheritedProperty_CanBeUsedBeforeTheObjectIsAssigned(string statements, params string[] errors)
        => AssertErrors($$"""
            open class Base(let Read: Int, var Written: Int = 1) : System.IO.StringWriter() { func Missing(): Int = 1
            var Computed: Int get() = 1 set(v) { } }
            class C : Base(1) { let A: Int
            init {
            {{statements}}
            A = 1 } }
            func Main() { }
            """, errors);

    /// <summary>
    /// In a struct, code uses most properties through their backing fields, which are followed too.
    /// </summary>
    [Theory]
    [InlineData("init { }", "SILK2138 3:5: Property 'A' must be assigned by an initializer or an 'init' block")]
    [InlineData("init { Print(A); A = 1 }", "SILK2143 4:14: Property 'A' must be assigned before it is used")]
    [InlineData("init { A += 1 }", "SILK2143 4:8: Property 'A' must be assigned before it is used")]
    [InlineData("init { Up(); A = 1 }", "SILK2144 4:8: 'Up' cannot be used until property 'A' is assigned")]
    [InlineData("init { let copy = self; A = 1 }", "SILK2144 4:19: 'self' cannot be used until property 'A' is assigned")]
    [InlineData("init { Copy(); A = 1 }", "SILK2144 4:8: 'Copy' cannot be used until property 'A' is assigned")]
    [InlineData("init { Twice = 2; A = 1 }", "SILK2144 4:8: 'Twice' cannot be used until property 'A' is assigned")]
    [InlineData("init { P = 1; A = 1 }", "SILK2031 4:8: Cannot assign to 'P' because it is declared with 'let' and may already have been assigned")]
    [InlineData("init { A = 1 }\ninit(b: Bool) : self(1) { P = 2 }", "SILK2031 5:27: Cannot assign to 'P' because it is declared with 'let' and may already have been assigned; declare it with 'var' to allow changes")]
    [InlineData("init { In.N += P; A = In.N; Up(); Twice += A }")]
    public void PropertiesOfAStruct_AreAssignedBeforeItIsUsed(string members, params string[] errors)
        => AssertErrors($$"""
            struct Inner(var N: Int)
            struct S(let P: Int, var In: Inner = Inner(1)) {
            var A: Int
            {{members}}
            mutating func Up() { A++ }
            var Twice: Int
            get() = A * 2 mutating set(v) { A = v / 2 } }
            func Main() { }
            """, errors);

    [Theory]
    [InlineData("init() { }", "SILK2146 3:1: This constructor must assign property 'A' on every path")]
    [InlineData("init(b: Bool) { if b { return }; A = 1 }", "SILK2146 3:24: This constructor must assign property 'A' on every path")]
    [InlineData("init(b: Bool) { A = 1; if b { return }; Up() }")]
    public void ConstructorOfAStruct_AssignsEveryProperty(string constructor, params string[] errors)
        => AssertErrors($"struct S {{\nvar A: Int\n{constructor}\nmutating func Up() {{ A++ }} }}\nfunc Main() {{ }}", errors);

    [Theory]
    [InlineData("init { }", "SILK2138 2:5: Property 'A' must be assigned by an initializer or an 'init' block")]
    [InlineData("init { if true { A = 1 } }")]
    [InlineData("init { if false { A = 1 } }", "SILK2138 2:5: Property 'A' must be assigned by an initializer or an 'init' block")]
    [InlineData("init { while Show() > 0 { A = 1 } }", "SILK2138 2:5: Property 'A' must be assigned by an initializer or an 'init' block", "SILK2144 3:14: 'Show' cannot be used until property 'A' is assigned")]
    [InlineData("init { for i in 1...3 { A = 1 } }", "SILK2138 2:5: Property 'A' must be assigned by an initializer or an 'init' block")]
    [InlineData("init() { }", "SILK2146 3:1: This constructor must assign property 'A' on every path")]
    [InlineData("init(b: Bool) { if b { A = 1 } }", "SILK2146 3:1: This constructor must assign property 'A' on every path")]
    [InlineData("init(b: Bool) { if b { return }; A = 1 }", "SILK2146 3:24: This constructor must assign property 'A' on every path")]
    [InlineData("init(b: Bool) { if b { return } }", "SILK2146 3:24: This constructor must assign property 'A' on every path", "SILK2146 3:1: This constructor must assign property 'A' on every path")]
    [InlineData("init() { A = 1 }\ninit(n: Int) { }", "SILK2146 4:1: This constructor must assign property 'A' on every path")]
    [InlineData("init(b: Bool) { if b { A = 1 } else { A = 2 } }")]
    [InlineData("init(b: Bool) { A = 1; if b { return }; Show() }")]
    [InlineData("init(b: Bool) { while true { if b { A = 1; break } } }")]
    [InlineData("init(b: Bool) { while true { } }")]
    [InlineData("init { A = 1 }\ninit() { }\ninit(n: Int) { Show(n) }")]
    public void Property_IsAssignedOnEveryPathOfConstruction(string members, params string[] errors)
        => AssertErrors($"class C {{\nvar A: Int\n{members}\nfunc Show(n: Int = 0): Int = n }}\nfunc Main() {{ }}", errors);

    [Theory]
    [InlineData("Print(A)", "SILK2143 5:7: Property 'A' must be assigned before it is used")]
    [InlineData("Print(self.A + A)", "SILK2143 5:12: Property 'A' must be assigned before it is used")]
    [InlineData("A += 1", "SILK2143 5:1: Property 'A' must be assigned before it is used")]
    [InlineData("self.A++", "SILK2143 5:6: Property 'A' must be assigned before it is used")]
    [InlineData("let old = ++A", "SILK2143 5:13: Property 'A' must be assigned before it is used")]
    [InlineData("A = A", "SILK2143 5:5: Property 'A' must be assigned before it is used")]
    [InlineData("Print(\"$A\")", "SILK2143 5:8: Property 'A' must be assigned before it is used")]
    [InlineData("if true { A = 1 }; Print(A); Show()")]
    [InlineData("if 1 > 0 { A = 1 }; Print(A)", "SILK2143 5:27: Property 'A' must be assigned before it is used")]
    [InlineData("Show()", "SILK2144 5:1: 'Show' cannot be used until property 'A' is assigned")]
    [InlineData("self.Show(1)", "SILK2144 5:6: 'Show' cannot be used until property 'A' is assigned")]
    [InlineData("(self).Show(1)", "SILK2144 5:8: 'Show' cannot be used until property 'A' is assigned")]
    [InlineData("ToString()", "SILK2144 5:1: 'ToString' cannot be used until property 'A' is assigned")]
    [InlineData("Print(Computed)", "SILK2144 5:7: 'Computed' cannot be used until property 'A' is assigned")]
    [InlineData("Print(self.Checked)", "SILK2144 5:12: 'Checked' cannot be used until property 'A' is assigned")]
    [InlineData("Checked = 1", "SILK2144 5:1: 'Checked' cannot be used until property 'A' is assigned")]
    [InlineData("Checked += 1", "SILK2144 5:1: 'Checked' cannot be used until property 'A' is assigned")]
    [InlineData("self.Checked++", "SILK2144 5:6: 'Checked' cannot be used until property 'A' is assigned")]
    [InlineData("Take(self)", "SILK2144 5:6: 'self' cannot be used until property 'A' is assigned")]
    [InlineData("let same = (self)", "SILK2144 5:13: 'self' cannot be used until property 'A' is assigned")]
    [InlineData("Print(\"${self}\")", "SILK2144 5:10: 'self' cannot be used until property 'A' is assigned")]
    [InlineData("Print(self === self)", "SILK2144 5:7: 'self' cannot be used until property 'A' is assigned", "SILK2144 5:16: 'self' cannot be used until property 'A' is assigned")]
    [InlineData("while true { Show(); A = 1; break }", "SILK2144 5:14: 'Show' cannot be used until property 'A' is assigned")]
    [InlineData("A = 1; A += A; Show(Computed); Checked += Computed; self.Checked = A; Take(self)")]
    public void ObjectThatIsNotAssigned_CannotBeUsed(string statements, params string[] errors)
        => AssertErrors($$"""
            class C {
            var Checked: Int = 1 set(v) { field = v }
            var A: Int
            init {
            {{statements}}
            A = 1 }
            var Computed: Int get() = 1
            func Show(n: Int = 0): Int = n }
            func Take(c: C) { }
            func Main() { }
            """, errors);

    /// <summary>
    /// A change of a struct in a property calls the getter and the setter, and is one use.
    /// </summary>
    [Theory]
    [InlineData("I.N = 5", 1)]
    [InlineData("I.N += 5", 1)]
    [InlineData("I.N++", 1)]
    [InlineData("I.Add()", 1)]
    [InlineData("self.I.N = 5", 6)]
    public void ChangeOfAStructThroughACustomSetter_IsReportedOnce(string statement, int column)
        => AssertErrors(
            $"struct S(var N: Int) {{ mutating func Add() {{ N++ }} }}\nclass C {{\nvar I: S = S(1) set(v) {{ field = v }}\nlet A: Int\ninit {{\n{statement}\nA = 1 }} }}\nfunc Main() {{ }}",
            $"SILK2144 6:{column}: 'I' cannot be used until property 'A' is assigned");

    /// <summary>
    /// Changing a struct in a property reads and assigns the property, and nothing else of the object.
    /// </summary>
    [Theory]
    [InlineData("I = S(1); I.N = 5; I.N += 1; self.I.N++; I.Add(); (self).I.Add()")]
    [InlineData("I = S(1); W = V(I); W.S.N = 5; W.S.N += I.N; W.S.Add()")]
    [InlineData("I.N = 5", "SILK2143 7:1: Property 'I' must be assigned before it is used")]
    [InlineData("self.I.N += 5", "SILK2143 7:6: Property 'I' must be assigned before it is used")]
    [InlineData("I.N++", "SILK2143 7:1: Property 'I' must be assigned before it is used")]
    [InlineData("I.Add()", "SILK2143 7:1: Property 'I' must be assigned before it is used")]
    [InlineData("W.S.N = 5", "SILK2143 7:1: Property 'W' must be assigned before it is used")]
    [InlineData("if true { I = S(1) }; I.N = 1")]
    [InlineData("if 1 > 0 { I = S(1) }; I.N = 1", "SILK2143 7:24: Property 'I' must be assigned before it is used")]
    public void ChangeOfAStructInAProperty_NeedsOnlyTheProperty(string statements, params string[] errors)
        => AssertErrors($$"""
            struct S(var N: Int) { mutating func Add() { N++ } }
            struct V(var S: S)
            class C {
            var I: S
            var W: V
            init {
            {{statements}}
            I = S(1); W = V(I); A = 1 }
            let A: Int }
            func Main() { }
            """, errors);

    /// <summary>
    /// A call uses the object when it runs, after its arguments, in whatever order they are evaluated.
    /// </summary>
    [Theory]
    [InlineData("Show(1, if n > 0 { A = 1; 1 } else { A = 2; 2 })")]
    [InlineData("self.Show(1, if n > 0 { A = 1; 1 } else { A = 2; 2 })")]
    [InlineData("Show(b: if n > 0 { A = 1; 1 } else { A = 2; 2 }, a: G())")]
    public void ArgumentsOfACall_MayAssignTheLastProperty(string statement)
        => AssertErrors($"class C {{\nlet A: Int\ninit(n: Int) {{ {statement} }}\nfunc Show(a: Int, b: Int) {{ }} }}\nfunc G(): Int = 1\nfunc Main() {{ }}");

    /// <summary>
    /// The property that is named is the first that is not assigned, those of the constructor first.
    /// </summary>
    [Fact]
    public void UseOfTheObject_NamesTheFirstUnassignedProperty()
        => AssertErrors(
            "class C(let P: Int) {\nlet A: Int\nlet B: Int = F()\ninit { A = 1; F(); D = 1; F() }\nlet D: Int\nfunc F(): Int = 1 }\nfunc Main() { }",
            "SILK2144 3:14: 'F' cannot be used until property 'A' is assigned",
            "SILK2144 4:15: 'F' cannot be used until property 'D' is assigned");

    [Theory]
    [InlineData("let A: Int\ninit { A = 1; A = 2 }", "SILK2031 3:15: Cannot assign to 'A' because it is declared with 'let' and may already have been assigned")]
    [InlineData("let A: Int\ninit { if true { A = 1 }; self.A = 2 }", "SILK2031 3:32: Cannot assign to 'A' because it is declared with 'let' and may already have been assigned")]
    [InlineData("let A: Int\ninit { do { A = 1 } while P > 1 }", "SILK2031 3:13: Cannot assign to 'A' because it is declared with 'let' and may already have been assigned")]
    [InlineData("let A: Int = 1\ninit { A = 2 }", "SILK2031 3:8: Cannot assign to 'A' because it is declared with 'let' and may already have been assigned")]
    [InlineData("init { A = 2 }\nlet A: Int = P", "SILK2031 3:14: Cannot assign to 'A' because it is declared with 'let' and may already have been assigned")]
    [InlineData("init { P = 2 }", "SILK2031 2:8: Cannot assign to 'P' because it is declared with 'let' and may already have been assigned")]
    [InlineData("let A: Int = 1\ninit { A += 2 }", "SILK2022 3:8: Cannot assign to 'A' because it is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("var A: Int = 1\ninit { A = 2; A = 3 }")]
    public void LetProperty_IsAssignedOnce(string members, params string[] errors)
        => AssertErrors($"class C(let P: Int) {{\n{members}\n}}\nfunc Main() {{ }}", errors);

    [Theory]
    [InlineData("init(o: C) { A = 1; o.A = 1 }", 3, 23)]
    [InlineData("init() { A = 1; C().A = 1 }", 3, 21)]
    [InlineData("init() { A = 1 }\nfunc F() { A = 1 }", 4, 12)]
    public void LetProperty_IsAssignedOnlyByTheConstructionOfItsObject(string members, int line, int column)
        => AssertSingleError($"class C {{\nlet A: Int\n{members} }}\nfunc Main() {{ }}", DiagnosticDescriptors.Binder.CannotAssignToLet, line, column);

    /// <summary>
    /// <c>self(...)</c> leaves every property assigned, so a <c>let</c> cannot be assigned any more.
    /// </summary>
    [Theory]
    [InlineData("Show(); B = B + Computed; Take(self); B += A; if n > 1 { return }; Print(\"${self}\")")]
    [InlineData("A = 1", "SILK2031 6:1: Cannot assign to 'A' because it is declared with 'let' and may already have been assigned; declare it with 'var' to allow changes")]
    [InlineData("if n > 1 { self.D = 1 }", "SILK2031 6:17: Cannot assign to 'D' because it is declared with 'let' and may already have been assigned; declare it with 'var' to allow changes")]
    [InlineData("while true { D = 1; break }", "SILK2031 6:14: Cannot assign to 'D' because it is declared with 'let' and may already have been assigned; declare it with 'var' to allow changes")]
    [InlineData("let a: Int; Print(a)", "SILK2030 6:19: Variable 'a' must be assigned before it is used")]
    public void Delegation_AssignsEveryProperty(string statements, params string[] errors)
    {
        foreach (var (header, constructor) in new[] { ("(let A: Int)", "let E: Int = 0\ninit(e: Bool) : self(1) { }"), ("", "let A: Int\ninit(a: Int) { A = a }") })
        {
            AssertErrors($$"""
                class C{{header}} {
                {{constructor}}
                var B: Int = 1
                init(s: String, n: Int) : self(n) {
                {{statements}} }
                let D: Int = 2
                var Computed: Int get() = B
                func Show() { } }
                func Take(c: C) { }
                func Main() { }
                """, errors);
        }
    }

    // The initializers run in both constructors, and are reported once.
    [Theory]
    [InlineData("init { let a: Int; Print(a) }", "SILK2030", 26)]
    [InlineData("init { let a: Int; a = 1; a = 2 }", "SILK2031", 27)]
    [InlineData("init { while true { break; Print(1) } }", "SILK2032", 28)]
    [InlineData("init(a: String) { let a1: Int; Print(a1) }", "SILK2030", 38)]
    [InlineData("init(a: String) { let a1: Int; a1 = 1; a1 = 2 }", "SILK2031", 40)]
    [InlineData("init(a: String) { return; Print(1) }", "SILK2032", 27)]
    [InlineData("init(n: Int = if true { let a: Int; a } else { 1 }, m: Int) { }", "SILK2030", 37)]
    public void CodeOfConstruction_IsFollowedLikeAFunction(string member, string id, int column)
    {
        var (_, diagnostics, text) = Analyze($"class C {{\n{member}\ninit(a: Int) {{ }}\ninit(a: Bool) {{ }} }}\nfunc Main() {{ }}");

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal((id, (2, column)), (diagnostic.Descriptor.Id, text.GetLineAndColumn(diagnostic.Span.Start)));
    }

    /// <summary>
    /// The initializers run before the body of each constructor that does not delegate (rule 4.6.2), so
    /// when they never end, no body can be reached (rule 6.28).
    /// </summary>
    [Theory]
    [InlineData("init { while true { } }\ninit(n: Int) { Print(1); Print(2) }", "3:16")]
    [InlineData("init(n: Int) { Print(1) }\ninit { while true { } }", "2:16")]
    [InlineData("init { while true { } }\ninit(n: Int) { Print(1) }\ninit(b: Bool) { if b { return; Print(2) } }", "3:16", "4:17")]
    [InlineData("init { while true { } }\ninit { Print(1) }\ninit(n: Int) { Print(2) }", "3:6", "4:16")]
    [InlineData("let A: Int = if true { while true { }; 1 } else { while true { }; 2 }\ninit(n: Int) { Print(A) }", "2:40", "2:67", "3:16")]
    [InlineData("let A: Int\ninit { while true { } }\ninit(n: Int) { }")]
    [InlineData("init { while true { } }\ninit(n: Int) { Print(1) }\ninit(b: Bool) : self(1) { Print(2) }", "3:16")]
    [InlineData("init { while true { break } }\ninit(n: Int) { Print(1) }")]
    public void ConstructorBodyAfterInitializersThatNeverEnd_IsUnreachable(string members, params string[] positions)
    {
        foreach (var keyword in new[] { "class", "struct" })
        {
            var (_, diagnostics, text) = Analyze($"{keyword} C {{\n{members} }}\nfunc Main() {{ }}");

            Assert.All(diagnostics, static diagnostic => Assert.Equal(DiagnosticDescriptors.Binder.UnreachableCode, diagnostic.Descriptor));
            Assert.Equal(positions, diagnostics.Select(diagnostic => text.GetLineAndColumn(diagnostic.Span.Start)).Select(static at => $"{at.Line}:{at.Column}"));
        }
    }

    /// <summary>
    /// The body of a constructor is not reported again after a statement in the initializer that never ends, but it is where there is
    /// none (rule 6.28).
    /// </summary>
    [Theory]
    [InlineData("""
        if Fail() {
            ^1
        } else {
            2
        }
        """, "")]
    [InlineData("""
        when {
            Fail() -> ^1
            else -> 2
        }
        """, "")]
    [InlineData("Fail() ? 1 : 2", "^")]
    public void InitializerBehindAConditionThatNeverEnds_IsReportedInsteadOfTheConstructors(string initializer, string mark)
        => AssertMarkedUnreachable("", $$"""
            class C {
                let P: Int = {{initializer}}
                init() {
                    {{mark}}Print("body")
                }
                init(n: Int) {
                    {{mark}}Print("other body")
                }
            }
            """);

    /// <summary>
    /// A property that is assigned with an error is not reported again.
    /// </summary>
    [Theory]
    [InlineData("var A: Int set(v) { field = v }\ninit { F() }", "SILK2137 2:5: Property 'A' must have an initializer because it has a backing field and a custom setter")]
    [InlineData("let A: Int get() { let field = 1; return field }\ninit { F() }", "SILK2140 2:24: 'field' is a keyword inside a property accessor and cannot be declared")]
    [InlineData("let A: Int\ninit { A = Missing; F() }", "SILK2001 3:12: The name 'Missing' does not exist in the current context")]
    [InlineData("let A: Int\ninit { Missing(A); F() }", "SILK2002 3:8: The function 'Missing' does not exist")]
    [InlineData("let A: Int\ninit { Missing(self.A); F() }", "SILK2002 3:8: The function 'Missing' does not exist")]
    [InlineData("let A: Int\ninit { Missing((self).A); F() }", "SILK2002 3:8: The function 'Missing' does not exist")]
    [InlineData("var A: Int\ninit { Int.TryParse(\"5\", &A); F() }", "SILK2093 3:27: '&' needs a variable, and a property is not one")]
    [InlineData("var A: Int\ninit { Int.TryParse(\"5\", &self.A); F() }", "SILK2093 3:27: '&' needs a variable, and a property is not one")]
    public void PropertyWithAnError_CountsAsAssigned(string members, string error)
        => AssertErrors($"class C {{\n{members}\nfunc F() {{ }} }}\nfunc Main() {{ }}", error);

    // What the abandoned statement does, and so what is assigned after it, is not known.
    [Fact]
    public void AbandonedStatementInABlock_LeavesTheRestOfConstructionUnknown()
        => AssertOnlySyntaxErrors("class C {\nlet A: Int\ninit { let = 1 }\ninit { F() }\nfunc F() { } }\nfunc Main() { }");

    // Whether the block ends is not known, so the constructor may run.
    [Theory]
    [InlineData("init { while true { let = 1 } }")]
    [InlineData("init { let = 1 }\ninit { while true { break } }")]
    [InlineData("init { let = 1; do { if 1 < 2 { break } } while true }")]
    public void AbandonedStatementInABlock_LeavesConstructorsPossiblyReachable(string blocks)
    {
        foreach (var keyword in new[] { "class", "struct" })
            AssertOnlySyntaxErrors($"{keyword} C {{\n{blocks}\ninit(n: Int) {{ Print(1) }} }}\nfunc Main() {{ }}");
    }

    // The loop never ends, whatever the abandoned statement does.
    [Fact]
    public void LoopThatNeverEndsAfterAnAbandonedStatement_MakesConstructorsUnreachable()
    {
        const string Source = "class C {\ninit { let = 1 }\ninit { while true { } }\ninit(n: Int) { Print(1) } }\nfunc Main() { }";
        var diagnostic = Assert.Single(AnalyzeWithSyntaxErrors(Source).Diagnostics);

        Assert.Equal(DiagnosticDescriptors.Binder.UnreachableCode, diagnostic.Descriptor);
        Assert.Equal((4, 16), SourceText.From(Source).GetLineAndColumn(diagnostic.Span.Start));
    }

    // Code before the abandoned statement, and paths without it, are still followed.
    [Theory]
    [InlineData("init(b: Bool) { Print(A); A = 1; let = 1 }", "SILK2143 3:23")]
    [InlineData("init(b: Bool) { F(); let = 1 }", "SILK2144 3:17")]
    [InlineData("init(b: Bool) { if b { let = 1 } }", "SILK2146 3:1")]
    [InlineData("init(b: Bool) { if b { return }; let = 1 }", "SILK2146 3:24")]
    public void ConstructorWithAnAbandonedStatement_IsFollowedWhereItsOutcomeIsKnown(string constructor, string expected)
    {
        var source = $"class C {{\nlet A: Int\n{constructor}\nfunc F() {{ }} }}\nfunc Main() {{ }}";
        var diagnostic = Assert.Single(AnalyzeWithSyntaxErrors(source).Diagnostics);

        var (line, column) = SourceText.From(source).GetLineAndColumn(diagnostic.Span.Start);
        Assert.Equal(expected, $"{diagnostic.Descriptor.Id} {line}:{column}");
    }

    // ---- Methods, and functions without a body ----

    [Theory]
    [InlineData("func F(): Int { Print(1) }", "SILK2010", 6)]
    [InlineData("func F() { let a: Int; Print(a) }", "SILK2030", 30)]
    [InlineData("func F() { let a: Int; a = 1; a = 2 }", "SILK2031", 31)]
    [InlineData("func F(n: Int = if true { let a: Int; a } else { 1 }) { }", "SILK2030", 39)]
    [InlineData("func F() { return; Print(1) }", "SILK2032", 20)]
    public void Method_IsAnalyzed(string method, string id, int column)
    {
        var (_, diagnostics, text) = Analyze($"struct S {{\n{method}\n}}\nfunc Main() {{ }}");

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal((id, (2, column)), (diagnostic.Descriptor.Id, text.GetLineAndColumn(diagnostic.Span.Start)));
    }

    [Theory]
    [InlineData("self = s", 18)]
    [InlineData("s.X = 1", 11)]
    [InlineData("s.X += 1", 11)]
    [InlineData("s.F()", 11)]
    public void ChangeOfAStruct_ReadsTheLocalsItUses(string statement, int column)
        => AssertSingleError(
            $"struct S(var X: Int) {{ mutating func F() {{\nvar s: S; {statement} }} }}\nfunc Main() {{ }}",
            DiagnosticDescriptors.Binder.UnassignedVariable, 2, column);

    // Changing a struct inside a struct uses the outer one twice, and is still one error.
    [Theory]
    [InlineData("o.In.X = 1", 1)]
    [InlineData("o.In.X = n", 1)]
    [InlineData("o.In.X += 1", 1)]
    [InlineData("let old = o.In.X++", 11)]
    [InlineData("o.In.F()", 1)]
    public void ChangeOfAStructInsideAStruct_ReportsAnUnassignedLocalOnce(string statement, int column)
        => AssertSingleError(
            $"struct S(var X: Int) {{ mutating func F() {{ }} }}\nstruct Outer(var In: S)\nfunc G(n: Int) {{ var o: Outer\n{statement} }}\nfunc Main() {{ }}",
            DiagnosticDescriptors.Binder.UnassignedVariable, 4, column);

    [Fact]
    public void JumpInTheValueOfANestedChange_MakesOnlyTheCodeAfterItUnreachable()
    {
        var (_, diagnostics, text) = Analyze(
            "struct S(var X: Int) { mutating func F(n: Int) { } }\nstruct Outer(var In: S)\nfunc G(o: Outer) { var v = o; v.In.X = return }\nfunc H(o: Outer) { var v = o; v.In.F(return)\nv.In.X = 1 }\nfunc Main() { }");

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(("SILK2032", (5, 1)), (diagnostic.Descriptor.Id, text.GetLineAndColumn(diagnostic.Span.Start)));
    }

    [Fact]
    public void FunctionWithoutABody_IsNotReportedForAMissingReturn()
        => AssertSingleError("func F(): Int\nfunc Main() { }", DiagnosticDescriptors.Binder.MissingBody, 1, 6);

    // ---- Variables passed by reference ----

    [Theory]
    [InlineData("var n: Int", "if Int.TryParse(\"1\", &n) && n > 0 { Print(n) }")]
    [InlineData("let n: Int", "Int.TryParse(\"1\", &n); Print(n)")]
    [InlineData("var n: Int", "Int.TryParse(\"1\", &n); n = 2; Int.TryParse(\"1\", &n)")]
    [InlineData("let n: Int", "if Environment.HasShutdownStarted { n = 1 } else { Int.TryParse(\"1\", &n) }; Print(n)")]
    [InlineData("var n: Int", "Math.DivRem(result: &n, a: 7, b: 2); Print(n)")]
    [InlineData("var n = 1", "System.Threading.Interlocked.Increment(&n)")]
    public void OutArgument_AssignsTheLocalAfterTheCall(string declaration, string uses)
        => AssertNoDiagnostics($"func Main() {{\n{declaration}\n{uses}\n}}");

    [Theory]
    [InlineData("var n: Int", "Math.DivRem(n, 2, &n)", 13)]
    [InlineData("var n: Int", "Math.DivRem(result: &n, a: n, b: 2)", 28)]
    [InlineData("var n: Int", "System.Threading.Interlocked.Increment(&n)", 41)]
    [InlineData("var v: System.Numerics.Vector2", "Float.TryParse(\"1\", &v.X)", 22)] // The struct is not assigned by its field
    public void UnassignedLocal_IsReadBeforeTheCall(string declaration, string call, int column)
        => AssertSingleError($"func Main() {{\n{declaration}\n{call}\n}}", DiagnosticDescriptors.Binder.UnassignedVariable, 3, column);

    [Theory]
    [InlineData("let n = 1", "Int.TryParse(\"1\", &n)", 20)]
    [InlineData("let n: Int", "do { Int.TryParse(\"1\", &n) } while Environment.HasShutdownStarted", 25)]
    [InlineData("let n: Int", "Int.TryParse(\"1\", &n); n = 1", 24)]
    public void LetThatMayBeAssigned_IsAssignedAgain(string declaration, string statements, int column)
        => AssertSingleError($"func Main() {{\n{declaration}\n{statements}\n}}", DiagnosticDescriptors.Binder.LetAlreadyAssigned, 3, column);

    // ---- Members ----

    [Theory]
    [InlineData("let sb: System.Text.StringBuilder", "Print(sb.Length)", 7)]
    [InlineData("let sb: System.Text.StringBuilder", "sb.Length = 1", 1)]
    [InlineData("let sb: System.Text.StringBuilder", "sb.Length += 1", 1)]
    [InlineData("let sb: System.Text.StringBuilder", "sb.Length++", 1)]
    [InlineData("var v: System.Numerics.Vector2", "Print(v.X)", 7)]
    [InlineData("var v: System.Numerics.Vector2", "v.X = 1f", 1)]
    [InlineData("var v: System.Numerics.Vector2", "v.X += 1f", 1)]
    [InlineData("var v: System.Numerics.Vector2", "v.X--", 1)]
    public void MemberOfAnUnassignedLocal_IsReportedOnce(string declaration, string use, int column)
        => AssertSingleError($"func Main() {{\n{declaration}\n{use}\n}}", DiagnosticDescriptors.Binder.UnassignedVariable, 3, column);

    [Fact]
    public void AssigningAMember_DoesNotAssignTheLocal()
    {
        // Each variable is reported once per path, and only one of the two paths assigns the member.
        var (_, diagnostics, text) = Analyze("""
            func Main() {
                var v: System.Numerics.Vector2
                if Environment.HasShutdownStarted { v.X = 1f }
                Print(v.X)
            }
            """);

        Assert.All(diagnostics, static diagnostic => Assert.Equal(DiagnosticDescriptors.Binder.UnassignedVariable.Id, diagnostic.Descriptor.Id));
        Assert.Equal([(3, 41), (4, 11)], diagnostics.Select(diagnostic => text.GetLineAndColumn(diagnostic.Span.Start)));
    }

    [Fact]
    public void ObjectOfAnAssignment_RunsBeforeTheValue()
        => AssertNoDiagnostics("""
            func Main() {
                let n: Int
                (if (true) { n = 1
                    System.Text.StringBuilder() } else { n = 2
                    System.Text.StringBuilder() }).Capacity = n
            }
            """);

    [Fact]
    public void JumpInAnArgumentOrAnAssignedValue_MakesTheCodeAfterItUnreachable()
    {
        AssertUnreachable("Math.Sqrt(return)\nPrint(1)", 3);
        AssertUnreachable("var v = System.Numerics.Vector2(); v.X = return\nPrint(1)", 3);
        AssertUnreachable("Environment.ExitCode = return\nPrint(1)", 3);

        static void AssertUnreachable(string body, int line)
        {
            var (_, diagnostics, text) = Analyze($"func Main() {{\n{body}\n}}");
            var diagnostic = Assert.Single(diagnostics);
            Assert.Equal(DiagnosticDescriptors.Binder.UnreachableCode.Id, diagnostic.Descriptor.Id);
            Assert.Equal((line, 1), text.GetLineAndColumn(diagnostic.Span.Start));
        }
    }

    [Fact]
    public void EnvironmentExit_NeverReturns()
    {
        var (_, diagnostics, text) = Analyze("func Main() {\nEnvironment.Exit(1)\nPrint(1)\nPrint(2)\n}");
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal((DiagnosticDescriptors.Binder.UnreachableCode, (3, 1)), (diagnostic.Descriptor, text.GetLineAndColumn(diagnostic.Span.Start)));
        AssertNoDiagnostics("func F(c: Bool): Int { if c { return 1 }; Environment.Exit(3) }\nfunc Main() { }");
    }

    // ---- Receivers ----

    [Fact]
    public void ReceiverOfACall_MustBeAssigned()
        => AssertSingleError("""
            func Main() {
                let text: String
                text.Trim()
            }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 3, 5);

    [Fact]
    public void ReceiverOfACall_RunsBeforeTheArguments()
    {
        AssertNoDiagnostics("""
            func Main() {
                let n: Int
                (if (true) { n = 1
                    "a" } else { n = 2
                    "b" }).PadLeft(n)
            }
            """);

        AssertSingleError("""
            func Main() {
                let n: Int
                n.CompareTo(if (true) { n = 1
                    1 } else { 2 })
            }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 3, 5);
    }

    [Fact]
    public void ArgumentThatJumps_MakesTheCallUnreachable()
        => AssertNoDiagnostics("""
            func F(): Int {
                "a".PadLeft(return 1)
            }
            func Main() { }
            """);

    // The arguments of a safe call run only if there is a receiver (rule 7.5).
    [Theory]
    [InlineData("s?.PadLeft(return)")]
    [InlineData("s?.PadLeft(if true { return } else { return })")]
    [InlineData("s?[return]")]
    [InlineData("s?.Trim()?.PadLeft(return)?[return]")]
    public void ArgumentOfASafeCallThatJumps_LeavesTheCodeAfterItReachable(string call)
        => AssertNoDiagnostics($"func F(s: String?) {{\nlet x = {call}\nPrint(1) }}\nfunc Main() {{ }}");

    [Theory]
    [InlineData("s?.PadLeft(true, if true { return } else { return })", "SILK2007 2:20: Argument for parameter 'totalWidth' of 'String.PadLeft': cannot convert type 'Bool' to 'Int'")]
    [InlineData("s?.Trim()?.PadLeft(true, if true { return } else { return })", "SILK2007 2:28: Argument for parameter 'totalWidth' of 'String.PadLeft': cannot convert type 'Bool' to 'Int'")]
    [InlineData("s?[if true { return } else { return }, true]", "SILK2006 2:48: Too many arguments for 'String.subscript': it takes 1")]
    public void ArgumentOfARejectedSafeCallThatJumps_LeavesTheCodeAfterItReachable(string call, string error)
        => AssertErrors(
            $"func F(s: String?) {{\nlet x = {call}\nPrint(1) }}\nfunc Main() {{ }}",
            error);

    // The index and the value of a safe assignment run only if there is a receiver (rule 6.9.3.1), also in rejected code.
    [Theory]
    [InlineData("b?.Count = if true { return } else { return }")]
    [InlineData("b?.Count += n ?? return")]
    [InlineData("b?.Next?.Count = return")]
    [InlineData("b?.Count = n ?? return")]
    [InlineData("s?[return] = 'a'")]
    [InlineData("s?[n ?? return] = return")]
    [InlineData("b?.Missing = if true { return } else { return }", "SILK2065 3:4: The type 'Box' has no member named 'Missing'")]
    [InlineData("s?[true, if true { return } else { return }] = 'a'", "SILK2006 3:10: Too many arguments for 'StringBuilder.subscript': it takes 1")]
    [InlineData("s?[true] = if true { return } else { return }", "SILK2007 3:4: Argument for parameter 'index' of 'StringBuilder.subscript': cannot convert type 'Bool' to 'Int'")]
    [InlineData("missing?.Count = if true { return } else { return }", "SILK2001 3:1: The name 'missing' does not exist in the current context")]
    [InlineData("missing?.F(if true { return } else { return })", "SILK2001 3:1: The name 'missing' does not exist in the current context")]
    public void JumpInASafeAssignment_LeavesTheCodeAfterItReachable(string statement, params string[] errors)
        => AssertErrors(
            $"class Box(var Count: Int, var Next: Box?)\nfunc F(b: Box?, s: System.Text.StringBuilder?, n: Int?) {{\n{statement}\nPrint(1) }}\nfunc Main() {{ }}",
            errors);

    // With '?.' the end can be reached, and with '!!' or on a value that is never null it cannot, so neither is reported.
    [Theory]
    [InlineData("b.Count = if true { return 1 } else { return 2 }", "SILK2351 3:3: Cannot use 'Count' on a value of type 'Box?' because it may be null; use '?.', '!!' or check for null first")]
    [InlineData("b?.Next.Count = if true { return 1 } else { return 2 }", "SILK2351 3:9: Cannot use 'Count' on a value of type 'Box?' because it may be null; use '?.', '!!' or copy it into a 'let' local and check the copy")]
    [InlineData("s[0] = if true { return 1 } else { return 2 }", "SILK2352 3:1: Cannot index a value of type 'StringBuilder?' because it may be null; use '?[', '!!' or check for null first")]
    [InlineData("missing?.Count = if true { return 1 } else { return 2 }", "SILK2001 3:1: The name 'missing' does not exist in the current context")]
    public void JumpInAnAssignmentThatMayLackAQuestionMark_LeavesOpenWhatIsReachable(string statement, string error)
    {
        AssertErrors($"class Box(var Count: Int, var Next: Box?)\nfunc F(b: Box?, s: System.Text.StringBuilder?): Int {{\n{statement}\nPrint(1) }}\nfunc Main() {{ }}", error);
        AssertErrors($"class Box(var Count: Int, var Next: Box?)\nfunc F(b: Box?, s: System.Text.StringBuilder?): Int {{\n{statement} }}\nfunc Main() {{ }}", error);
    }

    [Theory]
    [InlineData("b?.Count = if true { n = 1; 1 } else { n = 2; 2 }")]
    [InlineData("b?.Count += if true { n = 1; 1 } else { n = 2; 2 }")]
    [InlineData("b?.Next = Int.TryParse(\"1\", &n) ? b : null")]
    [InlineData("s?[if true { n = 1; 1 } else { n = 2; 2 }] = 'a'")]
    [InlineData("b?.Missing = if true { n = 1; 1 } else { n = 2; 2 }", "SILK2065 4:4: The type 'Box' has no member named 'Missing'")]
    public void AssignmentInASafeAssignment_MayNotHappen(string statement, params string[] errors)
        => AssertErrors(
            $"class Box(var Count: Int, var Next: Box?)\nfunc F(b: Box?, s: System.Text.StringBuilder?) {{\nlet n: Int\n{statement}\nPrint(n) }}\nfunc Main() {{ }}",
            [.. errors, "SILK2030 5:7: Variable 'n' must be assigned before it is used"]);

    // The right operand of '??' runs only for null (rule 7.7), also in rejected code.
    [Theory]
    [InlineData("let x = s ?? (if true { n = 1; \"a\" } else { n = 2; \"b\" })")]
    [InlineData("F(s ?? (if true { n = 1; \"a\" } else { n = 2; \"b\" }), 1)", "SILK2006 2:54: Too many arguments for 'F': it takes 1")]
    [InlineData("let x = 5 + (s ?? (if true { n = 1; \"a\" } else { n = 2; \"b\" }))", "SILK2020 2:11: Operator '+' cannot be applied to operands of type 'Int' and 'String'")]
    public void ValueForNull_MayNotBeEvaluated(string statement, params string[] errors)
        => AssertErrors(
            $"func F(s: String?) {{ let n: Int\n{statement}\nPrint(n) }}\nfunc Main() {{ }}",
            [.. errors, "SILK2030 3:7: Variable 'n' must be assigned before it is used"]);

    // A jump on the right leaves only for null, so the code after it runs with what is assigned before it.
    [Theory]
    [InlineData("func F(s: String?): Int {\nlet x = s ?? return 1\nreturn x.Length }")]
    [InlineData("func F(s: String?) {\nlet x: String\nx = s ?? return\nPrint(x) }")]
    [InlineData("func F(s: String?): Int {\nwhile true { let x = s ?? break; Print(x) }\nreturn 1 }")]
    [InlineData("func F(s: String?): Int {\nouter@ while true { while true { Print(s ?? break@outer) } }\nreturn 1 }")]
    [InlineData("func F(s: String?) {\nlet n: Int\ndo { n = 1; Print(s ?? continue) } while false\nPrint(n) }")]
    [InlineData("func F(s: String?) {\nlet n: Int\nlet x = (if true { n = 1; s } else { n = 2; s })!!\nPrint(x.Length + n) }")]
    [InlineData("func F(s: String?) {\nlet n: Int\ns ?? (if true { n = 1; return } else { return })\nPrint(n) }", "SILK2030 4:7: Variable 'n' must be assigned before it is used")]
    [InlineData("func F(s: String?): Int {\ns ?? return 1 }", "SILK2010 1:6: Function 'F' must return a value of type 'Int'")]
    public void JumpForNull_LeavesTheCodeAfterItReachable(string function, params string[] errors)
        => AssertErrors($"{function}\nfunc Main() {{ }}", errors);

    [Theory]
    [InlineData("let x: Int = s ?? break", "SILK2009 2:27: Cannot convert type 'String?' to 'Int?'")]
    [InlineData("let x: Bool = s ?? (break)", "SILK2009 2:28: Cannot convert type 'String?' to 'Bool?'")]
    [InlineData("Print(1 - (s ?? break))", "SILK2020 2:22: Operator '-' cannot be applied to operands of type 'Int' and 'String'")]
    public void JumpForNullInRejectedCode_MayLeaveTheLoop(string statement, string error)
        => AssertErrors($"func F(s: String?): Int {{\nwhile true {{ {statement} }}\nreturn 1 }}\nfunc Main() {{ }}", error);

    [Fact]
    public void ValueBeforeACoalesce_IsAlwaysEvaluated()
    {
        AssertNoDiagnostics("func F(s: String?) { let n: Int\nlet x = (if true { n = 1; s } else { n = 2; s }) ?? \"a\"\nPrint(n) }\nfunc Main() { }");
        AssertErrors(
            "func F(i: Int?) { let n: Int\nlet x = (if true { n = 1; i } else { n = 2; i }) ?? true\nPrint(n) }\nfunc Main() { }",
            "SILK2034 2:50: The branches of '??' have incompatible types 'Int' and 'Bool'");
    }

    [Theory]
    [InlineData("func F(c: Bool, s: String?) { let n: Int\nlet x = (if c { n = 1; s } else { n = 2; s })?.PadLeft(true)\nPrint(n) }", 56)]
    [InlineData("func F(c: Bool, s: String?): Int {\nlet x = G(if c { return 1 } else { return 2 })?.PadLeft(true) }", 57)]
    public void ReceiverOfARejectedSafeCall_IsFollowed(string function, int column)
        => AssertErrors(
            $"{function}\nfunc G(s: String?): String? = s\nfunc Main() {{ }}",
            $"SILK2007 2:{column}: Argument for parameter 'totalWidth' of 'String.PadLeft': cannot convert type 'Bool' to 'Int'");

    // The arguments always run after a '.', which is right after a type.
    [Fact]
    public void ArgumentAfterATypeAndAQuestionDot_CountsAsEvaluated()
        => AssertErrors(
            "func Main() { let n: Int\nlet x = Int?.TryParse(\"1\", &n)\nPrint(n) }",
            "SILK2357 2:12: '?.' needs a value on its left, but 'Int' is a type");

    [Theory]
    [InlineData("s?.PadLeft(if true { n = 1; 1 } else { n = 2; 2 })")]
    [InlineData("s?.Trim()?.PadLeft(if true { n = 1; 1 } else { n = 2; 2 })")]
    [InlineData("s?[if true { n = 1; 1 } else { n = 2; 2 }]")]
    public void AssignmentInAnArgumentOfASafeCall_MayNotHappen(string call)
        => AssertErrors(
            $"func F(s: String?) {{\nlet n: Int\nlet x = {call}\nPrint(n) }}\nfunc Main() {{ }}",
            "SILK2030 4:7: Variable 'n' must be assigned before it is used");

    // ---- Missing return ----

    [Fact]
    public void BothBranchesReturn_SatisfiesTheReturnType()
    {
        AssertNoDiagnostics("""
            func F(c: Bool): Int {
                if c { return 1 } else { return 2 }
            }
            func Main() { }
            """);
    }

    [Fact]
    public void ElseIfChainWhereEveryBranchReturns_SatisfiesTheReturnType()
    {
        AssertNoDiagnostics("""
            func F(x: Int): Int {
                if x < 0 { return -1 } else if x == 0 { return 0 } else { return 1 }
            }
            func Main() { }
            """);
    }

    [Fact]
    public void OnlyOneBranchReturns_ReportsMissingReturn()
    {
        var d = AssertSingleError("""
            func F(c: Bool): Int {
                if c { return 1 }
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.MissingReturnValue, 1, 6);
        Assert.Equal("Function 'F' must return a value of type 'Int'", d.Message);
    }

    [Fact]
    public void OnlyElseBranchReturns_ReportsMissingReturn()
    {
        AssertSingleError("""
            func F(c: Bool): Int {
                if c { Print(1) } else { return 2 }
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.MissingReturnValue, 1, 6);
    }

    [Fact]
    public void WhileTrueWithoutTrailingReturn_IsValid()
    {
        AssertNoDiagnostics("""
            func F(): Int {
                var i = 0
                while true {
                    if i > 3 { return i }
                    i++
                }
            }
            func Main() { }
            """);
    }

    [Fact]
    public void DoWhileTrueWithoutTrailingReturn_IsValid()
    {
        AssertNoDiagnostics("""
            func F(): Int {
                var i = 0
                do {
                    i++
                    if i > 3 { return i }
                } while true
            }
            func Main() { }
            """);
    }

    [Fact]
    public void WhileWithConditionWithoutTrailingReturn_ReportsMissingReturn()
    {
        AssertSingleError("""
            func F(c: Bool): Int {
                while c {
                    return 1
                }
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.MissingReturnValue, 1, 6);
    }

    [Fact]
    public void ParenthesizedTrue_StillCountsAsAnInfiniteLoop()
    {
        AssertNoDiagnostics("""
            func F(): Int {
                while (true) { }
            }
            func Main() { }
            """);
    }

    // ---- Unreachable code ----

    [Fact]
    public void StatementAfterReturn_IsAnError()
    {
        var (_, diagnostics, text) = Analyze("""
            func Main() {
                return
                Print(1)
                Print(2)
            }
            """);
        var d = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.UnreachableCode, d.Descriptor);
        Assert.Equal(DiagnosticSeverity.Error, d.Severity);
        Assert.Equal("Unreachable code", d.Message);
        Assert.Equal((3, 5), text.GetLineAndColumn(d.Span.Start));
    }

    [Fact]
    public void StatementAfterIfWhereBothBranchesReturn_IsUnreachable()
    {
        var (_, diagnostics, text) = Analyze("""
            func F(c: Bool): Int {
                if c { return 1 } else { return 2 }
                return 3
            }
            func Main() { }
            """);
        var d = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.UnreachableCode, d.Descriptor);
        Assert.Equal((3, 5), text.GetLineAndColumn(d.Span.Start));
    }

    [Fact]
    public void StatementAfterWhileTrue_IsUnreachable()
    {
        var (_, diagnostics, text) = Analyze("""
            func Main() {
                while true { }
                Print(1)
            }
            """);
        var d = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.UnreachableCode, d.Descriptor);
        Assert.Equal((3, 5), text.GetLineAndColumn(d.Span.Start));
    }

    /// <summary>
    /// A body that only runs after a condition that never ends can't be reached, and is reported at its first statement, which <c>^</c> marks.
    /// The code after the conditional or loop is not reported again (rule 6.28).
    /// </summary>
    [Theory]
    [InlineData("""
        if Fail() {
            ^Print(1)
            Print(2)
        }
        """)]
    [InlineData("""
        if (return) {
            ^Print(1)
        }
        Print(2)
        """)]
    [InlineData("""
        if throw Exception("x") {
            ^let x = 1
        }
        """)]
    [InlineData("""
        if Fail() {
        } else {
            ^Print(1)
        }
        Print(2)
        """)]
    [InlineData("""
        if Fail() {
            ^Print(1)
        } else {
            Print(2)
        }
        Print(3)
        """)]
    [InlineData("""
        if Fail() {
        } else ^if c {
            Print(1)
        }
        """)]
    [InlineData("""
        if Fail() {
            ^if c {
                Print(1)
            }
            Print(2)
        }
        """)]
    [InlineData("""
        while Fail() {
            ^Print(1)
        }
        Print(2)
        """)]
    [InlineData("""
        while (return) {
            ^break
        }
        Print(1)
        """)]
    [InlineData("""
        while true {
            while (break) {
                ^Print(1)
            }
            Print(2)
        }
        """)]
    [InlineData("""
        for i in Sum(1, Fail())...3 {
            ^Print(i)
        }
        Print(1)
        """)]
    [InlineData("""
        for i in 1..<Sum(return, 1) {
            ^Print(i)
        }
        """)]
    [InlineData("""
        let x = if Fail() {
            ^1
        } else {
            2
        }
        Print(x)
        """)]
    [InlineData("""
        Print("" + if Fail() {
            ^Print(1)
            "a"
        } else {
            "b"
        })
        Print(2)
        """)]
    [InlineData("""
        do {
            Print(1)
        } while Fail()
        ^Print(2)
        """)]
    [InlineData("""
        if c {
            Print(1)
        } else if Fail() {
            ^Print(2)
        } else {
            Print(3)
        }
        Print(4)
        """)]
    public void BodyBehindAConditionThatNeverEnds_IsUnreachable(string statements) => AssertMarkedUnreachable(statements);

    /// <summary>
    /// The body of an entry is reported, not its conditions, also where the subject never ends (rule 6.28).
    /// </summary>
    [Theory]
    [InlineData("""
        when {
            Fail() -> ^Print(1)
            c -> Print(2)
        }
        Print(3)
        """)]
    [InlineData("""
        when {
            (return) -> {
                ^Print(1)
            }
            else -> Print(2)
        }
        """)]
    [InlineData("""
        when {
            Fail() -> {
            }
            c -> ^n = 1
        }
        """)]
    [InlineData("""
        when {
            Fail() -> {
            }
            else -> ^Print(1)
        }
        Print(2)
        """)]
    [InlineData("""
        when {
            c -> Print(1)
            Fail() -> ^Print(2)
            else -> Print(3)
        }
        Print(4)
        """)]
    [InlineData("""
        when Sum(1, Fail()) {
            1 -> ^Print(1)
            2 -> Print(2)
        }
        Print(3)
        """)]
    [InlineData("""
        when Sum(1, Fail()) {
            1 -> {
            }
            else -> {
                ^Print(1)
            }
        }
        Print(2)
        """)]
    [InlineData("""
        when Sum(1, Fail()) {
            else -> ^Print(1)
        }
        Print(2)
        """)]
    [InlineData("""
        when n {
            Sum(1, Fail()) -> ^Print(1)
            2 -> Print(2)
        }
        """)]
    [InlineData("""
        when c {
            false -> Print(1)
            Same(Fail()), true -> ^Print(2)
        }
        Print(3)
        """)]
    [InlineData("""
        let x = when {
            Fail() -> ^1
            else -> 2
        }
        Print(x)
        """)]
    [InlineData("""
        Print("" + when {
            Fail() -> ^c
            else -> !c
        })
        """)]
    [InlineData("""
        Print("" + when {
            Fail() -> ^there
            else -> there
        })
        """)]
    public void BodyOfAnEntryBehindAConditionThatNeverEnds_IsUnreachable(string statements) => AssertMarkedUnreachable(statements);

    /// <summary>
    /// An empty body and the branch of a ternary have no statement to report, so that is the next one.
    /// </summary>
    [Theory]
    [InlineData("""
        if Fail() {
        }
        ^Print(1)
        Print(2)
        """)]
    [InlineData("""
        if Fail() {
        } else {
        }
        ^Print(1)
        """)]
    [InlineData("""
        while Fail() {
        }
        ^Print(1)
        """)]
    [InlineData("""
        for i in 1...Sum(1, Fail()) {
        }
        ^Print(1)
        """)]
    [InlineData("""
        when {
            Fail() -> {
            }
        }
        ^Print(1)
        """)]
    [InlineData("""
        when Sum(return, 1) {
            1 -> {
            }
        }
        ^Print(1)
        """)]
    [InlineData("""
        let x = Fail() ? 1 : 2
        ^Print(x)
        """)]
    [InlineData("""
        let x = Same(Fail()) && c
        ^Print(x)
        """)]
    public void StatementAfterAConditionThatNeverEnds_IsUnreachable_IfNoBodyHasOne(string statements) => AssertMarkedUnreachable(statements);

    /// <summary>
    /// Each expression that never ends makes the first statement that only runs after it unreachable, and a block that can be entered has
    /// a first one of its own.
    /// </summary>
    [Theory]
    [InlineData("""
        if c && Same(Fail()) {
            ^Print(1)
        }
        Print(2)
        """)]
    [InlineData("""
        if c && Same(Fail()) {
            ^Print(1)
        }
        return
        ^Print(2)
        """)]
    [InlineData("""
        if c || Same(Fail()) {
            Print(1)
        } else {
            ^Print(2)
        }
        """)]
    [InlineData("""
        if c && Same(Fail()) {
            ^Print(1)
        } else {
            return
        }
        Print(2)
        """)]
    [InlineData("""
        if c && Same(Fail()) {
            ^Print(1)
        } else {
            return
            ^Print(2)
        }
        Print(3)
        """)]
    [InlineData("""
        if c {
            return
            ^Print(1)
        } else {
            return
        }
        ^Print(2)
        """)]
    [InlineData("""
        if c {
            return
            ^Print(1)
        } else {
            return
            ^Print(2)
        }
        ^Print(3)
        """)]
    [InlineData("""
        when {
            c && Same(Fail()) -> ^Print(1)
            n == 1 && Same(Fail()) -> ^Print(2)
            else -> Print(3)
        }
        Print(4)
        """)]
    [InlineData("""
        Sum(if c && Same(Fail()) {
            ^1
        } else {
            2
        }, return)
        ^Print(3)
        """)]
    [InlineData("""
        while true {
            if Fail() {
                ^Print(1)
            }
            Print(2)
        }
        ^Print(3)
        """)]
    [InlineData("""
        while c {
            if n == 1 && Same(Fail()) {
                ^Print(1)
            }
        }
        Print(2)
        """)]
    [InlineData("""
        return
        ^if Fail() {
            Print(1)
        }
        Print(2)
        """)]
    [InlineData("""
        return
        ^while c {
            if c {
                Print(1)
            }
        }
        """)]
    [InlineData("""
        let x = Same(Fail()) && (if c {
            ^Print(1)
            true
        } else {
            false
        })
        Print(2)
        """)]
    [InlineData("""
        Sum(return, if c {
            ^Print(1)
            1
        } else {
            2
        })
        Print(2)
        """)]
    [InlineData("""
        try {
            if Fail() {
                ^Print(1)
            }
        } catch {
            while Fail() {
                ^Print(2)
            }
        } finally {
            if (throw Exception("x")) {
                ^Print(3)
            }
        }
        ^Print(4)
        """)]
    public void UnreachableBodies_AreReportedOncePerMistake(string statements) => AssertMarkedUnreachable(statements);

    /// <summary>
    /// Only what no path reaches is reported, and a constant condition does not count as one that ends the path.
    /// </summary>
    [Theory]
    [InlineData("""
        if false {
            Print(1)
        }
        """)]
    [InlineData("""
        while c || true {
        }
        Print(1)
        """)]
    [InlineData("""
        if true {
            return
        } else {
            Print(1)
        }
        Print(2)
        """)]
    [InlineData("""
        while false {
            Print(1)
        }
        """)]
    [InlineData("""
        if c || Same(Fail()) {
            Print(1)
        }
        Print(2)
        """)]
    [InlineData("""
        while s == null || Same(return) {
            Print(1)
        }
        """)]
    [InlineData("""
        if Fail() {
        }
        """)]
    [InlineData("""
        when Sum(return, 1) {
            1 -> {
            }
            else -> {
            }
        }
        """)]
    [InlineData("""
        Print("" + when {
            c -> true
            else -> false
        })
        """)]
    [InlineData("""
        Print("" + when {
            c -> Same(return)
            else -> Same(return)
        })
        """)]
    public void BodyThatMayRunOrHasNoStatement_IsNotReportedUnreachable(string statements) => AssertMarkedUnreachable(statements);

    /// <summary>
    /// Checks that exactly the statements marked with <c>^</c> are reported as unreachable.
    /// </summary>
    private static void AssertMarkedUnreachable(string statements, string declarations = "")
    {
        const string Start = """
            class Box(let X: Int) {
            }
            func Fail(): Nothing {
                throw Exception("x")
            }
            func Same(b: Bool): Bool = b
            func Sum(a: Int, b: Int): Int = a + b
            func F(c: Bool, s: String?, there: Box) {
            var n = 1

            """;
        List<string> expected = [];
        var source = $"{Start}{statements}\n}}\n{declarations}\nfunc Main() {{\n}}";
        while (source.IndexOf('^') is var mark and >= 0)
        {
            source = source.Remove(mark, 1);
            var (line, column) = SourceText.From(source).GetLineAndColumn(mark);
            expected.Add($"SILK2032 {line}:{column}: Unreachable code");
        }

        var (_, diagnostics, text) = Analyze(source);
        Assert.Equal(expected, diagnostics.Select(diagnostic =>
        {
            var (line, column) = text.GetLineAndColumn(diagnostic.Span.Start);
            return $"{diagnostic.Descriptor.Id} {line}:{column}: {diagnostic.Message}";
        }));
    }

    // ---- Definite assignment ----

    [Fact]
    public void UseBeforeAssignment_IsAnError()
    {
        var d = AssertSingleError("""
            func Main() {
                var x: Int
                Print(x)
            }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 3, 11);
        Assert.Equal("Variable 'x' must be assigned before it is used", d.Message);
    }

    [Fact]
    public void UseOfUnassignedLet_IsAnError()
    {
        AssertSingleError("""
            func Main() {
                let x: Int
                Print(x + 1)
            }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 3, 11);
    }

    [Fact]
    public void AssignmentOnOnlyOneBranch_IsNotDefinite()
    {
        AssertSingleError("""
            func F(c: Bool) {
                var x: Int
                if c { x = 1 }
                Print(x)
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 4, 11);
    }

    [Fact]
    public void AssignmentInThenBranchOnly_IsNotDefinite()
    {
        AssertSingleError("""
            func F(c: Bool) {
                var x: Int
                if c { x = 1 } else { Print("no") }
                Print(x)
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 4, 11);
    }

    [Fact]
    public void AssignmentOnlyInsideWhileBody_IsNotDefinite()
    {
        AssertSingleError("""
            func F(c: Bool) {
                var x: Int
                while c { x = 1 }
                Print(x)
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 4, 11);
    }

    [Fact]
    public void AssignmentInsideDoWhileBody_IsDefinite()
    {
        AssertNoDiagnostics("""
            func F(c: Bool) {
                var x: Int
                do { x = 1 } while c
                Print(x)
            }
            func Main() { }
            """);
    }

    [Fact]
    public void AssignmentOnBothBranches_IsDefinite()
    {
        AssertNoDiagnostics("""
            func F(c: Bool) {
                var x: Int
                if c { x = 1 } else { x = 2 }
                Print(x)
            }
            func Main() { }
            """);
    }

    [Fact]
    public void BranchThatReturns_DoesNotNeedToAssign()
    {
        AssertNoDiagnostics("""
            func F(c: Bool) {
                var x: Int
                if c { x = 1 } else { return }
                Print(x)
            }
            func Main() { }
            """);
    }

    [Fact]
    public void ReadInsideLoopBeforeAssignmentInIt_IsAnError()
    {
        AssertSingleError("""
            func F(c: Bool) {
                var x: Int
                while c {
                    Print(x)
                    x = 1
                }
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 4, 15);
    }

    [Fact]
    public void IncrementOfUnassignedVar_IsAnError()
    {
        AssertSingleError("""
            func Main() {
                var x: Int
                x++
            }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 3, 5);
    }

    [Fact]
    public void CompoundAssignmentOfUnassignedVar_IsAnError()
    {
        AssertSingleError("""
            func Main() {
                var x: Int
                x += 1
            }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 3, 5);
    }

    [Fact]
    public void UnassignedVariable_IsReportedOncePerPath()
    {
        var (_, diagnostics, _) = Analyze("""
            func Main() {
                var x: Int
                Print(x)
                Print(x)
            }
            """);
        Assert.Single(diagnostics);
    }

    [Fact]
    public void ShortCircuitRightOperand_DoesNotMakeAssignmentsDefinite()
    {
        // The right operand of && only runs sometimes.
        AssertSingleError("""
            func F(c: Bool, d: Bool) {
                var x: Int
                if c && d { x = 1 }
                Print(x)
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 4, 11);
    }

    // ---- Conditions ----

    /// <summary>
    /// A branch runs with what is assigned on the paths where the condition has the value that leads to it (rule 6.7.1).
    /// </summary>
    [Theory]
    [InlineData("if c && Try(&n) { return n }")]
    [InlineData("if c && (Try(&n)) { return n }")]
    [InlineData("if c || !Try(&n) { return 0 }; Print(n)")]
    [InlineData("if !(c && Try(&n)) { return 0 }; Print(n)")]
    [InlineData("if d && c && Try(&n) && n > 0 { return n }")]
    [InlineData("if c || !Try(&n) || n > 0 { return 0 }; Print(n)")]
    [InlineData("if c { } else if d || !Try(&n) { } else { return n }")]
    [InlineData("Print(c && Try(&n) ? n : 0)")]
    [InlineData("let sure = c && Try(&n) && n > 0")]
    [InlineData("if c ? Try(&n) : false { return n }")]
    [InlineData("if c ? !Try(&n) : true { return 0 }; Print(n)")]
    [InlineData("if (if c { n = 1; d } else { false }) { return n }")]
    [InlineData("if (when { c -> Try(&n); d -> { n = 2; true }; else -> false }) { return n }")]
    [InlineData("while c && Try(&n) { return n }")]
    [InlineData("while c || !Try(&v) { }; Print(v)")]
    [InlineData("do { } while d || !Try(&v); Print(v)")]
    [InlineData("when { c && Try(&n) -> return n; else -> { } }")]
    [InlineData("when { c, !Try(&n) -> { }; n > 0 -> return n; else -> return n }")]
    [InlineData("if (c && Try(&n)) == true { return n }")]
    [InlineData("if false != (c && Try(&n)) { return n }")]
    [InlineData("if (c && Try(&n)) != true { return 0 }; Print(n)")]
    // What is assigned only where the condition has the other value, or only on some of the paths, is not.
    [InlineData("if c || Try(&n) { return ^n }")]
    [InlineData("if c && Try(&n) { return 0 }; Print(^n)")]
    [InlineData("if c && Try(&n) { } else { return ^n }")]
    [InlineData("if !(c && Try(&n)) { return ^n }")]
    [InlineData("if c && Try(&n) || d { return ^n }")]
    [InlineData("if (c && Try(&n)) == d { return ^n }")]
    [InlineData("if (c && Try(&n)) == false { return ^n }")]
    [InlineData("if c ? Try(&n) : d { return ^n }")]
    [InlineData("while c && Try(&v) { }; Print(^v)")]
    [InlineData("while c || Try(&v) { return ^v }")]
    [InlineData("do { } while c && !Try(&v); Print(^v)")]
    [InlineData("when { c, Try(&n) -> return ^n; else -> { } }")]
    [InlineData("Print(c || Try(&n) ? ^n : 0)")]
    [InlineData("let sure = c && Try(&n) || ^n > 0")]
    [InlineData("let sure = c && Try(&n); if sure { return ^n }")]
    public void Branch_RunsWithWhatItsConditionAssigns(string statement) => AssertMarkedErrors(statement);

    /// <summary>
    /// A literal condition never has the other value, so there every local declared before counts as assigned, as in C#, and no
    /// <c>let</c> has been. An assignment there still counts for the code after it.
    /// </summary>
    [Theory]
    [InlineData("if true { n = 1 }; Print(n)")]
    [InlineData("if false { return n }")]
    [InlineData("if (c && Try(&n)) || false { return n }")]
    [InlineData("if true && Try(&n) { }; Print(n)")]
    [InlineData("if false || !Try(&n) { }; Print(n)")]
    [InlineData("while c || true { v = 1; break }; Print(v)")]
    [InlineData("while true { if c && Try(&v) { break } }; Print(v)")]
    [InlineData("if true || Try(&n) { return ^n }")]
    [InlineData("if false { n = 1 }; Print(^n)")]
    [InlineData("if false { let m: Int; return ^m }")]
    [InlineData("if false { n = 1 }; ~n = 2")]
    [InlineData("n = 1; if false { n = 2 }; Print(n)")]
    [InlineData("n = 1; if false { n = 2 }; ~n = 3")]
    [InlineData("while c && false { n = 2 }")]
    [InlineData("if 1 > 0 { n = 1 }; Print(^n)")]
    public void LiteralCondition_NeverHasTheOtherValue(string statement) => AssertMarkedErrors(statement);

    /// <summary>
    /// Only a loop that repeats on a literal makes the code after it unreachable.
    /// </summary>
    [Theory]
    [InlineData("if true { return 1 }")]
    [InlineData("if false { } else { return 1 }")]
    [InlineData("while c || true { }")]
    public void EndAfterALiteralCondition_CanBeReached(string body)
        => AssertErrors($"func F(c: Bool): Int {{ {body} }}\nfunc Main() {{ }}", "SILK2010 1:6: Function 'F' must return a value of type 'Int'");

    /// <summary>
    /// The last statement has no value of the type on every path, or is not written for it.
    /// </summary>
    [Theory]
    [InlineData("if c { 1 }")]
    [InlineData("if c { 1 } else { \"\" }")]
    [InlineData("if c { 1 } else { }")]
    [InlineData("\"\"")]
    [InlineData("var n = 1; n++")]
    [InlineData("while c { 1 }")]
    public void ValueAtTheEnd_IsNotSaidToMissAReturn_IfThatWouldNotDo(string body)
        => AssertErrors($"func F(c: Bool): Int {{ {body} }}\nfunc Main() {{ }}", "SILK2010 1:6: Function 'F' must return a value of type 'Int'");

    /// <summary>
    /// What a subject assigns where it is not null can be read in the entries for that, also where the <c>when</c> is converted to text.
    /// </summary>
    [Fact]
    public void SubjectOfAWhenInAString_AssignsInItsEntries()
        => AssertNoDiagnostics("""
            func F(s: String?, a: Any) {
                let x: Int
                Print("" + when s?.Substring(Int.TryParse("1", &x) ? 1 : 0) {
                    null -> a
                    else -> x
                })
            }
            func Main() {
            }
            """);

    /// <summary>
    /// A jump in a condition ends only the paths that take it.
    /// </summary>
    [Theory]
    [InlineData("if c && (s ?? return 0) == \"\" && Try(&n) { return n }")]
    [InlineData("if c && Same(return 0) { }; n = 1; Print(n)")]
    [InlineData("if c || (if d { n = 1; true } else { return 0 }) { }; Print(^n)")]
    [InlineData("if !c && (if d { n = 1; true } else { return 0 }) { return n }")]
    [InlineData("outer@ while true { while c || !Int.TryParse(s ?? break@outer, &v) { return 0 }; return v }; Print(^v)")]
    [InlineData("while true { if c && Int.TryParse(s ?? break, &v) { return v } }; Print(^v)")]
    [InlineData("do { if c { continue }; v = 1 } while !Try(&v) || d; Print(v)")]
    public void JumpInACondition_EndsOnlyItsPaths(string statement) => AssertMarkedErrors(statement);

    /// <summary>
    /// A jump in a condition also decides which code can be reached.
    /// </summary>
    [Theory]
    [InlineData("if c || Same(return 5) { return 1 }")]
    [InlineData("if c && Same(return 5) { } else { return 1 }")]
    [InlineData("if !c && Same(return 5) { } ", "SILK2010 2:6: Function 'F' must return a value of type 'Int'")]
    [InlineData("if c || Same(return 5) { return 1 }\nPrint(4)", "SILK2032 3:1: Unreachable code")]
    [InlineData("while c || Same(return 5) { return 1 }\nPrint(4)", "SILK2032 3:1: Unreachable code")]
    [InlineData("while true { if c || Same(break) { return 1 } }\nPrint(4); return 2")]
    public void JumpInACondition_DecidesWhatIsReachable(string body, params string[] diagnostics)
    {
        var (_, found, text) = Analyze($"func Same(b: Bool): Bool = b\nfunc F(c: Bool): Int {{ {body} }}\nfunc Main() {{ }}");

        Assert.Equal(diagnostics, found.Select(diagnostic =>
        {
            var (line, column) = text.GetLineAndColumn(diagnostic.Span.Start);
            return $"{diagnostic.Descriptor.Id} {line}:{column}: {diagnostic.Message}";
        }));
    }

    /// <summary>
    /// What the arguments of a safe call assign is assigned where the value of the call is not null, as in C#.
    /// </summary>
    [Theory]
    [InlineData("b?.F(Try(&n) ? 1 : 2)?.F(n)?.F(n)")]
    [InlineData("b?.F(Try(&n) ? 1 : 2)?.X = n")]
    [InlineData("if b?.F(Try(&n) ? 1 : 2) != null { return n }")]
    [InlineData("if null == b?.F(Try(&n) ? 1 : 2) { return 0 }; Print(n)")]
    [InlineData("if b?.I(Try(&n) ? 1 : 2) != null { return n }")]
    [InlineData("if b?.I(Try(&n) ? 1 : 2) == null { n = 0 }; Print(n)")]
    [InlineData("if b?.F(Try(&n) ? 1 : 2) is Box { return n }")]
    [InlineData("if b?.I(Try(&n) ? 1 : 2) is Int { return n }")]
    [InlineData("if b?.Q(Try(&n) ? 1 : 2) ?? false { return n }")]
    [InlineData("if b?.Q(Try(&n) ? 1 : 2) == true { return n }")]
    [InlineData("if b?.I(Try(&n) ? 1 : 2) == 1 { return n }")]
    [InlineData("if b?.W(Try(&n) ? 1 : 2) == \"a\" { return n }")]
    [InlineData("if \"a\" != b?.W(Try(&n) ? 1 : 2) { return 0 }; Print(n)")]
    [InlineData("let j = b?.I(Try(&n) ? 1 : 2) ?? return 0; Print(n)")]
    [InlineData("let j = b?.I(Try(&n) ? 1 : 2)!!; Print(n)")]
    [InlineData("let j = b?.F(Try(&n) ? 1 : 2)!!; Print(n)")]
    [InlineData("let j = b?.F(Try(&n) ? 1 : 2) as Box; Print(n)")]
    [InlineData("let j = (b?.F(Try(&n) ? 1 : 2) as? Box) ?? return 0; Print(n)")]
    [InlineData("let j = (b?.F(1) ?? there.F(Try(&n) ? 1 : 2))?.F(1); if j == null { Print(^n) }")]
    [InlineData("let j = b?.F(Try(&n) ? 1 : 2) as Box?; Print(^n)")]
    [InlineData("if b?.F(Try(&n) ? 1 : 2) == null { return ^n }")]
    [InlineData("if b?.F(Try(&n) ? 1 : 2) == null { ~n = 1 }")]
    [InlineData("if b?.Q(Try(&n) ? 1 : 2) ?? true { return ^n }")]
    [InlineData("if b?.Q(Try(&n) ? 1 : 2) != true { return ^n }")]
    [InlineData("if b?.I(Try(&n) ? 1 : 2) == i { return ^n }")]
    [InlineData("if b?.W(Try(&n) ? 1 : 2) != \"a\" { return ^n }")]
    [InlineData("if b?.O(Try(&n) ? 1 : 2) == 5 { return n }")]
    [InlineData("if \"a\" != b?.O(Try(&n) ? 1 : 2) { return ^n }")]
    [InlineData("if b?.O(Try(&n) ? 1 : 2) == (5 as Int) { return n }")]
    [InlineData("if b?.O(Try(&n) ? 1 : 2) == ((c as Any) as Bool) { return n }")]
    [InlineData("if b?.O(Try(&n) ? 1 : 2) == (c as Any) { return ^n }")]
    [InlineData("if (5 as Int?) == b?.O(Try(&n) ? 1 : 2) { return ^n }")]
    [InlineData("while b?.O(Try(&n) ? 1 : 2) != (Try(&v) ? 1 : 2) { Print(v); return ^n }; Print(n + v)")]
    [InlineData("when b?.O(Try(&n) ? 1 : 2) { 5, \"a\" -> { return n }; else -> { Print(^n) } }")]
    [InlineData("when 1 { b?.I(Try(&n) ? 1 : 2) -> { return n }; else -> { Print(^n) } }")]
    [InlineData("when i { b?.I(Try(&n) ? 1 : 2) -> { return ^n }; else -> { } }")]
    [InlineData("let r = b?.F(Try(&n) ? 1 : 2); if r != null { return ^n }")]
    public void SafeCall_AssignsWhereItsValueIsNotNull(string statement) => AssertMarkedErrors(statement);

    /// <summary>
    /// A .NET method can say that its argument is not null, and so that the arguments of a safe call in it have run (rule 10.1.1).
    /// </summary>
    [Theory]
    [InlineData("if !String.IsNullOrEmpty(b?.W(Try(&n) ? 1 : 2)) { return n }")]
    [InlineData("if String.IsNullOrEmpty(b?.W(Try(&n) ? 1 : 2)) { return ^n }")]
    [InlineData("if String.IsNullOrEmpty(b?.W(Try(&n) ? 1 : 2)) { ~n = 1 }; Print(n)")]
    [InlineData("if c || String.IsNullOrEmpty(b?.W(Try(&n) ? 1 : 2)) { return 0 }; Print(n)")]
    [InlineData("if !String.IsNullOrEmpty(b?.W(Try(&n) ? 1 : 2)) && n > 1 { Print(n) }")]
    [InlineData("if String.IsNullOrEmpty(b?.W(Try(&n) ? 1 : 2)) == false { return n }")]
    [InlineData("if c ? !String.IsNullOrEmpty(b?.W(Try(&n) ? 1 : 2)) : false { return n }")]
    [InlineData("while String.IsNullOrEmpty(b?.W(Try(&v) ? 1 : 2)) { Print(^v) }; Print(v)")]
    [InlineData("while true { if !String.IsNullOrEmpty(b?.W(Try(&v) ? 1 : 2)) { break } }; Print(v)")]
    [InlineData("when { String.IsNullOrEmpty(b?.W(Try(&n) ? 1 : 2)) -> { return 0 }; else -> { Print(n) } }; Print(n)")]
    [InlineData("if !String.IsNullOrEmpty(b?.F(1)?.W(Try(&n) ? 1 : 2)) { return n }")]
    [InlineData("if !String.IsNullOrEmpty(b?.W(String.IsNullOrEmpty(b?.W(Try(&n) ? 1 : 2)) ? 1 : 2)) { return ^n }")]
    [InlineData("if String.IsNullOrEmpty(b?.W(return 1)) { Print(^n) }")]
    [InlineData("System.ArgumentNullException.ThrowIfNull(b?.F(Try(&n) ? 1 : 2)); Print(n)")]
    [InlineData("System.ArgumentNullException.ThrowIfNull(b?.F(Try(&n) ? 1 : 2) as Any?); Print(n)")]
    [InlineData("System.ArgumentNullException.ThrowIfNull(s?[Try(&n) ? 1 : 2]); Print(n)")]
    [InlineData("System.ArgumentNullException.ThrowIfNull(b?.F(Try(&v) ? 1 : 2) ?? there.F(Try(&v) ? 1 : 2)); Print(v)")]
    [InlineData("System.ArgumentNullException.ThrowIfNull(b?.F(Try(&n) ? 1 : 2) ?? b); Print(^n)")]
    [InlineData("System.ArgumentNullException.ThrowIfNull(c ? b?.F(Try(&n) ? 1 : 2) : null); Print(n)")]
    [InlineData("System.ArgumentNullException.ThrowIfNull(null); Print(^n)")]
    [InlineData("System.ArgumentNullException.ThrowIfNull(null as String? as Any?); Print(^n)")]
    [InlineData("let r = String.IsNullOrEmpty(b?.W(Try(&n) ? 1 : 2)); if !r { return ^n }")]
    [InlineData("if Same(!String.IsNullOrEmpty(b?.W(Try(&n) ? 1 : 2))) { return ^n }")]
    [InlineData("if (b?.I(Try(&n) ? 1 : 2) ?? 0) == 1 { return ^n }")]
    public void SafeCall_AssignsWhereATestMethodSaysThatItIsNotNull(string statement) => AssertMarkedErrors(statement);

    /// <summary>
    /// A safe call on a receiver that is never null always runs, whether by its type or by a smart cast.
    /// </summary>
    [Theory]
    [InlineData("there?.F(Try(&n) ? 1 : 2); Print(n)")]
    [InlineData("there?.X = Try(&n) ? 1 : 2; Print(n)")]
    [InlineData("there?.F(Try(&n) ? 1 : 2)?.F(n); ~n = 1")]
    [InlineData("\"abc\"?[Try(&n) ? 1 : 2]; Print(n)")]
    [InlineData("if b == null { return 0 }; b?.F(Try(&n) ? 1 : 2); Print(n)")]
    [InlineData("while c { there?.F(Try(&v) ? 1 : 2); Print(v) }; Print(^v)")]
    [InlineData("there?.F(1)?.F(Try(&n) ? 1 : 2); Print(^n)")]
    [InlineData("there?.F(^missing + (Try(&n) ? 1 : 2)); Print(n)")]
    [InlineData("there?.X = ^missing + (Try(&n) ? 1 : 2); Print(n)")]
    [InlineData("if b == null { return 0 }; b?.F(^missing + (Try(&n) ? 1 : 2)); Print(n)")]
    [InlineData("if c { n = 1 } else { there?.F(return 2) }; Print(n)")]
    public void SafeCallOnAReceiverThatIsNeverNull_Assigns(string statement) => AssertMarkedErrors(statement, mayWarn: true);

    /// <summary>
    /// The branches still run with what a condition assigns when it has an error.
    /// </summary>
    [Theory]
    [InlineData("if c && Int.TryParse(^missing, &n) { return n }")]
    [InlineData("if ^missing && Try(&n) { return n }")]
    [InlineData("if !(^missing || !(Try(&n))) { return n }")]
    [InlineData("if (c && Int.TryParse(^missing, &n)) == true { return n }")]
    [InlineData("if (c && Int.TryParse(^missing, &n)) || false { return n }")]
    [InlineData("while c || !Int.TryParse(^missing, &v) { }; Print(v)")]
    [InlineData("if (c ? Int.TryParse(^missing, &n) : false) && d { return n }")]
    [InlineData("if b?.F(^missing + (Try(&n) ? 1 : 2)) != null { return n }")]
    [InlineData("if null == b?.F(^missing + (Try(&n) ? 1 : 2)) { return 0 }; Print(n)")]
    [InlineData("if b?.W(^missing + (Try(&n) ? 1 : 2)) == \"a\" { return n }")]
    [InlineData("if b?.Q(^missing + (Try(&n) ? 1 : 2)) ?? false { return n }")]
    [InlineData("if ^missing && b?.Q(Try(&n) ? 1 : 2) == false { return n }")]
    [InlineData("if ^missing || b?.Q(Try(&n) ? 1 : 2) != (false) { return 0 }; Print(n)")]
    [InlineData("if false == b?.Q(^missing + (Try(&n) ? 1 : 2)) { return n }")]
    [InlineData("if ^missing && b?.I(Try(&n) ? 1 : 2) == -1 { return n }")]
    [InlineData("if ^missing && b?.Q(Try(&n) ? 1 : 2) == c { return n }")]
    [InlineData("if ^missing && b?.F(Try(&n) ? 1 : 2) !== null { return n }")]
    [InlineData("if (c && Int.TryParse(^missing, &n)) != false { return n }")]
    [InlineData("if (c && Int.TryParse(^missing, &n)) == false { return ^n }")]
    [InlineData("if ^missing && b?.Q(return 0) == true { }; Print(^n)")]
    [InlineData("if b?.Q(1) ?? Int.TryParse(^missing, &n) { return ^n }")]
    [InlineData("if b?.F(^missing + (Try(&n) ? 1 : 2)) is Box { return n }")]
    [InlineData("if b?.I(^missing + (Try(&n) ? 1 : 2)) == null { n = 0 }; Print(n)")]
    [InlineData("if b?.F(^missing + (Try(&n) ? 1 : 2))?.X != null { return n }")]
    [InlineData("b?.F(^missing + (Try(&n) ? 1 : 2))?.F(n)")]
    [InlineData("let j = b?.F(^missing + (Try(&n) ? 1 : 2))!!; Print(n)")]
    [InlineData("let j = b?.F(^missing + (Try(&n) ? 1 : 2)) ?? return 0; Print(n)")]
    [InlineData("let j = b?.F(^missing + (Try(&n) ? 1 : 2))?.X; Print(^n)")]
    [InlineData("let j = b?.F(^missing + (Try(&n) ? 1 : 2)) as Box; Print(n)")]
    [InlineData("let j = (b?.F(^missing + (Try(&n) ? 1 : 2)) as? Box) ?? return 0; Print(n)")]
    [InlineData("let j = b?.F(^missing + (Try(&n) ? 1 : 2)) as Box?; Print(^n)")]
    [InlineData("if (b?.F(^missing + (Try(&n) ? 1 : 2)) ?? null) != null { return n }")]
    [InlineData("if b?.I(^missing + (Try(&n) ? 1 : 2)) > n { return n }")]
    [InlineData("if c || Int.TryParse(^missing, &n) { return ^n }")]
    [InlineData("if ^missing && !String.IsNullOrEmpty(b?.W(Try(&n) ? 1 : 2)) { return n }")]
    [InlineData("if !String.IsNullOrEmpty(b?.W(^missing + (Try(&n) ? 1 : 2))) { return n }")]
    [InlineData("if b?.F(^missing + (Try(&n) ? 1 : 2)) == null { return ^n }")]
    public void ConditionWithAnError_StillAssignsForItsBranches(string statement) => AssertMarkedErrors(statement);

    /// <summary>
    /// The state that each operand copies does not hold a <c>var</c> that is assigned on every path.
    /// </summary>
    [Theory]
    [InlineData("c", " && c", 5000)]
    [InlineData("c", " || c", 5000)]
    [InlineData("s", " ?? s", 1000)] // Binding longer ones of these two takes a while.
    [InlineData("b", "?.F(1)", 1000)]
    public async Task LongChain_IsFollowedWithoutANoticeableWait(string first, string link, int length)
    {
        var locals = string.Concat(Enumerable.Range(0, 200).Select(static i => $"var n{i}: Int; n{i} = 1; "));
        var statement = $"{locals}let r = {first}{string.Concat(Enumerable.Repeat(link, length))}";

        // The limit is far above what this takes.
        await Task.Run(() => Nesting.RunWithEnoughStack(() =>
        {
            AssertMarkedErrors(statement);
            return true;
        })).WaitAsync(TimeSpan.FromSeconds(30));
    }

    /// <summary>
    /// Asserts that <paramref name="statement"/> has an error exactly where it is marked: <c>^</c> is before a local that is read
    /// too early, or the unknown name <c>missing</c>, and <c>~</c> before a <c>let</c> that is assigned again. <c>Try(&amp;n)</c>
    /// stands for a call that assigns <c>n</c>.
    /// </summary>
    private static void AssertMarkedErrors(string statement, bool mayWarn = false)
    {
        List<string> errors = [];
        var body = statement.Replace("Try(&", "Int.TryParse(\"1\", &", StringComparison.Ordinal);
        while (body.IndexOfAny(['^', '~']) is var mark and >= 0)
        {
            var isRead = body[mark] == '^';
            body = body.Remove(mark, 1);
            errors.Add(body[mark..].StartsWith("missing", StringComparison.Ordinal)
                ? $"SILK2001 5:{mark + 1}: The name 'missing' does not exist in the current context"
                : isRead
                    ? $"SILK2030 5:{mark + 1}: Variable '{body[mark]}' must be assigned before it is used"
                    : $"SILK2031 5:{mark + 1}: Cannot assign to '{body[mark]}' because it is declared with 'let' and may already have been assigned");
        }

        Action<string, string[]> assert = mayWarn ? AssertErrorsBesideWarnings : AssertErrors;
        assert($$"""
            class Box(var X: Int) { func F(n: Int): Box? = null; func Q(n: Int): Bool = true; func I(n: Int): Int = n; func W(n: Int): String = "a"; func O(n: Int): Any = n }
            func Same(b: Bool): Bool = b
            func F(c: Bool, d: Bool, b: Box?, s: String?, i: Int?, there: Box): Int {
            var v: Int; let n: Int
            {{body}}
            return 0 }
            func Main() { }
            """, [.. errors]);
    }

    // ---- let assigned once ----

    [Fact]
    public void DeferredLet_AssignedOnEachBranch_IsValid()
    {
        AssertNoDiagnostics("""
            func F(c: Bool) {
                let x: Int
                if c { x = 1 } else { x = 2 }
                Print(x)
            }
            func Main() { }
            """);
    }

    /// <summary>
    /// Each branch counts only the assignments on the paths that lead to it.
    /// </summary>
    [Theory]
    [InlineData("if (if c { n = 1; true } else { false }) { return n }; n = 0; Print(n)")]
    [InlineData("if c && (if d { n = 1; true } else { false }) { } else { n = 0 }; Print(n)")]
    [InlineData("if c && Try(&n) { return n } else { ~n = 0 }")]
    [InlineData("if c || Try(&n) { ~n = 0 }")]
    [InlineData("while c && !Try(&~n) { }")]
    [InlineData("while c && Try(&n) { return n }")]
    public void DeferredLet_IsFollowedThroughConditions(string statement) => AssertMarkedErrors(statement);

    [Fact]
    public void DeferredLet_AssignedTwice_IsAnError()
    {
        var d = AssertSingleError("""
            func Main() {
                let x: Int
                x = 1
                x = 2
            }
            """, DiagnosticDescriptors.Binder.LetAlreadyAssigned, 4, 5);
        Assert.Equal("Cannot assign to 'x' because it is declared with 'let' and may already have been assigned", d.Message);
    }

    [Fact]
    public void DeferredLet_AssignedOnOnePathThenAgain_IsAnError()
    {
        AssertSingleError("""
            func F(c: Bool) {
                let x: Int
                if c { x = 1 }
                x = 2
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.LetAlreadyAssigned, 4, 5);
    }

    [Fact]
    public void DeferredLet_AssignedInLoop_IsAnError()
    {
        AssertSingleError("""
            func F(c: Bool) {
                let x: Int
                while c { x = 1 }
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.LetAlreadyAssigned, 3, 15);
    }

    [Fact]
    public void DeferredLet_DeclaredInsideLoop_MayBeAssignedEachIteration()
    {
        AssertNoDiagnostics("""
            func F(c: Bool) {
                while c {
                    let x: Int
                    x = 1
                    Print(x)
                }
            }
            func Main() { }
            """);
    }

    [Theory]
    [InlineData("for i in 0..<1 {\n", "}\n")]
    [InlineData("while c {\n", "}\n")]
    [InlineData("do {\n", "} while c\n")]
    public async Task DeferredLet_AssignedInDeeplyNestedLoops_IsReportedWithoutANoticeableWait(string open, string close)
    {
        const int Depth = 30;
        var source = $"func F(c: Bool) {{\nlet x: Int\n{string.Concat(Enumerable.Repeat(open, Depth))}x = 1\n{string.Concat(Enumerable.Repeat(close, Depth))}}}\nfunc Main() {{ }}";

        // The limit is far above what this takes, and far below the hours that a time doubling with each loop would.
        await Task.Run(() => AssertSingleError(source, DiagnosticDescriptors.Binder.LetAlreadyAssigned, Depth + 3, 1))
            .WaitAsync(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public void DeferredLet_AssignedInAnInnerLoopThatThenBreaks_IsAnError()
    {
        // Only the next iteration of the outer loop reaches the inner one with x assigned.
        AssertSingleError("""
            func F(a: Bool, b: Bool) {
                let x: Int
                while a {
                    while b {
                        x = 1
                        break
                    }
                }
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.LetAlreadyAssigned, 5, 13);
    }

    [Fact]
    public void DeferredLet_AssignedBeforeAnInnerLoopThatContinuesTheOuterOne_IsAnError()
    {
        // Only `continue@outer` leaves the inner loop, after an iteration of it has assigned x.
        var (_, diagnostics, text) = Analyze("""
            func F(a: Bool, b: Bool) {
                let x: Int
                outer@ while a {
                    if b {
                        x = 1
                        break
                    }
                    while true {
                        if b { continue@outer }
                        x = 2
                    }
                }
            }
            func Main() { }
            """);

        Assert.All(diagnostics, static diagnostic => Assert.Equal(DiagnosticDescriptors.Binder.LetAlreadyAssigned.Id, diagnostic.Descriptor.Id));
        Assert.Equal([5, 10], diagnostics.Select(diagnostic => text.GetLineAndColumn(diagnostic.Span.Start).Line));
    }

    [Fact]
    public void LetWithInitializer_StillCannotBeAssigned()
    {
        AssertSingleError("""
            func Main() {
                let x = 1
                x = 2
            }
            """, DiagnosticDescriptors.Binder.CannotAssignToLet, 3, 5);
    }

    [Fact]
    public void DeferredLet_CompoundAssignment_IsAnError()
    {
        AssertSingleError("""
            func Main() {
                let x: Int
                x += 1
            }
            """, DiagnosticDescriptors.Binder.CannotAssignToLet, 3, 5);
    }

    // ---- Lowered constructs ----

    [Fact]
    public void NonExhaustiveWhenOnASubjectAsTheOnlyExit_ReportsMissingReturn()
    {
        AssertSingleError("""
            func F(x: Int): Int {
                when x {
                    1 -> return 1
                    2 -> return 2
                }
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.MissingReturnValue, 1, 6);
    }

    [Fact]
    public void ForWhoseBodyReturns_CanStillComplete()
    {
        AssertSingleError("""
            func F(n: Int): Int {
                for i in 1...n { return i }
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.MissingReturnValue, 1, 6);
    }

    [Fact]
    public void RangeTestOperands_AreReadInOrder()
    {
        AssertSingleError("""
            func Main() {
                var x: Int
                when 3 {
                    in 1...x -> Print(1)
                }
            }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 4, 16);
    }

    [Fact]
    public void ArgumentsStoredBeforeACall_AreNotReportedAsUnreachable()
    {
        // The lowerer stores c and b in locals before the call, so b follows the return.
        AssertNoDiagnostics("""
            func G(a: Int, b: Int, c: Int) { }
            func One(): Int = 1
            func Main() {
                G(c: return, b: One(), a: One())
            }
            """);
    }

    [Fact]
    public void ReturnAddedAtTheEndOfAUnitFunction_IsNotReportedAsUnreachable()
    {
        AssertNoDiagnostics("""
            func F(c: Bool) {
                if c { return } else { return }
            }
            func Main() {
                while true { }
            }
            """);
    }

    [Fact]
    public void UnreachableCodeAfterAForLoop_IsReportedAtTheSource()
    {
        var (_, diagnostics, text) = Analyze("""
            func Main() {
                return
                for i in 1...3 { Print(i) }
            }
            """);
        var d = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.UnreachableCode, d.Descriptor);
        Assert.Equal((3, 5), text.GetLineAndColumn(d.Span.Start));
    }

    [Fact]
    public void WhenConditionThatNeverCompletesFirst_MakesTheBodyUnreachable()
    {
        var (_, diagnostics, text) = Analyze("""
            func F(x: Bool) {
                when {
                    (return), x -> Print("matched")
                }
                Print("after")
            }
            func Main() { }
            """);
        var d = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.UnreachableCode, d.Descriptor);
        Assert.Equal((3, 24), text.GetLineAndColumn(d.Span.Start));
    }

    [Theory]
    [InlineData("\"$x\"")]
    [InlineData("\"${x > 0}\"")]
    [InlineData("\"\" + \"q\"")]
    [InlineData("\"\" + x")]
    [InlineData("\"a$x\"")]
    [InlineData("\"\" + t")]
    [InlineData("\"$t\"")]
    [InlineData("\"\" + t + \"\"")]
    [InlineData("\"\" + \"\"")]
    [InlineData("\"${\"\"}\"")]
    public void TextAfterReturn_IsReportedAtItsStart(string text)
    {
        var (_, diagnostics, source) = Analyze($$"""
            func F(x: Int, t: String): String {
                let s = if x > 0 {
                    return "early"
                    {{text}}
                } else {
                    "b"
                }
                return s
            }
            func Main() { }
            """);
        var d = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.UnreachableCode, d.Descriptor);
        Assert.Equal((4, 9), source.GetLineAndColumn(d.Span.Start));
    }

    [Theory]
    [InlineData("let x: Int", "Print(\"a$x\")", 13)]
    [InlineData("let x: Int", "let s = \"a\" + x", 19)]
    [InlineData("let x: Int", "let s = \"a\" + 1 + x", 23)]
    [InlineData("let b: Bool", "Print(b)", 11)]
    [InlineData("let b: Bool", "let s = \"a$b\"", 15)]
    public void UseOfUnassignedLetInTheTextOfAValue_IsAnError(string declaration, string use, int column)
    {
        var d = AssertSingleError($$"""
            func Main() {
                {{declaration}}
                {{use}}
            }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 3, column);
        Assert.Equal($"Variable '{declaration[4]}' must be assigned before it is used", d.Message);
    }

    [Fact]
    public void UseOfUnassignedLetInACompoundStringAssignment_IsAnError()
    {
        AssertSingleError("""
            func Main() {
                let x: Int
                var s = ""
                s += x
            }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 4, 10);
    }

    // ---- Programs with binding errors ----

    [Fact]
    public void EmptyWhenOnASubjectThatNeverCompletes_ReportsOnlyTheSubject()
    {
        // The lowered when is the subject's declaration alone, so no code the source
        // wrote follows it. Such a subject is always an error.
        var (_, diagnostics, text) = Analyze("""
            func Main() {
                when (return) { }
            }
            """);
        var d = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.ExpressionHasNoValue, d.Descriptor);
        Assert.Equal((2, 11), text.GetLineAndColumn(d.Span.Start));
    }

    [Fact]
    public void ForOverAnInvalidRange_IsStillAnalyzed()
    {
        var (_, diagnostics, text) = Analyze("""
            func Main() {
                var x: Int
                for i in "a"..."b" { Print(x) }
            }
            """);
        Assert.Collection(diagnostics,
            d => Assert.Equal(DiagnosticDescriptors.Binder.RangeBoundsMustBeIntegers, d.Descriptor),
            d =>
            {
                Assert.Equal(DiagnosticDescriptors.Binder.UnassignedVariable, d.Descriptor);
                Assert.Equal((3, 32), text.GetLineAndColumn(d.Span.Start));
            });
    }

    [Fact]
    public void WhenEntryWithAnInvalidCondition_IsStillAnalyzed()
    {
        var (_, diagnostics, text) = Analyze("""
            func Main() {
                var x: Int
                when 1 {
                    "a", 2 -> Print(x)
                }
            }
            """);
        Assert.Collection(diagnostics,
            d => Assert.Equal(DiagnosticDescriptors.Binder.UndefinedBinaryOperator, d.Descriptor),
            d =>
            {
                Assert.Equal(DiagnosticDescriptors.Binder.UnassignedVariable, d.Descriptor);
                Assert.Equal((4, 25), text.GetLineAndColumn(d.Span.Start));
            });
    }

    /// <summary>
    /// A conditional without the value that its use needs still assigns what every one of its branches does
    /// (rule 6.7.1), wherever it is.
    /// </summary>
    [Theory]
    [InlineData("let y: Int = if B() { x = 5 } else { x = 6 }", 14)]
    [InlineData("let y = if B() { x = 5 } else { x = 6 }", 9)]
    [InlineData("let y: Int = B() ? (if B() { x = 5 } else { x = 6 }) : (if B() { x = 7 } else { x = 8 })", 14)]
    [InlineData("let y: Int = when { B() -> x = 5; else -> x = 6 }", 14)]
    [InlineData("let y: Int = when B() { true -> x = 5; false -> x = 6 }", 14)]
    [InlineData("let y: Int = if B() { x = 5 } else if B() { x = 6 } else { return }", 14)]
    [InlineData("let y: Int = if B() { when { B() -> x = 5; else -> x = 6 } } else { x = 7 }", 14)]
    [InlineData("let y: Int = (if B() { x = 5 } else { x = 6 })", 15)]
    [InlineData("var y = 1; y = if B() { x = 5 } else { x = 6 }", 16)]
    [InlineData("var y = 1; y += if B() { x = 5 } else { x = 6 }", 17)]
    [InlineData("Box().N = if B() { x = 5 } else { x = 6 }", 11)]
    [InlineData("F(if B() { x = 5 } else { x = 6 })", 3)]
    [InlineData("F(F(if B() { x = 5 } else { x = 6 }))", 5)]
    [InlineData("Box().Add(if B() { x = 5 } else { x = 6 })", 11)]
    [InlineData("Box(if B() { x = 5 } else { x = 6 })", 5)]
    [InlineData("Math.Max(1, if B() { x = 5 } else { x = 6 })", 13)]
    [InlineData("Print(if B() { x = 5 } else { x = 6 })", 7)]
    [InlineData("Print(\"${if B() { x = 5 } else { x = 6 }}\")", 10)]
    [InlineData("let y = 1 + (if B() { x = 5 } else { x = 6 })", 14)]
    [InlineData("let y = !(if B() { x = 5 } else { x = 6 })", 11)]
    [InlineData("let y = (if B() { x = 5 } else { x = 6 }) is Box", 10)]
    [InlineData("let y = (if B() { x = 5 } else { x = 6 }).N", 10)]
    [InlineData("if (if B() { x = 5 } else { x = 6 }) { }", 5)]
    [InlineData("for i in 1...(if B() { x = 5 } else { x = 6 }) { }", 15)]
    [InlineData("when (if B() { x = 5 } else { x = 6 }) { 1 -> { }; else -> { } }", 7)]
    [InlineData("when 1 { in (if B() { x = 5 } else { x = 6 })...3 -> { }; else -> { } }", 14)]
    public void ConditionalWithoutAValue_AssignsWhatItsBranchesDo(string statement, int column)
        => AssertErrors(BeforeUseOfX(statement), $"SILK2016 6:{column}: An expression of type 'Unit' does not produce a value");

    /// <summary>
    /// So does one in code that is rejected for another reason, and one that lacks its <c>else</c>, as what that would
    /// do is not known.
    /// </summary>
    [Theory]
    [InlineData("let y: Int = if B() { x = 5; 1 } else { x = 6 }", "SILK2016 6:39: An expression of type 'Unit' does not produce a value")]
    [InlineData("F(1, if B() { x = 5; 1 } else { x = 6; 2 })", "SILK2006 6:6: Too many arguments for 'F': it takes 1")]
    [InlineData("F(if B() { x = 5; \"a\" } else { x = 6; 2 })", "SILK2009 6:19: Cannot convert type 'String' to 'Int'")]
    [InlineData("let y: String = F(if B() { x = 5; 1 } else { x = 6; 2 })", "SILK2009 6:17: Cannot convert type 'Int' to 'String'\n6:17: use a template to convert it, as in '\"${F(if B() { x = 5; 1 } else { x = 6; 2 })}\"'")]
    [InlineData("missing = if B() { x = 5 } else { x = 6 }", "SILK2001 6:1: The name 'missing' does not exist in the current context")]
    [InlineData("when missing { in 1...(if B() { x = 5; 1 } else { x = 6; 2 }) -> { }; else -> { } }", "SILK2001 6:6: The name 'missing' does not exist in the current context")]
    [InlineData("when 1 { in 1...(if B() { x = 5; \"a\" } else { x = 6; \"b\" }) -> { }; else -> { } }", "SILK2037 6:18: The bounds of a range must be integers, not 'String'")]
    [InlineData("when true { in 1...(if B() { x = 5; 1 } else { x = 6; 2 }) -> { }; else -> { } }", "SILK2045 6:13: A subject of type 'Bool' cannot be tested against a range of 'Int'")]
    [InlineData("let y: Int = if B() { x = 5; 1 }", "SILK2033 6:14: 'if' must have an 'else' branch when its value is used")]
    [InlineData("let y: Int = when { B() -> { x = 5; 1 } }", "SILK2042 6:14: 'when' must have an 'else' branch when its value is used, unless its entries cover every value")]
    [InlineData("while true { F(1, if B() { x = 5; break } else { 2 }) }", "SILK2006 6:19: Too many arguments for 'F': it takes 1")]
    public void ConditionalInRejectedCode_AssignsWhatItsBranchesDo(string statement, params string[] errors)
        => AssertErrors(BeforeUseOfX(statement), errors);

    /// <summary>
    /// The branches of a conditional without a value are followed like any others, once each.
    /// </summary>
    [Theory]
    [InlineData("let y: Int = if B() { x = 5 } else { }", "SILK2016 6:14: An expression of type 'Unit' does not produce a value", "SILK2030 7:7: Variable 'x' must be assigned before it is used")]
    [InlineData("let y: Int = if B() { x = 5 }", "SILK2016 6:14: An expression of type 'Unit' does not produce a value", "SILK2030 7:7: Variable 'x' must be assigned before it is used")]
    [InlineData("let y: Int = if B() { x = 5; x = 6 } else { x = 7 }", "SILK2016 6:14: An expression of type 'Unit' does not produce a value", "SILK2031 6:30: Cannot assign to 'x' because it is declared with 'let' and may already have been assigned")]
    [InlineData("let y: Int = if B() { x = 5 } else { x = 6 }; x = 7", "SILK2016 6:14: An expression of type 'Unit' does not produce a value", "SILK2031 6:47: Cannot assign to 'x' because it is declared with 'let' and may already have been assigned")]
    [InlineData("F(1, if B() { let z: Int; x = z; 1 } else { x = 6; 2 })", "SILK2006 6:6: Too many arguments for 'F': it takes 1", "SILK2030 6:31: Variable 'z' must be assigned before it is used")]
    [InlineData("Box(1).N += if B() { x = 5 } else { x = 6 }", "SILK2016 6:13: An expression of type 'Unit' does not produce a value")]
    [InlineData("\"a\".Split(\",\")[if B() { x = 5; 0 } else { x = 6; 1 }] -= 1", "SILK2020 6:55: Operator '-=' cannot be applied to operands of type 'String' and 'Int'")]
    [InlineData("F(1, if B() { x = 5; F(x) } else { 2 })", "SILK2006 6:6: Too many arguments for 'F': it takes 1", "SILK2030 7:7: Variable 'x' must be assigned before it is used")]
    [InlineData("\"a\".Split(\",\")[when { B() -> { x = 5; 0 }; else -> { x = 6; 1 } }] -= 1", "SILK2020 6:68: Operator '-=' cannot be applied to operands of type 'String' and 'Int'")]
    // The right operand of these operators may not run.
    [InlineData("let y: Int = B() && (if B() { x = 5; true } else { x = 6; true })", "SILK2009 6:14: Cannot convert type 'Bool' to 'Int'", "SILK2030 7:7: Variable 'x' must be assigned before it is used")]
    [InlineData("let y: Int = B() || (if B() { x = 5; true } else { x = 6; true })", "SILK2009 6:14: Cannot convert type 'Bool' to 'Int'", "SILK2030 7:7: Variable 'x' must be assigned before it is used")]
    [InlineData("let y: Int = (if B() { x = 5; true } else { x = 6; true }) && B()", "SILK2009 6:14: Cannot convert type 'Bool' to 'Int'")]
    [InlineData("let y: Int = B() && (if B() { return } else { return }); x = 1", "SILK2016 6:22: An expression of type 'Nothing' does not produce a value")]
    [InlineData("let s = null ?? (if B() { x = 5; \"a\" } else { x = 6; \"b\" })", "SILK2355 6:9: 'null' has no type; write a value here instead", "SILK2030 7:7: Variable 'x' must be assigned before it is used")]
    public void BranchesOfAConditionalWithoutAValue_AreFollowed(string statement, params string[] errors)
        => AssertErrors(BeforeUseOfX(statement), errors);

    private static string BeforeUseOfX(string statement) => $$"""
        func B(): Bool = true
        func F(n: Int): Int = n
        class Box(var N: Int = 0) { func Add(n: Int) { } }
        func Main() {
        let x: Int
        {{statement}}
        Print(x) }
        """;

    /// <summary>
    /// A <c>break</c> in rejected code may leave the loop, also after a <c>when</c> with an unknown outcome, as in code
    /// that is accepted.
    /// </summary>
    [Theory]
    [InlineData("F(if B() { break } else { 2 })", "SILK2001")]
    [InlineData("F(1, if B() { break } else { 2 })", "SILK2001", "SILK2006")]
    public void BreakInAConditional_LeavesTheLoop(string call, params string[] errors)
    {
        // The error of 'missing' leaves it unknown whether the call is reached.
        var (_, diagnostics, _) = Analyze(BeforeUseOfX($"x = 1; while true {{ when missing {{ 1 -> return }}; {call} }}"));

        Assert.Equal(errors, diagnostics.Select(static diagnostic => diagnostic.Descriptor.Id));
    }

    /// <summary>
    /// A missing <c>else</c> may assign anything, but the path goes on after it.
    /// </summary>
    [Fact]
    public void CodeAfterAMissingElse_IsFollowed()
        => AssertErrors(
            BeforeUseOfX("let y: Int = when 1 { 1 -> return }; let z: Int; Print(z); x = 1"),
            "SILK2042 6:14: 'when' must have an 'else' branch when its value is used, unless its entries cover every value",
            "SILK2030 6:56: Variable 'z' must be assigned before it is used");

    [Fact]
    public void FunctionThatEndsAfterAMissingElse_MustReturnAValue()
        => AssertErrors(
            "func F(): Int { let y: Int = when 1 { 1 -> { return 2 } } }\nfunc Main() { }",
            "SILK2042 1:30: 'when' must have an 'else' branch when its value is used, unless its entries cover every value",
            "SILK2010 1:6: Function 'F' must return a value of type 'Int'");

    /// <summary>
    /// The generated <c>ToString</c> of a struct is erroneous when the type of a property is, but does not stand for the
    /// code of the struct, which is followed once.
    /// </summary>
    [Fact]
    public void ConditionalInAStructWithAnUnknownType_IsFollowedOnce()
        => AssertErrors(
            "struct S(let N: Nope) { let Y: Int = if true { let z: Int; z } else { 1 } }\nfunc Main() { }",
            "SILK2014 1:17: The type 'Nope' could not be found",
            "SILK2030 1:60: Variable 'z' must be assigned before it is used");

    /// <summary>
    /// The same goes for the properties of an object that is being created (rule 4.6.3).
    /// </summary>
    [Theory]
    [InlineData("let Y: Int = if true { X = 5 } else { X = 6 }", "SILK2016 3:14: An expression of type 'Unit' does not produce a value")]
    [InlineData("let Y = if true { X = 5 } else { X = 6 }", "SILK2133 3:5: Property 'Y' cannot have type 'Unit'")]
    [InlineData("let Y: Int = when { true -> X = 5; else -> X = 6 }", "SILK2016 3:14: An expression of type 'Unit' does not produce a value")]
    [InlineData("init { let y: Int = if true { X = 5 } else { self.X = 6 }; F() }", "SILK2016 3:21: An expression of type 'Unit' does not produce a value")]
    [InlineData("init { Print(if true { X = 5 } else { X = 6 }) }", "SILK2016 3:14: An expression of type 'Unit' does not produce a value")]
    public void ConditionalWithoutAValue_AssignsPropertiesInConstruction(string member, string error)
    {
        foreach (var keyword in new[] { "class", "struct" })
            AssertErrors($"{keyword} C {{\nlet X: Int\n{member}\nfunc F() {{ }} }}\nfunc Main() {{ }}", error);
    }

    /// <summary>
    /// A syntax error elsewhere changes nothing: the call of a function that the parser abandoned keeps the conditional.
    /// </summary>
    [Fact]
    public void ConditionalInTheCallOfAnAbandonedFunction_AssignsWhatItsBranchesDo()
        => AssertOnlySyntaxErrors("func Broken(1) { }\nfunc Main() {\nlet x: Int\nBroken(if 1 < 2 { x = 5; 1 } else { x = 6; 2 })\nPrint(x) }");

    // ---- Flow analysis: an abandoned statement ends its path with an unknown outcome ----

    [Fact]
    public void AbandonedReturn_DoesNotReportAMissingReturn()
    {
        AssertOnlySyntaxErrors("""
            func F(): Int {
                return 1 +
            }
            func Main() { }
            """);
    }

    /// <summary>
    /// What follows a <c>return</c> without a value on its line is its broken value, so nothing is known about the value.
    /// </summary>
    [Theory]
    [InlineData("return )")]
    [InlineData("return ]")]
    [InlineData("return ,")]
    [InlineData("return : 1")]
    [InlineData("return else")]
    [InlineData("return catch")]
    [InlineData("return finally")]
    [InlineData("return )\nPrint(1)")]
    [InlineData("return@F )")]
    [InlineData("if c { return ) }\nreturn 1")]
    [InlineData("if c { return 1 } else { return ) }")]
    [InlineData("let x: Int = if c { return ) } else { 1 }\nreturn x")]
    [InlineData("c ? 1 : return )")]
    [InlineData("when c { true -> { return ) }\nelse -> { return 1 } }")]
    public void ReturnBeforeTextThatIsNoValue_ReportsNothingElse(string body)
        => AssertOnlySyntaxErrors($"func F(c: Bool): Int {{ {body} }}\nfunc Main() {{ }}");

    [Theory]
    [InlineData("return\n)")]
    [InlineData("return; )")]
    [InlineData("(return) )")]
    public void ReturnWithoutAValue_IsReported_WhenTheTextAfterItIsNotItsValue(string body)
    {
        var diagnostic = Assert.Single(AnalyzeWithSyntaxErrors($"func F(): Int {{ {body} }}\nfunc Main() {{ }}").Diagnostics);

        Assert.Same(DiagnosticDescriptors.Binder.MissingReturnValue, diagnostic.Descriptor);
    }

    /// <summary>
    /// An assignment has no value, so <c>return x = 2</c> is one broken statement and not an assignment to <c>return x</c>.
    /// </summary>
    [Theory]
    [InlineData("return x = 2")]
    [InlineData("return x += 2")]
    [InlineData("throw e = e")]
    [InlineData("c ? 1 : return x = 2")]
    [InlineData("if c { return x = 2 }\nreturn 1")]
    [InlineData("return x = 2\nPrint(1)")]
    public void AssignmentAfterTheValueOfAJump_ReportsNothingElse(string body)
        => AssertOnlySyntaxErrors($"func F(c: Bool, e: System.Exception): Int {{ var x = 1\n{body} }}\nfunc Main() {{ }}");

    /// <summary>
    /// Text that cannot start a statement is no code, so it is not reported unreachable.
    /// </summary>
    [Theory]
    [InlineData("return 1 )")]
    [InlineData("return 1\n)")]
    [InlineData("return 1; )")]
    [InlineData("return 1; ;")]
    [InlineData("return 1 else { }")]
    [InlineData("return 1 init() { }")]
    [InlineData("return 1\npublic init() { }")]
    [InlineData("return 1; subscript")]
    [InlineData("throw )")]
    [InlineData("while true { break ) }\nreturn 1")]
    [InlineData("while true { continue ) }")]
    [InlineData("while true { } )")]
    [InlineData("let x: Int = if true { return 1 ) } else { 1 }\nreturn x")]
    public void TextThatStartsNoStatement_IsNotReportedUnreachable(string body)
        => AssertOnlySyntaxErrors($"func F(): Int {{ {body} }}\nfunc Main() {{ }}");

    [Fact]
    public void TextThatStartsNoStatement_IsNotReportedUnreachable_InAConstructorThatNeverRuns()
        => AssertOnlySyntaxErrors("class C {\ninit { while true { } }\ninit(n: Int) { ) } }\nfunc Main() { }");

    [Fact]
    public void FirstStatementAfterTextThatStartsNone_IsReportedUnreachable_InAConstructorThatNeverRuns()
    {
        const string Source = "class C {\ninit { while true { } }\ninit(n: Int) { )\nPrint(1) } }\nfunc Main() { }";
        var diagnostic = Assert.Single(AnalyzeWithSyntaxErrors(Source).Diagnostics);

        Assert.Same(DiagnosticDescriptors.Binder.UnreachableCode, diagnostic.Descriptor);
        Assert.Equal((4, 1), SourceText.From(Source).GetLineAndColumn(diagnostic.Span.Start));
    }

    [Theory]
    [InlineData("return 1 )\nPrint(1)", 2, 1)]
    [InlineData("return 1; let = 1", 1, 27)]
    [InlineData("return 1; private let = 1", 1, 27)]
    public void FirstStatementAfterAJump_IsReportedUnreachable(string body, int line, int column)
    {
        var source = $"func F(): Int {{ {body} }}\nfunc Main() {{ }}";
        var diagnostic = Assert.Single(AnalyzeWithSyntaxErrors(source).Diagnostics);

        Assert.Same(DiagnosticDescriptors.Binder.UnreachableCode, diagnostic.Descriptor);
        Assert.Equal((line, column), SourceText.From(source).GetLineAndColumn(diagnostic.Span.Start));
    }

    /// <summary>
    /// The text on the line of a jump, or of a call that never returns, may be meant as a condition for it, as in <c>return 1 if c</c>. The
    /// code after it can then be reached. After a <c>break</c> it may also be the label of another loop.
    /// </summary>
    [Theory]
    [InlineData("return 1 Print(1)")]
    [InlineData("return 1 Print(1)\nPrint(2)")]
    [InlineData("Environment.Exit(1) Print(1)")]
    [InlineData("while c {\nbreak if c {\nPrint(1)\n}\n}\nreturn 1")]
    [InlineData("while c {\ncontinue outer\n}\nreturn 1")]
    [InlineData("outer@ while true {\nwhile true {\nbreak outer\n}\n}\nreturn 1")]
    [InlineData("outer@ while true {\nwhile true {\nlet x = if c {\nbreak outer\n} else {\n1\n}\nPrint(x)\n}\n}\nreturn 1")]
    [InlineData("let x = if c {\nreturn 1 Print(1)\n} else {\n1\n}\nreturn x")]
    [InlineData("let x = when {\nc -> {\nreturn 1 Print(1)\n}\nelse -> 1\n}\nreturn x")]
    [InlineData("let x = try {\nreturn 1 Print(1)\n} catch {\n1\n}\nreturn x")]
    public void TextOnTheLineOfAJump_IsTheOnlyMistake(string body)
        => Assert.Empty(AnalyzeWithSyntaxErrors($"func F(c: Bool): Int {{\n{body}\n}}\nfunc Main() {{\n}}").Diagnostics);

    /// <summary>
    /// Text on the line of a jump does not make a loop end that has no <c>break</c>, and that on a later line is not a part of the jump.
    /// </summary>
    [Theory]
    [InlineData("while true {\nreturn 1 Print(1)\n}\n^return 1")]
    [InlineData("return 1\n^Print(1) Print(2)\nPrint(3)")]
    public void TextOnTheLineOfAJump_DoesNotHideOtherUnreachableCode(string body)
    {
        const string Start = "func F(c: Bool): Int {\n";
        var mark = body.IndexOf('^', StringComparison.Ordinal);
        var diagnostic = Assert.Single(AnalyzeWithSyntaxErrors($"{Start}{body.Remove(mark, 1)}\n}}\nfunc Main() {{\n}}").Diagnostics);

        Assert.Equal((DiagnosticDescriptors.Binder.UnreachableCode, Start.Length + mark), (diagnostic.Descriptor, diagnostic.Span.Start));
    }

    [Fact]
    public void AbandonedAssignment_DoesNotReportAnUnassignedReadAfterIt()
    {
        AssertOnlySyntaxErrors("""
            func Main() {
                var x: Int
                x = )
                Print(x)
            }
            """);
    }

    [Fact]
    public void CodeAfterAnAbandonedStatement_IsNotReportedUnreachable()
    {
        AssertOnlySyntaxErrors("""
            func Main() {
                Print(1 +)
                Print(2)
            }
            """);
    }

    /// <summary>
    /// A body behind an abandoned statement may run, so it is not reported. The code after two branches that jump still is.
    /// </summary>
    [Fact]
    public void CodeAfterABodyBehindAnAbandonedStatement_IsReportedUnreachable()
    {
        const string Source = """
            func F(c: Bool) {
                if c && (if c {
                    let = 1
                    true
                } else {
                    return
                }) {
                    return
                } else {
                    return
                }
                Print(1)
            }
            func Main() {
            }
            """;
        var diagnostic = Assert.Single(AnalyzeWithSyntaxErrors(Source).Diagnostics);

        Assert.Same(DiagnosticDescriptors.Binder.UnreachableCode, diagnostic.Descriptor);
        Assert.Equal((12, 5), SourceText.From(Source).GetLineAndColumn(diagnostic.Span.Start));
    }

    [Fact]
    public void CodeAfterBranchesThatEndAbandonedOrJump_IsNotReportedUnreachable()
    {
        AssertOnlySyntaxErrors("""
            func F(c: Bool) {
                if c { Print(1 +) } else { return }
                Print(2)
            }
            func Main() { }
            """);
    }

    [Fact]
    public void UnassignedReadBeforeAnAbandonedStatement_IsReported()
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors("""
            func Main() {
                var x: Int
                Print(x)
                x = )
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Same(DiagnosticDescriptors.Binder.UnassignedVariable, diagnostic.Descriptor);
    }

    [Fact]
    public void UnassignedReadOnAPathWithoutTheAbandonedStatement_IsReported()
    {
        var (_, diagnostics) = AnalyzeWithSyntaxErrors("""
            func F(c: Bool) {
                var x: Int
                if c { x = ) }
                Print(x)
            }
            func Main() { }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Same(DiagnosticDescriptors.Binder.UnassignedVariable, diagnostic.Descriptor);
    }

    [Theory]
    [InlineData("while true {\n    let x = )\n    break\n}")]
    [InlineData("while true {\n    let x = )\n}")]
    [InlineData("do {\n    Print(1 +)\n} while true")]
    public void CodeAfterALoopAnAbandonedStatementMayHaveLeft_IsNotReportedUnreachable(string loop)
    {
        AssertOnlySyntaxErrors($$"""
            func Main() {
            {{loop}}
                Print(1)
            }
            """);
    }

    [Theory]
    [InlineData("while true { break }")]
    [InlineData("do { if b { continue }; break } while true")]
    [InlineData("do { continue } while b")]
    public void CodeAfterALoopThatCanEndPastAnAbandonedStatement_IsNotReportedUnreachable(string loop)
        => AssertOnlySyntaxErrors($$"""
            func F(b: Bool) {
                if b { let = 1; {{loop}} } else { return }
                Print(1)
            }
            func Main() { }
            """);

    [Fact]
    public void AbandonedStatementGivingABranchValue_DoesNotReportAnUnassignedReadAfterIt()
    {
        AssertOnlySyntaxErrors("""
            func Main() {
                var x: Int
                let c = true
                let y = if c {
                    Print(1)
                    x = )
                } else {
                    x = 1
                    2
                }
                Print(x)
            }
            """);
    }

    [Fact]
    public void ConditionalWithIncompatibleBranches_KeepsWhatItsBranchesAssign()
    {
        // The conditional is typed Error but keeps its branches, so x is assigned on both.
        AssertSingleError("""
            func F(c: Bool) {
                var x: Int
                let y = if c {
                    x = 1
                    1
                } else {
                    x = 2
                    "a"
                }
                Print(x)
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.IncompatibleBranchTypes, 3, 13);
    }

    [Fact]
    public void WhenWithIncompatibleBranches_KeepsWhatItsBranchesAssign()
    {
        // The 'when' is typed Error but keeps its branches, so x is assigned on both.
        AssertSingleError("""
            func F(c: Bool) {
                var x: Int
                let y = when c {
                    true -> {
                        x = 1
                        1
                    }
                    false -> {
                        x = 2
                        "a"
                    }
                }
                Print(x)
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.IncompatibleBranchTypes, 3, 13);
    }

    [Fact]
    public void VariableTheBodyDoesNotDeclare_IsNotTrackedForAssignment()
    {
        // An abandoned top-level 'let' declares its name at the top level, outside any body.
        AssertOnlySyntaxErrors("""
            let x = )
            func Main() {
                Print(x)
            }
            """);
    }

    /// <summary>
    /// The initializers of top-level properties and their accessors are followed like the bodies of functions.
    /// </summary>
    [Theory]
    [InlineData("let P = if true { let n: Int; n } else { 1 }", "SILK2030 1:31: Variable 'n' must be assigned before it is used")]
    [InlineData("let P = if true { let n: Int; n = 1; n = 2; n } else { 1 }", "SILK2031 1:38: Cannot assign to 'n' because it is declared with 'let' and may already have been assigned")]
    [InlineData("var P: Int get() { let n: Int; return n }", "SILK2030 1:39: Variable 'n' must be assigned before it is used")]
    [InlineData("var P: Int get() { }", "SILK2142 1:12: The getter of 'P' must return a value of type 'Int'")]
    public void TopLevelProperty_IsFollowed(string property, string error)
        => AssertErrors($"{property}\nfunc Main() {{ }}", error);

    [Fact]
    public void CodeAfterALoopThatNeverEnds_IsUnreachableInAnInitializer()
    {
        var (_, diagnostics, text) = Analyze("let P = if true {\nwhile true { }\n1 } else { 2 }\nfunc Main() { }");

        var error = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.UnreachableCode.Id, error.Descriptor.Id);
        Assert.Equal((3, 1), text.GetLineAndColumn(error.Span.Start));
    }
}

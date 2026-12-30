using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Which structs may change, and the errors about the others.
/// </summary>
public sealed class BinderStructMutationTests
{
    private const string Counter = """
        struct Counter(var Count: Int, let Id: Int) { mutating func Next(): Int { return 1 }; func Get(): Int = Count }
        struct Holder(var A: Counter, let B: Counter, var P: System.Drawing.Point, let Q: System.Drawing.Point)
        func Make(): Counter = Counter(0, 0)
        """;

    private const string LetReason = "is declared with 'let'; declare it with 'var' to allow changes";

    [Fact]
    public void MutatingMethod_IsMarkedOnItsSymbol()
    {
        var program = AssertNoDiagnostics("struct S(var X: Int) { mutating func A() = X++\nfunc B() = X }\nfunc Main() { }");

        Assert.Equal([("A", true), ("B", false)], program.Structs[0].Methods.Select(static method => (method.Name, method.IsMutating)));
        Assert.Equal<TypeSymbol>(TypeSymbol.Int, program.Structs[0].Methods[0].ReturnType);
    }

    [Fact]
    public void AssignmentOfAProperty_CallsItsSetterOnTheVariable()
    {
        var program = AssertNoDiagnostics("struct S(var X: Int)\nfunc Main() { var s = S(1); s.X = 2 }");

        var statement = Assert.IsType<BoundExpressionStatement>(MainOf(program).Statements[1]);
        var call = Assert.IsType<BoundCallExpression>(statement.Expression);
        Assert.Same(program.Structs[0].Properties[0].Setter, call.Function);
        Assert.IsType<BoundVariableExpression>(call.Receiver);
        Assert.False(call.NeedsReceiverCopy);
    }

    [Theory]
    [InlineData("l", $"'l' {LetReason}")]
    [InlineData("p", "'p' is a parameter; copy it into a 'var' first")]
    [InlineData("Make()", "it belongs to a copy returned by a call")]
    [InlineData("Counter(1, 2)", "it belongs to a copy returned by a call")]
    [InlineData("(t ? v : l)", "it belongs to a temporary copy")]
    [InlineData("(if t { v } else { v })", "it belongs to a temporary copy")]
    [InlineData("(when { t -> v; else -> l })", "it belongs to a temporary copy")]
    [InlineData("(l)", $"'l' {LetReason}")]
    // The first step from the left that blocks the change is the reason.
    [InlineData("vh.B", $"'B' {LetReason}")]
    [InlineData("lh.A", $"'lh' {LetReason}")]
    [InlineData("lh.B", $"'lh' {LetReason}")]
    [InlineData("ph.B", "'ph' is a parameter; copy it into a 'var' first")]
    [InlineData("(t ? vh : lh).A", "it belongs to a temporary copy")]
    public void StructThatMayNotChange_IsReportedOnce(string receiver, string reason)
    {
        AssertError($"{receiver}.Count = 1", $"SILK2087 6:{receiver.Length + 2}: Cannot change 'Count' because {reason}");
        AssertError($"{receiver}.Count += 1", $"SILK2087 6:{receiver.Length + 2}: Cannot change 'Count' because {reason}");
        AssertError($"let n = {receiver}.Count++", $"SILK2087 6:{receiver.Length + 10}: Cannot change 'Count' because {reason}");
        AssertError($"let n = {receiver}.Next() + 1", $"SILK2105 6:{receiver.Length + 10}: Cannot call 'mutating' method 'Counter.Next' because {reason}");
        AssertNoErrors($"{receiver}.Get()");
        // A 'let' property that is assigned itself is the error, whatever is before it.
        AssertError($"{receiver}.Id = 1", $"SILK2022 6:{receiver.Length + 2}: Cannot assign to 'Id' because it {LetReason}");
    }

    [Theory]
    [InlineData("v.Id = 1", $"SILK2022 6:3: Cannot assign to 'Id' because it {LetReason}")]
    [InlineData("v.Id += 1", $"SILK2022 6:3: Cannot assign to 'Id' because it {LetReason}")]
    [InlineData("--v.Id", $"SILK2022 6:5: Cannot assign to 'Id' because it {LetReason}")]
    [InlineData("vh.B = v", $"SILK2022 6:4: Cannot assign to 'B' because it {LetReason}")]
    [InlineData("vh.Q.X = 1", $"SILK2087 6:6: Cannot change 'X' because 'Q' {LetReason}")]
    [InlineData("lh.P.X++", $"SILK2087 6:6: Cannot change 'X' because 'lh' {LetReason}")]
    [InlineData("(v) = l", "SILK2024 6:1: Only a variable, field, property, subscript or array element can be assigned, incremented or decremented")]
    [InlineData("(v.Count)++", "SILK2024 6:1: Only a variable, field, property, subscript or array element can be assigned, incremented or decremented")]
    [InlineData("v.Get = 1", "SILK2024 6:1: Only a variable, field, property, subscript or array element can be assigned, incremented or decremented")]
    [InlineData("v.Count = \"\"", "SILK2009 6:11: Cannot convert type 'String' to 'Int'")]
    [InlineData("v.Next(1)", "SILK2006 6:8: Too many arguments for 'Counter.Next': it takes 0")]
    [InlineData("l.Next(1)", "SILK2006 6:8: Too many arguments for 'Counter.Next': it takes 0")]
    [InlineData("vh.A.Count = \"\"", "SILK2009 6:14: Cannot convert type 'String' to 'Int'")]
    [InlineData("vh.A.Next(1)", "SILK2006 6:11: Too many arguments for 'Counter.Next': it takes 0")]
    [InlineData("Int.TryParse(\"5\", &v.Count)", "SILK2093 6:20: '&' needs a variable, and a property is not one")]
    [InlineData("Int.TryParse(\"5\", &vh.A.Count)", "SILK2093 6:20: '&' needs a variable, and a property is not one")]
    public void InvalidChange_IsReported(string statement, string error) => AssertError(statement, error);

    [Theory]
    [InlineData("vh.A.Count = 1")]
    [InlineData("vh.A.Count += 1")]
    [InlineData("let old = vh.A.Count++")]
    [InlineData("vh.A.Next()")]
    [InlineData("(vh.A).Next()")]
    [InlineData("vh.A = v")]
    [InlineData("vh.P.X = 1")]
    public void ChangeOfAStructInAVarProperty_IsAllowed(string statement) => AssertNoErrors(statement);

    [Theory]
    [InlineData("Byte", "1", "Cannot implicitly convert type 'Int' to 'UInt8' because the conversion could lose data; use '=' and convert the result explicitly")]
    [InlineData("Int", "1L", "Cannot implicitly convert type 'Long' to 'Int' because the conversion could lose data; use '=' and convert the result explicitly")]
    [InlineData("Float", "1L", "Operator '+=' cannot be applied to operands of type 'Float' and 'Long' because neither converts to the other without losing data; use '=' and convert one operand explicitly")]
    [InlineData("Int", "true", "Operator '+=' cannot be applied to operands of type 'Int' and 'Bool'")]
    public void CompoundAssignment_FollowsTheTypeRulesOfLocals(string type, string value, string message)
    {
        foreach (var target in (string[])["x", "v.X"])
        {
            var (_, diagnostics, _) = Analyze($"struct S(var X: {type})\nfunc F(s: S) {{ var v = s; var x = s.X; {target} += {value} }}\nfunc Main() {{ }}");
            Assert.Equal(message, Assert.Single(diagnostics).Message);
        }
    }

    [Theory]
    [InlineData("X = 1", "SILK2087 3:1: Cannot change 'X' because 'S.F' is not 'mutating'; mark it 'mutating' to allow changes")]
    [InlineData("self.X = 1", "SILK2087 3:6: Cannot change 'X' because 'S.F' is not 'mutating'; mark it 'mutating' to allow changes")]
    [InlineData("X += 1", "SILK2087 3:1: Cannot change 'X' because 'S.F' is not 'mutating'; mark it 'mutating' to allow changes")]
    [InlineData("let old = X++", "SILK2087 3:11: Cannot change 'X' because 'S.F' is not 'mutating'; mark it 'mutating' to allow changes")]
    [InlineData("--self.X", "SILK2087 3:8: Cannot change 'X' because 'S.F' is not 'mutating'; mark it 'mutating' to allow changes")]
    [InlineData("(self).X = 1", "SILK2087 3:8: Cannot change 'X' because 'S.F' is not 'mutating'; mark it 'mutating' to allow changes")]
    [InlineData("self = S(1, 2, Inner(3))", "SILK2087 3:1: Cannot change 'self' because 'S.F' is not 'mutating'; mark it 'mutating' to allow changes")]
    [InlineData("M()", "SILK2105 3:1: Cannot call 'mutating' method 'S.M' because 'S.F' is not 'mutating'; mark it 'mutating' to allow changes")]
    [InlineData("self.M()", "SILK2105 3:6: Cannot call 'mutating' method 'S.M' because 'S.F' is not 'mutating'; mark it 'mutating' to allow changes")]
    [InlineData("In.N = 1", "SILK2087 3:4: Cannot change 'N' because 'S.F' is not 'mutating'; mark it 'mutating' to allow changes")]
    [InlineData("self.In.N++", "SILK2087 3:9: Cannot change 'N' because 'S.F' is not 'mutating'; mark it 'mutating' to allow changes")]
    [InlineData("In.Up()", "SILK2105 3:4: Cannot call 'mutating' method 'Inner.Up' because 'S.F' is not 'mutating'; mark it 'mutating' to allow changes")]
    [InlineData("Y = 1", $"SILK2022 3:1: Cannot assign to 'Y' because it {LetReason}")]
    [InlineData("self += 1", "SILK2106 3:6: 'self' can only be assigned with '='")]
    [InlineData("n = 1", "SILK2023 3:1: Cannot assign to 'n' because it is a parameter; copy it into a 'var' first")]
    public void ChangeInAMethodThatIsNotMutating_IsReportedOnce(string statement, string error) => AssertErrorInMethod("func F(n: Int)", statement, error);

    [Theory]
    [InlineData("X = 1", "SILK2087 3:1: Cannot change 'X' because 'S.ToString' must not change the struct; to change a copy, copy 'self' into a 'var' first")]
    [InlineData("M()", "SILK2105 3:1: Cannot call 'mutating' method 'S.M' because 'S.ToString' must not change the struct; to change a copy, copy 'self' into a 'var' first")]
    public void ChangeInAnOverrideOfAny_NeedsACopy(string statement, string error)
        => AssertErrorInMethod("override func ToString(): String", $"{statement}; return \"\"", error);

    [Theory]
    [InlineData("Y = 1", $"SILK2022 3:1: Cannot assign to 'Y' because it {LetReason}")]
    [InlineData("self.Y++", $"SILK2022 3:6: Cannot assign to 'Y' because it {LetReason}")]
    [InlineData("self += 1", "SILK2106 3:6: 'self' can only be assigned with '='")]
    [InlineData("self -= self", "SILK2106 3:6: 'self' can only be assigned with '='")]
    [InlineData("self++", "SILK2106 3:5: 'self' can only be assigned with '='")]
    [InlineData("--self", "SILK2106 3:1: 'self' can only be assigned with '='")]
    [InlineData("self = 1", "SILK2009 3:8: Cannot convert type 'Int' to 'S'")]
    [InlineData("(self) = self", "SILK2024 3:1: Only a variable, field, property, subscript or array element can be assigned, incremented or decremented")]
    [InlineData("Int.TryParse(\"5\", &X)", "SILK2093 3:20: '&' needs a variable, and a property is not one")]
    [InlineData("Int.TryParse(\"5\", &self.X)", "SILK2093 3:20: '&' needs a variable, and a property is not one")]
    [InlineData("Int.TryParse(\"5\", &In.N)", "SILK2093 3:20: '&' needs a variable, and a property is not one")]
    public void InvalidChangeInAMutatingMethod_IsReported(string statement, string error) => AssertErrorInMethod("mutating func F(n: Int)", statement, error);

    [Theory]
    [InlineData("X = 1")]
    [InlineData("self.X += 1")]
    [InlineData("M()")]
    [InlineData("self.M()")]
    [InlineData("self = S(1, 2, Inner(3))")]
    [InlineData("In.N = 1")]
    [InlineData("self.In.N++")]
    [InlineData("In.Up()")]
    public void ChangeInAMutatingMethod_IsAllowed(string statement)
        => AssertNoDiagnostics(InMethod("mutating func F(n: Int)", statement));

    [Theory]
    [InlineData("X++", "SILK2087 2:COL: Cannot change 'X' because a default value cannot change 'self'")]
    [InlineData("M()", "SILK2105 2:COL: Cannot call 'mutating' method 'S.M' because a default value cannot change 'self'")]
    [InlineData("if true { self = S(1); 1 } else { 2 }", "SILK2087 2:COL: Cannot change 'self' because a default value cannot change 'self'")]
    [InlineData("if true { X = 1; 1 } else { 2 }", "SILK2087 2:COL: Cannot change 'X' because a default value cannot change 'self'")]
    public void ChangeInADefaultValue_IsAnError_AlsoInAMutatingMethod(string value, string error)
    {
        foreach (var modifier in (string[])["", "mutating "])
        {
            var before = $"{modifier}func F(n: Int = ";
            var column = before.Length + 1 + (value.StartsWith("if", StringComparison.Ordinal) ? "if true { ".Length : 0);
            AssertErrors(
                $"struct S(var X: Int) {{\n{before}{value}) {{ }}\nmutating func M(): Int = X++ }}\nfunc Main() {{ }}",
                error.Replace("COL", $"{column}", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void RefParameter_MayChange_SoOnlyTheParameterIsReported()
        => AssertErrors(
            "struct S(var X: Int) { mutating func Up() { X++ } }\nfunc F(s: ref S) { s.X = 1; s.Up() }\nfunc Main() { }",
            "SILK2015 2:11: A 'ref' parameter is not yet supported by the compiler");

    [Fact]
    public void DefaultValue_CanChangeItsOwnCopyOfSelf()
        => AssertNoDiagnostics("struct S(var X: Int) { func F(n: Int = if true { var s = self; s.X++ } else { 0 }) { } }\nfunc Main() { }");

    [Fact]
    public void MethodsThatDifferOnlyInMutating_AreDuplicates()
        => AssertErrors(
            """
            struct S {
                func F(a: Int): Int = 1
                mutating func F(b: Int): String = ""
            }
            func Main() { }
            """,
            """
            SILK2054 3:19: Function 'S.F(Int)' is already declared; overloads must differ in parameter types
            2:10: Previous declaration of 'S.F(a: Int)'
            """);

    [Theory]
    [InlineData("c.Count = 1")]
    [InlineData("c.Count += 1")]
    [InlineData("c.Count++")]
    [InlineData("c.Next()")]
    [InlineData("c.Get()")]
    public void UnassignedVar_CannotBeUsed(string statement)
        => AssertError($"var c: Counter\n{statement}", "SILK2030 7:1: Variable 'c' must be assigned before it is used");

    [Fact]
    public void DeferredLet_DoesNotChange()
        => AssertErrors(
            $"{Counter}\nfunc Main() {{\nlet c: Counter\nc = Counter(1, 2)\nc.Count = 2 }}",
            $"SILK2087 7:3: Cannot change 'Count' because 'c' {LetReason}");

    [Theory]
    [InlineData("public public struct S", "SILK2107 1:8: The modifier 'public' is repeated")]
    [InlineData("struct S(public public let X: Int)", "SILK2107 1:17: The modifier 'public' is repeated")]
    [InlineData("struct S(final final let X: Int)", "SILK2109 1:10: 'final' does not apply to a property", "SILK2107 1:16: The modifier 'final' is repeated")]
    [InlineData("struct S { mutating public mutating func F() { } }", "SILK2107 1:28: The modifier 'mutating' is repeated")]
    [InlineData("struct S { public public public func F() { } }", "SILK2107 1:19: The modifier 'public' is repeated", "SILK2107 1:26: The modifier 'public' is repeated")]
    [InlineData("struct S { public public let X: Int = 1 }", "SILK2107 1:19: The modifier 'public' is repeated")]
    [InlineData("mutating mutating func F() { }", "SILK2061 1:1: 'mutating' applies only to struct members", "SILK2107 1:10: The modifier 'mutating' is repeated")]
    [InlineData("mutating mutating struct S", "SILK2061 1:1: 'mutating' applies only to struct members", "SILK2107 1:10: The modifier 'mutating' is repeated")]
    public void RepeatedModifier_IsReportedAtEachRepetition(string declaration, params string[] errors)
        => AssertErrors($"{declaration}\nfunc Main() {{ }}", errors);

    private static void AssertNoErrors(string statement) => AssertNoDiagnostics(InFunction(statement));

    private static void AssertError(string statement, string error) => AssertErrors(InFunction(statement), error);

    private static void AssertErrorInMethod(string signature, string statement, string error) => AssertErrors(InMethod(signature, statement), error);

    /// <summary>
    /// A program with <paramref name="statement"/> on line 6, after a <c>let</c> and a <c>var</c>
    /// local and beside a parameter of each struct.
    /// </summary>
    private static string InFunction(string statement) => $$"""
        {{Counter}}
        func Use(p: Counter, ph: Holder, t: Bool) {
        let l = p; var v = p; let lh = ph; var vh = ph
        {{statement}}
        }
        func Main() { }
        """;

    /// <summary>
    /// A program with <paramref name="statement"/> on line 3, in a method of a struct that has a
    /// <c>var</c> and a <c>let</c> property, another struct and a <c>mutating</c> method.
    /// </summary>
    private static string InMethod(string signature, string statement) => $$"""
        struct Inner(var N: Int) { mutating func Up() { N++ } }
        struct S(var X: Int, let Y: Int, var In: Inner) { mutating func M() { X++ }; {{signature}} {
        {{statement}}
        } }
        func Main() { }
        """;
}

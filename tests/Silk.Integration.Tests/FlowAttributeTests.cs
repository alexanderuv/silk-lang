using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// .NET members whose <c>[AllowNull]</c>, <c>[DisallowNull]</c>, <c>[MaybeNull]</c> or <c>[NotNull]</c> gives them one type for
/// reading and another for writing (rule 10.1.1).
/// </summary>
public sealed class FlowAttributeTests
{
    private static Task AssertBodyRunsAsync(string body, string expectedOutput)
        => AssertRunsAsync($"func Main() {{\n{body}\n}}", expectedOutput, WithLibrary);

    private static string NoNull(int column, int line = 2) => $"SILK2353 {line}:{column}: 'null' cannot be converted to 'String'; only a nullable type can hold it";

    [Fact]
    public Task MemberThatTakesNull_GivesNone() => AssertBodyRunsAsync("""
        let flow = Flow()
        let maybe: String? = null
        flow.Allowed = null
        flow.Allowed = maybe
        flow.Allowed = flow.Count == 0 ? null : "a"
        Print(flow.Allowed.Length)
        flow.Allowed += "!"
        flow.Never = null
        Print(flow.Never.Length)
        Flow.Shared = null
        Print(Flow.Shared.Length)
        flow.Items = null
        Print(flow.Items[0].Length)
        flow[1] = null
        flow[1] += "?"
        flow.NeverField = maybe
        """, """
        Allowed = null
        Allowed = null
        Allowed = null
        4
        Allowed = none!
        Never = null
        5
        6
        4
        [1] = null
        Allowed = null
        [1] = none?
        Allowed = none?

        """);

    /// <summary>
    /// A setter can replace null, but a field keeps it, so it is read as one that may be null.
    /// </summary>
    [Fact]
    public Task FieldThatTakesNull_MayGiveIt() => AssertBodyRunsAsync("""
        let flow = Flow()
        Print(flow.AllowedField ?? "-")
        flow.AllowedField = null
        let read: String? = flow.AllowedField
        Print("${read ?? "none"} ${flow.AllowedField?.Length} ${flow.AllowedField == null}")
        flow.AllowedField = "new"
        Print(flow.AllowedField?.Length)
        flow.AllowedField = flow.AllowedField!! + "er"
        let copy = flow.AllowedField
        if copy != null { Print(copy.Length) }
        Flow.SharedField = null
        Print(Flow.SharedField ?? "none")
        flow.ItemsField = null
        Print(flow.ItemsField?[0])
        flow.CountField += 1
        flow.TrustedField = "sure"
        Print("${flow.CountField} ${flow.TrustedField.Length}")
        let holder = FlowHolder()
        holder.Value.Text = null
        Print(holder.Value.Text ?? "empty")
        let maybe: Flow? = flow
        maybe?.AllowedField = null
        Print(maybe?.AllowedField ?? "gone")
        """, "field\nnone null true\n3\n5\nnone\nnull\n1 4\nempty\ngone\n");

    [Theory]
    [InlineData("let s: String = flow.AllowedField", "SILK2009 2:17: Cannot convert type 'String?' to 'String'")]
    [InlineData("flow.AllowedField.Length", "SILK2351 2:19: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or copy it into a 'let' local and check the copy")]
    [InlineData("flow.AllowedField += \"a\"", "SILK2020 2:19: Operator '+=' cannot be applied to operands of type 'String?' and 'String'")]
    [InlineData("let f: Flow? = flow; f?.AllowedField += \"a\"", "SILK2020 2:38: Operator '+=' cannot be applied to operands of type 'String?' and 'String'")]
    [InlineData("let s: String = FlowValue().Text", "SILK2009 2:17: Cannot convert type 'String?' to 'String'")]
    [InlineData("let s: String = Flow.SharedField", "SILK2009 2:17: Cannot convert type 'String?' to 'String'")]
    // A field of .NET is not smart-cast.
    [InlineData("if flow.AllowedField != null { flow.AllowedField.Length }", "SILK2351 2:50: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.' or '!!'")]
    public void FieldThatTakesNull_IsNotReadAsOneThatIsNeverNull(string statement, string expected)
        => AssertDiagnostics(WithLibrary, $"func F(flow: Flow) {{\n{statement}\n}}\nfunc Main() {{ }}", expected);

    [Fact]
    public Task MemberThatTakesNull_IsAssignedInASafeCallAndInAStructOfAProperty() => AssertBodyRunsAsync("""
        let flow: Flow? = Flow()
        flow?.Allowed = null
        flow?.Allowed += "!"
        flow?[2] = null
        flow?.AllowedField = null
        let holder = FlowHolder()
        holder.Value.Allowed = "a"
        Print(holder.Value.Allowed)
        holder.Value.Allowed = null
        holder.Value.Text = null
        Print(holder.Value.Allowed)
        """, "Allowed = null\nAllowed = none!\n[2] = null\nAllowed = null\na\nnone\n");

    [Fact]
    public Task MemberThatTakesNoNull_MayGiveIt() => AssertBodyRunsAsync("""
        let flow = Flow()
        Print(flow.Disallowed?.Length)
        flow.Disallowed = "a"
        flow.DisallowedField = flow.Disallowed ?? "b"
        flow.Maybe = "c"
        flow.MaybeField = "d"
        flow["key"] = "e"
        flow.Limit = null
        Print("${flow.Limit} ${flow.DisallowedField ?? "-"} ${flow.MaybeField ?? "-"}")
        """, "null\nDisallowed = a\nMaybe = c\n[key] = e\nnull a d\n");

    [Theory]
    [InlineData("flow.Disallowed = null", 19)]
    [InlineData("flow.Maybe = null", 14)]
    [InlineData("flow[\"a\"] = null", 13)]
    [InlineData("flow.DisallowedField = null", 24)]
    [InlineData("flow.MaybeField = null", 19)]
    [InlineData("flow?.Disallowed = null", 20)]
    [InlineData("Flow.Join(null, null, \"c\")", 17)]
    [InlineData("flow.Items[0] = null", 17)]
    [InlineData("UnmarkedFlow().Disallowed = null", 29)]
    [InlineData("UnmarkedFlow().DisallowedField = null", 34)]
    [InlineData("UnmarkedFlow.Echo(null)", 19)]
    // An override without a setter says what the inherited one takes.
    [InlineData("FlowGetters().Open = null", 22)]
    [InlineData("FlowBase().Closed = null", 21)]
    public void MemberThatTakesNoNull_GetsNone(string statement, int column)
        => AssertDiagnostics(WithLibrary, $"func F(flow: Flow{(statement.Contains("?.", StringComparison.Ordinal) ? "?" : "")}) {{\n{statement}\n}}\nfunc Main() {{ }}", NoNull(column));

    [Theory]
    [InlineData("flow.Allowed = 5", "SILK2009 2:16: Cannot convert type 'Int' to 'String?'")]
    [InlineData("flow.Allowed++", "SILK2021 2:13: Operator '++' cannot be applied to an operand of type 'String'")]
    [InlineData("let maybe: Flow? = flow; maybe?.Allowed++", "SILK2021 2:40: Operator '++' cannot be applied to an operand of type 'String'")]
    [InlineData("flow.Disallowed = flow.Disallowed", "SILK2009 2:19: Cannot convert type 'String?' to 'String'")]
    [InlineData("flow.Disallowed += \"a\"", "SILK2020 2:17: Operator '+=' cannot be applied to operands of type 'String?' and 'String'")]
    [InlineData("flow.Maybe.Length", "SILK2351 2:12: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or copy it into a 'let' local and check the copy")]
    // A property or field of .NET is not smart-cast, whatever is assigned.
    [InlineData("flow.Disallowed = \"a\"; flow.Disallowed.Length", "SILK2351 2:40: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or copy it into a 'let' local and check the copy")]
    [InlineData("let x: String? = null; Flow.Join(null, x, \"c\")", "SILK2007 2:40: Argument for parameter 'second' of 'Flow.Join': cannot convert type 'String?' to 'String'")]
    [InlineData("let x: String? = null; Flow.Join(null, \"b\", x)", "SILK2007 2:45: Argument for parameter 'third' of 'Flow.Join': cannot convert type 'String?' to 'String'")]
    [InlineData("flow.Count = null", "SILK2353 2:14: 'null' cannot be converted to 'Int'; only a nullable type can hold it")]
    public void WrongUse_IsOneErrorWithTheTypeThatIsReadOrWritten(string statement, string expected)
        => AssertDiagnostics(WithLibrary, $"func F(flow: Flow) {{\n{statement}\n}}\nfunc Main() {{ }}", expected);

    [Fact]
    public Task AttributesCount_WhereNothingElseSaysSomethingAboutNull() => AssertBodyRunsAsync("""
        let flow = UnmarkedFlow()
        Print("${UnmarkedFlow.Text().Length} ${UnmarkedFlow.Echo("echo")} ${flow.Never.Length}")
        flow.Never = null
        flow.Disallowed = "a"
        flow.DisallowedField = "b"
        Print("${flow.Disallowed?.Length} ${flow.DisallowedField}")
        Print(Flow.Join(null, "b", "c"))
        """, "4 echo 5\n1 b\nnull b c\n");

    /// <summary>
    /// A field is passed for <c>out</c> if no null gets into one that takes none, and for <c>ref</c> if none gets out either
    /// (rule 10.1.3).
    /// </summary>
    [Fact]
    public Task Field_IsPassedByReference() => AssertBodyRunsAsync("""
        let flow = Flow()
        Flow.Extend(&flow.NeverField)
        Print("${flow.AllowedField} ${flow.NeverField}")
        Flow.Reset(&flow.AllowedField)
        Flow.Fill(&flow.NeverField)
        Flow.Clear(&flow.NeverField)
        Flow.Empty(&flow.AllowedField)
        Flow.Fill(&flow.DisallowedField)
        Flow.Fill(&flow.MaybeField)
        Print("${flow.AllowedField} ${flow.DisallowedField} ${flow.MaybeField}")
        """, "field field!\nReset = field\nReset = null\nnull filled filled\n");

    [Theory]
    [InlineData("Extend", "AllowedField", "String", "String?")]
    [InlineData("Fill", "AllowedField", "String", "String?")]
    [InlineData("Extend", "DisallowedField", "String", "String?")]
    [InlineData("Extend", "MaybeField", "String", "String?")]
    [InlineData("Reset", "DisallowedField", "String?", "String")]
    [InlineData("Reset", "MaybeField", "String?", "String")]
    [InlineData("Clear", "DisallowedField", "String?", "String")]
    [InlineData("Clear", "MaybeField", "String?", "String")]
    public void FieldThatANullWouldGetIntoOrOutOf_IsNotPassedByReference(string method, string field, string expected, string actual)
        => AssertDiagnostics(
            WithLibrary,
            $"func Main() {{\nlet flow = Flow()\nFlow.{method}(&flow.{field})\n}}",
            $"SILK2094 3:{8 + method.Length}: Parameter 'x' of 'Flow.{method}' needs a variable of type '{expected}', not '{actual}'");

    /// <summary>
    /// An overload that takes no null is not applicable for one (rule 4.17.2).
    /// </summary>
    [Fact]
    public Task ParameterThatTakesNoNull_LeavesItToAnotherOverload() => AssertBodyRunsAsync("""
        let maybe: String? = "b"
        Print("${Flow.Pick("a")}, ${Flow.Pick(maybe)}, ${Flow.Pick(null)}")
        """, "text a, object b, object null\n");

    [Fact]
    public Task InheritedAccessor_TakesWhatItsAttributeSays() => AssertBodyRunsAsync("""
        let getters = FlowGetters()
        getters.Allowed = null
        getters.Closed = "a"
        let setter = FlowSetter()
        setter.Closed = null
        Print("${getters.Allowed} ${getters.Closed} ${setter.Closed}")
        """, "getter a was null\n");

    /// <summary>
    /// A property of Silk has one type, so the null that the .NET property takes can still get into it.
    /// </summary>
    [Fact]
    public Task PropertyThatTakesNull_IsOverriddenAsOneThatIsNeverNull() => AssertRunsAsync("""
        class Own : FlowBase() {
            override var Allowed: String = "own"
                get() = field
                set(value) { Print("set $value"); field = value }
            override func Join(first: String?, second: String): String = "own ${first ?? "-"} ${second.Length}"
            func Clear() { super.Allowed = null; Print(super.Allowed) }
        }
        func Main() {
            let own = Own()
            own.Allowed = "a"
            own.Clear()
            FlowBase.Clear(own)
            let flow: FlowBase = own
            flow.Allowed = null
            Print(flow.Join(null, "abc"))
        }
        """, "set a\nnone\nset null\nset null\nown - 3\n", WithLibrary);

    [Theory]
    [InlineData("override var Allowed: String? = null", "SILK2210 2:23: Property 'Allowed' must have type 'String' like 'FlowBase.Allowed', because it has a setter")]
    [InlineData("override func Join(first: String, second: String): String = \"\"", "SILK2125 2:15: 'Join(String, String)' overrides nothing; 'FlowBase' declares 'Join(String?, String)'")]
    [InlineData("override func Join(first: String?, second: String?): String = \"\"", "SILK2125 2:15: 'Join(String?, String?)' overrides nothing; 'FlowBase' declares 'Join(String?, String)'")]
    public void OverrideWithAnotherType_IsAnError(string member, string expected)
        => AssertDiagnostics(WithLibrary, $"class Own : FlowBase() {{\n{member}\n}}\nfunc Main() {{ }}", expected);

    [Fact]
    public Task PropertyOfAnInterface_IsAssignedThroughItAndAnAbstractClass() => AssertRunsAsync("""
        interface Wider : IFlow
        abstract class Base : Wider {
            func Clear() { Allowed = null; self.Allowed = null }
        }
        class Own : Base() {
            override var Allowed: String = "own"
            override var Disallowed: String? = null
        }
        class Hidden : IFlow {
            override var IFlow.Allowed: String = "hidden"
            override var IFlow.Disallowed: String? = null
        }
        func Main() {
            let own = Own()
            own.Clear()
            let base: Base = own
            base.Allowed = null
            Print(base.Allowed)
            base.Disallowed = "a"
            let wider: Wider = own
            wider.Allowed = null
            Print("${wider.Allowed} ${wider.Disallowed}")
            let flow: IFlow = Hidden()
            flow.Allowed = null
            Print(flow.Allowed)
        }
        """, "null\nnull a\nnull\n", WithLibrary);

    [Fact]
    public void PropertyOfAnInterfaceThatTakesNoNull_GetsNoneThroughAnAbstractClass() => AssertDiagnostics(
        WithLibrary, "abstract class Base : IFlow {\nfunc Clear() { Disallowed = null }\n}\nfunc Main() { }", NoNull(29));

    /// <summary>
    /// The order of the interfaces does not matter where only some of them take null.
    /// </summary>
    [Theory]
    [InlineData("interface Both : IFlow, IPlainFlow", "Both")]
    [InlineData("interface Both : IPlainFlow, IFlow", "Both")]
    [InlineData("abstract class Both : IFlow, IPlainFlow", "Both")]
    [InlineData("abstract class Both : IPlainFlow, IFlow", "Both")]
    [InlineData("interface Own { var Allowed: String; var Disallowed: String? }; interface Both : IFlow, Own", "Both")]
    [InlineData("interface Own { var Allowed: String; var Disallowed: String? }; interface Both : Own, IFlow", "Both")]
    [InlineData("", "IFlowFirst")]
    [InlineData("", "IFlowLast")]
    public void PropertyOfSeveralInterfaces_TakesNullOnlyIfEachOfThemDoes(string types, string type)
    {
        AssertDiagnostics(WithLibrary, $"{types}\nfunc F(x: {type}) {{ x.Allowed = null; x.Disallowed = null }}\nfunc Main() {{ }}", NoNull(27 + type.Length), NoNull(48 + type.Length));
        CompileToBytes($"{types}\nfunc F(x: {type}) {{ x.Allowed = \"a\"; x.Allowed += \"b\"; (x as IFlow).Allowed = null }}\nfunc Main() {{ }}", options: WithLibrary);
    }

    /// <summary>
    /// An assignment on <c>super</c> runs one default, so what the other interfaces take does not matter.
    /// </summary>
    [Fact]
    public Task PropertyOnSuper_TakesWhatTheOneThatRunsDoes()
    {
        AssertDiagnostics(
            WithLibrary,
            "class Own : IDefaultFlow, IDefaultPlainFlow {\noverride var Allowed: String = \"own\"\nfunc Clear() { super<IDefaultPlainFlow>.Allowed = null }\n}\nfunc Main() { }",
            NoNull(51, line: 3));
        return AssertRunsAsync("""
            class Two : IDefaultFlow, IDefaultPlainFlow {
                override var Allowed: String = "own"
                func Clear() { super<IDefaultFlow>.Allowed = null; super<IDefaultPlainFlow>.Allowed = "a" }
            }
            interface Abstract { var Allowed: String }
            class One : Abstract, IDefaultFlow {
                override var Allowed: String = "own"
                func Clear() { super.Allowed = null }
            }
            func Main() {
                Two().Clear()
                One().Clear()
            }
            """, "default = null\nplain = a\ndefault = null\n", WithLibrary);
    }

    [Theory]
    [InlineData("IFlowFirst")]
    [InlineData("IFlowLast")]
    public void IndexerOfSeveralInterfaces_TakesNullOnlyIfEachOfThemDoes(string type)
    {
        AssertDiagnostics(WithLibrary, $"\nfunc F(x: {type}) {{ x[0] = null }}\nfunc Main() {{ }}", NoNull(22 + type.Length));
        CompileToBytes($"func F(x: {type}) {{ x[0] = \"a\"; x[0] += \"b\" }}\nfunc Main() {{ }}", options: WithLibrary);
    }

    [Fact]
    public void PropertyOfSeveralInterfacesThatAllTakeNull_TakesIt() => CompileToBytes(
        "interface Both : ILenientFlow, IFlow\nfunc F(x: Both) { x.Allowed = null }\nfunc Main() { }", options: WithLibrary);
}

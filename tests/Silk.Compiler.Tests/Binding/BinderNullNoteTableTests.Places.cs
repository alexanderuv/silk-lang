using System.Globalization;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Goes through every kind of place that takes a value, with each kind of value that may be null.
/// </summary>
public sealed partial class BinderNullNoteTableTests
{
    // What the places use. Outside a function, the values are the properties of the program.
    private const string PlaceDeclarations = """
        class Holder(var i: Int?, var b: Bool?, var s: String?, var p: Page?) { var N: Int = 1 }
        open class Base(let N: Int)
        open class Bases(let N: Int) { init(s: String) : self(1) { } }
        func One(n: Int) { }
        func Two(n: Int) { }
        func Two(s: String) { }
        func Two(p: Page) { }
        let o = Holder(1, true, "a", null)
        let i = 1
        let ni: Int? = 1
        let mi: Int? = 1
        var vi: Int? = 1
        let b = true

        """;

    // Each has the name of the type, as in 'Types', and takes a value of that at '{0}'. A string in a condition is meant to be tested for null.
    private static readonly (string Type, string Statement)[] PlacesInABody =
    [
        ("i", "One({0})"), ("i", "Two({0})"), ("s", "Two({0})"), ("p", "Two({0})"), ("i", "Math.Max({0}, 3)"), ("i", "Print(Math.Max(3, {0}))"),
        ("i", "let t = Base({0})"), ("i", "let t = Bases({0})"),
        ("i", "if b {{ return {0} }}"), ("i", "let t: Int = {0}"), ("i", "let t: Double = {0}"), ("s", "let t: String = {0}"), ("i", "var t = 1; t = {0}"), ("i", "var t = 1; t += {0}"), ("i", "o.N = {0}"),
        ("i", "let t = s.ToCharArray()[{0}]"), ("i", "let t = s[{0}]"),
        ("i", "let t = {0}.ToLong()"), ("s", "let t = {0}.Length"), ("s", "let t = {0}.Trim()"), ("p", "let t = {0}.Get(1).N"), ("s", "let t = {0}[0]"),
        ("b", "if {0} {{ }}"), ("s", "if {0} {{ }}"), ("b", "while {0} {{ }}"), ("b", "do {{ }} while {0}"), ("b", "let t = {0} ? 1 : 2"), ("b", "when {{ {0} -> {{ }}; else -> {{ }} }}"),
        ("i", "for t in 0...{0} {{ }}"), ("i", "for t in {0}..<9 {{ }}"), ("i", "for t: Int in 0...{0} {{ }}"),
        ("i", "when {0} {{ in 1...3 -> {{ }}; else -> {{ }} }}"), ("i", "when 2 {{ in 0...{0} -> {{ }}; else -> {{ }} }}"), ("i", "when {0} {{ 1 -> {{ }}; else -> {{ }} }}"), ("i", "when 2 {{ {0} -> {{ }}; else -> {{ }} }}"),
        ("i", "let t = \"${{{0}}}\""), ("i", "let t = \"${{Math.Abs({0})}}\""), ("i", "let t = {0} as Int"),
        ("i", "let t = {0} + 1"), ("i", "let t = 2 * {0}"), ("i", "let t = 9 / {0}"), ("i", "let t = -{0}"), ("i", "let t = {0} < 5"), ("i", "let t = {0} == 5"), ("s", "let t = {0} + \"a\""),
        ("b", "let t = !{0}"), ("b", "let t = {0} && b"), ("b", "let t = b || {0}"), ("i", "let t: Int = mi ?? {0}"),
    ];

    private static readonly string[] PlacesOutsideABody =
    [
        "class T#() : Base({0})", "class T#() : Bases({0})", "class T#(let N: Int) {{ init() : self({0}) {{ }} }}", "class T#() {{ let N: Int = {0} }}", "class T#() {{ let N = {0} + 1 }}",
        "func T#(n: Int = {0}) {{ }}", "func T#(n: Int = Math.Max({0}, 1)) {{ }}", "let t#: Int = {0}", "func T#(): Int = {0}", "func T#(): Int = Math.Max({0}, 1)",
    ];

    // '{0}' is the value that may be null, '{1}' one that may not and '{2}' another one that may be null.
    private static readonly string[] Untested =
    [
        "{0}", "(b ? {0} : {1})", "(if b {{ {0} }} else {{ {1} }})", "(when {{ b -> {0}; else -> {1} }})", "({2} ?? {0})", "(b ? {1} : ({2} ?? (b ? {0} : {2})))",
        "(b ? null : {0})", "(b ? null : {1})", "({0} ?? null)",
    ];

    private static readonly string[] Tested =
    [
        "({0} != null ? {0} : {1})", "({0} == null ? {1} : {0})", "(if {0} != null {{ {0} }} else {{ {1} }})", "(when {{ {0} != null -> {0}; else -> {1} }})",
        "({2} ?? ({0} != null ? {0} : {1}))", "({0} != null ? {0} : {2})", "({0} != null ? (b ? {1} : {0}) : {1})", "({0} != null ? {0} : null)",
    ];

    [Fact]
    public void NotesInAPlaceOfABody_LeadToAProgramThatWorks()
        => AssertNotesLead(
            from place in PlacesInABody
            from source in SourcesOf(place.Type)
            from use in (string[])[.. ValuesOf([.. Untested, .. Tested], source, place.Type).Select(value => Format(place.Statement, value)), Checked(place.Statement, source)]
            select InABody(use),
            areNotesNeeded: true);

    [Fact]
    public void NotesInAPlaceOutsideABody_LeadToAProgramThatWorks()
        => AssertNotesLead(
            from place in PlacesOutsideABody from source in SourcesOf("i") from value in ValuesOf([.. Untested, .. Tested], source, "i") select OutsideABody(Format(place, value)),
            areNotesNeeded: true);

    // A value that a test smart-casts, and two that it does not.
    private static string[] SourcesOf(string type) => [$"n{type}", $"v{type}", $"o.{type}"];

    /// <summary>
    /// Gets each of <paramref name="forms"/> with <paramref name="source"/>, which may be null and is of <paramref name="type"/>.
    /// </summary>
    private static IEnumerable<string> ValuesOf(string[] forms, string source, string type) => forms.Select(form => Format(form, source, type, $"m{type}"));

    private static string Checked(string place, string source) => $"if {source} != null {{ {Format(place, source)} }}";

    private static Attempt InABody(string statement) => new(statement, statement)
    {
        Header = $"func F#({Parameters}, o: Holder): Int {{ {string.Concat(((string[])["i", "b", "s", "p"]).Select(static type => $"var v{type} = n{type}; let m{type} = n{type}; "))}",
        Footer = "; return 1 }",
    };

    private static Attempt OutsideABody(string declaration)
    {
        var start = declaration.IndexOf('#', StringComparison.Ordinal) + 1;
        return new(declaration[start..], declaration) { Header = declaration[..start], Footer = "", IsInBody = false };
    }

    private static string Format(string text, params object[] values) => string.Format(CultureInfo.InvariantCulture, text, values);
}

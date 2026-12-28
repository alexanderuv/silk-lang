using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Syntax;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Goes through every operator with every combination of operands that may be null and that may not, and follows the notes of the
/// errors, literally: each thing that a note suggests leads to a program without errors, or to an error whose own notes do.
/// </summary>
public sealed partial class BinderNullNoteTableTests
{
    private const string Declarations = """
        class Page(let N: Int, let Id: String?, let Other: Page?) { func Get(n: Int): Page = self; func Run() { } }
        func T(b: Bool) { }

        """;

    // Each type has a parameter with the first name, and its nullable type one with an 'n' before that.
    private static readonly (string Name, string Type)[] Types = [("i", "Int"), ("d", "Double"), ("b", "Bool"), ("s", "String"), ("p", "Page"), ("a", "Any")];

    private static readonly string Parameters = string.Join(", ", Types.Select(static type => $"{type.Name}: {type.Type}, n{type.Name}: {type.Type}?"));

    private static readonly string[] Operands = [.. Types.SelectMany(static type => new[] { type.Name, $"n{type.Name}" })];

    // Each operand may take a note, and a comparison of what they give another one.
    private const int MaxRounds = 4;

    private const string Value = "let t = {0}";
    private const string Condition = "if {0} {{ }}";
    private static readonly string[] WhereABoolIsExpected = ["let t: Bool = {0}", "T({0})", "T(b: {0})", "let t = ({0}) == b", "let t = b != ({0})"];

    [Fact]
    public void NotesOfABinaryOperator_LeadToAProgramThatWorks()
    {
        List<Attempt> attempts = [];
        foreach (var @operator in BinaryOperatorTable.ByKind.Values)
        {
            // An operator that gives no 'Bool' has another mistake in a condition.
            string[] uses = @operator.Precedence switch
            {
                Precedence.Additive or Precedence.Multiplicative => [Value],
                Precedence.Conjunction or Precedence.Disjunction => [Value, Condition, .. WhereABoolIsExpected],
                _ => [Value, Condition],
            };
            attempts.AddRange(
                from use in uses from left in Operands from right in Operands
                select Attempt.Of(use, $"{left} {@operator.Spelling} {right}"));
        }

        AssertNotesLead(attempts);
    }

    [Fact]
    public void NotesOfACompoundAssignment_LeadToAProgramThatWorks()
        => AssertNotesLead(
            from @operator in (string[])["+", "-", "*", "/", "%"] from target in Operands from value in Operands
            select Attempt.Of($"var v = {target}; {{0}}", $"v {@operator}= {value}"));

    [Fact]
    public void NotesOfAPrefixOperator_LeadToAProgramThatWorks()
        => AssertNotesLead(
        [
            .. from @operator in (string[])["+", "-", "!"] from operand in Operands select Attempt.Of(Value, @operator + operand),
            .. from operand in Operands select Attempt.Of(Condition, "!" + operand),
            .. from @operator in (string[])["++", "--"] from operand in Operands select Attempt.Of($"var v = {operand}; {{0}}", @operator + "v"),
        ]);

    /// <summary>
    /// The right operand uses the left one, or the operator is an operand itself.
    /// </summary>
    [Fact]
    public void NotesOfALogicalOperatorWithAUse_LeadToAProgramThatWorks()
        => AssertNotesLead(
        [
            .. from use in (string[])[Value, Condition, .. WhereABoolIsExpected]
               from expression in (string[])
               [
                   "np && np.N", "np && np.Id", "np && np.Other", "np && np.N > 0", "np && np.N + 1", "np && np.Get(1).N", "np && np.Get(np.N).Other", "np && np && b", "np && np",
                   "np && np.N && b", "np && np.Id && np.Id.Length > 0", "ns && ns[0]", "ns && ns.Length", "ns && ns.Substring(1).Trim().Length", "nb && nb.ToString()",
                   "np || np.N > 0", "np || np.N", "np || np.Id", "np || np", "ni || ns || b", "(ni || ns) && b", "!(ni || ns)", "(ni || ns) == true",
               ]
               select Attempt.Of(use, expression),
            Attempt.Of("{0}", "np && np.Run()"),
            Attempt.Of(Value, "np && np.Run()"),
            Attempt.Of(Value, "ni || ns || s"),
            .. from expression in (string[])["np && np.N", "np && np.Id", "ns && b", "ni || 5", "ns || ni", "ns || i"] select Attempt.Of("let t: String = {0}", expression),
            .. from expression in (string[])["np && np.N", "np || 5", "ns || i", "ns || ni", "ns || b"] select Attempt.Of("Print({0})", expression),
        ]);

    /// <summary>
    /// Asserts that what the notes of each of <paramref name="attempts"/> suggest leads to a program without errors. All that are
    /// still open are compiled together, each in a function of its own.
    /// </summary>
    private static void AssertNotesLead(IEnumerable<Attempt> attempts)
    {
        List<string> failures = [];
        HashSet<string> seen = [];
        var open = attempts.ToList();
        for (var round = 0; open.Count > 0 && round <= MaxRounds; round++)
        {
            StringBuilder source = new(Declarations);
            List<int> starts = [];
            foreach (var attempt in open)
            {
                source.Append(CultureInfo.InvariantCulture, $"func F{starts.Count}({Parameters}) {{ ");
                starts.Add(source.Length);
                source.Append(attempt.Statement).Append(" }\n");
            }

            var (_, diagnostics, _) = Analyze(source.Append("func Main() { }").ToString());
            var errors = diagnostics.Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
                .ToLookup(error => starts.FindLastIndex(start => start <= error.Span.Start));

            List<Attempt> next = [];
            for (var i = 0; i < open.Count; i++)
            {
                // The error after a wrong conversion that a note leads to says how to convert the value.
                List<DiagnosticNote> notes = [.. errors[i].SelectMany(static error => error.Notes)];
                if (round > 0 && notes.Count == 0 && errors[i].FirstOrDefault(static error => error.Descriptor != DiagnosticDescriptors.Binder.ExplicitConversionRequired) is { } last)
                    failures.Add($"{open[i].Path}: {last.Message}");
                if (round == MaxRounds)
                    notes.ForEach(note => failures.Add($"{open[i].Path}: {note.Message}"));
                foreach (var note in notes)
                    next.AddRange(open[i].Follow(note.Message, note.Span.Start - starts[i], note.Span.Length));
            }

            open = [.. next.Where(attempt => seen.Add(attempt.Statement))];
        }

        Assert.True(failures.Count == 0, $"{failures.Count}:\n{string.Join('\n', failures.Take(100))}");
    }

    /// <summary>
    /// A statement with an operator, or what following notes has made of one.
    /// </summary>
    /// <param name="Statement">The statement.</param>
    /// <param name="Path">The statements that it was before, and itself.</param>
    private sealed partial record Attempt(string Statement, string Path)
    {
        /// <summary>
        /// Creates one with <paramref name="expression"/> in the place that <paramref name="use"/> has for it.
        /// </summary>
        public static Attempt Of(string use, string expression)
        {
            var statement = string.Format(CultureInfo.InvariantCulture, use, expression);
            return new(statement, statement);
        }

        /// <summary>
        /// Gets the statements that a note suggests, which is at <paramref name="length"/> characters from <paramref name="start"/>.
        /// </summary>
        public IEnumerable<Attempt> Follow(string note, int start, int length)
        {
            var value = Statement.Substring(start, length);
            if (MayBeNull().Match(note) is { Success: true, Groups: var mayBeNull })
            {
                var fallback = Array.Find(Types, type => type.Type == mayBeNull["type"].Value).Name;
                foreach (var suggested in (string[])[mayBeNull["default"].Value, mayBeNull["present"].Value])
                {
                    yield return With(suggested switch
                    {
                        "'??'" => $"{value} ?? {fallback}",
                        "'??' in parentheses" => $"({value} ?? {fallback})",
                        "'!!'" => $"{value}!!",
                        _ => suggested.Trim('\''),
                    });
                }

                // Only a name can be checked before the statement.
                if (Array.Exists(Operands, operand => operand == value))
                    yield return Then($"if {value} != null {{ {Statement} }}");
            }
            else if (Comparison().Match(note) is { Success: true, Groups: var comparison })
            {
                // An example with '==' for the operand of a '!' says what both mean.
                if (start > 0 && Statement[start - 1] == '!')
                    (start, length) = (start - 1, length + 1);
                yield return With(comparison["example"].Value);
            }
            else if (Default().Match(note) is { Success: true, Groups: var coalesced })
            {
                var @operator = Statement.IndexOf("||", start + length, StringComparison.Ordinal);
                var statement = $"{Statement[..@operator]}??{Statement[(@operator + 2)..]}";
                Assert.Contains(coalesced["example"].Value, statement, StringComparison.Ordinal);
                yield return Then(statement);
            }
            else if (SafeUse().Match(note) is { Success: true, Groups: var safeUse })
            {
                var example = safeUse["example"].Value;
                var written = $"{value} && {example.Replace("?", "", StringComparison.Ordinal)}";
                Assert.Contains(written, Statement, StringComparison.Ordinal);
                yield return Then(Statement.Replace(written, example, StringComparison.Ordinal));
            }
            else
            {
                var target = Target().Match(note);
                Assert.True(target.Success, $"{Path}: {note}");
                yield return Then(Change().Replace(Statement, target.Groups["example"] is { Success: true, Value: var example } ? example : "v = v!! ${operator} ${value}"));
            }

            Attempt With(string replaced) => Then(Statement[..start] + replaced + Statement[(start + length)..]);

            Attempt Then(string statement) => new(statement, $"{Path} -> {statement}");
        }

        [GeneratedRegex(@"^'(?<type>\w+)\?' may be null; use (?<default>'.*'( in parentheses)?), (?<present>'.*') or check for null first$")]
        private static partial Regex MayBeNull();

        [GeneratedRegex(@"(?<=; )(v (?<operator>\S)= (?<value>\S+)|\+\+v|--v)")]
        private static partial Regex Change();

        [GeneratedRegex(@"^compare it with 'null', as in '(?<example>.*)'$")]
        private static partial Regex Comparison();

        [GeneratedRegex(@"^use '\?\?' for a default value(, as in '(?<example>.*)')?$")]
        private static partial Regex Default();

        [GeneratedRegex(@"^use '\?[.\[]' to use it only when it is not null, as in '(?<example>.*)'$")]
        private static partial Regex SafeUse();

        [GeneratedRegex(@"^'\w+\?' may be null; use '=' with '\?\?' or '!!' instead(, as in '(?<example>.*)')?$")]
        private static partial Regex Target();
    }
}

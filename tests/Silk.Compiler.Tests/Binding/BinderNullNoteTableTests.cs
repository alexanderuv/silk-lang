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
        class Page(let N: Int, let Id: String?, let Other: Page?, let Open: Bool) {
            func Get(n: Int): Page = self
        }

        """;

    // Each type has a parameter with the first name, and its nullable type one with an 'n' before that.
    private static readonly (string Name, string Type)[] Types = [("i", "Int"), ("d", "Double"), ("b", "Bool"), ("s", "String"), ("p", "Page"), ("a", "Any")];

    private static readonly string Parameters = string.Join(", ", Types.Select(static type => $"{type.Name}: {type.Type}, n{type.Name}: {type.Type}?"));

    private static readonly string[] Operands = [.. Types.SelectMany(static type => new[] { type.Name, $"n{type.Name}" })];

    // Each operand may take a note, and a comparison of what they give another one.
    private const int MaxRounds = 4;

    // These errors need no note, because their messages have the advice.
    private static readonly DiagnosticDescriptor[] SayWhatToWrite =
        [DiagnosticDescriptors.Binder.ExplicitConversionRequired, DiagnosticDescriptors.Binder.NullToNonNullable, DiagnosticDescriptors.Binder.MemberOfNullable, DiagnosticDescriptors.Binder.SubscriptOfNullable];

    private const string Value = "let t = {0}";
    private const string Condition = "if {0} {{ }}";

    [Fact]
    public void NotesOfABinaryOperator_LeadToAProgramThatWorks()
    {
        List<Attempt> attempts = [];
        foreach (var @operator in BinaryOperatorTable.ByKind.Values)
        {
            // Each operand of '&&' and '||' is a condition of its own.
            if (@operator.Precedence is Precedence.Conjunction or Precedence.Disjunction)
                continue;

            // An operator that gives no 'Bool' has another mistake in a condition.
            string[] uses = @operator.Precedence is Precedence.Additive or Precedence.Multiplicative ? [Value] : [Value, Condition];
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
    /// Asserts that what the notes of each of <paramref name="attempts"/> suggest leads to a program without errors. All that are
    /// still open are compiled together. If <paramref name="areNotesNeeded"/>, each error about null has a note or says itself what to write.
    /// </summary>
    private static void AssertNotesLead(IEnumerable<Attempt> attempts, bool areNotesNeeded = false)
    {
        List<string> failures = [];
        HashSet<string> seen = [];
        var open = attempts.ToList();
        for (var round = 0; open.Count > 0 && round <= MaxRounds; round++)
        {
            var (errors, starts) = Compile(open);
            List<Attempt> next = [];
            for (var i = 0; i < open.Count; i++)
            {
                List<DiagnosticNote> notes = [.. errors[i].SelectMany(static error => error.Notes).Where(static note => !note.Message.StartsWith("Candidate: ", StringComparison.Ordinal))];
                if (notes.Count == 0 && errors[i].FirstOrDefault(static error => !SayWhatToWrite.Contains(error.Descriptor)) is { } last
                    && (round > 0 || areNotesNeeded && last.Message.Contains("?'", StringComparison.Ordinal)))
                {
                    failures.Add($"{open[i].Path}: {last.Message}");
                }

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
    /// Compiles <paramref name="attempts"/> together, each in a function of its own, and gets the errors of each and where it starts.
    /// </summary>
    private static (ILookup<int, Diagnostic> Errors, List<int> Starts) Compile(List<Attempt> attempts)
    {
        StringBuilder source = new(Declarations + PlaceDeclarations);
        List<int> starts = [];
        foreach (var attempt in attempts)
        {
            source.Append(CultureInfo.InvariantCulture, $"{attempt.Header.Replace("#", $"{starts.Count}", StringComparison.Ordinal)}");
            starts.Add(source.Length);
            source.Append(attempt.Statement).Append(attempt.Footer).Append('\n');
        }

        var (_, diagnostics, _) = Analyze(source.Append("func Main() { }").ToString());
        return (diagnostics.Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ToLookup(error => starts.FindLastIndex(start => start <= error.Span.Start)), starts);
    }

    /// <summary>
    /// A statement with an operator, or what following notes has made of one.
    /// </summary>
    /// <param name="Statement">The statement.</param>
    /// <param name="Path">The statements that it was before, and itself.</param>
    private sealed partial record Attempt(string Statement, string Path)
    {
        /// <summary>
        /// Gets the code before the statement, with a <c>#</c> for a number that makes its name unique.
        /// </summary>
        public string Header { get; init; } = $"func F#({Parameters}) {{ ";

        /// <summary>
        /// Gets the code after the statement.
        /// </summary>
        public string Footer { get; init; } = " }";

        /// <summary>
        /// Gets whether other statements can come before this one.
        /// </summary>
        public bool IsInBody { get; init; } = true;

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
                if (IsInBody && mayBeNull["check"].Success && Array.Exists(Operands, operand => operand == value))
                    yield return Then($"if {value} != null {{ {Statement} }}");
                if (IsInBody && mayBeNull["copy"].Success)
                    yield return Then($"let copy = {value}; {Regex.Replace(Statement, $@"\b{Regex.Escape(value)}\b", "copy")}");
            }
            else if (Comparison().Match(note) is { Success: true, Groups: var comparison })
            {
                // An example with '==' for the operand of a '!' says what both mean.
                if (start > 0 && Statement[start - 1] == '!')
                    (start, length) = (start - 1, length + 1);
                yield return With(comparison["example"].Value);
            }
            else if (Reason().IsMatch(note))
            {
                yield break;
            }
            else if (Null().Match(note) is { Success: true, Groups: var @null })
            {
                yield return With(Array.Find(Types, type => type.Type == @null["type"].Value).Name);
            }
            else if (Subject().IsMatch(note))
            {
                yield return Then(Statement.Replace("{ in 1", "{ null -> { }; in 1", StringComparison.Ordinal));
            }
            else
            {
                var target = Target().Match(note);
                Assert.True(target.Success, $"{Path}: {note}");
                yield return Then(Change().Replace(Statement, target.Groups["example"] is { Success: true, Value: var example } ? example : "v = v!! ${operator} ${value}"));
            }

            Attempt With(string replaced) => Then(Statement[..start] + replaced + Statement[(start + length)..]);

            Attempt Then(string statement) => this with { Statement = statement, Path = $"{Path} -> {statement}" };
        }

        [GeneratedRegex(@"^'(?<type>\w+)\?' may be null; use (?!'=')(?<default>'.*?'( in parentheses)?)(, (?<present>'.*?') or ((?<check>check for null first)|(?<copy>copy it into a 'let' local and check the copy)))$")]
        private static partial Regex MayBeNull();

        [GeneratedRegex(@"(?<=; )(v (?<operator>\S)= (?<value>\S+)|\+\+v|--v)")]
        private static partial Regex Change();

        [GeneratedRegex(@"^compare it with 'null', as in '(?<example>.*)'$")]
        private static partial Regex Comparison();

        [GeneratedRegex(@"^'\w+\?' may be null; use '=' with '\?\?' or '!!' instead(, as in '(?<example>.*)')?$")]
        private static partial Regex Target();

        [GeneratedRegex(@"^'\w+' is declared with 'var'$")]
        private static partial Regex Reason();

        [GeneratedRegex(@"^'null' makes the type '(?<type>\w+)\?'; write a value here instead$")]
        private static partial Regex Null();

        [GeneratedRegex(@"^'\w+\?' may be null; handle 'null' in an earlier entry$")]
        private static partial Regex Subject();
    }
}

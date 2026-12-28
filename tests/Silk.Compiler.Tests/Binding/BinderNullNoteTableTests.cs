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
            func Get(n: Int): Page = self; func Run() { }; func M(b: Bool) { }; func M(s: String) { }
        }
        func T(b: Bool) { }
        func O(b: Bool) { }
        func O(s: String) { }
        func O2(b: Bool, n: Int) { }
        func O2(s: String, n: Int) { }
        func Same(b: Bool) { }
        func Same(b: Bool, n: Int) { }
        func IsOpen(): Bool = true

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
                   "np && np.N * np.N", "np && p.Get(np.N)", "np && p.Get(np.N).Id", "ni && ni + 1", "np || np.N > 0", "np || np.N", "np || np.Id", "np || np", "ni || ns || b", "(ni || ns) && b", "!(ni || ns)", "(ni || ns) == true",
               ]
               select Attempt.Of(use, expression),
            .. from expression in (string[])["np && np.Run()", "np && p.Get(np.N).Run()", "ns && O(ns)", "ni && p.Get(ni)", "np && p.Run()"] select Attempt.Of("{0}", expression),
            Attempt.Of(Value, "np && np.Run()"),
            Attempt.Of(Value, "ni || ns || s"),
            .. from expression in (string[])["np && np.N", "np && np.Id", "np && s + np.N", "ns && b", "ni || 5", "ns || ni", "ns || i"] select Attempt.Of("let t: String = {0}", expression),
            .. from expression in (string[])["np && np.N", "np || 5", "ns || i", "ns || ni", "ns || b"] select Attempt.Of("Print({0})", expression),
        ]);

    /// <summary>
    /// Where it is not known whether a <c>Bool</c> or the value of an operand is meant, no note is better than one that may lead nowhere.
    /// An operand that is a <c>Bool?</c> gets its note all the same.
    /// </summary>
    [Fact]
    public void LogicalOperatorWithAnUnclearUse_HasNoNote()
    {
        string[] expressions = ["ns || ni", "ns || s", "ns && b", "b || np", "np && np.Id", "np && np.N", "np && np.N > 0"];
        AssertNoted(isNoted: false,
        [
            // A longer chain that is no condition.
            .. from expression in (string[])
               [
                   "np && np.Id && np.Id.Length", "np && np.Id && np.Id.Length > 0", "ni || ns || s", "ni || ns || b", "b && ns || s", "b && (ns || s)", "b && b && np", "(np && np.Id) || s",
               ]
               select Attempt.Of(Value, expression),
            // Overloads that take different types.
            .. from use in (string[])["O({0})", "O(({0}))", "O2({0}, b ? 1 : 2)", "Console.WriteLine({0})", "p.M({0})"] from expression in expressions select Attempt.Of(use, expression),
            // Something longer than a name beside '==' or '!='.
            .. from use in (string[])["let t = ({0}) == IsOpen()", "let t = IsOpen() != ({0})", "let t = ({0}) == (s + s)", "let t = !b == ({0})"]
               from expression in expressions
               select Attempt.Of(use, expression),
        ]);
        AssertNoted(isNoted: true,
        [
            .. from use in (string[])["let t = {0}", "O({0})", "let t = ({0}) == IsOpen()"] from expression in (string[])["nb || b", "b && nb"] select Attempt.Of(use, expression),
            Attempt.Of(Value, "b && nb && b"),
            // These say what is meant.
            .. from use in (string[])["T({0})", "Same({0})", "let t = ({0}) == p.Open", "let t = ({0}) == false", "let t: Bool = {0}", "let t = !({0})", Condition] select Attempt.Of(use, "ns || ni"),
            .. from use in (string[])[Condition, "let t: Bool = {0}", "T({0})"] select Attempt.Of(use, "b && ns && np"),
            Attempt.Of("let t = ({0}) == s", "ns || s"),
            Attempt.Of("let t = ({0}) == \"x\"", "ns || s"),
        ]);

        static void AssertNoted(bool isNoted, List<Attempt> attempts)
        {
            var (errors, _) = Compile(attempts);
            Assert.All(Enumerable.Range(0, attempts.Count), i =>
            {
                Assert.True(errors[i].Any(), attempts[i].Statement);
                Assert.True(isNoted == errors[i].Any(static error => !error.Notes.IsEmpty), $"{attempts[i].Statement}: {string.Join(", ", errors[i].SelectMany(static error => error.Notes).Select(static note => note.Message))}");
            });
        }
    }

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
            else if (Instead().Match(note) is { Success: true, Groups: var instead })
            {
                yield return With(instead["example"].Value.Replace("...", value[(value.IndexOf("&&", StringComparison.Ordinal) + 2)..], StringComparison.Ordinal));
            }
            else if (Unused().Match(note) is { Success: true, Groups: var unused })
            {
                // Where no local can be declared before the value, the note only says why.
                var tested = unused["value"].Value;
                if (IsInBody)
                    yield return Then($"let copy = {tested}; {Regex.Replace(Statement, $@"\b{Regex.Escape(tested)}\b", "copy")}");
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

        [GeneratedRegex(@"^'(?<type>\w+)\?' may be null; use (?!'=')(?<default>'.*?'( in parentheses)?)(, (?<present>'.*') or (?<check>check for null first)| or (?<present>'.*'))$")]
        private static partial Regex MayBeNull();

        [GeneratedRegex(@"(?<=; )(v (?<operator>\S)= (?<value>\S+)|\+\+v|--v)")]
        private static partial Regex Change();

        [GeneratedRegex(@"^compare it with 'null', as in '(?<example>.*)'$")]
        private static partial Regex Comparison();

        [GeneratedRegex(@"^use '\?\?' for a default value(, as in '(?<example>.*)')?$")]
        private static partial Regex Default();

        [GeneratedRegex(@"^use '\?[.\[]' to use it only when it is not null, as in '(?<example>.*)'$")]
        private static partial Regex SafeUse();

        [GeneratedRegex(@"^write '(?<example>.*)' instead$")]
        private static partial Regex Instead();

        [GeneratedRegex(@"^'\w+\?' may be null; use '=' with '\?\?' or '!!' instead(, as in '(?<example>.*)')?$")]
        private static partial Regex Target();

        [GeneratedRegex(@"^'(?<value>.+)' is not smart-cast because '\w+' is declared with 'var'(; copy it into a 'let' local and check the copy)?$")]
        private static partial Regex Unused();

        [GeneratedRegex(@"^'null' makes the type '(?<type>\w+)\?'; write a value here instead$")]
        private static partial Regex Null();

        [GeneratedRegex(@"^'\w+\?' may be null; handle 'null' in an earlier entry$")]
        private static partial Regex Subject();
    }
}

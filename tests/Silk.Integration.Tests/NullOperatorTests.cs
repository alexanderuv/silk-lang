using System.Globalization;
using System.Reflection;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// <c>?.</c>, <c>??</c>, <c>!!</c>, a jump on the right of <c>??</c> and reads of smart-cast values, each nested in each other
/// one, in every place whose IL differs (runtime semantics 10.1). The harness verifies the IL.
/// </summary>
public sealed class NullOperatorTests
{
    /// <summary>What <c>return -9</c> does in the expected value.</summary>
    private sealed class LeftException : Exception;

    /// <summary>
    /// The operators, each with the nested expression, an <c>Int</c> that may be null, as <c>#</c>, and what it gives for the
    /// value of that and of the parameter <c>n</c>.
    /// </summary>
    private static readonly (string Text, Func<Func<int?>, int?, int?> Value)[] Operators =
    [
        ("(#)?.CompareTo(2)", static (inner, _) => inner()?.CompareTo(2)),
        ("((#) ?? 7)", static (inner, _) => inner() ?? 7),
        ("(#)!!", static (inner, _) => inner() ?? throw new NullReferenceException()),
        ("((#) ?? return -9)", static (inner, _) => inner() ?? throw new LeftException()),
        ("(n != null ? n + ((#) ?? n) : #)", static (inner, n) => n is { } value ? value + (inner() ?? value) : inner()),
        ("(n == null || ((#) ?? 1) > n ? # : n)", static (inner, n) => n is null || (inner() ?? 1) > n ? inner() : n),
    ];

    /// <summary>The bodies of functions with the expression as <c>#</c>, and what they return for its value.</summary>
    private static readonly (string Body, Func<Func<int?>, int?> Value)[] Places =
    [
        // An operand and an argument, with values on the stack before them.
        ("return 1 + Take(1, 2 * ((#) ?? 5), #)", static value => 1 + 100 + 20 * (value() ?? 5) + (value() ?? 50)),
        // A condition, a branch and a receiver.
        ("return if (#) == null { null } else { # }", static value => value()),
        ("return (#)?.ToString()?.Length", static value => value()?.ToString(CultureInfo.InvariantCulture).Length),
        // In a loop, where a jump leaves values on the stack behind.
        ("var sum = 0; for i in 1...3 { sum += i * ((#) ?? continue); if sum > 9 { break } }; return sum", static value =>
        {
            var sum = 0;
            for (var i = 1; i <= 3 && sum <= 9; i++)
                sum += i * (value() ?? 0);
            return sum;
        }),
        ("var i = 0; while i < 3 && ((#) ?? 0) > 0 { i += (#) ?? break }; return i", static value =>
        {
            var i = 0;
            while (i < 3 && (value() ?? 0) > 0)
                i += value() ?? 0;
            return i;
        }),
    ];

    [Fact]
    public void OperatorsInEachOther_GiveTheirValueInEveryPlace()
    {
        var functions = (
            from outer in Operators
            from middle in Operators
            from place in Places
            select (
                Body: Fill(place.Body, Fill(outer.Text, Fill(middle.Text, "s?.Length"))),
                Value: (Func<string?, int?, int?>)((s, n) => place.Value(() => outer.Value(() => middle.Value(() => s?.Length, n), n))))).ToList();
        var source = $$"""
            func Take(a: Int, b: Int, c: Int?): Int = a * 100 + b * 10 + (c ?? 50)
            {{string.Join('\n', functions.Select(static (function, i) => $"func F{i}(s: String?, n: Int?): Int? {{ {function.Body} }}"))}}
            func Main() { }
            """;

        WithLoadedProgram(source, program =>
        {
            foreach (var (i, (body, value)) in functions.Index())
            {
                var method = program.GetMethod($"F{i}", BindingFlags.Static | BindingFlags.NonPublic)!;
                foreach (var s in (string?[])[null, "", "abc"])
                {
                    foreach (var n in (int?[])[null, 1, 4])
                    {
                        var (expected, actual) = (Outcome(() => value(s, n)), Outcome(() => method.Invoke(null, [s, n])));
                        Assert.True(Equals(expected, actual), $"'{body}' with s = '{s}' and n = '{n}' gives '{actual}', not '{expected}'");
                    }
                }
            }
        });

        static string Fill(string text, string nested) => text.Replace("#", nested, StringComparison.Ordinal);

        // The value, or the type of what is thrown.
        static object? Outcome(Func<object?> run)
        {
            try
            {
                return run();
            }
            catch (LeftException)
            {
                return -9;
            }
            catch (Exception exception)
            {
                return (exception is TargetInvocationException { InnerException: { } inner } ? inner : exception).GetType();
            }
        }
    }
}

using System.Collections.Immutable;
using System.Globalization;
using System.Reflection;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Type tests and casts of values that may be null, and to nullable types (rules 3.15.1, 3.15.2, 7.10 and 7.11). The first
/// tests try every pair of kinds of types, each with and without <c>?</c> on both sides, beyond the fixture
/// <c>nullable-type-tests.silk</c>.
/// </summary>
public sealed class NullableTypeTestTests
{
    private const string Types = """
        interface Loud; open class Animal; class Hound : Animal(), Loud; class Cat : Animal(); struct Point(let X: Int) : Loud

        """;

    private const string NullMessage = "A value expected to be non-null was null.";

    /// <summary>The values that are tested, each with its type first and then the supertypes of that.</summary>
    private static readonly (string Value, string[] Types)[] Values =
    [
        ("Hound()", ["Hound", "Animal", "Loud", "Any"]),
        ("Cat()", ["Cat", "Animal", "Any"]),
        ("Animal()", ["Animal", "Any"]),
        ("Point(1)", ["Point", "Loud", "Any"]),
        ("5", ["Int", "IComparable", "Any"]),
        ("5L", ["Long", "IComparable", "Any"]),
        ("true", ["Bool", "IComparable", "Any"]),
        ("\"a\"", ["String", "IComparable", "Any"]),
        ("DayOfWeek.Friday", ["DayOfWeek", "IComparable", "Any"]),
        ("Guid.Empty", ["Guid", "IComparable", "Any"]),
        ("Exception()", ["Exception", "Any"]),
    ];

    private static readonly ImmutableArray<string> TypeNames = [.. Values.SelectMany(static value => value.Types).Distinct()];

    /// <summary>The pairs of a static type and a type to test for or cast to, each with and without a <c>?</c>.</summary>
    private static IEnumerable<(string From, bool FromNullable, string To, bool ToNullable)> Pairs
        => from @from in TypeNames
           from fromNullable in (bool[])[false, true]
           from to in TypeNames
           from toNullable in (bool[])[false, true]
           select (@from, fromNullable, to, toNullable);

    private static bool IsSubtype(string type, string supertype)
        => type == supertype || Values.Any(value => value.Types[0] == type && value.Types.Contains(supertype)) || supertype == "Any";

    /// <summary>Gets whether a value can have both types: one is a supertype of the other, or a subclass can add the interface.</summary>
    private static bool CanBeBoth(string first, string second)
    {
        return IsSubtype(first, second) || IsSubtype(second, first) || IsInterface(first) && IsOpen(second) || IsInterface(second) && IsOpen(first);

        static bool IsInterface(string type) => type is "Loud" or "IComparable";
        static bool IsOpen(string type) => IsInterface(type) || type is "Animal" or "Exception";
    }

    private static string Written(string type, bool isNullable) => isNullable ? $"{type}?" : type;

    [Fact]
    public void EveryPairOfTypes_FollowsTheObject()
    {
        var pairs = Pairs.Where(static pair => CanBeBoth(pair.From, pair.To)).ToList();
        var functions = pairs.Select(static (pair, i) =>
        {
            var (from, to) = (Written(pair.From, pair.FromNullable), Written(pair.To, pair.ToNullable));
            return $$"""
                func Is{{i}}(x: {{from}}): Bool = x is {{to}}
                func IsNot{{i}}(x: {{from}}): Bool { if x !is {{to}} { return true }; return false }
                func As{{i}}(x: {{from}}): {{to}} = x as {{to}}
                func Safe{{i}}(x: {{from}}): {{pair.To}}? = x as? {{to}}

                """;
        });
        var values = Values.Select(static (value, i) => $"func Value{i}(): Any = {value.Value}\n");

        WithLoadedProgram($"{Types}{string.Concat(values)}{string.Concat(functions)}func Main() {{ }}", program =>
        {
            var checks = 0;
            for (var i = 0; i < pairs.Count; i++)
            {
                var (from, fromNullable, to, toNullable) = pairs[i];
                for (var v = fromNullable ? -1 : 0; v < Values.Length; v++)
                {
                    if (v >= 0 && !Values[v].Types.Contains(from))
                        continue;

                    var value = v < 0 ? null : Call($"Value{v}");
                    var isValueOfType = v >= 0 && Values[v].Types.Contains(to);
                    var succeeds = isValueOfType || (value is null && toNullable);
                    var name = $"{Values.ElementAtOrDefault(v).Value ?? "null"} of type {Written(from, fromNullable)} and {Written(to, toNullable)}";

                    Assert.True(succeeds.Equals(Call($"Is{i}", value)), $"is: {name}");
                    Assert.True((!succeeds).Equals(Call($"IsNot{i}", value)), $"!is: {name}");
                    Assert.True(Equals(isValueOfType ? value : null, Call($"Safe{i}", value)), $"as?: {name}");
                    if (succeeds)
                    {
                        Assert.True(Equals(value, Call($"As{i}", value)), $"as: {name}");
                    }
                    else
                    {
                        var exception = Assert.Throws<TargetInvocationException>(() => Call($"As{i}", value)).InnerException;
                        Assert.True(
                            value is null ? exception is NullReferenceException { Message: NullMessage } : exception is InvalidCastException,
                            $"as: {name}: {exception}");
                    }

                    checks++;
                }
            }

            Assert.True(checks > 600, $"Only {checks} combinations were tried.");

            object? Call(string function, params object?[] arguments)
                => program.GetMethod(function, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!.Invoke(null, arguments);
        });
    }

    /// <summary>
    /// The types are compared without their <c>?</c>, so an impossible test is an error for all of them. A test for a nullable
    /// type that null cannot fail has the same result always.
    /// </summary>
    [Fact]
    public void EveryPairOfTypes_IsReportedByItsTypesWithoutNull()
    {
        List<string> lines = [], expected = [];
        foreach (var (from, fromNullable, to, toNullable) in Pairs)
        {
            var (name, target) = ($"{from.ToLowerInvariant()}{(fromNullable ? "N" : "")}", Written(to, toNullable));
            foreach (var @operator in (string[])["is", "!is", "as", "as?"])
            {
                lines.Add($"{name} {@operator} {target}");
                var isTest = @operator.EndsWith("is", StringComparison.Ordinal);
                var error = (from, to) is ("Int", "Long") or ("Long", "Int") && !isTest
                    ? $"SILK2277 '{@operator}' does not convert numbers; use '{(!fromNullable ? "" : @operator == "as" && !toNullable ? "!!." : "?.")}To{to}()' to convert '{from}' to '{to}'"
                    : !CanBeBoth(from, to) ? $"SILK2275 A value of type '{from}' can never be a '{to}'"
                    : isTest && IsSubtype(from, to) && (toNullable || !fromNullable) ? $"SILK2276 The result of this test is always '{(@operator == "is" ? "true" : "false")}'"
                    : null;
                if (error is not null)
                    expected.Add($"{lines.Count + 2}:{name.Length + 2} {error}");
            }
        }

        // A 'var' is not smart-cast, so no test or cast changes the type for the next one.
        var parameters = TypeNames.Select(static type => $"a{type}: {type}, b{type}: {type}?");
        var variables = TypeNames.Select(static type => $"var {type.ToLowerInvariant()} = a{type}; var {type.ToLowerInvariant()}N = b{type}");
        var (diagnostics, text) = CompileWithErrors($"{Types}func F({string.Join(", ", parameters)}) {{ {string.Join("; ", variables)}\n{string.Join('\n', lines)}\n}}\nfunc Main() {{ }}");
        Assert.Equal(expected, diagnostics.Select(diagnostic =>
        {
            var (line, column) = text.GetLineAndColumn(diagnostic.Span.Start);
            return string.Create(CultureInfo.InvariantCulture, $"{line}:{column} {diagnostic.Descriptor.Id} {diagnostic.Message}");
        }));
    }

    /// <summary>Null from .NET code that says nothing about it is null for these tests and casts too.</summary>
    [Fact]
    public Task NullOfADotNetValue_IsFound() => AssertRunsAsync("""
        func Main() {
            Print("${Upcasts.MissingPawn() is Pawn?} ${Upcasts.Missing() !is Queen?} ${Upcasts.Missing() is Int?}")
            Print("${Upcasts.MissingPawn() as Piece?} ${Upcasts.Missing() as? String} ${Upcasts.Missing() as Int?} ${Upcasts.MissingPawn() as? Pawn == null}")
        }
        """, "true false true\nnull null null true\n", WithLibrary);
}

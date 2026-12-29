using System.Globalization;
using System.Reflection;
using Silk.Compiler.Diagnostics;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

public sealed class DefaultArgumentTests
{
    [Fact]
    public async Task OmittedTrailingArgument_TakesItsDefault()
    {
        await AssertRunsAsync("""
            func Greet(name: String, greeting: String = "Hello"): String = "$greeting, $name!"

            func Main() {
                Print(Greet("Alice"))
                Print(Greet("Bob", greeting: "Hi"))
            }
            """, """
            Hello, Alice!
            Hi, Bob!

            """);
    }

    [Fact]
    public async Task Defaults_AreEvaluatedPerCall_LeftToRight_AfterThePassedArguments()
    {
        await AssertRunsAsync("""
            func Tag(text: String): String {
                Print("eval $text")
                return text
            }

            func Show(a: String, b: String = Tag("b"), c: String = Tag("c")): String = "$a $b $c"

            func Main() {
                Print(Show(Tag("a")))
                Print(Show(Tag("x"), Tag("y")))
                Print(Show(Tag("a")))
            }
            """, """
            eval a
            eval b
            eval c
            a b c
            eval x
            eval y
            eval c
            x y c
            eval a
            eval b
            eval c
            a b c

            """);
    }

    [Fact]
    public async Task DefaultsOfEveryPrimitiveType_RunThroughTheStub()
    {
        await AssertRunsAsync("""
            func F(
                a: Int = -1, b: Long = 2L, c: Double = 0.5, d: Bool = true, e: Char = 'z', f: UInt8 = 255,
                g: Float = 1.5f, h: String = "s", i: Int8 = -8, j: Int16 = -16, k: UInt16 = 16, l: UInt32 = 32,
                m: UInt64 = 64
            ): String = "$a $b $c $d $e $f $g $h $i $j $k $l $m"

            func Main() {
                Print(F())
                Print(F(7))
            }
            """, """
            -1 2 0.5 true z 255 1.5 s -8 -16 16 32 64
            7 2 0.5 true z 255 1.5 s -8 -16 16 32 64

            """);
    }

    [Fact]
    public async Task DefaultPastThe32ndParameter_UsesTheSecondMask()
    {
        var parameters = string.Join(", ", Enumerable.Range(0, 34).Select(i => $"p{i}: Int = {i}"));
        await AssertRunsAsync($$"""
            func F({{parameters}}): Int = p0 + p31 + p32 + p33

            func Main() {
                Print(F())
                Print(F(100))
                Print(F({{string.Join(", ", Enumerable.Range(0, 33).Select(i => i * 1000))}}))
            }
            """, """
            96
            196
            63033

            """);
    }

    [Fact]
    public async Task DefaultsThatNeedLoweringAndLocals_RunThroughTheStub()
    {
        await AssertRunsAsync("""
            func Yes(): Bool = true

            func Pick(label: String, n: Int = when { Yes() -> 1; else -> 2 }, m: Int = if Yes() { let y = 3; y * 10 } else { 4 }, s: String = "n${1 + 1}"): String
                = "$label $n $m $s"

            func Main() {
                Print(Pick("a"))
                Print(Pick("b", 5))
            }
            """, """
            a 1 30 n2
            b 5 30 n2

            """);
    }

    [Fact]
    public void LiteralDefaults_AreOptionalWithTheirValue_AsCSharpSeesThem()
    {
        WithLoadedProgram("""
            public func F(
                a: Int = -1, b: Long = 2L, c: Double = 0.5, d: Bool = true, e: Char = 'z', f: UInt8 = 255,
                g: Float = 1.5f, h: String = "s", i: Int8 = -8, j: Int16 = -16, k: UInt16 = 16, l: UInt32 = 32,
                m: UInt64 = 64, n: Double = 2, o: Double = -0.5, p: Long = 'a'
            ): String = "$a $b $c $d $e $f $g $h $i $j $k $l $m $n $o $p"

            func Main() { }
            """, program =>
        {
            var parameters = Method(program, "F").GetParameters();

            Assert.Equal(
                ["a", "b", "c", "d", "e", "f", "g", "h", "i", "j", "k", "l", "m", "n", "o", "p"],
                parameters.Select(static parameter => parameter.Name));
            Assert.All(parameters, static parameter =>
            {
                Assert.True(parameter.IsOptional);
                Assert.True(parameter.HasDefaultValue);
            });
            Assert.Equal(
                [-1, 2L, 0.5, true, 'z', (byte)255, 1.5f, "s", (sbyte)-8, (short)-16, (ushort)16, 32u, 64ul, 2.0, -0.5, 97L],
                parameters.Select(static parameter => parameter.DefaultValue));
        });
    }

    [Fact]
    public void OmittedLiteralDefaults_AreFilledInByTheCaller_FromMetadata()
    {
        WithLoadedProgram("""
            public func Greet(name: String, greeting: String = "Hello", times: Int = 2): String = "$greeting, $name! x$times"
            func Main() { }
            """, program =>
        {
            var greet = Method(program, "Greet");

            // Type.Missing asks reflection to pass the parameter's metadata default, as C# does at compile time.
            Assert.Equal("Hello, Alice! x2", greet.Invoke(null, ["Alice", Type.Missing, Type.Missing]));
            Assert.Equal("Hi, Bob! x2", greet.Invoke(null, ["Bob", "Hi", Type.Missing]));
        });
    }

    [Fact]
    public void DefaultStubParameters_AreRequired_EvenWhereTheFunctionHasALiteralDefault()
    {
        WithLoadedProgram("""
            public func Greet(name: String, greeting: String = "Hello"): String = "$greeting, $name!"
            func Main() { }
            """, program =>
        {
            var parameters = Method(program, "Greet$default").GetParameters();

            Assert.Equal(["name", "greeting", "$mask0"], parameters.Select(static parameter => parameter.Name));
            Assert.All(parameters, static parameter =>
            {
                Assert.False(parameter.IsOptional);
                Assert.False(parameter.HasDefaultValue);
            });
        });
    }

    [Fact]
    public void NonLiteralDefaults_AreRequiredInCSharp()
    {
        WithLoadedProgram("""
            func Two(): Int = 2
            public func F(a: Int, b: Int = 1 + 2, c: Int = Two(), d: String = "n${1}",
                e: String = "" + "q", f: String = "" + "", g: String = "${""}s", h: String = "${"r"}",
                i: Int = throw ArgumentException("i"), j: Int = try { 7 } catch { 7 }, k: String? = try { null } finally { },
                l: Any = 1, m: IComparable = "a"): Int = a
            func Main() { }
            """, program => Assert.All(Method(program, "F").GetParameters(), static parameter =>
            {
                Assert.False(parameter.IsOptional);
                Assert.False(parameter.HasDefaultValue);
            }));
    }

    [Fact]
    public async Task ConcatenationDefaults_AreComputedWhenOmitted()
    {
        await AssertRunsAsync("""
            func F(a: Int, e: String = "" + "q", f: String = "" + "", g: String = "${""}s", h: String = "${"r"}"): String =
                "$a<$e|$f|$g|$h>"

            func Main() {
                Print(F(1))
            }
            """, "1<q||s|r>\n");
    }

    [Fact]
    public async Task NamedArguments_SkipDefaultedParameters_AnywhereInTheList()
    {
        await AssertRunsAsync("""
            func Format(value: Int, prefix: String = "<", suffix: String = ">", pad: Int = 0): String =
                "$prefix$value/$pad$suffix"

            func Main() {
                Print(Format(42, pad: 4))
                Print(Format(42, pad: 4, suffix: "px"))
                Print(Format(42, suffix: "px", pad: 4))
                Print(Format(pad: 4, value: 42))
                Print(Format(42, prefix: "#", pad: 1))
            }
            """, """
            <42/4>
            <42/4px
            <42/4px
            <42/4>
            #42/1>

            """);
    }

    [Fact]
    public async Task ReorderedArgumentsSkippingDefaults_RunInSourceOrder_ThenTheSkippedDefaults()
    {
        await AssertRunsAsync("""
            func Tag(text: String): String {
                Print("eval $text")
                return text
            }

            func Show(a: String, b: String = Tag("default b"), c: String = Tag("default c"), d: String = Tag("default d")): String =
                "$a $b $c $d"

            func Main() {
                Print(Show(d: Tag("d"), a: Tag("a")))
                Print(Show(c: Tag("c"), a: Tag("a"), d: Tag("d")))
                Print(Show(Tag("a"), c: Tag("c")))
            }
            """, """
            eval d
            eval a
            eval default b
            eval default c
            a default b default c d
            eval c
            eval a
            eval d
            eval default b
            a default b c d
            eval a
            eval c
            eval default b
            eval default d
            a default b c default d

            """);
    }

    [Fact]
    public async Task ArgumentThatReturns_NextToASkippedParameter_StopsTheCall()
    {
        await AssertRunsAsync("""
            func F(a: Int, b: String = "b", c: Int = 3, d: String = "d"): String = "$a $b $c $d"

            func Before(): String {
                return F(c: return "before", a: 1)
            }

            func After(): String {
                return F(1, c: return "after")
            }

            func Between(): String {
                return F(d: "x", a: return "between")
            }

            func Main() {
                Print(Before())
                Print(After())
                Print(Between())
                Print(F(c: 5, a: 1))
            }
            """, """
            before
            after
            between
            1 b 5 d

            """);
    }

    [Fact]
    public async Task SkippedParameterPastThe32nd_TakesItsDefault()
    {
        var parameters = string.Join(", ", Enumerable.Range(0, 34).Select(i => $"p{i}: Int = {i}"));
        await AssertRunsAsync($$"""
            func F({{parameters}}): String = "$p0 $p31 $p32 $p33"

            func Main() {
                Print(F(p32: 100, p0: 7))
            }
            """, """
            7 31 100 33

            """);
    }

    [Fact]
    public void SkippingDefaults_WithoutAnArgumentForARequiredParameter_ProducesNoAssembly()
    {
        var (diagnostics, source) = CompileWithErrors("""
            func Format(value: Int, prefix: String = "", pad: Int = 0): String = "$prefix$value"
            func Main() {
                Print(Format(pad: 4))
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.MissingArgument, diagnostic.Descriptor);
        Assert.Equal("No argument for parameter 'value' of 'Format'", diagnostic.Message);
        Assert.Equal((3, 24), source.GetLineAndColumn(diagnostic.Span.Start));
    }

    [Fact]
    public void DefaultOfTheWrongType_ProducesNoAssembly()
    {
        var (diagnostics, source) = CompileWithErrors("""
            func Greet(name: String, greeting: String = 1): String = "$greeting, $name!"
            func Main() {
                Print(Greet("Bob"))
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.DefaultValueTypeMismatch, diagnostic.Descriptor);
        Assert.Equal((1, 45), source.GetLineAndColumn(diagnostic.Span.Start));
    }

    [Fact]
    public async Task DefaultReferringToAnEarlierParameter_UsesThatParametersValue()
    {
        await AssertRunsAsync("""
            func Box(width: Int, height: Int = width): Int = width * height

            func Main() {
                Print(Box(3))
                Print(Box(3, 4))
                Print(Box(height: 5, width: 2))
            }
            """, """
            9
            12
            10

            """);
    }

    [Fact]
    public async Task DefaultDependingOnAnotherDefault_UsesTheResolvedValue()
    {
        await AssertRunsAsync("""
            func Range(start: Int, end: Int = start + 10, step: Int = (end - start) / 5): String = "$start..$end by $step"

            func Main() {
                Print(Range(0))
                Print(Range(0, 20))
                Print(Range(0, step: 1))
                Print(Range(5, 15, 2))
            }
            """, """
            0..10 by 2
            0..20 by 4
            0..10 by 1
            5..15 by 2

            """);
    }

    [Fact]
    public async Task OverloadsWithDefaultsReferringToEarlierParameters_EachUseTheirOwnDefault()
    {
        await AssertRunsAsync("""
            func F(a: Int, b: Int = a * 2): Int = a + b
            func F(a: String, b: String = a + "!"): String = a + b

            func Main() {
                Print(F(3))
                Print(F("x"))
            }
            """, """
            9
            xx!

            """);
    }

    [Fact]
    public void DefaultReferringToALaterParameter_ProducesNoAssembly()
    {
        var (diagnostics, source) = CompileWithErrors("""
            func Box(width: Int = height, height: Int): Int = width * height
            func Main() {
                Print(Box(height: 2))
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.DefaultRefersToLaterParameter, diagnostic.Descriptor);
        Assert.Equal("The default value of 'width' can refer only to parameters declared before it, not to 'height'", diagnostic.Message);
        Assert.Equal((1, 23), source.GetLineAndColumn(diagnostic.Span.Start));
    }

    /// <summary>
    /// A parameter whose default is <c>null</c>, or a literal for a nullable primitive type, is optional for .NET callers in every
    /// function, with the constant that C# writes (rule 10.5.1). One with any other default is not.
    /// </summary>
    [Fact]
    public void NullAndLiteralsForNullablePrimitives_AreOptionalInMetadata() => WithLoadedProgram(
        """
        public struct Place(let X: Int? = null)
        public interface Shows { func Show(a: String? = null, at: Place? = null): String }
        public open class Base(let Name: String? = null, let Size: Long? = 3) {
            open func F(a: Int? = null, b: Double? = 1.5f, c: Any? = null) = 1
        }
        public class Derived(n: Int?, text: String? = n?.ToString()) : Base(text), Shows {
            override func F(a: Int?, b: Double?, c: Any?) = 2
            override func Show(a: String?, at: Place?) = "shown"
        }
        public func F(a: String? = null, b: String? = "b", c: Int? = null, d: Int? = -5, e: UInt8? = 200, f: Char? = 'x', g: Bool? = true, h: Place? = null, i: DayOfWeek? = null) { }
        public func G(a: String?, b: Int = a?.Length ?? 0, c: String? = a, d: Any? = 5, e: Int? = 1 + 1, f: String? = null as String?, g: Int? = 5 as Int?) { }
        func Main() { }
        """,
        static program =>
        {
            Assert.Equal("a = null, b = b, c = null, d = -5, e = 200, f = x, g = True, h = null, i = null", Describe(Method(program, "F")));
            Assert.Equal("a, b, c, d, e, f, g", Describe(Method(program, "G")));
            Assert.IsType<byte>(Method(program, "F").GetParameters()[4].DefaultValue);

            Assert.Equal("a = null, at = null", Describe(Type("Shows").GetMethod("Show")!));
            Assert.Equal("a = null, at = null", Describe(Type("Derived").GetMethod("Show")!));
            Assert.Equal("a = null, b = 1.5, c = null", Describe(Type("Base").GetMethod("F")!));
            Assert.Equal("a = null, b = 1.5, c = null", Describe(Type("Derived").GetMethod("F")!));
            Assert.Equal("n, text", Describe(Assert.Single(Type("Derived").GetConstructors())));
            Assert.Equal(["Name = null, Size = 3", ""], Type("Base").GetConstructors().Select(Describe));
            Assert.Equal(3L, Type("Base").GetProperty("Size")!.GetValue(Activator.CreateInstance(Type("Base"))));

            Type Type(string name) => program.Assembly.GetType(name, throwOnError: true)!;

            static string Describe(MethodBase method) => string.Join(", ", method.GetParameters().Select(static parameter =>
            {
                Assert.Equal(parameter.IsOptional, parameter.HasDefaultValue);
                return parameter.IsOptional ? string.Create(CultureInfo.InvariantCulture, $"{parameter.Name} = {parameter.DefaultValue ?? "null"}") : parameter.Name;
            }));
        });

    private static MethodInfo Method(Type program, string name)
        => program.GetMethod(name, BindingFlags.Public | BindingFlags.Static)
            ?? throw new InvalidOperationException($"No method '{name}'.");

    [Fact]
    public async Task DefaultOfAParameterNamedLikeItsType_UsesTheType()
        => await AssertRunsAsync("""
            import System.Text
            class Log(let Encoding: Encoding = Encoding.UTF8)
            func Main() { Print(Log().Encoding.WebName) }
            """, "utf-8\n");

    [Fact]
    public void DefaultOfAParameterNamedLikeItsUnknownType_IsNotReported()
        => AssertDiagnostics(
            """
            class Log(let Encoding: Encoding = Encoding.UTF8)
            func Main() { }
            """,
            "SILK2014 1:25: The type 'Encoding' could not be found");
}

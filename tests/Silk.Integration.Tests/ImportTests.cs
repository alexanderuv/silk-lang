using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Imports of types and namespaces, the namespace of the file, and the levels in which a
/// simple type name is looked up (rules 4.2.1, 4.3 to 4.3.4 and 6.26.2).
/// </summary>
public sealed class ImportTests
{
    private static Task AssertRunsWithLibraryAsync(string source, string expectedOutput)
        => AssertRunsAsync(source, expectedOutput, WithLibrary);

    /// <summary>
    /// Asserts that <paramref name="imports"/>, written on the first line, and a <c>Main</c> of
    /// <paramref name="statement"/> on the third have exactly the errors <paramref name="expected"/>.
    /// </summary>
    private static void AssertErrors(string imports, string statement, params string[] expected)
        => AssertDiagnostics(WithLibrary, $"{imports}\nfunc Main() {{\n{statement}\n}}", expected);

    [Fact]
    public Task ImportedType_IsNamedInTypesAndExpressions() => AssertRunsAsync("""
        import System.Text.StringBuilder
        func Join(target: StringBuilder, text: String = "!"): StringBuilder = target.Append(text)
        func Main() {
            let sb: StringBuilder = StringBuilder("a")
            Print(Join(sb).ToString())
        }
        """, "a!\n");

    [Fact]
    public void ImportedType_BringsNoOtherTypeOfItsNamespace() => AssertErrors(
        "import System.Text.StringBuilder", "Rune('a')",
        "SILK2002 3:1: The function 'Rune' does not exist");

    [Fact]
    public Task ImportedNestedType_IsNamedByItsSimpleName() => AssertRunsWithLibraryAsync("""
        import System.Environment.SpecialFolder
        import Lib.Item.Part as Piece
        func Same(folder: SpecialFolder): SpecialFolder = folder
        func Main() { Print(Piece().Describe()) }
        """, "Lib.Item.Part\n");

    [Theory]
    [InlineData("import System.Collections.Generic.List", "let x: List<Int>", 8)]
    [InlineData("import System.Collections.Generic.List", "List()", 1)]
    [InlineData("import System.Collections.Generic.List as L", "let x: L", 8)]
    [InlineData("import System.Collections.Generic", "let x: List", 8)]
    [InlineData("import Lib.Pair.Side", "let x: Side", 8)]
    [InlineData("import Lib.Pair", "let x: Pair.Side", 8)]
    [InlineData("import Lib.Pair.Side", "Side()", 1)]
    public void ImportedGenericType_IsAnErrorOnlyWhereItIsUsed(string import, string statement, int column)
    {
        AssertErrors(import, statement, $"SILK2015 3:{column}: A generic type is not yet supported by the compiler");
        _ = CompileToBytes($"{import}\nfunc Main() {{ }}", options: WithLibrary);
    }

    [Fact]
    public Task TypeThatIsAlsoGeneric_IsFoundWithoutTypeArguments() => AssertRunsWithLibraryAsync("""
        import Lib.Pair
        import Other
        import System.Collections.Generic
        func Main() {
            Print(Pair().Describe())
            // Neither Version<T> of Other nor Comparer<T> is meant, but Version of System.
            Print(Version(1, 2).ToString())
        }
        """, "Pair\n1.2\n");

    [Fact]
    public Task Alias_NamesTheTypeInsteadOfItsOwnName() => AssertRunsAsync("""
        import System.Text.StringBuilder as SB
        import System.Int32 as Number
        import System.Collections.Generic.List as `object`
        func Main() {
            let sb: SB = SB("a")
            let n: Number = 1
            Print(sb.Append(n).ToString())
            Print(Number.Parse("2"))
        }
        """, "a1\n2\n");

    [Fact]
    public void Alias_LeavesTheTypesOwnNameUndefined() => AssertErrors(
        "import System.Text.StringBuilder as SB", "StringBuilder()\nlet x: StringBuilder\nSB().Nope()",
        "SILK2002 3:1: The function 'StringBuilder' does not exist",
        "SILK2014 4:8: The type 'StringBuilder' could not be found",
        "SILK2065 5:6: The type 'StringBuilder' has no member named 'Nope'");

    [Fact]
    public Task ImportedNamespace_BringsTheTypesDeclaredDirectlyInIt() => AssertRunsAsync("""
        import System.Text
        func Main() {
            Print(StringBuilder("a").ToString())
            Print(Rune.IsDigit(Rune('1')))
        }
        """, "a\ntrue\n");

    [Fact]
    public void ImportedNamespace_BringsNoTypesOfNamespacesInIt() => AssertErrors(
        "import System.Text", "JsonSerializer.Nope()\nJson.JsonSerializer.Nope()\nlet x: Json.JsonSerializer",
        "SILK2001 3:1: The name 'JsonSerializer' does not exist in the current context",
        "SILK2001 4:1: The name 'Json' does not exist in the current context",
        "SILK2014 5:8: The type 'Json.JsonSerializer' could not be found");

    [Fact]
    public void PartialName_IsNotResolvedThroughAnImport() => AssertErrors(
        "import System", "Text.StringBuilder()\nlet x: Text.StringBuilder",
        "SILK2001 3:1: The name 'Text' does not exist in the current context",
        "SILK2014 4:8: The type 'Text.StringBuilder' could not be found");

    [Theory]
    [InlineData("import No.Such.Thing", "1:8", "No.Such.Thing", "No")]
    [InlineData("import System.Txt.Json", "1:15", "System.Txt.Json", "System.Txt")]
    [InlineData("import System.Text.StringBuider as SB", "1:20", "System.Text.StringBuider", "System.Text.StringBuider")]
    [InlineData("import StringBuilder", "1:8", "StringBuilder", "StringBuilder")]
    [InlineData("import Int", "1:8", "Int", "Int")]
    [InlineData("import System.Text.StringBuilder.Nope", "1:34", "System.Text.StringBuilder.Nope", "System.Text.StringBuilder.Nope")]
    [InlineData("import System.Math.Nope.More", "1:20", "System.Math.Nope.More", "System.Math.Nope")]
    [InlineData("import System.Math.Max.More", "1:24", "System.Math.Max.More", "System.Math.Max.More")]
    [InlineData("import system.text", "1:8", "system.text", "system")]
    public void UnknownImport_IsAnErrorAtTheFirstPartThatDoesNotExist(string import, string position, string name, string part)
        => AssertErrors(import, "", $"SILK2079 {position}: Cannot import '{name}': '{part}' does not exist");

    [Theory]
    [InlineData("import System.Math.Max", "1:20", "System.Math.Max", "Math")]
    [InlineData("import System.Math.PI", "1:20", "System.Math.PI", "Math")]
    [InlineData("import System.Int32.Parse as P", "1:21", "System.Int32.Parse", "Int")]
    [InlineData("import System.Shape.Secret", "1:21", "System.Shape.Secret", "Shape")]
    public void ImportOfAMember_IsAnError(string import, string position, string name, string type)
        => AssertErrors(import, "", $"SILK2080 {position}: Cannot import '{name}': it is a member of the type '{type}', and only types and namespaces can be imported");

    [Theory]
    [InlineData("import Lib.Secret", "1:12", "Secret", "internal")]
    [InlineData("import Lib.Concealed.Secret", "1:22", "Secret", "internal")]
    [InlineData("import Lib.Secret.Nope", "1:12", "Secret", "internal")]
    [InlineData("import Lib.Pair.Hidden", "1:17", "Hidden", "protected")]
    public void ImportOfATypeThatIsNotPublic_IsAnError(string import, string position, string name, string visibility)
        => AssertErrors(import, "", $"SILK2066 {position}: '{name}' is {visibility} and cannot be used here");

    [Theory]
    [InlineData("import Lib", "Secret()", 1)]
    [InlineData("import Lib", "let s: Secret", 8)]
    [InlineData("import Lib", "let s = Secret", 9)]
    [InlineData("import Lib", "Secret.Make()", 1)]
    [InlineData("import Lib", "Print(Secret.Level)", 7)]
    [InlineData("import Lib", "Secret = 1", 1)]
    [InlineData("import Lib", "let s: Secret.Part", 8)]
    [InlineData("namespace Lib", "Secret()", 1)]
    [InlineData("namespace Lib.Concealed", "let s: Secret", 8)]
    [InlineData("", "Lib.Secret()", 5)]
    [InlineData("", "let s: Lib.Secret", 12)]
    [InlineData("", "let s = Lib.Secret", 13)]
    [InlineData("", "Lib.Secret.Make()", 5)]
    [InlineData("", "let s: Lib.Secret.Part", 12)]
    [InlineData("", "Lib.Concealed.Secret()", 15)]
    [InlineData("", "let s: Lib.Concealed.Secret", 22)]
    [InlineData("", "let s = Lib.Concealed.Secret.Level", 23)]
    [InlineData("", "AllHidden.Deep.Secret.Make()", 16)]
    [InlineData("", "let s: AllHidden.Deep.Secret", 23)]
    public void UseOfATypeThatIsNotPublic_IsAnErrorAtItsName(string imports, string statement, int column)
        => AssertErrors(imports, statement, $"SILK2066 3:{column}: 'Secret' is internal and cannot be used here");

    [Theory]
    [InlineData("let x: Shape.Hidden", 14)]
    [InlineData("let x: Shape.Hidden.Part", 14)]
    [InlineData("let x: System.Shape.Hidden.Part.Nested", 21)]
    [InlineData("Shape.Hidden.Part()", 7)]
    public void UseOfANestedTypeThatIsNotPublic_IsAnErrorAtItsName(string statement, int column)
        => AssertErrors("", statement, $"SILK2066 3:{column}: 'Hidden' is protected and cannot be used here");

    [Fact]
    public void TypeOfSystemThatIsNotPublic_IsAnErrorWithoutAnImport() => AssertErrors(
        "", "HiddenInSystem()",
        "SILK2066 3:1: 'HiddenInSystem' is internal and cannot be used here");

    [Theory]
    [InlineData("", "Secret()", "SILK2002 3:1: The function 'Secret' does not exist")] // Not imported
    [InlineData("", "let s: Secret", "SILK2014 3:8: The type 'Secret' could not be found")]
    [InlineData("", "Lib.Concealed.Nope()", "SILK2073 3:5: The namespace 'Lib' has no type named 'Concealed'")]
    [InlineData("", "let s: Lib.Concealed.Nope", "SILK2014 3:8: The type 'Lib.Concealed.Nope' could not be found")]
    [InlineData("", "let s: Lib.Item.Nope", "SILK2014 3:8: The type 'Lib.Item.Nope' could not be found")]
    [InlineData("", "AllHidden.Nope()", "SILK2001 3:1: The name 'AllHidden' does not exist in the current context")]
    [InlineData("", "AllHidden.Deep.Nope()", "SILK2001 3:1: The name 'AllHidden' does not exist in the current context")]
    [InlineData("", "let a = AllHidden.Deep", "SILK2001 3:9: The name 'AllHidden' does not exist in the current context")]
    [InlineData("", "Lib.Concealed.Nope.More = 1", "SILK2073 3:5: The namespace 'Lib' has no type named 'Concealed'")]
    [InlineData("", "let s: Lib.Pair.Side.Nope", "SILK2014 3:8: The type 'Lib.Pair.Side.Nope' could not be found")]
    [InlineData("", "let a = AllHidden", "SILK2001 3:9: The name 'AllHidden' does not exist in the current context")]
    public void NameThatNoTypeHas_IsNotBlamedOnATypeThatIsNotPublic(string imports, string statement, string expected)
        => AssertErrors(imports, statement, expected);

    [Fact]
    public void AliasOfANamespace_IsAnError() => AssertErrors(
        "import System.Text as T", "T.StringBuilder()",
        "SILK2081 1:23: The namespace 'System.Text' cannot have an alias; 'as' is only for types");

    [Fact]
    public void NameOfAFailedImport_CausesNoOtherError() => AssertDiagnostics("""
        import No.Such.Thing
        func Make(): Thing = Thing(1)
        func Take(thing: Thing.Part) { }
        func Main() {
            let thing = Make()
            thing.Call()
            Thing.Call().Other()
            Take(Thing)
        }
        """, "SILK2079 1:8: Cannot import 'No.Such.Thing': 'No' does not exist");

    [Theory]
    [InlineData("StringBuilder()")]
    [InlineData("StringBuilder(\"a\").Append(\"b\")")]
    [InlineData("StringBuilder(if true { \"a\" } else { \"b\" })")]
    [InlineData("StringBuilder(if true { \"a\" } else { 1 })")]
    [InlineData("StringBuilder(text: 1)")]
    [InlineData("let n: Int = StringBuilder(5)")]
    public void FunctionWithTheNameOfAFailedImport_IsNotBlamedForTheCallsItDoesNotFit(string call) => AssertErrors(
        "import System.Txt.StringBuilder; func StringBuilder(n: Int): Int = n", call,
        "SILK2079 1:15: Cannot import 'System.Txt.StringBuilder': 'System.Txt' does not exist");

    [Theory]
    [InlineData("F(\"a\")")]
    [InlineData("F(1, 2)")]
    [InlineData("F(if true { \"a\" } else { \"b\" })")]
    [InlineData("F(if true { \"a\" } else { 1 })")]
    public void OverloadsWithTheNameOfAFailedImport_AreNotBlamedForTheCallsTheyDoNotFit(string call) => AssertErrors(
        "import No.F; func F(n: Int): Int = n\nfunc F(b: Bool): Bool = b", call,
        "SILK2079 1:8: Cannot import 'No.F': 'No' does not exist");

    [Theory]
    [InlineData("let n: Int = Print(1)")]
    [InlineData("Print(1).X")]
    public void BuiltInFunctionWithTheNameOfAFailedImport_IsNotCalled(string call) => AssertErrors(
        "import No.Print", call,
        "SILK2079 1:8: Cannot import 'No.Print': 'No' does not exist");

    [Fact]
    public void AmbiguousOverloadsWithTheNameOfAFailedImport_AreReported() => AssertErrors(
        "import No.F; func F(a: Int, b: Double) { }\nfunc F(a: Double, b: Int) { }", "F(1, 1)",
        "SILK2079 1:8: Cannot import 'No.F': 'No' does not exist",
        "SILK2056 4:1: The call to 'F' is ambiguous between 2 overloads");

    [Fact]
    public void CallWithTheNameOfAFailedImport_StillReportsTheErrorsInItsArguments() => AssertErrors(
        "import System.Txt.StringBuilder; func StringBuilder(n: Int): Int = n", "StringBuilder(if true { nope } else { \"b\" })",
        "SILK2079 1:15: Cannot import 'System.Txt.StringBuilder': 'System.Txt' does not exist",
        "SILK2001 3:25: The name 'nope' does not exist in the current context");

    [Fact]
    public void FunctionWithTheNameOfAFailedImport_IsBoundForTheCallsItFits() => AssertErrors(
        "import System.Txt.StringBuilder; func StringBuilder(n: Int): Int = n", "let text: String = StringBuilder(5)",
        "SILK2079 1:15: Cannot import 'System.Txt.StringBuilder': 'System.Txt' does not exist",
        "SILK2009 3:20: Cannot convert type 'Int' to 'String'");

    [Theory]
    [InlineData("import Lib.Item; import Other.Item", "1:31", "Item", "Lib.Item")]
    [InlineData("import Lib.Item as X; import Lib.Pair as X", "1:42", "X", "Lib.Item")]
    [InlineData("import System.Version; import Lib.Version", "1:35", "Version", "System.Version")]
    [InlineData("import Lib.Item.Part; import Lib.Item as Part", "1:42", "Part", "Lib.Item.Part")]
    [InlineData("import System.Collections.Comparer; import System.Collections.Generic.Comparer", "1:71", "Comparer", "System.Collections.Comparer")]
    public void ImportsThatGiveOneNameToTwoTypes_AreAnErrorAtTheSecond(string imports, string position, string name, string type)
        => AssertErrors(imports, "",
            $"SILK2082 {position}: The name '{name}' is already imported for '{type}'; use 'as' to give one of them another name");

    [Fact]
    public Task ImportingTheSameTypeOrNamespaceTwice_IsAllowed() => AssertRunsWithLibraryAsync("""
        import Lib.Item
        import Lib
        import Lib.Item
        import Lib.Item as Thing
        import Lib
        import Other.Item as OtherItem
        func Main() {
            Print(Item(1).Describe())
            Print(Thing(2).Describe())
            Print(OtherItem("a").Describe())
        }
        """, "Lib.Item 1\nLib.Item 2\nOther.Item a\n");

    [Fact]
    public Task TypesOfSystem_ComeAfterThoseOfAnImportedNamespace() => AssertRunsWithLibraryAsync("""
        import Lib
        func Name(version: Version) = version.Describe()
        func Main() {
            Print(Name(Version()))
            Print(Version.Kind())
            Print(System.Version(1, 2).ToString())
        }
        """, "Lib.Version\nLib\n1.2\n");

    [Fact]
    public Task ImportedType_ComesBeforeABuiltInOne_ButNotForLiterals() => AssertRunsWithLibraryAsync("""
        import Lib.Int
        func Text(value: Int) = value.Text()
        func Double(value: Int32): System.Int32 = value * 2
        func Main() {
            Print(Text(Int("a")))
            let literal = 3
            Print(Double(literal))
        }
        """, "a\n6\n");

    [Fact]
    public Task ImportedNamespace_ComesAfterTheBuiltInTypes() => AssertRunsWithLibraryAsync("""
        import Lib
        import System
        func Main() {
            let n: Int = 3
            let same: Int32 = n
            let full: System.Int32 = same
            let text: System.String = "a"
            let short: String = text
            Print("$full $short")
        }
        """, "3 a\n");

    [Fact]
    public Task ImportedTypeNamedLikeABuiltInFunction_ComesBeforeIt_ForTheCallsItFits() => AssertRunsWithLibraryAsync("""
        import Lib.Print
        func Main() {
            Print("text")
            Console.WriteLine(Print(2).Value())
        }
        """, "text\n2\n");

    [Fact]
    public Task BuiltInFunction_ComesBeforeATypeOfAnImportedNamespace() => AssertRunsWithLibraryAsync("""
        import Lib
        func Main() { Print(2) }
        """, "2\n");

    [Theory]
    [InlineData("Item(1)", "3:1")]
    [InlineData("Item(1.5, 2)", "3:1")]
    [InlineData("let x: Item", "3:8")]
    [InlineData("let x: Item.Part", "3:8")]
    [InlineData("Item.ReferenceEquals(1, 2)", "3:1")]
    [InlineData("Item.Nope()", "3:1")]
    public void NameThatTwoImportedNamespacesHave_IsAnErrorWhereItIsUsed(string statement, string position) => AssertErrors(
        "import Lib; import Other", statement,
        $"SILK2083 {position}: The type name 'Item' is ambiguous between 'Lib.Item' and 'Other.Item'; write the full name");

    [Fact]
    public void AmbiguousNameAsAValue_IsStillAType() => AssertErrors(
        "import Lib; import Other", "let x = Item", "SILK2064 3:9: 'Item' is a type and cannot be used as a value");

    [Fact]
    public Task AmbiguousName_IsAvoidedByAFullNameOrAnImport() => AssertRunsWithLibraryAsync("""
        import Lib
        import Other
        func First(item: Lib.Item) = item.Describe()
        func Main() {
            Print(First(Lib.Item(1)))
            Print(Other.Item("a").Describe())
        }
        """, "Lib.Item 1\nOther.Item a\n");

    [Fact]
    public Task AmbiguousName_IsDecidedByATypeImport() => AssertRunsWithLibraryAsync("""
        import Lib
        import Other
        import Other.Item
        func Main() { Print(Item("a").Describe()) }
        """, "Other.Item a\n");

    [Fact]
    public Task FunctionNamedLikeATypeOfAnImport_TakesTheCallsItFits() => AssertRunsAsync("""
        import System.Text
        func StringBuilder(n: Int): Int = n
        func Main() {
            Print(StringBuilder(5))
            Print(StringBuilder().Append("a").ToString())
        }
        """, "5\na\n");

    [Theory]
    [InlineData("let Lib = 1; Item(1)", "3:14", "")]
    [InlineData("let Other = 1; Item.Nope()", "3:16", "")]
    [InlineData("let Lib = 1; let x: Item", "3:21", "; write the full name")]
    public void NameThatTwoImportedNamespacesHave_HasNoAdviceWhereAValueHidesTheFullName(string statement, string position, string advice) => AssertErrors(
        "import Lib; import Other", statement,
        $"SILK2083 {position}: The type name 'Item' is ambiguous between 'Lib.Item' and 'Other.Item'{advice}");

    [Fact]
    public Task FunctionNamedLikeAnAmbiguousType_TakesTheCallsItFits() => AssertRunsWithLibraryAsync("""
        import Lib
        import Other
        func Item(value: Bool) = "function"
        func Main() {
            Print(Item(true))
            Print(Item(if true { true } else { false }))
        }
        """, "function\nfunction\n");

    [Theory]
    [InlineData("Item(1)")]
    [InlineData("Item(1.5)")]
    [InlineData("Item(value: 1)")]
    [InlineData("Item(if true { 1 } else { 2 })")]
    public void CallThatNoFunctionNamedLikeAnAmbiguousTypeFits_IsAnError(string call) => AssertErrors(
        "import Lib; import Other; func Item(value: Bool) = 1", call,
        "SILK2083 3:1: The type name 'Item' is ambiguous between 'Lib.Item' and 'Other.Item'; write the full name");

    [Fact]
    public Task Variable_HidesAnImportedType_ExceptInACallOfItsName() => AssertRunsAsync("""
        import System.Text.Rune
        func Main() {
            let Rune = "abc"
            Print(Rune.ToUpper())
            Print(Rune('1').Value)
        }
        """, "ABC\n49\n");

    [Fact]
    public async Task Program_IsEmittedInTheNamespaceOfTheFile_AsWritten()
    {
        List<string> names = [];
        var result = await RunAsync("""
            namespace Com.example.`object`
            func Greet(name: String = "you") = "hi $name"
            func Main(): Int {
                Print(Greet())
                return 3
            }
            """, inspectAssembly: image =>
        {
            using var pe = new PEReader([.. image]);
            var reader = pe.GetMetadataReader();
            names.AddRange(reader.TypeDefinitions.Select(reader.GetTypeDefinition)
                .Select(type => $"{reader.GetString(type.Namespace)}.{reader.GetString(type.Name)}"));
        });

        Assert.Equal([".<Module>", "Com.example.object.Program"], names);
        Assert.Equal("hi you\n", result.Output);
        Assert.Equal(3, result.ExitCode);
    }

    [Fact]
    public Task TypeInTheNamespaceOfTheFile_NeedsNoImport_AndComesFirst() => AssertRunsWithLibraryAsync("""
        namespace Com.Example
        import System.Text.StringBuilder as Greeting
        func Main() {
            let greeting: Greeting = Greeting()
            Print(greeting.Text())
            Print(Com.Example.Greeting().Text())
        }
        """, "hello\nhello\n");

    [Fact]
    public Task TypeInTheNamespaceOfTheFile_ComesBeforeABuiltInOne() => AssertRunsWithLibraryAsync("""
        namespace Lib
        func Main() {
            Print(Int("a").Text())
            Print(Version().Describe())
        }
        """, "a\nLib.Version\n");

    [Fact]
    public void NamespacesAroundThatOfTheFile_AreNotSearched() => AssertDiagnostics(WithLibrary, """
        namespace Com.Example.Inner
        func Main() { Greeting() }
        """, "SILK2002 2:15: The function 'Greeting' does not exist");

    [Fact]
    public Task NamespaceOfTheFile_CanBeImported() => AssertRunsAsync("""
        namespace App.Tools
        import App.Tools
        import App
        func Main() { Print(1) }
        """, "1\n");

    [Fact]
    public Task EscapedNames_NameParametersMembersAndImports() => AssertRunsWithLibraryAsync("""
        import `System`.`Text`.StringBuilder as `class`
        import Lib.Keywords
        func _pad(`_text`: String) = _text.PadLeft(`totalWidth`: 3)
        func Main() {
            Print("a".PadLeft(`totalWidth`: 3) + "a".PadLeft(totalWidth: 3) + `_pad`("b"))
            Print(`class`("c").`ToString`())
            Print(Keywords.Show(`object`: 1))
            Print(Keywords.when() + Keywords.`when`())
        }
        """, "  a  a  b\nc\n1\n4\n");

    [Fact]
    public void KeywordAsAnArgumentName_NeedsBackticks() => AssertErrors(
        "import Lib.Keywords", "Print(Keywords.Show(object: 1))", "SILK1024 3:21: 'object' is a keyword; write '`object`' to use it as a name");

    [Fact]
    public Task MembersOfAnImportedType_AreReadAndAssigned() => AssertRunsWithLibraryAsync("""
        import System.Text.StringBuilder
        import System.Numerics
        import System.Traced as T
        import System.Traced.Level as Height
        import Lib.Settings as S
        import System.Int32 as Number
        import System.Constants as C
        func Size(sb: StringBuilder = StringBuilder("four"), limit: Int = Number.MaxValue): Int = sb.Length + limit - C.Int32
        func Main() {
            let sb = StringBuilder("hello")
            sb.Length -= 2
            Print(sb.Length--)
            Print(sb.ToString())
            var v = Vector2(1f, 2f)
            v.X = 5f
            Print(v.X + Vector2.One.Y)
            S.Level = 1
            S.Level++
            Print(S.Level)
            S.Place.X = 6
            S.Place.X += S.Place.X
            Print(S.Place.X)
            Print(Size() == Number.MaxValue - 999996)
            Print(T.Level.Low.ToString() + Height.High.ToString())
        }
        """, "3\nhe\n6\n2\n12\ntrue\nLowHigh\n");

    [Fact]
    public void Variable_HidesAnImportedTypeOfItsName() => AssertDiagnostics(WithLibrary, """
        import System.Fields as F
        func Main() {
            let F = "abc"
            Print(F.Length)
            Print(F.Origin.X)
        }
        """, "SILK2250 5:13: The type 'String' has no member named 'Origin'; 'F' is a value here, not a type");

    [Theory]
    [InlineData("import System.Text.StringBuilder as SB", "Print(SB.Length)", "SILK2067 3:10: 'SB.Length' is not static; use it through a value of type 'SB'")]
    [InlineData("import System.Traced as T", "T().Shared = 1", "SILK2072 3:5: 'Traced.Shared' is static; use it through the type 'Traced'")]
    [InlineData("import System.Text.Rune as R", "R('a').ReplacementChar = R('b')", "SILK2072 3:8: 'R.ReplacementChar' is static; use it through the type 'R'")]
    [InlineData("import System.Text.Rune as R", "let Char = R('a'); Char.IsLetter(Char)", "SILK2251 3:25: 'R.IsLetter' is static, and 'Char' is a value here, not a type")]
    [InlineData("import System.Int32 as Number", "Number.MaxValue = 1", "SILK2085 3:8: Cannot assign to 'Int.MaxValue' because it is a constant")]
    [InlineData("import System.Math as M", "Print(M.Max)", "SILK2084 3:9: 'Math.Max' is a method and must be called")]
    [InlineData("import System.Math as M", "M.PI()", "SILK2058 3:3: 'PI' is a constant of type 'Double' and cannot be called")]
    [InlineData("import System.Math as M", "M = 1", "SILK2064 3:1: 'M' is a type and cannot be used as a value")]
    [InlineData("import System.Math as M", "M++", "SILK2064 3:1: 'M' is a type and cannot be used as a value")]
    [InlineData("import System.Fields as F", "F.Origin.X = 1", "SILK2087 3:10: Cannot change 'X' because 'Origin' is a read-only field")]
    [InlineData("import System.Collections.Generic.Comparer as C", "Print(C.Default)", "SILK2068 3:9: 'Comparer.Default' needs generic types, which is not yet supported by the compiler")]
    public void MemberOfAnImportedType_HasTheSameErrors(string import, string statement, string expected)
        => AssertErrors(import, statement, expected);

    [Theory]
    [InlineData("Nope.X = 1")]
    [InlineData("Nope.X += 1")]
    [InlineData("Nope.X++")]
    [InlineData("Nope = 1")]
    [InlineData("Nope++")]
    [InlineData("Print(Nope.X)")]
    public void MemberOfAFailedImport_IsNotReportedAgain(string statement) => AssertErrors(
        "import System.Nope", statement, "SILK2079 1:15: Cannot import 'System.Nope': 'System.Nope' does not exist");
}

using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// .NET indexers: reading and assigning them, choosing one of several, and what cannot be done
/// with one.
/// </summary>
public sealed class IndexerTests
{
    /// <summary>
    /// Runs a <c>Main</c> of <paramref name="body"/>, whose first line is line 2, that can use the library.
    /// </summary>
    private static Task AssertBodyRunsAsync(string body, string expectedOutput)
        => AssertRunsAsync($"func Main() {{\n{body}\n}}", expectedOutput, WithLibrary);

    [Fact]
    public Task Indexer_IsReadAndAssigned() => AssertRunsAsync("""
        import System.Collections
        import System.Numerics
        import System.Text

        func Main() {
            Print("abc"[1])
            let sb = StringBuilder("abc")
            sb[0] = 'J'
            var i = 0
            let c = 'o'
            sb[i++] = c
            Print("$i ${sb.ToString()}")
            let table = Hashtable()
            table["a"] = 1
            table[2] = "b"
            Print("${table.Count} ${table.ContainsKey(2)}")
            let list = ArrayList()
            list.Add("x")
            list[0] = DayOfWeek.Friday
            Print(list.Contains(DayOfWeek.Friday))
            var v = Vector2(1f, 2f)
            v[0] += 3f
            Print(v[0] + v[1])
            Print(Matrix4x4.Identity[1, 1])
        }
        """, "b\n1 obc\n2 true\ntrue\n6\n1\n");

    [Fact]
    public Task Overload_IsChosenByTheArguments() => AssertBodyRunsAsync("""
        let grid = Grid()
        Print(grid[1, 2])
        Print(grid["n"])
        Print(grid[2])
        grid[true] = 7
        grid["a"] += "z"
        let mixed = OptionalIndexer()
        Print(mixed["abc", Arrays.Numbers()])
        """, "get 1,2\n12\n<n>\nlong 2\nset True = 7\nset a = <a>z\n6\n");

    [Fact]
    public Task CompoundAssignmentAndIncrement_EvaluateTheObjectAndTheArgumentsOnce() => AssertRunsAsync("""
        func T(name: String, value: Int): Int {
            Print(name)
            return value
        }
        func G(): Grid {
            Print("grid")
            return Grid()
        }
        func Main() {
            G()[T("a", 1), T("b", 2)] = T("v", 3)
            G()[T("a", 1), T("b", 2)] += T("v", 3)
            Print(G()[T("a", 1), T("b", 2)]--)
            var i = 0
            Print(++Grid()[i++, i++])
            Print(i)
        }
        """, """
        grid
        a
        b
        v
        set 1,2 = 3
        grid
        a
        b
        get 1,2
        v
        set 1,2 = 15
        grid
        a
        b
        get 1,2
        set 1,2 = 11
        12
        get 0,1
        set 0,1 = 2
        2
        2

        """, WithLibrary);

    [Fact]
    public Task Accessor_IsTheOneTheTypeInherits() => AssertBodyRunsAsync("""
        let rows = HalfRows()
        Print(rows[1])
        rows[1] = "a"
        Print(rows["n"])
        rows["n"] = "b"
        let names = "a b".Split(' ')
        Print(rows[names])
        rows[names] = "c"
        Print(rows[1, 2])
        rows[3] += "c"
        Print(RowMaker.Make()[4])
        Print(NamedIndexer()[4])
        """, "row 1\nderived 1 = a\nderived n\nbase n = b\nderived 2 names\nbase 2 names = c\nrows 1 2\nderived 3 = row 3c\n12\n8\n");

    [Fact]
    public Task IndexerOfAStruct_ChangesTheVariableThatHoldsIt() => AssertBodyRunsAsync("""
        var cells = Cells()
        cells[0] = 5
        cells[1] += 3
        cells[cells[1] - 3]++
        Print("${cells[0]} ${cells[1]}")
        let holder = SpotIndexer()
        holder.CellsField[0] = 1
        holder.CellsField[0] += 1
        Print(holder.CellsField[0])
        // The setter does not change the struct, so it may be one that cannot change.
        let segment = Segment(Arrays.Numbers())
        segment[0] = 9
        segment[1] += 1
        Print("${segment[0]} ${segment[1]}")
        """, "6 3\n2\n9 3\n");

    [Fact]
    public Task StructFromAnIndexer_IsACopy() => AssertBodyRunsAsync("""
        let spots = SpotIndexer()
        Print(spots[3].X)
        Print(spots[1].MoveTwice(1, 2))
        spots[4] = spots[5]
        """, "3\n13\nset 4 = 5\n");

    [Theory]
    [InlineData("Print(5[0])", "SILK2090 2:8: A value of type 'Int' cannot be indexed")]
    [InlineData("Guid()[1] = 2", "SILK2090 2:7: A value of type 'Guid' cannot be indexed")]
    [InlineData("NotIndexed()[1]++", "SILK2090 2:13: A value of type 'NotIndexed' cannot be indexed")]
    [InlineData("let a: Any = \"abc\"\nPrint(a[0])", "SILK2090 3:8: A value of type 'Any' cannot be indexed")]
    [InlineData("Print(Print(1)[0])", "SILK2016 2:7: An expression of type 'Unit' does not produce a value")]
    [InlineData("Print(String[0])", "SILK2064 2:7: 'String' is a type and cannot be used as a value")]
    // No getter or setter that a program can use.
    [InlineData("\"abc\"[0] = 'x'", "SILK2085 2:6: Cannot assign to 'String.subscript' because it has no setter")]
    [InlineData("Traced()[0] += 1", "SILK2085 2:9: Cannot assign to 'Traced.subscript' because it has no setter")]
    [InlineData("Restricted()[true] = 1", "SILK2085 2:13: Cannot assign to 'Restricted.subscript' because its setter is protected")]
    [InlineData("Restricted()['a']++", "SILK2085 2:13: Cannot assign to 'Restricted.subscript' because it can only be set while the object is created")]
    [InlineData("Print(Restricted()[0])", "SILK2086 2:19: Cannot read 'Restricted.subscript' because it has no getter")]
    [InlineData("Restricted()[0]++", "SILK2086 2:13: Cannot read 'Restricted.subscript' because it has no getter")]
    [InlineData("Restricted()[\"a\"] += 1", "SILK2086 2:13: Cannot read 'Restricted.subscript' because its getter is private")]
    // Arguments that do not fit.
    [InlineData("Print(\"abc\"[\"a\"])", "SILK2007 2:13: Argument for parameter 'index' of 'String.subscript': cannot convert type 'String' to 'Int'")]
    [InlineData("Print(\"abc\"[0, 1])", "SILK2006 2:16: Too many arguments for 'String.subscript': it takes 1")]
    [InlineData("Print(Restricted()[DayOfWeek.Monday])", "SILK2055 2:19: No overload of 'Restricted.subscript' accepts these arguments")]
    [InlineData("Print(OptionalIndexer()[\"abc\", 1])", "SILK2055 2:24: No overload of 'OptionalIndexer.subscript' accepts these arguments")]
    [InlineData("Print(\"abc\"[missing])", "SILK2001 2:13: The name 'missing' does not exist in the current context")]
    [InlineData("\"abc\"[missing] = 1", "SILK2001 2:7: The name 'missing' does not exist in the current context")]
    [InlineData("System.Text.StringBuilder()[0] = \"J\"", "SILK2009 2:34: Cannot convert type 'String' to 'Char'")]
    // What needs a later vertical.
    [InlineData("Print(RefIndexer()[0])", "SILK2068 2:19: 'RefIndexer.subscript' needs 'ref' returns, which is not yet supported by the compiler")]
    // Changes that would be lost.
    [InlineData("let c = Cells()\nc[0] = 5", "SILK2087 3:2: Cannot change 'subscript' because 'c' is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("SpotIndexer()[1].X = 2", "SILK2015 2:1: Changing a struct through a .NET indexer is not yet supported by the compiler")]
    [InlineData("SpotIndexer()[1].Y++", "SILK2015 2:1: Changing a struct through a .NET indexer is not yet supported by the compiler")]
    [InlineData("SpotIndexer()[\"a\"].X = 2", "SILK2087 2:20: Cannot change 'X' because 'subscript' has no setter")]
    [InlineData("SpotIndexer().Cells[0] = 1", "SILK2015 2:1: Changing a struct through a .NET property is not yet supported by the compiler")]
    public void IndexerThatCannotBeUsed_IsAnError(string statement, string expected)
        => AssertDiagnostics(WithLibrary, $"func Main() {{\n{statement}\n}}", expected);

    [Fact]
    public void ObsoleteIndexer_IsReportedOncePerUse() => AssertDiagnostics(WithLibrary, """
        func Main() {
            Print(Restricted()[1.5])
            Restricted()[1.5] += 1
            Print(5[0])
        }
        """,
        "SILK2076 2:23: 'subscript' is obsolete: Use another one.",
        "SILK2076 3:17: 'subscript' is obsolete: Use another one.",
        "SILK2090 4:12: A value of type 'Int' cannot be indexed");
}

using Silk.Compiler.Binding;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Tests that <see cref="UndoLog"/> takes back every change that is made in a run, and no other.
/// </summary>
public sealed class UndoLogTests
{
    [Fact]
    public void Run_TakesBackEveryKindOfChangeAndReturnsItsResult()
    {
        var log = new UndoLog();
        var map = new UndoLog.Map<string, int>(log);
        var sequence = new UndoLog.Sequence<int>(log);
        var set = new UndoLog.Set<int>(log);
        map.Set("replaced", 1);
        map.Set("removed", 2);
        sequence.Add(1);
        set.Add(1);

        var result = log.RunAndUndo(() =>
        {
            map.Set("replaced", 10);
            map.Set("replaced", 11);
            map.Remove("removed");
            map.Remove("missing");
            map.Set("added", 3);
            sequence.Add(2);
            sequence.Add(3);
            set.Add(1);
            set.Add(2);
            return (map.Count, Sequence: sequence.Values.Count, Set: set.Values.Count);
        });

        Assert.Equal((2, 3, 2), result);
        Assert.Equal(2, map.Count);
        Assert.Equal(1, map["replaced"]);
        Assert.Equal(2, map["removed"]);
        Assert.Equal([1], sequence.Values);
        Assert.Equal([1], set.Values);
    }

    [Fact]
    public void NestedRun_TakesBackOnlyItsOwnChanges()
    {
        var log = new UndoLog();
        var map = new UndoLog.Map<string, int>(log);

        log.RunAndUndo(() =>
        {
            map.Set("a", 1);
            log.RunAndUndo(() =>
            {
                map.Set("a", 2);
                map.Set("b", 3);
                return 0;
            });

            Assert.Equal([1], map.Values);
            return 0;
        });

        Assert.Empty(map.Values);
    }

    /// <summary>
    /// What is changed after a run is not taken back by the next one.
    /// </summary>
    [Fact]
    public void ChangeOutsideARun_Stays()
    {
        var log = new UndoLog();
        var set = new UndoLog.Set<string>(log);

        log.RunAndUndo(() => 0);
        set.Add("a");
        log.RunAndUndo(() => 0);

        Assert.True(set.Contains("a"));
    }
}

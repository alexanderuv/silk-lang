using System.Runtime.CompilerServices;

namespace System;

/// <summary>An interface with a member that others hide with a more specific one.</summary>
public interface IRecord
{
    /// <summary>Gets the key.</summary>
    object Id { get; }

    /// <summary>Uses the key.</summary>
    string Show() => $"row {Id}";
}

/// <summary>An interface that implements the member it hides with its own.</summary>
public interface IUserRecord : IRecord
{
    /// <summary>Gets the key.</summary>
    new int Id { get; }

    object IRecord.Id => Id;
}

/// <summary>An interface that does the same with another body.</summary>
public interface IOtherRecord : IRecord
{
    /// <summary>Gets the key.</summary>
    new int Id { get; }

    object IRecord.Id => $"other {Id}";
}

/// <summary>A class that has only the more specific member.</summary>
public class UserRecord : IUserRecord
{
    /// <inheritdoc/>
    public int Id => 3;
}

/// <summary>An interface with a property that can be set.</summary>
public interface ICell
{
    /// <summary>Gets or sets the value.</summary>
    object Value { get; set; }
}

/// <summary>An interface that implements both accessors of the property it hides.</summary>
public interface INumberCell : ICell
{
    /// <summary>Gets or sets the value.</summary>
    new int Value { get; set; }

    object ICell.Value { get => Value; set => Value = (int)value; }
}

/// <summary>An interface that takes the bodies of both accessors away again.</summary>
public interface IBareCell : INumberCell
{
    abstract object ICell.Value { get; set; }
}

/// <summary>An interface that hides the property with one that cannot be set.</summary>
public interface IFixedCell : ICell
{
    /// <summary>Gets the value.</summary>
    new object Value { get; }

    object ICell.Value { get => "body"; set { } }
}

/// <summary>An interface with a property of another type.</summary>
public interface INumbered
{
    /// <summary>Gets the value.</summary>
    int Value { get; }
}

/// <summary>An interface that implements both properties.</summary>
public interface INumberedCell : ICell, INumbered
{
    object ICell.Value { get => "body"; set { } }

    int INumbered.Value => 2;
}

/// <summary>An interface whose method returns a number.</summary>
public interface INumberSource
{
    /// <summary>Reads the number.</summary>
    int Read();
}

/// <summary>An interface whose method returns a text.</summary>
public interface ITextSource
{
    /// <summary>Reads the text.</summary>
    string Read();
}

/// <summary>Another interface whose method returns a text.</summary>
public interface INoteSource
{
    /// <summary>Reads the note.</summary>
    string Read();
}

/// <summary>An interface that implements two members whose types do not fit together.</summary>
public interface IMixedSource : INumberSource, ITextSource
{
    int INumberSource.Read() => 1;

    string ITextSource.Read() => "text";
}

/// <summary>A class that leaves both members to the interface.</summary>
public class MixedSource : IMixedSource;

/// <summary>An abstract class that does the same.</summary>
public abstract class AbstractMixedSource : IMixedSource;

/// <summary>An interface that implements two members of the same type.</summary>
public interface IWrittenSource : ITextSource, INoteSource
{
    string ITextSource.Read() => "text";

    string INoteSource.Read() => "note";
}

/// <summary>An interface that implements one member beside no other.</summary>
public interface INumberReader : INumberSource
{
    int INumberSource.Read() => 1;
}

/// <summary>An interface that implements only one of two members, and leaves the other without a body.</summary>
public interface IHalfSource : INumberSource, ITextSource
{
    int INumberSource.Read() => 1;

    abstract string ITextSource.Read();
}

/// <summary>An interface with a default that calls another member.</summary>
public interface IStepper
{
    /// <summary>Goes on.</summary>
    object Next(int by = 1);

    /// <summary>Shows the next value.</summary>
    string ShowNext() => $"{Next()}";
}

/// <summary>An interface that gives the inherited method another body.</summary>
public interface ILoudStepper : IStepper
{
    string IStepper.ShowNext() => $"{Next()}!";
}

/// <summary>An interface whose body for the inherited member calls the one that hides it.</summary>
public interface INumberStepper : IStepper
{
    /// <summary>Goes on.</summary>
    new int Next(int by);

    object IStepper.Next(int by) => Next(by);
}

/// <summary>An interface with members that may be null.</summary>
public interface IOptionalRecord
{
    /// <summary>Gets the key.</summary>
    object? Id { get; }

    /// <summary>Gets the name.</summary>
    string? Name { get; }
}

/// <summary>An interface that implements them with members that are never null.</summary>
public interface IFullRecord : IOptionalRecord
{
    /// <summary>Gets the key.</summary>
    new int Id { get; }

    /// <summary>Gets the name.</summary>
    new string Name { get; }

    object? IOptionalRecord.Id => Id;

    string? IOptionalRecord.Name => $"body {Name}";
}

/// <summary>An interface with a property.</summary>
public interface ISized
{
    /// <summary>Gets the size.</summary>
    int Size { get; }
}

/// <summary>An interface with a method of the same name.</summary>
public interface ISizer
{
    /// <summary>Gets the size.</summary>
    int Size();
}

/// <summary>An interface that implements only the property.</summary>
public interface ISizedSizer : ISized, ISizer
{
    int ISized.Size => 1;
}

/// <summary>An interface that implements only the method.</summary>
public interface ISizerOfSized : ISized, ISizer
{
    int ISizer.Size() => 2;
}

/// <summary>An interface that extends one with bodies for two members.</summary>
public interface IMixedReader : IMixedSource
{
    /// <summary>Reads both.</summary>
    string ReadBoth() => $"{((INumberSource)this).Read()} {((ITextSource)this).Read()}";
}

/// <summary>A class with the bodies of another interface.</summary>
public class MixedReader : IMixedReader;

/// <summary>An interface that gives only one of two members a body.</summary>
public interface ITextOfNote : ITextSource, INoteSource
{
    string ITextSource.Read() => "text";
}

/// <summary>An interface that implements a property and a method of the same name.</summary>
public interface ISizes : ISized, ISizer
{
    int ISized.Size => 1;

    int ISizer.Size() => 2;
}

/// <summary>An interface with an indexer.</summary>
public interface IBin
{
    /// <summary>Gets what is at a place.</summary>
    string this[int place] { get; }
}

/// <summary>Another interface with an indexer like it, which has another name in .NET.</summary>
public interface IDrawer
{
    /// <summary>Gets or sets what is at a place.</summary>
    [IndexerName("Content")]
    string this[int place] { get; set; }
}

/// <summary>An interface that implements both indexers.</summary>
public interface ICabinet : IBin, IDrawer
{
    string IBin.this[int place] => $"bin {place}";

    string IDrawer.this[int place]
    {
        get => $"drawer {place}";
        set => Console.WriteLine($"drawer {place} = {value}");
    }
}

/// <summary>An interface that implements only the first indexer.</summary>
public interface IDesk : IBin, IDrawer
{
    string IBin.this[int place] => $"desk {place}";
}

/// <summary>An interface that extends one with bodies for two indexers, and has one with other parameters.</summary>
public interface INamedCabinet : ICabinet
{
    /// <summary>Gets what has a name.</summary>
    string this[string name] => $"named {name}";
}

/// <summary>An interface that extends one with bodies for two indexers, and has one that others cannot use.</summary>
public interface ILockedCabinet : ICabinet
{
    /// <summary>Gets what has a name.</summary>
    protected string this[string name] => $"locked {name}";
}

/// <summary>An interface that implements an indexer beside no other like it.</summary>
public interface IRack : IBin
{
    string IBin.this[int place] => $"rack {place}";

    /// <summary>Gets what has a name.</summary>
    string this[string name] => $"named {name}";
}

/// <summary>An interface whose body for the inherited indexer is beside the one that hides it.</summary>
public interface IDeepBin : IBin
{
    /// <summary>Gets what is at a place.</summary>
    new string this[int place] => $"deep {place}";

    string IBin.this[int place] => $"front {place}";
}

/// <summary>A class with the bodies of the interface and an indexer for the member without one.</summary>
public class WorkDesk : IDesk
{
    private string _content = "nothing";

    string IDrawer.this[int place]
    {
        get => $"{_content} at {place}";
        set => _content = value;
    }
}

/// <summary>A class with the bodies of its interface.</summary>
public class Cabinet : INamedCabinet;

/// <summary>A class with the bodies of its interface.</summary>
public class Rack : IRack;

/// <summary>A class with the bodies of its interface.</summary>
public class DeepBin : IDeepBin;

/// <summary>An interface with a property that may be null and can be set.</summary>
public interface INote
{
    /// <summary>Gets or sets the text.</summary>
    string? Text { get => "note"; set { } }
}

/// <summary>An interface that gives the property another body.</summary>
public interface IRedNote : INote
{
    string? INote.Text { get => "red"; set { } }
}

/// <summary>An interface that gives the property yet another body.</summary>
public interface IBlueNote : INote
{
    string? INote.Text { get => "blue"; set { } }
}

/// <summary>An interface with a member like that of <see cref="IRecord"/>.</summary>
public interface IFiled
{
    /// <summary>Gets the key.</summary>
    object Id { get; }
}

/// <summary>An interface that implements both.</summary>
public interface IFiledRecord : IRecord, IFiled
{
    object IRecord.Id => "record";

    object IFiled.Id => "file";
}

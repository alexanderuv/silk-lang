using System.Collections;
using System.Runtime.CompilerServices;

namespace System;

/// <summary>A base class, some of whose members the derived ones override, hide or overload.</summary>
public class Speaker
{
    /// <summary>Is overloaded in a derived class.</summary>
    public string Say(string text) => $"Speaker {text}";

    /// <summary>Takes two arguments, unlike the overload in the derived class.</summary>
    public string Say(string text, int times) => $"Speaker {text} {times}";

    /// <summary>Is overridden in a derived class.</summary>
    public virtual string Tell(string text) => $"Speaker {text}";

    /// <summary>Is overridden in two derived classes, with other names for the parameter.</summary>
    public virtual string Rename(int first, int second = 1) => $"Speaker {first} {second}";

    /// <summary>Is hidden in a derived class.</summary>
    public string Hide(string text) => $"Speaker {text}";

    /// <summary>Is hidden by a static method in a derived class.</summary>
    public string HideByStatic(string text) => $"Speaker {text}";

    /// <summary>Is replaced by a new virtual method in a derived class.</summary>
    public virtual string Restart(string text) => $"Speaker {text}";

    /// <summary>Is overridden by a method that returns a more derived type.</summary>
    public virtual Speaker Self(string text) => this;

    /// <summary>Has an overload in a derived class that no program can use.</summary>
    public string Blocked(int value) => $"Speaker {value}";

    /// <summary>Has the parameters of one in a derived class that no program can use yet.</summary>
    public string Unusable(int value) => $"Speaker {value}";

    /// <summary>Is a method here and a property in a derived class.</summary>
    public string Volume(int value) => $"Speaker {value}";

    /// <summary>Has an overload in a derived class with a <c>ref</c> parameter.</summary>
    public string ByReference(int value) => $"Speaker {value}";

    /// <summary>Has an overload in a derived class with a <c>ref</c> parameter in place of the <c>in</c> one.</summary>
    public string ByReadOnlyReference(in int value) => $"Speaker {value}";

    /// <summary>Has an overload in a derived class with a type parameter.</summary>
    public string Generic(int value) => $"Speaker {value}";

    /// <summary>An indexer that a derived class overrides.</summary>
    public virtual string this[string key] => $"Speaker {key}";

    /// <summary>An indexer that a derived class hides.</summary>
    public string this[int key] => $"Speaker {key}";
}

/// <summary>A class that overloads, overrides and hides what it inherits.</summary>
public class Announcer : Speaker
{
    private static int s_value;

    /// <summary>Is chosen over a better match in the base class.</summary>
    public string Say(object value) => $"Announcer {value}";

    /// <summary>Counts at the level of <see cref="Speaker"/>.</summary>
    public override string Tell(string text) => $"Announcer {text}";

    /// <summary>Is chosen over the override in this class.</summary>
    public string Tell(object value) => $"Announcer any {value}";

    /// <inheritdoc/>
    public override string Rename(int one, int two = 2) => $"Announcer {one} {two}";

    /// <summary>Hides the one of the base class.</summary>
    public new string Hide(string text) => $"Announcer {text}";

    /// <summary>Hides one that is not static.</summary>
    public static new string HideByStatic(string text) => $"Announcer {text}";

    /// <summary>Hides one that it does not override.</summary>
    public new virtual string Restart(string text) => $"Announcer {text}";

    /// <inheritdoc/>
    public override Announcer Self(string text) => this;

    /// <summary>Is chosen over the override in this class.</summary>
    public string Self(object value) => $"Announcer {value}";

    /// <summary>Does not hide the one with an <c>Int</c>.</summary>
    public string Blocked<T>(T value) => $"Announcer {value}";

    /// <summary>Hides one that a program could use.</summary>
    public new ref int Unusable(int value)
    {
        s_value = value;
        return ref s_value;
    }

    /// <summary>Cannot be called, so it hides no method.</summary>
    public new int Volume => 11;

    /// <summary>Does not hide the one with a value.</summary>
    public string ByReference(ref int value) => $"Announcer {value}";

    /// <summary>Does not hide the one with a read-only reference.</summary>
    public string ByReadOnlyReference(ref int value) => $"Announcer {value}";

    /// <summary>Does not hide the one without type parameters.</summary>
    public string Generic<T>(int value) => $"Announcer {value}";

    /// <inheritdoc/>
    public override string this[string key] => $"Announcer {key}";

    /// <summary>Is chosen over the override in this class.</summary>
    public string this[object key] => $"Announcer any {key}";

    /// <summary>Hides the one of the base class.</summary>
    public new string this[int key] => $"Announcer {key}";
}

/// <summary>A class that overrides what its base class overrides or starts again.</summary>
public sealed class Host : Announcer
{
    /// <inheritdoc/>
    public override string Rename(int left, int right = 3) => $"Host {left} {right}";

    /// <summary>Counts at the level of <see cref="Announcer"/>.</summary>
    public override string Restart(string text) => $"Host {text}";

    /// <summary>Is chosen over the override in this class.</summary>
    public string Restart(object value) => $"Host any {value}";
}

/// <summary>A generic base class.</summary>
/// <typeparam name="T">The type of the argument.</typeparam>
public abstract class Reader<T>
{
    /// <summary>Is overridden for one type.</summary>
    public abstract string Read(T value);
}

/// <summary>A class that overrides a method of a generic one.</summary>
public sealed class TextReading : Reader<string>
{
    /// <summary>Counts at the level of the generic class.</summary>
    public override string Read(string value) => $"text {value}";

    /// <summary>Is chosen over the override.</summary>
    public string Read(object value) => $"any {value}";
}

/// <summary>An interface that others extend.</summary>
public interface ISource
{
    /// <summary>Is hidden in one of the interfaces that extend this one.</summary>
    string Open(string name);

    /// <summary>Is overloaded in the others.</summary>
    string Close(string name);
}

/// <summary>An interface that hides a member of the one it extends.</summary>
public interface IFileSource : ISource
{
    /// <summary>Hides the inherited one.</summary>
    new string Open(string name);
}

/// <summary>Another interface that extends the same one.</summary>
public interface INetSource : ISource
{
    /// <summary>Has the parameters of one in an interface that is not related.</summary>
    string Connect(string name);
}

/// <summary>An interface that is not related to <see cref="INetSource"/>.</summary>
public interface IPhone
{
    /// <summary>Has the parameters of one in <see cref="INetSource"/>.</summary>
    string Connect(string name);
}

/// <summary>An interface that extends all the others.</summary>
public interface IAnySource : IFileSource, INetSource, IPhone
{
    /// <summary>Is chosen over the inherited one.</summary>
    string Close(object value);
}

/// <summary>Makes a value known by its interface.</summary>
public static class Sources
{
    private sealed class Source : IAnySource
    {
        string ISource.Open(string name) => $"ISource {name}";

        string ISource.Close(string name) => $"ISource {name}";

        string IFileSource.Open(string name) => $"IFileSource {name}";

        string INetSource.Connect(string name) => $"INetSource {name}";

        string IPhone.Connect(string name) => $"IPhone {name}";

        string IAnySource.Close(object value) => $"IAnySource {value}";
    }

    /// <summary>Makes one.</summary>
    public static IAnySource Make() => new Source();
}

/// <summary>Methods and members that take read-only references.</summary>
public class ByReadOnlyReference
{
    /// <summary>A field that can be passed by reference.</summary>
    public int Field = 1;

    /// <summary>A static field that can be passed by reference.</summary>
    public static string Shared = "shared";

    /// <summary>A field that only a copy of can be passed.</summary>
    public readonly int Fixed = 3;

    /// <summary>A field that only a copy of can be passed, read in order.</summary>
    public volatile int Volatile = 4;

    /// <summary>A property, whose value is in no variable.</summary>
    public int Property => 5;

    /// <summary>Creates one.</summary>
    public ByReadOnlyReference()
    {
    }

    /// <summary>Returns no object, without saying so.</summary>
    public static ByReadOnlyReference Missing() => null!;

    /// <summary>Takes a reference in a constructor.</summary>
    public ByReadOnlyReference(in int value) => Field = value;

    /// <summary>Takes a number.</summary>
    public static string Number(in long value) => $"in {value}";

    /// <summary>Takes a number in a parameter for which C# wants a variable.</summary>
    public static string Variable(ref readonly int value) => $"ref readonly {value}";

    /// <summary>Takes an object.</summary>
    public static string Object(in object value) => $"in {value}";

    /// <summary>Takes a struct.</summary>
    public static int Sum(in Spot first, in Spot second) => first.X + second.X;

    /// <summary>Takes optional arguments.</summary>
    public static string Optional(in int value = 7, in Spot place = default) => $"{value} {place.X}";

    /// <summary>Takes a reference and a value.</summary>
    public static string Mixed(in int first, int second, in int third) => $"{first} {second} {third}";

    /// <summary>Reads the first argument after the second has run.</summary>
    public virtual string Pair(in int first, int second) => $"{first} {second}";

    /// <summary>Gets whether two arguments are the same variable.</summary>
    public static bool AreSame(in int first, in int second)
        => Unsafe.AreSame(ref Unsafe.AsRef(in first), ref Unsafe.AsRef(in second));

    /// <summary>Gets whether two arguments are the same variable.</summary>
    public static bool AreSameText(in string first, in string second)
        => Unsafe.AreSame(ref Unsafe.AsRef(in first), ref Unsafe.AsRef(in second));

    /// <summary>Changes the field and returns 0.</summary>
    public int Change() => 0 * ++Field;

    /// <summary>An indexer that takes a reference.</summary>
    public int this[in Spot place]
    {
        get => Field + place.X;
        set => Field = value * place.X;
    }

    /// <summary>One overload takes a value.</summary>
    public static string Tied(int value) => $"value {value}";

    /// <summary>The other takes a reference.</summary>
    public static string Tied(in int value) => $"reference {value}";
}

/// <summary>Has overloads that differ in whether a parameter is a value or a reference that is only read.</summary>
public class ValueOrReference
{
    /// <summary>Says which constructor ran.</summary>
    public string Created { get; }

    /// <summary>Takes a reference.</summary>
    public ValueOrReference(in double value) => Created = $"in {value}";

    /// <summary>Takes a value.</summary>
    public ValueOrReference(double value) => Created = $"value {value}";

    /// <summary>An indexer that takes a reference.</summary>
    public string this[in double index]
    {
        get => $"in {index}";
        set => Console.WriteLine($"in {index} = {value}");
    }

    /// <summary>An indexer that takes a value.</summary>
    public string this[double index]
    {
        get => $"value {index}";
        set => Console.WriteLine($"value {index} = {value}");
    }

    /// <summary>Takes a reference for which C# wants a variable.</summary>
    public static string Variable(ref readonly double value) => $"ref readonly {value}";

    /// <summary>Takes a value.</summary>
    public static string Variable(double value) => $"value {value}";

    /// <summary>Takes a reference and a value.</summary>
    public static string Opposite(in int first, int second) => $"in {first}, value {second}";

    /// <summary>Takes a value and a reference.</summary>
    public static string Opposite(int first, in int second) => $"value {first}, in {second}";

    /// <summary>Is more specific than the second for an <see cref="ArrayList"/>, but not than the third.</summary>
    public static string LastByValue(ICloneable first, ICollection second, in int third) => "first";

    /// <summary>Is more specific than the third.</summary>
    public static string LastByValue(ICollection first, IEnumerable second, in int third) => "second";

    /// <summary>The only one that takes a value.</summary>
    public static string LastByValue(IEnumerable first, ICloneable second, int third) => "third";

    /// <summary>The same, but this one takes a value.</summary>
    public static string FirstByValue(ICloneable first, ICollection second, int third) => "first";

    /// <summary>Is more specific than the third.</summary>
    public static string FirstByValue(ICollection first, IEnumerable second, in int third) => "second";

    /// <summary>Takes a reference.</summary>
    public static string FirstByValue(IEnumerable first, ICloneable second, in int third) => "third";

    /// <summary>Takes two references.</summary>
    public static string Several(in int first, in int second) => $"in {first}, in {second}";

    /// <summary>Takes a reference and a value.</summary>
    public static string Several(in int first, int second) => $"in {first}, value {second}";

    /// <summary>Takes a reference to a type that an <c>int</c> matches exactly.</summary>
    public static string Exact(in int value) => $"in int {value}";

    /// <summary>Takes a value of a type that an <c>int</c> converts to.</summary>
    public static string Exact(long value) => $"long {value}";

    /// <summary>Takes a reference, and has no other parameter.</summary>
    public static string Default(in int value) => $"in {value}";

    /// <summary>Takes a value, and has an optional parameter.</summary>
    public static string Default(int value, int other = 0) => $"value {value} {other}";

    /// <summary>Takes an optional reference.</summary>
    public static string Omitted(int value, in int other = 1) => $"{value}, in {other}";

    /// <summary>Takes an optional value.</summary>
    public static string Omitted(int value, int other = 2) => $"{value}, value {other}";

    /// <summary>Takes an optional value, and then an optional reference.</summary>
    public static string Named(int first = 1, in int second = 2) => $"{first}, in {second}";

    /// <summary>Takes two optional values.</summary>
    public static string Named(int first = 1, int second = 2) => $"{first}, value {second}";

    /// <summary>Takes a reference and an object of one interface.</summary>
    public static string Unrelated(in int value, IComparable other) => $"in {value} {other}";

    /// <summary>Takes a value and an object of an unrelated interface.</summary>
    public static string Unrelated(int value, IConvertible other) => $"value {value} {other}";
}

/// <summary>Declares members that take a reference.</summary>
public interface ITakesReference
{
    /// <summary>An indexer that takes a reference.</summary>
    string this[in double index] => $"in {index}";

    /// <summary>Takes a reference.</summary>
    string Take(in double value) => $"in {value}";
}

/// <summary>Declares members that take a value.</summary>
public interface ITakesValue
{
    /// <summary>An indexer that takes a value.</summary>
    string this[double index] => $"value {index}";

    /// <summary>Takes a value.</summary>
    string Take(double value) => $"value {value}";
}

/// <summary>Inherits both from unrelated interfaces.</summary>
public interface ITakesEither : ITakesReference, ITakesValue;

/// <summary>Has only the bodies of the interfaces.</summary>
public sealed class TakesEither : ITakesEither;

/// <summary>Names the parameters of a method in one order.</summary>
public interface IFirstByReference
{
    /// <summary>Takes a reference and a value.</summary>
    string Swapped(in int first = 1, int second = 2) => $"by reference {first} {second}";
}

/// <summary>Names the parameters of the same method in the other order.</summary>
public interface IFirstByValue
{
    /// <summary>Takes a reference and a value.</summary>
    string Swapped(in int second = 3, int first = 4) => $"by value {first} {second}";
}

/// <summary>Inherits both declarations.</summary>
public interface ISwappedNames : IFirstByReference, IFirstByValue;

/// <summary>Has only the bodies of the interfaces.</summary>
public sealed class SwappedNames : ISwappedNames;

/// <summary>Methods whose overloads differ in types of the same name.</summary>
public static class SameNames
{
    /// <summary>Takes an item of one namespace.</summary>
    public static string Take(Lib.Item item) => item.Describe();

    /// <summary>Takes an item of another namespace.</summary>
    public static string Take(Other.Item item) => item.Describe();

    /// <summary>Has parameters of types that are alone with their names.</summary>
    public static string Pick(string text, Lib.Item[] items) => $"{text} {items.Length}";

    /// <summary>Has a parameter whose elements have the name of others.</summary>
    public static string Pick(string text, Other.Item[] items) => $"{text} {items.Length}";

    /// <summary>Takes only one of the types.</summary>
    public static string TakeOne(Lib.Item item) => item.Describe();
}

/// <summary>A class with overloads that have optional arguments and arrays.</summary>
public class Filler
{
    /// <summary>Matches an <c>Int</c> less well than the other.</summary>
    public string Fill(long value) => $"long {value}";

    /// <summary>Matches an <c>Int</c> exactly, with a default.</summary>
    public string Fill(int value, int times = 2) => $"int {value} {times}";

    /// <summary>Is not chosen over a method of the derived class with a default.</summary>
    public string Level(int value) => $"Filler {value}";

    /// <summary>Differs from the other in what it says about null, and in the second parameter.</summary>
    public string Pick(string[] names, object other) => $"any {names.Length} {other}";

    /// <summary>Has the closer type for a text.</summary>
    public string Pick(string?[] names, string other) => $"text {names.Length} {other}";

    /// <summary>Is overridden by a method that says nothing about null.</summary>
    public virtual string Join(string?[] names, int from = 1) => $"Filler {names.Length} {from}";

    /// <summary>An indexer that is overridden by one that says nothing about null.</summary>
    public virtual string this[string?[] names, int from = 1] => $"Filler {names.Length} {from}";
}

#nullable disable
/// <summary>A class that overrides members without saying anything about null.</summary>
public class LegacyFiller : Filler
{
    /// <summary>Is chosen over the exact match in the base class.</summary>
    public string Level(int value, int extra = 5) => $"LegacyFiller {value} {extra}";

    /// <summary>Counts at the level of <see cref="Filler"/>.</summary>
    public override string Join(string[] names, int from = 3) => $"LegacyFiller {names.Length} {from}";

    /// <summary>Is chosen over the override in this class.</summary>
    public string Join(object names) => "any";

    /// <summary>Counts at the level of <see cref="Filler"/>.</summary>
    public override string this[string[] names, int from = 3] => $"LegacyFiller {names.Length} {from}";

    /// <summary>Is chosen over the override in this class.</summary>
    public string this[object names] => "any";
}
#nullable restore

/// <summary>A class whose members are overridden in ways that no program can use yet.</summary>
public class Performer
{
    /// <summary>Is overridden in a generic class.</summary>
    public virtual string Act(string text) => $"Performer {text}";

    /// <summary>Takes any object.</summary>
    public string Act(object value) => $"Performer any {value}";

    /// <summary>Is overridden by a method that returns a generic type.</summary>
    public virtual object Make(string text) => $"Performer {text}";

    /// <summary>Takes any object.</summary>
    public string Make(object value) => $"Performer any {value}";

    /// <summary>Is overridden past a generic class that has an overload for its type argument.</summary>
    public virtual string Tag(object value) => $"Performer any {value}";

    /// <summary>Takes a text.</summary>
    public string Tag(string text) => $"Performer {text}";

    /// <summary>Is overridden in a generic class with another name and default.</summary>
    public virtual string Count(int x = 1) => $"Performer {x}";

    /// <summary>Is overridden in a generic class with a default.</summary>
    public virtual string Shift(int x) => $"Performer {x}";

    /// <summary>Is overridden in a generic class without a default.</summary>
    public virtual string Lean(int x = 1) => $"Performer {x}";

    /// <summary>A property that a generic class overrides, and the class that derives from it in part.</summary>
    public virtual string Tempo
    {
        get => "Performer tempo";
        set => Console.WriteLine($"Performer tempo = {value}");
    }

    /// <summary>Is overridden in a generic class, and no program can use either.</summary>
    public virtual string Grow(int[,] cells) => "Performer";

    /// <summary>A property that is overridden in a generic class.</summary>
    public virtual string Mood => "Performer";

    /// <summary>A property of which a generic class overrides only the getter.</summary>
    public virtual string Pace
    {
        get => "Performer pace";
        set => Console.WriteLine($"Performer pace = {value}");
    }

    /// <summary>A property that is overridden by one of a generic type.</summary>
    public virtual object Kind => "Performer";

    /// <summary>An indexer that is overridden in a generic class.</summary>
    public virtual string this[string key] => $"Performer {key}";

    /// <summary>An indexer that is overridden in a generic class with another name and default.</summary>
    public virtual string this[int index, int step = 1] => $"Performer {index} {step}";

    /// <summary>An indexer that takes any object.</summary>
    public string this[object key] => $"Performer any {key}";
}

/// <summary>A generic class, none of whose own declarations a program can use yet.</summary>
/// <typeparam name="T">The type of some arguments.</typeparam>
public class GenericPerformer<T> : Performer
{
    /// <inheritdoc/>
    public override string Act(string text) => $"GenericPerformer {text}";

    /// <summary>Has the parameters of no other for the type arguments used here.</summary>
    public virtual string Tag(T value) => $"GenericPerformer {value}";

    /// <summary>Is overridden for one type argument.</summary>
    public virtual string Say(T value) => $"GenericPerformer {value}";

    /// <inheritdoc/>
    public override string Count(int y = 5) => $"GenericPerformer {y}";

    /// <inheritdoc/>
    public override string Grow(int[,] cells) => "GenericPerformer";

    /// <inheritdoc/>
    public override string Shift(int y = 5) => $"GenericPerformer {y}";

    /// <inheritdoc/>
    public override string Lean(int y) => $"GenericPerformer {y}";

    /// <inheritdoc/>
    public override string Tempo
    {
        get => "GenericPerformer tempo";
        set => Console.WriteLine($"GenericPerformer tempo = {value}");
    }

    /// <inheritdoc/>
    public override string Mood => "GenericPerformer";

    /// <inheritdoc/>
    public override string Pace => "GenericPerformer pace";

    /// <inheritdoc/>
    public override string this[string key] => $"GenericPerformer {key}";

    /// <inheritdoc/>
    public override string this[int at, int jump = 6] => $"GenericPerformer {at} {jump}";

    /// <inheritdoc/>
    public override string ToString() => "GenericPerformer";
}

/// <summary>A generic class between two others that gives its base class another type argument.</summary>
/// <typeparam name="T">The type of some arguments.</typeparam>
public class MiddlePerformer<T> : GenericPerformer<int>
{
    /// <summary>Is overridden for one type argument, as the one of the base class is.</summary>
    public virtual string Say(T value) => $"MiddlePerformer {value}";
}

/// <summary>A class that derives from constructed classes.</summary>
public sealed class Actor : MiddlePerformer<object>
{
    /// <inheritdoc/>
    public override Collections.Generic.List<int> Make(string text) => [text.Length];

    /// <inheritdoc/>
    public override Collections.Generic.List<int> Kind => [1];

    /// <inheritdoc/>
    public override string Tempo => "Actor tempo";

    /// <summary>Overrides the method of <see cref="Performer"/>, not the one of the generic class.</summary>
    public override string Tag(object value) => $"Actor any {value}";

    /// <summary>Overrides the method of <see cref="GenericPerformer{T}"/>.</summary>
    public override string Say(int value) => $"Actor {value}";

    /// <summary>Overrides the method of <see cref="MiddlePerformer{T}"/>, and so comes first.</summary>
    public override string Say(object value) => $"Actor any {value}";
}

/// <summary>A class with an indexer that is overridden in part.</summary>
public class Slots
{
    /// <summary>An indexer of which only one accessor is overridden.</summary>
    public virtual string this[string name, int from = 1]
    {
        get => $"Slots {name} {from}";
        set => Console.WriteLine($"Slots {name} {from} = {value}");
    }
}

/// <summary>A class that overrides only the setter of an indexer.</summary>
public sealed class SetSlots : Slots
{
    /// <inheritdoc/>
    public override string this[string key, int start = 2]
    {
        set => Console.WriteLine($"SetSlots {key} {start} = {value}");
    }

    /// <summary>Is chosen over the override in this class.</summary>
    public string this[object key]
    {
        get => $"SetSlots any {key}";
        set => Console.WriteLine($"SetSlots any {key} = {value}");
    }
}

/// <summary>An indexer whose getter changes the variable that its argument may be in.</summary>
public sealed class Shifter
{
    /// <summary>The variable.</summary>
    public int Field = 3;

    /// <summary>An indexer that takes a reference.</summary>
    public int this[in int index]
    {
        get
        {
            Console.WriteLine($"get {index}");
            Field = 10;
            return 1;
        }

        set => Console.WriteLine($"set {index} = {value}");
    }
}

/// <summary>A generic class with an indexer that others override in part.</summary>
/// <typeparam name="T">The type of the key.</typeparam>
public class Keyed<T>
{
    /// <summary>An indexer whose accessors no program can use.</summary>
    public virtual string this[T key]
    {
        get => $"Keyed {key}";
        set => Console.WriteLine($"Keyed {key} = {value}");
    }
}

/// <summary>Overrides only the getter.</summary>
public class GetKeyed : Keyed<string>
{
    /// <inheritdoc/>
    public override string this[string key] => $"GetKeyed {key}";
}

/// <summary>Overrides only the setter.</summary>
public sealed class SetKeyed : Keyed<string>
{
    /// <inheritdoc/>
    public override string this[string key]
    {
        set => Console.WriteLine($"SetKeyed {key} = {value}");
    }
}

/// <summary>Inherits the override of the getter.</summary>
public sealed class MoreGetKeyed : GetKeyed;

/// <summary>A class with an indexer for any key.</summary>
public class Lot
{
    /// <summary>Is not overridden.</summary>
    public virtual string this[object key]
    {
        get => $"Lot {key}";
        set => Console.WriteLine($"Lot {key} = {value}");
    }
}

/// <summary>A generic class with an indexer for its type argument.</summary>
/// <typeparam name="T">The type of the key.</typeparam>
public class GenericLot<T> : Lot
{
    /// <summary>Is overridden for one type argument, in part.</summary>
    public virtual string this[T key]
    {
        get => $"GenericLot {key}";
        set => Console.WriteLine($"GenericLot {key} = {value}");
    }
}

/// <summary>Overrides only the setter of the indexer of the generic class.</summary>
public sealed class IntLot : GenericLot<int>
{
    /// <inheritdoc/>
    public override string this[int key]
    {
        set => Console.WriteLine($"IntLot {key} = {value}");
    }
}

/// <summary>A generic class whose method a class overrides two levels down.</summary>
/// <typeparam name="T">The type of the argument.</typeparam>
public class Stage<T>
{
    /// <summary>Is overridden for one type argument.</summary>
    public virtual string Play(T value) => $"Stage {value}";
}

/// <summary>Gives its own type argument to its base class.</summary>
/// <typeparam name="T">The type of the argument.</typeparam>
public class MidStage<T> : Stage<T>;

/// <summary>Overrides the method of <see cref="Stage{T}"/> for texts.</summary>
public sealed class TextStage : MidStage<string>
{
    /// <summary>Counts at the level of <see cref="Stage{T}"/>.</summary>
    public override string Play(string value) => $"TextStage {value}";

    /// <summary>Is chosen over the override.</summary>
    public string Play(object value) => $"TextStage any {value}";
}

/// <summary>A class whose method and indexer a derived class hides with others that have no default.</summary>
public class Figure
{
    /// <summary>Is hidden by one that needs both arguments.</summary>
    public string Move(short dx, int dy = 59) => $"Figure.Move {dx} {dy}";

    /// <summary>Is hidden by one that needs both arguments.</summary>
    public string this[short x, int y = 59] => $"Figure {x} {y}";
}

/// <summary>Hides the method and indexer of its base class.</summary>
public sealed class Tile : Figure
{
    /// <summary>Hides the one of the base class.</summary>
    public new string Move(short dx, int dy) => $"Tile.Move {dx} {dy}";

    /// <summary>Hides the one of the base class.</summary>
    public new string this[short x, int y] => $"Tile {x} {y}";
}

/// <summary>An interface whose method others hide with one that has no default.</summary>
public interface IReel
{
    /// <summary>Is hidden in the interface that extends this one.</summary>
    string Open(string name, int count = 1);
}

/// <summary>Hides the method of the interface it extends.</summary>
public interface IFileReel : IReel
{
    /// <summary>Hides the inherited one.</summary>
    new string Open(string name, int count);
}

/// <summary>Has the hidden method only through the interface that hides it.</summary>
public interface IDeepReel : IFileReel;

/// <summary>Extends both the hidden method's interface and the one that hides it, which share a level.</summary>
public interface IWideReel : IFileReel, IReel;

/// <summary>Makes values known by the interfaces of reels.</summary>
public static class Reels
{
    private sealed class Reel : IDeepReel, IWideReel
    {
        string IReel.Open(string name, int count) => $"IReel {name} {count}";

        string IFileReel.Open(string name, int count) => $"IFileReel {name} {count}";
    }

    /// <summary>Makes a reel known by one interface.</summary>
    public static IDeepReel MakeDeep() => new Reel();

    /// <summary>Makes a reel known by another.</summary>
    public static IWideReel MakeWide() => new Reel();
}

/// <summary>An interface that another one extends with overloads that fit the same calls.</summary>
public interface ILamp
{
    /// <summary>Is left out where that of an interface that extends this one fits.</summary>
    string this[int level] { get; }

    /// <summary>Is left out where that of an interface that extends this one fits.</summary>
    string Shine(int level);

    /// <summary>Has parameters that no other overload accepts.</summary>
    string Shine(string color);
}

/// <summary>Overloads the members of the interface it extends.</summary>
public interface IDimmer : ILamp
{
    /// <summary>Comes before the one of the extended interface.</summary>
    string this[long level] { get; }

    /// <summary>Comes before the one of the extended interface.</summary>
    string Shine(long level);
}

/// <summary>A class whose first overload is static, but not the second.</summary>
public class Crank
{
    /// <summary>Is static.</summary>
    public static void Turn(int times)
    {
    }

    /// <summary>Needs an object.</summary>
    public void Turn()
    {
    }
}

/// <summary>An interface that is not related to the other lamps.</summary>
public interface ITorch
{
    /// <summary>Has the same rank as those of the other lamps.</summary>
    string Shine(short level);
}

/// <summary>Has the members of two interfaces, one of which extends the other, at one level.</summary>
public interface ISmartLamp : IDimmer;

/// <summary>Has the members of unrelated interfaces at one level.</summary>
public interface IHeadlamp : ILamp, ITorch;

/// <summary>Makes values known by the interfaces of lamps.</summary>
public static class Lamps
{
    private sealed class Lamp : ISmartLamp, IHeadlamp
    {
        public string this[int level] => $"ILamp {level}";

        public string this[long level] => $"IDimmer {level}";

        public string Shine(int level) => $"ILamp {level}";

        public string Shine(string color) => $"ILamp {color}";

        public string Shine(long level) => $"IDimmer {level}";

        public string Shine(short level) => $"ITorch {level}";
    }

    /// <summary>Makes a lamp known by an interface that extends another through a third.</summary>
    public static ISmartLamp MakeSmart() => new Lamp();

    /// <summary>Makes a lamp known by an interface that extends two unrelated ones.</summary>
    public static IHeadlamp MakeHeadlamp() => new Lamp();
}

/// <summary>A class whose methods a static one and one of a generic class hide.</summary>
public class Meter
{
    /// <summary>Is hidden by a static one.</summary>
    public string Read(int x = 1) => $"Meter {x}";

    /// <summary>Is hidden by one that is not static.</summary>
    public static string Count(int x = 1) => $"Meter count {x}";

    /// <summary>Is hidden in a generic class.</summary>
    public string Measure(int x = 1) => $"Meter measure {x}";

    /// <summary>Is hidden by a static one whose parameters have other names.</summary>
    public string Scale(int first, int second) => $"Meter scale {first} {second}";

    /// <summary>Is hidden by a static one that has the names of the parameters in the other order.</summary>
    public string Adjust(ref int first, int second) => $"Meter adjust {first++} {second}";
}

/// <summary>Hides with members of the other kind.</summary>
public sealed class StaticMeter : Meter
{
    /// <summary>Hides one that is not static.</summary>
    public static new string Read(int x) => $"StaticMeter {x}";

    /// <summary>Hides one that is static.</summary>
    public new string Count(int x) => $"StaticMeter count {x}";

    /// <summary>Hides one whose parameters have other names.</summary>
    public static new string Scale(int first, int other) => $"StaticMeter scale {first} {other}";

    /// <summary>Hides one that has the names of the parameters in the other order.</summary>
    public static new string Adjust(ref int second, int first) => $"StaticMeter adjust {second++} {first}";
}

/// <summary>Hides with a member that no program can use yet.</summary>
/// <typeparam name="T">Not used.</typeparam>
public class GenericMeter<T> : Meter
{
    /// <summary>Hides the one of the base class.</summary>
    public new string Measure(int x) => $"GenericMeter measure {x}";
}

/// <summary>Has a hiding member that no program can use yet.</summary>
public sealed class IntMeter : GenericMeter<int>;

/// <summary>Hides static methods of <c>object</c>, which take values of any type.</summary>
public class Twins
{
    private static int s_weight;

    /// <summary>Hides one that is static.</summary>
    public new bool Equals(object first, object second) => true;

    /// <summary>Hides one that a program could use.</summary>
    public static new ref int ReferenceEquals(object first, object second) => ref s_weight;

    /// <summary>Cannot be used yet.</summary>
    public static ref int Weigh(object first, int second) => ref s_weight;

    /// <summary>Is an overload that takes no text.</summary>
    public static int Weigh(int first, string second) => 1;
}

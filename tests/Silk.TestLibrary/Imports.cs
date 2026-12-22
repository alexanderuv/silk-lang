namespace Lib
{
    /// <summary>A type with the name of one in the namespace <c>System</c>.</summary>
    public class Version
    {
        /// <summary>Tells the type from the other one.</summary>
        public string Describe() => "Lib.Version";

        /// <summary>A static method, to call through the name of the type.</summary>
        public static string Kind() => "Lib";
    }

    /// <summary>Static members for the import tests alone: tests of other classes run at the same time.</summary>
    public static class Settings
    {
        /// <summary>A property.</summary>
        public static int Level { get; set; }

        /// <summary>A field of a struct type.</summary>
        public static System.Spot Place;
    }

    /// <summary>A type with the name of a built-in one.</summary>
    /// <param name="text">The text it holds.</param>
    public class Int(string text)
    {
        /// <summary>Returns the text.</summary>
        public string Text() => text;
    }

    /// <summary>A type with the name of a built-in function.</summary>
    /// <param name="value">A value.</param>
    public class Print(int value)
    {
        /// <summary>Returns the value.</summary>
        public int Value() => value;
    }

    /// <summary>A type with the name of one in <see cref="Other"/>.</summary>
    /// <param name="value">A value.</param>
    public class Item(int value)
    {
        /// <summary>Tells the type from the other one.</summary>
        public string Describe() => $"Lib.Item {value}";

        /// <summary>Takes the type of the same name.</summary>
        public string Swap(Other.Item other) => other.Describe();

        /// <summary>A nested type that both have.</summary>
        public class Part
        {
            /// <summary>Tells the type from the other one.</summary>
            public string Describe() => "Lib.Item.Part";
        }
    }

    /// <summary>A type that is also generic.</summary>
    public class Pair
    {
        /// <summary>Tells the type from the generic one.</summary>
        public string Describe() => "Pair";

        /// <summary>A nested generic type.</summary>
        /// <typeparam name="T">An unused type parameter.</typeparam>
        public class Side<T>;

        /// <summary>A nested type that is not public.</summary>
        protected class Hidden;
    }

    /// <summary>The generic type.</summary>
    /// <typeparam name="T">An unused type parameter.</typeparam>
    public class Pair<T>;

    /// <summary>A type that is not public.</summary>
    internal class Secret;

    /// <summary>Methods whose names, or whose parameters' names, are Silk keywords.</summary>
    public static class Keywords
    {
        /// <summary>Returns the argument.</summary>
        public static int Show(int @object) => @object;

        /// <summary>Returns 2.</summary>
        public static int when() => 2;
    }
}

namespace Lib.Concealed
{
    /// <summary>The only type of its namespace, and not a public one.</summary>
    internal class Secret;
}

namespace AllHidden.Deep
{
    /// <summary>The only type of a namespace inside another that has none.</summary>
    internal class Secret;
}

namespace System
{
    /// <summary>A type that is not public, in the namespace that needs no import.</summary>
    internal class HiddenInSystem;
}

namespace Other
{
    /// <summary>A type with the name of one in <see cref="Lib"/>.</summary>
    /// <param name="text">A text.</param>
    public class Item(string text)
    {
        /// <summary>Tells the type from the other one.</summary>
        public string Describe() => $"Other.Item {text}";
    }

    /// <summary>A generic type with the name of one in <see cref="Lib"/> that is not generic.</summary>
    /// <typeparam name="T">An unused type parameter.</typeparam>
    public class Version<T>;
}

namespace Com.Example
{
    /// <summary>A type in the namespace of a program.</summary>
    public class Greeting
    {
        /// <summary>Returns a greeting.</summary>
        public string Text() => "hello";
    }
}

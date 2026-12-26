namespace System;

/// <summary>A record that nothing but another record can extend.</summary>
public abstract record Emblem(string Name)
{
    /// <summary>Must be implemented.</summary>
    public abstract int Points();
}

/// <summary>An abstract record below another one, without an abstract member that a program can see.</summary>
public abstract record Crest(string Name) : Emblem(Name)
{
    /// <inheritdoc/>
    public override int Points() => 1;
}

/// <summary>A record that can be extended, below an abstract one.</summary>
public record Medal(string Name) : Crest(Name)
{
    /// <summary>Describes the medal.</summary>
    public string Describe() => $"{Name} {Points()} {GetType().Name}";
}

/// <summary>An abstract record below one that is not abstract.</summary>
public abstract record Plaque(string Name) : Medal(Name);

/// <summary>A record that nothing can extend.</summary>
public sealed record SealedMedal(string Name) : Medal(Name);

/// <summary>An abstract record with a type parameter.</summary>
public abstract record EmblemOf<T>(T Value);

/// <summary>An abstract record below a generic one.</summary>
public abstract record NumberEmblem(int Value) : EmblemOf<int>(Value);

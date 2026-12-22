namespace Silk.Compiler.Tests.Helpers;

/// <summary>
/// The tests that compile programs nested to the limit. A garbage collection walks every stack of the
/// process, and theirs are so deep that they run several times faster one at a time than with others.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class DeepStackCollection
{
    public const string Name = "Deep stack";
}

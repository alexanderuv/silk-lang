namespace Silk.Compiler.Binding;

/// <summary>Why no member runs for one of an interface.</summary>
internal enum ReasonNotToRun
{
    /// <summary>No class has a member like it, and no interface has a body for it.</summary>
    Missing,

    /// <summary>The closest member has another type, or lacks an accessor. It still comes before a default.</summary>
    DoesNotFit,

    /// <summary>The closest member is not <c>public</c>. It still comes before a default.</summary>
    NotPublic,

    /// <summary>The closest member fits, but Silk cannot use it yet.</summary>
    NeedsGenericTypes,

    /// <summary>An abstract class of a library leaves the member out, because what its .NET base class implements does not fit.</summary>
    KeptInLibrary,

    /// <summary>The .NET base class implements what the member overrides, and that comes before the default.</summary>
    KeptByDotNet,
}

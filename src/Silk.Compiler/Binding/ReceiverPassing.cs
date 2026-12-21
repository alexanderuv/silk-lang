namespace Silk.Compiler.Binding;

/// <summary>
/// How a call passes the value a method is called on (runtime semantics 5 and 10.3).
/// </summary>
internal enum ReceiverPassing
{
    /// <summary>The call has no receiver.</summary>
    None,

    /// <summary>A reference to an object is passed as it is.</summary>
    Reference,

    /// <summary>The address of a value is passed to a method of the value's own type.</summary>
    Address,

    /// <summary>
    /// The address of a value is passed to a virtual method that its type inherits. The runtime
    /// calls the type's own method, if it has one after all, or else boxes a copy.
    /// </summary>
    ConstrainedAddress,

    /// <summary>A value is boxed for a method that its type inherits and cannot override.</summary>
    Boxed,
}

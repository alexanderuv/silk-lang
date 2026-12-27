namespace Silk.Compiler.Binding;

/// <summary>
/// What a <see cref="BoundCastExpression"/> does with an object that is not of its type, and with null.
/// </summary>
internal enum CastKind
{
    /// <summary>The object is known to be of the type.</summary>
    Known,

    /// <summary>
    /// Another object throws <c>System.InvalidCastException</c>, and null <c>System.NullReferenceException</c> unless the type
    /// is nullable (rule 3.15.1).
    /// </summary>
    Checked,

    /// <summary>
    /// The object is known to hold a struct of the type. The result is that struct where it is, not a copy, so a member can change the object.
    /// </summary>
    InPlace,

    /// <summary>The result is null for another object and for null, and its type is nullable (rule 7.11).</summary>
    Safe,
}

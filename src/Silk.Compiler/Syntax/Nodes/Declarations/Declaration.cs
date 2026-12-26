namespace Silk.Compiler.Syntax.Nodes.Declarations;

/// <summary>
/// Base class for all declaration nodes.
/// </summary>
internal abstract class Declaration : SyntaxNode
{
    /// <summary>
    /// Gets or sets whether a word that Silk does not have comes right before the declaration, as in
    /// <c>overide func F()</c>. The parser has reported it. It stands for a modifier, but which one is not known, so
    /// nothing more is reported that depends on the modifiers that the declaration lacks.
    /// </summary>
    public bool HasUnknownModifier { get; set; }
}

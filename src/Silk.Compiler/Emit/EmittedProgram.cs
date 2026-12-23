using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using Silk.Compiler.Binding;
using Silk.Compiler.Lowering;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// The definitions of the static class <c>Program</c>, which has the top-level functions and properties of
/// the program. When a property has an initializer, the class has a static constructor that runs them.
/// </summary>
internal sealed class EmittedProgram
{
    private const MethodAttributes StaticConstructorAttributes
        = EmittedProperties.AccessorAttributes | MethodAttributes.RTSpecialName | MethodAttributes.Private | MethodAttributes.Static;

    private readonly BoundBlockStatement _initializers;

    // Runs the initializers, if there are any.
    private readonly EmittedMethod? _staticConstructor;

    /// <summary>
    /// Creates the definitions of the top level of <paramref name="program"/>.
    /// </summary>
    /// <param name="program">The program.</param>
    /// <param name="functions">The functions and their stubs, whose bodies are emitted apart.</param>
    /// <param name="baseType"><c>System.Object</c>.</param>
    public EmittedProgram(LoweredProgram program, ImmutableArray<EmittedMethod> functions, EntityHandle baseType)
    {
        _initializers = program.Properties.Initializers;
        Properties = new EmittedProperties(program.Properties.Symbols);

        // Without `beforefieldinit`, the initializers run before anything else in the class does, and so
        // before Main, also when nothing uses the properties (rule 4.22.7).
        var attributes = TypeAttributes.Class | TypeAttributes.Abstract | TypeAttributes.Sealed;
        if (_initializers.Statements.Count > 0)
            _staticConstructor = new EmittedMethod(".cctor", StaticConstructorAttributes, [], TypeSymbol.Unit);
        else
            attributes |= TypeAttributes.BeforeFieldInit;

        // It is public only when it has something to show (rule 10.5.5).
        var isPublic = program.Functions.Any(static function => function.Symbol is { EnclosingType: null, Visibility: Visibility.Public });
        Type = new EmittedType(
            program.Namespace,
            BoundProgram.ClassName,
            attributes | VisibilityAttributes.OfTopLevelType(isPublic || program.Properties.Symbols.Any(static property => property.Visibility == Visibility.Public)),
            Properties.Fields,
            [.. _staticConstructor is null ? [] : ImmutableArray.Create(_staticConstructor), .. Properties.AccessorMethods, .. functions],
            Properties.Definitions,
            baseType);
    }

    /// <summary>Gets the type that has the definitions.</summary>
    public EmittedType Type { get; }

    /// <summary>Gets the properties at the top level.</summary>
    public EmittedProperties Properties { get; }

    /// <summary>
    /// Emits the bodies of the static constructor and of the generated accessors.
    /// </summary>
    /// <param name="context">What the method bodies share.</param>
    /// <returns>Each method with the offset of its body in the IL stream.</returns>
    public IEnumerable<(EmittedMethod Method, int BodyOffset)> EmitBodies(MethodBodyContext context)
    {
        if (_staticConstructor is not null)
            yield return (_staticConstructor, MethodBodyEmitter.EmitStaticConstructor(context, _initializers));
        foreach (var body in Properties.EmitBodies(context))
            yield return body;
    }

    /// <summary>
    /// Gets the fields and methods that the compiler generates. The static constructor is one that the
    /// runtime calls by its name, and so not marked, as in C#.
    /// </summary>
    /// <param name="layout">The layout, which has <see cref="Type"/>.</param>
    public IEnumerable<EntityHandle> GetGeneratedMembers(MetadataLayout layout)
        => [.. Properties.Fields.Select(layout.GetHandle), .. Properties.GeneratedAccessorMethods.Select(method => layout.GetHandle(method))];
}

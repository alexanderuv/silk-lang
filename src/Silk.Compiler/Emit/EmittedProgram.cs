using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using Silk.Compiler.Binding;
using Silk.Compiler.Lowering;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// The definitions of the static class <c>Program</c>, which has the top-level functions and properties.
/// </summary>
internal sealed class EmittedProgram
{
    private const MethodAttributes StaticConstructorAttributes
        = EmittedProperties.AccessorAttributes | MethodAttributes.RTSpecialName | MethodAttributes.Private | MethodAttributes.Static;

    private readonly BoundBlockStatement _initializers;

    // Runs the initializers, if there are any.
    private readonly EmittedMethod? _staticConstructor;

    public EmittedProgram(LoweredProgram program, ImmutableArray<EmittedMethod> functions)
    {
        _initializers = program.Properties.Initializers;
        Properties = new EmittedProperties(program.Properties.Symbols);

        // Without 'beforefieldinit', the initializers run before Main, also when nothing uses the properties.
        var attributes = TypeAttributes.Class | TypeAttributes.Abstract | TypeAttributes.Sealed;
        if (_initializers.Statements.Count > 0)
            _staticConstructor = new EmittedMethod(".cctor", StaticConstructorAttributes, [], TypeSymbol.Unit);
        else
            attributes |= TypeAttributes.BeforeFieldInit;

        // It is public only when something in it is.
        var isPublic = program.Functions.Any(static function => function.Symbol is { EnclosingType: null, Visibility: Visibility.Public });
        Type = new EmittedType(
            program.Namespace,
            BoundProgram.ClassName,
            attributes | VisibilityAttributes.OfTopLevelType(isPublic || program.Properties.Symbols.Any(static property => property.Visibility == Visibility.Public)),
            Properties.Fields,
            [.. _staticConstructor is null ? [] : ImmutableArray.Create(_staticConstructor), .. Properties.AccessorMethods, .. functions],
            Properties.Definitions,
            TypeSymbol.Any);
    }

    public EmittedType Type { get; }

    public EmittedProperties Properties { get; }

    public IEnumerable<(EmittedMethod Method, int BodyOffset)> EmitBodies(MethodBodyContext context)
    {
        if (_staticConstructor is not null)
            yield return (_staticConstructor, MethodBodyEmitter.EmitStaticConstructor(context, _initializers));
        foreach (var body in Properties.EmitBodies(context))
            yield return body;
    }

    /// <summary>
    /// Gets the fields and methods that the compiler generates. The static constructor is left out, as in C#.
    /// </summary>
    public IEnumerable<EntityHandle> GetGeneratedMembers(MetadataLayout layout)
        => [.. Properties.Fields.Select(layout.GetHandle), .. Properties.GeneratedAccessorMethods.Select(method => layout.GetHandle(method))];
}

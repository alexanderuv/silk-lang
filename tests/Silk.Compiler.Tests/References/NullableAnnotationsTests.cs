using System.Collections.Immutable;
using System.Reflection.Metadata;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Testing;

namespace Silk.Compiler.Tests.References;

/// <summary>
/// How the annotations in the metadata are matched with the types in a signature (runtime semantics 10.4).
/// </summary>
public sealed class NullableAnnotationsTests
{
    /// <summary>
    /// What the C# compiler writes for a type is read back: <c>?</c> stands for a type that may be null, <c>1</c> for one that is
    /// not or a value type, and <c>0</c> for one of which nothing is said, followed by those of the types in it.
    /// </summary>
    [Theory]
    [InlineData("Counts", "?[1, 1[1]]")]
    [InlineData("Pair", "1[1, ?]")]
    [InlineData("MaybePair", "1[1[?, 1]]")]
    [InlineData("Nested", "1[1, ?[1[1, ?]]]")]
    [InlineData("Lists", "?[1[1[?]]]")]
    [InlineData("Grid", "?[?]")]
    [InlineData("AllMayBeNull", "?[?]")]
    [InlineData("NoneMayBeNull", "1[1[1]]")]
    [InlineData("Pointers", "1[1[1[1]], 1[1[1[1, 1, ?, 1]], ?]]")]
    [InlineData("Any", "?")]
    public void AnnotationsOfTheCSharpCompiler_AreThoseOfEachType(string method, string expected)
    {
        var references = TestReferences.LoadCore(TestReferences.WithLibrary).References;
        var type = references.FindType("System", "Annotated")!;
        var handle = type.Methods.Single(candidate => candidate.Name == method).Handle;

        var returned = type.Assembly.Read(reader =>
        {
            var definition = reader.GetMethodDefinition(handle);
            var signature = definition.DecodeSignature(new SignatureTypeProvider(references, type.Assembly), genericContext: null);
            CustomAttributeHandleCollection? attributes = null;
            foreach (var parameter in definition.GetParameters())
            {
                if (reader.GetParameter(parameter) is { SequenceNumber: 0 } row)
                    attributes = row.GetCustomAttributes();
            }

            return NullableAnnotations.OfValueRead(reader, signature.ReturnType, attributes, NullableAnnotations.ContextOf(reader, definition, type));
        });

        Assert.Equal(expected, Describe(returned));
    }

    /// <summary>
    /// One annotation is that of every type, and without any, the context has it. Metadata can also have too few.
    /// </summary>
    [Theory]
    [InlineData(new byte[] { 2 }, 1, "?[?, 1, 1[?], ?[?]]")]
    [InlineData(new byte[] { 1 }, 2, "1[1, 1, 1[1], 1[1]]")]
    [InlineData(new byte[] { }, 2, "?[?, 1, 1[?], ?[?]]")]
    [InlineData(new byte[] { }, null, "0[0, 1, 1[0], 0[0]]")]
    [InlineData(new byte[] { 2, 1, 0, 2, 1, 2 }, 0, "?[1, 1, 1[?], 1[?]]")]
    [InlineData(new byte[] { 2, 1 }, 2, "?[1, 1, 1[0], 0[0]]")]
    public void Annotations_AreMatchedFromTheOutsideInAndFromLeftToRight(byte[] annotations, int? context, string expected)
    {
        var text = new SignatureType(TypeSymbol.String);
        var number = new SignatureType(TypeSymbol.Int, IsValueType: true, HasAnnotation: false);
        var pair = new SignatureType(SignatureType.Unrepresentable, TypeArguments: [text], IsValueType: true);
        var array = new SignatureType(new ArrayTypeSymbol(TypeSymbol.String), ElementType: text);
        var type = new SignatureType(SignatureType.Unrepresentable, TypeArguments: [text, number, pair, array]);

        var annotated = NullableAnnotations.Annotate(type, [.. annotations], new Lazy<byte?>((byte?)context));

        Assert.Equal(expected, Describe(annotated));
    }

    /// <summary>
    /// Two arrays of arrays differ in their elements if only one says that some may be null, at any depth. What they say about
    /// themselves does not count, nor does what one of them does not say.
    /// </summary>
    [Theory]
    [InlineData(new byte[] { 1, 1, 1 }, new byte[] { 1, 1, 1 }, false)]
    [InlineData(new byte[] { 1, 1, 1 }, new byte[] { 2, 1, 1 }, false)]
    [InlineData(new byte[] { 1, 1, 1 }, new byte[] { 1, 2, 1 }, true)]
    [InlineData(new byte[] { 1, 1, 1 }, new byte[] { 1, 1, 2 }, true)]
    [InlineData(new byte[] { 1, 0, 1 }, new byte[] { 1, 2, 2 }, true)]
    [InlineData(new byte[] { 0 }, new byte[] { 1, 2, 2 }, false)]
    [InlineData(new byte[] { 0 }, new byte[] { 1, 1, 1 }, false)]
    public void Arrays_DifferInWhatTheirElementsSayAboutNull(byte[] annotations, byte[] others, bool expected)
    {
        var text = new SignatureType(TypeSymbol.String);
        var array = new SignatureType(new ArrayTypeSymbol(TypeSymbol.String), ElementType: text);
        var nested = new SignatureType(new ArrayTypeSymbol(array.Type), ElementType: array);
        var context = new Lazy<byte?>((byte?)null);
        var (one, other) = (NullableAnnotations.Annotate(nested, [.. annotations], context), NullableAnnotations.Annotate(nested, [.. others], context));

        Assert.Equal(expected, one.DiffersInElements(other));
        Assert.Equal(expected, other.DiffersInElements(one));
    }

    /// <summary>
    /// A type parameter may be null if it or its type argument says so. If neither does, nothing is known unless both say that it
    /// is not. The same goes for one inside another type.
    /// </summary>
    [Theory]
    [InlineData(1, 1, "1", "1[1]")]
    [InlineData(1, 2, "?", "1[?]")]
    [InlineData(1, 0, "0", "1[0]")]
    [InlineData(2, 1, "?", "?[?]")]
    [InlineData(2, 0, "?", "?[?]")]
    [InlineData(0, 1, "0", "0[0]")]
    [InlineData(0, 2, "?", "0[?]")]
    public void TypeParameter_HasTheNullsOfItsTypeArgument(byte annotation, byte argument, string expected, string expectedArray)
    {
        var context = new Lazy<byte?>((byte?)null);
        var parameter = new SignatureType(TypeSymbol.Error, TypeParameter: 1);
        var array = new SignatureType(SignatureType.Unrepresentable, ElementType: parameter);
        ImmutableArray<AnnotatedType> arguments =
        [
            NullableAnnotations.Annotate(new SignatureType(TypeSymbol.Int, IsValueType: true, HasAnnotation: false), [], context),
            NullableAnnotations.Annotate(new SignatureType(TypeSymbol.String), [argument], context),
        ];

        var value = NullableAnnotations.Annotate(parameter, [annotation], context).WithNullsOf(arguments);
        Assert.Equal(TypeSymbol.String, value.Unannotated);
        Assert.Equal(expected, Describe(value));
        Assert.Equal(expectedArray, Describe(NullableAnnotations.Annotate(array, [annotation], context).WithNullsOf(arguments)));
    }

    /// <summary>A value type is never null, whatever the type parameter says.</summary>
    [Fact]
    public void TypeParameter_OfAValueType_IsNotNull()
    {
        var context = new Lazy<byte?>((byte?)null);
        var number = NullableAnnotations.Annotate(new SignatureType(TypeSymbol.Int, IsValueType: true, HasAnnotation: false), [], context);
        var parameter = NullableAnnotations.Annotate(new SignatureType(TypeSymbol.Error, TypeParameter: 0), [2], context);

        Assert.Equal(number, parameter.WithNullsOf([number]));
    }

    [Theory]
    [InlineData(new byte[] { 1, 2 }, "Array<String?>")]
    [InlineData(new byte[] { 2, 1 }, "Array<String>?")]
    [InlineData(new byte[] { 2 }, "Array<String?>?")]
    [InlineData(new byte[] { 0 }, "Array<String!>")]
    public void AnnotatedArray_HasTheTypeOfSilk(byte[] annotations, string expected)
    {
        var type = new SignatureType(new ArrayTypeSymbol(TypeSymbol.String), ElementType: new SignatureType(TypeSymbol.String));

        Assert.Equal(expected, NullableAnnotations.Annotate(type, [.. annotations], new Lazy<byte?>((byte?)null)).Type.Name);
    }

    private static string Describe(AnnotatedType type)
    {
        var own = type.Nullability switch
        {
            ValueNullability.Nullable => "?",
            ValueNullability.Unannotated => "0",
            _ => "1",
        };
        return type.Parts is [] ? own : $"{own}[{string.Join(", ", type.Parts.Select(Describe))}]";
    }
}

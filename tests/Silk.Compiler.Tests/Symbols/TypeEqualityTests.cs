using Silk.Compiler.Symbols;

namespace Silk.Compiler.Tests.Symbols;

/// <summary>
/// Types have one equality rule: constructed, nullable, function and array types compare
/// by structure, and named, primitive and error types by identity.
/// </summary>
public sealed class TypeEqualityTests
{
    private static readonly NamedTypeSymbol List = new("System.Collections.Generic", "List", arity: 1);
    private static readonly NamedTypeSymbol Dictionary = new("System.Collections.Generic", "Dictionary", arity: 2);

    [Fact]
    public void PrimitiveTypes_AreEqualOnlyToThemselves()
    {
        Assert.True(AreEqual(TypeSymbol.Int, TypeSymbol.Int));
        Assert.True(TypeSymbol.Int != TypeSymbol.Long);
        Assert.Same(TypeSymbol.Int, TypeSymbol.FromSpecialType(SpecialType.Int));
    }

    [Fact]
    public void ErrorType_IsEqualOnlyToItself()
    {
        Assert.True(AreEqual(TypeSymbol.Error, TypeSymbol.Error));
        Assert.False(TypeSymbol.Error == TypeSymbol.Int);
    }

    [Fact]
    public void NamedTypes_CompareByIdentity()
    {
        var sameName = new NamedTypeSymbol("System.Collections.Generic", "List", arity: 1);

        Assert.True(AreEqual(List, List));
        Assert.False(List == sameName);
        Assert.NotEqual<TypeSymbol>(List, sameName);
    }

    [Fact]
    public void ConstructedTypes_WithTheSameDefinitionAndArguments_AreEqual()
    {
        var first = new ConstructedTypeSymbol(List, [TypeSymbol.Int]);
        var second = new ConstructedTypeSymbol(List, [TypeSymbol.Int]);

        Assert.NotSame(first, second);
        Assert.True(first == second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
        Assert.Equal("List<Int>", first.Name);
    }

    [Fact]
    public void ConstructedTypes_DifferingInDefinitionOrArguments_AreNotEqual()
    {
        var listOfInt = new ConstructedTypeSymbol(List, [TypeSymbol.Int]);
        var otherList = new NamedTypeSymbol("System.Collections.Generic", "List", arity: 1);

        Assert.False(listOfInt == new ConstructedTypeSymbol(List, [TypeSymbol.Long]));
        Assert.False(listOfInt == new ConstructedTypeSymbol(otherList, [TypeSymbol.Int]));
        Assert.False(new ConstructedTypeSymbol(Dictionary, [TypeSymbol.String, TypeSymbol.Int])
            == new ConstructedTypeSymbol(Dictionary, [TypeSymbol.Int, TypeSymbol.String]));
    }

    [Fact]
    public void ConstructedTypes_CompareTheirArgumentsStructurally()
    {
        var first = new ConstructedTypeSymbol(List, [new ConstructedTypeSymbol(List, [TypeSymbol.Int])]);
        var second = new ConstructedTypeSymbol(List, [new ConstructedTypeSymbol(List, [TypeSymbol.Int])]);

        Assert.True(first == second);
        Assert.Equal("List<List<Int>>", first.Name);
    }

    [Fact]
    public void ConstructedType_NeedsOneArgumentPerTypeParameter()
    {
        Assert.Throws<ArgumentException>(() => new ConstructedTypeSymbol(Dictionary, [TypeSymbol.Int]));
    }

    [Fact]
    public void ConstructedType_NeedsAGenericDefinition()
    {
        Assert.Throws<ArgumentException>(() => new ConstructedTypeSymbol(new NamedTypeSymbol("Acme", "Point"), []));
    }

    [Fact]
    public void NullableFunctionType_IsNamedApartFromAFunctionReturningANullable()
    {
        var nullableFunction = new NullableTypeSymbol(new FunctionTypeSymbol([TypeSymbol.Int], TypeSymbol.Bool));
        var returningNullable = new FunctionTypeSymbol([TypeSymbol.Int], new NullableTypeSymbol(TypeSymbol.Bool));

        Assert.Equal("((Int) -> Bool)?", nullableFunction.Name);
        Assert.Equal("(Int) -> Bool?", returningNullable.Name);
    }

    [Fact]
    public void NamedType_RejectsANegativeArity()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new NamedTypeSymbol("Acme", "Point", arity: -1));
    }

    [Fact]
    public void NullableType_OfANullableType_IsRejected()
    {
        Assert.Throws<ArgumentException>(() => new NullableTypeSymbol(new NullableTypeSymbol(TypeSymbol.Int)));
    }

    [Fact]
    public void ConstructedAndFunctionTypes_RejectMissingTypeLists()
    {
        Assert.Throws<ArgumentException>(() => new ConstructedTypeSymbol(List, default));
        Assert.Throws<ArgumentException>(() => new FunctionTypeSymbol(default, TypeSymbol.Unit));
    }

    [Fact]
    public void NullableTypes_CompareByUnderlyingType()
    {
        var first = new NullableTypeSymbol(TypeSymbol.String);

        Assert.True(first == new NullableTypeSymbol(TypeSymbol.String));
        Assert.Equal(first.GetHashCode(), new NullableTypeSymbol(TypeSymbol.String).GetHashCode());
        Assert.False(first == new NullableTypeSymbol(TypeSymbol.Int));
        Assert.False(first == TypeSymbol.String);
        Assert.Equal("String?", first.Name);
    }

    [Fact]
    public void ArrayTypes_CompareByElementType()
    {
        var first = new ArrayTypeSymbol(TypeSymbol.String);

        Assert.True(first == new ArrayTypeSymbol(TypeSymbol.String));
        Assert.Equal(first.GetHashCode(), new ArrayTypeSymbol(TypeSymbol.String).GetHashCode());
        Assert.False(first == new ArrayTypeSymbol(TypeSymbol.Int));
        Assert.False(first == TypeSymbol.String);
        Assert.Equal("Array<String>", first.Name);
    }

    [Fact]
    public void ArrayTypes_CompareByWhatTheySayAboutNull()
    {
        var words = new ArrayTypeSymbol(TypeSymbol.String);
        var nullable = new ArrayTypeSymbol(TypeSymbol.String, ElementNullability.Nullable);
        var unannotated = new ArrayTypeSymbol(TypeSymbol.String, ElementNullability.Unannotated);

        Assert.Equal(["Array<String>", "Array<String?>", "Array<String!>"], [words.Name, nullable.Name, unannotated.Name]);
        Assert.True(nullable == new ArrayTypeSymbol(TypeSymbol.String, ElementNullability.Nullable));
        Assert.False(words == nullable);
        Assert.False(words == unannotated);
        Assert.False(nullable == unannotated);
    }

    [Fact]
    public void ArrayType_AcceptsOneThatDiffersOnlyFromAnUnannotatedOne()
    {
        var words = new ArrayTypeSymbol(TypeSymbol.String);
        var nullable = new ArrayTypeSymbol(TypeSymbol.String, ElementNullability.Nullable);
        var unannotated = new ArrayTypeSymbol(TypeSymbol.String, ElementNullability.Unannotated);

        Assert.True(words.Accepts(words));
        Assert.False(words.Accepts(nullable));
        Assert.False(nullable.Accepts(words));
        Assert.All([words, nullable], type => Assert.True(type.Accepts(unannotated) && unannotated.Accepts(type)));
        Assert.False(new ArrayTypeSymbol(TypeSymbol.Any, ElementNullability.Unannotated).Accepts(words));

        Assert.True(new ArrayTypeSymbol(unannotated).Accepts(new ArrayTypeSymbol(nullable)));
        Assert.False(new ArrayTypeSymbol(words).Accepts(new ArrayTypeSymbol(nullable)));
        Assert.False(new ArrayTypeSymbol(words).Accepts(new ArrayTypeSymbol(words, ElementNullability.Nullable)));
    }

    [Fact]
    public void ArrayType_ForAnArgument_TakesArraysWithoutNullsAtEveryLevel()
    {
        var words = new ArrayTypeSymbol(TypeSymbol.String);
        var nullable = new ArrayTypeSymbol(TypeSymbol.String, ElementNullability.Nullable);

        Assert.True(words.ForArgument == words);
        Assert.False(words.ForArgument.Accepts(nullable));
        Assert.True(nullable.ForArgument.Accepts(words));
        Assert.True(nullable.ForArgument.Accepts(nullable));
        Assert.Equal(nullable.Name, nullable.ForArgument.Name);
        Assert.True(new ArrayTypeSymbol(nullable, ElementNullability.Nullable).ForArgument.Accepts(new ArrayTypeSymbol(words)));
    }

    [Fact]
    public void ArrayType_WithoutNullability_IsOneTypeForAllThatDifferOnlyInIt()
    {
        var nullable = new ArrayTypeSymbol(TypeSymbol.String, ElementNullability.Nullable);
        var words = new ArrayTypeSymbol(TypeSymbol.String);

        Assert.True(nullable.WithoutNullability == words);
        Assert.True(new ArrayTypeSymbol(nullable, ElementNullability.Unannotated).WithoutNullability == new ArrayTypeSymbol(words));
        Assert.False(nullable.WithoutNullability == new ArrayTypeSymbol(TypeSymbol.Any));
    }

    [Fact]
    public void FunctionTypes_CompareByParameterAndReturnTypes()
    {
        var first = new FunctionTypeSymbol([TypeSymbol.Int, TypeSymbol.String], TypeSymbol.Bool);

        Assert.True(first == new FunctionTypeSymbol([TypeSymbol.Int, TypeSymbol.String], TypeSymbol.Bool));
        Assert.Equal(first.GetHashCode(), new FunctionTypeSymbol([TypeSymbol.Int, TypeSymbol.String], TypeSymbol.Bool).GetHashCode());
        Assert.False(first == new FunctionTypeSymbol([TypeSymbol.String, TypeSymbol.Int], TypeSymbol.Bool));
        Assert.False(first == new FunctionTypeSymbol([TypeSymbol.Int], TypeSymbol.Bool));
        Assert.False(first == new FunctionTypeSymbol([TypeSymbol.Int, TypeSymbol.String], TypeSymbol.Unit));
        Assert.Equal("(Int, String) -> Bool", first.Name);
    }

    [Fact]
    public void TypesOfDifferentKinds_AreNotEqual()
    {
        TypeSymbol[] types =
        [
            TypeSymbol.Int,
            TypeSymbol.Error,
            List,
            new ConstructedTypeSymbol(List, [TypeSymbol.Int]),
            new NullableTypeSymbol(TypeSymbol.Int),
            new FunctionTypeSymbol([], TypeSymbol.Int),
        ];

        foreach (var left in types)
        {
            foreach (var right in types)
                Assert.Equal(ReferenceEquals(left, right), left == right);
        }
    }

    [Fact]
    public void StructurallyEqualTypes_AreOneKeyInAHashSet()
    {
        HashSet<TypeSymbol> set =
        [
            new ConstructedTypeSymbol(List, [TypeSymbol.Int]),
            new ConstructedTypeSymbol(List, [TypeSymbol.Int]),
            new NullableTypeSymbol(TypeSymbol.Int),
            new NullableTypeSymbol(TypeSymbol.Int),
        ];

        Assert.Equal(2, set.Count);
    }

    // The operator under test, called through a method so comparing a type with
    // itself is not flagged as a mistake.
    private static bool AreEqual(TypeSymbol left, TypeSymbol right) => left == right;
}

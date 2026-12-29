using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Testing;

namespace Silk.Compiler.Tests.References;

/// <summary>
/// What each comparison of <see cref="MemberSignatures"/> answers for two members that differ in one way.
/// </summary>
public sealed class MemberSignaturesTests
{
    private static readonly ReferenceSet References = Load();

    private static readonly NullableTypeSymbol MaybeString = new(TypeSymbol.String);
    private static readonly NullableTypeSymbol MaybeInt = new(TypeSymbol.Int);

    /// <summary>
    /// The pairs that Silk could declare, and how <see cref="MemberSignatures.AreSame"/>, <see cref="MemberSignatures.HaveSameParameters"/>,
    /// <see cref="MemberSignatures.HaveSameSlot"/> and <see cref="MemberSignatures.AreAlikeButForNull"/> answer for them.
    /// </summary>
    public static TheoryData<string, bool, bool, bool, bool> Answers => new()
    {
        { "Same", true, true, true, true },
        { "Count", false, false, false, false },
        { "Type", false, false, false, false },
        { "Null", false, true, true, true },
        { "ElementNull", true, true, true, true },
        { "ValueNull", false, false, false, true },
        // The runtime does not tell the two apart.
        { "RefOrOut", false, true, true, false },
        { "RefOrIn", false, false, false, false },
        { "RefOrNot", false, false, false, false },
        { "In", true, true, true, true },
        // For the runtime, both take an array.
        { "Vararg", true, true, true, false },
        { "Return", true, true, false, true },
    };

    [Theory]
    [MemberData(nameof(Answers))]
    public void TwoMembersOfTheProgram(string name, bool areSame, bool haveSameParameters, bool haveSameSlot, bool areAlike)
        => AssertAnswers(OfSilk(name, isOther: false), OfSilk(name, isOther: true), areSame, haveSameParameters, haveSameSlot, areAlike);

    [Theory]
    [MemberData(nameof(Answers))]
    public void OneMemberOfTheProgramAndOneOfDotNet(string name, bool areSame, bool haveSameParameters, bool haveSameSlot, bool areAlike)
    {
        AssertAnswers(OfSilk(name, isOther: false), OfDotNet(name, isOther: true), areSame, haveSameParameters, haveSameSlot, areAlike);
        AssertAnswers(OfDotNet(name, isOther: false), OfSilk(name, isOther: true), areSame, haveSameParameters, haveSameSlot, areAlike);
    }

    /// <summary>
    /// The compiler of the other language only warns about null, so its members are the same without it.
    /// </summary>
    [Theory]
    [MemberData(nameof(Answers))]
    // An 'init' setter and a 'ref readonly' return differ from others only in a modifier of the return type.
    [InlineData("ReturnModifier", true, true, false, true)]
    [InlineData("Static", true, true, false, true)]
    [InlineData("Arity", false, false, false, false)]
    // Silk cannot declare a generic method, and has no type for its parameter.
    [InlineData("Generic", false, true, true, false)]
    public void TwoMembersOfDotNet(string name, bool areSame, bool haveSameParameters, bool haveSameSlot, bool areAlike)
        => AssertAnswers(OfDotNet(name, isOther: false), OfDotNet(name, isOther: true), areSame || name == "Null", haveSameParameters, haveSameSlot, areAlike);

    [Fact]
    public void MembersWithOtherNames_HaveSeveralSlots()
    {
        var (one, other) = (Function("One", TypeSymbol.Int), Function("Other", TypeSymbol.Int));

        Assert.True(MemberSignatures.AreSame(one, other));
        Assert.False(MemberSignatures.HaveSameSlot(one, other));
    }

    /// <summary>
    /// An error in a type has been reported, so nothing may follow from it.
    /// </summary>
    [Fact]
    public void MemberWithAnUnknownType_IsLikeNoOther()
    {
        var plain = Function("Same", TypeSymbol.Int, new ParameterSymbol("x", TypeSymbol.Error));
        var vararg = Function("Same", TypeSymbol.Int, new ParameterSymbol("x", TypeSymbol.Error, isVararg: true));
        var returning = Function("Same", TypeSymbol.Error, new ParameterSymbol("x", TypeSymbol.String), new ParameterSymbol("y", TypeSymbol.Int));

        AssertAnswers(plain, plain, areSame: false, haveSameParameters: false, haveSameSlot: false, areAlike: false);
        AssertAnswers(vararg, vararg, areSame: false, haveSameParameters: false, haveSameSlot: false, areAlike: false);
        AssertAnswers(plain, OfDotNet("Type", isOther: false), areSame: false, haveSameParameters: false, haveSameSlot: false, areAlike: false);
        Assert.False(MemberSignatures.HaveSameSlot(returning, returning));
        Assert.False(MemberSignatures.HaveSameSlot(returning, OfDotNet("Same", isOther: false)));
    }

    /// <summary>
    /// A class that extends a generic one has the members of that with its type arguments, wherever they are written.
    /// </summary>
    [Fact]
    public void MemberOfAGenericBaseClass_HasItsTypeArguments()
    {
        var derived = TypeOf("TextSignature");
        var own = Assert.Single(derived.Methods, static method => method.Name == "Type");
        var inherited = Assert.Single(TypeOf("SignatureOf`1").Methods, static method => method.Name == "Type");
        var ofSilk = Function("Type", TypeSymbol.String, new ParameterSymbol("x", TypeSymbol.String));

        foreach (var member in new[] { own, ofSilk })
        {
            Assert.True(MemberSignatures.HaveSameParameters(inherited, member, derived.LookupLevels));
            Assert.True(MemberSignatures.HaveSameSlot(member, inherited, derived.LookupLevels));
            Assert.False(MemberSignatures.HaveSameParameters(inherited, member));
            Assert.False(MemberSignatures.HaveSameSlot(member, inherited));
        }
    }

    [Fact]
    public void TakesMoreNulls_HasADirection()
    {
        var (refuses, takes) = (OfSilk("Null", isOther: false), OfSilk("Null", isOther: true));

        Assert.True(MemberSignatures.TakesMoreNulls(takes, refuses));
        Assert.False(MemberSignatures.TakesMoreNulls(refuses, takes));
        Assert.False(MemberSignatures.TakesMoreNulls(takes, takes));
    }

    private static void AssertAnswers(FunctionSymbol first, FunctionSymbol second, bool areSame, bool haveSameParameters, bool haveSameSlot, bool areAlike)
    {
        // The order of the two does not matter.
        foreach (var (one, other) in new[] { (first, second), (second, first) })
        {
            Assert.Equal(areSame, MemberSignatures.AreSame(one, other));
            Assert.Equal(haveSameParameters, MemberSignatures.HaveSameParameters(one, other));
            Assert.Equal(haveSameSlot, MemberSignatures.HaveSameSlot(one, other));
            Assert.Equal(areAlike, MemberSignatures.AreAlikeButForNull(one, other));
        }
    }

    /// <summary>
    /// Gets the method <paramref name="name"/> of the C# class <c>Signatures</c>, or of <c>OtherSignatures</c>.
    /// </summary>
    private static MetadataMethod OfDotNet(string name, bool isOther)
        => Assert.Single(TypeOf(isOther ? "OtherSignatures" : "Signatures").Methods, method => method.Name == name);

    /// <summary>
    /// Gets what <see cref="OfDotNet"/> does as Silk would declare it.
    /// </summary>
    private static FunctionSymbol OfSilk(string name, bool isOther) => name switch
    {
        "Same" => Function(name, TypeSymbol.Int, Of(TypeSymbol.String), Of(TypeSymbol.Int)),
        "Count" => Function(name, TypeSymbol.Int, isOther ? [Of(TypeSymbol.String), Of(TypeSymbol.String)] : [Of(TypeSymbol.String)]),
        "Type" => Function(name, TypeSymbol.Int, Of(isOther ? TypeSymbol.Any : TypeSymbol.String)),
        "Null" => Function(name, TypeSymbol.Int, Of(isOther ? MaybeString : TypeSymbol.String)),
        "ElementNull" => Function(name, TypeSymbol.Int, Of(new ArrayTypeSymbol(TypeSymbol.String, isOther ? ElementNullability.Nullable : ElementNullability.NotNull))),
        "ValueNull" => Function(name, TypeSymbol.Int, Of(isOther ? MaybeInt : TypeSymbol.Int)),
        "RefOrOut" => Function(name, TypeSymbol.Int, Of(TypeSymbol.Int, isOther ? ReferenceKind.Out : ReferenceKind.Ref)),
        "RefOrIn" => Function(name, TypeSymbol.Int, Of(TypeSymbol.Int, isOther ? ReferenceKind.In : ReferenceKind.Ref)),
        "In" => Function(name, TypeSymbol.Int, Of(TypeSymbol.Int, ReferenceKind.In)),
        "RefOrNot" => Function(name, TypeSymbol.Int, Of(TypeSymbol.Int, isOther ? ReferenceKind.None : ReferenceKind.Ref)),
        "Vararg" => Function(name, TypeSymbol.Int, isOther ? Of(new ArrayTypeSymbol(TypeSymbol.Int)) : new ParameterSymbol("x", TypeSymbol.Int, isVararg: true)),
        "Return" => Function(name, isOther ? TypeSymbol.Long : TypeSymbol.Int),
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
    };

    private static ParameterSymbol Of(TypeSymbol type, ReferenceKind kind = ReferenceKind.None) => new("x", type, referenceKind: kind);

    private static FunctionSymbol Function(string name, TypeSymbol returnType, params ParameterSymbol[] parameters) => new(name, parameters, returnType);

    private static MetadataTypeSymbol TypeOf(string name)
    {
        var type = References.FindType("System", name);
        Assert.NotNull(type);
        return type;
    }

    private static ReferenceSet Load()
    {
        var diagnostics = new DiagnosticBag();
        var references = ReferenceSet.Load(TestReferences.WithLibrary, diagnostics);
        Assert.Empty(diagnostics);
        Assert.NotNull(references);
        return references;
    }
}

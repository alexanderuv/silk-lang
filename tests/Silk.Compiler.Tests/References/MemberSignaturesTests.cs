using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Tests.Binding;
using Silk.Testing;

namespace Silk.Compiler.Tests.References;

/// <summary>
/// What each comparison of <see cref="MemberSignatures"/> answers for two members that differ in one way.
/// </summary>
public sealed class MemberSignaturesTests
{
    private static readonly ReferenceSet References = Load();

    private static readonly DeclaredTypeSymbol DeclaringType = Assert.Single(BinderTestHelper.AssertNoDiagnostics("interface I\nfunc Main() { }").Types).Symbol;

    private static readonly NullableTypeSymbol MaybeString = new(TypeSymbol.String);
    private static readonly NullableTypeSymbol MaybeInt = new(TypeSymbol.Int);

    /// <summary>
    /// The comparisons that answer yes.
    /// </summary>
    [Flags]
    public enum Yes
    {
        ToNone = 0,
        Same = 1,
        SameButForReferenceKinds = 2,
        SameParameters = 4,
        DifferOnlyInNull = 8,
        SameSlot = 16,
        AlikeButForNull = 32,
        ToAllButDifference = Same | SameButForReferenceKinds | SameParameters | SameSlot | AlikeButForNull,
    }

    /// <summary>
    /// The pairs that Silk could declare.
    /// </summary>
    public static TheoryData<string, Yes> Answers => new()
    {
        { "Same", Yes.ToAllButDifference },
        { "Count", Yes.ToNone },
        { "Type", Yes.ToNone },
        { "LastType", Yes.ToNone },
        { "Null", Yes.SameParameters | Yes.DifferOnlyInNull | Yes.SameSlot | Yes.AlikeButForNull },
        { "LastNull", Yes.SameParameters | Yes.DifferOnlyInNull | Yes.SameSlot | Yes.AlikeButForNull },
        { "ElementNull", Yes.ToAllButDifference },
        { "ValueNull", Yes.AlikeButForNull },
        // The runtime does not tell the two apart.
        { "RefOrOut", Yes.SameButForReferenceKinds | Yes.SameParameters | Yes.SameSlot },
        { "LastKind", Yes.SameButForReferenceKinds | Yes.SameParameters | Yes.SameSlot },
        { "RefOrIn", Yes.ToNone },
        { "RefOrNot", Yes.ToNone },
        { "In", Yes.ToAllButDifference },
        // For the runtime, both take an array.
        { "Vararg", Yes.ToAllButDifference & ~Yes.AlikeButForNull },
        { "Return", Yes.ToAllButDifference & ~Yes.SameSlot },
    };

    [Theory]
    [MemberData(nameof(Answers))]
    public void OneOrTwoMembersOfTheProgram(string name, Yes answers)
    {
        AssertAnswers(answers, OfSilk(name, isOther: false), OfSilk(name, isOther: true));
        AssertAnswers(answers, OfSilk(name, isOther: false), OfDotNet(name, isOther: true));
        AssertAnswers(answers, OfDotNet(name, isOther: false), OfSilk(name, isOther: true));
    }

    /// <summary>
    /// The compiler of the other language only warns about null, so its members are the same without it.
    /// </summary>
    [Theory]
    [MemberData(nameof(Answers))]
    // An 'init' setter and a 'ref readonly' return differ from others only in a modifier of the return type.
    [InlineData("ReturnModifier", Yes.ToAllButDifference & ~Yes.SameSlot)]
    [InlineData("Static", Yes.ToAllButDifference & ~Yes.SameSlot)]
    [InlineData("Arity", Yes.ToNone)]
    // Silk cannot declare a generic method, and has no type for its parameter.
    [InlineData("Generic", Yes.SameParameters | Yes.SameSlot)]
    public void TwoMembersOfDotNet(string name, Yes answers)
        => AssertAnswers(answers.HasFlag(Yes.DifferOnlyInNull) ? Yes.ToAllButDifference : answers, OfDotNet(name, isOther: false), OfDotNet(name, isOther: true));

    /// <summary>
    /// The value that a setter takes is no parameter of the indexer.
    /// </summary>
    [Fact]
    public void Indexers_AreComparedByTheirParameters()
    {
        var withSetter = Assert.Single(TypeOf("Signatures").Indexers);
        var withoutSetter = Assert.Single(TypeOf("OtherSignatures").Indexers);

        Assert.True(MemberSignatures.AreSame(withSetter, withoutSetter));
        Assert.True(MemberSignatures.AreSame(withSetter, Function("Item", TypeSymbol.Int, Of(TypeSymbol.String))));
        Assert.False(MemberSignatures.HaveSameParameters(withSetter, Function("Item", TypeSymbol.Int, Of(TypeSymbol.Int))));
    }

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

        AssertAnswers(Yes.ToNone, plain, plain);
        AssertAnswers(Yes.ToNone, vararg, vararg);
        AssertAnswers(Yes.ToNone, plain, OfDotNet("Type", isOther: false));
        Assert.False(MemberSignatures.HaveSameSlot(returning, returning));
        Assert.False(MemberSignatures.HaveSameSlot(returning, OfDotNet("Same", isOther: false)));
    }

    /// <summary>
    /// A class that extends a generic one has the members of that with its type arguments.
    /// </summary>
    [Fact]
    public void MemberOfAGenericBaseClass_HasItsTypeArguments()
    {
        var derived = TypeOf("TextRefProbe");
        var inherited = Assert.Single(TypeOf("RefProbeOf`1").Methods, static method => method.Name == "Probe");

        foreach (var member in new[] { TypeOf("IRefProbe").Methods[0], Function("Probe", TypeSymbol.String, Of(TypeSymbol.String, ReferenceKind.Ref)) })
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

    private static void AssertAnswers(Yes expected, FunctionSymbol first, FunctionSymbol second)
    {
        Assert.Equal(expected, Compare(first, second));
        Assert.Equal(expected, Compare(second, first));

        static Yes Compare(FunctionSymbol one, FunctionSymbol other)
            => (MemberSignatures.AreSame(one, other) ? Yes.Same : 0)
                | (MemberSignatures.AreSameButForReferenceKinds(one, other) ? Yes.SameButForReferenceKinds : 0)
                | (MemberSignatures.HaveSameParameters(one, other) ? Yes.SameParameters : 0)
                | (MemberSignatures.DifferOnlyInNull(one, other) ? Yes.DifferOnlyInNull : 0)
                | (MemberSignatures.HaveSameSlot(one, other) ? Yes.SameSlot : 0)
                | (MemberSignatures.AreAlikeButForNull(one, other) ? Yes.AlikeButForNull : 0);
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
        "LastType" => Function(name, TypeSymbol.Int, Of(TypeSymbol.String), Of(isOther ? TypeSymbol.Long : TypeSymbol.Int)),
        "LastNull" => Function(name, TypeSymbol.Int, Of(TypeSymbol.String), Of(isOther ? MaybeString : TypeSymbol.String)),
        "LastKind" => Function(name, TypeSymbol.Int, Of(TypeSymbol.String), Of(TypeSymbol.Int, isOther ? ReferenceKind.Out : ReferenceKind.Ref)),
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

    private static FunctionSymbol Function(string name, TypeSymbol returnType, params ParameterSymbol[] parameters)
        => new MethodSymbol(DeclaringType, name, parameters, returnType);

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

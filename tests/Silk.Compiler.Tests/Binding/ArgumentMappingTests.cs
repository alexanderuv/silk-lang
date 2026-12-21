using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Tests.Binding;

public sealed class ArgumentMappingTests
{
    private static readonly ParameterSymbol[] ThreeParameters =
    [
        new("a", TypeSymbol.Int, ordinal: 0),
        new("b", TypeSymbol.Int, ordinal: 1),
        new("c", TypeSymbol.Int, ordinal: 2),
    ];

    private static ArgumentMapping Map(params string?[] argumentNames) => ArgumentMapping.Map(ThreeParameters, argumentNames);

    private static ArgumentMappingError SingleError(ArgumentMapping mapping, ArgumentMappingErrorKind kind)
    {
        var error = Assert.Single(mapping.Errors);
        Assert.Equal(kind, error.Kind);
        Assert.False(mapping.Succeeded);
        return error;
    }

    [Fact]
    public void PositionalArguments_FillParametersFromTheLeft()
    {
        var mapping = Map(null, null, null);

        Assert.True(mapping.Succeeded);
        Assert.Equal<int>([0, 1, 2], mapping.ParameterForArgument);
        Assert.Equal<int>([0, 1, 2], mapping.ArgumentForParameter);
    }

    [Fact]
    public void NamedArguments_AfterPositional_MapByName()
    {
        var mapping = Map(null, "b", "c");

        Assert.True(mapping.Succeeded);
        Assert.Equal<int>([0, 1, 2], mapping.ParameterForArgument);
    }

    [Fact]
    public void AllNamedArguments_MapByName()
    {
        var mapping = Map("a", "b", "c");

        Assert.True(mapping.Succeeded);
        Assert.Equal<int>([0, 1, 2], mapping.ParameterForArgument);
    }

    [Fact]
    public void NamedArgumentInItsOwnPosition_MayBeFollowedByAPositionalOne()
    {
        var mapping = Map(null, "b", null);

        Assert.True(mapping.Succeeded);
        Assert.Equal<int>([0, 1, 2], mapping.ParameterForArgument);
    }

    [Fact]
    public void NamedArgumentsOutOfParameterOrder_MapButAreNotInParameterOrder()
    {
        var mapping = Map(null, "c", "b");

        Assert.True(mapping.Succeeded);
        Assert.Equal<int>([0, 2, 1], mapping.ParameterForArgument);
        Assert.Equal<int>([0, 2, 1], mapping.ArgumentForParameter);
    }

    [Fact]
    public void UnknownName_IsReported_AndLeavesItsIntendedParameterMissing()
    {
        Assert.Equal<ArgumentMappingError>(
            [new(ArgumentMappingErrorKind.UnknownName, 2, -1), new(ArgumentMappingErrorKind.MissingArgument, -1, 2)],
            Map(null, "b", "d").Errors);
    }

    [Fact]
    public void ParameterGivenTwice_IsReportedOnTheSecondArgument()
    {
        var mapping = Map(null, "b", "c", "b");
        var error = SingleError(mapping, ArgumentMappingErrorKind.ParameterAlreadyGiven);

        Assert.Equal(3, error.ArgumentIndex);
        Assert.Equal(1, error.ParameterIndex);
        Assert.Equal(1, mapping.ArgumentForParameter[1]);
    }

    [Fact]
    public void NamedArgumentForAPositionallyFilledParameter_IsReported()
    {
        Assert.Equal<ArgumentMappingError>(
            [new(ArgumentMappingErrorKind.ParameterAlreadyGiven, 1, 0), new(ArgumentMappingErrorKind.MissingArgument, -1, 1)],
            Map(null, "a", "c").Errors);
    }

    [Fact]
    public void PositionalAfterMisplacedNamed_IsReportedOnThePositionalArgument()
    {
        Assert.Equal<ArgumentMappingError>(
            [new(ArgumentMappingErrorKind.PositionalAfterMisplacedNamed, 1, -1), new(ArgumentMappingErrorKind.MissingArgument, -1, 0)],
            Map("b", null, "c").Errors);
    }

    [Fact]
    public void MissingArgument_IsReportedPerParameter()
    {
        var mapping = Map([null]);

        Assert.Equal<ArgumentMappingError>(
            [new(ArgumentMappingErrorKind.MissingArgument, -1, 1), new(ArgumentMappingErrorKind.MissingArgument, -1, 2)],
            mapping.Errors);
        Assert.Equal(-1, mapping.ArgumentForParameter[1]);
    }

    [Fact]
    public void TooManyArguments_IsReportedOnceOnTheFirstExtraArgument()
    {
        var error = SingleError(Map(null, null, null, null, null), ArgumentMappingErrorKind.TooMany);

        Assert.Equal(3, error.ArgumentIndex);
    }

    [Fact]
    public void OmittedTrailingParametersWithDefaults_AreNotMissing()
    {
        ParameterSymbol[] parameters =
        [
            new("a", TypeSymbol.Int, ordinal: 0),
            new("b", TypeSymbol.Int, ordinal: 1, hasDefault: true),
            new("c", TypeSymbol.Int, ordinal: 2, hasDefault: true),
        ];

        var mapping = ArgumentMapping.Map(parameters, [null]);

        Assert.True(mapping.Succeeded);
        Assert.Equal<int>([0, -1, -1], mapping.ArgumentForParameter);
    }

    [Fact]
    public void OmittedParameterWithoutDefault_IsMissingEvenWhenALaterOneHasADefault()
    {
        ParameterSymbol[] parameters =
        [
            new("a", TypeSymbol.Int, ordinal: 0),
            new("b", TypeSymbol.Int, ordinal: 1),
            new("c", TypeSymbol.Int, ordinal: 2, hasDefault: true),
        ];

        Assert.Equal<ArgumentMappingError>(
            [new(ArgumentMappingErrorKind.MissingArgument, -1, 1)],
            ArgumentMapping.Map(parameters, [null]).Errors);
    }

    [Fact]
    public void NoParametersAndNoArguments_Succeeds()
    {
        var mapping = ArgumentMapping.Map([], []);

        Assert.True(mapping.Succeeded);
    }

    // ---- vararg ----

    private static ArgumentMapping MapToVarargInTheMiddle(params string?[] argumentNames) => ArgumentMapping.Map(
    [
        new("a", TypeSymbol.Int, ordinal: 0),
        new("rest", TypeSymbol.Int, ordinal: 1, isVararg: true),
        new("c", TypeSymbol.Int, ordinal: 2),
    ], argumentNames);

    [Fact]
    public void VarargParameter_TakesEveryPositionalArgumentFromItsPositionOn()
    {
        var mapping = MapToVarargInTheMiddle(null, null, null, null, "c");

        Assert.True(mapping.Succeeded);
        Assert.Equal<int>([0, 1, 1, 1, 2], mapping.ParameterForArgument);
        Assert.Equal<int>([0, 1, 4], mapping.ArgumentForParameter);
    }

    [Fact]
    public void VarargParameter_MayReceiveNoArgument()
    {
        var mapping = MapToVarargInTheMiddle(null, "c");

        Assert.True(mapping.Succeeded);
        Assert.Equal<int>([0, 2], mapping.ParameterForArgument);
        Assert.Equal<int>([0, -1, 1], mapping.ArgumentForParameter);
    }

    [Fact]
    public void VarargParameter_MayBeFilledByNameAndByPositionInAnyOrder()
    {
        var mapping = MapToVarargInTheMiddle(null, "rest", null, "rest", "c");

        Assert.True(mapping.Succeeded);
        Assert.Equal<int>([0, 1, 1, 1, 2], mapping.ParameterForArgument);
        Assert.Equal<int>([0, 1, 4], mapping.ArgumentForParameter);
    }

    [Fact]
    public void ParameterAfterAVararg_IsNeverInItsOwnPosition()
    {
        var error = SingleError(MapToVarargInTheMiddle(null, null, "c", null), ArgumentMappingErrorKind.PositionalAfterMisplacedNamed);

        Assert.Equal(3, error.ArgumentIndex);
    }

    [Fact]
    public void ParameterAfterAVararg_IsNotFilledByPosition()
    {
        var error = SingleError(MapToVarargInTheMiddle(null, null, null), ArgumentMappingErrorKind.MissingArgument);

        Assert.Equal(2, error.ParameterIndex);
    }
}

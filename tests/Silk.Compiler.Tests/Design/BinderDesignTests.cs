using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Tests.Helpers;
using Binder = Silk.Compiler.Binding.Binder;

namespace Silk.Compiler.Tests.Design;

/// <summary>
/// Counts what the design of the binder is to get rid of. Each number may only fall, and a change that lowers one also
/// lowers it here, so that it can't rise again.
/// </summary>
/// <remarks>
/// The numbers come from the compiled code, where a type test or an assignment looks the same however it is written.
/// </remarks>
public sealed class BinderDesignTests
{
    private const int PlacesThatRemoveErrors = 12;
    private const int PlacesThatSwapCollectedErrors = 16;
    private const int PlacesThatAskForMetadata = 316;
    private const int FieldsOfBinder = 96;

    private static readonly string[] MethodsThatRemoveErrors =
    [
        nameof(DiagnosticBag.AddRangeExcept), nameof(DiagnosticBag.Remove), nameof(DiagnosticBag.RemoveIn), nameof(DiagnosticBag.Truncate),
    ];

    private static readonly List<Instruction> Binding =
    [
        .. typeof(Binder).Assembly.GetTypes().Where(static type => type.Namespace == typeof(Binder).Namespace).SelectMany(Instruction.In),
    ];

    /// <summary>
    /// An error is reported when it is certain, and is not taken back later.
    /// </summary>
    [Fact]
    public void Binding_RemovesErrorsInFewerPlaces()
    {
        var count = Binding.Count(static instruction =>
            instruction.Operand is MethodInfo method && method.DeclaringType == typeof(DiagnosticBag) && MethodsThatRemoveErrors.Contains(method.Name));

        AssertOnlyFalls(PlacesThatRemoveErrors, nameof(PlacesThatRemoveErrors), "places in Binding remove errors", count);
    }

    /// <summary>
    /// Code that is only tried out gets its own place for errors, instead of one that is put into a field for a while. To
    /// swap it and to put the old one back are two places.
    /// </summary>
    [Fact]
    public void Binding_SwapsTheCollectedErrorsInFewerPlaces()
    {
        var count = Binding.Count(static instruction =>
            instruction.Code == OpCodes.Stfld
            && instruction.Method is not ConstructorInfo
            && instruction.Operand is FieldInfo field
            && field.FieldType == typeof(DiagnosticBag)
            && !IsCapturedVariable(field));

        AssertOnlyFalls(PlacesThatSwapCollectedErrors, nameof(PlacesThatSwapCollectedErrors), "places in Binding swap the collected errors", count);
    }

    /// <summary>
    /// Symbols of Silk code and of .NET answer the same questions, so nobody has to ask which of them one is.
    /// </summary>
    [Fact]
    public void Binding_AsksInFewerPlacesWhetherASymbolComesFromMetadata()
    {
        var count = Binding.Count(static instruction => instruction.Operand switch
        {
            Type type => instruction.Code == OpCodes.Isinst && IsFromMetadata(type),
            MethodInfo { Name: nameof(Enumerable.OfType), IsGenericMethod: true } method => IsFromMetadata(method.GetGenericArguments()[^1]),
            _ => false,
        });

        AssertOnlyFalls(PlacesThatAskForMetadata, nameof(PlacesThatAskForMetadata), "places in Binding ask whether a symbol comes from metadata", count);
    }

    /// <summary>
    /// Every field is state that all files of the binder share. Constants and tables that never change are not counted.
    /// </summary>
    [Fact]
    public void Binder_HasFewerFields()
    {
        var count = typeof(Binder)
            .GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Count(static field => field is { IsLiteral: false } and not { IsStatic: true, IsInitOnly: true });

        AssertOnlyFalls(FieldsOfBinder, nameof(FieldsOfBinder), "fields are in Binder", count);
    }

    /// <summary>
    /// Whether <paramref name="field"/> is one that the C# compiler made for a variable that a lambda uses.
    /// </summary>
    private static bool IsCapturedVariable(FieldInfo field) => field.DeclaringType!.IsDefined(typeof(CompilerGeneratedAttribute));

    private static bool IsFromMetadata(Type type)
        => type.IsAssignableTo(typeof(Symbol)) && type.Namespace == typeof(MetadataTypeSymbol).Namespace;

    private static void AssertOnlyFalls(int allowed, string name, string what, int count)
    {
        Assert.True(count <= allowed, $"{count} {what}, and only {allowed} may: find a way without a new one.");
        Assert.True(count == allowed, $"Only {count} {what} now, so lower {name} from {allowed} to {count}.");
    }
}

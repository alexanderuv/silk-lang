using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Tests.Helpers;
using Binder = Silk.Compiler.Binding.Binder;
using InheritedMembers = Silk.Compiler.Binding.InheritedMembers;
using MemberComparison = Silk.Compiler.Binding.MemberComparison;
using MembersOfTypes = Silk.Compiler.Binding.MembersOfTypes;
using ProgramTypes = Silk.Compiler.Binding.ProgramTypes;
using RunningMembers = Silk.Compiler.Binding.RunningMembers;
using UnknownMembers = Silk.Compiler.Binding.UnknownMembers;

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
    private const int PlacesThatRemoveErrors = 5;
    private const int PlacesThatSwapCollectedErrors = 0;
    private const int PlacesThatAskForMetadata = 148;
    private const int FieldsOfBinder = 30;
    private const int QuestionsAboutInheritedMembers = 105;

    /// <summary>
    /// The methods that take errors out of the list, or leave them out when they copy it.
    /// </summary>
    private static readonly string[] MethodsThatRemoveErrors =
    [
        nameof(DiagnosticBag.AddRangeExcept),
        .. Instruction.In(typeof(DiagnosticBag))
            .Where(static instruction => instruction.Operand.DeclaringType == typeof(List<Diagnostic>)
                && (instruction.Operand.Name.StartsWith("Remove", StringComparison.Ordinal) || instruction.Operand.Name == "Clear"))
            .Select(static instruction => instruction.Method.Name),
    ];

    private static readonly List<Instruction> Binding =
    [
        .. typeof(Binder).Assembly.GetTypes()
            .Where(static type => $"{type.Namespace}.".StartsWith($"{typeof(Binder).Namespace}.", StringComparison.Ordinal))
            .SelectMany(Instruction.In),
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
    /// Code that is only tried out gets its own place for errors, instead of one that is put into a field or property for a while. To
    /// swap it and to put the old one back are two places.
    /// </summary>
    [Fact]
    public void Binding_SwapsTheCollectedErrorsInFewerPlaces()
    {
        var count = Binding.Count(static instruction =>
            instruction.Method is not ConstructorInfo
            && !IsSetterOfErrors(instruction.Method)
            && (IsSetterOfErrors(instruction.Operand) && !IsInit((MethodInfo)instruction.Operand)
                || instruction.Code == OpCodes.Stfld && IsFieldOfErrors((FieldInfo)instruction.Operand)));

        AssertOnlyFalls(PlacesThatSwapCollectedErrors, nameof(PlacesThatSwapCollectedErrors), "places in Binding swap the collected errors", count);
    }

    /// <summary>
    /// Symbols of Silk code and of .NET answer the same questions, so nobody has to ask which of them one is. A cast counts as
    /// well: it is where the answer to the opposite question is used.
    /// </summary>
    [Fact]
    public void Binding_AsksInFewerPlacesWhetherASymbolComesFromMetadata()
    {
        var count = Binding.Count(static instruction => instruction.Operand switch
        {
            Type type => (instruction.Code == OpCodes.Isinst || instruction.Code == OpCodes.Castclass) && IsFromMetadata(type),
            MethodInfo { Name: nameof(Enumerable.OfType) or nameof(Enumerable.Cast), IsGenericMethod: true } method => IsFromMetadata(method.GetGenericArguments()[^1]),
            _ => false,
        });

        AssertOnlyFalls(PlacesThatAskForMetadata, nameof(PlacesThatAskForMetadata), "places in Binding ask whether a symbol comes from metadata", count);
    }

    /// <summary>
    /// Every field is state that all files of the binder share. Constants are not counted.
    /// </summary>
    [Fact]
    public void Binder_HasFewerFields()
    {
        var count = typeof(Binder)
            .GetFields(Instruction.Declared)
            .Count(static field => !field.IsLiteral);

        AssertOnlyFalls(FieldsOfBinder, nameof(FieldsOfBinder), "fields are in Binder", count);
    }

    /// <summary>
    /// Whoever needs to know something about an inherited member asks for the result, not for each step to it. Overloads count one by one, and
    /// methods that the C# compiler makes don't count.
    /// </summary>
    [Fact]
    public void InheritedMembers_AnswersFewerQuestions()
    {
        var count = typeof(InheritedMembers)
            .GetMethods(Instruction.Declared)
            .Count(static method => (method.IsPublic || method.IsAssembly) && !method.IsDefined(typeof(CompilerGeneratedAttribute)));

        AssertOnlyFalls(QuestionsAboutInheritedMembers, nameof(QuestionsAboutInheritedMembers), "methods of InheritedMembers can be called from outside", count);
    }

    /// <summary>
    /// What a name means can be asked anywhere, also where the code is only tried out, so finding it reports nothing.
    /// </summary>
    [Theory]
    [InlineData(typeof(ProgramTypes))]
    [InlineData(typeof(UnknownMembers))]
    [InlineData(typeof(MemberComparison))]
    [InlineData(typeof(InheritedMembers))]
    [InlineData(typeof(RunningMembers))]
    [InlineData(typeof(MembersOfTypes))]
    public void ClassThatLooksUpNames_ReportsNothing(Type lookup)
        => Assert.DoesNotContain(Binding, instruction =>
            (instruction.Method.DeclaringType == lookup || instruction.Method.DeclaringType!.DeclaringType == lookup)
            && (instruction.Operand as Type ?? instruction.Operand.DeclaringType) == typeof(DiagnosticBag));

    private static bool IsSetterOfErrors(MemberInfo member)
        => member is MethodInfo { IsSpecialName: true } method
            && method.Name.StartsWith("set_", StringComparison.Ordinal)
            && method.GetParameters()[^1].ParameterType == typeof(DiagnosticBag);

    /// <summary>
    /// Whether <paramref name="setter"/> only runs while an object is created, which gives that object its own place for errors.
    /// </summary>
    private static bool IsInit(MethodInfo setter) => setter.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit));

    /// <summary>
    /// Whether <paramref name="field"/> holds errors, and is not one that the C# compiler made for a variable that a lambda uses.
    /// </summary>
    private static bool IsFieldOfErrors(FieldInfo field)
        => field.FieldType == typeof(DiagnosticBag) && !field.DeclaringType!.IsDefined(typeof(CompilerGeneratedAttribute));

    private static bool IsFromMetadata(Type type)
        => type.IsAssignableTo(typeof(Symbol)) && type.Namespace == typeof(MetadataTypeSymbol).Namespace;

    private static void AssertOnlyFalls(int allowed, string name, string what, int count)
    {
        Assert.True(count <= allowed, $"{count} {what}, and only {allowed} may: find a way without a new one.");
        Assert.True(count == allowed, $"Only {count} {what} now, so lower {name} from {allowed} to {count}.");
    }
}

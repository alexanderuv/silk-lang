using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// What runs for a member of an interface, and which methods .NET takes for one another.
/// </summary>
internal sealed partial class InheritedMembers
{
    /// <summary>
    /// Finds what runs for <paramref name="member"/>, one of an interface that <paramref name="type"/> has, on the objects of
    /// that class: a member of it or a base class, or else a default.
    /// </summary>
    /// <returns>The member, which can be abstract if it is one of a class, or <see langword="null"/> if the class leaves it out.</returns>
    public MemberSymbol? FindRunning(DeclaredTypeSymbol type, MemberSymbol member)
        => FindExplicitImplementation(type, member)
            ?? FindImplementation(type, member)
            ?? RunningMembers.FindDefaultAmong([.. type.AllInterfaces], member);

    /// <summary>
    /// Gets whether <paramref name="own"/>, a method or accessor of <paramref name="type"/> or a base class, is
    /// <paramref name="other"/> or overrides it, directly or not.
    /// </summary>
    public static bool Overrides(ClassSymbol type, FunctionSymbol own, FunctionSymbol other)
        => RunTheSame(type, own, other)
            || own.Overridden is { } overridden && Overrides(type, overridden, other);

    public static bool RunTheSame(ClassSymbol type, FunctionSymbol? first, FunctionSymbol? second)
        => first == second || first is MetadataMethod one && second is MetadataMethod other
            // An explicit implementation in an interface has a method apart with its body.
            && (one.DeclaringType == other.DeclaringType && one.Handle == other.Handle
                || !one.DeclaringType.IsInterface && !other.DeclaringType.IsInterface && type.DotNetBaseClass!.RunTheSame(one, other));

    /// <summary>
    /// Gets whether <paramref name="type"/> or one of its base classes before <paramref name="until"/> declares a virtual method
    /// that .NET takes for <paramref name="function"/>.
    /// </summary>
    private bool HasVirtualMethodLike(DeclaredTypeSymbol type, FunctionSymbol function, TypeSymbol? until)
    {
        foreach (var current in type.ProgramClasses.TakeWhile(current => current != until))
        {
            if (FunctionsNamed(current, function.Name).Any(own => own.IsVirtual && MemberSignatures.HaveSameSlot(own, function)))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Gets whether .NET would run a method or accessor for <paramref name="member"/>, one of an interface, that hides
    /// <paramref name="implementation"/> in a .NET base class of <paramref name="type"/>, although it says something else about
    /// null in the elements of its array. For .NET, the arrays have the same type.
    /// </summary>
    private bool IsHiddenByOtherArray(DeclaredTypeSymbol type, FunctionSymbol member, FunctionSymbol implementation)
    {
        return TypeOfValue(member) is ArrayTypeSymbol expected
            && implementation is MetadataMethod hidden
            && type is ClassSymbol { DotNetBaseClass: { } baseClass }
            && baseClass.LookupLevels.Types
                .SelectMany(static level => level)
                .TakeWhile(declaring => declaring != hidden.DeclaringType)
                .SelectMany(static declaring => declaring.Methods)
                .FirstOrDefault(own => own.IsVirtual && MemberSignatures.HaveSameSlot(own, member, baseClass.LookupLevels)) is { } hiding
            && TypeOfValue(hiding) is ArrayTypeSymbol actual
            && !expected.Accepts(actual);

        // That of a setter is its parameter.
        static TypeSymbol TypeOfValue(FunctionSymbol method)
            => (method.ReturnType == TypeSymbol.Unit && method.Parameters is [.., var value] ? value.Type : method.ReturnType).DotNetType;
    }
}

using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// Members of .NET types and values: calls of their methods and constructors, and why any other
/// member cannot be used.
/// </summary>
internal sealed partial class Binder
{
    // The subject of the error for an operator with an operand of a .NET type.
    private const string DotNetOperator = "An operator of a .NET type";

    /// <summary>
    /// Binds a member used as a value, which is not yet supported. A type or a namespace is no value.
    /// </summary>
    private BoundExpression BindMemberAccessExpression(MemberAccessExpression syntax, BindingContext context)
    {
        var meaning = ResolveMember(syntax, memberName: null, context);
        if (meaning is UnsupportedMember)
            return BindUnsupportedExpression(syntax);

        if (meaning is not null)
            ReportNotAValue(meaning, syntax);
        return new BoundErrorExpression(syntax);
    }

    /// <summary>
    /// Reports what is wrong with a member that is not called, whatever it is used for: one of
    /// <paramref name="type"/> that is not there, that no program can use, or that is static
    /// where one of a value is needed, or the other way around.
    /// </summary>
    /// <param name="syntax">The member and what is before its dot.</param>
    /// <param name="type">The type that is before the dot, or that the value there has.</param>
    /// <param name="isStatic">Whether the type is before the dot, and not a value.</param>
    /// <param name="context">The context of the member.</param>
    /// <returns>Whether it is wrong, and so has been reported.</returns>
    private bool ReportUnusableMember(MemberAccessExpression syntax, NamedType type, bool isStatic, BindingContext context)
    {
        if (isStatic && ReportTypeKeyword(syntax))
            return true;

        List<MetadataMethod> methods = [.. type.Levels
            .SelectMany(static level => level)
            .SelectMany(static declaring => declaring.Methods)
            .Where(method => IsNamed(method, syntax.Name))];
        if (methods.Count == 0)
            return !HasOtherUsableMember(type, syntax);

        if (methods.Exists(method => method.IsStatic == isStatic))
            return false;

        ReportWrongKind(syntax, type, isStatic, context);
        return true;
    }

    /// <summary>
    /// Reports that a method is static but used through a value, or the other way around (rule 5.5.11).
    /// </summary>
    private void ReportWrongKind(MemberAccessExpression syntax, NamedType type, bool isStatic, BindingContext context)
    {
        if (isStatic)
            _diagnostics.Report(DiagnosticDescriptors.Binder.MemberIsNotStatic, syntax.MemberName.Span, type.Name, syntax.Name);
        else
            _diagnostics.Report(DiagnosticDescriptors.Binder.MemberIsStatic, syntax.MemberName.Span, NameBeforeDot(type, context), syntax.Name);
    }

    /// <summary>
    /// Gets a name that leads to <paramref name="type"/> before a dot: its simple name, or its
    /// full one where the simple name means a variable, another type or nothing.
    /// </summary>
    private string NameBeforeDot(NamedType type, BindingContext context)
    {
        var isFoundByItsName = context.Scope.LookupValue(type.Name) is not (VariableSymbol or ParameterSymbol)
            && LookUpType(type.Name) is { Types: [var only] }
            && only.Type == type.Type;
        return isFoundByItsName ? type.Name : type.FullName;
    }

    /// <summary>
    /// Reports <c>Type.self</c>, the type's <c>System.Type</c> object, and <c>Type.init</c>, its
    /// constructor (rule 5.5.8), which are not members of the type and not yet supported.
    /// </summary>
    /// <returns>Whether <paramref name="syntax"/>, a member of a type, is one of them.</returns>
    private bool ReportTypeKeyword(MemberAccessExpression syntax)
    {
        if (!IsTypeKeyword(syntax.Name))
            return false;

        ReportUnsupported(syntax.Span, $"'Type.{syntax.Name}'");
        return true;
    }

    private static bool IsTypeKeyword(string name) => name is "self" or "init";

    /// <summary>
    /// Binds a call whose callee is the member <paramref name="callee"/> of a value, type or
    /// namespace: a method, or the constructors of the type of that name.
    /// </summary>
    private BoundExpression BindCallOfMember(CallExpression syntax, MemberAccessExpression callee, BindingContext context)
    {
        switch (ResolveTarget(callee, context))
        {
            case NamespaceMeaning @namespace:
                switch (ResolveInNamespace(@namespace, callee, memberName: null))
                {
                    case NamedType type:
                        return BindConstructorCall(syntax, callee.MemberName.Span, type, context);
                    case { } meaning:
                        ReportNotAValue(meaning, callee);
                        break;
                }

                break;
            case NamedType type:
                return FindNestedType(type, callee.Name) is { } nested
                    ? BindConstructorCall(syntax, callee.MemberName.Span, nested, context)
                    : BindMethodCall(syntax, callee, type, receiver: null, context);
            // The type of a value that `?.` is applied to is not looked into, because it says nothing yet about null.
            case ValueMeaning when callee.IsSafeNavigation:
                ReportUnsupported(callee.Span, "Calling a member");
                break;
            case ValueMeaning { Value: var receiver } when CheckHasValue(receiver):
                return BindMethodCall(syntax, callee, NamedTypeOf(receiver.Type), receiver, context);
        }

        return new BoundErrorExpression(syntax);
    }

    /// <summary>
    /// Binds a call of the method that <paramref name="callee"/> names, of
    /// <paramref name="receiver"/> or of the type itself. The candidates are the methods of the
    /// name in the lookup levels of the type, without those of the wrong kind (rules 4.17.6 and 5.5.11).
    /// </summary>
    /// <param name="syntax">The call.</param>
    /// <param name="callee">The method and what is before its dot.</param>
    /// <param name="type">The type of the receiver, or the type that is before the dot.</param>
    /// <param name="receiver">The value the method is called on, or <see langword="null"/> for a static method.</param>
    /// <param name="context">The context at the call.</param>
    private BoundExpression BindMethodCall(
        CallExpression syntax, MemberAccessExpression callee, NamedType type, BoundExpression? receiver, BindingContext context)
    {
        var isStatic = receiver is null;
        if (isStatic && ReportTypeKeyword(callee))
            return new BoundErrorExpression(syntax);

        List<ImmutableArray<MetadataMethod>> methods = [.. type.Levels
            .Select(level => level.SelectMany(static declaring => declaring.Methods).Where(method => IsNamed(method, callee.Name)).ToImmutableArray())];
        var candidates = SplitCandidates(methods.Select(level => level.Where(method => method.IsStatic == isStatic)));
        if (!candidates.Levels.IsEmpty)
            return BindCallOfCandidates(syntax, callee.MemberName.Span, candidates, receiver, context);

        if (!candidates.Unusable.IsEmpty)
            ReportUnusableCandidates(syntax, callee.MemberName.Span, candidates.Unusable);
        else if (methods.Exists(static level => !level.IsEmpty))
            ReportWrongKind(callee, type, isStatic, context);
        else if (HasOtherUsableMember(type, callee))
            ReportUnsupported(callee.Span, "Calling a member");

        return new BoundErrorExpression(syntax);
    }

    /// <summary>
    /// Binds a call of a constructor of <paramref name="type"/>, which the call names at
    /// <paramref name="name"/>.
    /// </summary>
    private BoundExpression BindConstructorCall(CallExpression syntax, TextSpan name, NamedType type, BindingContext context)
    {
        if (type.Definition?.Obstacle is { } obstacle)
        {
            ReportUnsupported(name, DescribeType(obstacle));
            return new BoundErrorExpression(syntax);
        }

        if (FindReasonNotToCreate(type, syntax.Arguments.Count) is { } reason)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.CannotCreateType, name, type.Name, reason);
            return new BoundErrorExpression(syntax);
        }

        var constructors = SplitCandidates([ConstructorsOf(type)]);
        if (!constructors.Levels.IsEmpty)
            return BindCallOfCandidates(syntax, name, constructors, receiver: null, context);

        ReportUnusableCandidates(syntax, name, constructors.Unusable);
        return new BoundErrorExpression(syntax);
    }

    /// <summary>
    /// Gets the candidates of a call of a name that both <paramref name="functions"/> and
    /// <paramref name="types"/> have: the functions, and the constructors at the level where the
    /// type is found (rule 6.26.2).
    /// </summary>
    private static Candidates CandidatesOf(IEnumerable<FunctionLevel> functions, TypeLookup types)
        => SplitCandidates(functions
            .Append(new FunctionLevel(types.Level, types.Types.SelectMany(ConstructorsOf)))
            .OrderBy(static level => level.Level)
            .GroupBy(static level => level.Level, static level => level.Functions, static (_, functions) => functions.SelectMany(static f => f))) with
        {
            UnresolvedType = types.IsAmbiguous || types.IsErroneous ? types : null,
        };

    /// <summary>
    /// Gets the public constructors of <paramref name="type"/>, those that no program can use
    /// included, or none if the type cannot be created. A struct that declares none without
    /// parameters has one that gives its zero value (rule 10.12.1).
    /// </summary>
    private static IEnumerable<FunctionSymbol> ConstructorsOf(NamedType type)
    {
        if (type.Definition is not { Obstacle: null, Kind: MetadataTypeKind.Class or MetadataTypeKind.Struct } definition)
            return [];

        var declared = definition.Methods.Where(static method => method.IsConstructor);
        return HasZeroValueConstructor(type) && !definition.HasRequiredMembers ? [.. declared, new ZeroValueConstructor(definition)] : declared;
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> is a struct, but not a primitive type, that declares
    /// no constructor without parameters.
    /// </summary>
    private static bool HasZeroValueConstructor(NamedType type)
        => type is { Type: MetadataTypeSymbol, Definition: { Kind: MetadataTypeKind.Struct } definition }
            && !definition.Methods.Any(static method => method is { IsConstructor: true, Parameters: [] });

    /// <summary>
    /// Gets whether a call with <paramref name="argumentCount"/> arguments may create <paramref name="type"/>.
    /// </summary>
    private static bool CanCreate(NamedType type, int argumentCount)
        => type.Definition is { Obstacle: null } && FindReasonNotToCreate(type, argumentCount) is null;

    /// <summary>
    /// Gets why <paramref name="type"/> cannot be created with <paramref name="argumentCount"/>
    /// arguments, whatever they are, or <see langword="null"/> if it may be.
    /// </summary>
    private static string? FindReasonNotToCreate(NamedType type, int argumentCount)
    {
        const string NoConstructor = "it has no public constructor";
        if (type.Definition is not { } definition)
            return NoConstructor;

        switch (definition.Kind)
        {
            case MetadataTypeKind.Interface:
                return "it is an interface";
            case MetadataTypeKind.StaticClass:
                return "it is a static class";
            case MetadataTypeKind.AbstractClass:
                return "it is an abstract class";
            case MetadataTypeKind.Enum:
                return "it is an enum";
        }

        // The zero value of a struct with required members does not have them set.
        var hasConstructor = ConstructorsOf(type).Any();
        if (definition.HasRequiredMembers && HasZeroValueConstructor(type) && (argumentCount == 0 || !hasConstructor))
            return MemberObstacle.RequiredMembers.Text;

        return hasConstructor ? null : NoConstructor;
    }

    /// <summary>
    /// Splits the functions of each lookup level into those that can be called, without the
    /// levels that have none, and the .NET methods that no program can use.
    /// </summary>
    private static Candidates SplitCandidates(IEnumerable<IEnumerable<FunctionSymbol>> levels)
    {
        var unusable = ImmutableArray.CreateBuilder<MetadataMethod>();
        var usable = ImmutableArray.CreateBuilder<ImmutableArray<FunctionSymbol>>();
        foreach (var level in levels)
        {
            var candidates = ImmutableArray.CreateBuilder<FunctionSymbol>();
            foreach (var function in level)
            {
                if (function is MetadataMethod { Obstacle: not null } method)
                    unusable.Add(method);
                else
                    candidates.Add(function);
            }

            if (candidates.Count > 0)
                usable.Add(candidates.DrainToImmutable());
        }

        return new Candidates(usable.DrainToImmutable(), unusable.DrainToImmutable());
    }

    /// <summary>
    /// Reports a call for which there are only methods that no program can use. Its arguments
    /// say nothing more than the missing feature does, so they are not bound.
    /// </summary>
    private void ReportUnusableCandidates(CallExpression syntax, TextSpan name, ImmutableArray<MetadataMethod> unusable)
    {
        var fitting = FittingByArityAndNames(unusable, ArgumentNames(syntax.Arguments));
        var blocked = LeastBlocked(fitting.Count > 0 ? fitting.Select(static fit => (MetadataMethod)fit.Function) : unusable);
        ReportObstacle(name, blocked.DeclaringType, blocked.MemberName, blocked.Obstacle!);
    }

    /// <summary>
    /// Gets whether <paramref name="type"/>, which has no public method of the name, has
    /// another member of it that a program will be able to use, and otherwise reports why it
    /// cannot be used.
    /// </summary>
    private bool HasOtherUsableMember(NamedType type, MemberAccessExpression syntax)
    {
        var name = syntax.MemberName.Span;
        if (FindMember(type, syntax.Name) is var (declaring, member))
        {
            switch (member)
            {
                case { IsPublic: false }:
                    _diagnostics.Report(DiagnosticDescriptors.Binder.InaccessibleMember, name, member.Name, member.Visibility);
                    return false;
                case { Kind: MetadataMemberKind.Event }:
                    ReportObstacle(name, declaring, member.Name, MemberObstacle.Events);
                    return false;
                case { Kind: MetadataMemberKind.GenericNestedType }:
                    ReportObstacle(name, declaring, member.Name, MemberObstacle.GenericTypes);
                    return false;
                default:
                    return true;
            }
        }

        // The member may be one of a base type that the references do not have.
        if (type.Definition is { LookupLevels.Missing: { } missing } definition)
            ReportObstacle(name, definition, syntax.Name, missing);
        else
            _diagnostics.Report(DiagnosticDescriptors.Binder.UnknownMember, name, type.Name, syntax.Name);
        return false;
    }

    /// <summary>
    /// Reports that no program can use <paramref name="member"/> of <paramref name="type"/>.
    /// </summary>
    private void ReportObstacle(TextSpan name, MetadataTypeSymbol type, string member, MemberObstacle obstacle)
    {
        switch (obstacle.Kind)
        {
            case MemberObstacleKind.NeedsFeature:
                _diagnostics.Report(DiagnosticDescriptors.Binder.MemberNeedsUnsupportedFeature, name, type.SilkName, member, obstacle.Text);
                break;
            case MemberObstacleKind.CannotBeUsed:
                _diagnostics.Report(DiagnosticDescriptors.Binder.UnusableMember, name, type.SilkName, member, obstacle.Text);
                break;
            case MemberObstacleKind.CannotBeCreated:
                _diagnostics.Report(DiagnosticDescriptors.Binder.CannotCreateType, name, type.SilkName, obstacle.Text);
                break;
            case MemberObstacleKind.NeedsReference:
                _diagnostics.Report(DiagnosticDescriptors.Binder.TypeNotReferenced, name, obstacle.Text, obstacle.Assembly ?? "");
                break;
            case MemberObstacleKind.NeedsOtherVersion:
                _diagnostics.Report(DiagnosticDescriptors.Binder.TypeNotInReferencedVersion, name, obstacle.Text, obstacle.Assembly ?? "");
                break;
            default:
                throw new UnreachableException($"Unexpected obstacle '{obstacle.Kind}'.");
        }
    }

    /// <summary>
    /// Gets whether <paramref name="method"/> is called by the name <paramref name="name"/>.
    /// </summary>
    private static bool IsNamed(MetadataMethod method, string name) => method.Name == name && !method.IsSpecialName;

    /// <summary>
    /// Gets whether values of <paramref name="type"/> come only from .NET: a type of a
    /// reference assembly that is not a primitive type, or an array.
    /// </summary>
    private static bool IsDotNetType(TypeSymbol type) => type is MetadataTypeSymbol or ArrayTypeSymbol;

    /// <summary>
    /// Gets whether <paramref name="function"/> creates a value of a .NET type.
    /// </summary>
    private static bool IsConstructor(FunctionSymbol function) => function is ZeroValueConstructor or MetadataMethod { IsConstructor: true };
}

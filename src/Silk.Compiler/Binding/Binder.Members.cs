using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// Types named in expressions, and their members: calls of the static methods of .NET types,
/// and why any other member cannot be used.
/// </summary>
internal sealed partial class Binder
{
    // The subject of the error for an operator with an operand of a .NET type.
    private const string DotNetOperator = "An operator of a .NET type";

    /// <summary>
    /// Finds the type <paramref name="name"/> refers to in an expression: a built-in type or
    /// one of its aliases, or else a public type of the namespace <c>System</c>, whatever
    /// number of type parameters it has.
    /// </summary>
    private NamedType? FindType(string name)
    {
        // The type `Nothing` is not in scope, because it cannot be written yet, so it is found by its name.
        if ((name == TypeSymbol.Nothing.Name ? TypeSymbol.Nothing : _topLevelScope.LookupType(name)) is { } builtIn)
            return new NamedType(builtIn.Name, builtIn is PrimitiveTypeSymbol { HasValue: true } primitive ? _core.GetPrimitive(primitive) : null);

        var type = _core.References.FindType("System", name) ?? _core.References.FindGenericType("System", name);
        return type is null ? null : new NamedType(type.SilkName, type);
    }

    /// <summary>
    /// Finds the type that <paramref name="syntax"/> names before the dot. A variable or
    /// parameter of that name comes first (rule 6.26.3). Until members of values are supported,
    /// the type is not tried when the value has no such member. <c>?.</c> needs a value (rule
    /// 5.5.8).
    /// </summary>
    /// <returns>The type, or <see langword="null"/> if what is before the dot is not the name of one.</returns>
    private NamedType? FindTypeBeforeDot(MemberAccessExpression syntax, BindingContext context)
        => !syntax.IsSafeNavigation
            && syntax.Target is IdentifierExpression identifier
            && context.Scope.LookupValue(identifier.Name) is not (VariableSymbol or ParameterSymbol)
                ? FindType(identifier.Name)
                : null;

    /// <summary>
    /// Binds a member used as a value, which is not yet supported.
    /// </summary>
    private BoundExpression BindMemberAccessExpression(MemberAccessExpression syntax, BindingContext context)
        => ReportUnusableMember(syntax, context) ? new BoundErrorExpression(syntax) : BindUnsupportedExpression(syntax);

    /// <summary>
    /// Reports what is wrong with a member that is not called, whatever it is used for: an
    /// error in what is before the dot, or a member of a type that is not there or that no
    /// program can use.
    /// </summary>
    /// <returns>Whether it is wrong, and so has been reported.</returns>
    private bool ReportUnusableMember(MemberAccessExpression syntax, BindingContext context)
    {
        if (FindTypeBeforeDot(syntax, context) is not { } type)
            return BindExpression(syntax.Target, context).Type == TypeSymbol.Error;

        return ReportTypeKeyword(syntax)
            || !type.Levels.Any(level => level.Any(declaring => declaring.Methods.Any(method => IsNamed(method, syntax.Name))))
            && !HasOtherUsableMember(type, syntax);
    }

    /// <summary>
    /// Reports <c>Type.self</c>, the type's <c>System.Type</c> object, and <c>Type.init</c>, its
    /// constructor (rule 5.5.8), which are not members of the type and not yet supported.
    /// </summary>
    /// <returns>Whether <paramref name="syntax"/>, a member of a type, is one of them.</returns>
    private bool ReportTypeKeyword(MemberAccessExpression syntax)
    {
        if (syntax.Name is not ("self" or "init"))
            return false;

        ReportUnsupported(syntax.Span, $"'Type.{syntax.Name}'");
        return true;
    }

    /// <summary>
    /// Binds a call of the member <paramref name="callee"/> names of <paramref name="type"/>. The
    /// candidates are the static methods of the name, in the lookup levels of the type (rules
    /// 4.17.6 and 5.5.11).
    /// </summary>
    private BoundExpression BindStaticCall(CallExpression syntax, MemberAccessExpression callee, NamedType type, BindingContext context)
    {
        if (syntax.TrailingLambda is not null)
        {
            ReportUnsupported(syntax.TrailingLambda.Span, "A trailing lambda");
            return new BoundErrorExpression(syntax);
        }

        if (ReportTypeKeyword(callee))
            return new BoundErrorExpression(syntax);

        var name = callee.MemberName.Span;
        List<ImmutableArray<MetadataMethod>> methods = [.. type.Levels
            .Select(level => level.SelectMany(static declaring => declaring.Methods).Where(method => IsNamed(method, callee.Name)).ToImmutableArray())];
        ImmutableArray<ImmutableArray<FunctionSymbol>> levels = [.. methods
            .Select(static level => level.Where(static method => method is { IsStatic: true, Obstacle: null }).ToImmutableArray<FunctionSymbol>())
            .Where(static level => !level.IsEmpty)];
        ImmutableArray<MetadataMethod> unusable = [.. methods
            .SelectMany(static level => level)
            .Where(static method => method is { IsStatic: true, Obstacle: not null })];
        if (!levels.IsEmpty)
            return BindCallOfCandidates(syntax, name, levels, unusable, context);

        // Without a candidate, the arguments say nothing more than the missing feature does.
        if (!unusable.IsEmpty)
        {
            var fitting = FittingByArityAndNames(unusable, ArgumentNames(syntax.Arguments));
            var blocked = LeastBlocked(fitting.Count > 0 ? fitting.Select(static fit => (MetadataMethod)fit.Function) : unusable);
            ReportObstacle(name, blocked.DeclaringType, blocked.Name, blocked.Obstacle!);
        }
        else if (methods.Exists(static level => !level.IsEmpty))
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.MemberIsNotStatic, name, type.Name, callee.Name);
        }
        else if (HasOtherUsableMember(type, callee))
        {
            ReportUnsupported(callee.Span, "Calling a member");
        }

        return new BoundErrorExpression(syntax);
    }

    /// <summary>
    /// Gets whether <paramref name="type"/>, which has no public method of the name, has
    /// another member of it that a program will be able to use, and otherwise reports why it
    /// cannot be used.
    /// </summary>
    private bool HasOtherUsableMember(NamedType type, MemberAccessExpression syntax)
    {
        var name = syntax.MemberName.Span;
        foreach (var declaring in type.Levels.SelectMany(static level => level))
        {
            switch (declaring.FindOtherMember(syntax.Name))
            {
                case null:
                    continue;
                case { IsPublic: false } member:
                    _diagnostics.Report(DiagnosticDescriptors.Binder.InaccessibleMember, name, member.Name, member.Visibility);
                    return false;
                case { Kind: MetadataMemberKind.Event } member:
                    ReportObstacle(name, declaring, member.Name, MemberObstacle.Events);
                    return false;
                case { Kind: MetadataMemberKind.GenericNestedType } member:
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
    /// A type named in an expression.
    /// </summary>
    /// <param name="Name">The name the type has in Silk, whatever alias the program used.</param>
    /// <param name="Definition">The .NET type, or <see langword="null"/> for <c>Unit</c> and <c>Nothing</c>, which stand for none.</param>
    private sealed record NamedType(string Name, MetadataTypeSymbol? Definition)
    {
        /// <summary>Gets the lookup levels of the members of the type, innermost first.</summary>
        public ImmutableArray<ImmutableArray<MetadataTypeSymbol>> Levels => Definition?.LookupLevels.Types ?? [];
    }
}

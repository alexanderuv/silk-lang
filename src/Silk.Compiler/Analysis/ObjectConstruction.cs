using System.Collections.Immutable;
using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Analysis;

/// <summary>
/// The rules for the code that creates an object of a type: a property can be read once it is assigned, the object can be used in any
/// other way once every one is, a <c>let</c> is assigned once, and a constructor leaves none unassigned. A use of a member that a
/// subclass can override is a warning.
/// </summary>
/// <remarks>
/// <see cref="FlowAnalysis"/> follows the code, and says here what happens on the paths, each time with what is assigned there. It does
/// so once for each place, so what is reported or recorded here stays.
/// </remarks>
/// <param name="diagnostics">Where to report.</param>
/// <param name="type">The type.</param>
/// <param name="isDelegated">Whether the code is that of a constructor with <c>self(...)</c> in its header.</param>
internal sealed class ObjectConstruction(DiagnosticBag diagnostics, BoundDeclaredType type, bool isDelegated)
{
    // Where the object, or a property of it, that is not assigned yet has been reported as used. A compound assignment
    // calls the getter and the setter of a property that it names once.
    private readonly HashSet<TextSpan> _reportedUses = [];

    // Where a member that a subclass can override has been reported as used. A compound assignment uses it twice.
    private readonly HashSet<TextSpan> _reportedOverridable = [];

    private readonly HashSet<BoundCallExpression> _firstAssignments = [];
    private readonly HashSet<PropertySymbol> _unassigned = [];

    // Whether the object may be one of a subclass, whose overrides then run too early.
    private readonly bool _mayRunOverrides = type.Symbol is ClassSymbol { CanBeExtended: true };

    /// <summary>
    /// Gets the properties that must be assigned, in source order.
    /// </summary>
    public ImmutableArray<PropertySymbol> Properties => type.PropertiesToAssign;

    /// <summary>
    /// Gets those of <see cref="FlowAnalysisResult.FirstAssignments"/> that the code has.
    /// </summary>
    public IReadOnlySet<BoundCallExpression> FirstAssignments => _firstAssignments;

    /// <summary>
    /// Gets those of <see cref="FlowAnalysisResult.UnassignedProperties"/> that the code has.
    /// </summary>
    public IReadOnlySet<PropertySymbol> UnassignedProperties => _unassigned;

    /// <summary>
    /// Checks that <paramref name="property"/> is assigned where it is read.
    /// </summary>
    public void Read(PropertySymbol property, TextSpan span, IAssignedValues assigned)
    {
        // One of an object that exists, or of a base class, counts as assigned.
        if (assigned.IsAssigned(property))
            return;

        diagnostics.Report(DiagnosticDescriptors.Binder.PropertyUsedBeforeAssigned, span, property.Name);
        _reportedUses.Add(span);
        _unassigned.Add(property);
    }

    /// <summary>
    /// Checks that <paramref name="property"/>, if it is a <c>let</c>, is not assigned again.
    /// </summary>
    public void Assign(PropertySymbol property, TextSpan span, IAssignedValues assigned)
    {
        // Every other assignment of it may be the one to leave out.
        if (assigned.IsReachable && !property.IsMutable && assigned.MayBeAssigned(property))
        {
            diagnostics.Report(DiagnosticDescriptors.Binder.LetAlreadyAssigned, span, property.Name,
                isDelegated ? "; declare it with 'var' to allow changes" : "");
        }
    }

    /// <summary>
    /// Checks that every property is assigned where <paramref name="syntax"/> uses the object in
    /// a way that may need all of them, or reports the first one that is not.
    /// </summary>
    public void Use(SyntaxNode syntax, IAssignedValues assigned)
    {
        if (FindUnassigned(assigned).FirstOrDefault() is not { } property)
            return;

        var (name, span) = NameOf(syntax);
        if (_reportedUses.Add(span))
            diagnostics.Report(DiagnosticDescriptors.Binder.UsedBeforeObjectAssigned, span, name, property.Name);
    }

    /// <summary>
    /// Checks <paramref name="call"/>, of a member of the object, after its arguments. A generated setter only assigns its property, and a
    /// getter only reads it unless the program writes one of the accessors. Any other member may use the whole object.
    /// </summary>
    public void Call(BoundCallExpression call, IAssignedValues assigned)
    {
        if (ReadsInheritedProperty(call))
        {
            // The base constructor has assigned it.
        }
        else if (FindStored(call) is not var (property, isAssigned))
        {
            Use(call.Syntax, assigned);
        }
        else if (!isAssigned)
        {
            Read(property, NameOf(call.Syntax).Span, assigned);
        }
        else
        {
            Assign(property, NameOf(call.Syntax).Span, assigned);

            // One that only counts as assigned after an error, such as a read that came too early, has no value yet either.
            if (property.CanBeOverridden && Properties.Contains(property) && !(assigned.IsAssigned(property) && assigned.MayBeAssigned(property)))
            {
                _firstAssignments.Add(call);
                return;
            }
        }

        if (assigned.IsReachable)
            WarnIfOverridable(call);
    }

    /// <summary>
    /// Checks that every property is assigned where <paramref name="constructor"/> ends.
    /// </summary>
    /// <param name="constructor">The constructor.</param>
    /// <param name="end">The <c>return</c>, or <see langword="null"/> at the end of the body.</param>
    /// <param name="assigned">What is assigned there.</param>
    public void End(ConstructorSymbol constructor, SyntaxNode? end, IAssignedValues assigned)
    {
        foreach (var property in FindUnassigned(assigned))
        {
            _unassigned.Add(property);
            if (constructor.Syntax is { } syntax)
                diagnostics.Report(DiagnosticDescriptors.Binder.ConstructorLeavesPropertyUnassigned, end?.Span ?? syntax.InitKeyword.Span, property.Name);
            else
                diagnostics.Report(DiagnosticDescriptors.Binder.PropertyNotInitialized, property.DeclaredAt, property.Name, AdviceFor(property));
        }

        // One that is assigned on some paths is meant to have a value.
        string AdviceFor(PropertySymbol property)
            => !assigned.MayBeAssigned(property) && ModifierAdvice.ToMarkAbstract(property) is { } advice ? $", or {advice}" : "";
    }

    /// <summary>
    /// Finds the property that <paramref name="call"/>, of a member of the object, does no more with than to assign it, or else to read it.
    /// </summary>
    public static (PropertySymbol Property, bool IsAssigned)? FindStored(BoundCallExpression call)
        => call.Function is AccessorSymbol { IsGenerated: true, Property: var property } accessor
            && (accessor == property.Setter || !property.HasCustomAccessor)
            ? (property, accessor == property.Setter)
            : null;

    /// <summary>
    /// Gets the function or member, or the <c>self</c>, that <paramref name="syntax"/> uses, and where it is named.
    /// </summary>
    public static (string Name, TextSpan Span) NameOf(SyntaxNode syntax) => syntax switch
    {
        AssignmentStatement assignment => NameOf(assignment.Target),
        UnaryExpression increment => NameOf(increment.Operand),
        CallExpression call => NameOf(call.Callee),
        ParenthesizedExpression parenthesized => NameOf(parenthesized.Expression),
        MemberAccessExpression member => (member.Name, member.MemberName.Span),
        IdentifierExpression identifier => (identifier.Name, identifier.Identifier.Span),
        _ => ("self", syntax.Span),
    };

    // Where no path gets to, every property counts as assigned.
    private IEnumerable<PropertySymbol> FindUnassigned(IAssignedValues assigned)
        => Properties.Where(property => !assigned.IsAssigned(property));

    /// <summary>
    /// Gets whether <paramref name="call"/> reads a property of a base class. The base constructor has run, so it can be read before the
    /// properties of the type are assigned. A default property of an interface has no value of its own, and may read those of the type.
    /// </summary>
    private bool ReadsInheritedProperty(BoundCallExpression call)
        => call.Property is { DeclaringType.IsInterface: false }
            || call.Function is AccessorSymbol { Property: var property } && call.Function == property.Getter && property.DeclaringType != type.Symbol && property.DeclaringType is not InterfaceSymbol;

    /// <summary>
    /// Reports <paramref name="call"/> if it runs the override of a subclass, whose own properties are not assigned yet. A use that is an
    /// error is not reported again.
    /// </summary>
    private void WarnIfOverridable(BoundCallExpression call)
    {
        if (!_mayRunOverrides || call.IsSuperCall)
            return;

        var name = call.Function switch
        {
            MethodSymbol { CanBeOverridden: true } method => method.Name,
            AccessorSymbol { Property: { CanBeOverridden: true } property } => property.Name,
            MetadataMethod { IsVirtual: true, IsFinal: false } method => IsAccessorOfIndexer(method) ? MetadataIndexer.SilkName
                // The name of any other accessor is that of the property after 'get_' or 'set_'.
                : method.IsSpecialName ? method.Name[4..]
                : method.Name,
            _ => null,
        };

        // A call that the program does not write, such as that of the setter that stores a changed copy of a struct
        // back, or of 'ToString' in a string template, names something else.
        if (name is null || FindMemberOfSelf(call.Syntax) is not ({ } used, var span) || used != name)
            return;
        if (!_reportedUses.Contains(span) && !_reportedUses.Contains(NameOf(call.Syntax).Span) && _reportedOverridable.Add(span))
            diagnostics.Report(DiagnosticDescriptors.Binder.OverridableMemberInConstruction, span, name);

        // The accessors of an indexer also take its arguments, and a setter takes the value.
        static bool IsAccessorOfIndexer(MetadataMethod method)
            => method.IsSpecialName && method.Parameters.Count > (method.ReturnType == TypeSymbol.Unit ? 1 : 0);
    }

    /// <summary>
    /// Finds the member of <c>self</c> that <paramref name="syntax"/> calls, reads or assigns, and where it is named:
    /// <c>Item</c> in <c>self.Item = item</c>. A subscript has no name, and is found at its <c>[</c>. There is none in
    /// <c>self.Item.Count = 1</c>, which assigns a member of another value.
    /// </summary>
    private static (string? Name, TextSpan Span) FindMemberOfSelf(SyntaxNode syntax) => syntax switch
    {
        AssignmentStatement assignment => FindMemberOfSelf(assignment.Target),
        UnaryExpression increment => FindMemberOfSelf(increment.Operand),
        CallExpression call => FindMemberOfSelf(call.Callee),
        ParenthesizedExpression parenthesized => FindMemberOfSelf(parenthesized.Expression),
        MemberAccessExpression member when IsSelf(member.Target) => (member.Name, member.MemberName.Span),
        IndexExpression subscript when IsSelf(subscript.Target) => (MetadataIndexer.SilkName, subscript.OpenBracket.Span),
        IdentifierExpression identifier => (identifier.Name, identifier.Identifier.Span),
        _ => (null, syntax.Span),
    };

    private static bool IsSelf(Expression expression)
        => expression is SelfExpression || expression is ParenthesizedExpression parenthesized && IsSelf(parenthesized.Expression);
}

/// <summary>
/// What is known about the values that may not be assigned yet at one point of the code.
/// </summary>
internal interface IAssignedValues
{
    /// <summary>
    /// Gets whether a path gets here.
    /// </summary>
    bool IsReachable { get; }

    /// <summary>
    /// Gets whether <paramref name="value"/> is assigned on every path. One that was not declared without a value is.
    /// </summary>
    bool IsAssigned(ValueSymbol value);

    /// <summary>
    /// Gets whether <paramref name="value"/>, a <c>let</c> or a property, is assigned on at least one path.
    /// </summary>
    bool MayBeAssigned(ValueSymbol value);
}

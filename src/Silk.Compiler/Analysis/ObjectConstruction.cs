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
/// The rules for the code that creates an object: what may use the object before all its properties are assigned, and
/// what a constructor has to assign. <see cref="FlowAnalysis"/> says what happens on the paths, once for each place.
/// </summary>
internal sealed class ObjectConstruction(DiagnosticBag diagnostics, BoundDeclaredType type, bool isDelegated)
{
    // A compound assignment calls the getter and the setter of a property that it names once.
    private readonly HashSet<TextSpan> _reportedUses = [];

    // A compound assignment uses the member twice.
    private readonly HashSet<TextSpan> _reportedOverridable = [];

    private readonly HashSet<BoundCallExpression> _firstAssignments = [];
    private readonly HashSet<PropertySymbol> _unassigned = [];

    // The overrides of a subclass would run too early.
    private readonly bool _mayRunOverrides = type.Symbol is ClassSymbol { CanBeExtended: true };

    /// <summary>Gets the properties that must be assigned, in source order.</summary>
    public ImmutableArray<PropertySymbol> Properties => type.PropertiesToAssign;

    public IReadOnlySet<BoundCallExpression> FirstAssignments => _firstAssignments;

    public IReadOnlySet<PropertySymbol> UnassignedProperties => _unassigned;

    public void Read(PropertySymbol property, TextSpan span, IAssignedValues assigned)
    {
        // One of a base class counts as assigned.
        if (!assigned.IsReachable || assigned.IsAssigned(property))
            return;

        diagnostics.Report(DiagnosticDescriptors.Binder.PropertyUsedBeforeAssigned, span, property.Name);
        _reportedUses.Add(span);
        _unassigned.Add(property);
    }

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
    /// Checks that every property is assigned where the object is used in a way that may need all of them.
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
    /// Checks a call of a member of the object, which may use the whole object unless it only reads or assigns a
    /// property.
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

            // After an error, a property may count as assigned that has no value yet.
            if (property.CanBeOverridden && Properties.Contains(property) && !(assigned.IsAssigned(property) && assigned.MayBeAssigned(property)))
            {
                _firstAssignments.Add(call);
                return;
            }
        }

        if (assigned.IsReachable)
            WarnIfOverridable(call);
    }

    /// <summary>Checks that every property is assigned where a constructor ends.</summary>
    /// <param name="end">The <c>return</c>, or <see langword="null"/> at the end of the body.</param>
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

    /// <summary>Finds the property that a call only assigns or only reads.</summary>
    public static (PropertySymbol Property, bool IsAssigned)? FindStored(BoundCallExpression call)
        => call.Function is AccessorSymbol { IsGenerated: true, Property: var property } accessor
            && (accessor == property.Setter || !property.HasCustomAccessor)
            ? (property, accessor == property.Setter)
            : null;

    /// <summary>Gets the member or the <c>self</c> that is used, and where it is named.</summary>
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

    private IEnumerable<PropertySymbol> FindUnassigned(IAssignedValues assigned)
        => assigned.IsReachable ? Properties.Where(property => !assigned.IsAssigned(property)) : [];

    /// <summary>
    /// Gets whether a call reads a property of a base class, which has its value already. A property of an interface
    /// has none of its own, and may read those of the type.
    /// </summary>
    private bool ReadsInheritedProperty(BoundCallExpression call)
        => call.Property is { DeclaringType.IsInterface: false }
            || call.Function is AccessorSymbol { Property: var property } && call.Function == property.Getter && property.DeclaringType != type.Symbol && property.DeclaringType is not InterfaceSymbol;

    /// <summary>
    /// Warns about a call that runs the override of a subclass, whose own properties are not assigned yet.
    /// </summary>
    private void WarnIfOverridable(BoundCallExpression call)
    {
        if (!_mayRunOverrides || call.IsSuperCall || !call.Function.CanBeOverridden)
            return;

        // A call that the program does not write, such as that of 'ToString' in a string template, names something
        // else.
        if (FindMemberOfSelf(call.Syntax) is not ({ } name, var span) || name != call.Function.AccessedMember.MemberName)
            return;
        if (!_reportedUses.Contains(span) && !_reportedUses.Contains(NameOf(call.Syntax).Span) && _reportedOverridable.Add(span))
            diagnostics.Report(DiagnosticDescriptors.Binder.OverridableMemberInConstruction, span, name);
    }

    /// <summary>
    /// Finds the member of <c>self</c> that is used and where it is named, which for a subscript is its <c>[</c>.
    /// <c>self.Item.Count = 1</c> has none, because it assigns a member of another value.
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

/// <summary>What is known about values that may not be assigned yet at one point of the code.</summary>
internal interface IAssignedValues
{
    bool IsReachable { get; }

    /// <summary>Gets whether a value is assigned on every path. One that was not declared without a value is.</summary>
    bool IsAssigned(ValueSymbol value);

    /// <summary>Gets whether a <c>let</c> or a property is assigned on at least one path.</summary>
    bool MayBeAssigned(ValueSymbol value);
}

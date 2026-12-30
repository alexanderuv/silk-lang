using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Binding;

/// <summary>
/// Binds names that mean an inherited member. One that is not known may hide what else the name could mean.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Finds what <paramref name="member"/>, a .NET member that the type around <paramref name="context"/>
    /// inherits from a class or an interface, belongs to where <paramref name="syntax"/> uses it by its name alone:
    /// <c>self</c>, or nothing if it is static. Reports why it cannot be used there.
    /// </summary>
    private ValueMemberMeaning? ResolveInheritedMember(MetadataValueMember member, IdentifierExpression syntax, BindingContext context)
    {
        var span = syntax.Identifier.Span;
        if (member.Obstacle is { } obstacle)
        {
            ReportObstacle(span, member.DeclaringType, member.Name, obstacle);
            return null;
        }

        var use = new MemberUse(NamedTypeOf(context.EnclosingType!), member.Name, span, member.IsStatic, context);
        if (member.IsStatic)
            return CheckNotAmbiguous(_members.UnlessAmbiguousStatic(context.EnclosingType!, member, context.Scope), use) ? new ValueMemberMeaning(member, null) : null;

        return BindSelfExpression(syntax, context, usedByName: member) is BoundSelfExpression { Type: DeclaredTypeSymbol type } self
            && CheckNotAmbiguous(_inherited.UnlessAmbiguous(type, member, new UseSite(context.Scope, type)), use)
            && CheckDefaultOnStruct(member, self, span, context)
                ? new ValueMemberMeaning(member, self)
                : null;
    }

    /// <summary>
    /// Gets whether <paramref name="use"/> starts with a simple name that a member which is not known may hide (see
    /// <see cref="MemberLookup.MayBeHidden"/>).
    /// </summary>
    private bool StartsWithUnknownName(Expression use, BindingContext context) => use switch
    {
        MemberAccessExpression member => StartsWithUnknownName(member.Target, context),
        IdentifierExpression name => LookUpValue(name, context).MayBeHidden,
        _ => false,
    };

    /// <summary>
    /// Gets whether <paramref name="use"/> may mean something else than what was found for it, if anything was, because a member that is
    /// not known may hide that (see <see cref="StartsWithUnknownName"/>). A member of a value, the <paramref name="receiver"/>, cannot be
    /// hidden: its type is known.
    /// </summary>
    private bool MayBeHidden(Expression use, BoundExpression? receiver, BindingContext context) => receiver is null && StartsWithUnknownName(use, context);

    /// <summary>
    /// Runs <paramref name="bind"/>, which binds <paramref name="use"/>. If what was found <see cref="MayBeHidden"/> and does not fit the
    /// use, its errors are not reported.
    /// </summary>
    private T UseName<T>(Expression use, BoundExpression? receiver, BindingContext context, Func<T> bind)
        => MayBeHidden(use, receiver, context) && _body.Try(bind) is { Diagnostics.HasErrors: true } unfit ? unfit.Value : bind();
}

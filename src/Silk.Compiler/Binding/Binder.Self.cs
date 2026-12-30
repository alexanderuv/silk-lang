using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Binding;

/// <summary>
/// What <c>self</c> means in the code of a type.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Binds <c>self</c>, which <paramref name="syntax"/> is, or uses by naming
    /// <paramref name="usedByName"/>, or reports that there is none.
    /// </summary>
    /// <param name="syntax">The <c>self</c>, or the name of the member.</param>
    /// <param name="context">The context of the expression.</param>
    /// <param name="usedByName">The method or property that is used by its name alone, or <see langword="null"/>.</param>
    private BoundExpression BindSelfExpression(Expression syntax, BindingContext context, MemberSymbol? usedByName = null)
    {
        if (context.EnclosingType is not { } type)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.SelfOutsideMember, syntax.Span);
            return new BoundErrorExpression(syntax);
        }

        if (!CheckTypeLabel((syntax as SelfExpression)?.Label, type))
            return new BoundErrorExpression(syntax);

        if (context.ConstructorDefaultOf is { } parameter)
        {
            ImmutableArray<DiagnosticNote> notes = usedByName switch
            {
                PropertySymbol property => [new DiagnosticNote(property.NameSpan, $"'{property.Name}' is a property, so using it by its name alone uses 'self'")],
                MetadataValueMember member => [new DiagnosticNote(syntax.Span, $"'{member.Name}' is a {member.KindName}, so using it by its name alone uses 'self'")],
                FunctionSymbol method =>
                [
                    new DiagnosticNote(method.DeclaredAt ?? syntax.Span, $"'{method.DisplayName}' is a method, so calling it by its name alone uses 'self'"),
                ],
                _ => [],
            };
            _diagnostics.Report(DiagnosticDescriptors.Binder.SelfInConstructorDefault, syntax.Span, notes, parameter.Name);
        }
        else if (context.IsInDelegation)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.SelfInDelegation, syntax.Span, usedByName?.Name ?? "self");
        }
        else if (context.IsInBaseCall)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.SelfInBaseArguments, syntax.Span, usedByName?.Name ?? "self");
        }
        else
        {
            return SelfAt(syntax, type, context);
        }

        return new BoundErrorExpression(syntax);
    }

    /// <summary>
    /// Gets the value of <paramref name="type"/> that the code at <paramref name="context"/> runs on,
    /// for <paramref name="syntax"/>, which is <c>self</c> or the name of a member.
    /// </summary>
    private BoundSelfExpression SelfAt(SyntaxNode syntax, DeclaredTypeSymbol type, BindingContext context)
        => new(syntax, type, isMutable: type is StructSymbol && FindReasonNotToChangeSelf(context) is null)
        {
            CanBeCast = !context.RunsBeforeObject && !context.IsConstruction,
            // Nothing can replace a struct before the property that an initializer is for has its value.
            CanBeReplaced = type is StructSymbol && context is { Function.IsMutating: true } or { IsConstruction: true, InitializerOf: null },
        };
}

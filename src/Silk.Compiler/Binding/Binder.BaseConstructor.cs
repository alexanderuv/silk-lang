using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;

namespace Silk.Compiler.Binding;

/// <summary>
/// The call of the constructor of a base class (rule 4.7.2): in the header of a class with a primary constructor or
/// without any, and with <c>super(...)</c>, which may be left out, in the header of each constructor of any other class.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Gets whether <paramref name="syntax"/> is written <c>super.init</c>, which always means a constructor (rule
    /// 4.7.2). With the name in backticks, it is a method.
    /// </summary>
    private static bool IsConstructorOfSuper(SyntaxNode syntax)
        => syntax is MemberAccessExpression { MemberName.Kind: TokenKind.InitKeyword, Target: var target }
            && WithoutParentheses(target) is SuperExpression;

    /// <summary>
    /// Reports the arguments of the base constructor in the header of <paramref name="type"/>, whose constructors call
    /// it themselves because they are all <c>init(...)</c>.
    /// </summary>
    private void CheckHeaderCallsNoConstructor(ClassSymbol type)
    {
        if (type is { PrimaryConstructor: null, BaseSpecifier: ConstructorDelegation { Type.Span: var span }, BaseType: NamedTypeSymbol baseType })
            _diagnostics.Report(DiagnosticDescriptors.Binder.BaseConstructorCalledInHeader, span, type.Name, NamedTypeOf(baseType).Name);
    }

    /// <summary>
    /// Binds the call of the base constructor in the header of <paramref name="type"/>, which its primary
    /// constructor runs, or reports that there is none.
    /// </summary>
    /// <returns>
    /// The call as the only statement of a block, or <see langword="null"/> for a class that lists no base
    /// class or after reporting an error.
    /// </returns>
    private BoundBlockStatement? BindBaseCallInHeader(ClassSymbol type, ConstructorSymbol primary)
    {
        if (type is not { BaseSpecifier: { } specifier, BaseType: NamedTypeSymbol baseType })
            return null;

        var name = specifier.Type.Span;
        if (specifier is not ConstructorDelegation call)
        {
            // An 'init(...)' that the parser abandoned may call it.
            if (type.Declaration.PrimaryConstructor is not null || !MayHaveOtherConstructors(type))
                _diagnostics.Report(DiagnosticDescriptors.Binder.BaseConstructorNotCalled, name, NamedTypeOf(baseType).Name);
            return null;
        }

        var scope = new FunctionScope(_memberScopes[type]);
        foreach (var parameter in primary.Parameters)
            scope.TryDeclareValue(parameter);

        var list = new ArgumentList(call, name, call.OpenParen, call.Arguments, call.CloseParen);
        return BindBaseConstructorCall(type, list, BaseConstructorsOf(baseType, scope), BindingContext.ForBaseCall(type, scope));
    }

    /// <summary>
    /// Binds the call of the base constructor that <paramref name="constructor"/>, an additional one of
    /// <paramref name="type"/>, runs: <paramref name="call"/>, or one without arguments if that is
    /// <see langword="null"/> because the call is left out. Reports a call that the type cannot have.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="constructor">The constructor, which does not delegate if the call is left out.</param>
    /// <param name="call">The <c>super(...)</c> in the header of the constructor, or <see langword="null"/>.</param>
    /// <param name="context">The context at the start of the constructor.</param>
    /// <returns><inheritdoc cref="BindBaseCallInHeader" path="/returns"/></returns>
    private BoundBlockStatement? BindBaseCall(DeclaredTypeSymbol type, ConstructorDeclaration constructor, ConstructorCall? call, BindingContext context)
    {
        if (type is not ClassSymbol { BaseSpecifier: { } specifier } @class)
        {
            // One that is not known may be a base class.
            if (call is not null && !type.HasUnknownSupertypes)
                _diagnostics.Report(DiagnosticDescriptors.Binder.BaseCallWithoutBaseClass, call.Keyword.Span, type.Name);
            return null;
        }

        if (type.PrimaryConstructor is not null)
        {
            if (call is not null)
                _diagnostics.Report(DiagnosticDescriptors.Binder.BaseCallWithPrimaryConstructor, call.Keyword.Span);
            return null;
        }

        if (@class.BaseType is not NamedTypeSymbol baseType)
            return null;

        var constructors = BaseConstructorsOf(baseType, context.Scope);
        if (call is not null)
            return BindBaseConstructorCall(@class, ArgumentList.Of(call), constructors, context.InBaseCall());

        // Arguments in the header of the class are reported themselves, and so is a call in the body. Code that the
        // parser abandoned there may have been one.
        if (specifier is ConstructorDelegation || Contains(constructor.Body, static node => node is ErrorExpression || IsConstructorOfSuper(node)))
            return null;

        var keyword = constructor.InitKeyword;
        if (!constructors.MayMissConstructors
            && !constructors.Levels.SelectMany(static level => level).Concat(constructors.Unusable).Any(static candidate => ArgumentMapping.Map(candidate.Parameters, []).Succeeded))
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.BaseCallMissing, keyword.Span, NamedTypeOf(baseType).Name);
            return null;
        }

        return BindBaseConstructorCall(@class, new ArgumentList(constructor, keyword.Span, keyword, SeparatedList<Argument>.Empty, keyword), constructors, context.InBaseCall());
    }

    /// <summary>
    /// Gets the constructors of <paramref name="baseType"/> that the code in <paramref name="scope"/>, a constructor
    /// of a subclass, can call on its object, also those that are <c>protected</c> (rule 4.5.6).
    /// </summary>
    private Candidates BaseConstructorsOf(NamedTypeSymbol baseType, Scope scope)
    {
        if (baseType is not ClassSymbol declared)
            return SplitCandidates([NamedTypeOf(baseType).Definition?.ConstructorsForSubclasses ?? []]);

        var constructors = KnownConstructorsOf(declared).Where(constructor => constructor.Visibility == Visibility.Protected || IsVisible(constructor, scope));
        return SplitCandidates([constructors]) with { MayMissConstructors = MayHaveOtherConstructors(declared) };
    }

    /// <summary>
    /// Binds a call, on the object that a constructor of <paramref name="type"/> creates, of the one of
    /// <paramref name="constructors"/>, those of the base class, that <paramref name="list"/> is for.
    /// </summary>
    /// <returns>The call as the only statement of a block, or <see langword="null"/> after reporting an error.</returns>
    private BoundBlockStatement? BindBaseConstructorCall(ClassSymbol type, ArgumentList list, Candidates constructors, BindingContext context)
    {
        if (constructors is { Levels.IsEmpty: true, MayMissConstructors: false })
        {
            if (type.BaseType is ClassSymbol hidden)
                ReportInaccessible(list.Name, hidden.Name, hidden.Constructors[0].Visibility);
            else
                ReportUnusableCandidates(list, constructors.Unusable);
            return null;
        }

        return BindConstructorCallOnSelf(type, list, constructors, context);
    }
}

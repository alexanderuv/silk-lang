using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;

namespace Silk.Compiler.Binding;

/// <summary>
/// The call of the constructor of a base class (rule 4.7.2): in the header of a class with a primary constructor or
/// without any, and with <c>super.init(...)</c>, which may be left out, in the constructors of any other class.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Finds the first statement of <paramref name="constructor"/> if it is the <c>super.init(...)</c> that calls the
    /// base constructor. In a class that calls it in the header, or that lists no base class, there is none.
    /// </summary>
    private static CallExpression? FindBaseCall(ConstructorDeclaration constructor, DeclaredTypeSymbol type)
        => type is ClassSymbol { PrimaryConstructor: null, BaseSpecifier: not null, BaseType: NamedTypeSymbol }
            && constructor.Body.Statements is [ExpressionStatement { Expression: CallExpression call }, ..]
            && IsBaseCall(call) ? call : null;

    /// <summary>
    /// Gets whether <paramref name="syntax"/> is written <c>super.init(...)</c>, which always means a constructor
    /// (rule 4.7.2). With the name in backticks, it is a call of a method.
    /// </summary>
    public static bool IsBaseCall(SyntaxNode syntax)
        => syntax is CallExpression { Callee: MemberAccessExpression { MemberName.Kind: TokenKind.InitKeyword, IsSafeNavigation: false, Target: SuperExpression } };

    /// <summary>
    /// Gets whether <paramref name="syntax"/> is the <c>super.init</c> of a call, also one that is not written right
    /// or that lacks its arguments.
    /// </summary>
    private static bool IsMeantAsBaseCall(SyntaxNode syntax)
        => syntax is MemberAccessExpression { MemberName.Kind: TokenKind.InitKeyword, Target: var target }
            && WithoutParentheses(target) is SuperExpression;

    /// <summary>
    /// Reports <paramref name="callee"/>, the <c>super.init</c> of a call in the code of <paramref name="type"/> that is
    /// not the one that <see cref="FindBaseCall"/> finds. <paramref name="superType"/> is the type whose constructor it
    /// names, if that is known.
    /// </summary>
    private void ReportMisplacedBaseCall(MemberExpression callee, DeclaredTypeSymbol type, TypeSymbol? superType = null)
    {
        var span = callee.MemberName.Span;
        if (type is not ClassSymbol { BaseSpecifier: not null } && !type.HasUnknownSupertypes)
            _diagnostics.Report(DiagnosticDescriptors.Binder.BaseCallWithoutBaseClass, span, type.Name);
        else if (superType is InterfaceSymbol listed)
            _diagnostics.Report(DiagnosticDescriptors.Binder.BaseCallOfInterface, span, listed.Name);
        else if (type.Declaration.PrimaryConstructor is not null)
            _diagnostics.Report(DiagnosticDescriptors.Binder.BaseCallWithPrimaryConstructor, span);
        else
            _diagnostics.Report(DiagnosticDescriptors.Binder.BaseCallIsNotFirst, span);
    }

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
    /// <paramref name="type"/>, starts with: <paramref name="call"/>, or one without arguments if that is
    /// <see langword="null"/> because the call is left out.
    /// </summary>
    /// <param name="type">The class, which has no primary constructor.</param>
    /// <param name="constructor">The constructor, which does not delegate.</param>
    /// <param name="call">What <see cref="FindBaseCall"/> found.</param>
    /// <param name="context">The context at the start of the body.</param>
    /// <returns><inheritdoc cref="BindBaseCallInHeader" path="/returns"/></returns>
    private BoundBlockStatement? BindBaseCall(ClassSymbol type, ConstructorDeclaration constructor, CallExpression? call, BindingContext context)
    {
        if (type is not { BaseSpecifier: { } specifier, BaseType: NamedTypeSymbol baseType })
            return null;

        var constructors = BaseConstructorsOf(baseType, context.Scope);
        if (call is null)
        {
            // A call that is somewhere else, or that is in the header, has been reported, and code that the parser
            // abandoned may have been the call.
            if (specifier is ConstructorDelegation || Contains(constructor.Body, static node => node is ErrorExpression || IsMeantAsBaseCall(node)))
                return null;

            var keyword = constructor.InitKeyword;
            if (!constructors.MayMissConstructors
                && !constructors.Levels.SelectMany(static level => level).Concat(constructors.Unusable).Any(static candidate => ArgumentMapping.Map(candidate.Parameters, []).Succeeded))
            {
                _diagnostics.Report(DiagnosticDescriptors.Binder.BaseCallMissing, keyword.Span, NamedTypeOf(baseType).Name);
                return null;
            }

            return BindBaseConstructorCall(type, new ArgumentList(constructor, keyword.Span, keyword, SeparatedList<Argument>.Empty, keyword), constructors, context.InBaseCall());
        }

        var callee = (MemberAccessExpression)call.Callee;
        if (BindSuperExpression((SuperExpression)callee.Target, context, isMemberUsed: true) is not BoundSelfExpression { SuperType: var superType })
            return null;

        if (superType is InterfaceSymbol)
        {
            ReportMisplacedBaseCall(callee, type, superType);
            return null;
        }

        if (callee.TypeArguments is not null)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.UnexpectedTypeArguments, callee.MemberName.Span, callee.Name, "constructor");
            return null;
        }

        if (call.TrailingLambda is { } lambda)
        {
            ReportUnsupported(lambda.Span, "A trailing lambda");
            return null;
        }

        return BindBaseConstructorCall(type, ArgumentList.Of(call, callee.MemberName.Span), constructors, context.InBaseCall());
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

        if (BindArguments(list, constructors, context) is not { Function: var constructor, Arguments: var arguments, ParameterForArgument: var parameters })
            return null;

        ReportUsageNotices(constructor, list.Name);
        var self = new BoundSelfExpression(list.Syntax, type, isMutable: false);
        return new BoundBlockStatement(null, [new BoundExpressionStatement(list.Syntax, new BoundCallExpression(list.Syntax, constructor, arguments, parameters, self))]);
    }
}

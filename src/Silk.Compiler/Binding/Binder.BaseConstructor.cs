using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// The call of the constructor of a base class (rule 4.7.2): in the header of a class with a primary constructor or
/// without any, and with <c>super(...)</c>, which may be left out, in the header of each constructor of any other class.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Reports the arguments of the base constructor in the header of <paramref name="type"/>, whose constructors call
    /// it themselves because they are all <c>init(...)</c>.
    /// </summary>
    private void CheckHeaderCallsNoConstructor(ClassSymbol type)
    {
        if (type is { PrimaryConstructor: null, BaseSpecifier: ConstructorDelegation { Type: var written }, BaseType: NamedTypeSymbol })
            _diagnostics.Report(DiagnosticDescriptors.Binder.BaseConstructorCalledInHeader, written.Span, type.Name, TokenSpelling.InCode(WrittenName(written)));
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
                _diagnostics.Report(DiagnosticDescriptors.Binder.BaseConstructorNotCalled, name, NamedTypeOf(baseType).Name, TokenSpelling.InCode(WrittenName(specifier.Type)));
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
        if (specifier is ConstructorDelegation || Contains(constructor.Body, node => node is ErrorExpression || FindBaseCall(node) is not null))
            return null;

        if (!constructors.MayMissConstructors
            && !constructors.Levels.SelectMany(static level => level).Concat(constructors.Unusable).Any(static candidate => ArgumentMapping.Map(candidate.Parameters, []).Succeeded))
        {
            var hasAny = !constructors.Levels.IsEmpty || !constructors.Unusable.IsEmpty;
            _diagnostics.Report(
                DiagnosticDescriptors.Binder.BaseCallMissing,
                constructor.InitKeyword.Span,
                hasAny ? "must have ': super(...)'" : "cannot call one of the base class",
                NamedTypeOf(baseType).Name,
                hasAny ? " without arguments" : "");
            return null;
        }

        return BindBaseConstructorCall(@class, ArgumentList.OfCallLeftOutIn(constructor), constructors, context.InBaseCall());
    }

    // Where a message says that a constructor calls another one of its type: if the call can be in its header, and if not.
    private const string InHeaderOfConstructor = "in the header of another one: 'init(...) : self(...)'";
    private const string OnlyInHeaderOfConstructor = "only in the header of another one";

    /// <summary>
    /// Reports the call, at <paramref name="span"/>, of another constructor of <paramref name="type"/>, or of one of its base
    /// class if <paramref name="isOfBase"/>, on the object that the code at <paramref name="context"/> has already, and says
    /// where such a call can be, or what may be meant where that is no help.
    /// </summary>
    private void ReportConstructorCall(TextSpan span, DeclaredTypeSymbol type, bool isOfBase, BindingContext context)
    {
        var specifier = (type as ClassSymbol)?.BaseSpecifier;
        if (!isOfBase)
        {
            // While an object is created, a new one of the same type would run the same code again.
            var advice = context.IsInConstructorBody ? InHeaderOfConstructor
                : context.Function is ConstructorSymbol ? OnlyInHeaderOfConstructor
                : AdviceToCreate(type, context);
            _diagnostics.Report(DiagnosticDescriptors.Binder.ConstructorCalledOutsideHeader, span, advice);
        }
        else if (context.IsInBodyOrInitializerBlock && specifier is null && !type.HasUnknownSupertypes)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.BaseCallWithoutBaseClass, span, type.Name);
        }
        else
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.BaseCallOutsideHeader, span, PlaceOfBaseCall(type, specifier, context));
        }
    }

    /// <summary>
    /// Gets what a message about a call of a constructor on an object that exists says for a <paramref name="type"/>: that it
    /// has no place there, and how the code at <paramref name="context"/> creates a new object, if it can and no function has
    /// the name of the type.
    /// </summary>
    private string AdviceToCreate(DeclaredTypeSymbol type, BindingContext context)
        => VisibleConstructorsOf(NamedTypeOf(type), context.Scope).Any() && FindNameIn(type, context.Scope) is { } name && LookupFunctionLevels(name, context).Count == 0
            ? $"{OnlyInHeaderOfConstructor}; create a new object with '{TokenSpelling.InCode(name)}(...)'"
            : OnlyInHeaderOfConstructor;

    /// <summary>
    /// Gets where <paramref name="type"/>, which lists its base class as <paramref name="specifier"/> if it has one, calls the
    /// constructor of that class, as the message about a call at <paramref name="context"/> says it.
    /// </summary>
    private string PlaceOfBaseCall(DeclaredTypeSymbol type, DelegationSpecifier? specifier, BindingContext context)
    {
        const string InHeader = "in the header of a constructor: 'init(...) : super(...)'";
        const string OnlyInHeaders = "only in the header of a constructor or a class";

        // Outside the body of a constructor and an 'init' block, the call may be meant for a member.
        if (!context.IsInBodyOrInitializerBlock)
            return specifier is null || context.RunsBeforeObject ? OnlyInHeaders : $"{OnlyInHeaders}; write 'super.' and a member to use one of the base class";
        if (specifier is null || type.PrimaryConstructor is null)
            return InHeader;

        var parameters = type.Declaration.PrimaryConstructor is null ? "" : "(...)";
        var inClass = $"in the header of the class: 'class {TokenSpelling.InCode(type.Name)}{parameters} : {TokenSpelling.InCode(WrittenName(specifier.Type))}(...)'";
        return context.IsInConstructorBody && context.Function is ConstructorSymbol { Syntax.Call: null }
            ? $"{inClass}; write ': self(...)' in the header of this constructor"
            : inClass;
    }

    /// <summary>
    /// Gets the constructors of <paramref name="baseType"/> that the code in <paramref name="scope"/>, a constructor
    /// of a subclass, can call on its object, also those that are <c>protected</c> (rule 4.5.6).
    /// </summary>
    private Candidates BaseConstructorsOf(NamedTypeSymbol baseType, Scope scope)
    {
        if (baseType is not ClassSymbol declared)
            return SplitCandidates([NamedTypeOf(baseType).Definition?.ConstructorsForSubclasses ?? []]);

        var constructors = KnownConstructorsOf(declared).Where(constructor => constructor.Visibility == Visibility.Protected || IsConstructorVisible(constructor, scope));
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

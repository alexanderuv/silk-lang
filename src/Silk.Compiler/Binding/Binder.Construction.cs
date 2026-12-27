using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// The code that creates the objects of a class or struct (rules 4.6 to 4.6.4): its constructors, and
/// the property initializers and initializer blocks that run in them. Flow analysis checks that it
/// assigns every property before it uses the object. The call of the base constructor is in
/// <c>Binder.BaseConstructor.cs</c>.
/// </summary>
internal sealed partial class Binder
{
    // The 'this' and 'base' in calls that call no constructor with 'self' or 'super' instead, or that something has as its name.
    private readonly HashSet<IdentifierExpression> _ordinaryNames = [];
    // The types with a 'this' in the code that creates their objects, where no usable value has that name (see
    // 'ReportUndefinedName'). It may be meant as 'self', and assign or read any property.
    private readonly HashSet<DeclaredTypeSymbol> _constructedWithUndefinedThis = [];

    /// <summary>
    /// Declares the additional constructor <paramref name="syntax"/> of <paramref name="type"/>, or
    /// reports that an earlier one, the primary one included, has the same parameter types (rule 4.17.1).
    /// </summary>
    private void BindConstructorDeclaration(ConstructorDeclaration syntax, DeclaredTypeSymbol type)
    {
        CheckModifiers(syntax.Modifiers, ModifierTarget.Constructor, type);
        var parameters = BindParameters(syntax.Parameters, _bodyScopes[type]);
        var constructor = new ConstructorSymbol(type, parameters, [.. parameters.Select(static _ => (PropertySymbol?)null)], syntax);
        CheckShownTypes(constructor, syntax.Modifiers, syntax.Parameters.Select(static parameter => parameter.Type), returnType: null);
        if (FindDuplicate(constructor) is { } earlier)
        {
            ReportDuplicateOverload(constructor, earlier);
            return;
        }

        type.AddConstructor(constructor);
    }

    /// <summary>
    /// Reports that <paramref name="constructor"/> calls no other one in its header, <paramref name="syntax"/>, although its
    /// type has a primary constructor (rule 4.6). A <c>super(...)</c> there is reported itself, and so is a call in the body,
    /// which is bound already. Code that the parser abandoned there may have been one.
    /// </summary>
    private void CheckDelegates(ConstructorSymbol constructor, ConstructorDeclaration syntax)
    {
        var type = constructor.DeclaringType;
        if (type.PrimaryConstructor is null
            || syntax.Call is not null
            || Contains(syntax.Body, node => node is ErrorExpression || IsMeantAsDelegation(node, type) || FindBaseCall(node) is not null))
        {
            return;
        }

        var descriptor = constructor.Parameters.Count == 0
            ? DiagnosticDescriptors.Binder.ConstructorWithoutParametersMustDelegate
            : DiagnosticDescriptors.Binder.ConstructorMustDelegate;
        _diagnostics.Report(descriptor, syntax.InitKeyword.Span, type.Name);
    }

    /// <summary>
    /// Binds the constructors of <paramref name="type"/> and what they run.
    /// </summary>
    private BoundDeclaredType BindConstruction(DeclaredTypeSymbol type)
    {
        // An interface has none of what runs then, or it has been reported.
        if (type is InterfaceSymbol)
            return new BoundDeclaredType(type, [], new BoundBlockStatement(null, []), []);

        BoundConstructor[] constructors = [.. type.Constructors.Select(BindConstructor)];
        ReportDelegationCycles(type, constructors);
        if (type is ClassSymbol @class)
            CheckHeaderCallsNoConstructor(@class);
        var initializers = BindInitializers(type);

        // An 'init' that the parser abandoned may assign any property of the body. An assignment to the name of
        // a member that failed is not bound, and may mean the property of that name.
        ImmutableArray<PropertySymbol> propertiesToAssign =
        [
            .. type.AllProperties.Where(property => !_constructedWithUndefinedThis.Contains(type)
                && property.HasBackingField
                && property.Type != TypeSymbol.Error
                && !_propertiesWithUnknownValues.Contains(property)
                && !(MayMeanFailedMember(type, property.Name) && MayAssignInConstruction(type, property.Name))
                && (property.Declaration is null || !MayHaveOtherConstructors(type))),
        ];
        return new BoundDeclaredType(type, constructors, initializers, propertiesToAssign);
    }

    /// <summary>
    /// Gets whether a constructor or an <c>init</c> block of <paramref name="type"/> assigns
    /// <paramref name="name"/>, alone or after <c>self.</c>. A compound assignment reads it first, so it
    /// does not give it its first value.
    /// </summary>
    private static bool MayAssignInConstruction(DeclaredTypeSymbol type, string name)
    {
        return type.Declaration.Members.Any(member
            => member is ConstructorDeclaration or InitializerBlock && Contains(member, IsAssignment));

        bool IsAssignment(SyntaxNode syntax) => syntax is AssignmentStatement { Kind: AssignmentOperatorKind.Assign, Target: var assigned } && assigned switch
        {
            IdentifierExpression identifier => identifier.Name == name,
            MemberAccessExpression { Name: var member, Target: var target } => member == name && WithoutParentheses(target) is SelfExpression,
            _ => false,
        };
    }

    /// <summary>
    /// Binds the default values of <paramref name="constructor"/>, its call of another constructor and its body, in
    /// which its parameters hide the members of their names.
    /// </summary>
    private BoundConstructor BindConstructor(ConstructorSymbol constructor)
    {
        var type = constructor.DeclaringType;
        if (constructor.Syntax is not { } syntax)
        {
            var parameters = type.Declaration.PrimaryConstructor?.Parameters ?? [];
            var primaryDefaults = BindDefaultValues(constructor, [.. parameters.Select(static parameter => parameter.DefaultValue)]);
            var headerCall = type is ClassSymbol @class ? BindBaseCallInHeader(@class, constructor) : null;
            return new BoundConstructor(constructor, primaryDefaults, ConstantsOf(primaryDefaults), headerCall, new BoundBlockStatement(null, []), delegates: false);
        }

        var defaults = BindDefaultValues(constructor, [.. syntax.Parameters.Select(static parameter => parameter.DefaultValue)]);
        var context = BindingContext.ForFunction(constructor, DeclareParameters(constructor));
        var call = syntax.Call switch
        {
            null => null,
            { IsDelegation: true } delegation => BindDelegation(delegation, type, context),
            var baseCall => BindBaseCall(type, syntax, baseCall, context),
        };
        if (syntax.Call is { } header)
        {
            // A constructor of .NET may be meant that proves something for the arguments.
            context = After(header, context);
            if (call is null && !_knownCalls.Contains(header))
                context = context with { SmartCasts = WithUnknownProofs(header.Arguments, context.SmartCasts.WithUnknown(NamesPassedIn(header.Arguments, context)), context) };
        }

        DeclareTypesOf(syntax.Body, context);
        var body = BindStatements(syntax.Body.Statements, context).Statements;

        // Only the bound body tells what its calls of 'this' and 'base' mean, and so whether a call is left out of the header.
        var delegates = type.PrimaryConstructor is not null || syntax.Call is { IsDelegation: true } || Contains(syntax.Body, node => IsMeantAsDelegation(node, type));
        CheckDelegates(constructor, syntax);
        if (syntax.Call is null && !delegates)
            call = BindBaseCall(type, syntax, call: null, context);
        return new BoundConstructor(constructor, defaults, ConstantsOf(defaults), call, new BoundBlockStatement(syntax.Body, body), delegates);
    }

    /// <summary>
    /// Gets the callee of <paramref name="syntax"/> if that is a call written <c>self.init(...)</c> or
    /// <c>super.init(...)</c>, for a <typeparamref name="TTarget"/> of <see cref="SelfExpression"/> or
    /// <see cref="SuperExpression"/>. It always means a constructor (rule 4.6). With the name in backticks, it is a
    /// call of a method, and without a call, a property.
    /// </summary>
    private MemberAccessExpression? FindConstructorOf<TTarget>(SyntaxNode syntax)
        where TTarget : Expression
        => syntax is CallExpression { Callee: var callee }
            && WithoutParentheses(callee) is MemberAccessExpression { MemberName.Kind: TokenKind.InitKeyword, Target: var target } member
            && IsMeantAs<TTarget>(WithoutParentheses(target)) ? member : null;

    /// <summary>
    /// Gets whether <paramref name="syntax"/> is a <typeparamref name="TKeyword"/>, a <see cref="SelfExpression"/> or
    /// <see cref="SuperExpression"/>, or the name of the same in C#, unless <see cref="FindOtherNameInCall"/> found that it is
    /// an ordinary name. In code that is not bound, because of another error, it may be meant.
    /// </summary>
    private bool IsMeantAs<TKeyword>(Expression syntax)
        where TKeyword : Expression
        => syntax is TKeyword
            || syntax is IdentifierExpression name
                && name.Name == (typeof(TKeyword) == typeof(SelfExpression) ? "this" : "base")
                && !_ordinaryNames.Contains(name);

    /// <summary>
    /// Finds the <c>this</c> or <c>base</c> of <paramref name="syntax"/> if nothing in scope has that name and the call, with
    /// <c>self</c> or <c>super</c> instead, would be one of a constructor: <c>this(...)</c> in the body of a constructor, or
    /// <c>this.init(...)</c>. Any other one is remembered as an ordinary name.
    /// </summary>
    /// <returns>The name, or <see langword="null"/> if the call is no such one.</returns>
    private IdentifierExpression? FindOtherNameInCall(CallExpression syntax, BindingContext context)
    {
        var callee = WithoutParentheses(syntax.Callee);
        var ofInit = callee is MemberAccessExpression { MemberName.Kind: TokenKind.InitKeyword, Target: var target } ? WithoutParentheses(target) : null;
        if ((ofInit ?? callee) is not IdentifierExpression { Name: "this" or "base" } name)
            return null;

        if ((ofInit is not null || context.IsInConstructorBody) && IsUndefined(name, context))
            return name;

        _ordinaryNames.Add(name);
        return null;
    }

    /// <summary>
    /// Gets where <paramref name="syntax"/> names the base constructor if it is a call of one outside a header:
    /// <c>super(...)</c>, or <c>super.init(...)</c>, which means the same.
    /// </summary>
    private TextSpan? FindBaseCall(SyntaxNode syntax)
        => syntax is CallExpression { Callee: var callee } && WithoutParentheses(callee) is var super && IsMeantAs<SuperExpression>(super)
            ? super.Span
            : FindConstructorOf<SuperExpression>(syntax)?.MemberName.Span;

    /// <summary>
    /// Gets where <paramref name="syntax"/>, in the body of a constructor of <paramref name="type"/>, names another
    /// constructor if it is a call of one: <c>self(...)</c>, or <c>self.init(...)</c>, which means the same there.
    /// </summary>
    private TextSpan? FindDelegationInBody(SyntaxNode syntax, DeclaredTypeSymbol type)
        => syntax is CallExpression { Callee: var callee }
            && WithoutParentheses(callee) is var self
            && IsMeantAs<SelfExpression>(self)
            && (self is not SelfExpression { Label.Value: string name } || name == type.Name)
            ? self.Span
            : FindConstructorOf<SelfExpression>(syntax)?.MemberName.Span;

    /// <summary>
    /// Gets whether <paramref name="syntax"/> is <c>.init(...)</c>, where the <c>self</c> is missing.
    /// </summary>
    private static bool IsDelegationWithoutSelf(SyntaxNode? syntax)
        => syntax is CallExpression { Callee: ImplicitMemberExpression { MemberName.Kind: TokenKind.InitKeyword } };

    /// <summary>
    /// Gets whether <paramref name="syntax"/>, in the body of a constructor of <paramref name="type"/>, is
    /// <c>self(...)</c> or <c>self.init(...)</c>, or a statement or the body of a <c>when</c> entry that is
    /// <c>.init(...)</c>. None is allowed, but all mean another constructor of the type.
    /// </summary>
    private bool IsMeantAsDelegation(SyntaxNode syntax, DeclaredTypeSymbol type) => syntax switch
    {
        ExpressionStatement statement => IsDelegationWithoutSelf(statement.Expression),
        WhenEntry entry => IsDelegationWithoutSelf(entry.Body),
        _ => FindDelegationInBody(syntax, type) is not null,
    };

    /// <summary>
    /// Gets whether <paramref name="syntax"/> or a node in it is one that <paramref name="isMatch"/> accepts.
    /// </summary>
    private static bool Contains(SyntaxNode syntax, Func<SyntaxNode, bool> isMatch)
        => isMatch(syntax) || syntax.Children.Any(child => Contains(child, isMatch));

    /// <summary>
    /// Binds <paramref name="syntax"/>, the <c>self(...)</c> in the header of a constructor of
    /// <paramref name="type"/>. It chooses among the constructors of the type itself.
    /// </summary>
    /// <returns>The call as the only statement of a block, or <see langword="null"/> after reporting an error.</returns>
    private BoundBlockStatement? BindDelegation(ConstructorCall syntax, DeclaredTypeSymbol type, BindingContext context)
    {
        var constructors = SplitCandidates([type.Constructors]) with { MayMissConstructors = MayHaveOtherConstructors(type) };
        return BindConstructorCallOnSelf(type, ArgumentList.Of(syntax), constructors, context.InDelegation());
    }

    /// <summary>
    /// Binds a call, on the object that a constructor of <paramref name="type"/> creates, of the one of
    /// <paramref name="constructors"/> that <paramref name="list"/> is for.
    /// </summary>
    /// <returns><inheritdoc cref="BindDelegation" path="/returns"/></returns>
    private BoundBlockStatement? BindConstructorCallOnSelf(DeclaredTypeSymbol type, ArgumentList list, Candidates constructors, BindingContext context)
    {
        if (BindArguments(list, constructors, context) is not { Function: var constructor, Arguments: var arguments, ParameterForArgument: var parameters })
        {
            RecordFailure(list.Syntax, constructors);
            return null;
        }

        var self = new BoundSelfExpression(list.Syntax, type, isMutable: type is StructSymbol);
        var call = new BoundCallExpression(list.Syntax, constructor, arguments, parameters, self) { ProvedParameters = FindProvedParameters(list.Syntax, context) };

        // What the call proves holds in the body of the constructor (rule 7.12.1).
        if (_testedArguments.ContainsKey(list.Syntax))
            RecordEnd(list.Syntax, EndOfCall(list.Syntax, EndOfParts(list.Syntax, context), context), context);

        if (!CheckChangedProperties(call))
            return null;

        ReportUsageNotices(constructor, list.Name);
        return new BoundBlockStatement(null, [new BoundExpressionStatement(list.Syntax, call)]);
    }

    /// <summary>
    /// Reports each <c>self(...)</c> of <paramref name="constructors"/>, those of
    /// <paramref name="type"/>, that leads back to its own constructor (rule 4.6).
    /// </summary>
    private void ReportDelegationCycles(DeclaredTypeSymbol type, BoundConstructor[] constructors)
    {
        Dictionary<FunctionSymbol, BoundCallExpression> delegations = [];
        foreach (var constructor in constructors)
        {
            if (constructor.Call?.Statements is [BoundExpressionStatement { Expression: BoundCallExpression { IsDelegation: true } call }])
                delegations.Add(constructor.Symbol, call);
        }

        foreach (var (constructor, delegation) in delegations)
        {
            // A chain that has not come back after passing through every constructor goes around a cycle that it only leads to.
            var next = delegation;
            for (var steps = 1; next is not null && next.Function != constructor && steps < delegations.Count; steps++)
                next = delegations.GetValueOrDefault(next.Function);
            if (next?.Function == constructor)
                _diagnostics.Report(DiagnosticDescriptors.Binder.DelegationCycle, ((ConstructorCall)delegation.Syntax).Keyword.Span, type.Name);
        }
    }

    /// <summary>
    /// Binds what every constructor of <paramref name="type"/> runs that does not delegate, after the
    /// primary one has given the properties that it declares their values: it stores the initializer of
    /// each property of the body in its backing field and runs the initializer blocks, together in
    /// source order (rules 4.6.2 and 4.22.4).
    /// </summary>
    private BoundBlockStatement BindInitializers(DeclaredTypeSymbol type)
    {
        List<BoundStatement> statements = [];
        var properties = BodyPropertiesOf(type).ToDictionary(static property => DeclarationOf(property));
        foreach (var member in type.Declaration.Members)
        {
            if (member is InitializerBlock block)
                statements.Add(BindInitializerBlock(block.Body, CreateInitializerContext(type, "an 'init' block", property: null)));
            else if (member is PropertyDeclaration { Initializer: { } initializer } declaration && properties.TryGetValue(declaration, out var property))
                statements.Add(BindStoreOfInitializer(property, initializer));
        }

        return new BoundBlockStatement(null, statements);
    }

    /// <summary>
    /// Binds what runs before anything else at the top level: it stores the initializer of each property
    /// there in its backing field, in source order (rule 4.22.7).
    /// </summary>
    private BoundTopLevelProperties BindTopLevelInitializers()
    {
        List<BoundStatement> statements = [];
        foreach (var property in _topLevelProperties)
        {
            if (DeclarationOf(property).Initializer is { } initializer)
                statements.Add(BindStoreOfInitializer(property, initializer));
        }

        return new BoundTopLevelProperties([.. _topLevelProperties], new BoundBlockStatement(null, statements));
    }

    private BoundStatement BindStoreOfInitializer(PropertySymbol property, Expression initializer)
    {
        // Inferring the type, if no use of the property has yet, binds the initializer, unless that nested too deeply.
        var propertyType = property.Type;
        ReportHeldInferenceDiagnostics(property);
        var value = _boundInitializers.GetValueOrDefault(property) ?? BindInitializer(property);
        return property.HasBackingField && propertyType != TypeSymbol.Error
            ? new BoundFieldAssignmentStatement(
                initializer,
                property.BackingField,
                property.DeclaringType is { } type ? new BoundSelfExpression(initializer, type, isMutable: false) : null,
                value)
            : new BoundExpressionStatement(initializer, value);
    }

    /// <summary>
    /// Creates the context of the initializer of <paramref name="property"/>, one of <paramref name="type"/>,
    /// or of an initializer block if it is <see langword="null"/>. A message names it <paramref name="place"/>.
    /// It sees the parameters of the primary constructor that are not properties, which hide the members of
    /// their names (rule 4.4.9).
    /// </summary>
    private BindingContext CreateInitializerContext(DeclaredTypeSymbol type, string place, PropertySymbol? property)
    {
        var scope = new FunctionScope(_bodyScopes[type]);
        if (type.PrimaryConstructor is { } constructor)
        {
            foreach (var (parameter, declared) in constructor.Parameters.Zip(constructor.Properties))
            {
                if (declared is null)
                    scope.TryDeclareValue(parameter);
            }
        }

        return BindingContext.ForInitializer(type, scope, place, property);
    }

    /// <summary>
    /// Binds the statements of <paramref name="block"/>, the body of an initializer block, in the scope of
    /// <paramref name="context"/>, which it shares with the parameters.
    /// </summary>
    private BoundBlockStatement BindInitializerBlock(Block block, BindingContext context)
    {
        DeclareTypesOf(block, context);
        return new BoundBlockStatement(block, BindStatements(block.Statements, context).Statements);
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> may declare a constructor or initializer block that the parser
    /// abandoned, also one written like a function with the name of the type. It has been reported, and which
    /// arguments create the type, and what is assigned then, is not known.
    /// </summary>
    private static bool MayHaveOtherConstructors(DeclaredTypeSymbol type)
        => type.Declaration.Members.Any(member => member is ErrorNode abandoned && abandoned.MayDeclareConstructorOf(type.Name));

    /// <inheritdoc cref="MayHaveOtherConstructors(DeclaredTypeSymbol)"/>
    private static bool MayHaveOtherConstructors(TypeLookup type)
        => type.Types is [{ Type: DeclaredTypeSymbol declared }] && MayHaveOtherConstructors(declared);

    /// <summary>
    /// Gets the constructors that <paramref name="type"/> has for certain. The one without parameters that a
    /// type without any constructor has (rule 4.4.10) is not one of them when the type may declare another.
    /// </summary>
    private static IReadOnlyList<ConstructorSymbol> KnownConstructorsOf(DeclaredTypeSymbol type)
        => type.Constructors is [{ Syntax: null }] && type.Declaration.PrimaryConstructor is null && MayHaveOtherConstructors(type)
            ? []
            : type.Constructors;
}

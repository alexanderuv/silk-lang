using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.WrittenNames;

namespace Silk.Compiler.Binding;

/// <summary>
/// What a name means, and the initializers and accessors of the properties.
/// </summary>
internal sealed partial class Binder
{
    // The initializers bound to infer the types of properties, kept for the constructors.
    private readonly Dictionary<PropertySymbol, BoundExpression> _boundInitializers = [];

    /// <summary>
    /// Looks up the value that <paramref name="syntax"/> names, as <see cref="LookUpName"/> does. In an accessor, <c>field</c> is the backing
    /// field of the property, unless a local or parameter is declared with that name (see <see cref="TryDeclareLocal"/>).
    /// </summary>
    private MemberLookup LookUpValue(IdentifierExpression syntax, BindingContext context)
        => context.Function is AccessorSymbol { Property: var property } && FieldUse.IsKeyword(syntax.Identifier) && LookUpLocal(syntax.Name, context.Scope) is null
            ? new MemberLookup.Found(property.BackingField)
            : LookUpName(syntax.Name, context);

    /// <summary>
    /// Looks up the value that <paramref name="name"/> alone means. It never means a member of a type around the one that the code is in, but
    /// the answer is unknown if one of these failed and nothing else has the name.
    /// </summary>
    private MemberLookup LookUpName(string name, BindingContext context)
    {
        if (LookUpLocal(name, context.Scope) is { } local)
            return ValueOf(local);
        if (context.EnclosingType is { } type && _members.LookUpMember(type, name, isStatic: context.RunsBeforeObject, context.Scope) is not MemberLookup.Missing and var member)
            return member;

        var outside = _topLevelScope.LookupValue(name);
        if (outside is null
            && context.EnclosingType is { } nested
            && FindTypeOrNamespace(name, context.Scope) is null
            && _members.FindTypeAroundWith(nested, name, context.Scope) is (_, HasFailed: true))
        {
            return new MemberLookup.Unknown();
        }

        return (outside is not null ? ValueOf(outside) : new MemberLookup.Missing(new MissingMember.NotFound()))
            with { MayBeHidden = _unknownMembers.MayHide(name, context) };

        static MemberLookup ValueOf(ValueSymbol value)
            => value is VariableSymbol { IsOfFailedDeclaration: true } ? new MemberLookup.Unknown() : new MemberLookup.Found(value);
    }

    /// <summary>
    /// Gets the local or parameter <paramref name="name"/> of the function that <paramref name="scope"/> is
    /// in, or <see langword="null"/> if it has none.
    /// </summary>
    private static ValueSymbol? LookUpLocal(string name, Scope scope)
    {
        for (var inner = scope; inner is BlockScope or FunctionScope; inner = inner.Parent)
        {
            if (inner.LookupLocalValueCandidates(name) is [var local, ..])
                return local;
        }

        return null;
    }

    /// <summary>
    /// Declares <paramref name="value"/>, a local or the parameter of a setter, in the scope of
    /// <paramref name="context"/>. Reports the name <c>field</c> in an accessor, where nothing can have it,
    /// and declares it as a variable of the error type, so that its uses report nothing more.
    /// </summary>
    /// <returns>Whether the name was free, or is reported here.</returns>
    private bool TryDeclareLocal(Token name, ValueSymbol value, BindingContext context)
    {
        if (context.Function is not AccessorSymbol || name.Value is not FieldUse.Name)
            return context.Scope.TryDeclareValue(value);

        _diagnostics.Report(DiagnosticDescriptors.Binder.FieldDeclared, name.Span);
        context.Scope.TryDeclareValue(VariableSymbol.OfFailedDeclaration(FieldUse.Name));
        return true;
    }

    /// <summary>
    /// Gets the type of <paramref name="property"/>, which the program uses at <paramref name="use"/> in <paramref name="context"/>,
    /// and infers it if this is the first use.
    /// </summary>
    private TypeSymbol TypeOfUsed(PropertySymbol property, TextSpan use, BindingContext context)
    {
        if (property.IsTypeInferred)
            AddUseOfInferred(use, property, context);
        var type = property.Type;
        if (property.IsTypeInferred && type == TypeSymbol.Error)
            _unknownUses.AddOfInferred(use.Start, NameSpanOf(property).Start);
        return type;
    }

    /// <summary>
    /// Checks that <paramref name="property"/> can have the type of <paramref name="value"/>, its initializer, or reports to
    /// <paramref name="diagnostics"/> why not.
    /// </summary>
    private static bool CheckCanHold(PropertySymbol property, BoundExpression value, DiagnosticBag diagnostics)
    {
        if (value.Type is ArrayTypeSymbol && property is { DeclaringType: StructSymbol, HasBackingField: true, MayLackBackingField: false })
        {
            // Two of them would be compared by reference.
            diagnostics.Report(DiagnosticDescriptors.Binder.UnsupportedConstruct, property.NameSpan, "An array property in a struct body");
            return false;
        }

        if (value.Type == TypeSymbol.Unit)
        {
            diagnostics.Report(DiagnosticDescriptors.Binder.UnitProperty, property.NameSpan, property.Name);
            return false;
        }

        return CheckHasValue(value, diagnostics);
    }

    /// <summary>
    /// Binds the initializer of <paramref name="property"/>.
    /// </summary>
    private (BoundExpression Value, DiagnosticBag Diagnostics) BindInitializer(PropertySymbol property)
    {
        var syntax = property.GetDeclaration().Initializer ?? throw new UnreachableException($"Property '{property.Name}' has no initializer.");
        const string Place = "a property initializer";
        var context = property.DeclaringType is { } type
            ? CreateInitializerContext(type, Place, property)
            : BindingContext.ForTopLevelInitializer(property, new FunctionScope(_topLevelScope), Place);
        return BindBody(property.GetDeclaration(), () =>
        {
            if (!property.IsTypeInferred)
                return BindConversion(BindExpression(syntax, context, ExpressionUse.Expecting(property.Type)), property.Type);

            // Where the results of the value come from is known only while the initializer is bound.
            var value = BindExpression(syntax, context, ExpressionUse.Inferring(property));
            if (property is { IsMutable: false, HasCustomAccessor: false })
                property.NoteOnNull = NotesOnUnannotated(value).FirstOrDefault();
            return value;
        });
    }

    /// <summary>
    /// Binds the accessors that the program writes for the properties of <paramref name="type"/>, or for
    /// those at the top level if it is <see langword="null"/>. Those of an <c>abstract</c> property have no body.
    /// </summary>
    private IEnumerable<BoundFunction> BindAccessors(DeclaredTypeSymbol? type)
    {
        foreach (var property in _declarations.PropertiesIn(type).Where(static property => property.HasCustomAccessor || property.IsAbstract))
        {
            // The accessors have the type of the property.
            _ = _inference.TypeOf(property);
            foreach (var accessor in new[] { property.Getter, property.Setter })
            {
                if (accessor?.Syntax is { } syntax)
                    yield return BindBody(syntax, () => BindAccessor(accessor, syntax)).Bound;
                else if (accessor is not null && property.IsAbstract)
                    yield return CreateFunction(accessor, body: null);
            }
        }
    }

    private BoundFunction BindAccessor(AccessorSymbol accessor, PropertyAccessor syntax)
    {
        var context = BindingContext.ForFunction(accessor, new FunctionScope(CodeScopeOf(accessor)));
        if (syntax.Parameter is { } parameter)
        {
            TryDeclareLocal(parameter.Name, accessor.Parameters[0], context);
            CheckSetterParameterType(parameter, accessor.Property);
        }

        var body = BindFunctionBodyStatements(syntax, syntax.Body, context, out _);
        if (_body.LacksMutating)
            _diagnostics.Report(DiagnosticDescriptors.Binder.SetterMissingMutating, syntax.Keyword.Span, accessor.Property.Name);

        return CreateFunction(accessor, body);
    }

    private BoundFunction CreateFunction(AccessorSymbol accessor, BoundBlockStatement? body)
    {
        var parameters = accessor.Parameters;
        return new BoundFunction(accessor, parameters, body, new BoundExpression?[parameters.Count], new ConstantValue?[parameters.Count])
        {
            MissingReturn = FindMissingReturn(body, accessor.ReturnType),
        };
    }

    /// <summary>
    /// Checks that the type of <paramref name="parameter"/>, if it is written, is that of
    /// <paramref name="property"/>.
    /// </summary>
    private void CheckSetterParameterType(SetterParameter parameter, PropertySymbol property)
    {
        if (parameter.Type is null)
            return;

        var type = BindType(parameter.Type, _types.BodyScopeOf(property.DeclaringType));
        if (type == property.Type || type == TypeSymbol.Error || property.Type == TypeSymbol.Error)
            return;

        _diagnostics.Report(DiagnosticDescriptors.Binder.SetterParameterType, parameter.Type.Span, InCode(_types, property.Type, _types.BodyScopeOf(property.DeclaringType)));
    }

    /// <summary>
    /// Checks that <paramref name="property"/>, one at the top level whose type is known, has its value where <paramref name="syntax"/> uses it,
    /// or reports that an initializer at the top level uses its own property or a stored one after it.
    /// </summary>
    private bool CheckIsInitialized(PropertySymbol property, IdentifierExpression syntax, BindingContext context)
    {
        // Nothing more is reported about a property whose own error says that its type or value is not known.
        if (context.InitializerOf is not { DeclaringType: null } initialized
            || !property.HasBackingField
            || property.Type == TypeSymbol.Error
            || property.HasUnknownInitialization
            || property.NameSpan.Start < initialized.NameSpan.Start)
        {
            return true;
        }

        _earlyUses.Add((property, initialized, _diagnostics.Report(DiagnosticDescriptors.Binder.TopLevelPropertyUsedBeforeInitialized, syntax.Identifier.Span, property.Name)));
        return false;
    }

    /// <summary>
    /// Gets what the backing field of <paramref name="property"/> belongs to in one of its accessors,
    /// where <paramref name="syntax"/> names it: <c>self</c>, or nothing at the top level.
    /// </summary>
    private BoundSelfExpression? OwnerOfField(PropertySymbol property, SyntaxNode syntax, BindingContext context)
        => property.DeclaringType is { } type ? SelfAt(syntax, type, context) : null;

    /// <summary>
    /// Reads <paramref name="property"/>, whose type is known, of <paramref name="receiver"/>, which is
    /// <see langword="null"/> for one at the top level. Flow analysis checks that one of an object is
    /// assigned before.
    /// </summary>
    private BoundExpression BindPropertyRead(Expression syntax, PropertySymbol property, BoundExpression? receiver, BindingContext context)
        => property.Type == TypeSymbol.Error ? new BoundErrorExpression(syntax) : SmartCast(syntax, ReadMember(syntax, StorageOf(property, receiver, context), receiver), context);

    /// <summary>
    /// Gets what the code at <paramref name="context"/> uses <paramref name="property"/> through:
    /// its backing field in the body of the struct that declares it, on any value of the struct, if
    /// it has no custom accessor, and otherwise the property itself, whose
    /// accessors are called. So are those of a struct in an object, <paramref name="receiver"/>, as before the test.
    /// </summary>
    /// <remarks>
    /// That struct is used through the address that <c>unbox</c> gives, which IL verification accepts for a call, but not for
    /// assigning a field or taking the address of one.
    /// </remarks>
    private static ValueMemberSymbol StorageOf(PropertySymbol property, BoundExpression? receiver, BindingContext context)
        => property is { DeclaringType: StructSymbol type, HasCustomAccessor: false }
            && context.EnclosingType == type
            && receiver is not BoundCastExpression { Kind: CastKind.InPlace }
                ? property.BackingField : property;
}

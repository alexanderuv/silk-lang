using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;

namespace Silk.Compiler.Binding;

/// <summary>
/// Members written with a leading dot, <c>.Monday</c> or <c>.Parse("1.2")</c>: static members of the
/// type that the place expects, whose type is that type (rule 5.5.13).
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Binds the member <paramref name="syntax"/> of the type that <paramref name="use"/> gives, or a
    /// call of it.
    /// </summary>
    /// <param name="syntax">The member.</param>
    /// <param name="call">The call whose callee the member is, or <see langword="null"/> if it is not called.</param>
    /// <param name="context">The context of the expression.</param>
    /// <param name="use">How the value is used.</param>
    private BoundExpression BindImplicitMember(ImplicitMemberExpression syntax, CallExpression? call, BindingContext context, ExpressionUse use)
    {
        var error = new BoundErrorExpression(call ?? (Expression)syntax);
        var expected = use.MemberType;

        // A place that takes no value, such as that of a 'return' in a function without a type, says nothing either.
        if (expected is null || expected == TypeSymbol.Unit || expected == TypeSymbol.Nothing)
        {
            if (!use.IsValueUsed && IsDelegationWithoutSelf(call) && context is { Function: ConstructorSymbol, DefaultOf: null, PlaceWithoutReturn: null })
                _diagnostics.Report(DiagnosticDescriptors.Binder.ConstructorCalledOutsideHeader, syntax.MemberName.Span);
            else
                _diagnostics.Report(DiagnosticDescriptors.Binder.MemberOfUnknownType, syntax.Span, syntax.Name);
            return error;
        }

        if (expected == TypeSymbol.Error)
        {
            foreach (var argument in call?.Arguments ?? [])
                BindArgument(argument, ExpressionUse.Misplaced, context);
            return error;
        }

        // Neither the constructor 'Type.init' nor the type object 'Type.self' is a member of the type (rule 5.5.8).
        var type = NamedTypeOf(expected);
        if (IsTypeKeyword(syntax.Name))
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.UnknownMember, syntax.MemberName.Span, type.Name, syntax.Name);
            return error;
        }

        if (FindNestedType(type, syntax.Name, context.Scope) is { } nested)
        {
            if (call is null && nested.Type != TypeSymbol.Error)
                _diagnostics.Report(DiagnosticDescriptors.Binder.TypeUsedAsValue, syntax.MemberName.Span, $"{type.Name}.{syntax.Name}");
            else if (nested.Type != TypeSymbol.Error)
                ReportMemberOfOtherType(syntax, expected, nested.Type);
            return error;
        }

        if (call is not null)
        {
            var methods = MethodsOf(type, syntax.Name, isStatic: true, context.Scope).SelectMany(static level => level).Where(IsStatic).ToList();
            var mayMissInherited = expected is DeclaredTypeSymbol declared && MayInheritUnknownMember(declared, syntax.Name, isStatic: true);
            if (methods.Count == 0 || mayMissInherited || methods.Exists(method => MayGive(method, expected)))
                return BindMethodCall(call, syntax, type, receiver: null, context, method => MayGive(method, expected));

            ReportMemberOfOtherType(syntax, expected, methods[0].ReturnType);
            return error;
        }

        switch (ResolveMemberOfType(syntax, type, receiver: null, context))
        {
            case null:
                return error;
            case ValueMemberMeaning { Member.Type: var actual } when actual != expected:
                ReportMemberOfOtherType(syntax, expected, actual);
                return error;
            case var member:
                return BindMemberRead(syntax, syntax.MemberName.Span, member, context);
        }
    }

    /// <summary>
    /// Reports a member of the type <paramref name="actual"/> where one of <paramref name="expected"/> is due.
    /// Where the value converts, writing the type is all it takes.
    /// </summary>
    private void ReportMemberOfOtherType(ImplicitMemberExpression syntax, TypeSymbol expected, TypeSymbol actual)
    {
        if (actual == TypeSymbol.Error)
            return;

        var (expectedName, actualName) = TypeNames.Of(expected, actual);
        if (IsImplicitConversion(actual, expected))
            _diagnostics.Report(DiagnosticDescriptors.Binder.MemberOfOtherType, syntax.MemberName.Span, expectedName, syntax.Name, actualName);
        else
            _diagnostics.Report(DiagnosticDescriptors.Binder.TypeMismatch, syntax.MemberName.Span, actualName, expectedName);
    }

    /// <summary>
    /// Gets whether a call of <paramref name="method"/> gives a <paramref name="type"/>. One that no
    /// program can use counts too, so that the error says why it cannot be used.
    /// </summary>
    private static bool MayGive(FunctionSymbol method, TypeSymbol type)
        => method.ReturnType == type || method is MetadataFunction { Obstacle: not null };

    /// <summary>
    /// Gets whether <paramref name="type"/> has the member that <paramref name="syntax"/> names, with
    /// that type: a method if it is called, and a property or field if not. A type that is not known, or
    /// that may have members that are not, counts as having it. So does a base class with a <c>protected</c>
    /// member that the code can use, so that the error says why it cannot be used yet.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="syntax">The member.</param>
    /// <param name="isCalled">Whether <paramref name="syntax"/> is the callee of a call.</param>
    /// <param name="scope">The scope of the use.</param>
    private bool HasImplicitMember(TypeSymbol type, ImplicitMemberExpression syntax, bool isCalled, Scope scope)
    {
        if (type == TypeSymbol.Error)
            return true;

        // The program cannot declare static members yet, and those that a class inherits from one of .NET have other types.
        if (type is DeclaredTypeSymbol declared)
            return HasFailedMember(declared, syntax.Name) || MayInheritUnknownMember(declared, syntax.Name, isStatic: true);

        var named = NamedTypeOf(type);
        if (IsTypeKeyword(syntax.Name))
            return false;

        if (isCalled)
        {
            return FindNestedType(named, syntax.Name, scope) is null
                && MethodsOf(named, syntax.Name, isStatic: true, scope).Any(level => level.Any(method => IsStatic(method) && method.ReturnType == type));
        }

        foreach (var declaring in named.Levels.SelectMany(static level => level))
        {
            if (declaring.Methods.Any(method => IsNamed(method, syntax.Name)))
                return false;

            if (declaring.FindOtherMember(syntax.Name) is { } member
                && (member.IsPublic || member.Visibility == Visibility.Protected.Keyword && IsInSubclass(declaring, named, isStatic: true, scope)))
            {
                return member.Kind == MetadataMemberKind.PropertyOrField
                    && declaring.FindValueMember(member.Name) is { IsStatic: true } value
                    && value.Type == type;
            }
        }

        return false;
    }

    /// <summary>
    /// Binds the operands of <c>==</c> or <c>!=</c>. A member with a leading dot in one is a member of the
    /// type of the other, which is therefore bound first.
    /// </summary>
    private (BoundExpression Left, BoundExpression Right) BindComparedOperands(BinaryExpression syntax, BindingContext context)
    {
        if (EndsInImplicitMember(syntax.Left) && !EndsInImplicitMember(syntax.Right))
        {
            var other = BindExpression(syntax.Right, context);
            return (BindExpression(syntax.Left, context, UseNextTo(other)), other);
        }

        var left = BindExpression(syntax.Left, context);
        return (left, BindExpression(syntax.Right, context, EndsInImplicitMember(syntax.Right) ? UseNextTo(left) : ExpressionUse.Value));

        // Where the other operand has no value, that is the only error.
        ExpressionUse UseNextTo(BoundExpression other)
            => other.Type != TypeSymbol.Error && CheckHasValue(other) ? ExpressionUse.ComparedWith(other.Type) : ExpressionUse.Misplaced;
    }

    /// <summary>
    /// Gets whether <paramref name="syntax"/> is a member with a leading dot, or a conditional or <c>??</c>
    /// that has one as the value of a branch or as an operand.
    /// </summary>
    private static bool EndsInImplicitMember(SyntaxNode? syntax) => syntax switch
    {
        ParenthesizedExpression parenthesized => EndsInImplicitMember(parenthesized.Expression),
        IfExpression conditional => EndsInImplicitMember(conditional.ThenBranch) || EndsInImplicitMember(conditional.ElseBranch),
        TernaryExpression ternary => EndsInImplicitMember(ternary.WhenTrue) || EndsInImplicitMember(ternary.WhenFalse),
        WhenExpression conditional => conditional.Entries.Any(static entry => EndsInImplicitMember(entry.Body)),
        BinaryExpression { Operator.Kind: BinaryOperatorKind.NullCoalescing } binary => EndsInImplicitMember(binary.Left) || EndsInImplicitMember(binary.Right),
        Block { Statements: [.., ExpressionStatement { Expression: var value }] } => EndsInImplicitMember(value),
        _ => ImplicitMemberOf(syntax) is not null,
    };

    /// <summary>
    /// Gets the member with a leading dot that <paramref name="syntax"/> is or calls, or <see langword="null"/>.
    /// </summary>
    private static ImplicitMemberExpression? ImplicitMemberOf(SyntaxNode? syntax) => syntax switch
    {
        ImplicitMemberExpression member => member,
        CallExpression { Callee: ImplicitMemberExpression member } => member,
        _ => null,
    };

    /// <summary>
    /// Gets the member with a leading dot that <paramref name="value"/> stands for and that did not bind,
    /// or <see langword="null"/>.
    /// </summary>
    private static ImplicitMemberExpression? ImplicitMemberOf(FlexibleValue value)
        => value is SettledValue { Expression: BoundErrorExpression { Syntax: var syntax } } ? ImplicitMemberOf(syntax) : null;

    /// <summary>
    /// Gets whether <paramref name="value"/>, bound against <paramref name="type"/>, ends in a member with a
    /// leading dot that <paramref name="type"/> does not have.
    /// </summary>
    private bool LacksImplicitMember(FlexibleValue value, TypeSymbol type, Scope scope) => value switch
    {
        SettledValue settled => ImplicitMemberOf(value) is { } member
            && !HasImplicitMember(type, member, isCalled: settled.Expression.Syntax is CallExpression, scope),
        FlexibleBlock block => block.Value is { } blockValue && LacksImplicitMember(blockValue, type, scope),
        FlexibleIf { Else: null } => false,
        _ => Branches(value).Any(branch => LacksImplicitMember(branch, type, scope)),
    };
}

using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Binding;

/// <summary>
/// The values that a call passes for the optional parameters of a .NET function that it leaves
/// out (rule 10.4.4).
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Adds what a call of <paramref name="function"/> passes for each parameter that no argument
    /// fills, after <paramref name="arguments"/>. None of it has an effect, so its place does not matter.
    /// </summary>
    /// <param name="list">The arguments that the program writes.</param>
    /// <param name="function">The function.</param>
    /// <param name="declaration">
    /// The .NET function that declares its default values: itself, or one that it overrides or implements (rule 4.9.3).
    /// </param>
    /// <param name="arguments">The bound arguments.</param>
    /// <param name="mapping">Which parameter each of them fills.</param>
    /// <param name="context">The context of the call.</param>
    /// <returns>The call, or <see langword="null"/> after reporting a parameter that needs an argument.</returns>
    private ChosenCall? AddOmittedArguments(
        ArgumentList list, FunctionSymbol function, MetadataFunction declaration, List<BoundExpression> arguments, ArgumentMapping mapping, BindingContext context)
    {
        var parameterForArgument = mapping.ParameterForArgument.ToList();
        foreach (var parameter in declaration.Parameters.Where(parameter => mapping.ArgumentForParameter[parameter.Ordinal] < 0))
        {
            if (BindOmittedArgument(list, declaration, parameter, mapping, context) is not { } value)
            {
                _diagnostics.Report(DiagnosticDescriptors.Binder.MissingArgument, list.Close.Span, function.Parameters[parameter.Ordinal].Name, function.DisplayName);
                return null;
            }

            arguments.Add(value);
            parameterForArgument.Add(parameter.Ordinal);
        }

        return new ChosenCall(function, arguments, parameterForArgument);
    }

    /// <summary>
    /// Creates what a call passes for <paramref name="parameter"/>, which no argument fills:
    /// information about the call if the parameter asks for it and the program writes the call, or its default value.
    /// </summary>
    /// <returns>The value, or <see langword="null"/> if the default in metadata is not one of the parameter's type.</returns>
    private BoundExpression? BindOmittedArgument(
        ArgumentList list, MetadataFunction function, ParameterSymbol parameter, ArgumentMapping mapping, BindingContext context)
    {
        var syntax = list.Syntax;
        var type = parameter.Type;
        var value = function.ReadDefault(parameter);
        var callerInfo = value.CallerInfo switch
        {
            _ when list.IsCallLeftOut => null,
            CallerInfo.LineNumber => ConstantValue.Create(_source.GetLineAndColumn(list.Open.Span.Start).Line),
            CallerInfo.MemberName => ConstantValue.Create(context.MemberName),
            CallerInfo.ArgumentExpression when FindArgument(list, function, value.ArgumentName, mapping) is { } argument
                => ConstantValue.Create(_source.GetText(WithoutParentheses(argument).Span)),
            _ => null,
        };
        if (callerInfo is not null && BindConstant(syntax, callerInfo, type) is { } information)
            return information;

        if (value.ConstructorArguments is { IsEmpty: false } arguments && type.NonNullable is MetadataTypeSymbol created)
            return BindConversion(CreateFromConstants(syntax, created, arguments), type);

        return value.Constant is { IsNull: false } constant ? BindConstant(syntax, constant, type) : new BoundTypedConstantExpression(syntax, null, type);
    }

    /// <summary>
    /// Creates a value of <paramref name="type"/> from <paramref name="value"/>, by the implicit
    /// conversions of C#, which wrote it for a parameter of that type.
    /// </summary>
    /// <returns>The value, or <see langword="null"/> if there is no such conversion.</returns>
    private BoundExpression? BindConstant(SyntaxNode syntax, ConstantValue value, TypeSymbol type)
    {
        switch (type)
        {
            case NullableTypeSymbol { UnderlyingType: var underlying }:
                return BindConstant(syntax, value, underlying) is { } present ? BindConversion(present, type) : null;
            case MetadataTypeSymbol { Namespace: "System", MetadataName: "Decimal" } number:
                return (value.Widen(SpecialType.Long) ?? value.Widen(SpecialType.UInt64)) is { } integer ? CreateFromConstants(syntax, number, [integer]) : null;
            // C# writes only a value of the enum itself, in its underlying type.
            case MetadataTypeSymbol { Kind: MetadataTypeKind.Enum }:
                return value.Type == SpecialType.String ? null : TypedConstant(value.Type);
            // C# has constants of these types, in as many bits as every platform has.
            case PrimitiveTypeSymbol { SpecialType: SpecialType.NInt }:
                return TypedConstant(SpecialType.Int);
            case PrimitiveTypeSymbol { SpecialType: SpecialType.NUInt }:
                return TypedConstant(SpecialType.UInt32);
            case PrimitiveTypeSymbol { IsNumeric: true } number:
                return value.Widen(number.SpecialType) is { } widened ? new BoundLiteralExpression(syntax, widened) : null;
            default:
                var literal = new BoundLiteralExpression(syntax, value);
                return CanConvert(literal, type) ? BindConversion(literal, type) : null;
        }

        BoundTypedConstantExpression? TypedConstant(SpecialType storage)
            => value.Widen(storage) is { } widened ? new BoundTypedConstantExpression(syntax, widened, type) : null;
    }

    /// <summary>
    /// Creates a value of the struct <paramref name="type"/> with its constructor for <paramref name="arguments"/>.
    /// </summary>
    private static BoundCallExpression CreateFromConstants(SyntaxNode syntax, MetadataTypeSymbol type, ImmutableArray<ConstantValue> arguments)
    {
        TypeSymbol[] types = [.. arguments.Select(static argument => TypeSymbol.FromSpecialType(argument.Type))];
        return new BoundCallExpression(
            syntax,
            type.GetRequiredMethod(MetadataMethod.ConstructorName, isStatic: false, types),
            [.. arguments.Select(argument => new BoundLiteralExpression(syntax, argument))]);
    }

    /// <summary>
    /// Finds the argument that fills the parameter <paramref name="name"/>.
    /// </summary>
    /// <returns>The argument, or <see langword="null"/> if there is no such parameter or it is left out.</returns>
    private static Expression? FindArgument(ArgumentList list, MetadataFunction function, string? name, ArgumentMapping mapping)
        => function.Parameters.FirstOrDefault(parameter => parameter.Name == name) is { } parameter
            && mapping.ArgumentForParameter[parameter.Ordinal] is >= 0 and var argument
                ? list.Arguments[argument].Expression
                : null;
}

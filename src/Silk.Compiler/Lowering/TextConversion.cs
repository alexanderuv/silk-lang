using System.Diagnostics;
using Silk.Compiler.Binding;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Lowering;

/// <summary>
/// Turns values into their text forms (spec section 3.8) with calls of .NET methods. <c>Print</c>,
/// string templates and <c>String + value</c> all go through here, so they always agree.
/// </summary>
/// <param name="core">The .NET types whose methods it calls.</param>
internal sealed class TextConversion(CoreTypes core)
{
    private readonly CoreTypes _core = core;

    // The methods it calls, each once a value needs it. Convert.ToString has an overload for each type.
    private readonly Dictionary<TypeSymbol, MetadataMethod> _convertToString = [];
    private MetadataMethod? _invariantCulture;
    private MetadataMethod? _toString;
    private MetadataMethod? _format;

    /// <summary>
    /// Returns the text of <paramref name="value"/>, which is already lowered, as a <c>String</c>
    /// that is not null. An expression without a value, such as a <c>return</c> or an error, is
    /// returned as it is, and so is a <c>String</c> that cannot be null.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="syntax">The syntax of the nodes that the conversion adds.</param>
    public BoundExpression ToText(BoundExpression value, SyntaxNode syntax)
    {
        switch (value)
        {
            case { Type.HasValue: false }:
                return value;

            case BoundTypedConstantExpression { Value: null, Type: NullableTypeSymbol }:
                return Literal("null", syntax);

            // The text does not depend on the type that the value has been converted to, so it is
            // found without the conversion, which would box a number.
            case BoundConversionExpression { Type.IsValueType: false } conversion:
                return ToText(conversion.Operand, syntax);
            case BoundIfExpression { Else: { } @else } conditional when EndsInObjectConversion(conditional):
                return new BoundIfExpression(
                    conditional.Syntax, conditional.Condition, ToText(conditional.Then, conditional.Then.Syntax ?? syntax), ToText(@else, @else.Syntax ?? syntax), TypeSymbol.String);
            case BoundBlockExpression { Value: { } last } block when EndsInObjectConversion(block):
                return new BoundBlockExpression(block.Syntax, block.Statements, ToText(last, last.Syntax ?? syntax));
        }

        // Every value of 'Nothing?' is null.
        if (value.Type == TypeSymbol.Null)
            return new BoundBlockExpression(syntax, [new BoundExpressionStatement(syntax, value)], Literal("null", syntax));

        // The method that gives the text of a smart-cast value runs on the object, as it does without the test.
        if (MayChangeForText(value.Type.NonNullable) && SmartCastObjects.Find(value, TypeSymbol.Any) is not null)
            return TextOfObject(new BoundConversionExpression(value, TypeSymbol.Any, syntax), syntax);

        if (value.Type is NullableTypeSymbol { IsValueType: true, UnderlyingType: var underlying })
            return TextOfNullable(value, underlying, syntax);

        if (value.Type is StructSymbol type && !_core.IsSubtype(type, _core.Formattable))
            return TextOfDeclaredStruct(value, type, syntax);

        return value.Type.ToStringConversion switch
        {
            ToStringConversion.Identity => MayBeNull(value) ? new BoundCoalesceExpression(syntax, value, Literal("null", syntax)) : value,
            ToStringConversion.BoolKeyword => Keyword(value, syntax),
            ToStringConversion.InvariantCulture => ConvertToString(value, syntax),
            ToStringConversion.NativeInteger => ConvertToString(
                new BoundConversionExpression(value, value.Type == TypeSymbol.NInt ? TypeSymbol.Long : TypeSymbol.UInt64), syntax),
            ToStringConversion.OwnMethod => value.Type.IsValueType ? TextOfStruct(value, syntax) : TextOfObject(value, syntax),
            _ => throw new UnreachableException($"Type '{value.Type.Name}' has no conversion to String."),
        };
    }

    /// <summary>
    /// Gets whether a value that <paramref name="value"/> gives is converted to <c>Any</c>, a base
    /// class or an interface there, as in the branches of a conditional whose type is <c>Any</c>.
    /// </summary>
    private static bool EndsInObjectConversion(BoundExpression value) => value switch
    {
        BoundConversionExpression conversion => !conversion.Type.IsValueType,
        BoundIfExpression { Else: { } @else } conditional => EndsInObjectConversion(conditional.Then) || EndsInObjectConversion(@else),
        BoundBlockExpression { Value: { } last } => EndsInObjectConversion(last),
        _ => false,
    };

    /// <summary>
    /// Gets whether <paramref name="text"/>, a <c>String</c> or <c>String?</c>, may be null. No text form is,
    /// but a <c>String?</c> can be, and .NET members can return a null string without saying so.
    /// </summary>
    private bool MayBeNull(BoundExpression text) => text switch
    {
        BoundLiteralExpression or BoundConcatenationExpression or BoundCoalesceExpression or BoundNotNullExpression => false,
        BoundCallExpression { Function: MetadataMethod method } => !IsConvertToString(method),
        // The generated ToString.
        BoundCallExpression { Function: MethodSymbol { IsGenerated: true } } => false,
        BoundIfExpression { Else: { } @else } conditional => MayBeNull(conditional.Then) || MayBeNull(@else),
        BoundBlockExpression { Value: { } last } => MayBeNull(last),
        _ => text.Type.HasValue,
    };

    /// <summary>
    /// Gets whether <paramref name="method"/> is a <c>Convert.ToString</c> of a number or a
    /// <c>Char</c>, which never returns null.
    /// </summary>
    private bool IsConvertToString(MetadataMethod method)
        => method.DeclaringType == _core.Convert
            && method is { Name: "ToString", Parameters: [{ Type.ToStringConversion: ToStringConversion.InvariantCulture }, ..] };

    /// <summary>
    /// Returns <c>value ? "true" : "false"</c>.
    /// </summary>
    private static BoundIfExpression Keyword(BoundExpression value, SyntaxNode syntax)
        => new(syntax, value, Literal("true", syntax), Literal("false", syntax), TypeSymbol.String);

    /// <summary>
    /// Returns <c>Convert.ToString(value, CultureInfo.InvariantCulture)</c> for a number or a <c>Char</c>.
    /// </summary>
    private BoundCallExpression ConvertToString(BoundExpression value, SyntaxNode syntax)
    {
        if (!_convertToString.TryGetValue(value.Type, out var method))
        {
            method = _core.Convert.GetRequiredMethod("ToString", isStatic: true, value.Type, _core.FormatProvider);
            _convertToString.Add(value.Type, method);
        }

        return new BoundCallExpression(syntax, method, [value, InvariantCulture(syntax)]);
    }

    /// <summary>
    /// Returns the text of <paramref name="value"/>, of the struct <paramref name="type"/> that the
    /// program declares and that is not formattable: what its <c>ToString</c> returns, or nothing if
    /// that is null. The method changes nothing, so it needs no copy of a struct that has an address.
    /// </summary>
    private BoundExpression TextOfDeclaredStruct(BoundExpression value, StructSymbol type, SyntaxNode syntax)
    {
        // The return type of the override is erroneous, which has been reported, so the text does not matter.
        if (type.ToStringMethod.ReturnType == TypeSymbol.Error)
            return new BoundBlockExpression(syntax, [new BoundExpressionStatement(syntax, value)], Literal("", syntax));

        if (value.IsPlace)
            return Call(value);

        var variable = new VariableSymbol("<value>", type);
        return new BoundBlockExpression(
            syntax, [new BoundVariableDeclaration(syntax, variable, value)], Call(new BoundVariableExpression(syntax, variable)));

        BoundExpression Call(BoundExpression receiver)
        {
            var text = new BoundCallExpression(syntax, type.ToStringMethod, [], receiver: receiver);
            return MayBeNull(text) ? new BoundCoalesceExpression(syntax, text, Literal("", syntax)) : text;
        }
    }

    /// <summary>
    /// Returns the text of <paramref name="value"/>, a .NET struct or enum, or a formattable struct
    /// that the program declares. Its method runs on a copy, unless the type says that it changes
    /// nothing. A .NET struct that may be formattable through an interface that is not referenced is
    /// boxed, to find out when the program runs.
    /// </summary>
    private BoundExpression TextOfStruct(BoundExpression value, SyntaxNode syntax)
    {
        var isFormattable = _core.IsSubtype(value.Type, _core.Formattable);
        if (!isFormattable && !IsKnownNotFormattable(value.Type))
            return TextOfObject(new BoundConversionExpression(value, TypeSymbol.Any, syntax), syntax);

        if (value.IsPlace && !MayChangeForText(value.Type))
            return OwnText(value, isFormattable, syntax);

        var variable = new VariableSymbol("<value>", value.Type);
        return new BoundBlockExpression(syntax,
            [new BoundVariableDeclaration(syntax, variable, value)],
            OwnText(new BoundVariableExpression(syntax, variable), isFormattable, syntax));
    }

    /// <summary>
    /// Gets whether the method that gives the text of a value of <paramref name="type"/> may change the value, as far as the type says:
    /// that of a primitive type or an enum does not, and neither does the <c>ToString()</c> of a struct that the program declares.
    /// </summary>
    private bool MayChangeForText(TypeSymbol type) => type switch
    {
        StructSymbol @struct => !@struct.IsReadOnly && _core.IsSubtype(@struct, _core.Formattable),
        MetadataTypeSymbol { IsValueType: true, IsReadOnly: false, Kind: not MetadataTypeKind.Enum } => true,
        _ => false,
    };

    /// <summary>
    /// Returns the text of <paramref name="value"/>, of the nullable value type <c>T?</c>, where <c>T</c> is
    /// <paramref name="underlying"/>: <c>{ let v = value; if v is T { text(v as T) } else { "null" } }</c>.
    /// </summary>
    private BoundBlockExpression TextOfNullable(BoundExpression value, TypeSymbol underlying, SyntaxNode syntax)
    {
        var variable = new VariableSymbol("<value>", value.Type);
        return new BoundBlockExpression(
            syntax,
            [new BoundVariableDeclaration(syntax, variable, value)],
            new BoundIfExpression(
                syntax,
                new BoundTypeTestExpression(syntax, Read(), underlying),
                ToText(new BoundCastExpression(syntax, Read(), underlying), syntax),
                Literal("null", syntax),
                TypeSymbol.String));

        BoundVariableExpression Read() => new(syntax, variable);
    }

    /// <summary>
    /// Returns the text of the object <paramref name="value"/> refers to, which may be a boxed
    /// value or null:
    /// <code>
    /// {
    ///     let v = value
    ///     if v is Any {
    ///         if v is Bool { v ? "true" : "false" }
    ///         else if v is IFormattable { v.ToString(null, CultureInfo.InvariantCulture) ?? "" }
    ///         else { v.ToString() ?? "" }
    ///     } else { "null" }
    /// }
    /// </code>
    /// A test that the type of <paramref name="value"/> answers is left out.
    /// </summary>
    /// <remarks>
    /// <c>Convert.ToString(object)</c> would not do: it prefers <c>IConvertible</c> to <c>IFormattable</c>, and so gives another
    /// text for an object that has both.
    /// </remarks>
    private BoundBlockExpression TextOfObject(BoundExpression value, SyntaxNode syntax)
    {
        // Null is tested for below, also where the type says that there is none.
        var type = value.Type.NonNullable;
        var variable = new VariableSymbol("<value>", type);

        var isFormattable = _core.IsSubtype(type, _core.Formattable);
        BoundExpression text = OwnText(Read(), isFormattable, syntax);
        if (!isFormattable && !IsKnownNotFormattable(type))
            text = If(Is(_core.Formattable), OwnText(As(_core.Formattable), isFormattable: true, syntax), text);
        if (_core.IsSubtype(TypeSymbol.Bool, type))
            text = If(Is(TypeSymbol.Bool), Keyword(As(TypeSymbol.Bool), syntax), text);
        text = If(Is(TypeSymbol.Any), text, Literal("null", syntax));

        return new BoundBlockExpression(syntax, [new BoundVariableDeclaration(syntax, variable, value)], text);

        BoundVariableExpression Read() => new(syntax, variable);
        BoundTypeTestExpression Is(TypeSymbol tested) => new(syntax, Read(), tested);
        BoundCastExpression As(TypeSymbol known) => new(syntax, Read(), known);
        BoundIfExpression If(BoundExpression condition, BoundExpression then, BoundExpression @else)
            => new(syntax, condition, then, @else, TypeSymbol.String);
    }

    /// <summary>
    /// Gets whether no value of <paramref name="type"/>, which is not known to be formattable, is:
    /// no other type derives from it, and all its base types and interfaces are known.
    /// </summary>
    private static bool IsKnownNotFormattable(TypeSymbol type)
        => type is ArrayTypeSymbol
            or ClassSymbol { CanBeExtended: false, DotNetBaseClass: null or { Supertypes.Missing: null } }
            or MetadataTypeSymbol { IsSealed: true, Supertypes.Missing: null };

    /// <summary>
    /// Returns the text that a method of <paramref name="value"/>, which is not null, gives: that of
    /// <c>IFormattable</c> with the default format and the invariant culture if
    /// <paramref name="isFormattable"/>, and otherwise <c>ToString()</c>. When the method returns
    /// null, the text is empty.
    /// </summary>
    private BoundCoalesceExpression OwnText(BoundExpression value, bool isFormattable, SyntaxNode syntax)
    {
        BoundCallExpression call;
        if (isFormattable)
        {
            _format ??= _core.Formattable.GetRequiredMethod("ToString", isStatic: false, TypeSymbol.String, _core.FormatProvider);
            BoundExpression defaultFormat = new BoundTypedConstantExpression(syntax, value: null, TypeSymbol.String);
            call = new BoundCallExpression(syntax, _format, [defaultFormat, InvariantCulture(syntax)], receiver: value);
        }
        else
        {
            _toString ??= _core.Object.GetRequiredMethod("ToString", isStatic: false);
            call = new BoundCallExpression(syntax, _toString, [], receiver: value);
        }

        return new BoundCoalesceExpression(syntax, call, Literal("", syntax));
    }

    /// <summary>
    /// Returns <c>CultureInfo.InvariantCulture</c> as an <c>IFormatProvider</c>.
    /// </summary>
    private BoundConversionExpression InvariantCulture(SyntaxNode syntax)
    {
        _invariantCulture ??= _core.CultureInfo.GetRequiredMethod("get_InvariantCulture", isStatic: true);
        return new BoundConversionExpression(new BoundCallExpression(syntax, _invariantCulture, []), _core.FormatProvider);
    }

    private static BoundLiteralExpression Literal(string text, SyntaxNode syntax) => new(syntax, ConstantValue.Create(text));
}

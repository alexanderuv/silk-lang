using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Binding;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Lowering;

/// <summary>
/// Rewrites a bound program into the fewer kinds of nodes that the emitter knows. Every operand is still evaluated
/// exactly once, in source order.
/// </summary>
internal sealed class Lowerer : BoundTreeRewriter
{
    private readonly CoreTypes _core;
    private readonly TextConversion _text;

    // Found once a call of 'Print' needs it.
    private MetadataMethod? _writeLine;

    // The calls of setters that run as stores in the backing field.
    private readonly FrozenSet<BoundCallExpression> _firstAssignments;

    // The locals that replace those of a safe call or '??' whose value comes from an object, which only the lowered
    // receiver shows.
    private readonly Dictionary<VariableSymbol, VariableSymbol> _valuesOfObjects = [];

    private Lowerer(BoundProgram program, FrozenSet<BoundCallExpression> firstAssignments)
    {
        _firstAssignments = firstAssignments;
        _core = program.Core;
        _text = new TextConversion(_core);
    }

    /// <summary>
    /// Lowers a program that has no errors, and adds the <see cref="GeneratedMethods"/> of its types.
    /// </summary>
    /// <param name="firstAssignments">
    /// The calls of setters that become stores in the backing field, because an override would run before the subclass
    /// has its own properties.
    /// </param>
    public static LoweredProgram Lower(BoundProgram program, FrozenSet<BoundCallExpression> firstAssignments)
    {
        var lowerer = new Lowerer(program, firstAssignments);
        var functions = new List<BoundFunction>(program.Functions.Count);
        BoundFunction? main = null;
        foreach (var function in program.Functions)
        {
            var lowered = lowerer.LowerFunction(function);
            functions.Add(lowered);
            if (function == program.MainFunction)
                main = lowered;
        }

        functions.AddRange(program.GeneratedMethods.Select(lowerer.LowerFunction));
        var rewritten = new LoweredProgram(
            [.. program.Types.Select(type => type.Rewrite(lowerer.RewriteBlock, lowerer.LowerDefaults))],
            program.Properties with { Initializers = lowerer.RewriteBlock(program.Properties.Initializers) },
            functions,
            main,
            program.Namespace);
        return BranchHoister.Rewrite(SmartCastObjects.Rewrite(rewritten));
    }

    protected internal override BoundNode VisitErrorExpression(BoundErrorExpression node)
        => throw new UnreachableException("A program with errors is not lowered.");

    private BoundFunction LowerFunction(BoundFunction function)
        => new(function.Symbol, function.Parameters, function.Body is { } body ? LowerBody(body, function.Symbol) : null, LowerDefaults(function), function.DefaultConstants)
        {
            MissingReturn = function.MissingReturn,
        };

    private IReadOnlyList<BoundExpression?> LowerDefaults(BoundCallable callable)
        => [.. callable.Defaults.Select(value => value is null ? null : RewriteExpression(value))];

    /// <summary>
    /// Lowers the body of a function and ends it explicitly. Flow analysis has checked that only a <c>Unit</c> function
    /// falls off its end.
    /// </summary>
    private BoundBlockStatement LowerBody(BoundBlockStatement body, FunctionSymbol function)
    {
        body = RewriteBlock(body);
        if (body.Statements is [.., BoundExpressionStatement { Expression: BoundReturnExpression }])
            return body;

        var syntax = body.Syntax ?? function.Declaration
            ?? throw new UnreachableException($"Function '{function.Name}' has no syntax.");
        BoundStatement end = function.ReturnType == TypeSymbol.Unit
            ? new BoundExpressionStatement(syntax, new BoundReturnExpression(syntax, value: null))
            : new BoundUnreachableStatement(syntax);
        return new BoundBlockStatement(body.Syntax, [.. body.Statements, end]);
    }

    protected internal override BoundNode VisitExpressionStatement(BoundExpressionStatement node)
        => node.Expression is BoundCallExpression { Function: AccessorSymbol { Property: var property } } call && _firstAssignments.Contains(call)
            ? new BoundFieldAssignmentStatement(call.Syntax, property.BackingField, call.Receiver, RewriteExpression(call.Arguments[0]))
            : base.VisitExpressionStatement(node);

    /// <summary>
    /// Lowers <c>when</c> to <c>{ let subject = s; if c1 || c2 { a } else if c3 { b } else { e } }</c>.
    /// </summary>
    protected internal override BoundNode VisitWhenExpression(BoundWhenExpression node)
    {
        var subject = RewriteOptional(node.Subject);
        var conditionals = RewriteExpression(node.ToConditionals());
        if (subject is null)
            return conditionals;

        var variable = node.SubjectVariable
            ?? throw new UnreachableException("A 'when' with a subject has a subject variable.");
        return new BoundBlockExpression(node.Syntax, [new BoundVariableDeclaration(subject.Syntax ?? node.Syntax, variable, subject)], conditionals);
    }

    /// <summary>
    /// Lowers a <c>for</c> over a range to a loop that tests the end before it steps, so that the variable never
    /// overflows. A <c>continue</c> goes to the step.
    /// </summary>
    /// <code>
    /// {
    ///     i = lower; end = upper
    ///     if i &lt;= end {
    ///         do { body } while i != end &amp;&amp; { ++i; true }
    ///     }
    /// }
    /// </code>
    protected internal override BoundNode VisitForRangeStatement(BoundForRangeStatement node)
    {
        var lower = RewriteExpression(node.Lower);
        var upper = RewriteExpression(node.Upper);
        var body = RewriteBlock(node.Body);

        var syntax = node.Syntax;
        var variable = node.Variable;
        var end = new VariableSymbol("<end>", variable.Type);

        BoundStatement step = new BoundExpressionStatement(syntax, Increment(syntax, variable));
        BoundExpression next = node.IsInclusive
            ? Binary(syntax, BinaryOperatorKind.And,
                Compare(syntax, BinaryOperatorKind.NotEquals, variable, end),
                new BoundBlockExpression(syntax, [step], new BoundLiteralExpression(syntax, ConstantValue.Create(true))))
            : new BoundBlockExpression(syntax, [step], Compare(syntax, BinaryOperatorKind.LessThan, variable, end));
        var loop = new BoundDoWhileStatement(syntax, node.Target, body, next);

        var isNotEmpty = Compare(syntax, node.IsInclusive ? BinaryOperatorKind.LessThanOrEqual : BinaryOperatorKind.LessThan, variable, end);
        var run = new BoundIfExpression(syntax, isNotEmpty, new BoundBlockExpression(syntax, [loop], value: null), @else: null, TypeSymbol.Unit);

        return new BoundBlockStatement(syntax,
        [
            new BoundVariableDeclaration(syntax, variable, lower),
            new BoundVariableDeclaration(syntax, end, upper),
            new BoundExpressionStatement(syntax, run),
        ]);
    }

    /// <summary>
    /// Lowers <c>value in lower...upper</c> to <c>{ v = value; lo = lower; hi = upper; v &gt;= lo &amp;&amp; v &lt;= hi
    /// }</c>.
    /// </summary>
    protected internal override BoundNode VisitRangeTestExpression(BoundRangeTestExpression node)
    {
        var syntax = node.Syntax;
        var declarations = new List<BoundStatement>(3);
        VariableSymbol Store(string name, BoundExpression operand)
        {
            var variable = new VariableSymbol(name, operand.Type);
            declarations.Add(new BoundVariableDeclaration(syntax, variable, RewriteExpression(operand)));
            return variable;
        }

        var value = Store("<value>", node.Value);
        var lower = Store("<lower>", node.Lower);
        var upper = Store("<upper>", node.Upper);

        BoundExpression test = node.IsNegated
            ? Binary(syntax, BinaryOperatorKind.Or,
                Compare(syntax, BinaryOperatorKind.LessThan, value, lower),
                Compare(syntax, node.IsInclusive ? BinaryOperatorKind.GreaterThan : BinaryOperatorKind.GreaterThanOrEqual, value, upper))
            : Binary(syntax, BinaryOperatorKind.And,
                Compare(syntax, BinaryOperatorKind.GreaterThanOrEqual, value, lower),
                Compare(syntax, node.IsInclusive ? BinaryOperatorKind.LessThanOrEqual : BinaryOperatorKind.LessThan, value, upper));
        return new BoundBlockExpression(syntax, declarations, test);
    }

    /// <summary>Lowers <c>"a$x"</c> to <c>Concat("a", text(x))</c>.</summary>
    protected internal override BoundNode VisitStringTemplateExpression(BoundStringTemplateExpression node)
        => Concatenate(node.Syntax, RewriteList(node.Parts));

    /// <summary>
    /// Lowers <c>a + b + c</c> to one <c>Concat(a, text(b), text(c))</c>, so that a long chain is not copied once per
    /// <c>+</c>.
    /// </summary>
    protected internal override BoundNode VisitBinaryExpression(BoundBinaryExpression node)
    {
        if (node.Operator.Kind is BoundBinaryOperatorKind.NullableEqual or BoundBinaryOperatorKind.NullableNotEqual)
            return node.Operator.ValueOperator is { } valueOperator ? LowerNullableEquality(node, valueOperator) : LowerNullTest(node);
        if (node.Operator.Kind != BoundBinaryOperatorKind.StringConcatenation)
            return base.VisitBinaryExpression(node);

        return Concatenate(node.Syntax, [.. node.GetConcatenated().Select(RewriteExpression)]);
    }

    /// <summary>
    /// Lowers an equality of nullable value types, so that the values are only compared when there are two.
    /// </summary>
    /// <code>
    /// { l = left; r = right; (l is T) == (r is U) &amp;&amp; (l !is T || l as T == r as U) }
    /// </code>
    private BoundBlockExpression LowerNullableEquality(BoundBinaryExpression node, BoundBinaryOperator valueOperator)
    {
        var syntax = node.Syntax;
        var isEqual = node.Operator.Kind == BoundBinaryOperatorKind.NullableEqual;
        var left = new VariableSymbol("<left>", node.Left.Type);
        var right = new VariableSymbol("<right>", node.Right.Type);
        var (hasLeft, hasRight) = (left.Type is NullableTypeSymbol, right.Type is NullableTypeSymbol);

        var values = new BoundBinaryExpression(syntax, ValueOf(left, valueOperator.LeftType), valueOperator, ValueOf(right, valueOperator.RightType));
        var tested = hasLeft ? left : right;
        BoundExpression test = isEqual == (hasLeft && hasRight)
            ? Binary(syntax, BinaryOperatorKind.Or, Not(syntax, IsPresent(tested)), values)
            : Binary(syntax, BinaryOperatorKind.And, IsPresent(tested), values);
        if (hasLeft && hasRight)
        {
            test = Binary(
                syntax,
                isEqual ? BinaryOperatorKind.And : BinaryOperatorKind.Or,
                Binary(syntax, isEqual ? BinaryOperatorKind.Equals : BinaryOperatorKind.NotEquals, IsPresent(left), IsPresent(right)),
                test);
        }

        return new BoundBlockExpression(
            syntax,
            [new BoundVariableDeclaration(syntax, left, RewriteExpression(node.Left)), new BoundVariableDeclaration(syntax, right, RewriteExpression(node.Right))],
            test);

        BoundExpression IsPresent(VariableSymbol variable) => IsNotNull(syntax, new BoundVariableExpression(syntax, variable));

        BoundExpression ValueOf(VariableSymbol variable, TypeSymbol type)
        {
            BoundExpression value = new BoundVariableExpression(syntax, variable);
            if (variable.Type is NullableTypeSymbol { UnderlyingType: var underlying })
                value = new BoundCastExpression(syntax, value, underlying);
            return value.Type == type ? value : new BoundConversionExpression(value, type, syntax);
        }
    }

    /// <summary>Lowers an equality with <c>null</c> to a test of the other operand, which calls nothing.</summary>
    private BoundExpression LowerNullTest(BoundBinaryExpression node)
    {
        var syntax = node.Syntax;
        var isLeftNull = node.Left.Type == TypeSymbol.Null;
        var (value, @null) = isLeftNull ? (node.Right, node.Left) : (node.Left, node.Right);
        var operand = RewriteExpression(value);
        List<BoundStatement> statements = [];
        if (@null is not BoundTypedConstantExpression || value.Type.IsValueType)
        {
            var variable = new VariableSymbol("<value>", value.Type);
            statements.Add(new BoundVariableDeclaration(syntax, variable, operand));
            operand = new BoundVariableExpression(syntax, variable);
        }

        if (@null is not BoundTypedConstantExpression)
            statements.Insert(isLeftNull ? 0 : 1, new BoundExpressionStatement(syntax, RewriteExpression(@null)));

        var isNotNull = IsNotNull(syntax, operand);
        BoundExpression test = node.Operator.Kind == BoundBinaryOperatorKind.NullableEqual ? Not(syntax, isNotNull) : isNotNull;
        return statements.Count == 0 ? test : new BoundBlockExpression(syntax, statements, test);
    }

    /// <summary>Tests that a reference, or a variable of a nullable value type, is not null.</summary>
    private static BoundTypeTestExpression IsNotNull(SyntaxNode syntax, BoundExpression value)
        => new(syntax, value, value.Type.IsValueType ? value.Type.NonNullable : TypeSymbol.Any);

    private static BoundUnaryExpression Not(SyntaxNode syntax, BoundExpression condition)
        => OperatorTable.ApplyUnary(syntax, UnaryOperatorKind.Not, condition) ?? throw new UnreachableException("'Bool' has '!'.");

    /// <summary>
    /// Joins the text of the parts, which are already lowered. Nested concatenations become part of this one, and empty
    /// literals are left out.
    /// </summary>
    private BoundExpression Concatenate(SyntaxNode syntax, IReadOnlyList<BoundExpression> parts)
    {
        var operands = ImmutableArray.CreateBuilder<BoundExpression>(parts.Count);
        foreach (var part in parts)
        {
            // An empty block is only its value. One around a smart-cast value makes it a copy, so that stays.
            var value = part;
            while (value is BoundBlockExpression { Statements: [], Value: { } inner } && (value.Syntax is not AsExpression || SmartCastObjects.Find(inner, TypeSymbol.Any) is null))
                value = inner;

            switch (value)
            {
                case BoundConcatenationExpression nested:
                    operands.AddRange(nested.Operands);
                    break;
                case BoundLiteralExpression { Value.Type: SpecialType.String } literal when literal.Value.StringValue.Length == 0:
                    break;
                default:
                    operands.Add(value);
                    break;
            }
        }

        switch (operands.Count)
        {
            case 0:
                return new BoundLiteralExpression(syntax, ConstantValue.Create(""));
            case 1:
                if (operands[0] is BoundLiteralExpression { Value.Type: SpecialType.String } only)
                    return new BoundLiteralExpression(syntax, only.Value);

                return _text.ToText(operands[0], syntax);
            default:
                for (var i = 0; i < operands.Count; i++)
                    operands[i] = _text.ToText(operands[i], SyntaxOf(operands[i]));

                return new BoundConcatenationExpression(syntax, operands.DrainToImmutable());
        }
    }

    /// <summary>
    /// Lowers <c>Print(value)</c> to <c>Console.WriteLine(text(value))</c>, so that it gives the same text as any other
    /// conversion.
    /// </summary>
    private BoundCallExpression LowerPrint(BoundCallExpression node)
    {
        if (node.Arguments is not [var value])
            throw new UnreachableException("Print takes one argument.");

        var argument = RewriteExpression(value);
        _writeLine ??= _core.Console.GetRequiredMethod("WriteLine", isStatic: true, TypeSymbol.String);
        return new BoundCallExpression(node.Syntax, _writeLine, [_text.ToText(argument, SyntaxOf(argument))]);
    }

    /// <summary>
    /// Lowers a call such as <c>ToInt()</c> to a conversion. One to the same type stays, because its result is a value
    /// that nothing changes later, unlike a variable.
    /// </summary>
    private BoundConversionExpression LowerNumericConversion(BoundCallExpression node)
    {
        if (node is not { Receiver: { } number, Arguments: [] })
            throw new UnreachableException("A numeric conversion member is called on a number, without arguments.");

        return new BoundConversionExpression(RewriteExpression(number), node.Type, node.Syntax);
    }

    /// <summary>
    /// Lowers a conversion to a nullable value type <c>U?</c> to ones that the emitter knows. That of a <c>T?</c>
    /// becomes <c>{ let v = value; if v is T { v as T } else { null } }</c>.
    /// </summary>
    protected internal override BoundNode VisitConversionExpression(BoundConversionExpression node)
    {
        var conversion = (BoundConversionExpression)base.VisitConversionExpression(node);
        if (conversion is not { Type: NullableTypeSymbol { IsValueType: true, UnderlyingType: var underlying } type, Operand: var operand, Syntax: { } syntax })
            return conversion;

        // Every value of 'Nothing?' is null.
        var @null = new BoundTypedConstantExpression(syntax, value: null, type);
        if (operand.Type == TypeSymbol.Null)
            return new BoundBlockExpression(syntax, [new BoundExpressionStatement(syntax, operand)], @null);
        if (operand.Type is not NullableTypeSymbol { UnderlyingType: var from })
            return Convert(operand);

        var variable = new VariableSymbol("<value>", operand.Type);
        return new BoundBlockExpression(
            syntax,
            [new BoundVariableDeclaration(syntax, variable, operand)],
            new BoundIfExpression(
                syntax,
                new BoundTypeTestExpression(syntax, Read(), from),
                Convert(new BoundCastExpression(syntax, Read(), from)),
                @null,
                type));

        BoundVariableExpression Read() => new(syntax, variable);
        BoundConversionExpression Convert(BoundExpression value)
            => new(value.Type == underlying ? value : new BoundConversionExpression(value, underlying, syntax), type, syntax);
    }

    /// <summary>
    /// Lowers <c>x is T?</c> to <c>{ let v = x; v !is Any || v is T }</c>, because null is a value of that type.
    /// </summary>
    protected internal override BoundNode VisitTypeTestExpression(BoundTypeTestExpression node)
    {
        if (node.TestedType is not NullableTypeSymbol { UnderlyingType: var underlying })
            return base.VisitTypeTestExpression(node);

        var syntax = node.Syntax;
        var variable = new VariableSymbol("<value>", node.Operand.Type);
        return new BoundBlockExpression(
            syntax,
            [new BoundVariableDeclaration(syntax, variable, RewriteExpression(node.Operand))],
            Binary(syntax, BinaryOperatorKind.Or, Not(syntax, IsNotNull(syntax, Read())), new BoundTypeTestExpression(syntax, Read(), underlying)));

        BoundVariableExpression Read() => new(syntax, variable);
    }

    protected internal override BoundNode VisitSafeCallExpression(BoundSafeCallExpression node)
    {
        var (syntax, type) = (node.Syntax, node.Type);
        var receiver = RewriteExpression(node.Receiver);
        var present = WithObject(node.Present, receiver);
        var access = RewriteExpression(node.Access);
        if (!type.HasValue)
            return IfPresent(syntax, receiver, present, access, otherwise: null);

        return IfPresent(
            syntax,
            receiver,
            present,
            access.Type == type ? access : new BoundConversionExpression(access, type, syntax),
            new BoundTypedConstantExpression(syntax, value: null, type));
    }

    protected internal override BoundNode VisitNullCoalescingExpression(BoundNullCoalescingExpression node)
    {
        var left = RewriteExpression(node.Left);
        var present = WithObject(node.Present, left);
        return IfPresent(node.Syntax, left, present, RewriteExpression(node.Value), RewriteExpression(node.Right));
    }

    /// <summary>
    /// Returns the local to use for the value of a safe call or <c>??</c>. If that is taken out of an object, it is a
    /// new one that also has the object.
    /// </summary>
    private VariableSymbol WithObject(VariableSymbol present, BoundExpression receiver)
    {
        if (!present.Type.IsValueType || ObjectOf(receiver) is not { } @object)
            return present;

        var replacement = new VariableSymbol(present.Name, present.Type, present.IsMutable) { IsCopyOfNullable = present.IsCopyOfNullable, Object = @object };
        _valuesOfObjects[present] = replacement;
        return replacement;
    }

    /// <summary>Reads the local that <see cref="WithObject"/> put in place of another one.</summary>
    protected internal override BoundNode VisitVariableExpression(BoundVariableExpression node)
        => _valuesOfObjects.TryGetValue(node.Variable, out var replacement) ? new BoundVariableExpression(node.Syntax, replacement) : node;

    /// <summary>Stores the operand of <c>a!!</c> in a local if its address is needed and it has none.</summary>
    protected internal override BoundNode VisitNotNullExpression(BoundNotNullExpression node)
    {
        var check = (BoundNotNullExpression)base.VisitNotNullExpression(node);
        return InVariable(check, check.Operand, static (syntax, value) => new BoundNotNullExpression(syntax, value));
    }

    /// <summary>
    /// Reads the value of a <c>Nullable&lt;T&gt;</c> after a smart cast, whose address is needed as for <c>!!</c>.
    /// </summary>
    protected internal override BoundNode VisitCastExpression(BoundCastExpression node)
    {
        var cast = (BoundCastExpression)base.VisitCastExpression(node);
        return cast.Operand.Type is NullableTypeSymbol ? InVariable(cast, cast.Operand, (syntax, value) => new BoundCastExpression(syntax, value, node.Type, node.Kind)) : cast;
    }

    /// <summary>
    /// Returns <paramref name="node"/> if its operand needs no address or has one, and otherwise what
    /// <paramref name="create"/> makes with a local that holds the operand.
    /// </summary>
    private static BoundExpression InVariable(BoundExpression node, BoundExpression operand, Func<SyntaxNode, BoundExpression, BoundExpression> create)
    {
        if (!operand.Type.IsValueType || operand is BoundVariableExpression or BoundParameterExpression)
            return node;

        var syntax = node.Syntax!;
        var value = new VariableSymbol("<value>", operand.Type) { Object = ObjectOf(operand) };
        return new BoundBlockExpression(syntax, [new BoundVariableDeclaration(syntax, value, operand)], create(syntax, new BoundVariableExpression(syntax, value)));
    }

    /// <summary>
    /// Creates the local for the object that a smart-cast value was taken out of, or returns <see langword="null"/> if
    /// there is none.
    /// </summary>
    private static VariableSymbol? ObjectOf(BoundExpression value)
        => SmartCastObjects.Find(value, TypeSymbol.Any) is null ? null : new VariableSymbol("<object>", TypeSymbol.Any);

    /// <summary>
    /// Chooses by whether <paramref name="receiver"/> is null: <c>{ let present = receiver; if present is Any { then }
    /// else { otherwise } }</c>.
    /// </summary>
    /// <param name="receiver">
    /// The value, of a nullable type unless it is the receiver of a safe call that is not needed.
    /// </param>
    /// <param name="present">
    /// The local that <paramref name="then"/> uses for the value, of the type without the <c>?</c>.
    /// </param>
    /// <param name="otherwise">
    /// What is evaluated for null, or <see langword="null"/> if the choice has no value.
    /// </param>
    private static BoundBlockExpression IfPresent(
        SyntaxNode syntax, BoundExpression receiver, VariableSymbol present, BoundExpression then, BoundExpression? otherwise)
    {
        if (!present.Type.IsValueType)
            return Choose(present, receiver.Type is NullableTypeSymbol ? new BoundConversionExpression(receiver, present.Type, syntax) : receiver, then);

        var value = new VariableSymbol("<value>", receiver.Type) { Object = present.Object };
        var read = new BoundCastExpression(syntax, new BoundVariableExpression(syntax, value), present.Type);
        return Choose(value, receiver, new BoundBlockExpression(syntax, [new BoundVariableDeclaration(syntax, present, read)], then));

        BoundBlockExpression Choose(VariableSymbol tested, BoundExpression initializer, BoundExpression whenPresent)
            => new(
                syntax,
                [new BoundVariableDeclaration(syntax, tested, initializer)],
                new BoundIfExpression(syntax, IsNotNull(syntax, new BoundVariableExpression(syntax, tested)), whenPresent, otherwise, otherwise is null ? TypeSymbol.Unit : then.Type));
    }

    private static SyntaxNode SyntaxOf(BoundExpression value)
        => value.Syntax ?? throw new UnreachableException("A value converted to text has syntax.");

    /// <summary>
    /// Lowers a call so that its arguments are in parameter order but still evaluated in source order:
    /// <c>F(c: x(), a: y())</c> becomes <c>{ let c = x(); F(y(), c) }</c>. A call of an intrinsic is replaced.
    /// </summary>
    protected internal override BoundNode VisitCallExpression(BoundCallExpression node)
    {
        Debug.Assert(!_firstAssignments.Contains(node), "An assignment is a statement.");
        switch (node.Function.Intrinsic)
        {
            case null:
                break;
            case Intrinsic.Print:
                return LowerPrint(node);
            case Intrinsic.NumericConversion:
                return LowerNumericConversion(node);
            default:
                throw new UnreachableException($"Unexpected intrinsic '{node.Function.Intrinsic}'.");
        }

        if (node.ToCallOnCopies() is { } onCopies)
            return Visit(onCopies);

        var call = (BoundCallExpression)base.VisitCallExpression(node);
        var declarations = new List<BoundStatement>();
        if (call.NeedsReceiverCopy)
            call = StoreReceiver(call, declarations);
        if (!call.IsInParameterOrder && call.ParameterForArgument is { } parameterForArgument)
            call = PassInParameterOrder(call, parameterForArgument, declarations);
        if (call is { Receiver.Type: StructSymbol, Function.ContainingType.IsInterface: true })
            call = StoreArguments(call, declarations);
        if (call.Function.Parameters.Any(static parameter => parameter.IsIn))
            call = StoreReferencedValues(call);

        BoundExpression value = declarations.Count == 0 ? call : new BoundBlockExpression(node.Syntax, declarations, call);
        return MayReturnNullText(call) ? new BoundNotNullExpression(node.Syntax, value) : value;
    }

    /// <summary>
    /// Gets whether this is a call of <c>ToString()</c> that may return null, although its type says that it doesn't.
    /// </summary>
    private static bool MayReturnNullText(BoundCallExpression call)
        => call is { Receiver.Type: var receiver, Function: { Name: "ToString", Parameters: [], ReturnType: var type } function }
            && type == TypeSymbol.String
            && function is not MethodSymbol { IsGenerated: true }
            && (receiver is not (PrimitiveTypeSymbol or { IsEnum: true }) || receiver == TypeSymbol.Any);

    /// <summary>
    /// Reads the receiver from a local, whose declaration is added to <paramref name="declarations"/>.
    /// </summary>
    private static BoundCallExpression StoreReceiver(BoundCallExpression call, List<BoundStatement> declarations)
    {
        if (call.Receiver is not { } receiver)
            throw new UnreachableException("Only a call of an instance method has a receiver to store.");

        // The call may change the local, which nothing else reads.
        var variable = new VariableSymbol("<receiver>", receiver.Type, isMutable: true);
        declarations.Add(new BoundVariableDeclaration(call.Syntax, variable, receiver));
        return call.With(call.Arguments, call.ParameterForArgument, new BoundVariableExpression(call.Syntax, variable));
    }

    /// <summary>
    /// Puts the arguments in parameter order. Those that must run first are stored in locals, which are added to
    /// <paramref name="declarations"/>.
    /// </summary>
    private static BoundCallExpression PassInParameterOrder(
        BoundCallExpression node, IReadOnlyList<int> parameterForArgument, List<BoundStatement> declarations)
    {
        var arguments = node.Arguments;

        // The arguments that stay in place run after every stored one. So they are the longest run at the end of the
        // source whose parameters are in order, not counting those without an effect.
        var inPlace = new bool[arguments.Count];
        var firstInPlaceParameter = int.MaxValue;
        for (var i = arguments.Count - 1; i >= 0; i--)
        {
            if (arguments[i] is BoundLiteralExpression or BoundTypedConstantExpression
                || arguments[i] is BoundVariableExpression && node.ParameterOf(i).TakesVariable)
            {
                inPlace[i] = true;
            }
            else if (parameterForArgument[i] < firstInPlaceParameter)
            {
                inPlace[i] = true;
                firstInPlaceParameter = parameterForArgument[i];
            }
            else
            {
                // Every effect before a stored argument must run before it, so it is stored too.
                firstInPlaceParameter = int.MinValue;
            }
        }

        // The receiver is evaluated before the arguments, so it is stored too. One passed by address is a place that is
        // read when the call runs, so only the object, or the array and index, that it is in are stored.
        if (inPlace.Contains(false) && node.Receiver is { } receiver and not (BoundLiteralExpression or BoundSelfExpression))
        {
            node = node.ReceiverPassing is ReceiverPassing.Reference or ReceiverPassing.Boxed
                ? StoreReceiver(node, declarations)
                : node.With(arguments, parameterForArgument, Places.StoreReceiver(node.Syntax, receiver, declarations));
        }

        var syntax = node.Syntax;
        var parameters = node.Function.Parameters;
        var passed = new List<(int Parameter, BoundExpression Argument)>(arguments.Count);
        for (var i = 0; i < arguments.Count; i++)
        {
            var index = parameterForArgument[i];
            if (inPlace[i])
            {
                passed.Add((index, arguments[i]));
                continue;
            }

            var parameter = parameters[index];
            if (parameter.IsIn && Places.HasAddress(arguments[i]))
            {
                passed.Add((index, Places.StoreReference(syntax, arguments[i], declarations)));
                continue;
            }

            // The local has the parameter's type, which an argument of type 'Nothing' lacks. A call may assign the
            // variable that a reference refers to.
            var variable = new VariableSymbol($"<{parameter.Name}>", parameter.Type, isMutable: parameter.TakesVariable, isReference: parameter.TakesVariable);
            declarations.Add(new BoundVariableDeclaration(syntax, variable, arguments[i]));
            passed.Add((index, new BoundVariableExpression(syntax, variable)));
        }

        // The sort is stable, so the arguments of a 'vararg' parameter keep their order.
        (int Parameter, BoundExpression Argument)[] ordered = [.. passed.OrderBy(static argument => argument.Parameter)];
        return node.With(
            [.. ordered.Select(static argument => argument.Argument)],
            [.. ordered.Select(static argument => argument.Parameter)],
            node.Receiver);
    }

    /// <summary>
    /// Stores the arguments that could change the struct that a default interface member is called on. The member runs
    /// on a copy, which the JIT of .NET 10 otherwise makes before the arguments run, unless it optimizes.
    /// </summary>
    private static BoundCallExpression StoreArguments(BoundCallExpression call, List<BoundStatement> declarations)
    {
        var stored = Places.CountToStore(call.Arguments);
        if (stored == 0)
            return call;

        var receiver = Places.StoreReceiver(call.Syntax, call.Receiver!, declarations);
        return call.With(
            [.. call.Arguments.Select((argument, i) => i < stored ? Places.StoreArgument(call.Syntax, argument, call.ParameterOf(i).Type, declarations) : argument)],
            call.ParameterForArgument,
            receiver);
    }

    /// <summary>
    /// Stores each argument of an <c>in</c> parameter that has no address to pass in a local when its turn comes.
    /// </summary>
    private static BoundCallExpression StoreReferencedValues(BoundCallExpression call)
    {
        var syntax = call.Syntax;
        var parameters = call.Function.Parameters;
        BoundExpression[] arguments =
        [
            .. call.Arguments.Select((argument, i) =>
            {
                var parameter = parameters[call.ParameterForArgument?[i] ?? i];
                if (!parameter.IsIn || Places.HasAddress(argument))
                    return argument;

                // The local has the parameter's type, which an argument of type 'Nothing' lacks.
                var variable = new VariableSymbol($"<{parameter.Name}>", parameter.Type);
                return new BoundBlockExpression(
                    syntax, [new BoundVariableDeclaration(syntax, variable, argument)], new BoundVariableExpression(syntax, variable));
            }),
        ];
        return call.With(arguments, call.ParameterForArgument, call.Receiver);
    }

    /// <summary>Compares two locals, each read by a node of its own, so that the lowered tree shares no node.</summary>
    private static BoundExpression Compare(SyntaxNode syntax, BinaryOperatorKind kind, VariableSymbol left, VariableSymbol right)
        => Binary(syntax, kind, new BoundVariableExpression(syntax, left), new BoundVariableExpression(syntax, right));

    private static BoundIncrementExpression Increment(SyntaxNode syntax, VariableSymbol variable)
    {
        var increment = OperatorTable.LookupUnary(UnaryOperatorKind.PrefixIncrement, variable.Type)
            ?? throw new UnreachableException($"No increment for '{variable.Type.Name}'.");
        return new BoundIncrementExpression(syntax, variable, increment);
    }

    /// <summary>Creates a binary operator whose operands are converted as the binder does it.</summary>
    private static BoundExpression Binary(SyntaxNode syntax, BinaryOperatorKind kind, BoundExpression left, BoundExpression right)
    {
        if (kind is BinaryOperatorKind.And or BinaryOperatorKind.Or)
            return OperatorTable.JoinConditions(syntax, kind, left, right);

        return OperatorTable.ApplyBinary(syntax, kind, left, right).Expression
            ?? throw new UnreachableException($"No operator '{kind}' for '{left.Type.Name}' and '{right.Type.Name}'.");
    }
}

using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Lowering;

/// <summary>
/// Rewrites a bound program, function bodies and parameter defaults alike, into the
/// lowered node set that flow analysis and the emitter handle. It runs after binding
/// and before flow analysis and emitting.
/// </summary>
/// <remarks>
/// It rewrites:
/// <list type="bullet">
/// <item><c>when</c> into a chain of <c>if</c>s, after storing the subject in its local;</item>
/// <item><c>for</c> over a range into a counting <c>do-while</c> that never overflows;</item>
/// <item>a range test into comparisons of its operands, each evaluated once;</item>
/// <item>a string template, and a chain of <c>String + value</c>, into one flat
/// concatenation of strings, with each value converted to text explicitly;</item>
/// <item>a call of the intrinsic <c>Print</c> into one of <c>Console.WriteLine</c> with the text of its argument;</item>
/// <item>a call of a numeric conversion member, such as <c>ToInt()</c>, into a conversion of its receiver;</item>
/// <item>a call whose named arguments are out of parameter order into one that passes
/// them in parameter order, after storing in locals those that must run first;</item>
/// <item>the receiver of a method that takes its address, unless it is a variable or field that
/// the method may run on, into a local;</item>
/// <item>a call that changes a struct read from a property, because the method is <c>mutating</c>
/// or takes a field of it by reference, into one that uses a copy, which is then stored back;</item>
/// <item>an argument of an <c>in</c> parameter that has no address to pass into a local;</item>
/// <item>a test for a nullable type into one for null and one for the type without the <c>?</c>;</item>
/// <item>a conversion to a nullable value type that also converts the value into one of the value alone, which null skips;</item>
/// <item>a safe call, and <c>??</c>, into a test of its receiver or left operand, stored in a local, for null;</item>
/// <item>the operand of <c>!!</c> of a nullable value type, unless it is a local or parameter, into a local;</item>
/// <item><c>==</c> with a nullable value type or with <c>null</c> into tests for null and a comparison of the values;</item>
/// <item>the end of each function body into an explicit <c>return</c>, or, for a
/// function that returns a value, an unreachable end.</item>
/// </list>
/// Every rewrite evaluates the operands it keeps exactly once, in source order.
/// <para>
/// A program that bound with errors is lowered too, so that flow analysis runs on it.
/// An operator the lowerer would build for an operand of type <c>Error</c> becomes an
/// error expression, except <c>&amp;&amp;</c> and <c>||</c>, whose flow it keeps. That error has
/// no syntax, since it takes the place of no code that the program has. The
/// binder makes a template or <c>String + value</c> with a part that has no text an
/// error expression; the lowerer passes an error argument of <c>Print</c> on
/// unconverted. The error for rejected code gets the conditionals in that code, lowered, since
/// what their branches do still counts.
/// </para>
/// </remarks>
internal sealed class Lowerer : BoundTreeRewriter
{
    private readonly CoreTypes _core;
    private readonly TextConversion _text;

    // Console.WriteLine(String), once a call of Print needs it
    private MetadataMethod? _writeLine;

    // Those of the program, also in rejected code
    private readonly IReadOnlyDictionary<SyntaxNode, BoundExpression> _conditionals;

    // The errors about a name in an expression that nothing has, each reported at the name.
    private static readonly FrozenSet<DiagnosticDescriptor> ErrorsOfNonexistentNames =
    [
        DiagnosticDescriptors.Binder.UndefinedIdentifier,
        DiagnosticDescriptors.Binder.UndefinedFunction,
        DiagnosticDescriptors.Binder.UnknownMember,
        DiagnosticDescriptors.Binder.UnknownMemberOfHidingValue,
        DiagnosticDescriptors.Binder.UndefinedType,
        DiagnosticDescriptors.Binder.UndefinedTypeInNamespace,
        DiagnosticDescriptors.Binder.UnknownTypeLabel,
    ];

    // The locals that replace those of a safe call or '??' whose value comes from an object, which only the lowered receiver shows.
    private readonly Dictionary<VariableSymbol, VariableSymbol> _valuesOfObjects = [];

    private Lowerer(BoundProgram program)
    {
        _core = program.Core;
        _text = new TextConversion(_core);
        _conditionals = program.Conditionals;
    }

    /// <summary>
    /// Returns the types, top-level properties, functions and Main of <paramref name="program"/>, with every body,
    /// initializer and parameter default lowered, and the <see cref="GeneratedMethods"/> of its types. The
    /// diagnostics and global scope of the program, which flow analysis and emitting do not use, are
    /// not carried over.
    /// </summary>
    public static LoweredProgram Lower(BoundProgram program)
    {
        var lowerer = new Lowerer(program);
        var functions = new List<BoundFunction>(program.Functions.Count);
        BoundFunction? main = null;
        foreach (var function in program.Functions)
        {
            var lowered = lowerer.LowerFunction(function);
            functions.Add(lowered);
            if (function == program.MainFunction)
                main = lowered;
        }

        functions.AddRange(program.Structs.SelectMany(GeneratedMethods.Of).Select(lowerer.LowerFunction));
        functions.AddRange(program.Types.SelectMany(static type => GeneratedMethods.Bridges(type.Symbol)).Select(lowerer.LowerFunction));
        return new LoweredProgram(
            [.. program.Types.Select(type => type.Rewrite(lowerer.RewriteBlock, lowerer.LowerDefaults))],
            program.Properties with { Initializers = lowerer.RewriteBlock(program.Properties.Initializers) },
            functions,
            main,
            program.Namespace)
        {
            NonexistentNames = program.Diagnostics.Where(static error => ErrorsOfNonexistentNames.Contains(error.Descriptor)).Select(static error => error.Span).ToHashSet(),
        };
    }

    private BoundFunction LowerFunction(BoundFunction function)
        => new(function.Symbol, function.Parameters, function.Body is { } body ? LowerBody(body, function.Symbol) : null, LowerDefaults(function), function.DefaultConstants)
        {
            MissingReturn = function.MissingReturn,
        };

    private IReadOnlyList<BoundExpression?> LowerDefaults(BoundCallable callable)
        => [.. callable.Defaults.Select(value => value is null ? null : RewriteExpression(value))];

    /// <summary>
    /// Lowers <paramref name="body"/>, that of <paramref name="function"/>, and ends it explicitly unless it already ends in a
    /// <c>return</c>: a <c>Unit</c> function may fall off its end, so it returns there;
    /// no other function may, so its end is marked unreachable, which flow analysis checks.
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

    /// <summary>
    /// Lowers <c>when</c> to <c>{ let subject = s; if c1 || c2 { a } else if c3 { b } else { e } }</c>.
    /// The last entry of an exhaustive <c>when</c> becomes the final <c>else</c>. Its conditions are only evaluated if they are
    /// more than comparisons with literals (rule 5.10.1).
    /// </summary>
    protected internal override BoundNode VisitWhenExpression(BoundWhenExpression node)
    {
        var subject = RewriteOptional(node.Subject);
        var entries = RewriteList(node.Entries);
        var @else = RewriteOptional(node.Else);

        var tested = node.IsExhaustive ? entries.Count - 1 : entries.Count;
        var chain = @else;
        if (node.IsExhaustive)
        {
            var last = entries[^1];
            chain = node.Entries[^1].Conditions.All(IsComparisonWithLiteral)
                ? last.Body
                : new BoundBlockExpression(last.Syntax, [new BoundExpressionStatement(last.Syntax, ConditionOf(last))], last.Body);
        }

        for (var i = tested - 1; i >= 0; i--)
        {
            var entry = entries[i];
            chain = new BoundIfExpression(entry.Syntax, ConditionOf(entry), entry.Body, chain, node.Type);
        }

        chain ??= new BoundBlockExpression(node.Syntax, [], value: null);
        if (subject is null)
            return chain;

        var variable = node.SubjectVariable
            ?? throw new UnreachableException("A 'when' with a subject has a subject variable.");
        var declaration = new BoundVariableDeclaration(subject.Syntax ?? node.Syntax, variable, subject);
        return new BoundBlockExpression(node.Syntax, [declaration], chain);

        static BoundExpression ConditionOf(BoundWhenEntry entry)
            => entry.Conditions.Aggregate((left, right) => Binary(entry.Syntax, BinaryOperatorKind.Or, left, right));

        static bool IsComparisonWithLiteral(BoundExpression condition)
            => condition is BoundBinaryExpression { Right: BoundLiteralExpression or BoundTypedConstantExpression };
    }

    /// <summary>
    /// Adds the conditionals in rejected code to the error that stands for it.
    /// </summary>
    protected internal override BoundNode VisitErrorExpression(BoundErrorExpression node)
    {
        if (node is not { Kind: BoundErrorKind.Rejected, Syntax: { } syntax })
            return node;

        Dictionary<SyntaxNode, BoundExpression>? found = null;
        AddConditionals(syntax);
        return found is null ? node : new BoundErrorExpression(syntax, node.Kind, found);

        void AddConditionals(SyntaxNode code)
        {
            if (_conditionals.TryGetValue(code, out var conditional))
            {
                (found ??= []).Add(code, RewriteExpression(conditional));
                return;
            }

            foreach (var child in code.Children)
                AddConditionals(child);
        }
    }

    /// <summary>
    /// Lowers <c>for i in lower...upper { body }</c> (or <c>..&lt;</c>) to a loop that tests
    /// the end before stepping, so the variable never passes it:
    /// <code>
    /// {
    ///     i = lower; end = upper
    ///     if i &lt;= end {                     (i &lt; end for ..&lt;)
    ///         do { body } while i != end &amp;&amp; { ++i; true }      (..&lt;: { ++i; i &lt; end })
    ///     }
    /// }
    /// </code>
    /// The <c>do-while</c> is the <c>for</c>'s jump target, so <c>continue</c> goes to the step.
    /// </summary>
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
    /// Lowers <c>value in lower...upper</c> to
    /// <c>{ v = value; lo = lower; hi = upper; v &gt;= lo &amp;&amp; v &lt;= hi }</c>
    /// (<c>v &lt; hi</c> for <c>..&lt;</c>), and <c>!in</c> to <c>v &lt; lo || v &gt; hi</c>
    /// (<c>v &gt;= hi</c> for <c>..&lt;</c>).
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

    /// <summary>
    /// Lowers a template to the concatenation of the text of its parts, left to right:
    /// <c>"a$x"</c> becomes <c>Concat("a", text(x))</c>.
    /// </summary>
    protected internal override BoundNode VisitStringTemplateExpression(BoundStringTemplateExpression node)
        => Concatenate(node.Syntax, RewriteList(node.Parts));

    /// <summary>
    /// Lowers <c>String + value</c> to the concatenation of both operands' text. A chain
    /// <c>a + b + c</c>, which is <c>(a + b) + c</c>, becomes one flat
    /// <c>Concat(a, text(b), text(c))</c>: its left spine is walked in a loop, so a long
    /// chain is neither recursed into nor copied once per <c>+</c>.
    /// </summary>
    protected internal override BoundNode VisitBinaryExpression(BoundBinaryExpression node)
    {
        if (node.Operator.Kind is BoundBinaryOperatorKind.NullableEqual or BoundBinaryOperatorKind.NullableNotEqual)
            return node.Operator.ValueOperator is { } valueOperator ? LowerNullableEquality(node, valueOperator) : LowerNullTest(node);
        if (node.Operator.Kind != BoundBinaryOperatorKind.StringConcatenation)
            return base.VisitBinaryExpression(node);

        var rights = new Stack<BoundExpression>();
        BoundExpression first = node;
        while (first is BoundBinaryExpression { Operator.Kind: BoundBinaryOperatorKind.StringConcatenation } binary)
        {
            rights.Push(binary.Right);
            first = binary.Left;
        }

        var parts = new List<BoundExpression>(rights.Count + 1) { RewriteExpression(first) };
        while (rights.TryPop(out var right))
            parts.Add(RewriteExpression(right));
        return Concatenate(node.Syntax, parts);
    }

    /// <summary>
    /// Lowers an equality of two operands of value types, of which one or both may be null, to
    /// <c>{ l = left; r = right; (l is T) == (r is U) &amp;&amp; (l !is T || l as T == r as U) }</c>, and <c>!=</c> to
    /// <c>(l is T) != (r is U) || (l is T &amp;&amp; l as T != r as U)</c>. If only <c>left</c> may be null, that is
    /// <c>l is T &amp;&amp; l as T == r</c>, and <c>l !is T || l as T != r</c>. So the values are only compared when there are two.
    /// </summary>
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

    /// <summary>
    /// Lowers an equality with <c>null</c> to a test of the other operand, which calls nothing. That is stored in a local if it
    /// is of a nullable value type, whose test needs one, or if the operand that is null is more than the literal.
    /// </summary>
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

    /// <summary>
    /// Tests that <paramref name="value"/>, a reference or a variable of a nullable value type, is not null.
    /// </summary>
    private static BoundTypeTestExpression IsNotNull(SyntaxNode syntax, BoundExpression value)
        => new(syntax, value, value.Type.IsValueType ? value.Type.NonNullable : TypeSymbol.Any);

    private static BoundUnaryExpression Not(SyntaxNode syntax, BoundExpression condition)
        => OperatorTable.ApplyUnary(syntax, UnaryOperatorKind.Not, condition) ?? throw new UnreachableException("'Bool' has '!'.");

    /// <summary>
    /// Joins the text of <paramref name="parts"/>, which are already lowered, left to
    /// right. Each empty block is first replaced by its value; then nested
    /// concatenations are spliced in and empty string literals are dropped; then each
    /// part left is converted to text (see <see cref="TextConversion"/>). What remains is one
    /// <see cref="BoundConcatenationExpression"/>, or, with one part, that part's text,
    /// or, with none, the empty string.
    /// </summary>
    /// <remarks>
    /// A result that the lowerer builds in place of the whole expression takes its
    /// <paramref name="syntax"/>, so a diagnostic about it points at the expression's
    /// start: the concatenation, the empty string, and a lone part's conversion or
    /// literal. A lone part that already is its text and is not a literal, such as the
    /// conditional in <c>"" + (c ? "a" : "b")</c>, is the value of an empty block that takes
    /// the syntax, which emits nothing of its own. Since an empty block part is replaced by
    /// its value, such a block from a nested concatenation never stays an operand and is
    /// never nested in another.
    /// </remarks>
    private BoundExpression Concatenate(SyntaxNode syntax, IReadOnlyList<BoundExpression> parts)
    {
        var operands = ImmutableArray.CreateBuilder<BoundExpression>(parts.Count);
        foreach (var part in parts)
        {
            // An empty block is only its value, which is then spliced or dropped like any part. One around a smart-cast value makes it a copy.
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

                var text = _text.ToText(operands[0], syntax);
                return text == operands[0] ? new BoundBlockExpression(syntax, [], text) : text;
            default:
                for (var i = 0; i < operands.Count; i++)
                    operands[i] = _text.ToText(operands[i], SyntaxOf(operands[i]));

                return new BoundConcatenationExpression(syntax, operands.DrainToImmutable());
        }
    }

    /// <summary>
    /// Lowers <c>Print(value)</c> to <c>Console.WriteLine(text(value))</c>, so printing agrees
    /// with every other conversion of a value to text. In a program with binding errors, an
    /// error is passed unconverted.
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
    /// Lowers a call of a member such as <c>ToInt()</c> to a conversion of the number it is called
    /// on. A conversion to the number's own type stays one, although it does nothing: unlike a
    /// variable that holds the number, its result is a value that nothing changes later.
    /// </summary>
    private BoundConversionExpression LowerNumericConversion(BoundCallExpression node)
    {
        if (node is not { Receiver: { } number, Arguments: [] })
            throw new UnreachableException("A numeric conversion member is called on a number, without arguments.");

        return new BoundConversionExpression(RewriteExpression(number), node.Type, node.Syntax);
    }

    /// <summary>
    /// Lowers a conversion to a nullable value type <c>U?</c> to ones that the emitter knows. That of a <c>T</c> becomes one to
    /// <c>U</c> and one to <c>U?</c>, and that of a <c>T?</c> becomes <c>{ let v = value; if v is T { v as T } else { null } }</c>,
    /// whose branches are converted to <c>U?</c>.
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
    /// Lowers <c>x is T?</c> to <c>{ let v = x; v !is Any || v is T }</c>, because null is a value of that type (rule 3.15.1).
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

    /// <summary>
    /// Lowers <c>a?.b</c> to <c>a</c> tested for null, with <c>b</c> or null as its value, if it has one (see <see cref="IfPresent"/>).
    /// </summary>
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

    /// <summary>
    /// Lowers <c>a ?? b</c> to <c>a</c> tested for null, with its value or <c>b</c> as the value (see <see cref="IfPresent"/>).
    /// </summary>
    protected internal override BoundNode VisitNullCoalescingExpression(BoundNullCoalescingExpression node)
    {
        var left = RewriteExpression(node.Left);
        var present = WithObject(node.Present, left);
        return IfPresent(node.Syntax, left, present, RewriteExpression(node.Value), RewriteExpression(node.Right));
    }

    /// <summary>
    /// Returns <paramref name="present"/>, the local for the value of <paramref name="receiver"/>, which is lowered, or if that is taken
    /// out of an object, a local with its <see cref="VariableSymbol.Object"/> that replaces it in the code lowered from here on.
    /// </summary>
    private VariableSymbol WithObject(VariableSymbol present, BoundExpression receiver)
    {
        if (!present.Type.IsValueType || ObjectOf(receiver) is not { } @object)
            return present;

        var replacement = new VariableSymbol(present.Name, present.Type, present.IsMutable) { IsCopyOfNullable = present.IsCopyOfNullable, Object = @object };
        _valuesOfObjects[present] = replacement;
        return replacement;
    }

    /// <summary>
    /// Reads the local that replaces the one of a safe call or <c>??</c>, if there is one (see <see cref="WithObject"/>).
    /// </summary>
    protected internal override BoundNode VisitVariableExpression(BoundVariableExpression node)
        => _valuesOfObjects.TryGetValue(node.Variable, out var replacement) ? new BoundVariableExpression(node.Syntax, replacement) : node;

    /// <summary>
    /// Stores the operand of <c>a!!</c> in a local if it is of a nullable value type, whose address is needed, and is not in a
    /// variable that only this code uses: <c>{ let value = a; value!! }</c>.
    /// </summary>
    protected internal override BoundNode VisitNotNullExpression(BoundNotNullExpression node)
    {
        var check = (BoundNotNullExpression)base.VisitNotNullExpression(node);
        return InVariable(check, check.Operand, static (syntax, value) => new BoundNotNullExpression(syntax, value));
    }

    /// <summary>
    /// Reads the value of a <c>Nullable&lt;T&gt;</c> that a smart cast has proved to be there from a local, as <c>!!</c> does.
    /// </summary>
    protected internal override BoundNode VisitCastExpression(BoundCastExpression node)
    {
        var cast = (BoundCastExpression)base.VisitCastExpression(node);
        return cast.Operand.Type is NullableTypeSymbol ? InVariable(cast, cast.Operand, (syntax, value) => new BoundCastExpression(syntax, value, node.Type, node.Kind)) : cast;
    }

    /// <summary>
    /// Returns <paramref name="node"/>, which takes the address of <paramref name="operand"/> if that is a value, or what
    /// <paramref name="create"/> makes with a local that holds the operand if that is in no variable.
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
    /// Creates the <see cref="VariableSymbol.Object"/> of a local that holds <paramref name="value"/>, or returns
    /// <see langword="null"/> if that is not a smart-cast value taken out of an object.
    /// </summary>
    private static VariableSymbol? ObjectOf(BoundExpression value)
        => SmartCastObjects.Find(value, TypeSymbol.Any) is null ? null : new VariableSymbol("<object>", TypeSymbol.Any);

    /// <summary>
    /// Makes a choice by whether <paramref name="receiver"/>, which is evaluated once, is null. Of a reference type, it is
    /// <c>{ let present = receiver; if present is Any { then } else { otherwise } }</c>, and of a value type
    /// <c>{ let value = receiver; if value is T { let present = value as T; then } else { otherwise } }</c>.
    /// </summary>
    /// <param name="syntax">The syntax that needs the choice.</param>
    /// <param name="receiver">The value, of a nullable type unless it is the receiver of a safe call that is not needed.</param>
    /// <param name="present">The local that <paramref name="then"/> uses for the value, of the type without the <c>?</c>.</param>
    /// <param name="then">What is evaluated if there is a value.</param>
    /// <param name="otherwise">What is evaluated for null, of the same type or a jump, or <see langword="null"/> if there is no value.</param>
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

    /// <summary>
    /// The syntax of <paramref name="value"/>, which every value converted to text has.
    /// </summary>
    private static SyntaxNode SyntaxOf(BoundExpression value)
        => value.Syntax ?? throw new UnreachableException("A value converted to text has syntax.");

    /// <summary>
    /// Lowers a call whose arguments are out of parameter order to one that passes them
    /// in parameter order while still evaluating them in source order; the parameters
    /// they skip still take their defaults. An argument can be evaluated where its
    /// parameter is passed only if every argument before it in source order has run by
    /// then; the others are stored in locals first:
    /// <c>F(c: x(), a: y(), b: z())</c> becomes <c>{ let c = x(); F(y(), z(), c) }</c>.
    /// A constant has no effect to order, so it always stays in place, and so does a local
    /// passed for a <c>ref</c> or <c>out</c> parameter, of which only the address is taken. The
    /// address of any other variable passed for one is stored in a local that refers to it.
    /// <para>
    /// A receiver whose address the method takes is stored in a local when it is not in a place
    /// that the method may run on (see <see cref="BoundCallExpression.NeedsReceiverCopy"/>).
    /// Any other receiver is evaluated in place, unless arguments are stored, which must run
    /// after it.
    /// </para>
    /// A call of an intrinsic is replaced instead.
    /// </summary>
    protected internal override BoundNode VisitCallExpression(BoundCallExpression node)
    {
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

        if (Places.ChangesCopyOfReceiver(node) || node.Arguments.Where((_, i) => Places.PassesFieldOfCopy(node, i)).Any())
            return Visit(CallOnCopies(node));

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
    /// Gets whether <paramref name="call"/> calls <c>ToString()</c>, which never gives null (section 3.1), on a value with an
    /// override that may return null. Those of the primitive types, of enums and of structs without one of their own do not.
    /// </summary>
    private static bool MayReturnNullText(BoundCallExpression call)
        => call is { Receiver.Type: var receiver, Function: { Name: "ToString", Parameters: [], ReturnType: var type } function }
            && type == TypeSymbol.String
            && function is not MethodSymbol { IsGenerated: true }
            && (receiver is not (PrimitiveTypeSymbol or MetadataTypeSymbol { Kind: MetadataTypeKind.Enum }) || receiver == TypeSymbol.Any);

    /// <summary>
    /// Returns a block that calls the function of <paramref name="node"/>, not lowered yet, with
    /// copies of the structs that it changes and that one property or more hold, and stores
    /// the copies back: <c>p.A.F(x())</c> becomes
    /// <c>{ let n = x(); var copy = p.A; let value = copy.F(n); p.A = copy; value }</c>, and
    /// <c>F(&amp;p.A.X)</c> becomes <c>{ var copy = p.A; let value = F(&amp;copy.X); p.A = copy; value }</c>.
    /// The arguments run before a copy is read (rule 4.4.2.1).
    /// </summary>
    private static BoundBlockExpression CallOnCopies(BoundCallExpression node)
    {
        var syntax = node.Syntax;
        List<BoundStatement> statements = [];
        var receiver = node.Receiver is not { } owner ? null
            : Places.ChangesCopyOfReceiver(node) ? Places.StoreOwner(syntax, owner, statements)
            : Places.StoreReceiver(syntax, owner, statements);

        var stored = CountToStore(node.Arguments);
        var arguments = new (int Parameter, BoundExpression Value)[node.Arguments.Count];
        List<int> changed = [];
        for (var i = 0; i < arguments.Length; i++)
        {
            var argument = node.Arguments[i];
            var parameter = node.ParameterOf(i);
            if (Places.PassesFieldOfCopy(node, i))
            {
                changed.Add(i);
                argument = Places.StoreOwner(syntax, argument, statements);
            }
            else if (parameter.TakesVariable || parameter.IsIn && Places.HasAddress(argument))
            {
                argument = Places.StoreReference(syntax, argument, statements);
            }
            else if (i < stored)
            {
                argument = Places.StoreArgument(syntax, argument, parameter.Type, statements);
            }

            arguments[i] = (node.ParameterForArgument?[i] ?? i, argument);
        }

        List<BoundExpression> paths = [.. changed.Select(i => arguments[i].Value)];
        if (Places.ChangesCopyOfReceiver(node) && receiver is not null)
            paths.Insert(0, receiver);
        var copies = new PropertyCopies(syntax, paths);
        statements.AddRange(copies.Reads);
        if (Places.ChangesCopyOfReceiver(node))
            receiver = copies.Targets[0];
        for (var i = 0; i < changed.Count; i++)
            arguments[changed[i]].Value = copies.Targets[^(changed.Count - i)];

        // The sort is stable, so the arguments of a vararg parameter keep their order.
        (int Parameter, BoundExpression Value)[] ordered = [.. arguments.OrderBy(static argument => argument.Parameter)];
        var call = node.With(
            [.. ordered.Select(static argument => argument.Value)],
            [.. ordered.Select(static argument => argument.Parameter)],
            receiver);
        if (call.Type == TypeSymbol.Unit)
            return new BoundBlockExpression(syntax, [.. statements, new BoundExpressionStatement(syntax, call), .. copies.Stores], value: null);

        // Nothing is stored back after a call that never returns.
        if (call.NeverReturns)
            return new BoundBlockExpression(syntax, statements, call);

        var value = new VariableSymbol("<value>", call.Type);
        return new BoundBlockExpression(
            syntax, [.. statements, new BoundVariableDeclaration(syntax, value, call), .. copies.Stores], new BoundVariableExpression(syntax, value));
    }

    /// <summary>
    /// Returns <paramref name="call"/> with its receiver read from a local, whose declaration is
    /// added to <paramref name="declarations"/>.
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
    /// Returns <paramref name="node"/>, whose arguments are out of parameter order, with its
    /// arguments in it, and adds the declarations of the locals that hold those that must run
    /// first to <paramref name="declarations"/>.
    /// </summary>
    private static BoundCallExpression PassInParameterOrder(
        BoundCallExpression node, IReadOnlyList<int> parameterForArgument, List<BoundStatement> declarations)
    {
        var arguments = node.Arguments;

        // The arguments that stay in place run after every stored one, so they are the
        // longest run at the end of the source, ignoring those without an effect to order,
        // whose parameters are in order.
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

        // A receiver passed by value is evaluated before the stored arguments, so it is stored
        // too. One passed by address already is a place, which is read when the call runs, but the
        // object whose field it may be, or the array and index of the element, are stored. The 'self'
        // of a class is always the same object, and that of a struct is a variable, also as 'super'.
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

            // The local has the parameter's type, which an argument of type Nothing lacks. A call
            // may assign the variable that a reference refers to.
            var variable = new VariableSymbol($"<{parameter.Name}>", parameter.Type, isMutable: parameter.TakesVariable, isReference: parameter.TakesVariable);
            declarations.Add(new BoundVariableDeclaration(syntax, variable, arguments[i]));
            passed.Add((index, new BoundVariableExpression(syntax, variable)));
        }

        // The sort is stable, so the arguments of a vararg parameter keep their order.
        (int Parameter, BoundExpression Argument)[] ordered = [.. passed.OrderBy(static argument => argument.Parameter)];
        return node.With(
            [.. ordered.Select(static argument => argument.Argument)],
            [.. ordered.Select(static argument => argument.Parameter)],
            node.Receiver);
    }

    /// <summary>
    /// Returns <paramref name="call"/>, one of a default interface member on a struct, with the arguments that could change
    /// the struct read from locals, whose declarations are added to <paramref name="declarations"/>. The member runs on a
    /// copy, which is made after the arguments run (rule 4.4.2.1). When they are evaluated in place, the JIT of .NET 10 makes
    /// the copy of a <c>constrained.</c> call before them, unless it optimizes.
    /// </summary>
    private static BoundCallExpression StoreArguments(BoundCallExpression call, List<BoundStatement> declarations)
    {
        var stored = CountToStore(call.Arguments);
        if (stored == 0)
            return call;

        var receiver = Places.StoreReceiver(call.Syntax, call.Receiver!, declarations);
        return call.With(
            [.. call.Arguments.Select((argument, i) => i < stored ? Places.StoreArgument(call.Syntax, argument, call.ParameterOf(i).Type, declarations) : argument)],
            call.ParameterForArgument,
            receiver);
    }

    /// <summary>
    /// Gets how many of <paramref name="arguments"/> are stored in locals when nothing that they change may be read before
    /// they have run: a variable stays in place if no argument that could change it runs after it.
    /// </summary>
    private static int CountToStore(IReadOnlyList<BoundExpression> arguments)
    {
        var stored = arguments.Count;
        while (stored > 0 && arguments[stored - 1] is BoundLiteralExpression or BoundTypedConstantExpression or BoundVariableExpression or BoundParameterExpression)
            stored--;
        return stored;
    }

    /// <summary>
    /// Returns <paramref name="call"/>, whose arguments are in parameter order, with each one of
    /// an <c>in</c> parameter that has no address to pass stored in a local when its turn comes
    /// (rule 10.4.2).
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

                // The local has the parameter's type, which an argument of type Nothing lacks.
                var variable = new VariableSymbol($"<{parameter.Name}>", parameter.Type);
                return new BoundBlockExpression(
                    syntax, [new BoundVariableDeclaration(syntax, variable, argument)], new BoundVariableExpression(syntax, variable));
            }),
        ];
        return call.With(arguments, call.ParameterForArgument, call.Receiver);
    }

    /// <summary>
    /// Compares two locals, each read by a node of its own, so the lowered tree shares no node.
    /// </summary>
    private static BoundExpression Compare(SyntaxNode syntax, BinaryOperatorKind kind, VariableSymbol left, VariableSymbol right)
        => Binary(syntax, kind, new BoundVariableExpression(syntax, left), new BoundVariableExpression(syntax, right));

    /// <summary>
    /// Builds <c>++variable</c>, or an error for a variable of type <c>Error</c>.
    /// </summary>
    private static BoundExpression Increment(SyntaxNode syntax, VariableSymbol variable)
    {
        if (variable.Type == TypeSymbol.Error)
            return new BoundErrorExpression(syntax: null);

        var increment = OperatorTable.LookupUnary(UnaryOperatorKind.PrefixIncrement, variable.Type)
            ?? throw new UnreachableException($"No increment for '{variable.Type.Name}'.");
        return new BoundIncrementExpression(syntax, variable, increment);
    }

    /// <summary>
    /// Builds a binary operator through the operator table, which converts the operands
    /// as the binder's operators do (narrow integers are compared as <c>Int</c>).
    /// <c>&amp;&amp;</c> and <c>||</c> join conditions, which may be of type <c>Nothing</c>
    /// (a condition that never completes) or <c>Error</c>, so they take their operands
    /// as <c>Bool</c>s, unconverted. Any other operator with an operand of type
    /// <c>Error</c> is an error.
    /// </summary>
    private static BoundExpression Binary(SyntaxNode syntax, BinaryOperatorKind kind, BoundExpression left, BoundExpression right)
    {
        if (kind is BinaryOperatorKind.And or BinaryOperatorKind.Or)
        {
            var logical = OperatorTable.LookupBinary(kind, TypeSymbol.Bool, TypeSymbol.Bool)
                ?? throw new UnreachableException($"No operator '{kind}' for 'Bool'.");
            return new BoundBinaryExpression(syntax, left, logical, right);
        }

        if (left.Type == TypeSymbol.Error || right.Type == TypeSymbol.Error)
            return new BoundErrorExpression(syntax: null);

        return OperatorTable.ApplyBinary(syntax, kind, left, right).Expression
            ?? throw new UnreachableException($"No operator '{kind}' for '{left.Type.Name}' and '{right.Type.Name}'.");
    }
}

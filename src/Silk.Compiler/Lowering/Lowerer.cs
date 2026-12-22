using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Binding;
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
/// unconverted.
/// </para>
/// </remarks>
internal sealed class Lowerer : BoundTreeRewriter
{
    private readonly CoreTypes _core;
    private readonly TextConversion _text;

    // Console.WriteLine(String), once a call of Print needs it
    private MetadataMethod? _writeLine;

    private Lowerer(CoreTypes core)
    {
        _core = core;
        _text = new TextConversion(core);
    }

    /// <summary>
    /// Returns the types, functions and Main of <paramref name="program"/>, with every body and
    /// parameter default lowered, and the <see cref="GeneratedMethods"/> of its structs. The
    /// diagnostics and global scope of the program, which flow analysis and emitting do not use, are
    /// not carried over.
    /// </summary>
    public static LoweredProgram Lower(BoundProgram program)
    {
        var lowerer = new Lowerer(program.Core);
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
        return new LoweredProgram(
            [.. program.Types.Select(type => type.Rewrite(lowerer.RewriteBlock, lowerer.LowerDefaults))],
            functions,
            main,
            program.Namespace);
    }

    private BoundFunction LowerFunction(BoundFunction function)
        => new(function.Symbol, function.Parameters, LowerBody(function), LowerDefaults(function), function.DefaultConstants);

    private IReadOnlyList<BoundExpression?> LowerDefaults(BoundCallable callable)
        => [.. callable.Defaults.Select(value => value is null ? null : RewriteExpression(value))];

    /// <summary>
    /// Lowers a function body and ends it explicitly unless it already ends in a
    /// <c>return</c>: a <c>Unit</c> function may fall off its end, so it returns there;
    /// no other function may, so its end is marked unreachable, which flow analysis checks.
    /// </summary>
    private BoundBlockStatement LowerBody(BoundFunction function)
    {
        var body = RewriteBlock(function.Body);
        if (body.Statements is [.., BoundExpressionStatement { Expression: BoundReturnExpression }])
            return body;

        var syntax = body.Syntax ?? function.Symbol.Declaration
            ?? throw new UnreachableException($"Function '{function.Symbol.Name}' has no syntax.");
        BoundStatement end = function.Symbol.ReturnType == TypeSymbol.Unit
            ? new BoundExpressionStatement(syntax, new BoundReturnExpression(syntax, value: null))
            : new BoundUnreachableStatement(syntax);
        return new BoundBlockStatement(body.Syntax, [.. body.Statements, end]);
    }

    /// <summary>
    /// Lowers <c>when</c> to <c>{ let subject = s; if c1 || c2 { a } else if c3 { b } else { e } }</c>.
    /// The last entry of an exhaustive <c>when</c> becomes the final <c>else</c>.
    /// </summary>
    protected internal override BoundNode VisitWhenExpression(BoundWhenExpression node)
    {
        var subject = RewriteOptional(node.Subject);
        var entries = RewriteList(node.Entries);
        var @else = RewriteOptional(node.Else);

        var tested = node.IsExhaustive ? entries.Count - 1 : entries.Count;
        var chain = node.IsExhaustive ? entries[^1].Body : @else;
        for (var i = tested - 1; i >= 0; i--)
        {
            var entry = entries[i];
            var condition = entry.Conditions.Aggregate((left, right) => Binary(entry.Syntax, BinaryOperatorKind.Or, left, right));
            chain = new BoundIfExpression(entry.Syntax, condition, entry.Body, chain, node.Type);
        }

        chain ??= new BoundBlockExpression(node.Syntax, [], value: null);
        if (subject is null)
            return chain;

        var variable = node.SubjectVariable
            ?? throw new UnreachableException("A 'when' with a subject has a subject variable.");
        var declaration = new BoundVariableDeclaration(subject.Syntax ?? node.Syntax, variable, subject);
        return new BoundBlockExpression(node.Syntax, [declaration], chain);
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
            // An empty block is only its value, which is then spliced or dropped like any part.
            var value = part;
            while (value is BoundBlockExpression { Statements: [], Value: { } inner })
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

        if (ChangesCopyOfReceiver(node) || node.Arguments.Where((_, i) => PassesFieldOfCopy(node, i)).Any())
            return Visit(CallOnCopies(node));

        var call = (BoundCallExpression)base.VisitCallExpression(node);
        var declarations = new List<BoundStatement>();
        if (call.NeedsReceiverCopy)
            call = StoreReceiver(call, declarations);
        if (!call.IsInParameterOrder && call.ParameterForArgument is { } parameterForArgument)
            call = PassInParameterOrder(call, parameterForArgument, declarations);
        if (call.Function.Parameters.Any(static parameter => parameter.IsIn))
            call = StoreReferencedValues(call);

        return declarations.Count == 0 ? call : new BoundBlockExpression(node.Syntax, declarations, call);
    }

    /// <summary>
    /// Gets whether <paramref name="call"/> is one of a <c>mutating</c> method on a struct read from a property.
    /// </summary>
    private static bool ChangesCopyOfReceiver(BoundCallExpression call)
        => call is { Function.IsMutating: true, Receiver: { } receiver } && Places.IsCopyOfProperty(receiver);

    /// <summary>
    /// Gets whether the argument at <paramref name="index"/> of <paramref name="call"/> passes a
    /// field of a struct read from a property by reference.
    /// </summary>
    private static bool PassesFieldOfCopy(BoundCallExpression call, int index)
        => call.ParameterOf(index).TakesVariable && Places.IsFieldOfCopy(call.Arguments[index]);

    /// <summary>
    /// Returns a block that calls the function of <paramref name="node"/>, not lowered yet, with
    /// copies of the structs that it changes and that one property or more hold, and stores
    /// the copies back: <c>p.A.F(x())</c> becomes
    /// <c>{ let n = x(); var copy = p.A; let value = copy.F(n); p.A = copy; value }</c>, and
    /// <c>F(&amp;p.A.X)</c> becomes <c>{ var copy = p.A; let value = F(&amp;copy.X); p.A = copy; value }</c>.
    /// The arguments run before a copy is read (rule 4.4.2.1).
    /// </summary>
    private BoundExpression CallOnCopies(BoundCallExpression node)
    {
        var syntax = node.Syntax;
        List<BoundStatement> statements = [];
        var receiver = node.Receiver is not { } owner ? null
            : ChangesCopyOfReceiver(node) ? Places.StoreOwner(syntax, owner, statements)
            : Places.StoreReceiver(syntax, owner, statements);

        // A variable stays in place if no argument that could change it runs after it.
        var stored = node.Arguments.Count;
        while (stored > 0 && node.Arguments[stored - 1] is BoundLiteralExpression or BoundTypedConstantExpression or BoundVariableExpression or BoundParameterExpression)
            stored--;
        var arguments = new (int Parameter, BoundExpression Value)[node.Arguments.Count];
        List<int> changed = [];
        for (var i = 0; i < arguments.Length; i++)
        {
            var argument = node.Arguments[i];
            var parameter = node.ParameterOf(i);
            if (PassesFieldOfCopy(node, i))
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

        var call = CallWhereOwnersAreKnown(node, receiver, arguments, [.. from second in changed from first in changed where first < second select (first, second)]);
        return new BoundBlockExpression(syntax, [.. statements, .. call.Statements], call.Value);
    }

    /// <summary>
    /// Returns the call of <see cref="CallOnCopies"/>, once what it uses is stored. Two arguments
    /// that pass fields of one struct must share a copy, or the one stored back last would overwrite
    /// the change of the other. Whether two objects are the same is known only when the program
    /// runs, so the call is written once for each case.
    /// </summary>
    /// <param name="node">The call.</param>
    /// <param name="receiver">What it is called on, stored.</param>
    /// <param name="arguments">The arguments, stored, and the indexes of their parameters.</param>
    /// <param name="pairs">The indexes of the arguments that may pass fields of one struct, as far as is not known yet.</param>
    private BoundBlockExpression CallWhereOwnersAreKnown(
        BoundCallExpression node, BoundExpression? receiver, (int Parameter, BoundExpression Value)[] arguments, ReadOnlySpan<(int First, int Second)> pairs)
    {
        var syntax = node.Syntax;
        for (var i = 0; i < pairs.Length; i++)
        {
            var (first, second) = pairs[i];
            if (Places.CompareOwners(syntax, arguments[first].Value, arguments[second].Value, _core) is not { } areSame)
                continue;

            (int Parameter, BoundExpression Value)[] same = [.. arguments];
            same[second].Value = Places.WithOwnerOf(arguments[second].Value, arguments[first].Value);
            var rest = pairs[(i + 1)..];
            var choice = new BoundIfExpression(
                syntax,
                areSame,
                CallWhereOwnersAreKnown(node, receiver, same, rest),
                CallWhereOwnersAreKnown(node, receiver, arguments, rest),
                node.Type);
            return node.Type == TypeSymbol.Unit
                ? new BoundBlockExpression(syntax, [new BoundExpressionStatement(syntax, choice)], value: null)
                : new BoundBlockExpression(syntax, [], choice);
        }

        List<BoundStatement> reads = [];
        List<BoundStatement> stores = [];
        List<(BoundExpression, VariableSymbol)> read = [];
        var target = receiver is null ? null : Places.ReadCopies(syntax, receiver, reads, stores, read);

        // The sort is stable, so the arguments of a vararg parameter keep their order.
        (int Parameter, BoundExpression Value)[] ordered =
        [
            .. arguments
                .Select(argument => argument with { Value = Places.ReadCopies(syntax, argument.Value, reads, stores, read) })
                .OrderBy(static argument => argument.Parameter),
        ];
        var call = new BoundCallExpression(
            syntax,
            node.Function,
            [.. ordered.Select(static argument => argument.Value)],
            [.. ordered.Select(static argument => argument.Parameter)],
            target);
        if (call.Type == TypeSymbol.Unit)
            return new BoundBlockExpression(syntax, [.. reads, new BoundExpressionStatement(syntax, call), .. stores], value: null);

        var value = new VariableSymbol("<value>", call.Type);
        return new BoundBlockExpression(
            syntax, [.. reads, new BoundVariableDeclaration(syntax, value, call), .. stores], new BoundVariableExpression(syntax, value));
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
        return new BoundCallExpression(
            call.Syntax, call.Function, call.Arguments, call.ParameterForArgument, new BoundVariableExpression(call.Syntax, variable))
        {
            Property = call.Property,
        };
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
        // of a class is always the same object.
        if (inPlace.Contains(false) && node.Receiver is { } receiver and not (BoundLiteralExpression or BoundSelfExpression { Type.IsValueType: false }))
        {
            node = node.ReceiverPassing is ReceiverPassing.Reference or ReceiverPassing.Boxed
                ? StoreReceiver(node, declarations)
                : new BoundCallExpression(
                    node.Syntax, node.Function, arguments, parameterForArgument, Places.StoreReceiver(node.Syntax, receiver, declarations));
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
        return new BoundCallExpression(
            syntax,
            node.Function,
            [.. ordered.Select(static argument => argument.Argument)],
            [.. ordered.Select(static argument => argument.Parameter)],
            node.Receiver);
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
        return new BoundCallExpression(syntax, call.Function, arguments, call.ParameterForArgument, call.Receiver) { Property = call.Property };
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

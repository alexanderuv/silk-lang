using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// Performs semantic analysis on the syntax tree to produce a bound tree.
/// </summary>
internal sealed partial class Binder
{
    private readonly DiagnosticBag _diagnostics = new();
    private readonly GlobalScope _globalScope;
    private readonly TopLevelScope _topLevelScope;
    // Declared functions in source order; this list, not the dictionary below, fixes
    // the order of BoundProgram.Functions and so the emitted method rows.
    private readonly List<FunctionSymbol> _declaredFunctions = [];
    private readonly Dictionary<FunctionSymbol, FunctionDeclaration> _functionDeclarations = new();
    private readonly Dictionary<FunctionSymbol, BoundFunction> _boundFunctions = new();
    private readonly HashSet<FunctionSymbol> _functionsBeingBound = [];
    // The functions among those whose parameter defaults are being bound, so a cycle
    // through one of them is blamed on its defaults rather than its body.
    private readonly HashSet<FunctionSymbol> _defaultsBeingBound = [];

    /// <summary>
    /// Creates a binder whose program's top-level declarations sit at a lookup level
    /// inside the built-ins.
    /// </summary>
    public Binder()
    {
        _globalScope = new GlobalScope();
        _topLevelScope = new TopLevelScope(_globalScope);
    }

    /// <summary>
    /// Binds a compilation unit to produce a bound program.
    /// </summary>
    public BoundProgram Bind(SyntaxNode compilationUnit)
    {
        if (compilationUnit is not CompilationUnit unit)
        {
            return new BoundProgram(
                functions: [],
                mainFunction: null,
                diagnostics: _diagnostics,
                globalScope: _globalScope);
        }

        // Pass 1: Collect function declarations
        foreach (var declaration in unit.Declarations)
        {
            if (declaration is FunctionDeclaration funcDecl)
            {
                BindFunctionDeclaration(funcDecl);
            }
            else
            {
                ReportUnsupported(declaration.Span, $"Top-level declaration of kind '{declaration.GetType().Name}'");
            }
        }

        // Pass 2: Bind function bodies, in declaration order. A body may already have
        // been bound on demand to infer its return type for an earlier caller.
        List<BoundFunction> boundFunctions = [];
        BoundFunction? mainFunction = null;

        foreach (var symbol in _declaredFunctions)
        {
            var boundFunction = GetOrBindFunction(symbol);
            boundFunctions.Add(boundFunction);

            // Among overloads of Main, the first without parameters is the entry point;
            // without one, the first Main is checked as the entry point and rejected.
            if (symbol.Name == "Main" && (mainFunction is null || (mainFunction.Symbol.Parameters.Count > 0 && symbol.Parameters.Count == 0)))
            {
                mainFunction = boundFunction;
            }
        }

        if (mainFunction is null)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.MissingMainFunction, new Text.TextSpan(0, 0));
        }
        else
        {
            CheckEntryPoint(mainFunction.Symbol, _functionDeclarations[mainFunction.Symbol]);
        }

        return new BoundProgram(
            functions: boundFunctions,
            mainFunction: mainFunction,
            diagnostics: _diagnostics,
            globalScope: _globalScope);
    }

    private void BindFunctionDeclaration(FunctionDeclaration declaration)
    {
        var name = declaration.Name.Value as string ?? "";
        var parameters = BindParameters(declaration.Parameters);

        // `func F() = expr` infers its return type from expr (spec 3.6); block bodies
        // without an annotation return Unit (rule 3.11).
        var functionSymbol = declaration is { ReturnType: null, Body: ExpressionFunctionBody }
            ? FunctionSymbol.WithInferredReturnType(name, parameters, declaration)
            : new FunctionSymbol(
                name: name,
                parameters: parameters,
                returnType: BindReturnType(declaration.ReturnType),
                isBuiltIn: false,
                declaration: declaration);

        if (!TryDeclareFunction(functionSymbol, declaration))
            return;

        _declaredFunctions.Add(functionSymbol);
        _functionDeclarations[functionSymbol] = declaration;
    }

    private IReadOnlyList<ParameterSymbol> BindParameters(SeparatedList<Parameter> parameters)
    {
        List<ParameterSymbol> result = [];
        HashSet<string> seen = [];
        var ordinal = 0;

        foreach (var param in parameters)
        {
            var name = param.Name.Value as string ?? "";
            if (!seen.Add(name))
            {
                _diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateSymbol, param.Name.Span, name);
            }

            var type = BindType(param.Type);
            result.Add(new ParameterSymbol(name, type, ordinal++, hasDefault: param.DefaultValue is not null));
        }

        return result;
    }

    private TypeSymbol BindReturnType(Syntax.Nodes.Types.TypeSyntax? typeSyntax)
        => typeSyntax is null ? TypeSymbol.Unit : BindType(typeSyntax);

    /// <summary>
    /// Binds a type annotation. Returns <see cref="TypeSymbol.Error"/> only after
    /// a diagnostic has been reported (here or, for missing/malformed syntax, by the parser),
    /// so later checks can silently skip error-typed operands without hiding problems.
    /// </summary>
    private TypeSymbol BindType(Syntax.Nodes.Types.TypeSyntax? typeSyntax)
    {
        switch (typeSyntax)
        {
            case null:
            case Syntax.Nodes.Types.ErrorTypeSyntax:
                // The parser has already reported the malformed/missing type.
                return TypeSymbol.Error;

            case Syntax.Nodes.Types.SimpleTypeSyntax { TypeArguments: null } simple:
                var name = simple.Name.Value as string ?? "";
                if (_globalScope.TryLookup(name, out var symbol) && symbol is TypeSymbol type)
                    return type;

                // A function returning Nothing needs IL that can never fall through a call.
                if (name == TypeSymbol.Nothing.Name)
                {
                    ReportUnsupported(simple.Span, "The 'Nothing' type in a type annotation");
                    return TypeSymbol.Error;
                }

                _diagnostics.Report(DiagnosticDescriptors.Binder.UndefinedType, simple.Span, name);
                return TypeSymbol.Error;

            default:
                ReportUnsupported(typeSyntax.Span, $"Type syntax of kind '{typeSyntax.GetType().Name}'");
                return TypeSymbol.Error;
        }
    }

    /// <summary>
    /// Validates the entry point: no parameters, and a <c>Unit</c> or <c>Int</c>
    /// return type (an <c>Int</c> becomes the process exit code).
    /// </summary>
    private void CheckEntryPoint(FunctionSymbol main, FunctionDeclaration declaration)
    {
        if (declaration.Parameters.Count > 0)
            _diagnostics.Report(DiagnosticDescriptors.Binder.MainHasParameters, declaration.Parameters[0].Span);

        var returnType = main.ReturnType;
        if (returnType != TypeSymbol.Unit && returnType != TypeSymbol.Int && returnType != TypeSymbol.Error)
        {
            var span = declaration.ReturnType?.Span ?? declaration.Name.Span;
            _diagnostics.Report(DiagnosticDescriptors.Binder.MainInvalidReturnType, span, returnType.Name);
        }
    }

    /// <summary>
    /// Returns the bound body of <paramref name="symbol"/>, binding it first if needed.
    /// </summary>
    private BoundFunction GetOrBindFunction(FunctionSymbol symbol)
    {
        if (!_boundFunctions.TryGetValue(symbol, out var boundFunction))
        {
            boundFunction = BindFunctionBody(symbol, _functionDeclarations[symbol]);
            _boundFunctions[symbol] = boundFunction;
        }

        return boundFunction;
    }

    private BoundFunction BindFunctionBody(FunctionSymbol symbol, FunctionDeclaration declaration)
    {
        // A body can be bound on demand from inside another body (to infer a return
        // type), so it starts from a context of its own, not the caller's.
        _functionsBeingBound.Add(symbol);
        var defaults = BindDefaultValues(symbol, declaration);
        var boundBody = BindFunctionBodyStatements(declaration, BindingContext.ForFunction(symbol, DeclareParameters(symbol)));
        _functionsBeingBound.Remove(symbol);

        return new BoundFunction(symbol, [.. symbol.Parameters], boundBody, defaults);
    }

    /// <summary>
    /// Returns a new function scope holding the parameters of <paramref name="symbol"/>
    /// (duplicates were reported in <see cref="BindParameters"/>).
    /// </summary>
    private FunctionScope DeclareParameters(FunctionSymbol symbol)
    {
        var scope = new FunctionScope(_topLevelScope);
        foreach (var parameter in symbol.Parameters)
            scope.TryDeclare(parameter);
        return scope;
    }

    /// <summary>
    /// Binds the default value of each parameter that has one, converted to the
    /// parameter type. A default is bound once, with its function, and evaluated on
    /// each call that omits its argument.
    /// </summary>
    private BoundExpression?[] BindDefaultValues(FunctionSymbol symbol, FunctionDeclaration declaration)
    {
        var defaults = new BoundExpression?[symbol.Parameters.Count];
        _defaultsBeingBound.Add(symbol);
        for (var i = 0; i < defaults.Length; i++)
        {
            if (declaration.Parameters[i].DefaultValue is not { } syntax)
                continue;

            // Each default gets a scope of its own, so nothing one declares reaches another.
            var parameter = symbol.Parameters[i];
            var bound = BindExpression(syntax, BindingContext.ForDefaultValue(symbol, parameter, DeclareParameters(symbol)));
            var value = BindConversion(bound, parameter.Type, () =>
                _diagnostics.Report(DiagnosticDescriptors.Binder.DefaultValueTypeMismatch, syntax.Span,
                    parameter.Name, symbol.Name, bound.Type.Name, parameter.Type.Name));

            FlowAnalysis.Analyze(new BoundBlockStatement(syntax, [new BoundExpressionStatement(syntax, value)]), _diagnostics);
            defaults[i] = value;
        }

        _defaultsBeingBound.Remove(symbol);
        return defaults;
    }

    private BoundBlockStatement BindFunctionBodyStatements(FunctionDeclaration declaration, BindingContext context)
    {
        var symbol = context.Function;
        BoundBlockStatement body;
        if (declaration.Body is ExpressionFunctionBody exprBody)
        {
            var expression = BindExpression(exprBody.Expression, context);

            if (symbol.IsReturnTypeInferred)
                symbol.SetInferredReturnType(expression.Type);
            else
                expression = BindConversion(expression, symbol.ReturnType);

            // `func F() = expr` is `func F() { return expr }`, or `{ expr }` when the
            // body has no value to return.
            BoundStatement statement = expression.Type == TypeSymbol.Unit || expression.Type == TypeSymbol.Nothing
                ? new BoundExpressionStatement(exprBody, expression)
                : new BoundExpressionStatement(exprBody, new BoundReturnExpression(exprBody, expression));
            body = new BoundBlockStatement(exprBody, [statement]);
        }
        else
        {
            // The body's top-level block shares the function scope with the parameters,
            // so a local cannot shadow a parameter.
            body = declaration.Body is BlockFunctionBody blockBody
                ? new BoundBlockStatement(blockBody.Block, BindStatements(blockBody.Block, context))
                : new BoundBlockStatement(null, []);
        }

        // A non-Unit function must not be able to fall off its end.
        var endIsReachable = FlowAnalysis.Analyze(body, _diagnostics);
        var returnType = symbol.ReturnType;
        if (endIsReachable && returnType != TypeSymbol.Unit && returnType != TypeSymbol.Error)
            _diagnostics.Report(DiagnosticDescriptors.Binder.MissingReturnValue, declaration.Name.Span, symbol.Name, returnType.Name);

        return body;
    }

    /// <summary>
    /// Binds a nested block (a branch or loop body) in a new scope, so its locals
    /// are not visible after it and may shadow outer ones (rules 6.24–6.26).
    /// </summary>
    private BoundBlockStatement BindBlock(Block block, BindingContext context)
        => new(block, BindStatements(block, context.WithBlockScope()));

    /// <summary>
    /// Binds the statements of <paramref name="block"/> in the scope of <paramref name="context"/>.
    /// </summary>
    private List<BoundStatement> BindStatements(Block block, BindingContext context)
        => block.Statements.Select(statement => BindStatement(statement, context)).ToList();

    private BoundStatement BindStatement(SyntaxNode syntax, BindingContext context)
    {
        // A labeled loop is parsed as an expression statement.
        if (syntax is ExpressionStatement { Expression: WhileStatement or DoWhileStatement or ForStatement } wrapper)
            syntax = wrapper.Expression;

        return syntax switch
        {
            ExpressionStatement { Expression: AssignmentExpression assignment } => BindAssignmentStatement(assignment, context),
            ExpressionStatement exprStmt => BindExpressionStatement(exprStmt, context),
            PropertyDeclaration propDecl => BindVariableDeclaration(propDecl, context),
            WhileStatement whileStatement => BindWhileStatement(whileStatement, context),
            DoWhileStatement doWhileStatement => BindDoWhileStatement(doWhileStatement, context),
            ForStatement forStatement => BindForStatement(forStatement, context),
            _ => BindUnsupportedStatement(syntax),
        };
    }

    private BoundExpressionStatement BindUnsupportedStatement(SyntaxNode syntax)
    {
        ReportUnsupported(syntax.Span, $"Statement of kind '{syntax.GetType().Name}'");
        return new BoundExpressionStatement(syntax, new BoundErrorExpression(syntax));
    }

    private BoundExpression BindReturnExpression(ReturnExpression syntax, BindingContext context)
    {
        var function = context.Function;

        // A default value is evaluated for the caller, outside the function body.
        if (context.DefaultOf is not null)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.ReturnInDefaultValue, syntax.Span);
            return new BoundErrorExpression(syntax);
        }

        // Returning to a label only means something once there are lambdas.
        if (syntax.Label is not null)
        {
            ReportUnsupported(syntax.Span, "A labeled return ('return@label')");
            return new BoundErrorExpression(syntax);
        }

        // The return type of `func F() = ...` comes from its body, so a return in
        // that body has no type to convert its value to.
        if (function.IsReturnTypeInferred)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.ReturnTypeCannotBeInferred, syntax.Span, function.Name);
            return new BoundErrorExpression(syntax);
        }

        if (syntax.Value is null)
        {
            if (function.ReturnType != TypeSymbol.Unit && function.ReturnType != TypeSymbol.Error)
            {
                _diagnostics.Report(DiagnosticDescriptors.Binder.MissingReturnValue, syntax.Span, function.Name, function.ReturnType.Name);
            }

            return new BoundReturnExpression(syntax, null);
        }

        var value = BindConversion(BindExpression(syntax.Value, context), function.ReturnType);
        return new BoundReturnExpression(syntax, value);
    }

    private BoundVariableDeclaration BindVariableDeclaration(PropertyDeclaration syntax, BindingContext context)
    {
        var name = syntax.Name.Value as string ?? "";
        var isMutable = syntax.IsVar;

        var declaredType = syntax.Type is not null ? BindType(syntax.Type) : null;

        BoundExpression? boundInitializer = null;
        TypeSymbol type;

        if (syntax.Initializer is not null)
        {
            boundInitializer = BindExpression(syntax.Initializer, context);

            if (declaredType is not null)
            {
                boundInitializer = BindConversion(boundInitializer, declaredType);
                type = declaredType;
            }
            else
            {
                type = CheckHasValue(boundInitializer) ? boundInitializer.Type : TypeSymbol.Error;
            }
        }
        else if (declaredType is not null)
        {
            type = declaredType;
        }
        else
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.MissingVariableType, syntax.Name.Span, name);
            type = TypeSymbol.Error;
        }

        var variable = new VariableSymbol(name, type, isMutable, hasInitializer: syntax.Initializer is not null);

        if (!context.Scope.TryDeclare(variable))
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateSymbol, syntax.Name.Span, name);
        }

        return new BoundVariableDeclaration(syntax, variable, boundInitializer);
    }

    private BoundExpressionStatement BindExpressionStatement(ExpressionStatement syntax, BindingContext context)
        => new(syntax, BindStatementExpression(syntax.Expression, context));

    /// <summary>
    /// Binds an expression whose value is discarded. <c>if</c> and <c>when</c> are then
    /// statements: their branches need no value and need not unify.
    /// </summary>
    private BoundExpression BindStatementExpression(Expression syntax, BindingContext context) => syntax switch
    {
        IfExpression ifExpression => BindIfStatement(ifExpression, context),
        WhenExpression whenExpression => BindWhen(whenExpression, isUsedAsValue: false, context),
        _ => BindExpression(syntax, context),
    };

    private BoundExpression BindExpression(Expression syntax, BindingContext context)
    {
        return syntax switch
        {
            LiteralExpression literal => BindLiteralExpression(literal),
            InterpolatedStringExpression template => BindStringTemplate(template, context),
            IdentifierExpression identifier => BindIdentifierExpression(identifier, context),
            CallExpression call => BindCallExpression(call, context),
            ParenthesizedExpression parenthesized => BindExpression(parenthesized.Expression, context),
            UnaryExpression unary => BindUnaryExpression(unary, context),
            BinaryExpression binary => BindBinaryExpression(binary, context),
            ReturnExpression returnExpression => BindReturnExpression(returnExpression, context),
            IfExpression ifExpression => BindIfExpression(ifExpression, context),
            TernaryExpression ternary => BindTernary(ternary, context),
            WhenExpression whenExpression => BindWhen(whenExpression, isUsedAsValue: true, context),
            BreakExpression breakExpression => BindBreakExpression(breakExpression, context),
            ContinueExpression continueExpression => BindContinueExpression(continueExpression, context),
            RangeExpression range => BindRangeValue(range),
            _ => BindUnsupportedExpression(syntax)
        };
    }

    private BoundExpression BindUnsupportedExpression(Expression syntax)
    {
        // Without this diagnostic, the emitter would happily produce IL for the
        // BoundErrorExpression and the resulting assembly would fail CLR
        // verification at runtime. Reporting here turns it into a clean compile
        // error until the binder grows real support for the expression kind.
        _diagnostics.Report(DiagnosticDescriptors.Binder.UnsupportedExpression, syntax.Span, syntax.GetType().Name);
        return new BoundErrorExpression(syntax);
    }

    private BoundExpression BindLiteralExpression(LiteralExpression syntax)
    {
        switch (syntax.Kind)
        {
            case LiteralKind.Integer when syntax.Value is int or long:
                return UnsuffixedIntegerLiteral(syntax, Convert.ToInt64(syntax.Value));

            case LiteralKind.Long when syntax.Value is long longValue:
                return new BoundLiteralExpression(syntax, longValue, TypeSymbol.Long);

            case LiteralKind.Integer or LiteralKind.Long when syntax.Value is ulong tooLarge:
                // Integer literals are signed; only `-9223372036854775808` (folded in
                // BindUnaryExpression) may have a magnitude above Long.MaxValue.
                _diagnostics.Report(DiagnosticDescriptors.Binder.IntegerLiteralOutOfRange, syntax.Span, tooLarge, TypeSymbol.Long.Name);
                return new BoundErrorExpression(syntax);

            case LiteralKind.Float when syntax.Value is float floatValue:
                return new BoundLiteralExpression(syntax, floatValue, TypeSymbol.Float);

            case LiteralKind.Double when syntax.Value is double doubleValue:
                return new BoundLiteralExpression(syntax, doubleValue, TypeSymbol.Double);

            case LiteralKind.Character when syntax.Value is char charValue:
                return new BoundLiteralExpression(syntax, charValue, TypeSymbol.Char);

            case LiteralKind.String or LiteralKind.RawString when syntax.Value is string stringValue:
                return new BoundLiteralExpression(syntax, stringValue, TypeSymbol.String);

            case LiteralKind.True:
                return new BoundLiteralExpression(syntax, true, TypeSymbol.Bool);

            case LiteralKind.False:
                return new BoundLiteralExpression(syntax, false, TypeSymbol.Bool);

            default:
                ReportUnsupported(syntax.Span, $"Literal of kind '{syntax.Kind}'");
                return new BoundErrorExpression(syntax);
        }
    }

    private BoundExpression BindUnaryExpression(UnaryExpression syntax, BindingContext context)
    {
        if (syntax.Kind is UnaryOperatorKind.PrefixIncrement or UnaryOperatorKind.PostfixIncrement
            or UnaryOperatorKind.PrefixDecrement or UnaryOperatorKind.PostfixDecrement)
        {
            return BindIncrementExpression(syntax, context);
        }

        if (syntax.Kind is not (UnaryOperatorKind.Plus or UnaryOperatorKind.Minus or UnaryOperatorKind.Not))
        {
            ReportUnsupported(syntax.Span, $"The '{OperatorTable.Spelling(syntax.Kind)}' operator");
            return new BoundErrorExpression(syntax);
        }

        // Long.MinValue's magnitude does not fit in a Long, so it can only be written negated.
        if (syntax.Kind == UnaryOperatorKind.Minus &&
            syntax.Operand is LiteralExpression { Value: ulong magnitude } minLiteral &&
            magnitude == 1UL << 63)
        {
            return minLiteral.Kind == LiteralKind.Integer
                ? UnsuffixedIntegerLiteral(syntax, long.MinValue)
                : new BoundLiteralExpression(syntax, long.MinValue, TypeSymbol.Long);
        }

        var operand = BindExpression(syntax.Operand, context);
        if (operand.Type == TypeSymbol.Error || !CheckHasValue(operand))
            return new BoundErrorExpression(syntax);

        // A negated numeric literal is itself a literal, so `-2147483648` is an Int
        // and `let b: Int8 = -128` fits.
        if (syntax.Kind == UnaryOperatorKind.Minus && operand is BoundLiteralExpression literal)
        {
            switch (literal.Value)
            {
                case int or long when Convert.ToInt64(literal.Value) != long.MinValue:
                    var negated = -Convert.ToInt64(literal.Value);
                    return literal.AdaptsToTargetType
                        ? UnsuffixedIntegerLiteral(syntax, negated)
                        : new BoundLiteralExpression(syntax, negated, TypeSymbol.Long);
                case float value:
                    return new BoundLiteralExpression(syntax, -value, TypeSymbol.Float);
                case double value:
                    return new BoundLiteralExpression(syntax, -value, TypeSymbol.Double);
            }
        }

        var promoted = syntax.Kind == UnaryOperatorKind.Not ? operand : PromoteUnaryOperand(operand);
        var op = OperatorTable.LookupUnary(syntax.Kind, promoted.Type);
        if (op is null)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.UndefinedUnaryOperator, syntax.OperatorTokens[0].Span,
                OperatorTable.Spelling(syntax.Kind), operand.Type.Name);
            return new BoundErrorExpression(syntax);
        }

        return new BoundUnaryExpression(syntax, op, promoted);
    }

    private BoundExpression BindBinaryExpression(BinaryExpression syntax, BindingContext context)
    {
        var left = BindExpression(syntax.Left, context);
        var right = BindExpression(syntax.Right, context);
        var kind = syntax.Operator.Kind;
        return BindBinaryOperator(syntax, kind, syntax.Operator.Span, BinaryOperatorTable.ByKind[kind].Spelling, left, right);
    }

    /// <summary>
    /// Resolves <paramref name="kind"/> for bound operands through the operator table.
    /// Undefined combinations are reported at <paramref name="operatorSpan"/> using
    /// <paramref name="spelling"/> (which differs for compound assignments, e.g. <c>+=</c>).
    /// </summary>
    private BoundExpression BindBinaryOperator(
        SyntaxNode syntax,
        BinaryOperatorKind kind,
        Text.TextSpan operatorSpan,
        string spelling,
        BoundExpression left,
        BoundExpression right)
    {
        // Error operands were already reported; Unit operands are reported here.
        if (left.Type == TypeSymbol.Error || right.Type == TypeSymbol.Error)
            return new BoundErrorExpression(syntax);
        if (!CheckHasValue(left) | !CheckHasValue(right))
            return new BoundErrorExpression(syntax);

        var (convertedLeft, convertedRight) = ConvertOperands(left, right);
        var op = OperatorTable.LookupBinary(kind, convertedLeft.Type, convertedRight.Type);
        if (op is null)
        {
            // When the operator exists for each operand's own (promoted) type, the
            // problem is the mix of types rather than the operator.
            var leftType = convertedLeft.Type;
            var rightType = convertedRight.Type;
            if (leftType != rightType && leftType.IsNumeric && rightType.IsNumeric &&
                IsDefinedFor(kind, leftType) && IsDefinedFor(kind, rightType))
            {
                _diagnostics.Report(DiagnosticDescriptors.Binder.OperandsRequireExplicitConversion, operatorSpan,
                    spelling, left.Type.Name, right.Type.Name, Conversions.WhyNoCommonType(leftType, rightType));
            }
            else
            {
                _diagnostics.Report(DiagnosticDescriptors.Binder.UndefinedBinaryOperator, operatorSpan,
                    spelling, left.Type.Name, right.Type.Name);
            }

            return new BoundErrorExpression(syntax);
        }

        return new BoundBinaryExpression(syntax, convertedLeft, op, convertedRight);
    }

    /// <summary>
    /// Gets whether binary operator <paramref name="kind"/> is defined for two operands
    /// of <paramref name="type"/>, after narrow integers are promoted to <c>Int</c>.
    /// </summary>
    private static bool IsDefinedFor(BinaryOperatorKind kind, TypeSymbol type)
    {
        var operandType = type.IsNarrowInteger ? TypeSymbol.Int : type;
        return OperatorTable.LookupBinary(kind, operandType, operandType) is not null;
    }

    private BoundStatement BindAssignmentStatement(AssignmentExpression syntax, BindingContext context)
    {
        var variable = BindAssignmentTarget(syntax.Target, context, allowDeferredLet: syntax.Kind == AssignmentOperatorKind.Assign);
        var value = BindExpression(syntax.Value, context);

        if (syntax.Kind != AssignmentOperatorKind.Assign && variable is not null)
        {
            // `x op= e` means `x = x op e`.
            var operatorSpan = SpanOf(syntax.OperatorTokens);
            var spelling = BinaryOperatorTable.ByKind[CompoundOperator(syntax.Kind)].Spelling + "=";
            value = BindBinaryOperator(syntax, CompoundOperator(syntax.Kind), operatorSpan, spelling,
                new BoundVariableExpression(syntax.Target, variable), value);
        }

        if (variable is null)
            return new BoundExpressionStatement(syntax, new BoundErrorExpression(syntax));

        value = BindConversion(value, variable.Type);
        return new BoundAssignmentStatement(syntax, variable, value);
    }

    /// <summary>
    /// The span covering a multi-token operator such as <c>+=</c> or <c>++</c>.
    /// </summary>
    private static Text.TextSpan SpanOf(System.Collections.Immutable.ImmutableArray<Lexer.Token> tokens)
        => Text.TextSpan.FromBounds(tokens[0].Span.Start, tokens[^1].Span.End);

    private static BinaryOperatorKind CompoundOperator(AssignmentOperatorKind kind) => kind switch
    {
        AssignmentOperatorKind.AddAssign => BinaryOperatorKind.Add,
        AssignmentOperatorKind.SubtractAssign => BinaryOperatorKind.Subtract,
        AssignmentOperatorKind.MultiplyAssign => BinaryOperatorKind.Multiply,
        AssignmentOperatorKind.DivideAssign => BinaryOperatorKind.Divide,
        AssignmentOperatorKind.ModuloAssign => BinaryOperatorKind.Modulo,
        _ => throw new UnreachableException($"'{kind}' is not a compound assignment."),
    };

    /// <summary>
    /// Resolves the target of an assignment or increment, which must be a
    /// <c>var</c> local, or, for a plain assignment (<paramref name="allowDeferredLet"/>),
    /// a <c>let</c> declared without an initializer; flow analysis checks that such a
    /// <c>let</c> is assigned only once. Returns <see langword="null"/> after reporting otherwise.
    /// </summary>
    private VariableSymbol? BindAssignmentTarget(Expression target, BindingContext context, bool allowDeferredLet = false)
    {
        if (target is not IdentifierExpression identifier)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.InvalidAssignmentTarget, target.Span);
            return null;
        }

        switch (context.Scope.TryLookup(identifier.Name, out var symbol) ? symbol : null)
        {
            case VariableSymbol { IsMutable: true } variable:
                return variable;
            case VariableSymbol { IsLoopVariable: true } variable:
                _diagnostics.Report(DiagnosticDescriptors.Binder.CannotAssignToLoopVariable, target.Span, variable.Name);
                return null;
            case VariableSymbol { HasInitializer: false } variable when allowDeferredLet:
                return variable;
            case VariableSymbol variable:
                _diagnostics.Report(DiagnosticDescriptors.Binder.CannotAssignToLet, target.Span, variable.Name);
                return null;
            case ParameterSymbol parameter:
                _diagnostics.Report(DiagnosticDescriptors.Binder.CannotAssignToParameter, target.Span, parameter.Name);
                return null;
            case null:
                _diagnostics.Report(DiagnosticDescriptors.Binder.UndefinedIdentifier, target.Span, identifier.Name);
                return null;
            default:
                _diagnostics.Report(DiagnosticDescriptors.Binder.InvalidAssignmentTarget, target.Span);
                return null;
        }
    }

    private BoundExpression BindIncrementExpression(UnaryExpression syntax, BindingContext context)
    {
        var variable = BindAssignmentTarget(syntax.Operand, context);
        if (variable is null || variable.Type == TypeSymbol.Error)
            return new BoundErrorExpression(syntax);

        var op = OperatorTable.LookupUnary(syntax.Kind, variable.Type);
        if (op is null)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.UndefinedUnaryOperator, SpanOf(syntax.OperatorTokens),
                OperatorTable.Spelling(syntax.Kind), variable.Type.Name);
            return new BoundErrorExpression(syntax);
        }

        return new BoundIncrementExpression(syntax, variable, op);
    }

    private BoundExpression BindStringTemplate(InterpolatedStringExpression syntax, BindingContext context)
    {
        List<BoundExpression> parts = [];
        var hasErrors = false;

        foreach (var part in syntax.Parts)
        {
            switch (part)
            {
                case InterpolatedStringText text:
                    parts.Add(new BoundLiteralExpression(text, text.Text, TypeSymbol.String));
                    break;

                case InterpolatedStringInterpolation interpolation:
                    var value = BindExpression(interpolation.Expression, context);
                    hasErrors |= value.Type == TypeSymbol.Error || !CheckHasValue(value);
                    parts.Add(value);
                    break;
            }
        }

        return hasErrors
            ? new BoundErrorExpression(syntax)
            : new BoundStringTemplateExpression(syntax, parts);
    }

    private BoundExpression BindIdentifierExpression(IdentifierExpression syntax, BindingContext context)
    {
        var name = syntax.Name;

        switch (context.Scope.TryLookup(name, out var symbol) ? symbol : null)
        {
            case VariableSymbol variable:
                return new BoundVariableExpression(syntax, variable);
            // A default is computed in parameter order, so only earlier parameters hold their values.
            case ParameterSymbol parameter when context.DefaultOf is { } owner && parameter.Ordinal >= owner.Ordinal:
                _diagnostics.Report(DiagnosticDescriptors.Binder.DefaultRefersToLaterParameter, syntax.Span, owner.Name, parameter.Name);
                return new BoundErrorExpression(syntax);
            case ParameterSymbol parameter:
                return new BoundParameterExpression(syntax, parameter);
            default:
                _diagnostics.Report(DiagnosticDescriptors.Binder.UndefinedIdentifier, syntax.Span, name);
                return new BoundErrorExpression(syntax);
        }
    }

    private BoundExpression BindCallExpression(CallExpression syntax, BindingContext context)
    {
        // Only calls to top-level functions by name are supported so far.
        if (syntax.Callee is not IdentifierExpression identifier)
        {
            ReportUnsupported(syntax.Callee.Span, $"Calling an expression of kind '{syntax.Callee.GetType().Name}'");
            return new BoundErrorExpression(syntax);
        }

        if (syntax.TrailingLambda is not null)
        {
            ReportUnsupported(syntax.TrailingLambda.Span, "A trailing lambda");
            return new BoundErrorExpression(syntax);
        }

        var functionName = identifier.Name;
        var levels = LookupFunctionLevels(context.Scope, functionName);
        if (levels.IsEmpty)
        {
            // No function has the name. A variable or parameter of it cannot be called;
            // one whose type failed to bind has already been reported.
            switch (context.Scope.TryLookup(functionName, out var symbol) ? symbol : null)
            {
                case VariableSymbol variable when variable.Type != TypeSymbol.Error:
                    _diagnostics.Report(DiagnosticDescriptors.Binder.NotCallable, identifier.Span, functionName, "variable", variable.Type.Name);
                    break;
                case ParameterSymbol parameter when parameter.Type != TypeSymbol.Error:
                    _diagnostics.Report(DiagnosticDescriptors.Binder.NotCallable, identifier.Span, functionName, "parameter", parameter.Type.Name);
                    break;
                case VariableSymbol or ParameterSymbol:
                    break;
                default:
                    _diagnostics.Report(DiagnosticDescriptors.Binder.UndefinedFunction, identifier.Span, functionName);
                    break;
            }

            return new BoundErrorExpression(syntax);
        }

        // Arguments are bound in source order, even when they cannot be matched to
        // parameters, and before the overload is chosen, which depends on their types.
        List<BoundExpression> boundArguments = [.. syntax.Arguments.Select(arg => BindExpression(arg.Expression, context))];

        var resolution = ResolveOverload(levels, syntax.Arguments, boundArguments);
        if (resolution.Function is not { } function)
        {
            // An argument without a value fits no overload, and says why better than the
            // call's own error, which is reported only when something else fails too.
            if (resolution.Best.IsEmpty)
            {
                foreach (var argument in boundArguments)
                {
                    if (argument.Type == TypeSymbol.Unit)
                        CheckHasValue(argument);
                }
            }

            if (!resolution.FollowsFromErrors)
                ReportOverloadResolutionFailure(identifier, [.. levels.SelectMany(static level => level)], resolution.Best);

            return new BoundErrorExpression(syntax);
        }

        if (function.IsReturnTypeInferred && !_boundFunctions.ContainsKey(function))
        {
            // The caller needs the callee's inferred return type now. A function whose
            // body is still being bound depends on itself and cannot be inferred.
            if (_functionsBeingBound.Contains(function))
            {
                // What depends on the return type is the part of the callee being bound.
                var descriptor = _defaultsBeingBound.Contains(function)
                    ? DiagnosticDescriptors.Binder.ReturnTypeCannotBeInferredFromDefault
                    : DiagnosticDescriptors.Binder.ReturnTypeCannotBeInferred;
                _diagnostics.Report(descriptor, syntax.Span, function.Name);
                return new BoundErrorExpression(syntax);
            }

            GetOrBindFunction(function);
        }

        if (MapArguments(syntax, function) is not { } mapping)
            return new BoundErrorExpression(syntax);

        var argumentsOk = true;
        for (var i = 0; i < boundArguments.Count; i++)
        {
            if (function == BuiltInFunctions.Print)
            {
                // Print takes a value of any type and prints its text form.
                argumentsOk &= CheckHasValue(boundArguments[i]);
            }
            else
            {
                var parameter = function.Parameters[mapping.ParameterForArgument[i]];
                boundArguments[i] = BindArgumentConversion(parameter, function, boundArguments[i]);
                argumentsOk &= boundArguments[i] is not BoundErrorExpression;
            }
        }

        if (!argumentsOk)
            return new BoundErrorExpression(syntax);

        return new BoundCallExpression(syntax, function, boundArguments, mapping.ParameterForArgument);
    }

    /// <summary>
    /// Matches the arguments of <paramref name="syntax"/> to the parameters of
    /// <paramref name="function"/>, reporting each argument that does not fit. Returns
    /// the mapping when every argument fits and every parameter left without one has a
    /// default; otherwise <see langword="null"/>.
    /// </summary>
    private ArgumentMapping? MapArguments(CallExpression syntax, FunctionSymbol function)
    {
        var arguments = syntax.Arguments;
        var names = ArgumentNames(arguments);
        var mapping = ArgumentMapping.Map(function.Parameters, names);

        // An argument that fits no parameter was usually meant for one reported missing,
        // so missing arguments are reported only when every argument fits.
        var argumentsFit = mapping.Errors.All(error => error.Kind == ArgumentMappingErrorKind.MissingArgument);

        foreach (var error in mapping.Errors)
        {
            switch (error.Kind)
            {
                case ArgumentMappingErrorKind.UnknownName:
                    var named = arguments[error.ArgumentIndex];
                    _diagnostics.Report(DiagnosticDescriptors.Binder.UnknownArgumentName, named.Name?.Span ?? named.Span,
                        function.Name, names[error.ArgumentIndex] ?? "");
                    break;
                case ArgumentMappingErrorKind.ParameterAlreadyGiven:
                    _diagnostics.Report(DiagnosticDescriptors.Binder.ParameterAlreadyGiven, arguments[error.ArgumentIndex].Span,
                        function.Parameters[error.ParameterIndex].Name, function.Name);
                    break;
                case ArgumentMappingErrorKind.PositionalAfterMisplacedNamed:
                    _diagnostics.Report(DiagnosticDescriptors.Binder.PositionalArgumentAfterMisplacedNamed,
                        arguments[error.ArgumentIndex].Span);
                    break;
                case ArgumentMappingErrorKind.TooMany:
                    // The report covers every extra positional argument.
                    var lastExtra = Array.FindLastIndex(names, name => name is null);
                    var extras = TextSpan.FromBounds(arguments[error.ArgumentIndex].Span.Start, arguments[lastExtra].Span.End);
                    _diagnostics.Report(DiagnosticDescriptors.Binder.TooManyArguments, extras,
                        function.Name, function.Parameters.Count);
                    break;
                case ArgumentMappingErrorKind.MissingArgument when !argumentsFit:
                    break;
                case ArgumentMappingErrorKind.MissingArgument:
                    _diagnostics.Report(DiagnosticDescriptors.Binder.MissingArgument, syntax.CloseParen.Span,
                        function.Parameters[error.ParameterIndex].Name, function.Name);
                    break;
                default:
                    throw new UnreachableException();
            }
        }

        return mapping.Succeeded ? mapping : null;
    }

    private BoundExpression BindArgumentConversion(ParameterSymbol parameter, FunctionSymbol function, BoundExpression argument)
    {
        var parameterType = parameter.Type;
        return BindConversion(argument, parameterType, () =>
            _diagnostics.Report(DiagnosticDescriptors.Binder.ArgumentTypeMismatch, argument.Syntax!.Span,
                parameter.Name, function.Name, argument.Type.Name, parameterType.Name));
    }

    /// <summary>
    /// Reports when an expression of type <c>Unit</c> or <c>Nothing</c> is used where a
    /// value is required. (A <c>Nothing</c> expression can still stand in for a value of
    /// a known type; see <see cref="BindConversion"/>.)
    /// </summary>
    private bool CheckHasValue(BoundExpression expression)
    {
        if (expression.Type != TypeSymbol.Unit && expression.Type != TypeSymbol.Nothing)
            return true;

        _diagnostics.Report(DiagnosticDescriptors.Binder.ExpressionHasNoValue, expression.Syntax!.Span, expression.Type.Name);
        return false;
    }

    private void ReportUnsupported(Text.TextSpan span, string what)
    {
        _diagnostics.Report(DiagnosticDescriptors.Binder.UnsupportedConstruct, span, what);
    }
}

/// <summary>
/// Scope for a function containing parameters and local variables.
/// </summary>
internal sealed class FunctionScope(Scope parent) : Scope(parent);

/// <summary>
/// Scope for the locals of a nested block: a branch or a loop body.
/// </summary>
internal sealed class BlockScope(Scope parent) : Scope(parent);

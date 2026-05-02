using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;

namespace Silk.Compiler.Binding;

/// <summary>
/// Performs semantic analysis on the syntax tree to produce a bound tree.
/// </summary>
public sealed class Binder
{
    private readonly DiagnosticBag _diagnostics = new();
    private readonly GlobalScope _globalScope;
    private Scope _scope;
    private readonly Dictionary<FunctionSymbol, FunctionDeclaration> _functionDeclarations = new();

    public Binder()
    {
        _globalScope = new GlobalScope();
        _scope = _globalScope;
    }

    /// <summary>
    /// Binds a compilation unit to produce a bound program.
    /// </summary>
    public BoundProgram Bind(SyntaxNode compilationUnit)
    {
        if (compilationUnit is not CompilationUnit unit)
        {
            return new BoundProgram(
                functions: Array.Empty<BoundFunction>(),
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
        }

        // Pass 2: Bind function bodies
        var boundFunctions = new List<BoundFunction>();
        BoundFunction? mainFunction = null;

        foreach (var (symbol, declaration) in _functionDeclarations)
        {
            var boundFunction = BindFunctionBody(symbol, declaration);
            boundFunctions.Add(boundFunction);

            if (symbol.Name == "Main")
            {
                mainFunction = boundFunction;
            }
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
        var returnType = BindReturnType(declaration.ReturnType);

        var functionSymbol = new FunctionSymbol(
            name: name,
            parameters: parameters,
            returnType: returnType,
            isBuiltIn: false,
            declaration: declaration);

        if (!_globalScope.TryDeclare(functionSymbol))
        {
            // TODO: Report duplicate function error
        }
        else
        {
            _functionDeclarations[functionSymbol] = declaration;
        }
    }

    private IReadOnlyList<ParameterSymbol> BindParameters(SeparatedList<Parameter> parameters)
    {
        var result = new List<ParameterSymbol>();
        var ordinal = 0;

        foreach (var param in parameters)
        {
            var name = param.Name.Value as string ?? "";
            var type = BindType(param.Type);
            result.Add(new ParameterSymbol(name, type, ordinal++));
        }

        return result;
    }

    private TypeSymbol BindReturnType(Syntax.Nodes.Types.TypeSyntax? typeSyntax)
    {
        if (typeSyntax == null)
            return TypeSymbol.Unit;

        return BindType(typeSyntax);
    }

    private TypeSymbol BindType(Syntax.Nodes.Types.TypeSyntax? typeSyntax)
    {
        if (typeSyntax == null)
            return TypeSymbol.Error;

        if (typeSyntax is Syntax.Nodes.Types.SimpleTypeSyntax simple)
        {
            var name = simple.Name.Value as string ?? "";
            return name switch
            {
                "Int" => TypeSymbol.Int,
                "String" => TypeSymbol.String,
                "Bool" => TypeSymbol.Bool,
                "Unit" => TypeSymbol.Unit,
                _ => TypeSymbol.Error
            };
        }

        return TypeSymbol.Error;
    }

    private BoundFunction BindFunctionBody(FunctionSymbol symbol, FunctionDeclaration declaration)
    {
        // Create a new scope for the function
        var functionScope = new FunctionScope(_globalScope);
        var previousScope = _scope;
        _scope = functionScope;

        // Add parameters to scope
        foreach (var param in symbol.Parameters)
        {
            functionScope.TryDeclare(param);
        }

        // Bind the body
        var boundBody = BindFunctionBodyStatements(declaration.Body);

        _scope = previousScope;

        return new BoundFunction(symbol, symbol.Parameters.ToList(), boundBody);
    }

    private BoundBlockStatement BindFunctionBodyStatements(FunctionBody? body)
    {
        if (body is BlockFunctionBody blockBody)
        {
            return BindBlock(blockBody.Block);
        }
        else if (body is ExpressionFunctionBody exprBody)
        {
            var expression = BindExpression(exprBody.Expression);
            var returnStatement = new BoundReturnStatement(exprBody, expression);
            return new BoundBlockStatement(exprBody, new[] { returnStatement });
        }

        return new BoundBlockStatement(null, Array.Empty<BoundStatement>());
    }

    private BoundBlockStatement BindBlock(Block block)
    {
        var statements = new List<BoundStatement>();

        foreach (var statement in block.Statements)
        {
            var boundStatement = BindStatement(statement);
            statements.Add(boundStatement);
        }

        return new BoundBlockStatement(block, statements);
    }

    private BoundStatement BindStatement(SyntaxNode syntax)
    {
        return syntax switch
        {
            ExpressionStatement exprStmt => BindExpressionStatement(exprStmt),
            PropertyDeclaration propDecl => BindVariableDeclaration(propDecl),
            _ => new BoundExpressionStatement(syntax, new BoundErrorExpression(syntax))
        };
    }

    private BoundVariableDeclaration BindVariableDeclaration(PropertyDeclaration syntax)
    {
        var name = syntax.Name.Value as string ?? "";
        var isMutable = syntax.IsVar;

        // Bind the initializer to infer type
        BoundExpression? boundInitializer = null;
        TypeSymbol type = TypeSymbol.Error;

        if (syntax.Initializer != null)
        {
            boundInitializer = BindExpression(syntax.Initializer);
            type = boundInitializer.Type;
        }
        else if (syntax.Type != null)
        {
            type = BindType(syntax.Type);
        }

        var variable = new VariableSymbol(name, type, isMutable);

        if (!_scope.TryDeclare(variable))
        {
            // TODO: Report duplicate variable error
        }

        return new BoundVariableDeclaration(syntax, variable, boundInitializer);
    }

    private BoundExpressionStatement BindExpressionStatement(ExpressionStatement syntax)
    {
        var expression = BindExpression(syntax.Expression);
        return new BoundExpressionStatement(syntax, expression);
    }

    private BoundExpression BindExpression(Expression syntax)
    {
        return syntax switch
        {
            LiteralExpression literal => BindLiteralExpression(literal),
            IdentifierExpression identifier => BindIdentifierExpression(identifier),
            CallExpression call => BindCallExpression(call),
            _ => BindUnsupportedExpression(syntax)
        };
    }

    private BoundExpression BindUnsupportedExpression(Expression syntax)
    {
        // Without this diagnostic, the emitter would happily produce IL for the
        // BoundErrorExpression and the resulting assembly would fail CLR
        // verification at runtime. Reporting here turns it into a clean compile
        // error until the binder grows real support for the expression kind.
        _diagnostics.Report(BindingDiagnostics.UnsupportedExpression, syntax.Span, syntax.GetType().Name);
        return new BoundErrorExpression(syntax);
    }

    private BoundExpression BindLiteralExpression(LiteralExpression syntax)
    {
        var value = syntax.Value ?? 0;
        var type = syntax.Kind switch
        {
            LiteralKind.Integer => TypeSymbol.Int,
            LiteralKind.Long => TypeSymbol.Int, // Treat as Int for now
            LiteralKind.String or LiteralKind.RawString => TypeSymbol.String,
            LiteralKind.True or LiteralKind.False => TypeSymbol.Bool,
            _ => TypeSymbol.Error
        };

        return new BoundLiteralExpression(syntax, value, type);
    }

    private BoundExpression BindIdentifierExpression(IdentifierExpression syntax)
    {
        var name = syntax.Name;

        if (_scope.TryLookup(name, out var symbol))
        {
            if (symbol is VariableSymbol variable)
            {
                return new BoundVariableExpression(syntax, variable);
            }
            else if (symbol is ParameterSymbol parameter)
            {
                // Convert parameter to a variable expression for simplicity
                var varSymbol = new VariableSymbol(parameter.Name, parameter.Type);
                return new BoundVariableExpression(syntax, varSymbol);
            }
        }

        _diagnostics.Report(BindingDiagnostics.UndefinedIdentifier, syntax.Span, name);
        return new BoundErrorExpression(syntax);
    }

    private BoundExpression BindCallExpression(CallExpression syntax)
    {
        // Get the function name
        if (syntax.Callee is not IdentifierExpression identifier)
        {
            // TODO: Support other callee types (member access, etc.)
            return new BoundErrorExpression(syntax);
        }

        var functionName = identifier.Name;

        // Look up the function
        if (!_scope.TryLookup(functionName, out var symbol) || symbol is not FunctionSymbol function)
        {
            _diagnostics.Report(BindingDiagnostics.UndefinedFunction, identifier.Span, functionName);
            return new BoundErrorExpression(syntax);
        }

        // Bind arguments
        var boundArguments = new List<BoundExpression>();
        foreach (var arg in syntax.Arguments)
        {
            var boundArg = BindExpression(arg.Expression);
            boundArguments.Add(boundArg);
        }

        return new BoundCallExpression(syntax, function, boundArguments);
    }
}

/// <summary>
/// Scope for a function containing parameters and local variables.
/// </summary>
public sealed class FunctionScope : Scope
{
    public FunctionScope(Scope parent) : base(parent) { }
}

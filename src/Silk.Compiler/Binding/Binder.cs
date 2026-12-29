using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// Performs semantic analysis on the syntax tree to produce a bound tree.
/// </summary>
internal sealed partial class Binder
{
    // The program's diagnostics.
    private readonly DiagnosticBag _programDiagnostics = new();
    // Where diagnostics are reported now: the program's bag, the discarded bag of a trial
    // binding, or the held bag of a function body a trial binds.
    private DiagnosticBag _diagnostics;
    // How many trial bindings enclose the binding in progress.
    private int _trialDepth;
    // The diagnostics of the function bodies and initializers a trial bound to infer types, held
    // until a binding that is not a trial first uses the function or property.
    private readonly Dictionary<ValueSymbol, DiagnosticBag> _heldInferenceDiagnostics = [];
    // Trial bindings of call arguments, by argument and how it is used. An argument binds
    // the same wherever it is bound from, so nested calls do not repeat their trials for
    // every trial of the calls around them.
    private Dictionary<(Argument Argument, ExpressionUse Use), ArgumentTrial> _argumentTrials = [];
    // The conditionals, the receivers of safe calls, the jumps and the calls that never return bound so far (see BoundProgram.Conditionals). What a trial bound is replaced by the binding after it.
    private readonly Dictionary<SyntaxNode, BoundExpression> _conditionals = [];
    private readonly GlobalScope _globalScope;
    private readonly TopLevelScope _topLevelScope;

    // Declared functions in source order; this list, not the dictionary below, fixes
    // the order of BoundProgram.Functions after the accessors, and so the emitted method rows.
    private readonly List<FunctionSymbol> _declaredFunctions = [];
    // The bodies bound to infer return types, kept for pass 3.
    private readonly Dictionary<FunctionSymbol, BoundFunction> _boundFunctions = new();
    // The functions and properties whose types are being inferred, innermost last: when one is
    // needed again, it and those after it form a cycle.
    private readonly List<ValueSymbol> _beingInferred = [];
    // Whether every declaration is known, so that types can be inferred.
    private bool _areAllDeclared;
    // How many statements and expressions enclose the binding in progress, those around the call
    // that a return type is being inferred for included.
    private int _nestingDepth;
    // The functions and properties found in a cycle of inference, reported once every body
    // is bound (see ReportInferenceCycles).
    private readonly HashSet<ValueSymbol> _inInferenceCycles = [];
    // The uses, bound while inferring a type, of functions and properties whose types are
    // inferred, by where they are: the edges a cycle of inference runs along.
    private readonly Dictionary<TextSpan, InferenceUse> _inferenceUses = [];
    // The functions whose parameter defaults are being bound, so a call in a default is
    // told apart from one in the body.
    private readonly HashSet<FunctionSymbol> _defaultsBeingBound = [];

    // The .NET types the program can name.
    private readonly CoreTypes _core;

    // The text of the program, set when binding starts.
    private SourceText _source = SourceText.From("");

    // The program, set when binding starts.
    private CompilationUnit? _unit;

    /// <summary>
    /// Creates a binder whose program's top-level declarations sit at a lookup level
    /// inside the built-ins.
    /// </summary>
    /// <param name="core">The .NET types of the program's references.</param>
    public Binder(CoreTypes core)
    {
        _core = core;
        _globalScope = new GlobalScope();
        _topLevelScope = new TopLevelScope(_globalScope);
        _diagnostics = _programDiagnostics;
    }

    /// <summary>
    /// Gets the diagnostics reported so far, which are complete once <see cref="Bind"/> returns.
    /// </summary>
    public DiagnosticBag Diagnostics => _programDiagnostics;

    /// <summary>
    /// Binds a compilation unit to produce a bound program.
    /// </summary>
    /// <exception cref="UnreadableReferenceException">
    /// The members of a .NET type the program uses cannot be read.
    /// </exception>
    public BoundProgram Bind(CompilationUnit unit)
    {
        (_unit, _source) = (unit, unit.Source);
        _namespace = unit.NamespaceDirective?.Name.FullName ?? "";

        // Pass 1: Collect the names of types, those that the parser abandoned included, which imports and signatures may refer to.
        // Those after a missing '}' are in the declaration that it leaves open, the last one.
        DeclareTypeNames(unit.Declarations, _declaredTypes, declaringType: null);
        DeclareTypesAtTypes();
        var unclosed = unit.Declarations is [.., ErrorNode { EndsInUnclosedBody: true } last] ? last : null;
        AbandonedDeclaration[] inUnclosedBodies = unclosed is null ? [] : [.. AbandonedDeclaration.InUnclosedBodies(unclosed.SkippedTokens)];
        foreach (var type in inUnclosedBodies.Where(static declaration => declaration.IsType))
        {
            if (type.Name?.Value is string name && _declaredTypes.TryAdd(name, TypeSymbol.Error))
                _uncertainTypes.Add(name);
        }

        BindImports(unit);
        BindBaseTypes();

        // Pass 2: Collect the members of types and the function declarations. A construct the
        // parser abandoned was already reported; it is declared after them (see DeclareAbandoned),
        // and so is a generic function, which is reported here (see DeclareGenericFunction).
        foreach (var type in _typesInOrder)
            BindTypeMembers(type);
        CheckInterfaces();
        BindOverrides();

        // Properties come before functions, as in a type (see IsNameFree).
        foreach (var property in unit.Declarations.OfType<PropertyDeclaration>())
            BindPropertyDeclaration(property, type: null);
        foreach (var declaration in unit.Declarations)
        {
            switch (declaration)
            {
                case TypeDeclaration or PropertyDeclaration:
                    break;
                case FunctionDeclaration funcDecl:
                    BindFunctionDeclaration(funcDecl);
                    break;
                case ErrorNode:
                    break;
                default:
                    ReportUnsupported(declaration.Span, $"A top-level {declaration.Description}");
                    break;
            }
        }

        foreach (var abandoned in unit.Declarations.OfType<ErrorNode>().SelectMany(static node => node.Members))
            DeclareAbandoned(_topLevelScope, abandoned);

        // Which of several declarations of a name a use means is not known, so an assignment may be right.
        foreach (var declaration in inUnclosedBodies)
            DeclareAbandoned(_topLevelScope, declaration with { IsAssignable = true });
        foreach (var generic in unit.Declarations.OfType<FunctionDeclaration>().Where(static function => function.TypeParameters is not null))
            DeclareGenericFunction(generic);

        // These infer the types of methods and properties, which may use any declaration.
        _areAllDeclared = true;
        CheckMembersBesideInferred();
        InferMembersBesideExplicit();
        CheckInheritedDefaults();
        InferOverriddenTypes();
        foreach (var type in _typesInOrder.Where(static type => type is not InterfaceSymbol))
        {
            CheckMembersOfOtherKind(type);
            CheckDefaultsLikeLeftOut(type);
            CheckAbstractMembers(type);
            CheckMethodsLikeDefaults(type);
            CheckOverridesUnlikeInterfaces(type);
        }

        ForgetErrorsOfClassesMeantToBeAbstract();
        ForgetErrorsOfUndecidedMembers();

        foreach (var errors in _overridesOfNothing.Values)
            _diagnostics.AddRange(errors);
        ReportSetterClashes();
        foreach (var (property, path) in StructCycles.Find([.. _typesInOrder.OfType<StructSymbol>()]))
        {
            var names = new TypeNames(path);
            _diagnostics.Report(
                DiagnosticDescriptors.Binder.StructContainsItself,
                property.DeclaredAt,
                names.Of(path[0]),
                string.Join(" -> ", path.Select(names.Of)));
        }

        // Pass 3: Bind the constructors, the accessors and the function bodies, in declaration order.
        // A body or an initializer may already have been bound to infer its type for an earlier use.
        var types = _typesInOrder.ConvertAll(BindConstruction);
        var properties = BindTopLevelInitializers();
        List<BoundFunction> boundFunctions =
        [
            .. _typesInOrder.SelectMany(BindAccessors),
            .. BindAccessors(type: null),
            .. _declaredFunctions.Select(GetOrBindFunction),
        ];
        CheckMembersBesideExplicit();
        CheckAssumedDefaults();
        CheckDefaultValuesOnStructs(types, properties, boundFunctions);
        ReportInferenceCycles();
        DefineBridges();
        FindTypesNeededInAssembly();

        // Among overloads of Main, the first without parameters is the entry point;
        // without one, the first Main is checked as the entry point and rejected. It has no
        // bound function when it was reported as a duplicate, as one beside `struct Main` can be.
        // A Main that the parser abandoned, or a generic one, may be the entry point instead of one with parameters, and is not missing.
        // Neither is one that the file may declare inside a body that never closes.
        FunctionDeclaration[] mains = [.. unit.Declarations.OfType<FunctionDeclaration>().Where(static function => function is { Name.Value: "Main", TypeParameters: null })];
        var isMainFailed = _topLevelScope.MayMeanFailedFunction("Main") || unclosed is not null;
        var entryPoint = mains.FirstOrDefault(static main => main.Parameters.Count == 0) ?? (isMainFailed ? null : mains.FirstOrDefault());
        var mainFunction = entryPoint is null ? null : boundFunctions.Find(function => function.Symbol.Declaration == entryPoint);

        if (mainFunction is not null)
        {
            CheckEntryPoint(mainFunction.Symbol);
        }
        else if (entryPoint is null && !isMainFailed && _topLevelScope.LookupLocalValueCandidates("Main").All(static value => value is PropertySymbol))
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.MissingMainFunction, new Text.TextSpan(0, 0), NotesOnMissingMain(unit));
        }

        RephraseOperatorsMeantForNull();
        _programDiagnostics.Remove(_programDiagnostics.Where(static error => error.MayFollowFromAnother).ToHashSet());
        return new BoundProgram(
            types: types,
            properties: properties,
            functions: boundFunctions,
            mainFunction: mainFunction,
            conditionals: _conditionals,
            overridesOfUnassigned: _overridesOfUnassigned,
            earlyUses: _earlyUses,
            diagnostics: _programDiagnostics,
            globalScope: _globalScope,
            @namespace: _namespace,
            core: _core);
    }

    private void BindFunctionDeclaration(FunctionDeclaration declaration)
    {
        foreach (var modifier in BindModifiers(declaration.Modifiers))
        {
            var text = _source.GetText(modifier.Span);
            switch (modifier.Kind)
            {
                case ModifierKind.Public or ModifierKind.Private or ModifierKind.Internal:
                    break;
                case ModifierKind.Protected:
                    _diagnostics.Report(DiagnosticDescriptors.Binder.ProtectedOutsideClass, modifier.Span);
                    break;
                case ModifierKind.Mutating:
                    _diagnostics.Report(DiagnosticDescriptors.Binder.MutatingOutsideStruct, modifier.Span);
                    break;
                case ModifierKind.Operator or ModifierKind.Infix:
                    ReportUnsupported(modifier.Span, $"An '{text}' function");
                    break;
                default:
                    _diagnostics.Report(DiagnosticDescriptors.Binder.ModifierDoesNotApply, modifier.Span, text, "a function");
                    break;
            }
        }

        // Its signature and body, which can use the type parameters, are not bound, as with a generic method.
        if (declaration.TypeParameters is { } typeParameters)
        {
            ReportUnsupported(typeParameters.Span, "A generic function");
            return;
        }

        foreach (var constraint in declaration.Constraints)
            ReportUnsupported(constraint.Span, "A constraint on a function");

        // As with a method, one whose name is taken can still be called, so that its uses report nothing more.
        var function = BindSignature(declaration, declaringType: null);
        if ((IsNameFree(function, declaration.Name.Span) || FindDuplicate(function) is null) && TryDeclareFunction(function, declaration))
            _declaredFunctions.Add(function);
    }

    /// <summary>
    /// Declares a generic function, which has been reported, by its name alone, so that its uses report
    /// nothing more. A type or another value of the name keeps its meaning, except in a call.
    /// </summary>
    private void DeclareGenericFunction(FunctionDeclaration declaration)
    {
        var name = declaration.Name.Value as string ?? "";
        _topLevelScope.AddFailedFunction(name);
        if (LookUpType(name, _topLevelScope) is null)
            _topLevelScope.TryDeclareValue(new VariableSymbol(name, TypeSymbol.Error, isMutable: true));
    }

    /// <summary>
    /// Gets <paramref name="modifiers"/>, those of one declaration, without the repeated ones and
    /// without a second visibility, which it reports (rule 4.5.5).
    /// </summary>
    private List<Modifier> BindModifiers(IEnumerable<Modifier> modifiers)
    {
        List<Modifier> distinct = [];
        foreach (var modifier in modifiers)
        {
            if (distinct.Exists(earlier => earlier.Kind == modifier.Kind))
                _diagnostics.Report(DiagnosticDescriptors.Binder.RepeatedModifier, modifier.Span, _source.GetText(modifier.Span));
            else if (modifier.Kind.Visibility is not null && distinct.Find(static earlier => earlier.Kind.Visibility is not null) is { } first)
                _diagnostics.Report(DiagnosticDescriptors.Binder.ModifiersCannotBeCombined, modifier.Span, _source.GetText(first.Span), _source.GetText(modifier.Span));
            else
                distinct.Add(modifier);
        }

        return distinct;
    }

    /// <summary>
    /// Creates the symbol of a top-level function, or of a method of <paramref name="declaringType"/>,
    /// from the signature in <paramref name="declaration"/>, and reports a missing body. An
    /// <c>abstract</c> method has none (rule 4.15.2); its modifier is reported instead. One of an interface needs none, unless
    /// it implements another explicitly, for which it has <paramref name="explicitName"/>.
    /// </summary>
    private FunctionSymbol BindSignature(FunctionDeclaration declaration, DeclaredTypeSymbol? declaringType, ExplicitName? explicitName = null)
    {
        var name = explicitName?.Name ?? declaration.Name.Value as string ?? "";
        var isAbstractMethod = declaringType is not null && declaration.Modifiers.Any(static modifier => modifier.Kind == ModifierKind.Abstract);
        if (declaration is { Body: null, HasUnknownModifier: false } && !isAbstractMethod && (declaringType is not InterfaceSymbol || explicitName is not null))
        {
            if (declaringType is ClassSymbol && explicitName is null)
                _diagnostics.Report(DiagnosticDescriptors.Binder.MethodMissingBody, declaration.Name.Span, name, ModifierAdvice.ToMarkAbstract(declaringType, declaration.Modifiers) is { } advice ? $" or {advice}" : "");
            else
                _diagnostics.Report(DiagnosticDescriptors.Binder.MissingBody, declaration.Name.Span, name);
        }

        var scope = BodyScopeOf(declaringType);
        var parameters = BindParameters(declaration.Parameters, scope);

        FunctionSymbol function;
        if (declaration is { ReturnType: null, Body: ExpressionFunctionBody })
        {
            // `func F() = expr` infers its return type from expr (spec 3.6); block bodies
            // without an annotation return Unit (rule 3.11).
            function = FunctionSymbol.WithInferredReturnType(name, parameters, declaration, InferReturnType, RecordInferenceCycle, declaringType, explicitName);
        }
        else
        {
            var returnType = BindReturnType(declaration.ReturnType, scope);
            function = declaringType is null
                ? new FunctionSymbol(name, parameters, returnType, declaration: declaration)
                : new MethodSymbol(declaringType, name, parameters, returnType, declaration, explicitName: explicitName);
        }

        DeclareIfTypeUnknown(function);
        // An override in a class may have the visibility of what it overrides, which is not known yet (see BindOverrides).
        if (function is not MethodSymbol { IsOverride: true, DeclaringType: ClassSymbol })
            CheckShownTypes(function, declaration);
        return function;
    }

    /// <summary>
    /// Binds a parameter list. A <c>vararg</c> or <c>ref</c> modifier is reported as not yet
    /// supported and recorded on the parameter, which keeps its written type, so that calls
    /// and overloads report no further error caused by it.
    /// </summary>
    private IReadOnlyList<ParameterSymbol> BindParameters(SeparatedList<Parameter> parameters, Scope scope)
    {
        List<ParameterSymbol> result = [];
        HashSet<string> seen = [];
        var ordinal = 0;

        foreach (var param in parameters)
            result.Add(BindParameter(param.Name, param.Type, param.VarargModifier, param.RefModifier, param.DefaultValue is not null, ordinal++, seen, scope));

        return result;
    }

    /// <summary>
    /// Binds a parameter of a function or a constructor, as <see cref="BindParameters"/> does.
    /// </summary>
    /// <param name="nameToken">The parameter's name.</param>
    /// <param name="typeSyntax">Its type.</param>
    /// <param name="varargModifier">Its <c>vararg</c>, or <see langword="null"/>.</param>
    /// <param name="refModifier">Its <c>ref</c>, or <see langword="null"/>.</param>
    /// <param name="hasDefault">Whether it has a default value.</param>
    /// <param name="ordinal">Its position in the list.</param>
    /// <param name="seen">The names of the parameters before it, to which its own is added.</param>
    /// <param name="scope">The scope that its type is written in.</param>
    private ParameterSymbol BindParameter(
        Token nameToken, Syntax.Nodes.Types.TypeSyntax typeSyntax, Modifier? varargModifier, Modifier? refModifier, bool hasDefault, int ordinal, HashSet<string> seen, Scope scope)
    {
        if (varargModifier is not null)
            ReportUnsupported(varargModifier.Span, "A 'vararg' parameter");

        var name = nameToken.Value as string ?? "";
        if (!seen.Add(name))
            _diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateSymbol, nameToken.Span, name);

        if (refModifier is not null)
            ReportUnsupported(refModifier.Span, "A 'ref' parameter");

        return new ParameterSymbol(
            name,
            BindParameterOrVariableType(typeSyntax, name, scope, DiagnosticDescriptors.Binder.UnitParameter),
            ordinal,
            hasDefault,
            isVararg: varargModifier is not null,
            referenceKind: refModifier is not null ? ReferenceKind.Ref : ReferenceKind.None);
    }

    /// <summary>
    /// Binds the type annotation of a parameter or variable. Reports <c>Unit</c> as
    /// <paramref name="unitDescriptor"/>, because it is emitted as <c>void</c>, which .NET allows
    /// only as a return type. The symbol then takes <see cref="TypeSymbol.Error"/>, so neither the
    /// values given to it nor its uses report a further error caused by it. Other errors, such as
    /// a wrong argument count in a call, are still reported.
    /// </summary>
    private TypeSymbol BindParameterOrVariableType(Syntax.Nodes.Types.TypeSyntax? typeSyntax, string name, Scope scope, DiagnosticDescriptor unitDescriptor)
    {
        var type = BindType(typeSyntax, scope);
        // A missing annotation binds to Error, never Unit.
        if (typeSyntax is null || type != TypeSymbol.Unit)
            return type;

        _diagnostics.Report(unitDescriptor, typeSyntax.Span, name);
        return TypeSymbol.Error;
    }

    /// <summary>
    /// Binds the return type of a function, the only place where <c>Nothing</c> can be written (rule 3.4.1). Without one it is <c>Unit</c>.
    /// </summary>
    private TypeSymbol BindReturnType(Syntax.Nodes.Types.TypeSyntax? typeSyntax, Scope scope)
    {
        if (typeSyntax is null)
            return TypeSymbol.Unit;

        var syntax = WithoutParentheses(typeSyntax);
        if (NamesOf(syntax) is not { } names)
            return BindType(syntax, scope);

        var types = FindNamedTypes(syntax, names, scope);
        return types is [.., { Type: var type }] && type == TypeSymbol.Nothing ? type : UseNamedType(syntax, names, types);
    }

    /// <summary>
    /// Binds a type annotation written in <paramref name="scope"/>. Returns <see cref="TypeSymbol.Error"/> only after
    /// a diagnostic has been reported (here or, for missing/malformed syntax, by the parser),
    /// so later checks can silently skip error-typed operands without hiding problems.
    /// </summary>
    private TypeSymbol BindType(Syntax.Nodes.Types.TypeSyntax? typeSyntax, Scope scope)
    {
        switch (typeSyntax)
        {
            case null:
                return TypeSymbol.Error;

            case not null when NamesOf(typeSyntax) is { } names:
                return BindTypeName(typeSyntax, names, scope);

            case NullableTypeSyntax nullable:
                return BindNullableType(nullable, scope);

            case ParenthesizedTypeSyntax:
                return BindType(WithoutParentheses(typeSyntax), scope);

            default:
                ReportUnsupported(typeSyntax.Span, Capitalize(typeSyntax.DescriptionWithArticle));
                return TypeSymbol.Error;
        }
    }

    /// <summary>
    /// Validates the entry point: no parameters, and a <c>Unit</c> or <c>Int</c>
    /// return type (an <c>Int</c> becomes the process exit code).
    /// </summary>
    private void CheckEntryPoint(FunctionSymbol main)
    {
        var declaration = DeclarationOf(main);
        if (declaration.Parameters.Count > 0)
            _diagnostics.Report(DiagnosticDescriptors.Binder.MainHasParameters, declaration.Parameters[0].Span);

        var returnType = main.ReturnType;
        if (returnType != TypeSymbol.Unit && returnType != TypeSymbol.Int && returnType != TypeSymbol.Error)
        {
            var span = declaration.ReturnType?.Span ?? declaration.Name.Span;
            var typeNames = new TypeNames([TypeSymbol.Unit, TypeSymbol.Int, returnType]);
            _diagnostics.Report(DiagnosticDescriptors.Binder.MainInvalidReturnType, span,
                typeNames.Of(TypeSymbol.Unit), typeNames.Of(TypeSymbol.Int), typeNames.Of(returnType));
        }
    }

    private static FunctionDeclaration DeclarationOf(FunctionSymbol symbol)
        => symbol.Declaration ?? throw new UnreachableException($"Function '{symbol.Name}' has no declaration.");

    /// <summary>
    /// Returns the bound body of <paramref name="symbol"/>, binding it first if needed.
    /// </summary>
    private BoundFunction GetOrBindFunction(FunctionSymbol symbol)
    {
        if (!symbol.IsReturnTypeInferred)
            return BindFunction(symbol, out _);

        // Inferring the return type, if no caller has yet, binds the body, unless that nested too deeply.
        _ = symbol.ReturnType;
        return _boundFunctions.TryGetValue(symbol, out var bound) ? bound : BindFunction(symbol, out _);
    }

    /// <summary>
    /// Infers the return type of <paramref name="symbol"/>, an expression-bodied function
    /// without an annotation, by binding it. The symbol calls this on the first read of
    /// its return type, which may come from inside another body being bound.
    /// </summary>
    private TypeSymbol InferReturnType(FunctionSymbol symbol)
    {
        // The parser limits how deeply one body nests, but not a chain of functions whose bodies
        // are each bound inside the one before. The type is inferred only once, so the error is
        // reported for good even from a trial.
        var declaration = DeclarationOf(symbol);
        if (_nestingDepth + declaration.NestingDepth > Nesting.MaxDepth)
        {
            _programDiagnostics.Report(DiagnosticDescriptors.Binder.ReturnTypeInferenceTooDeep, declaration.Name.Span, symbol.DisplayName);
            return TypeSymbol.Error;
        }

        var (function, bodyType) = BindToInfer(symbol, () => (BindFunction(symbol, out var type), type));
        _boundFunctions[symbol] = function;
        if (_inInferenceCycles.Contains(symbol) || bodyType is null)
            return TypeSymbol.Error;

        // Like the type itself, these are found only once, so they are reported for good even from a trial.
        if (ReturnedValueOf(function) is { } returned && !CheckCanInferFrom(returned, symbol.Name, _programDiagnostics))
            return TypeSymbol.Error;
        CheckShownType(_programDiagnostics, symbol.Name, KnownVisibilityOf(symbol, declaration.Modifiers), symbol.EnclosingType, bodyType, declaration.Name.Span);
        return FitsOverridden(symbol, bodyType) ? bodyType : TypeSymbol.Error;
    }

    /// <summary>
    /// Runs <paramref name="bind"/>, which binds the body or initializer that the type of
    /// <paramref name="symbol"/> is inferred from.
    /// </summary>
    /// <remarks>
    /// It is bound once, outside any trial. When a trial reads the type first, the diagnostics are
    /// held until a binding that is not a trial uses the symbol, where they would have been
    /// reported without the trial. They are registered once the binding is done, so a use of the
    /// symbol inside its own body does not report them.
    /// </remarks>
    private T BindToInfer<T>(ValueSymbol symbol, Func<T> bind)
    {
        var (diagnostics, trialDepth, hasLostStatement, foundChanges) = (_diagnostics, _trialDepth, _hasLostStatement, _foundChanges);
        var held = trialDepth > 0 ? new DiagnosticBag() : null;
        _diagnostics = held ?? diagnostics;
        _trialDepth = 0;

        _beingInferred.Add(symbol);
        var bound = bind();
        _beingInferred.RemoveAt(_beingInferred.Count - 1);
        (_diagnostics, _trialDepth, _hasLostStatement, _foundChanges) = (diagnostics, trialDepth, hasLostStatement, foundChanges);
        if (held is not null)
            _heldInferenceDiagnostics.Add(symbol, held);
        return bound;
    }

    /// <summary>
    /// Records that the type of <paramref name="symbol"/> was read while being
    /// inferred. It and every function or property whose inference started inside its own form a
    /// cycle; each is typed Error and reported once every body is bound.
    /// </summary>
    private void RecordInferenceCycle(ValueSymbol symbol)
    {
        // The binding that keeps a trial's result reads the type again.
        if (_trialDepth > 0)
            return;

        _inInferenceCycles.UnionWith(_beingInferred[_beingInferred.IndexOf(symbol)..]);
    }

    /// <summary>
    /// Records a use at <paramref name="span"/>, in what a type is being inferred from, of
    /// <paramref name="used"/>, a function or property whose type is inferred too.
    /// </summary>
    private void RecordInferenceUse(TextSpan span, ValueSymbol used)
    {
        if (_beingInferred.Count == 0)
            return;

        var user = _beingInferred[^1];
        var use = new InferenceUse(user, used, span, user is FunctionSymbol caller && _defaultsBeingBound.Contains(caller));

        // The binding after a trial can choose another symbol, which then counts. It can also choose none, because the types
        // that the trial inferred show an error. What the trial used still explains a cycle then.
        if (_trialDepth > 0)
            _inferenceUses.TryAdd(span, use);
        else
            _inferenceUses[span] = use;
    }

    /// <summary>
    /// Reports each function and property found in a cycle of inference, at its name, with
    /// a note at its first use, in source order, of one in the same cycle: one
    /// that uses it back, directly or through others. All uses are known once every body
    /// is bound, so the report does not depend on where inference started.
    /// There is no note if no use leads back to the symbol.
    /// The error blames the part of a function, its defaults or its body, the use is in.
    /// A function whose name is overloaded is named in the note by its parameter types.
    /// </summary>
    private void ReportInferenceCycles()
    {
        if (_inInferenceCycles.Count == 0)
            return;

        var usesByUser = _inferenceUses.Values.ToLookup(static use => use.User);
        foreach (var symbol in _inInferenceCycles.OrderBy(static symbol => NameSpanOf(symbol).Start))
        {
            // There is none if what a use means depends on the type of a member that it does not mean. That can be one of an
            // interface, whose type decides which of the members of a .NET base class that hide each other implements it, or
            // whether it says more than a member that a class of a library leaves to its subclasses.
            var use = usesByUser[symbol]
                .OrderBy(static use => use.Span.Start)
                .FirstOrDefault(use => Reaches(use.Used, symbol, usesByUser));

            var (descriptor, name) = symbol switch
            {
                PropertySymbol => (DiagnosticDescriptors.Binder.PropertyTypeCannotBeInferred, symbol.Name),
                FunctionSymbol function => (
                    use is { IsInDefault: true } ? DiagnosticDescriptors.Binder.ReturnTypeCannotBeInferredFromDefault : DiagnosticDescriptors.Binder.ReturnTypeCannotBeInferred,
                    function.DisplayName),
                _ => throw new UnreachableException($"The type of '{symbol.Name}' is not inferred."),
            };
            ImmutableArray<DiagnosticNote> notes = use is null
                ? []
                : [new DiagnosticNote(use.Span, $"'{NameInCycle(symbol)}' {(use.Used is PropertySymbol ? "uses" : "calls")} '{NameInCycle(use.Used)}' here")];
            _diagnostics.Report(descriptor, NameSpanOf(symbol), notes, name);
        }

        static TextSpan NameSpanOf(ValueSymbol symbol) => symbol switch
        {
            PropertySymbol property => property.DeclaredAt,
            FunctionSymbol function => DeclarationOf(function).Name.Span,
            _ => throw new UnreachableException($"The type of '{symbol.Name}' is not inferred."),
        };
    }

    /// <summary>
    /// Names a function or property in a cycle note: by its name, or, when a function's name is
    /// overloaded, by its signature with parameter types, such as <c>F(Int)</c>.
    /// </summary>
    private string NameInCycle(ValueSymbol symbol)
    {
        if (symbol is not FunctionSymbol function)
            return symbol.Name;

        var isOverloaded = OverloadsOf(function).Skip(1).Any();
        return isOverloaded ? SignatureWithTypes(function) : function.DisplayName;
    }

    /// <summary>
    /// Gets the scope that <paramref name="function"/> is declared in: that of the members of its type,
    /// or the top level.
    /// </summary>
    private Scope ScopeOf(FunctionSymbol function)
        => function.EnclosingType is { } type ? _memberScopes[type] : _topLevelScope;

    /// <summary>
    /// Gets the scope that the declarations in the body of <paramref name="type"/> are written in, or those
    /// of the top level if it is <see langword="null"/>.
    /// </summary>
    private Scope BodyScopeOf(DeclaredTypeSymbol? type) => type is null ? _topLevelScope : _bodyScopes[type];

    /// <summary>
    /// Gets the scope whose names the code of <paramref name="function"/> sees outside its own. The
    /// default values of a primary constructor are in the header of the type, and so outside its body.
    /// </summary>
    private Scope CodeScopeOf(FunctionSymbol function)
        => function is not ConstructorSymbol { Syntax: null } && function.EnclosingType is { } type ? _bodyScopes[type] : ScopeOf(function);

    /// <summary>
    /// Gets whether <paramref name="target"/> is <paramref name="start"/> or is used by
    /// it, directly or through other uses in <paramref name="usesByUser"/>.
    /// </summary>
    private static bool Reaches(ValueSymbol start, ValueSymbol target, ILookup<ValueSymbol, InferenceUse> usesByUser)
    {
        HashSet<ValueSymbol> seen = [start];
        Stack<ValueSymbol> pending = new([start]);
        while (pending.TryPop(out var symbol))
        {
            if (symbol == target)
                return true;

            foreach (var use in usesByUser[symbol])
            {
                if (seen.Add(use.Used))
                    pending.Push(use.Used);
            }
        }

        return false;
    }

    /// <summary>
    /// A use, bound while inferring the type of <paramref name="User"/>, of
    /// <paramref name="Used"/>, whose type is inferred too.
    /// </summary>
    /// <param name="User">The function or property whose body or initializer the use is in.</param>
    /// <param name="Used">The function that is called, or the property.</param>
    /// <param name="Span">Where the call, or the name of the property, is.</param>
    /// <param name="IsInDefault">Whether the use is in one of the default values of a function.</param>
    private sealed record InferenceUse(ValueSymbol User, ValueSymbol Used, TextSpan Span, bool IsInDefault);

    /// <summary>
    /// Binds the defaults and body of <paramref name="symbol"/>. For an expression body,
    /// <paramref name="bodyType"/> is the type of its expression before any conversion to
    /// a declared return type; otherwise it is <see langword="null"/>.
    /// </summary>
    private BoundFunction BindFunction(FunctionSymbol symbol, out TypeSymbol? bodyType)
    {
        // A body can be bound from inside another body (to infer a return type), so it
        // starts from a context of its own, not the caller's.
        var declaration = DeclarationOf(symbol);
        var defaults = BindDefaultValues(symbol, [.. declaration.Parameters.Select(static parameter => parameter.DefaultValue)]);
        // An abstract method has no body. One that is written has been reported.
        bodyType = null;
        var boundBody = symbol is MethodSymbol { IsAbstract: true }
            ? null
            : BindFunctionBodyStatements(declaration, declaration.Body, BindingContext.ForFunction(symbol, DeclareParameters(symbol)), out bodyType);

        NoteMissingReturnType(symbol);
        return new BoundFunction(symbol, [.. symbol.Parameters], boundBody, defaults, ConstantsOf(defaults))
        {
            // The return type of one with an expression as its body may still be being inferred.
            MissingReturn = declaration.Body is BlockFunctionBody ? FindMissingReturn(boundBody, symbol.ReturnType) : null,
        };
    }

    /// <summary>
    /// Finds the value that the body of <paramref name="function"/> returns if it is an expression.
    /// </summary>
    private static BoundExpression? ReturnedValueOf(BoundFunction function)
        => function.Body?.Statements is [BoundExpressionStatement { Expression: BoundReturnExpression { Value: { } value } }] ? value : null;

    private static ImmutableArray<ConstantValue?> ConstantsOf(BoundExpression?[] defaults)
        => [.. defaults.Select(static value => value?.ConstantValue)];

    /// <summary>
    /// Returns a new function scope holding the parameters of <paramref name="symbol"/>
    /// (duplicates were reported in <see cref="BindParameters"/>).
    /// </summary>
    private FunctionScope DeclareParameters(FunctionSymbol symbol)
    {
        var scope = new FunctionScope(CodeScopeOf(symbol));
        foreach (var parameter in symbol.Parameters)
            scope.TryDeclareValue(parameter);
        return scope;
    }

    /// <summary>
    /// Binds the default value of each parameter that has one, converted to the
    /// parameter type. A default is bound once, with its function, and evaluated on
    /// each call that omits its argument.
    /// </summary>
    /// <param name="symbol">The function or constructor.</param>
    /// <param name="syntaxes">For each parameter, its default value, or <see langword="null"/>.</param>
    private BoundExpression?[] BindDefaultValues(FunctionSymbol symbol, ImmutableArray<Expression?> syntaxes)
    {
        var defaults = new BoundExpression?[symbol.Parameters.Count];
        _defaultsBeingBound.Add(symbol);
        for (var i = 0; i < defaults.Length; i++)
        {
            if (syntaxes[i] is not { } syntax)
                continue;

            // Each default gets a scope of its own, so nothing one declares reaches another.
            var parameter = symbol.Parameters[i];
            var context = BindingContext.ForDefaultValue(symbol, parameter, DeclareParameters(symbol));
            var bound = BindExpression(syntax, context, ExpressionUse.Expecting(parameter.Type));
            var value = BindConversion(bound, parameter.Type, () =>
            {
                var (from, to) = TypeNames.Of(bound.Type, parameter.Type);
                _diagnostics.Report(DiagnosticDescriptors.Binder.DefaultValueTypeMismatch, syntax.Span, NotesOnMismatch(bound, from, parameter.Type), parameter.Name, symbol.DisplayName, from, to);
            });
            defaults[i] = value;
        }

        _defaultsBeingBound.Remove(symbol);
        return defaults;
    }

    /// <summary>
    /// Binds <paramref name="syntax"/>, the body of the function or accessor <paramref name="declaration"/>,
    /// or <see langword="null"/> if it is missing. For <paramref name="bodyType"/>, see <see cref="BindFunction"/>.
    /// </summary>
    private BoundBlockStatement BindFunctionBodyStatements(SyntaxNode declaration, FunctionBody? syntax, BindingContext context, out TypeSymbol? bodyType)
    {
        var symbol = context.Function;
        BoundBlockStatement body;
        bodyType = null;
        if (syntax is ExpressionFunctionBody exprBody)
        {
            // An inferred return type is the body's own type.
            var use = symbol.IsReturnTypeInferred ? ExpressionUse.Inferring(symbol) : ExpressionUse.Expecting(symbol.ReturnType);
            var expression = BindExpression(exprBody.Expression, context, use);
            bodyType = expression.Type;

            // One of type 'Unit' completes, which flow analysis reports for a function that returns 'Nothing'.
            if (!symbol.IsReturnTypeInferred && !(symbol.ReturnType == TypeSymbol.Nothing && expression.Type == TypeSymbol.Unit))
                expression = BindConversion(expression, symbol.ReturnType);

            // `func F() = expr` is `func F() { return expr }`, or `{ expr }` when the
            // body has no value to return.
            BoundStatement statement = expression.Type == TypeSymbol.Unit || expression.Type == TypeSymbol.Nothing
                ? new BoundExpressionStatement(exprBody, expression)
                : new BoundExpressionStatement(exprBody, new BoundReturnExpression(exprBody, expression));
            body = new BoundBlockStatement(exprBody, [statement]);
        }
        else if (syntax is BlockFunctionBody { Block: var block })
        {
            // The body's top-level block shares the function scope with the parameters,
            // so a local cannot shadow a parameter.
            DeclareTypesOf(block, context);
            body = new BoundBlockStatement(block, BindStatements(block.Statements, context).Statements);
        }
        else
        {
            // A missing body has been reported, and what it would do is as unknown as what an
            // abandoned statement does.
            body = new BoundBlockStatement(null, [new BoundExpressionStatement(declaration, new BoundErrorExpression(declaration, BoundErrorKind.AbandonedStatement))]);
        }

        return body;
    }

    /// <summary>
    /// Binds the first <paramref name="count"/> of <paramref name="statements"/>, or all, in the scope of <paramref name="context"/>.
    /// </summary>
    /// <returns>The bound statements, the context of the code after them, and whether that runs.</returns>
    private (List<BoundStatement> Statements, BindingContext After, PathEndKind End) BindStatements(ImmutableArray<Statement> statements, BindingContext context, int? count = null)
    {
        FindMisplacedHandlers(statements);
        List<BoundStatement> bound = [];
        var kind = PathEndKind.Continues;
        foreach (var statement in statements.Take(count ?? statements.Length))
        {
            var around = _hasLostStatement;
            _hasLostStatement = false;
            bound.Add(BindStatement(statement, context));
            var end = EndOf(statement, context);
            if (_hasLostStatement)
                end = MayLeave(statement, end, context);
            _hasLostStatement = around;
            kind = Last(kind, end.Kind);
            context = After(end, context);
        }

        return (bound, context, kind);
    }

    /// <summary>
    /// Declares the types that the statements of <paramref name="block"/> declare in the scope of
    /// <paramref name="context"/>, so that their uses, wherever they are in the block, report nothing
    /// more (see <see cref="DeclareFailedTypes"/>).
    /// </summary>
    private void DeclareTypesOf(Block block, BindingContext context)
        => DeclareFailedTypes(context.Scope, block.Statements.Select(static statement => statement switch
        {
            DeclarationStatement declaration => declaration.Declaration,
            ExpressionStatement { Expression: ErrorExpression abandoned } => abandoned,
            _ => (SyntaxNode)statement,
        }));

    private BoundStatement BindStatement(Statement syntax, BindingContext context)
    {
        _nestingDepth++;
        BoundStatement statement = syntax switch
        {
            AssignmentStatement assignment => BindAssignmentStatement(assignment, context),
            ExpressionStatement exprStmt => BindExpressionStatement(exprStmt, context),
            LocalDeclarationStatement local => BindVariableDeclaration(local, context),
            WhileStatement whileStatement => BindWhileStatement(whileStatement, context),
            DoWhileStatement doWhileStatement => BindDoWhileStatement(doWhileStatement, context),
            ForStatement forStatement => BindForStatement(forStatement, context),
            DeclarationStatement declaration => BindDeclarationStatement(declaration, context),
            _ => throw new UnreachableException($"Unbound statement kind '{syntax.GetType().Name}'."),
        };
        _nestingDepth--;
        return statement;
    }

    /// <summary>
    /// Reports a function or type declared in a block, which is not yet supported.
    /// </summary>
    private BoundExpressionStatement BindDeclarationStatement(DeclarationStatement syntax, BindingContext context)
    {
        ReportUnsupported(syntax.Span, syntax.Declaration switch
        {
            ClassDeclaration => "A class declared in a function",
            StructDeclaration => "A struct declared in a function",
            _ => $"A local {syntax.Declaration.Description}",
        });
        RecordEnd(syntax, new(WithoutTestsOfChangedIn(syntax, context.SmartCasts), PathEndKind.Continues), context);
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

        if (context.PlaceWithoutReturn is { } place)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.ReturnNotAllowed, syntax.ReturnKeyword.Span, place);
            return new BoundErrorExpression(syntax);
        }

        // Returning to a label only means something once there are lambdas.
        if (syntax.Label is not null)
        {
            ReportUnsupported(syntax.Span, "A labeled return ('return@label')");
            return new BoundErrorExpression(syntax);
        }

        if (context.LoopsAroundFinally is not null)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.JumpOutOfFinally, syntax.Span, "return");
            if (syntax.Value is { } rejected)
                BindExpression(rejected, context, ExpressionUse.Misplaced);
            return RejectedJump(syntax, context);
        }

        if (function is ConstructorSymbol)
        {
            if (syntax.Value is { } returned)
            {
                BindExpression(returned, context, ExpressionUse.Misplaced);
                _diagnostics.Report(DiagnosticDescriptors.Binder.ConstructorReturnsValue, returned.Span);
            }

            return new BoundReturnExpression(syntax, null);
        }

        // The return type of `func F() = ...` comes from its body, so a return in
        // that body has no type to convert its value to.
        if (function.IsReturnTypeInferred)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.ReturnTypeCannotBeInferred, syntax.Span, function.DisplayName);
            return new BoundErrorExpression(syntax);
        }

        if (syntax.Value is null)
        {
            if (function.ReturnType != TypeSymbol.Unit && function.ReturnType != TypeSymbol.Error)
            {
                if (function.ReturnType == TypeSymbol.Nothing)
                    _diagnostics.Report(DiagnosticDescriptors.Binder.FunctionMustNeverComplete, syntax.Span, function.DisplayName);
                else if (function is AccessorSymbol { Property.Name: var property })
                    _diagnostics.Report(DiagnosticDescriptors.Binder.MissingValueOfGetter, syntax.Span, property, function.ReturnType.Name);
                else
                    _diagnostics.Report(DiagnosticDescriptors.Binder.MissingReturnValue, syntax.Span, function.DisplayName, function.ReturnType.Name);
            }

            if (LacksReturnType(function))
                BindReturnWithoutType(null, function);
            return new BoundReturnExpression(syntax, null);
        }

        var returnType = function.ReturnType;
        var value = BindExpression(syntax.Value, context, ExpressionUse.Expecting(returnType));
        return new BoundReturnExpression(syntax, LacksReturnType(function) ? BindReturnWithoutType(value, function) : BindConversion(value, returnType));
    }

    private BoundVariableDeclaration BindVariableDeclaration(LocalDeclarationStatement syntax, BindingContext context)
    {
        var name = syntax.Name.Value as string ?? "";
        var isMutable = syntax.IsVar;
        foreach (var modifier in BindModifiers(syntax.Modifiers))
        {
            if (modifier.Kind == ModifierKind.Mutating)
                _diagnostics.Report(DiagnosticDescriptors.Binder.MutatingOutsideStruct, modifier.Span);
            else
                _diagnostics.Report(DiagnosticDescriptors.Binder.ModifierDoesNotApply, modifier.Span, _source.GetText(modifier.Span), "a local variable");
        }

        if (syntax.Accessors is { } accessors)
            ReportUnsupported(accessors.Span, Parser.LocalWithAccessors);

        var declaredType = syntax.Type is not null
            ? BindParameterOrVariableType(syntax.Type, name, context.Scope, DiagnosticDescriptors.Binder.UnitVariable)
            : null;

        BoundExpression? boundInitializer = null;
        BoundExpression? initialNumber = null;
        VariableSymbol? local = null;
        TypeSymbol type;

        if (syntax.Initializer is not null)
        {
            var use = declaredType is null ? ExpressionUse.Value with { IsInitializer = IsLogical(syntax.Initializer) } : ExpressionUse.Expecting(declaredType);
            local = new VariableSymbol(name, declaredType ?? TypeSymbol.Error, isMutable, hasInitializer: true) { DeclarationEnd = syntax.Span.End };
            boundInitializer = BindExpression(syntax.Initializer, context with { Initialized = (local, syntax.Initializer.Span.End) }, use);
            initialNumber = isMutable && boundInitializer.Type.IsNumeric ? boundInitializer : null;

            if (declaredType is not null)
            {
                boundInitializer = BindConversion(boundInitializer, declaredType);
                type = declaredType;
            }
            else
            {
                type = CheckCanInferFrom(boundInitializer, name, _diagnostics) && CheckHasValue(boundInitializer) ? boundInitializer.Type : TypeSymbol.Error;
            }
        }
        else if (declaredType is not null)
        {
            type = declaredType;
            if (syntax.ByKeyword is { } by)
            {
                // The delegate gives the variable its value, so its uses are not of an unassigned one.
                ReportUnsupported(by.Span, "A delegated property ('by')");
                boundInitializer = new BoundErrorExpression(syntax.DelegateTarget);
            }
        }
        else
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.MissingVariableType, syntax.Name.Span, name);
            type = TypeSymbol.Error;
        }

        // The accessors would give the variable its value, so its uses are not of an unassigned one.
        if (syntax.Accessors is not null)
            boundInitializer ??= new BoundErrorExpression(syntax);

        // Where its type is declared, it is the variable that a statement read as part of its value has used.
        var variable = declaredType is not null && local is not null ? local : new VariableSymbol(
            name,
            type,
            isMutable,
            hasInitializer: boundInitializer is not null)
        {
            DeclarationEnd = syntax.Span.End,
            NoteOnNull = !isMutable && declaredType is null && boundInitializer is not null ? NotesOnUnannotated(boundInitializer).FirstOrDefault() : null,
        };

        if (initialNumber is not null)
            _initialNumbers.Add(variable, initialNumber);
        if (declaredType is null && boundInitializer is not null)
            RecordInferred(variable, boundInitializer);

        // A copy of a value that may have been tested is one too.
        _ends.Remove(syntax);
        if (!isMutable && declaredType is null && boundInitializer is not null && IsNullOnlyIfUntested(boundInitializer))
            RecordEnd(syntax, WithUnknownTest(EndOf(syntax, context), syntax, new(variable)), context);

        if (!TryDeclareLocal(syntax.Name, variable, context))
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateSymbol, syntax.Name.Span, name);
        }

        return new BoundVariableDeclaration(syntax, variable, boundInitializer);
    }

    private BoundStatement BindExpressionStatement(ExpressionStatement syntax, BindingContext context)
    {
        // The parser reported the statement it abandoned; the binder declares the name it reached.
        if (syntax.Expression is ErrorExpression error)
        {
            RecordUnknownEnd(syntax, error, context);
            var abandoned = new BoundErrorExpression(error, BoundErrorKind.AbandonedStatement);
            return DeclareAbandoned(context.Scope, error.Declaration, context.Function) is { } variable
                ? new BoundVariableDeclaration(syntax, variable, abandoned)
                : new BoundExpressionStatement(syntax, abandoned);
        }

        var expression = BindDiscarded(syntax.Expression, context);

        // 'retrun' or 'retrun -1' may be a misspelled 'return'.
        ForgetUnknownEnd(syntax, context);
        if (expression.Type == TypeSymbol.Error)
            RecordUnknownEnd(syntax, syntax.Expression, context);
        return new BoundExpressionStatement(syntax, expression);
    }

    /// <summary>
    /// Declares in <paramref name="scope"/> the name an abandoned construct reached, typed
    /// <c>Error</c>, so that its uses report nothing, except an assignment to a <c>let</c> with a value. Nothing
    /// else of the construct takes part in binding. A name already declared in the scope
    /// keeps its declaration, and the abandoned one declares nothing, but a call of the name of an abandoned
    /// function still reports only what is wrong in its arguments (<see cref="Scope.MayMeanFailedFunction"/>). The
    /// name of a type is declared earlier, with those of the other types. In <c>let Int X</c> and
    /// <c>let X Int</c> the name is <c>X</c>, and all names that it may have are declared when it is not known
    /// which one is right (<see cref="NamesOfAbandoned"/>).
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <param name="abandoned">What the construct declares, or <see langword="null"/> for nothing.</param>
    /// <param name="function">
    /// The function that the construct is in, or <see langword="null"/> at the top level. In an accessor,
    /// <c>field</c> cannot be declared, so an assignment to it is not one to a <c>let</c>.
    /// </param>
    /// <returns>The first declared symbol, or <see langword="null"/> when nothing was declared.</returns>
    private VariableSymbol? DeclareAbandoned(Scope scope, AbandonedDeclaration? abandoned, FunctionSymbol? function = null)
    {
        if (abandoned is not { IsType: false } declaration)
            return null;

        VariableSymbol? first = null;
        foreach (var name in NamesOfAbandoned(declaration, scope))
        {
            if (declaration.Keyword == TokenKind.FuncKeyword)
                scope.AddFailedFunction(name);

            var isFieldInAccessor = function is AccessorSymbol && name is FieldName;
            var variable = new VariableSymbol(name, TypeSymbol.Error, isMutable: declaration.IsAssignable || isFieldInAccessor);
            if (scope.TryDeclareValue(variable))
                first ??= variable;
        }

        return first;
    }

    /// <summary>
    /// Gets the names that <paramref name="abandoned"/> may declare in <paramref name="scope"/>, without
    /// those that are only types.
    /// </summary>
    private IEnumerable<string> NamesOfAbandoned(AbandonedDeclaration abandoned, Scope scope)
        => abandoned.NamesUnless(name => LookUpType(name, scope) is not null);

    /// <summary>
    /// Binds an expression whose value is used and takes its own type.
    /// </summary>
    private BoundExpression BindExpression(Expression syntax, BindingContext context)
        => BindExpression(syntax, context, ExpressionUse.Value);

    /// <summary>
    /// Binds an expression used as <paramref name="use"/> says. A conditional or <c>??</c> with a
    /// value takes the expected type when it can (see <c>UnifyBranches</c>); anything else
    /// keeps its own type, for the caller to convert.
    /// </summary>
    private BoundExpression BindExpression(Expression syntax, BindingContext context, ExpressionUse use)
        => Settle(BindFlexible(syntax, context, use));

    /// <summary>
    /// Binds an expression without settling its type, so the literals a conditional's
    /// branches end in can still adapt to the type its use settles.
    /// </summary>
    private FlexibleValue BindFlexible(Expression syntax, BindingContext context, ExpressionUse use)
    {
        _nestingDepth++;

        // In a trial, the call or member may have been one of another type.
        var mayBeMissing = syntax is CallExpression or MemberAccessExpression;
        if (mayBeMissing)
        {
            _knownCalls.Remove(syntax);
            _mistakenNullTests.Remove(syntax);
            _conditionOutcomes.Remove(syntax);
        }

        var count = _diagnostics.Count;
        var value = syntax switch
        {
            // What parentheses hold is a value, even in an expression statement.
            ParenthesizedExpression parenthesized => BindFlexible(parenthesized.Expression, context, use with { IsValueUsed = true }),
            IfExpression ifExpression => BindIf(ifExpression, context, use),
            TernaryExpression ternary => BindTernary(ternary, context, use),
            WhenExpression whenExpression => BindWhen(whenExpression, context, use),
            TryExpression attempt => BindTry(attempt, context, use),
            BinaryExpression { Operator.Kind: BinaryOperatorKind.NullCoalescing } coalesce => BindCoalesce(coalesce, context, use),
            _ => new SettledValue(BindSettledExpression(syntax, context, use)),
        };
        if (mayBeMissing && value.Type == TypeSymbol.Error && IsReportedAsMissing(syntax, count))
            _mistakenNullTests.Add(syntax);
        if (_isInOperandAsStatement && value.Type != TypeSymbol.Error)
            _typesInOperand[syntax] = [value.Type];
        RecordEnd(syntax, value.Type, context);
        if (value is SettledValue { Expression: var read })
            RecordRead(syntax, read, context);

        // Where the code around a jump is rejected, the jump still ends the path, and may leave a loop.
        if (value is SettledValue { Expression: (BoundReturnExpression or BoundThrowExpression or BoundBreakExpression or BoundContinueExpression
                or BoundCallExpression { NeverReturns: true } or BoundErrorExpression { Kind: BoundErrorKind.AbandonedStatement }) and var jump })
            _conditionals[syntax] = jump;
        _nestingDepth--;
        return value;
    }

    /// <summary>
    /// Binds an expression that is no conditional or <c>??</c>, whose type is settled as it is bound.
    /// </summary>
    private BoundExpression BindSettledExpression(Expression syntax, BindingContext context, ExpressionUse use) => syntax switch
    {
        LiteralExpression literal => BindLiteralExpression(literal, context),
        InterpolatedStringExpression template => BindStringTemplate(template, context),
        IdentifierExpression identifier => BindName(identifier, context),
        SelfExpression self => SmartCast(self, BindSelfExpression(self, context), context),
        ImplicitMemberExpression member => BindImplicitMember(member, call: null, context, use),
        CallExpression { Callee: ImplicitMemberExpression member } call => BindImplicitMember(member, call, context, use),
        CallExpression call => BindCallExpression(call, context),
        MemberAccessExpression { IsSafeNavigation: true } member => BindSafeRead(member, context),
        MemberAccessExpression member => BindMemberAccessExpression(member, context),
        IndexExpression { IsSafeNavigation: true } index => BindSafeSubscript(index, context),
        IndexExpression index => BindIndexExpression(index, context),
        UnaryExpression unary => BindUnaryExpression(unary, context, use),
        BinaryExpression binary => BindBinaryExpression(binary, context, use),
        ReturnExpression returnExpression => BindReturnExpression(returnExpression, context),
        ThrowExpression thrown => BindThrow(thrown, context),
        BreakExpression breakExpression => BindBreakExpression(breakExpression, context),
        ContinueExpression continueExpression => BindContinueExpression(continueExpression, context),
        RangeExpression range => BindRangeValue(range),
        IsExpression test => BindIsExpression(test, context),
        AsExpression cast => BindAsExpression(cast, context),
        SuperExpression super => BindSuperExpression(super, context, isMemberUsed: false),
        // The parser already reported the error.
        ErrorExpression => new BoundErrorExpression(syntax, BoundErrorKind.UnknownCondition),
        _ => BindUnsupportedExpression(syntax)
    };

    private BoundExpression BindUnsupportedExpression(Expression syntax)
    {
        // Without this diagnostic, the emitter would happily produce IL for the
        // BoundErrorExpression and the resulting assembly would fail CLR
        // verification at runtime. Reporting here turns it into a clean compile
        // error until the binder grows real support for the expression kind.
        _diagnostics.Report(DiagnosticDescriptors.Binder.UnsupportedExpression, syntax.Span, Capitalize(syntax.DescriptionWithArticle));
        return new BoundErrorExpression(syntax);
    }

    private BoundExpression BindLiteralExpression(LiteralExpression syntax, BindingContext context)
    {
        switch (syntax.Kind)
        {
            case LiteralKind.Integer when syntax.Value is int intValue:
                return UnsuffixedIntegerLiteral(syntax, intValue);

            case LiteralKind.Integer when syntax.Value is long longValue:
                return UnsuffixedIntegerLiteral(syntax, longValue);

            case LiteralKind.Long when syntax.Value is long longValue:
                return new BoundLiteralExpression(syntax, ConstantValue.Create(longValue));

            case LiteralKind.Integer or LiteralKind.Long when syntax.Value is ulong tooLarge:
                // Integer literals are signed; only `-9223372036854775808` (folded in
                // BindUnaryExpression) may have a magnitude above Long.MaxValue.
                _diagnostics.Report(DiagnosticDescriptors.Binder.IntegerLiteralOutOfRange, syntax.Span, tooLarge, TypeSymbol.Long.Name);
                return new BoundErrorExpression(syntax);

            case LiteralKind.Float when syntax.Value is float floatValue:
                return new BoundLiteralExpression(syntax, ConstantValue.Create(floatValue));

            case LiteralKind.Double when syntax.Value is double doubleValue:
                return new BoundLiteralExpression(syntax, ConstantValue.Create(doubleValue));

            case LiteralKind.Character when syntax.Value is char charValue:
                return new BoundLiteralExpression(syntax, ConstantValue.Create(charValue));

            case LiteralKind.String or LiteralKind.RawString when syntax.Value is string stringValue:
                return new BoundLiteralExpression(syntax, ConstantValue.Create(stringValue));

            case LiteralKind.True or LiteralKind.False:
                var isTrue = syntax.Kind == LiteralKind.True;
                RecordLiteral(syntax, isTrue, context);
                return new BoundLiteralExpression(syntax, ConstantValue.Create(isTrue));

            case LiteralKind.Null:
                return new BoundTypedConstantExpression(syntax, value: null, TypeSymbol.Null);

            default:
                throw new UnreachableException($"Literal kind {syntax.Kind} holds a value of type '{syntax.Value?.GetType().Name ?? "null"}'.");
        }
    }

    private BoundExpression BindUnaryExpression(UnaryExpression syntax, BindingContext context, ExpressionUse use)
    {
        if (syntax.Kind is UnaryOperatorKind.PrefixIncrement or UnaryOperatorKind.PostfixIncrement
            or UnaryOperatorKind.PrefixDecrement or UnaryOperatorKind.PostfixDecrement)
        {
            return BindIncrementExpression(syntax, context, use);
        }

        if (syntax.Kind == UnaryOperatorKind.NotNull)
            return BindNotNull(syntax, context);

        if (syntax.Kind is not (UnaryOperatorKind.Plus or UnaryOperatorKind.Minus or UnaryOperatorKind.Not))
        {
            ReportUnsupported(syntax.Span, $"The '{UnaryOperatorTable.ByKind[syntax.Kind].Spelling}' operator");
            return new BoundErrorExpression(syntax);
        }

        // Long.MinValue's magnitude does not fit in a Long, so it can only be written negated.
        if (syntax.Kind == UnaryOperatorKind.Minus &&
            syntax.Operand is LiteralExpression { Value: ulong magnitude } minLiteral &&
            magnitude == 1UL << 63)
        {
            return minLiteral.Kind == LiteralKind.Integer
                ? UnsuffixedIntegerLiteral(syntax, long.MinValue)
                : new BoundLiteralExpression(syntax, ConstantValue.Create(long.MinValue));
        }

        var around = _negated;
        // The operand of a second '!' is not negated.
        _negated = syntax.Kind == UnaryOperatorKind.Not && syntax != around ? WithoutParentheses(syntax.Operand) : null;
        var operand = BindExpression(syntax.Operand, context, syntax.Kind == UnaryOperatorKind.Not ? ExpressionUse.Condition : ExpressionUse.Value);
        _negated = around;
        if (syntax.Kind == UnaryOperatorKind.Not)
        {
            RecordRejectedCondition(syntax.Operand, operand, context);
            RecordNegation(syntax, syntax.Operand);
        }

        if (operand.Type == TypeSymbol.Error || !CheckHasOwnType(operand))
            return new BoundErrorExpression(syntax);

        // A negated numeric literal is itself a literal, so `-2147483648` is an Int
        // and `let b: Int8 = -128` fits.
        if (syntax.Kind == UnaryOperatorKind.Minus && operand is BoundLiteralExpression literal)
        {
            var constant = literal.Value;
            switch (constant.Type)
            {
                case SpecialType.Int or SpecialType.Long when constant.Int64Value != long.MinValue:
                    var negated = -constant.Int64Value;
                    return literal.AdaptsToTargetType
                        ? UnsuffixedIntegerLiteral(syntax, negated)
                        : new BoundLiteralExpression(syntax, ConstantValue.Create(negated));
                case SpecialType.Float or SpecialType.Double:
                    return new BoundLiteralExpression(syntax, constant.Negate());
            }
        }

        if (OperatorTable.ApplyUnary(syntax, syntax.Kind, operand) is { } unary)
            return unary;

        var count = _diagnostics.Count;
        ReportUnaryOperator(syntax.Kind, syntax.OperatorTokens[0].Span, operand.Type, NotesOnNull((operand, operand.Type.Name)),
            syntax.Kind == UnaryOperatorKind.Not ? NotesOnNullTest(operand, isTestForNull: syntax != around) : []);
        if (OperatorTable.LookupUnary(syntax.Kind, operand.Type.NonNullable) is not null)
            MarkCausedByNull(count, operand);
        NoteUnusedTest(count, operand, value => OperatorTable.ApplyUnary(syntax, syntax.Kind, value) is not null);
        return new BoundErrorExpression(syntax);
    }

    private BoundExpression BindBinaryExpression(BinaryExpression syntax, BindingContext context, ExpressionUse use)
    {
        var kind = syntax.Operator.Kind;
        var count = _diagnostics.Count;
        var around = _negated;
        if (FindComparedWithBool(syntax) is var (compared, isNegated))
            _negated = isNegated != (syntax == around) ? compared : null;
        var (left, right) = kind switch
        {
            BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals => BindComparedOperands(syntax, context),
            BinaryOperatorKind.And or BinaryOperatorKind.Or => BindLogicalOperands(syntax, context, use),
            _ => BindOperands(syntax, context),
        };
        _negated = around;
        if (IsEquality(kind))
        {
            RecordComparison(syntax, left, right, count, context);
            if (left.Type == TypeSymbol.Null)
                right = ComparedWithNull(kind, syntax.Span, right);
            else if (right.Type == TypeSymbol.Null)
                left = ComparedWithNull(kind, syntax.Span, left);
        }

        count = _diagnostics.Count;
        var binary = BindBinaryOperator(syntax, kind, syntax.Operator.Span, BinaryOperatorTable.ByKind[kind].Spelling, left, right, context);
        if (binary.Type == TypeSymbol.Error && IsEquality(kind))
            ForgetUnusedTest(syntax, context);
        if (binary.Type == TypeSymbol.Error && kind is BinaryOperatorKind.And or BinaryOperatorKind.Or)
            NoteNullTests(count, syntax, left, right, use);

        return binary;
    }

    /// <summary>
    /// Finds the operand of <paramref name="syntax"/> that it compares with <c>true</c> or <c>false</c>, and gets whether the comparison
    /// negates it, as <c>a == false</c> and <c>a != true</c> do, or returns <see langword="null"/> if it does not compare one with these.
    /// </summary>
    private static (Expression Compared, bool IsNegated)? FindComparedWithBool(BinaryExpression syntax)
    {
        if (syntax.Operator.Kind is not (BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals))
            return null;

        var (left, right) = (WithoutParentheses(syntax.Left), WithoutParentheses(syntax.Right));
        return (left, right) switch
        {
            (_, LiteralExpression { Value: bool value }) => (left, IsNegatedBy(value)),
            (LiteralExpression { Value: bool value }, _) => (right, IsNegatedBy(value)),
            _ => null,
        };

        bool IsNegatedBy(bool value) => value == (syntax.Operator.Kind == BinaryOperatorKind.NotEquals);
    }

    /// <summary>
    /// Binds the operands of an operator that always evaluates both. If the left one may be null, any but an equality is an error, and the
    /// right one is bound as if null had been ruled out.
    /// </summary>
    private (BoundExpression Left, BoundExpression Right) BindOperands(BinaryExpression syntax, BindingContext context)
    {
        var left = BindExpression(syntax.Left, context);
        var isRejected = !IsEquality(syntax.Operator.Kind) && (left.Type is NullableTypeSymbol || left.Type == TypeSymbol.Error);
        return (left, BindExpression(syntax.Right, isRejected ? AfterPresent(syntax.Left, context) : After(syntax.Left, context)));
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
        BoundExpression right,
        BindingContext context)
    {
        var count = _diagnostics.Count;
        var binary = BindBinaryOperatorCore(syntax, kind, operatorSpan, spelling, left, right, context);
        if (binary.Type == TypeSymbol.Error)
        {
            // The other operand can have the same problem, which has a note of its own.
            var (otherLeft, otherRight) = (OperatorTable.WithoutNull(AsIfSmartCast(left)), OperatorTable.WithoutNull(AsIfSmartCast(right)));
            NoteUnusedTest(count, left, value => BindBinaryOperatorCore(syntax, kind, operatorSpan, spelling, value, otherRight, context).Type != TypeSymbol.Error);
            NoteUnusedTest(count, right, value => BindBinaryOperatorCore(syntax, kind, operatorSpan, spelling, otherLeft, value, context).Type != TypeSymbol.Error);
        }

        return binary;
    }

    /// <summary>
    /// Does what <see cref="BindBinaryOperator"/> does, without the notes of <see cref="UnusedTest"/>s.
    /// </summary>
    private BoundExpression BindBinaryOperatorCore(
        SyntaxNode syntax,
        BinaryOperatorKind kind,
        Text.TextSpan operatorSpan,
        string spelling,
        BoundExpression left,
        BoundExpression right,
        BindingContext context)
    {
        // Error operands were already reported; Unit operands are reported here.
        if (left.Type == TypeSymbol.Error || right.Type == TypeSymbol.Error)
            return new BoundErrorExpression(syntax);
        if (!CheckHasValue(left) | !CheckHasValue(right) || !CheckNullableOperands(kind, operatorSpan, left, right))
            return new BoundErrorExpression(syntax);

        var (binary, whyNoCommonType) = IsEquality(kind)
            ? OperatorTable.ApplyAnyEquality(syntax, kind, left, right, _core)
            : OperatorTable.ApplyBinary(syntax, kind, left, right);
        if ((binary ?? (IsEquality(kind) ? CompareOtherTypes() : null)) is { } found)
            return found;

        if (IsEquality(kind))
        {
            var (leftType, rightType) = (left.Type.NonNullable, right.Type.NonNullable);

            // Because of a header that has been reported, one may be a supertype of the other, which '==' needs, or one object
            // may have both types, which is enough for '==='.
            if (kind is BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals
                ? MayDeriveFrom(leftType, rightType) || MayDeriveFrom(rightType, leftType)
                : !leftType.IsValueType && !rightType.IsValueType && MayBeOneObject(leftType, rightType))
            {
                return new BoundErrorExpression(syntax);
            }

            if (ReportUnknownEquality(kind, operatorSpan, spelling, leftType, rightType))
                return new BoundErrorExpression(syntax);
        }
        else if (kind is not (BinaryOperatorKind.And or BinaryOperatorKind.Or) && (MayHaveOperators(left.Type) || MayHaveOperators(right.Type))
            || ReportDotNetOperator(kind, operatorSpan, left, right, isAssignment: syntax is AssignmentStatement))
        {
            return new BoundErrorExpression(syntax);
        }

        if (IsArithmeticOnNativeIntegers(kind, left.Type, right.Type))
        {
            ReportUnsupported(operatorSpan, NativeIntegerOperator);
        }
        else if (whyNoCommonType is not null)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.OperandsRequireExplicitConversion, operatorSpan,
                spelling, left.Type.Name, right.Type.Name, whyNoCommonType, AdviceOnOperands(syntax, left, right));
        }
        else
        {
            var (leftName, rightName) = TypeNames.Of(left.Type, right.Type);
            var operands = OperandsThatMustNotBeNull(syntax, kind, (left, leftName), (right, rightName));
            var notes = NotesOnNull(operands);
            var count = _diagnostics.Count;
            // The first note is the one of the left operand.
            if (syntax is AssignmentStatement assignment && left.Type is NullableTypeSymbol && !notes.IsEmpty)
                notes = notes.SetItem(0, NoteOnNullTarget(assignment, kind, left, leftName, right));
            if (notes.IsEmpty)
                notes = [.. NotesOnNullAndConversion(syntax, kind, operatorSpan, (left, leftName), (right, rightName)), .. NotesOnCharOperands(syntax, kind, left, right, context)];
            _diagnostics.Report(DiagnosticDescriptors.Binder.UndefinedBinaryOperator, operatorSpan, notes, spelling, leftName, rightName);
            if (operands.Length > 0)
                MarkCausedByNull(count, operands.Select(static operand => operand.Value));
        }

        return new BoundErrorExpression(syntax);

        // A smart-cast value can equal one of any type that has nothing to do with the one it is used as. What that derives
        // from does not count: a value that is known to be an 'Int' is never equal to a 'String'.
        BoundBinaryExpression? CompareOtherTypes()
            => AsEachCompared(left)
                .SelectMany(_ => AsEachCompared(right), (first, second) => OperatorTable.ApplyAnyEquality(syntax, kind, first, second, _core).Expression)
                .FirstOrDefault(static comparison => comparison is not null);

        // A test for a struct does not change which object the value is.
        IEnumerable<BoundExpression> AsEachCompared(BoundExpression value)
            => OperatorTable.IsReferenceEquality(kind) && TypesOfObject(value) is { IsEmpty: false } types
                ? types.Select(type => new BoundConversionExpression(value, value.Type is NullableTypeSymbol ? MadeNullable(type) : type, value.Syntax))
                : AsEachUnrelatedType(value);
    }

    internal static bool IsEquality(BinaryOperatorKind kind)
        => kind is BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals || OperatorTable.IsReferenceEquality(kind);

    /// <summary>
    /// Reports why the compiler does not know how to compare values of two types that
    /// <c>==</c>, <c>!=</c>, <c>===</c> or <c>!==</c> may be defined for: they are arrays, whose
    /// contents it cannot compare yet, or whether they are related depends on a type that is not
    /// referenced.
    /// </summary>
    /// <returns>Whether that is so; otherwise nothing is reported, and the operator is not defined.</returns>
    private bool ReportUnknownEquality(BinaryOperatorKind kind, Text.TextSpan operatorSpan, string spelling, TypeSymbol left, TypeSymbol right)
    {
        if (kind is BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals)
        {
            if (left is ArrayTypeSymbol && right is ArrayTypeSymbol && (Conversions.IsImplicit(left, right) || Conversions.IsImplicit(right, left)))
            {
                ReportUnsupported(operatorSpan, $"Comparing arrays with '{spelling}'");
                return true;
            }
        }
        else if (!OperatorTable.HasReferenceEquality(left) || !OperatorTable.HasReferenceEquality(right))
        {
            return false;
        }
        else
        {
            // Two arrays of references can be one object when their elements can be (rule 5.5.6).
            while (left is ArrayTypeSymbol { ElementType.IsValueType: false } leftArray
                && right is ArrayTypeSymbol { ElementType.IsValueType: false } rightArray)
            {
                (left, right) = (leftArray.ElementType, rightArray.ElementType);
            }
        }

        if ((_core.FindMissingSupertype(left, right) ?? _core.FindMissingSupertype(right, left)) is not { } missing)
            return false;

        ReportMissingType(operatorSpan, missing);
        return true;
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
                    parts.Add(new BoundLiteralExpression(text, ConstantValue.Create(text.Text)));
                    break;

                case InterpolatedStringInterpolation interpolation:
                    var value = BindExpression(interpolation.Expression, context);
                    context = After(interpolation.Expression, context);
                    hasErrors |= value.Type == TypeSymbol.Error || !CheckHasValue(value);
                    parts.Add(value);
                    break;
            }
        }

        return hasErrors
            ? new BoundErrorExpression(syntax)
            : new BoundStringTemplateExpression(syntax, parts);
    }

    /// <summary>
    /// Binds a name alone as a value, or reports why it is none.
    /// </summary>
    private BoundExpression BindName(IdentifierExpression syntax, BindingContext context)
    {
        var count = _diagnostics.Count;
        var value = BindIdentifierExpression(syntax, context);
        if (value.Type == TypeSymbol.Error)
            ForgetErrorsOfUnknownMember(syntax, receiver: null, count, context);
        return value;
    }

    private BoundExpression BindIdentifierExpression(IdentifierExpression syntax, BindingContext context)
    {
        var name = syntax.Name;
        var nameSpan = syntax.Identifier.Span;
        switch (LookUpValue(syntax, context))
        {
            case VariableSymbol variable:
                return SmartCast(syntax, new BoundVariableExpression(syntax, variable), context);
            // A default is computed in parameter order, so only earlier parameters hold their values.
            case ParameterSymbol parameter when context.DefaultOf is { } owner && parameter.Ordinal >= owner.Ordinal:
                // One whose type is not known may be named like that type, which the default can use.
                if (parameter.Type != TypeSymbol.Error)
                    _diagnostics.Report(DiagnosticDescriptors.Binder.DefaultRefersToLaterParameter, nameSpan, owner.Name, parameter.Name);
                return new BoundErrorExpression(syntax);
            case ParameterSymbol parameter:
                return SmartCast(syntax, new BoundParameterExpression(syntax, parameter), context);
            case PropertySymbol property:
                _ = TypeOf(property, nameSpan);
                return TryBindOwner(property, syntax, context, out var self)
                    ? BindPropertyRead(syntax, property, self, context)
                    : new BoundErrorExpression(syntax);
            case MetadataValueMember member:
                return ResolveInheritedMember(member, syntax, context) is { } inherited
                    ? BindMemberRead(syntax, nameSpan, inherited, context)
                    : new BoundErrorExpression(syntax);
            case BackingFieldSymbol { Property: var property } field:
                return TypeOf(property, nameSpan) == TypeSymbol.Error
                    ? new BoundErrorExpression(syntax)
                    : new BoundFieldExpression(syntax, field, OwnerOfField(property, syntax, context));
            // The name may be that of an object that has been reported, unless a function further in has it.
            case FunctionSymbol when LookUpType(name, context.Scope) is { IsErroneous: true, Level: var level } erroneous
                && LookupFunctionLevels(name, context).TrueForAll(functions => functions.Level.CompareTo(level) >= 0):
                _ = GetOnlyType(erroneous, nameSpan, context.Scope, context);
                return new BoundErrorExpression(syntax);
            case FunctionSymbol method when IsMethod(method):
                _diagnostics.Report(DiagnosticDescriptors.Binder.FunctionUsedAsValue, nameSpan, method.DisplayName, "method");
                return new BoundErrorExpression(syntax);
            case null or FunctionSymbol when ReportNameOfNoMember(name, nameSpan, context):
                return new BoundErrorExpression(syntax);
            case FunctionSymbol:
                _diagnostics.Report(DiagnosticDescriptors.Binder.FunctionUsedAsValue, nameSpan, name, "function");
                return new BoundErrorExpression(syntax);
            case null when FindTypeOrNamespace(name, context.Scope) is { } meaning:
                ReportNotAValue(meaning, syntax, context);
                return new BoundErrorExpression(syntax);
            default:
                ReportUndefinedName(DiagnosticDescriptors.Binder.UndefinedIdentifier, syntax, nameSpan, name, context);
                return new BoundErrorExpression(syntax);
        }
    }

    private BoundExpression BindCallExpression(CallExpression syntax, BindingContext context)
    {
        // Only the header of a constructor can call another one for the same object (rules 4.6 and 4.7.2).
        var isOfUndefinedName = IsCallOfUndefinedThisOrBase(syntax, context);
        var ofBase = FindBaseCall(syntax);
        if (!isOfUndefinedName
            && context.EnclosingType is { } around
            && (ofBase ?? (context.IsInConstructorBody ? FindDelegationInBody(syntax, around) : FindConstructorOf<SelfExpression>(syntax)?.MemberName.Span)) is { } constructor)
        {
            ReportConstructorCall(constructor, around, isOfBase: ofBase is not null, context);
            return new BoundErrorExpression(syntax);
        }

        if (syntax.Callee is MemberAccessExpression member)
            return BindCallOfMember(syntax, member, context);

        if (syntax.Callee is not IdentifierExpression identifier)
            return BindCallOfValue(syntax, context);

        var name = identifier.Name;
        var nameSpan = identifier.Identifier.Span;
        var value = LookUpValue(identifier, context);
        if (value is BackingFieldSymbol { Property: var backed } backingField)
        {
            var type = TypeOf(backed, nameSpan);
            if (type != TypeSymbol.Error)
                _diagnostics.Report(DiagnosticDescriptors.Binder.NotCallable, nameSpan, name, backingField.KindName, type.Name);
            return new BoundErrorExpression(syntax);
        }

        if (context.EnclosingType is { } enclosing && MayMeanFailedMember(enclosing, name) || context.Scope.MayMeanFailedFunction(name))
            return BindCallOfFailed(syntax, context);

        var functions = LookupFunctionLevels(name, context);
        var lookup = LookUpType(name, context.Scope);
        if (identifier.TypeArguments is not null && ReportTypeArguments(identifier, functions, lookup))
            return new BoundErrorExpression(syntax);

        // A type that the call cannot create says nothing where a method that is not known may be meant.
        var mayMeanUnknown = MayCallUnknownMethod(name, context);
        if (mayMeanUnknown && lookup is { IsErroneous: false } && !(lookup is { Types: [var only] } && CanCreate(only, syntax.Arguments.Count)))
            lookup = null;

        // Where the constructors of the type are not known, a call that no function further in accepts may be one of them.
        var furtherIn = lookup is { } unknown && (unknown.IsErroneous || MayHaveOtherConstructors(unknown))
            ? functions.FindAll(level => level.Level.CompareTo(unknown.Level) < 0)
            : functions;
        if (functions.Count > 0 || mayMeanUnknown)
        {
            var candidates = lookup is { } sameName ? CandidatesOf(furtherIn, sameName, context.Scope) : SplitCandidates(functions.Select(static level => level.Functions));
            if (context.EnclosingType is { } type)
            {
                var site = new UseSite(context.Scope, type);
                var calledOn = NamedTypeOf(type);
                candidates = candidates with
                {
                    InheritedDefaults = FindInheritedDefaults(calledOn, name, site),
                    CalledOn = calledOn,
                    InterfaceMembers = [.. EffectiveMembersOf(type, name, isSuper: false, site).OfType<FunctionSymbol>()],
                };
            }

            var call = BindCallOfCandidates(syntax, nameSpan, candidates with { MayMissInherited = mayMeanUnknown }, receiver: null, context);
            return OrUnknownEnd(call, () => functions.SelectMany(static level => level.Functions));
        }

        if (lookup is { } types && (value is null || types.IsErroneous || types.Types.Any(type => CanCreate(type, syntax.Arguments.Count))))
        {
            return GetOnlyType(types, nameSpan, context.Scope, context) is { } type
                ? BindConstructorCall(syntax, nameSpan, type, context)
                : BindCallOfFailed(syntax, context);
        }

        // Nothing that can be called has the name. A variable, parameter or property of it cannot
        // be called; one whose type failed to bind has already been reported.
        switch (value)
        {
            case VariableSymbol variable when SmartCastType(new(variable), variable.Type, context) is var type && type != TypeSymbol.Error:
                _diagnostics.Report(DiagnosticDescriptors.Binder.NotCallable, nameSpan, name, "variable", type.Name);
                break;
            case VariableSymbol:
                return BindCallOfFailed(syntax, context);
            case ParameterSymbol parameter when SmartCastType(new(parameter), parameter.Type, context) is var type && type != TypeSymbol.Error:
                _diagnostics.Report(DiagnosticDescriptors.Binder.NotCallable, nameSpan, name, "parameter", type.Name);
                break;
            case PropertySymbol property when TypeOf(property, nameSpan) is var declared && SmartCastType(new(property, property.IsStatic ? null : StableValue.Self), declared, context) is var type && type != TypeSymbol.Error:
                _diagnostics.Report(DiagnosticDescriptors.Binder.NotCallable, nameSpan, name, property.KindName, type.Name);
                break;
            case MetadataValueMember inherited when ResolveInheritedMember(inherited, identifier, context) is not null:
                _diagnostics.Report(DiagnosticDescriptors.Binder.NotCallable, nameSpan, name, inherited.KindName, inherited.Type.Name);
                break;
            case ParameterSymbol or ValueMemberSymbol:
                break;
            case null when ReportNameOfNoMember(name, nameSpan, context):
                break;
            case null when HasNamespace(name):
                _diagnostics.Report(DiagnosticDescriptors.Binder.NamespaceUsedAsValue, nameSpan, name);
                break;
            default:
                ReportUndefinedName(DiagnosticDescriptors.Binder.UndefinedFunction, identifier, nameSpan, name, context);
                break;
        }

        // It may name a method of a base class that cannot be used here.
        return OrUnknownEnd(new BoundErrorExpression(syntax), () => context.EnclosingType is { } type ? MethodsNamed(NamedTypeOf(type), name, context.Scope) : []);
    }

    /// <summary>
    /// Returns <paramref name="call"/>, or if it was rejected and one of the functions of its name, which <paramref name="functions"/>
    /// gets, never returns, an error after which it is not known whether the path goes on.
    /// </summary>
    private static BoundExpression OrUnknownEnd(BoundExpression call, Func<IEnumerable<FunctionSymbol>> functions)
        => call is BoundErrorExpression && functions().Any(static function => function.IsReturnTypeKnown && function.ReturnType == TypeSymbol.Nothing)
            ? new BoundErrorExpression(call.Syntax, BoundErrorKind.AbandonedStatement)
            : call;

    /// <summary>
    /// Binds a call that means, or may mean, a function, type, variable or member whose declaration has been reported.
    /// What it takes is not known, so only the errors that the arguments have whatever it takes are reported.
    /// </summary>
    private BoundErrorExpression BindCallOfFailed(CallExpression syntax, BindingContext context)
    {
        BindArgumentsOfFailed(syntax.Arguments, context);
        return new BoundErrorExpression(syntax);
    }

    private void BindArgumentsOfFailed(SeparatedList<Argument> arguments, BindingContext context)
    {
        _ = BindInOrder(arguments, context, (argument, _, afterOthers) => BindArgument(argument, ExpressionUse.Misplaced with { AllowsMixedBranches = true }, afterOthers));
    }

    /// <summary>
    /// Binds a call to the function it refers to among <paramref name="candidates"/>, or reports
    /// why it refers to none.
    /// </summary>
    /// <param name="syntax">The call.</param>
    /// <param name="name">Where the call names the function.</param>
    /// <param name="candidates">
    /// The candidates. There may be none if no program can use the .NET methods of the name, or if the call may be one
    /// that is not known.
    /// </param>
    /// <param name="receiver">The value the function is called on, or <see langword="null"/> if there is none.</param>
    /// <param name="context">The context at the call.</param>
    /// <param name="typeOrValue">What is before the dot if the function that is chosen decides whether it is a type or a value.</param>
    private BoundExpression BindCallOfCandidates(
        CallExpression syntax,
        TextSpan name,
        Candidates candidates,
        BoundExpression? receiver,
        BindingContext context,
        ValueOrTypeMeaning? typeOrValue = null)
    {
        if (syntax.TrailingLambda is not null)
        {
            ReportUnsupported(syntax.TrailingLambda.Span, "A trailing lambda");
            return new BoundErrorExpression(syntax);
        }

        var list = ArgumentList.Of(syntax, name);
        if (BindArguments(list, candidates, context) is not { } call)
        {
            RecordFailure(syntax, candidates);
            if (_isInOperandAsStatement)
                _typesInOperand[syntax] = candidates.Levels.SelectMany(static level => level).Where(static function => function.IsReturnTypeKnown).Select(static function => function.ReturnType);
            return new BoundErrorExpression(syntax);
        }

        receiver = call.Receiver ?? receiver;
        // To choose may have inferred a type that is not known.
        if (candidates.CalledOn is { } calledOn && MayMeanFailedMember(calledOn, call.Function.Name))
            return new BoundErrorExpression(syntax);
        if (typeOrValue is not null)
        {
            if (IsStatic(call.Function))
                UseType(typeOrValue.Type, typeOrValue.Syntax.Span);
            else if (ReadValue(typeOrValue.Syntax, context) is { Value: var value })
                receiver = value;
            else
                return new BoundErrorExpression(syntax);
        }

        if (call.Function is NumericConversion && receiver is not null && !CheckLiteralFits(receiver, call.Function.ReturnType))
            return new BoundErrorExpression(syntax);

        var hiddenOverride = receiver is BoundSelfExpression { SuperType: not null } super
            ? FindHiddenOverride(call.Function, super, UseSite.Of(receiver, context.Scope))
            : null;
        if (!CheckMethodOfSuper(call.Function, hiddenOverride, receiver, name))
            return new BoundErrorExpression(syntax);

        // The one that is meant, and so the type of the call, is not known.
        if ((receiver?.Type ?? context.EnclosingType) is DeclaredTypeSymbol user && IsInConflict(user, call.Function))
            return new BoundErrorExpression(syntax);

        if (IsInstanceMethod(call.Function))
        {
            // A method called by its name alone runs on the object or struct that the code around it is in.
            receiver ??= BindSelfExpression(syntax.Callee, context, usedByName: call.Function);
            receiver = OnObject(call.Function, receiver);
            if (receiver is BoundErrorExpression
                || call.Function.IsMutating
                && !CheckCanChange(DiagnosticDescriptors.Binder.CannotCallMutatingMethod, name, call.Function.DisplayName, syntax, receiver, context)
                || !CheckDefaultOnStruct(call.Function, receiver, name, context))
            {
                return new BoundErrorExpression(syntax);
            }
        }

        var bound = new BoundCallExpression(syntax, call.Function, call.Arguments, call.ParameterForArgument, receiver)
        {
            InheritedDefaults = call.InheritedDefaults,
            HiddenOverride = hiddenOverride as MethodSymbol,
            ProvedParameters = FindProvedParameters(syntax, context),
        };
        if (!CheckChangedProperties(bound))
            return new BoundErrorExpression(syntax);

        ReportUsageNotices(call.Function, name);
        return bound;
    }

    /// <summary>
    /// Checks that the types show which of the properties that <paramref name="call"/> changes structs in are one, or reports
    /// the first that may be the same as one before it.
    /// </summary>
    private bool CheckChangedProperties(BoundCallExpression call)
    {
        if (PropertyCopies.FindUndecidedReads(call, _core) is not var (earlier, later))
            return true;

        var name = PropertyCopies.NameOf(later);
        if (earlier.IsSuperCall != later.IsSuperCall)
        {
            ReportUnsupported(later.Syntax.Span, $"Changing property '{name}' both with and without 'super' in one call");
        }
        else
        {
            var (first, second) = TypeNames.Of(earlier.Receiver!.Type, later.Receiver!.Type);
            ReportUnsupported(later.Syntax.Span, $"Changing property '{name}' through both '{first}' and '{second}' in one call");
        }

        return false;
    }

    /// <summary>
    /// Chooses the function that <paramref name="list"/> is for among <paramref name="candidates"/>,
    /// and converts the arguments to the types of its parameters. A .NET function also gets the
    /// default of each argument that is left out. If the declaration of any candidate has an error, the call may mean that
    /// one, or fit another one or none only because of the error. The same is so if the type that the call is made on has a
    /// candidate that cannot implement a method of its interfaces. Only errors in the arguments are reported then.
    /// </summary>
    /// <param name="list">The arguments of a call or a subscript.</param>
    /// <param name="candidates">
    /// The candidates. There may be none if no program can use the .NET methods of the name, or if the call may be one
    /// that is not known.
    /// </param>
    /// <param name="context">The context at the call.</param>
    /// <returns>The function and its arguments, or <see langword="null"/> after reporting why there are none.</returns>
    private ChosenCall? BindArguments(ArgumentList list, Candidates candidates, BindingContext context)
    {
        var name = list.Name;
        if (candidates.Levels.Any(level => level.Any(HasErrorInDeclaration))
            || candidates is { CalledOn: { } calledOn, Levels: [[var first, ..], ..] } && HasUnfittingMember(calledOn, first.Name))
        {
            BindArgumentsOfFailed(list.Arguments, context);
            return null;
        }

        var (boundArguments, resolution) = BindArgumentsAndResolveOverload(list.Arguments, candidates, context);
        candidates = resolution.On?.Candidates ?? candidates;
        if (candidates.UnresolvedType is { } types && RefersToAType(resolution, types))
        {
            _ = GetOnlyType(types, name, context.Scope, context);
            return null;
        }

        if (MayReferToUnknownFunction(resolution, candidates))
        {
            CheckArgumentsHaveValues();
            return null;
        }

        if (resolution.DependsOnUnknownTypes)
            return null;

        if (resolution.Function is not { } function)
        {
            // An argument without a value fits no overload, and says why better than the
            // call's own error, which is reported only when something else fails too.
            if (resolution.Best.IsEmpty)
                CheckArgumentsHaveValues();

            if (resolution.Unusable is { Obstacle: { } obstacle } blocked)
                ReportObstacle(name, blocked.DeclaringType, blocked.MemberName, obstacle);
            else if (resolution.Hider is { } hider)
            {
                ReportWrongKind(hider.Name, name, NamedTypeOf(OwnerOf(hider)), isStatic: !IsStatic(hider), context);
            }
            else if (!resolution.FollowsFromErrors)
            {
                var count = _diagnostics.Count;
                ReportOverloadResolutionFailure(name, candidates, resolution, context.Scope);
                if (resolution.Best.IsEmpty)
                    NoteNullArguments(count, list.Arguments, boundArguments, candidates);
                NoteUnusedTestsOfArguments(count, list.Arguments, boundArguments, candidates);
            }

            return null;
        }

        // The call's type is the callee's return type, so a callee that depends on its
        // caller's inferred return type is a cycle even when the call fails below.
        if (list.Syntax is CallExpression call && function.IsReturnTypeInferred)
            RecordInferenceUse(call.Span, function);
        _ = function.ReturnType;
        ReportHeldInferenceDiagnostics(function);

        var defaults = resolution.Defaults;
        var namedBy = resolution.NamedBy ?? function;
        if (MapArguments(list, namedBy, defaults ?? function) is not { } mapping)
            return null;

        var argumentsOk = true;
        List<TestedArgument> testedArguments = [];
        for (var i = 0; i < boundArguments.Count; i++)
        {
            var parameter = function.Parameters[mapping.ParameterForArgument[i]];
            var argument = list.Arguments[i];
            if (parameter.NotNullAfter != CallResults.None && !IsNullLiteral(argument.Expression))
                testedArguments.Add(new(argument.Expression, boundArguments[i], mapping.ParameterForArgument[i], parameter.NotNullAfter));
            if (argument.Ampersand is { } ampersand)
            {
                boundArguments[i] = BindReferenceArgument(argument, ampersand, boundArguments[i], parameter, function, namedBy, context);
            }
            else if (function.Intrinsic == Intrinsic.Print)
            {
                // The argument is not converted to Any, so that a number is not boxed for its text.
                argumentsOk &= CheckHasValue(boundArguments[i]);
                continue;
            }
            else
            {
                boundArguments[i] = BindArgumentConversion(parameter, function, namedBy, boundArguments[i], argument.Expression, context);
            }

            argumentsOk &= boundArguments[i].Type != TypeSymbol.Error;
        }

        // Another function may be the one that is meant, so the result has an unknown type.
        if (!argumentsOk)
            return null;

        // A subscript is no call.
        if (testedArguments.Count > 0 && list.Syntax is not IndexExpression)
            _testedArguments[list.Syntax] = testedArguments;

        // Whether the function implements the method with the default values can depend on a type that is not known yet.
        // The binding that keeps a trial's result chooses again, so a trial assumes nothing.
        if (defaults is not null && _trialDepth == 0 && _beingInferred.Count > 0 && candidates.CalledOn is { } type && candidates.FindInheritedDefaults(function) == defaults)
            _assumedDefaults.AddRange(function.Parameters.Where(parameter => mapping.ArgumentForParameter[parameter.Ordinal] < 0).Select(omitted => (list.Close.Span, function, omitted, defaults, type)));

        return (defaults ?? (function as MethodSymbol)?.DefaultsDeclaration ?? function) is MetadataFunction dotNet
            ? OnChosenType(AddOmittedArguments(list, function, dotNet, boundArguments, mapping, context))
            : OnChosenType(new(function, boundArguments, mapping.ParameterForArgument) { InheritedDefaults = defaults as MethodSymbol });

        ChosenCall? OnChosenType(ChosenCall? chosen) => resolution.On is var (receiver, _) && chosen is not null ? chosen with { Receiver = receiver } : chosen;

        // One without a value fits no function, known or not.
        void CheckArgumentsHaveValues()
        {
            foreach (var argument in boundArguments)
            {
                if (argument.Type == TypeSymbol.Unit)
                    CheckHasValue(argument);
            }
        }
    }

    /// <summary>
    /// Gets whether a call, which the functions and the constructors of its name were candidates
    /// for, is not one of a function: it refers to a constructor, or no candidate accepts it.
    /// When the import of <paramref name="type"/> failed, its constructors are not known, so a
    /// call that no function accepts is one of the type whatever the reason.
    /// </summary>
    private static bool RefersToAType(OverloadResolution resolution, TypeLookup type)
        => (resolution.Function ?? resolution.Best.FirstOrDefault()) is { } function
            ? !resolution.IsApplicable || IsConstructor(function)
            : type.IsErroneous || !resolution.FollowsFromErrors;

    /// <summary>
    /// Gets whether a call may be one of a function that is not known, because the base type of a class, or a
    /// constructor, has been reported, and that function may have what accepts the arguments. Functions that
    /// a call is ambiguous between are further in than a constructor, unless they include one.
    /// </summary>
    private static bool MayReferToUnknownFunction(OverloadResolution resolution, Candidates candidates)
        => resolution is { Function: null } or { IsApplicable: false }
            && (candidates.MayMissInherited
                || candidates.MayMissConstructors && (!resolution.IsApplicable || resolution.Best.IsEmpty || resolution.Best.Any(IsConstructor)));

    /// <summary>
    /// Reports what <paramref name="function"/>, called by the name at <paramref name="name"/>,
    /// tells a program that uses it. A constructor is called by the name of its type, which
    /// therefore is used too.
    /// </summary>
    private void ReportUsageNotices(FunctionSymbol function, TextSpan name)
    {
        switch (function)
        {
            case MetadataMethod { IsConstructor: true } constructor:
                ReportUsageNotices(constructor.DeclaringType.UsageNotices.Union(constructor.UsageNotices), name, constructor.DisplayName);
                break;
            case MetadataMethod method:
                ReportUsageNotices(method.UsageNotices, name, method.Name);
                break;
            case ZeroValueConstructor { ReturnType: MetadataTypeSymbol type }:
                ReportUsageNotices(type.UsageNotices, name, type.SilkName);
                break;
        }
    }

    /// <summary>
    /// Binds a call whose callee is neither a name nor a member, none of which can be called
    /// yet. A callee that could later have a function type whatever it binds to, a lambda or a
    /// function named in parentheses, is not yet supported. Any other callee, including a
    /// call's result, is bound, so errors inside it are reported, and a value of a type that
    /// cannot be called is reported as such.
    /// </summary>
    private BoundExpression BindCallOfValue(CallExpression syntax, BindingContext context)
    {
        var callee = syntax.Callee;
        var couldBeAFunction = WithoutParentheses(callee) switch
        {
            LambdaExpression => true,
            IdentifierExpression name => LookUpValue(name, context) is FunctionSymbol,
            _ => false,
        };

        if (!couldBeAFunction)
        {
            var value = BindExpression(callee, context);
            if (value.Type == TypeSymbol.Error || value.Type == TypeSymbol.Null && !CheckHasOwnType(value))
                return new BoundErrorExpression(syntax);

            if (value.Type is not FunctionTypeSymbol)
            {
                _diagnostics.Report(DiagnosticDescriptors.Binder.NotCallableValue, callee.Span, value.Type.Name);
                return new BoundErrorExpression(syntax);
            }
        }

        ReportUnsupported(callee.Span, callee switch
        {
            CallExpression => "Calling the result of a call",
            _ => $"Calling {callee.DescriptionWithArticle}",
        });
        return new BoundErrorExpression(syntax);
    }

    /// <summary>
    /// Matches the arguments of <paramref name="list"/> to the parameters of
    /// <paramref name="function"/>, reporting each argument that does not fit. Returns
    /// the mapping when every argument fits and every parameter left without one has a
    /// default; otherwise <see langword="null"/>.
    /// </summary>
    /// <param name="list">The arguments.</param>
    /// <param name="function">The declaration of the function whose parameter names the arguments use.</param>
    /// <param name="defaults">The declaration whose default values the function has here (see <see cref="Fit"/>).</param>
    private ArgumentMapping? MapArguments(ArgumentList list, FunctionSymbol function, FunctionSymbol defaults)
    {
        var arguments = list.Arguments;
        var names = ArgumentNames(arguments);
        var mapping = ArgumentMapping.Map(function.Parameters, names, defaults.Parameters);

        // An argument that fits no parameter was usually meant for one reported missing,
        // so missing arguments are reported only when every argument fits.
        var argumentsFit = mapping.Errors.All(error => error.Kind == ArgumentMappingErrorKind.MissingArgument);

        foreach (var error in mapping.Errors)
        {
            switch (error.Kind)
            {
                case ArgumentMappingErrorKind.UnknownName:
                    var named = arguments[error.ArgumentIndex];
                    if (named.Name is { } keyword && Parser.IsKeywordTakenAsName(keyword))
                        break; // It is reported.
                    _diagnostics.Report(DiagnosticDescriptors.Binder.UnknownArgumentName, named.Name?.Span ?? named.Span,
                        function.DisplayName, names[error.ArgumentIndex] ?? "");
                    break;
                case ArgumentMappingErrorKind.ParameterAlreadyGiven:
                    _diagnostics.Report(DiagnosticDescriptors.Binder.ParameterAlreadyGiven, arguments[error.ArgumentIndex].Span,
                        function.Parameters[error.ParameterIndex].Name, function.DisplayName);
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
                        function.DisplayName, function.Parameters.Count);
                    break;
                case ArgumentMappingErrorKind.MissingArgument when !argumentsFit:
                    break;
                case ArgumentMappingErrorKind.MissingArgument:
                    _diagnostics.Report(DiagnosticDescriptors.Binder.MissingArgument, list.Close.Span,
                        function.Parameters[error.ParameterIndex].Name, function.DisplayName);
                    break;
                default:
                    throw new UnreachableException();
            }
        }

        return mapping.Succeeded ? mapping : null;
    }

    /// <summary>
    /// Converts <paramref name="argument"/>, the value of <paramref name="syntax"/>, to the type of <paramref name="parameter"/> of
    /// <paramref name="function"/>, or reports that it does not convert or that the parameter takes a variable instead.
    /// The error has the name that <paramref name="namedBy"/> gives the parameter.
    /// </summary>
    private BoundExpression BindArgumentConversion(ParameterSymbol parameter, FunctionSymbol function, FunctionSymbol namedBy, BoundExpression argument, Expression syntax, BindingContext context)
    {
        var name = namedBy.Parameters[parameter.Ordinal].Name;
        if (parameter.TakesVariable && argument.Type != TypeSymbol.Error)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.ArgumentNeedsReference, argument.Syntax!.Span, name, namedBy.DisplayName, AdviceOnReference(syntax, parameter, context));
            return new BoundErrorExpression(argument.Syntax);
        }

        return BindConversion(argument, ArgumentType(function, parameter), () =>
        {
            var typeNames = new TypeNames([argument.Type, parameter.Type, .. DeclaringTypeOf(namedBy)]);
            var (from, to) = (typeNames.Of(argument.Type), typeNames.Of(parameter.Type));
            var count = _diagnostics.Count;
            _diagnostics.Report(DiagnosticDescriptors.Binder.ArgumentTypeMismatch, argument.Syntax!.Span, NotesOnMismatch(argument, from, parameter.Type),
                name, NameOf(namedBy, typeNames), from, to);
            MarkCausedByNull(count, argument, parameter.Type);
        });
    }

    /// <summary>
    /// The arguments of a call or a subscript, as the program writes them.
    /// </summary>
    /// <param name="Syntax">The call or subscript, or what calls a constructor in the header of a class or of another constructor.</param>
    /// <param name="Name">Where it names the function, or the bracket of a subscript, which has no name.</param>
    /// <param name="Open">The bracket before the arguments.</param>
    /// <param name="Arguments">The arguments.</param>
    /// <param name="Close">The bracket after the arguments.</param>
    private readonly record struct ArgumentList(SyntaxNode Syntax, TextSpan Name, Token Open, SeparatedList<Argument> Arguments, Token Close)
    {
        /// <summary>
        /// Gets whether the program leaves out the whole call, one of the base constructor. The function is then told nothing
        /// about the call: its parameters take their default values (rule 10.4.4).
        /// </summary>
        public bool IsCallLeftOut { get; private init; }

        /// <summary>
        /// Gets the arguments, none, of the base constructor that <paramref name="constructor"/> calls without a <c>super(...)</c>.
        /// </summary>
        public static ArgumentList OfCallLeftOutIn(ConstructorDeclaration constructor)
        {
            var keyword = constructor.InitKeyword;
            return new(constructor, keyword.Span, keyword, SeparatedList<Argument>.Empty, keyword) { IsCallLeftOut = true };
        }

        /// <summary>
        /// Gets the arguments of <paramref name="call"/>, which names its function at <paramref name="name"/>.
        /// </summary>
        public static ArgumentList Of(CallExpression call, TextSpan name) => new(call, name, call.OpenParen, call.Arguments, call.CloseParen);

        /// <summary>
        /// Gets the arguments of <paramref name="call"/> in the header of a constructor.
        /// </summary>
        public static ArgumentList Of(ConstructorCall call) => new(call, call.Keyword.Span, call.OpenParen, call.Arguments, call.CloseParen);

        /// <summary>
        /// Gets the arguments of <paramref name="subscript"/>.
        /// </summary>
        public static ArgumentList Of(IndexExpression subscript)
            => new(subscript, subscript.OpenBracket.Span, subscript.OpenBracket, subscript.Arguments, subscript.CloseBracket);
    }

    /// <summary>
    /// The function that a call or a subscript refers to, with its arguments, already of the types
    /// of the parameters.
    /// </summary>
    /// <param name="Function">The function.</param>
    /// <param name="Arguments">
    /// The arguments in source order, followed by those that are left out in a call of a .NET function.
    /// </param>
    /// <param name="ParameterForArgument">For each argument, the index of the parameter it fills.</param>
    private sealed record ChosenCall(FunctionSymbol Function, IReadOnlyList<BoundExpression> Arguments, IReadOnlyList<int> ParameterForArgument)
    {
        /// <inheritdoc cref="BoundCallExpression.InheritedDefaults"/>
        public MethodSymbol? InheritedDefaults { get; init; }

        /// <summary>
        /// Gets the value that it is called on, as one of another type that a smart-cast value has, or <see langword="null"/> if
        /// that is the one the candidates are of (see <see cref="Candidates.OnOtherTypes"/>).
        /// </summary>
        public BoundExpression? Receiver { get; init; }
    }

    /// <summary>
    /// Reports when an expression of type <c>Unit</c> or <c>Nothing</c> is used where a
    /// value is required. (A <c>Nothing</c> expression can still stand in for a value of
    /// a known type; see <see cref="BindConversion(BoundExpression, TypeSymbol, Action?)"/>.)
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

    /// <summary>
    /// Upper-cases the first letter of <paramref name="text"/> so a phrase can open a message.
    /// </summary>
    private static string Capitalize(string text) =>
        $"{char.ToUpperInvariant(text[0])}{text.AsSpan(1)}";
}

/// <summary>
/// Scope for a function containing parameters and local variables.
/// </summary>
internal sealed class FunctionScope(Scope parent) : Scope(parent);

/// <summary>
/// Scope for the locals of a nested block: a branch or a loop body.
/// </summary>
internal sealed class BlockScope(Scope parent) : Scope(parent);

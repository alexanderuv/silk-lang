using System.Collections.Immutable;
using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;

namespace Silk.Compiler.Analysis;

/// <summary>
/// The code that has a syntax or binding error in it, or uses something whose type is unknown because of an error elsewhere. Other mistakes
/// may only follow from that one, so <see cref="FlowAnalysis"/> leaves the code out, and its errors about null wait. Each function, method,
/// accessor, default value and initializer at the top level counts by itself. So does the code that creates the objects of a type, with the
/// header of the type and the declarations of its properties.
/// </summary>
/// <remarks>
/// The code that an error is in is found by its position, because the errors of the binder about declarations have nothing else.
/// </remarks>
internal sealed class CodeWithErrors
{
    private readonly CompilationUnit? _unit;

    // The syntax of the code that has an error in it: a declaration, an accessor, a default value, or a type for the code that creates its
    // objects.
    private readonly HashSet<SyntaxNode> _code = [];

    private readonly HashSet<Diagnostic> _waitingErrors = [];

    private CodeWithErrors(CompilationUnit? unit) => _unit = unit;

    /// <summary>
    /// Gets the errors about null that are not reported yet, because their code has another error.
    /// </summary>
    public IReadOnlySet<Diagnostic> WaitingErrors => _waitingErrors;

    /// <summary>
    /// Gets what there is in a program without errors.
    /// </summary>
    public static CodeWithErrors None { get; } = new(unit: null);

    /// <summary>
    /// Finds the code of <paramref name="unit"/> that has one of the errors of the binder, which <paramref name="program"/> has, or that was
    /// not bound because it has one of <paramref name="syntaxDiagnostics"/>.
    /// </summary>
    public static CodeWithErrors Find(CompilationUnit unit, DiagnosticBag syntaxDiagnostics, BoundProgram program)
    {
        if (!syntaxDiagnostics.HasErrors && !program.Diagnostics.HasErrors)
            return None;

        var found = new CodeWithErrors(unit);
        // A missing 'Main' is in no code. Whether an override of a property without a value is an error is known only after this, so
        // that one counts for no code, even when it stays.
        var undecided = program.OverridesOfUnassigned.Select(static entry => entry.Error).ToHashSet();
        var errors = program.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error
            && diagnostic.Descriptor != DiagnosticDescriptors.Binder.MissingMainFunction && !undecided.Contains(diagnostic)).ToLookup(static error => error.IsAboutNull);
        found.AddCodeAt([.. errors[false].Select(static error => error.Span.Start), .. program.UnknownUses]);
        found.AddUsersOf(program.UsesOfInferred);

        // An error only waits if another one is reported, so that a program with errors never looks correct.
        if (syntaxDiagnostics.HasErrors || errors[false].Any())
            found._waitingErrors.UnionWith(errors[true].Where(error => found.HasErrorAround(error.Span.Start)));
        found.AddCodeAt(errors[true].Select(static error => error.Span.Start));
        return found;
    }

    private void AddCodeAt(IEnumerable<int> positions) => _code.UnionWith(positions.Select(CodeAt).OfType<SyntaxNode>());

    /// <summary>
    /// Adds the code with one of <paramref name="uses"/> whose declaration is in code that has an error, or uses such a declaration itself.
    /// </summary>
    private void AddUsersOf(IReadOnlySet<(int Use, int Declaration)> uses)
    {
        AddCodeAt(uses.Where(use => HasErrorAround(use.Declaration)).Select(static use => use.Use));
        var usersOf = uses.ToLookup(use => CodeAt(use.Declaration), use => CodeAt(use.Use));
        Stack<SyntaxNode> rest = new(_code);
        while (rest.TryPop(out var code))
        {
            foreach (var user in usersOf[code].OfType<SyntaxNode>().Where(_code.Add))
                rest.Push(user);
        }
    }

    private bool HasErrorAround(int position) => CodeAt(position) is { } code && _code.Contains(code);

    /// <summary>
    /// Gets whether <paramref name="code"/>, a default value or an initializer at the top level, is to be left out.
    /// </summary>
    public bool Has(BoundExpression code) => Has(code.Syntax, code);

    /// <summary>
    /// Gets whether the code that creates the objects of <paramref name="type"/> is to be left out.
    /// </summary>
    public bool Has(BoundDeclaredType type)
        => Has(
            type.Symbol.Declaration,
            [type.Initializers, .. type.Constructors.Select(static constructor => constructor.Call), .. type.Constructors.Select(static constructor => constructor.Body)]);

    /// <summary>
    /// Gets whether the body of <paramref name="function"/> is to be left out, also because it is not known what it returns.
    /// </summary>
    public bool Has(BoundFunction function)
        => function.Symbol.ReturnType is ErrorTypeSymbol
            || Has((SyntaxNode?)function.Symbol.Declaration ?? (function.Symbol as AccessorSymbol)?.Syntax, function.Body);

    // The syntax is null for code that the program does not write.
    private bool Has(SyntaxNode? syntax, params ReadOnlySpan<BoundNode?> parts)
    {
        if (_unit is null)
            return false;

        if (syntax is not null && HasErrorAround(syntax.Span.Start))
            return true;

        foreach (var part in parts)
        {
            if (part is not null && UnknownFinder.IsIn(part))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Finds the code at <paramref name="position"/>, or <see langword="null"/> for text that belongs to none.
    /// </summary>
    private SyntaxNode? CodeAt(int position)
    {
        var members = _unit!.Declarations;
        TypeDeclaration? type = null;
        while (true)
        {
            var index = FindLast(members, position);
            var member = index < 0 ? null : members[index];
            if (member is TypeDeclaration inner && position > inner.OpenBrace?.Span.Start)
            {
                (type, members) = (inner, inner.Members);
                continue;
            }

            return CodeOf(member, type, position);
        }
    }

    /// <summary>
    /// Gets the code at <paramref name="position"/> in <paramref name="member"/>, a member of <paramref name="type"/> or a declaration at
    /// the top level.
    /// </summary>
    private static SyntaxNode? CodeOf(SyntaxNode? member, TypeDeclaration? type, int position)
    {
        return member switch
        {
            FunctionDeclaration function => At(function.Parameters.Select(static parameter => parameter.DefaultValue)) ?? function,
            ConstructorDeclaration constructor => At(constructor.Parameters.Select(static parameter => parameter.DefaultValue)) ?? type,
            TypeDeclaration { PrimaryConstructor: { } constructor } => At(constructor.Parameters.Select(static parameter => parameter.DefaultValue)) ?? member,
            PropertyDeclaration property => At(property.Accessors?.Accessors) ?? type ?? member,
            InitializerBlock => type,
            _ => member,
        };

        SyntaxNode? At(IEnumerable<SyntaxNode?>? nodes) => nodes?.FirstOrDefault(node => node?.Span.Start <= position && position < node.Span.End);
    }

    /// <summary>
    /// Finds the index of the one of <paramref name="members"/>, which are in source order, that has <paramref name="position"/>, or
    /// -1 if there is none.
    /// </summary>
    private static int FindLast(ImmutableArray<SyntaxNode> members, int position)
    {
        var (first, end) = (0, members.Length);
        while (first < end)
        {
            var middle = (first + end) / 2;
            if (members[middle].Span.Start <= position)
                first = middle + 1;
            else
                end = middle;
        }

        return first > 0 && position < members[first - 1].Span.End ? first - 1 : -1;
    }

    /// <summary>
    /// Finds out whether code has something of an unknown type in it, such as what the binder rejected.
    /// </summary>
    private sealed class UnknownFinder : BoundTreeWalker
    {
        private bool _isFound;

        public static bool IsIn(BoundNode code)
        {
            var finder = new UnknownFinder();
            finder.Visit(code);
            return finder._isFound;
        }

        protected internal override object? Visit(BoundNode node)
        {
            _isFound |= node is BoundExpression { Type: ErrorTypeSymbol } or BoundAssignmentStatement { Variable.Type: ErrorTypeSymbol };
            return _isFound ? null : base.Visit(node);
        }
    }
}

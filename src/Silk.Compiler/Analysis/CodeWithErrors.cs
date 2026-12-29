using System.Collections.Immutable;
using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;

namespace Silk.Compiler.Analysis;

/// <summary>
/// The code that <see cref="FlowAnalysis"/> leaves out, because it has a syntax or binding error in it or uses something whose type is
/// unknown because of an error elsewhere (rule 6.29). Each function, method, accessor, default value and initializer at the top level
/// counts by itself. So does the code that creates the objects of a type, with the header of the type and the declarations of its properties.
/// </summary>
/// <remarks>
/// The code that an error is in is found by its position. The binder could not record it more simply: it also binds a body while it binds
/// another one, to infer a type, and leaves out some of its errors later. The errors of the parser have only a position.
/// </remarks>
internal sealed class CodeWithErrors
{
    private readonly CompilationUnit? _unit;

    // The syntax of the code that has an error in it: a declaration, an accessor, a default value, or a type for the code that creates its
    // objects.
    private readonly HashSet<SyntaxNode> _code = [];

    // The types that have broken text in their body which may belong to any code in it, and the file if it has such text outside them.
    private readonly HashSet<SyntaxNode> _bodies = [];

    private CodeWithErrors(CompilationUnit? unit) => _unit = unit;

    /// <summary>
    /// Gets what there is in a program without errors.
    /// </summary>
    public static CodeWithErrors None { get; } = new(unit: null);

    /// <summary>
    /// Finds the code of <paramref name="unit"/> that has one of the errors of the parser, <paramref name="syntaxDiagnostics"/>, or of
    /// the binder, which <paramref name="program"/> has.
    /// </summary>
    public static CodeWithErrors Find(CompilationUnit unit, DiagnosticBag syntaxDiagnostics, BoundProgram program)
    {
        if (!syntaxDiagnostics.HasErrors && !program.Diagnostics.HasErrors)
            return None;

        var found = new CodeWithErrors(unit);
        foreach (var error in syntaxDiagnostics.Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
        {
            // Two declarations without a separator are understood, and so is all the code around them.
            var (code, bodies) = found.CodeAt(error.Span.Start, isSyntaxError: true);
            if (code is not null)
                found._code.Add(code);
            else if (error.Descriptor != DiagnosticDescriptors.Parser.MissingSeparator)
                found._bodies.Add(bodies[^1]);
        }

        // A missing 'Main' is in no code. Whether an override of a property without a value is an error is known only after this, so
        // that one counts for no code, even when it stays.
        var undecided = program.OverridesOfUnassigned.Select(static entry => entry.Error).ToHashSet();
        foreach (var error in program.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error
            && diagnostic.Descriptor != DiagnosticDescriptors.Binder.MissingMainFunction && !undecided.Contains(diagnostic)))
        {
            if (found.CodeAt(error.Span.Start).Code is { } code)
                found._code.Add(code);
        }

        return found;
    }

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

        if (syntax is not null && CodeAt(syntax.Span.Start) is var (code, bodies) && (code is not null && _code.Contains(code) || bodies.Exists(_bodies.Contains)))
            return true;

        foreach (var part in parts)
        {
            if (part is not null && UnknownFinder.IsIn(part))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Finds the code at <paramref name="position"/>, or <see langword="null"/> for text that belongs to none, and the bodies that it is in:
    /// the file, and then the types, the innermost last. The header of a type is in its body too, because broken text there may be about it.
    /// </summary>
    /// <param name="position">The position.</param>
    /// <param name="isSyntaxError">
    /// Whether a syntax error starts there. One at the first token of a declaration, or after a broken one, is about the text before it.
    /// </param>
    private (SyntaxNode? Code, List<SyntaxNode> Bodies) CodeAt(int position, bool isSyntaxError = false)
    {
        List<SyntaxNode> bodies = [_unit!];
        var members = _unit!.Declarations;
        TypeDeclaration? type = null;
        while (true)
        {
            var index = FindLast(members, position, isSyntaxError);
            var member = index < 0 ? null : members[index];
            if (member is TypeDeclaration inner)
            {
                bodies.Add(inner);
                if (position > inner.OpenBrace?.Span.Start)
                {
                    (type, members) = (inner, inner.Members);
                    continue;
                }
            }

            // A type where another type is due belongs to the declaration before it, unless a constructor may follow in the same text.
            while (index > 0 && member is ErrorNode { IsAtType: true } abandoned
                && abandoned.IsDeclaration(inType: type is not null) && !MayDeclareConstructor(abandoned, type))
                member = members[--index];

            // Annotations and a word that is no modifier belong to the declaration after them.
            while (member is ErrorNode { SkippedTokens: var text } && ++index < members.Length
                && (members[index] is Declaration { HasUnknownModifier: true } || AbandonedDeclaration.AreAnnotations(text)))
                member = members[index];
            return (CodeOf(member, type, position), bodies);
        }
    }

    /// <summary>
    /// Gets the code at <paramref name="position"/> in <paramref name="member"/>, a member of <paramref name="type"/> or a declaration at
    /// the top level. Broken text that is no declaration (<see cref="ErrorNode.IsDeclaration"/>) belongs to none.
    /// </summary>
    private static SyntaxNode? CodeOf(SyntaxNode? member, TypeDeclaration? type, int position)
    {
        if (member is ErrorNode error && !error.IsDeclaration(inType: type is not null))
            return null;

        return PartAt(member, type, position) ?? (type is not null && CreatesObjectsOf(type, member) ? type : member);
    }

    /// <summary>
    /// Gets the default value or accessor at <paramref name="position"/> in <paramref name="member"/>, which counts by itself, or
    /// <see langword="null"/> if there is none. A broken property stands for its accessors, which have no syntax of their own, unless the
    /// broken text goes on with something that creates an object of <paramref name="type"/>.
    /// </summary>
    private static SyntaxNode? PartAt(SyntaxNode? member, TypeDeclaration? type, int position)
    {
        return member switch
        {
            FunctionDeclaration function => At(function.Parameters.Select(static parameter => parameter.DefaultValue)),
            ConstructorDeclaration constructor => At(constructor.Parameters.Select(static parameter => parameter.DefaultValue)),
            TypeDeclaration { PrimaryConstructor: { } constructor } => At(constructor.Parameters.Select(static parameter => parameter.DefaultValue)),
            PropertyDeclaration property => At(property.Accessors?.Accessors),
            ErrorNode broken when broken.HasAccessorAt(position) && !MayDeclareConstructor(broken, type) => broken,
            _ => null,
        };

        SyntaxNode? At(IEnumerable<SyntaxNode?>? nodes) => nodes?.FirstOrDefault(node => node?.Span.Start <= position && position < node.Span.End);
    }

    /// <summary>
    /// Gets whether <paramref name="member"/>, broken or not, is one of those that create the objects of <paramref name="type"/> together:
    /// its properties, <c>init</c> blocks and constructors. Any other member counts by itself.
    /// </summary>
    private static bool CreatesObjectsOf(TypeDeclaration type, SyntaxNode? member) => member switch
    {
        PropertyDeclaration or InitializerBlock or ConstructorDeclaration => true,
        ErrorNode broken => broken.DeclaresProperty || MayDeclareConstructor(broken, type),
        _ => false,
    };

    private static bool MayDeclareConstructor(ErrorNode broken, TypeDeclaration? type)
        => type is not null && broken.MayDeclareConstructorOf(type.Name.Value as string ?? "");

    /// <summary>
    /// Finds the index of the one of <paramref name="members"/>, which are in source order, that has <paramref name="position"/>, or
    /// -1 if there is none. See <see cref="CodeAt"/> for one where a syntax error starts.
    /// </summary>
    private static int FindLast(ImmutableArray<SyntaxNode> members, int position, bool isSyntaxError)
    {
        var (first, end) = (0, members.Length);
        while (first < end)
        {
            var middle = (first + end) / 2;
            var start = members[middle].Span.Start;
            if (start < position || (start == position && (!isSyntaxError || members[middle] is ErrorNode)))
                first = middle + 1;
            else
                end = middle;
        }

        return first > 0 && (members[first - 1] is ErrorNode || position < members[first - 1].Span.End) ? first - 1 : -1;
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

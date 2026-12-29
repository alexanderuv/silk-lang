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
/// counts by itself, and so does all the code that creates the objects of a type.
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
    /// the binder, <paramref name="diagnostics"/>.
    /// </summary>
    public static CodeWithErrors Find(CompilationUnit unit, DiagnosticBag syntaxDiagnostics, DiagnosticBag diagnostics)
    {
        if (!syntaxDiagnostics.HasErrors && !diagnostics.HasErrors)
            return None;

        var found = new CodeWithErrors(unit);
        foreach (var error in syntaxDiagnostics.Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
        {
            var (code, bodies) = found.CodeAt(error.Span.Start, isSyntaxError: true);
            _ = code is null ? found._bodies.Add(bodies[^1]) : found._code.Add(code);
        }

        // A missing 'Main' is in no code.
        foreach (var error in diagnostics.Where(static diagnostic
            => diagnostic.Severity == DiagnosticSeverity.Error && diagnostic.Descriptor != DiagnosticDescriptors.Binder.MissingMainFunction))
        {
            if (found.CodeAt(error.Span.Start).Code is { } code)
                found._code.Add(code);
        }

        return found;
    }

    /// <summary>
    /// Gets whether the code with <paramref name="syntax"/>, or <see langword="null"/> for a method that the program does not write, is to be
    /// left out. It consists of <paramref name="parts"/>.
    /// </summary>
    public bool Has(SyntaxNode? syntax, IEnumerable<BoundNode?> parts)
    {
        if (_unit is null)
            return false;

        // The code that creates the objects of a type is in its body too.
        if (syntax is not null && CodeAt(syntax.Span.Start) is ({ } code, var bodies) && (_code.Contains(code) || bodies.Append(code).Any(_bodies.Contains)))
            return true;
        return parts.Any(static part => part is not null && UnknownFinder.IsIn(part));
    }

    /// <summary>
    /// Finds the code at <paramref name="position"/>, or <see langword="null"/> for text that belongs to none, and the bodies that it is in:
    /// the file, and then the types, the innermost last.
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
            if (member is TypeDeclaration { OpenBrace.Span.Start: var start } inner && position > start)
            {
                (type, members) = (inner, inner.Members);
                bodies.Add(inner);
                continue;
            }

            // Annotations and a word that is no modifier belong to the declaration after them.
            while (member is ErrorNode { SkippedTokens: var text } && ++index < members.Length
                && (members[index] is Declaration { HasUnknownModifier: true } || AbandonedDeclaration.AreAnnotations(text)))
                member = members[index];
            return (CodeOf(member, type, position), bodies);
        }
    }

    /// <summary>
    /// Gets the code at <paramref name="position"/> in <paramref name="member"/>, a member of <paramref name="type"/> or a declaration at
    /// the top level. A broken member that declares a name is a declaration of its own.
    /// </summary>
    private static SyntaxNode? CodeOf(SyntaxNode? member, TypeDeclaration? type, int position)
    {
        return member switch
        {
            ErrorNode error when type is not null && error.MayDeclareConstructorOf(type.Name.Value as string ?? "") => type,
            ErrorNode error => !error.Members.IsEmpty || AbandonedDeclaration.DeclaresName(error.SkippedTokens, inType: type is not null) ? error : null,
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
            _isFound |= node is BoundExpression { Type: ErrorTypeSymbol };
            return _isFound ? null : base.Visit(node);
        }
    }
}

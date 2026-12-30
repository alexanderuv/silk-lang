using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// Finds the function that a program starts with, and reports what is wrong with it or that it is missing.
/// </summary>
internal sealed class EntryPoint(DiagnosticBag diagnostics, ProgramTypes types, TopLevelScope topLevelScope)
{
    private const string Name = "Main";

    /// <summary>
    /// Gets whether <paramref name="function"/> may return <paramref name="type"/>. Only a top-level <c>Main</c> is limited, whether or
    /// not it is the entry point.
    /// </summary>
    public static bool MayReturn(FunctionSymbol function, TypeSymbol type)
        => function is not { Name: Name, EnclosingType: null } || type == TypeSymbol.Unit || type == TypeSymbol.Int;

    /// <summary>
    /// Finds the function named <c>Main</c> that <paramref name="unit"/> starts with among the <paramref name="declared"/> ones.
    /// Reports an error if it can't be the entry point, or if there is none.
    /// </summary>
    /// <returns>The function, or <see langword="null"/> after an error.</returns>
    public FunctionSymbol? Find(CompilationUnit unit, IReadOnlyList<FunctionSymbol> declared)
    {
        FunctionDeclaration[] mains = [.. unit.Declarations.OfType<FunctionDeclaration>().Where(static function => function is { Name.Value: Name, TypeParameters: null })];

        // A generic 'Main' has been reported. It is the one that is meant, unless another has no parameters.
        var hasGenericMain = topLevelScope.MayMeanFailedFunction(Name);
        var declaration = mains.FirstOrDefault(static main => main.Parameters.Count == 0) ?? (hasGenericMain ? null : mains.FirstOrDefault());
        if (declaration is null)
        {
            if (!hasGenericMain)
                diagnostics.Report(DiagnosticDescriptors.Binder.MissingMainFunction, new TextSpan(0, 0), NotesOnMissing(unit));
            return null;
        }

        // A duplicate has been reported and is not among the declared ones.
        var main = declared.FirstOrDefault(function => function.Declaration == declaration);
        if (main is not null)
            Check(main);
        return main;
    }

    private void Check(FunctionSymbol main)
    {
        var declaration = main.GetDeclaration();
        if (declaration.Parameters.Count > 0)
            diagnostics.Report(DiagnosticDescriptors.Binder.MainHasParameters, declaration.Parameters[0].Span);

        var returnType = main.ReturnType;
        if (!MayReturn(main, returnType) && returnType != TypeSymbol.Error)
        {
            var span = declaration.ReturnType?.Span ?? declaration.Name.Span;
            var typeNames = new TypeNames([TypeSymbol.Unit, TypeSymbol.Int, returnType]);
            diagnostics.Report(DiagnosticDescriptors.Binder.MainInvalidReturnType, span,
                typeNames.Of(TypeSymbol.Unit), typeNames.Of(TypeSymbol.Int), typeNames.Of(returnType));
        }
    }

    /// <summary>
    /// Gets a note at the function of <paramref name="unit"/> that is meant to be the entry point: one named <c>main</c>, or else a
    /// method. There is none if it is not clear which one it is.
    /// </summary>
    private ImmutableArray<DiagnosticNote> NotesOnMissing(CompilationUnit unit)
    {
        if (topLevelScope.LookupLocalValueCandidates(Name).Any() || types.Find(Name) is not null)
            return [];

        FunctionDeclaration[] functions = [.. unit.Declarations.OfType<FunctionDeclaration>().Where(static function => function.TypeParameters is null && IsLikeMain(function.Name.Value))];
        if (functions.Length > 0)
        {
            return FindOnly(functions, static function => function.Parameters.Count == 0) is { } function
                ? [new(function.Name.Span, $"'{function.Name.Value}' is not the entry point; name it '{Name}'")]
                : [];
        }

        MethodSymbol[] methods = [.. types.InOrder.SelectMany(static type => type.Methods).Where(static method => method.Declaration is not null && IsLikeMain(method.Name))];
        return FindOnly(methods, static method => method.Parameters.Count == 0) is { DeclaredAt: { } declaredAt } found
            ? [new(declaredAt, $"'{found.DeclaringType.Name}.{found.Name}' is a method; declare '{Name}' at the top level")]
            : [];

        static bool IsLikeMain(object? name) => Name.Equals(name as string, StringComparison.OrdinalIgnoreCase);

        static T? FindOnly<T>(T[] found, Predicate<T> isBetter) where T : class
        {
            if (found.Length > 1)
                found = Array.FindAll(found, isBetter);
            return found is [var only] ? only : null;
        }
    }
}

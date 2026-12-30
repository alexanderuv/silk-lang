using System.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;

namespace Silk.Compiler.Binding;

/// <summary>
/// The classes, structs and interfaces that a program declares, with the scopes of their declarations and bodies. It looks up no
/// name, because it needs only the syntax and the methods that every type inherits, and reports nothing.
/// </summary>
/// <remarks>
/// A name that more than one declaration has, or whose declaration failed, means an erroneous type, so that its uses report
/// nothing more.
/// </remarks>
internal sealed class TypeDeclarations
{
    private readonly TopLevelScope _topLevelScope;
    private readonly CoreTypes _core;
    private readonly Dictionary<string, TypeSymbol> _topLevelTypes;
    private readonly List<DeclaredTypeSymbol> _inOrder = [];
    private readonly Dictionary<DeclaredTypeSymbol, (TypeScope Members, TypeBodyScope Body)> _scopes = [];

    /// <summary>
    /// Declares the types of <paramref name="unit"/>.
    /// </summary>
    /// <param name="unit">The program.</param>
    /// <param name="topLevelScope">The scope of its top-level declarations, which is around the scopes of the types.</param>
    /// <param name="core">The .NET types that every program uses.</param>
    /// <exception cref="UnreadableReferenceException">The members that every type inherits cannot be read.</exception>
    public TypeDeclarations(CompilationUnit unit, TopLevelScope topLevelScope, CoreTypes core)
    {
        _topLevelScope = topLevelScope;
        _core = core;
        Namespace = unit.NamespaceDirective?.Name.FullName ?? "";
        _topLevelTypes = Declare(unit.Declarations, declaringType: null);
    }

    /// <summary>Gets the namespace of the file, empty for the root one.</summary>
    public string Namespace { get; }

    /// <summary>
    /// Gets the types in source order, each before those nested in it, also those whose name is declared twice.
    /// </summary>
    public IReadOnlyList<DeclaredTypeSymbol> InOrder => _inOrder;

    /// <summary>
    /// Gets the type that the program declares at the top level as <paramref name="name"/>, or <see langword="null"/> if there is none.
    /// </summary>
    public TypeSymbol? Find(string name) => _topLevelTypes.GetValueOrDefault(name);

    /// <summary>
    /// Gets the scope of the names that <paramref name="type"/> gives its whole declaration, its header included.
    /// </summary>
    public TypeScope MembersOf(DeclaredTypeSymbol type) => _scopes[type].Members;

    /// <summary>
    /// Gets the scope of the body of <paramref name="type"/>, with the types nested in it.
    /// </summary>
    public TypeBodyScope BodyOf(DeclaredTypeSymbol type) => _scopes[type].Body;

    /// <summary>
    /// Declares in <paramref name="scope"/>, where no type can be declared yet, the types among <paramref name="declarations"/>. Each is
    /// reported once, so they are declared by their names alone and their uses report nothing more.
    /// </summary>
    public static void DeclareFailed(Scope scope, IEnumerable<SyntaxNode> declarations)
    {
        foreach (var declaration in declarations)
        {
            if (NameOf(declaration)?.Value is string name)
                scope.TryDeclareType(name, TypeSymbol.Error);
        }
    }

    /// <summary>
    /// Gets the name of the type that <paramref name="syntax"/> declares, or <see langword="null"/> if it declares none.
    /// </summary>
    public static Token? NameOf(SyntaxNode syntax) => syntax switch
    {
        TypeDeclaration type => type.Name,
        EnumDeclaration type => type.Name,
        _ => null,
    };

    /// <summary>Gets whether types of this kind are supported.</summary>
    public static bool IsSupported(TypeDeclaration type)
        => type.Keyword.Kind is TokenKind.ClassKeyword or TokenKind.StructKeyword or TokenKind.InterfaceKeyword;

    /// <summary>
    /// Declares the types among <paramref name="declarations"/>, and those nested in each class. Any other type, which is not supported,
    /// is declared by its name alone, and so is one with a broken member, because it may declare any name.
    /// </summary>
    /// <param name="declarations">The declarations of the file or of the body of a class.</param>
    /// <param name="declaringType">The class, or <see langword="null"/> at the top level.</param>
    /// <returns>The types by name.</returns>
    private Dictionary<string, TypeSymbol> Declare(IEnumerable<SyntaxNode> declarations, ClassSymbol? declaringType)
    {
        Dictionary<string, TypeSymbol> types = new(StringComparer.Ordinal);
        foreach (var syntax in declarations)
        {
            if (syntax is not TypeDeclaration { HasBrokenMember: false } declaration || !IsSupported(declaration))
            {
                if (NameOf(syntax)?.Value is string failed)
                    types[failed] = TypeSymbol.Error;
                continue;
            }

            var type = Declare(declaration, declaringType);

            // Which of several declarations a use of their name means is not known: they are duplicates, or one of them is generic,
            // which is not supported.
            if (!types.TryAdd(type.Name, declaration.TypeParameters is null ? type : TypeSymbol.Error))
                types[type.Name] = TypeSymbol.Error;
        }

        return types;
    }

    private DeclaredTypeSymbol Declare(TypeDeclaration declaration, ClassSymbol? declaringType)
    {
        var name = declaration.Name.Value as string ?? "";
        DeclaredTypeSymbol type = declaration.Keyword.Kind switch
        {
            TokenKind.ClassKeyword => new ClassSymbol(Namespace, declaringType, name, declaration, _core.MethodsOfAny),
            TokenKind.StructKeyword => new StructSymbol(Namespace, declaringType, name, declaration, _core.MethodsInheritedByStructs),
            TokenKind.InterfaceKeyword => new InterfaceSymbol(Namespace, declaringType, name, declaration, _core.MethodsOfAny),
            _ => throw new UnreachableException($"Unexpected {declaration.Description}."),
        };
        var members = new TypeScope(type, declaringType is null ? _topLevelScope : BodyOf(declaringType), _topLevelScope);
        var body = new TypeBodyScope(type, members);
        _inOrder.Add(type);
        _scopes.Add(type, (members, body));
        declaringType?.AddNestedType(type);

        // The members of a generic type are still checked, as far as they do not depend on its type parameters.
        foreach (var typeParameter in declaration.TypeParameters?.Parameters ?? [])
            members.TryDeclareType(typeParameter.Name.Value as string ?? "", TypeSymbol.Error);

        if (type is ClassSymbol outer)
        {
            DeclareNested(outer, body);
        }
        else
        {
            // No name leads to a type in a struct or an interface, so the header does not report its uses either.
            DeclareFailed(members, declaration.Members);
            DeclareFailed(body, declaration.Members);
        }

        return type;
    }

    /// <summary>
    /// Declares the types in the body of <paramref name="type"/>. What the name of one means is not known if a member or
    /// <paramref name="type"/> itself has it too.
    /// </summary>
    private void DeclareNested(ClassSymbol type, TypeBodyScope body)
    {
        var types = Declare(type.Declaration.Members, type);
        var memberNames = type.Declaration.NamesOfMembers.ToHashSet(StringComparer.Ordinal);
        foreach (var name in type.NestedTypes.Select(static nested => nested.Name))
        {
            if (name == type.Name || memberNames.Contains(name) || _core.IsNameOfMethodOfAny(name))
                types[name] = TypeSymbol.Error;
        }

        foreach (var (name, nested) in types)
            body.TryDeclareType(name, nested);
    }
}

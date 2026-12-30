using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Other;

namespace Silk.Compiler.Binding;

/// <summary>What a declaration declares, and what it can be written in.</summary>
[Flags]
internal enum DeclarationKind
{
    None = 0,
    Program = 1 << 0,
    Class = 1 << 1,
    Struct = 1 << 2,
    Interface = 1 << 3,

    /// <summary>A method, or a function at the top level.</summary>
    Method = 1 << 4,

    /// <summary>A property that is not a constructor parameter.</summary>
    Property = 1 << 5,
    Getter = 1 << 6,
    Setter = 1 << 7,

    /// <summary>A constructor parameter with <c>let</c> or <c>var</c>, which is a property.</summary>
    PropertyParameter = 1 << 8,
    PlainParameter = 1 << 9,

    /// <summary>An additional constructor, <c>init(...)</c>.</summary>
    Constructor = 1 << 10,

    /// <summary>An initializer block, <c>init { }</c>.</summary>
    InitializerBlock = 1 << 11,
    Subscript = 1 << 12,
    LocalVariable = 1 << 13,

    Type = Class | Struct | Interface,

    /// <summary>The members that a subclass can inherit and override.</summary>
    Inheritable = Method | Property | PropertyParameter | Subscript,
}

/// <summary>Which modifiers a declaration can have, and which of them are not supported yet.</summary>
internal static class ModifierRules
{
    private const DeclarationKind WithVisibility = DeclarationKind.Type | DeclarationKind.Inheritable | DeclarationKind.Setter | DeclarationKind.Constructor;

    private static readonly ImmutableArray<ModifierRule> _rules =
    [
        new([ModifierKind.Public, ModifierKind.Private, ModifierKind.Internal], WithVisibility, DeclarationKind.Program | DeclarationKind.Class | DeclarationKind.Struct),
        new([ModifierKind.Public, ModifierKind.Private], DeclarationKind.Inheritable, DeclarationKind.Interface),
        new([ModifierKind.Protected], WithVisibility, DeclarationKind.Class),
        new([ModifierKind.Open, ModifierKind.Final, ModifierKind.Abstract], DeclarationKind.Class, DeclarationKind.Program | DeclarationKind.Type),
        new([ModifierKind.Open, ModifierKind.Final], DeclarationKind.Inheritable, DeclarationKind.Class),
        new([ModifierKind.Abstract], DeclarationKind.Inheritable & ~DeclarationKind.PropertyParameter, DeclarationKind.Class),
        new([ModifierKind.Override], DeclarationKind.Inheritable, DeclarationKind.Type),
        new([ModifierKind.Mutating], DeclarationKind.Method | DeclarationKind.Setter, DeclarationKind.Struct),

        new([ModifierKind.Sealed], DeclarationKind.Class | DeclarationKind.Interface, DeclarationKind.Program | DeclarationKind.Type, static text => $"The modifier '{text}'"),
        new([ModifierKind.Const], DeclarationKind.Property, DeclarationKind.Program | DeclarationKind.Type, static text => $"The modifier '{text}'"),
        new([ModifierKind.Local], DeclarationKind.Struct, DeclarationKind.Program | DeclarationKind.Type, static text => $"A '{text} struct'"),
        new([ModifierKind.Operator, ModifierKind.Infix], DeclarationKind.Method, DeclarationKind.Type, static text => $"An '{text}' method"),
        new([ModifierKind.Operator, ModifierKind.Infix], DeclarationKind.Method, DeclarationKind.Program, static text => $"An '{text}' function"),
    ];

    public static DeclarationKind KindOf(DeclaredTypeSymbol type) => type switch
    {
        ClassSymbol => DeclarationKind.Class,
        StructSymbol => DeclarationKind.Struct,
        InterfaceSymbol => DeclarationKind.Interface,
        _ => throw new UnreachableException($"There are no rules for the modifiers of a {type.KindName}."),
    };

    /// <summary>Finds the rule that lets <paramref name="modifier"/> be written on one of <paramref name="declarations"/>.</summary>
    public static ModifierRule? Find(ModifierKind modifier, DeclarationKind declarations, DeclarationKind container)
        => _rules.FirstOrDefault(rule => rule.Modifiers.Contains(modifier) && (rule.Declarations & declarations) != 0 && (rule.Containers & container) != 0);

    /// <summary>Gets whether <paramref name="modifier"/> can be written on anything in <paramref name="container"/>.</summary>
    public static bool AppliesIn(ModifierKind modifier, DeclarationKind container) => Find(modifier, ~DeclarationKind.None, container) is not null;

    /// <summary>Gets what the error calls a declaration that <paramref name="modifier"/> does not apply to.</summary>
    public static string Describe(ModifierKind modifier, DeclarationKind declaration, DeclarationKind container) => declaration switch
    {
        DeclarationKind.Class => "a class",
        DeclarationKind.Struct => "a struct",
        DeclarationKind.Interface => "an interface",
        DeclarationKind.LocalVariable => "a local variable",
        _ when container == DeclarationKind.Interface => "an interface member",
        DeclarationKind.Method => container == DeclarationKind.Program ? "a function" : "a method",
        // The modifier may apply to other properties here, so calling this one a property would be misleading.
        DeclarationKind.PropertyParameter when Find(modifier, DeclarationKind.Property | DeclarationKind.Setter, container) is not null => "a constructor parameter",
        DeclarationKind.Property or DeclarationKind.PropertyParameter => "a property",
        DeclarationKind.Getter => "a getter",
        DeclarationKind.Setter => "a setter",
        DeclarationKind.PlainParameter => "a constructor parameter without 'let' or 'var'",
        DeclarationKind.Constructor => "a constructor",
        DeclarationKind.InitializerBlock => "an 'init' block",
        DeclarationKind.Subscript => "a subscript",
        _ => throw new ArgumentOutOfRangeException(nameof(declaration), declaration, "One declaration is expected."),
    };
}

/// <summary>Modifiers that can be written on some declarations.</summary>
/// <param name="Unsupported">What the error calls the modifier with this text, or <see langword="null"/> if it is supported.</param>
internal sealed record ModifierRule(
    ImmutableArray<ModifierKind> Modifiers, DeclarationKind Declarations, DeclarationKind Containers, Func<string, string>? Unsupported = null);

using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Lexer;

public sealed class LexerKeywordTests
{
    private static List<Token> Tokenize(string text)
    {
        var source = SourceText.From(text);
        var lexer = new Silk.Compiler.Lexer.Lexer(source);
        return lexer.Tokenize().ToList();
    }

    [Fact]
    public void Deinit_IsAnIdentifier()
        => Assert.Equal([TokenKind.Identifier, TokenKind.EndOfFile], Tokenize("deinit").Select(static token => token.Kind));

    [Theory]
    [InlineData("abstract", TokenKind.AbstractKeyword)]
    [InlineData("as", TokenKind.AsKeyword)]
    [InlineData("break", TokenKind.BreakKeyword)]
    [InlineData("catch", TokenKind.CatchKeyword)]
    [InlineData("class", TokenKind.ClassKeyword)]
    [InlineData("const", TokenKind.ConstKeyword)]
    [InlineData("continue", TokenKind.ContinueKeyword)]
    [InlineData("do", TokenKind.DoKeyword)]
    [InlineData("else", TokenKind.ElseKeyword)]
    [InlineData("enum", TokenKind.EnumKeyword)]
    [InlineData("false", TokenKind.FalseKeyword)]
    [InlineData("final", TokenKind.FinalKeyword)]
    [InlineData("finally", TokenKind.FinallyKeyword)]
    [InlineData("for", TokenKind.ForKeyword)]
    [InlineData("func", TokenKind.FuncKeyword)]
    [InlineData("get", TokenKind.GetKeyword)]
    [InlineData("if", TokenKind.IfKeyword)]
    [InlineData("import", TokenKind.ImportKeyword)]
    [InlineData("in", TokenKind.InKeyword)]
    [InlineData("init", TokenKind.InitKeyword)]
    [InlineData("interface", TokenKind.InterfaceKeyword)]
    [InlineData("internal", TokenKind.InternalKeyword)]
    [InlineData("is", TokenKind.IsKeyword)]
    [InlineData("let", TokenKind.LetKeyword)]
    [InlineData("local", TokenKind.LocalKeyword)]
    [InlineData("mutating", TokenKind.MutatingKeyword)]
    [InlineData("namespace", TokenKind.NamespaceKeyword)]
    [InlineData("null", TokenKind.NullKeyword)]
    [InlineData("object", TokenKind.ObjectKeyword)]
    [InlineData("open", TokenKind.OpenKeyword)]
    [InlineData("operator", TokenKind.OperatorKeyword)]
    [InlineData("out", TokenKind.OutKeyword)]
    [InlineData("override", TokenKind.OverrideKeyword)]
    [InlineData("private", TokenKind.PrivateKeyword)]
    [InlineData("protected", TokenKind.ProtectedKeyword)]
    [InlineData("public", TokenKind.PublicKeyword)]
    [InlineData("ref", TokenKind.RefKeyword)]
    [InlineData("return", TokenKind.ReturnKeyword)]
    [InlineData("sealed", TokenKind.SealedKeyword)]
    [InlineData("self", TokenKind.SelfKeyword)]
    [InlineData("set", TokenKind.SetKeyword)]
    [InlineData("stackalloc", TokenKind.StackallocKeyword)]
    [InlineData("struct", TokenKind.StructKeyword)]
    [InlineData("subscript", TokenKind.SubscriptKeyword)]
    [InlineData("super", TokenKind.SuperKeyword)]
    [InlineData("throw", TokenKind.ThrowKeyword)]
    [InlineData("true", TokenKind.TrueKeyword)]
    [InlineData("try", TokenKind.TryKeyword)]
    [InlineData("var", TokenKind.VarKeyword)]
    [InlineData("when", TokenKind.WhenKeyword)]
    [InlineData("where", TokenKind.WhereKeyword)]
    [InlineData("while", TokenKind.WhileKeyword)]
    public void HardKeyword_IsRecognized(string keyword, Enum expectedKind)
    {
        var tokens = Tokenize(keyword);

        Assert.Equal(2, tokens.Count);
        Assert.Equal(expectedKind, tokens[0].Kind);
        Assert.Equal(TokenKind.EndOfFile, tokens[1].Kind);
    }

    [Theory]
    [InlineData("by", TokenKind.ByKeyword)]
    [InlineData("extension", TokenKind.ExtensionKeyword)]
    [InlineData("field", TokenKind.FieldKeyword)]
    [InlineData("infix", TokenKind.InfixKeyword)]
    [InlineData("it", TokenKind.ItKeyword)]
    [InlineData("vararg", TokenKind.VarargKeyword)]
    public void SoftKeyword_IsRecognizedAsKeyword(string keyword, Enum expectedKind)
    {
        var tokens = Tokenize(keyword);

        Assert.Equal(2, tokens.Count);
        Assert.Equal(expectedKind, tokens[0].Kind);
    }

    [Theory]
    [InlineData("functionName")]
    [InlineData("className")]
    [InlineData("letVar")]
    [InlineData("ifCondition")]
    [InlineData("funcMain")]
    public void IdentifierStartingWithKeyword_IsIdentifier(string identifier)
    {
        var tokens = Tokenize(identifier);

        Assert.Equal(2, tokens.Count);
        Assert.Equal(TokenKind.Identifier, tokens[0].Kind);
    }

    [Theory]
    [InlineData("async")]
    [InlineData("await")]
    [InlineData("yield")]
    [InlineData("myVar")]
    [InlineData("_private")]
    [InlineData("camelCase")]
    [InlineData("PascalCase")]
    [InlineData("snake_case")]
    [InlineData("x")]
    [InlineData("x1")]
    [InlineData("_")]
    [InlineData("__test__")]
    [InlineData("日本語")]
    [InlineData("Class")]
    [InlineData("TRUE")]
    public void ValidIdentifier_IsRecognized(string identifier)
    {
        var tokens = Tokenize(identifier);

        Assert.Equal(2, tokens.Count);
        Assert.Equal(TokenKind.Identifier, tokens[0].Kind);
    }

    [Fact]
    public void MultipleKeywords_AreRecognized()
    {
        var tokens = Tokenize("func Main if else");

        Assert.Equal(5, tokens.Count);
        Assert.Equal(TokenKind.FuncKeyword, tokens[0].Kind);
        Assert.Equal(TokenKind.Identifier, tokens[1].Kind);
        Assert.Equal(TokenKind.IfKeyword, tokens[2].Kind);
        Assert.Equal(TokenKind.ElseKeyword, tokens[3].Kind);
        Assert.Equal(TokenKind.EndOfFile, tokens[4].Kind);
    }
}

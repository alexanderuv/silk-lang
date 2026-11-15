using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;

namespace Silk.Compiler.Syntax;

/// <summary>
/// Base class for visitors that traverse the AST without returning a value.
/// </summary>
internal abstract class SyntaxNodeVisitor
{
    /// <summary>
    /// Default visit method called when a specific visit method is not overridden.
    /// </summary>
    public virtual void DefaultVisit(SyntaxNode node) { }

    // Expressions
    public virtual void VisitLiteralExpression(LiteralExpression node) => DefaultVisit(node);
    public virtual void VisitIdentifierExpression(IdentifierExpression node) => DefaultVisit(node);
    public virtual void VisitBinaryExpression(BinaryExpression node) => DefaultVisit(node);
    public virtual void VisitBinaryOperator(BinaryOperator node) => DefaultVisit(node);
    public virtual void VisitUnaryExpression(UnaryExpression node) => DefaultVisit(node);
    public virtual void VisitParenthesizedExpression(ParenthesizedExpression node) => DefaultVisit(node);
    public virtual void VisitIfExpression(IfExpression node) => DefaultVisit(node);
    public virtual void VisitTernaryExpression(TernaryExpression node) => DefaultVisit(node);
    public virtual void VisitWhenExpression(WhenExpression node) => DefaultVisit(node);
    public virtual void VisitWhenEntry(WhenEntry node) => DefaultVisit(node);
    public virtual void VisitExpressionWhenCondition(ExpressionWhenCondition node) => DefaultVisit(node);
    public virtual void VisitInWhenCondition(InWhenCondition node) => DefaultVisit(node);
    public virtual void VisitIsWhenCondition(IsWhenCondition node) => DefaultVisit(node);
    public virtual void VisitTryExpression(TryExpression node) => DefaultVisit(node);
    public virtual void VisitCatchClause(CatchClause node) => DefaultVisit(node);
    public virtual void VisitFinallyClause(FinallyClause node) => DefaultVisit(node);
    public virtual void VisitCallExpression(CallExpression node) => DefaultVisit(node);
    public virtual void VisitArgument(Argument node) => DefaultVisit(node);
    public virtual void VisitMemberAccessExpression(MemberAccessExpression node) => DefaultVisit(node);
    public virtual void VisitIndexExpression(IndexExpression node) => DefaultVisit(node);
    public virtual void VisitAsExpression(AsExpression node) => DefaultVisit(node);
    public virtual void VisitIsExpression(IsExpression node) => DefaultVisit(node);
    public virtual void VisitInExpression(InExpression node) => DefaultVisit(node);
    public virtual void VisitRangeExpression(RangeExpression node) => DefaultVisit(node);
    public virtual void VisitLambdaExpression(LambdaExpression node) => DefaultVisit(node);
    public virtual void VisitLambdaParameter(LambdaParameter node) => DefaultVisit(node);
    public virtual void VisitReturnExpression(ReturnExpression node) => DefaultVisit(node);
    public virtual void VisitBreakExpression(BreakExpression node) => DefaultVisit(node);
    public virtual void VisitContinueExpression(ContinueExpression node) => DefaultVisit(node);
    public virtual void VisitThrowExpression(ThrowExpression node) => DefaultVisit(node);
    public virtual void VisitSelfExpression(SelfExpression node) => DefaultVisit(node);
    public virtual void VisitSuperExpression(SuperExpression node) => DefaultVisit(node);
    public virtual void VisitObjectLiteralExpression(ObjectLiteralExpression node) => DefaultVisit(node);
    public virtual void VisitKeyPathExpression(KeyPathExpression node) => DefaultVisit(node);
    public virtual void VisitKeyPathComponent(KeyPathComponent node) => DefaultVisit(node);
    public virtual void VisitStackallocExpression(StackallocExpression node) => DefaultVisit(node);
    public virtual void VisitInterpolatedStringExpression(InterpolatedStringExpression node) => DefaultVisit(node);
    public virtual void VisitInterpolatedStringText(InterpolatedStringText node) => DefaultVisit(node);
    public virtual void VisitInterpolatedStringInterpolation(InterpolatedStringInterpolation node) => DefaultVisit(node);
    public virtual void VisitErrorExpression(ErrorExpression node) => DefaultVisit(node);

    // Statements
    public virtual void VisitExpressionStatement(ExpressionStatement node) => DefaultVisit(node);
    public virtual void VisitAssignmentStatement(AssignmentStatement node) => DefaultVisit(node);
    public virtual void VisitLocalDeclarationStatement(LocalDeclarationStatement node) => DefaultVisit(node);
    public virtual void VisitDeclarationStatement(DeclarationStatement node) => DefaultVisit(node);
    public virtual void VisitForStatement(ForStatement node) => DefaultVisit(node);
    public virtual void VisitDestructuringPattern(DestructuringPattern node) => DefaultVisit(node);
    public virtual void VisitWhileStatement(WhileStatement node) => DefaultVisit(node);
    public virtual void VisitDoWhileStatement(DoWhileStatement node) => DefaultVisit(node);
    public virtual void VisitBlock(Block node) => DefaultVisit(node);

    // Declarations
    public virtual void VisitFunctionDeclaration(FunctionDeclaration node) => DefaultVisit(node);
    public virtual void VisitBlockFunctionBody(BlockFunctionBody node) => DefaultVisit(node);
    public virtual void VisitExpressionFunctionBody(ExpressionFunctionBody node) => DefaultVisit(node);
    public virtual void VisitPropertyDeclaration(PropertyDeclaration node) => DefaultVisit(node);
    public virtual void VisitPropertyAccessors(PropertyAccessors node) => DefaultVisit(node);
    public virtual void VisitPropertyAccessor(PropertyAccessor node) => DefaultVisit(node);
    public virtual void VisitClassDeclaration(ClassDeclaration node) => DefaultVisit(node);
    public virtual void VisitStructDeclaration(StructDeclaration node) => DefaultVisit(node);
    public virtual void VisitInterfaceDeclaration(InterfaceDeclaration node) => DefaultVisit(node);
    public virtual void VisitObjectDeclaration(ObjectDeclaration node) => DefaultVisit(node);
    public virtual void VisitExtensionDeclaration(ExtensionDeclaration node) => DefaultVisit(node);
    public virtual void VisitEnumDeclaration(EnumDeclaration node) => DefaultVisit(node);
    public virtual void VisitEnumMember(EnumMember node) => DefaultVisit(node);
    public virtual void VisitSubscriptDeclaration(SubscriptDeclaration node) => DefaultVisit(node);
    public virtual void VisitInitializerDeclaration(InitializerDeclaration node) => DefaultVisit(node);
    public virtual void VisitInitializerDelegation(InitializerDelegation node) => DefaultVisit(node);
    public virtual void VisitDeinitializerDeclaration(DeinitializerDeclaration node) => DefaultVisit(node);

    // Types
    public virtual void VisitSimpleTypeSyntax(SimpleTypeSyntax node) => DefaultVisit(node);
    public virtual void VisitQualifiedTypeSyntax(QualifiedTypeSyntax node) => DefaultVisit(node);
    public virtual void VisitNullableTypeSyntax(NullableTypeSyntax node) => DefaultVisit(node);
    public virtual void VisitFunctionTypeSyntax(FunctionTypeSyntax node) => DefaultVisit(node);
    public virtual void VisitParenthesizedTypeSyntax(ParenthesizedTypeSyntax node) => DefaultVisit(node);
    public virtual void VisitErrorTypeSyntax(ErrorTypeSyntax node) => DefaultVisit(node);

    // Other
    public virtual void VisitCompilationUnit(CompilationUnit node) => DefaultVisit(node);
    public virtual void VisitNamespaceDirective(NamespaceDirective node) => DefaultVisit(node);
    public virtual void VisitImportDirective(ImportDirective node) => DefaultVisit(node);
    public virtual void VisitQualifiedName(QualifiedName node) => DefaultVisit(node);
    public virtual void VisitParameter(Parameter node) => DefaultVisit(node);
    public virtual void VisitTypeParameter(TypeParameter node) => DefaultVisit(node);
    public virtual void VisitTypeParameterList(TypeParameterList node) => DefaultVisit(node);
    public virtual void VisitTypeArgumentList(TypeArgumentList node) => DefaultVisit(node);
    public virtual void VisitTypeConstraintClause(TypeConstraintClause node) => DefaultVisit(node);
    public virtual void VisitTypeConstraint(TypeConstraint node) => DefaultVisit(node);
    public virtual void VisitModifier(Modifier node) => DefaultVisit(node);
    public virtual void VisitPrimaryConstructor(PrimaryConstructor node) => DefaultVisit(node);
    public virtual void VisitPrimaryConstructorParameter(PrimaryConstructorParameter node) => DefaultVisit(node);
    public virtual void VisitConstructorDelegation(ConstructorDelegation node) => DefaultVisit(node);
    public virtual void VisitInterfaceDelegation(InterfaceDelegation node) => DefaultVisit(node);
    public virtual void VisitErrorNode(ErrorNode node) => DefaultVisit(node);
}

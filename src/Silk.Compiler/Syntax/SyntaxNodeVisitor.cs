using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;

namespace Silk.Compiler.Syntax;

/// <summary>
/// Base class for visitors that traverse the AST and return a value.
/// </summary>
/// <typeparam name="T">The type of value returned by the visitor.</typeparam>
internal abstract class SyntaxNodeVisitor<T>
{
    /// <summary>
    /// Default visit method called when a specific visit method is not overridden.
    /// </summary>
    public virtual T? DefaultVisit(SyntaxNode node) => default;

    // Expressions
    public virtual T? VisitLiteralExpression(LiteralExpression node) => DefaultVisit(node);
    public virtual T? VisitIdentifierExpression(IdentifierExpression node) => DefaultVisit(node);
    public virtual T? VisitBinaryExpression(BinaryExpression node) => DefaultVisit(node);
    public virtual T? VisitBinaryOperator(BinaryOperator node) => DefaultVisit(node);
    public virtual T? VisitUnaryExpression(UnaryExpression node) => DefaultVisit(node);
    public virtual T? VisitParenthesizedExpression(ParenthesizedExpression node) => DefaultVisit(node);
    public virtual T? VisitIfExpression(IfExpression node) => DefaultVisit(node);
    public virtual T? VisitTernaryExpression(TernaryExpression node) => DefaultVisit(node);
    public virtual T? VisitWhenExpression(WhenExpression node) => DefaultVisit(node);
    public virtual T? VisitWhenEntry(WhenEntry node) => DefaultVisit(node);
    public virtual T? VisitExpressionWhenCondition(ExpressionWhenCondition node) => DefaultVisit(node);
    public virtual T? VisitInWhenCondition(InWhenCondition node) => DefaultVisit(node);
    public virtual T? VisitIsWhenCondition(IsWhenCondition node) => DefaultVisit(node);
    public virtual T? VisitTryExpression(TryExpression node) => DefaultVisit(node);
    public virtual T? VisitCatchClause(CatchClause node) => DefaultVisit(node);
    public virtual T? VisitFinallyClause(FinallyClause node) => DefaultVisit(node);
    public virtual T? VisitCallExpression(CallExpression node) => DefaultVisit(node);
    public virtual T? VisitArgument(Argument node) => DefaultVisit(node);
    public virtual T? VisitMemberAccessExpression(MemberAccessExpression node) => DefaultVisit(node);
    public virtual T? VisitImplicitMemberExpression(ImplicitMemberExpression node) => DefaultVisit(node);
    public virtual T? VisitIndexExpression(IndexExpression node) => DefaultVisit(node);
    public virtual T? VisitAsExpression(AsExpression node) => DefaultVisit(node);
    public virtual T? VisitIsExpression(IsExpression node) => DefaultVisit(node);
    public virtual T? VisitInExpression(InExpression node) => DefaultVisit(node);
    public virtual T? VisitRangeExpression(RangeExpression node) => DefaultVisit(node);
    public virtual T? VisitLambdaExpression(LambdaExpression node) => DefaultVisit(node);
    public virtual T? VisitLambdaParameter(LambdaParameter node) => DefaultVisit(node);
    public virtual T? VisitReturnExpression(ReturnExpression node) => DefaultVisit(node);
    public virtual T? VisitBreakExpression(BreakExpression node) => DefaultVisit(node);
    public virtual T? VisitContinueExpression(ContinueExpression node) => DefaultVisit(node);
    public virtual T? VisitThrowExpression(ThrowExpression node) => DefaultVisit(node);
    public virtual T? VisitSelfExpression(SelfExpression node) => DefaultVisit(node);
    public virtual T? VisitSuperExpression(SuperExpression node) => DefaultVisit(node);
    public virtual T? VisitObjectLiteralExpression(ObjectLiteralExpression node) => DefaultVisit(node);
    public virtual T? VisitKeyPathExpression(KeyPathExpression node) => DefaultVisit(node);
    public virtual T? VisitKeyPathComponent(KeyPathComponent node) => DefaultVisit(node);
    public virtual T? VisitStackallocExpression(StackallocExpression node) => DefaultVisit(node);
    public virtual T? VisitInterpolatedStringExpression(InterpolatedStringExpression node) => DefaultVisit(node);
    public virtual T? VisitInterpolatedStringText(InterpolatedStringText node) => DefaultVisit(node);
    public virtual T? VisitInterpolatedStringInterpolation(InterpolatedStringInterpolation node) => DefaultVisit(node);
    public virtual T? VisitErrorExpression(ErrorExpression node) => DefaultVisit(node);

    // Statements
    public virtual T? VisitExpressionStatement(ExpressionStatement node) => DefaultVisit(node);
    public virtual T? VisitAssignmentStatement(AssignmentStatement node) => DefaultVisit(node);
    public virtual T? VisitLocalDeclarationStatement(LocalDeclarationStatement node) => DefaultVisit(node);
    public virtual T? VisitDeclarationStatement(DeclarationStatement node) => DefaultVisit(node);
    public virtual T? VisitForStatement(ForStatement node) => DefaultVisit(node);
    public virtual T? VisitDestructuringPattern(DestructuringPattern node) => DefaultVisit(node);
    public virtual T? VisitWhileStatement(WhileStatement node) => DefaultVisit(node);
    public virtual T? VisitDoWhileStatement(DoWhileStatement node) => DefaultVisit(node);
    public virtual T? VisitBlock(Block node) => DefaultVisit(node);

    // Declarations
    public virtual T? VisitFunctionDeclaration(FunctionDeclaration node) => DefaultVisit(node);
    public virtual T? VisitExplicitInterface(ExplicitInterface node) => DefaultVisit(node);
    public virtual T? VisitBlockFunctionBody(BlockFunctionBody node) => DefaultVisit(node);
    public virtual T? VisitExpressionFunctionBody(ExpressionFunctionBody node) => DefaultVisit(node);
    public virtual T? VisitPropertyDeclaration(PropertyDeclaration node) => DefaultVisit(node);
    public virtual T? VisitPropertyAccessors(PropertyAccessors node) => DefaultVisit(node);
    public virtual T? VisitPropertyAccessor(PropertyAccessor node) => DefaultVisit(node);
    public virtual T? VisitSetterParameter(SetterParameter node) => DefaultVisit(node);
    public virtual T? VisitClassDeclaration(ClassDeclaration node) => DefaultVisit(node);
    public virtual T? VisitStructDeclaration(StructDeclaration node) => DefaultVisit(node);
    public virtual T? VisitInterfaceDeclaration(InterfaceDeclaration node) => DefaultVisit(node);
    public virtual T? VisitObjectDeclaration(ObjectDeclaration node) => DefaultVisit(node);
    public virtual T? VisitExtensionDeclaration(ExtensionDeclaration node) => DefaultVisit(node);
    public virtual T? VisitEnumDeclaration(EnumDeclaration node) => DefaultVisit(node);
    public virtual T? VisitEnumMember(EnumMember node) => DefaultVisit(node);
    public virtual T? VisitSubscriptDeclaration(SubscriptDeclaration node) => DefaultVisit(node);
    public virtual T? VisitInitializerBlock(InitializerBlock node) => DefaultVisit(node);
    public virtual T? VisitConstructorDeclaration(ConstructorDeclaration node) => DefaultVisit(node);

    // Types
    public virtual T? VisitSimpleTypeSyntax(SimpleTypeSyntax node) => DefaultVisit(node);
    public virtual T? VisitQualifiedTypeSyntax(QualifiedTypeSyntax node) => DefaultVisit(node);
    public virtual T? VisitNullableTypeSyntax(NullableTypeSyntax node) => DefaultVisit(node);
    public virtual T? VisitFunctionTypeSyntax(FunctionTypeSyntax node) => DefaultVisit(node);
    public virtual T? VisitParenthesizedTypeSyntax(ParenthesizedTypeSyntax node) => DefaultVisit(node);

    // Other
    public virtual T? VisitCompilationUnit(CompilationUnit node) => DefaultVisit(node);
    public virtual T? VisitNamespaceDirective(NamespaceDirective node) => DefaultVisit(node);
    public virtual T? VisitImportDirective(ImportDirective node) => DefaultVisit(node);
    public virtual T? VisitQualifiedName(QualifiedName node) => DefaultVisit(node);
    public virtual T? VisitParameter(Parameter node) => DefaultVisit(node);
    public virtual T? VisitTypeParameter(TypeParameter node) => DefaultVisit(node);
    public virtual T? VisitTypeParameterList(TypeParameterList node) => DefaultVisit(node);
    public virtual T? VisitTypeArgumentList(TypeArgumentList node) => DefaultVisit(node);
    public virtual T? VisitTypeConstraintClause(TypeConstraintClause node) => DefaultVisit(node);
    public virtual T? VisitTypeConstraint(TypeConstraint node) => DefaultVisit(node);
    public virtual T? VisitModifier(Modifier node) => DefaultVisit(node);
    public virtual T? VisitPrimaryConstructor(PrimaryConstructor node) => DefaultVisit(node);
    public virtual T? VisitPrimaryConstructorParameter(PrimaryConstructorParameter node) => DefaultVisit(node);
    public virtual T? VisitConstructorCall(ConstructorCall node) => DefaultVisit(node);
    public virtual T? VisitConstructorDelegation(ConstructorDelegation node) => DefaultVisit(node);
    public virtual T? VisitInterfaceDelegation(InterfaceDelegation node) => DefaultVisit(node);
    public virtual T? VisitErrorNode(ErrorNode node) => DefaultVisit(node);
}

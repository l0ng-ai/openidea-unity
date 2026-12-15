using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace OpenIdea.Unity.Analyzers
{
	internal static class NullabilityRefactoringHelpers
	{
		public static bool IsNullableAnnotationEnabled(SemanticModel semanticModel, int position)
		{
			var context = semanticModel.GetNullableContext(position);
			return (context & NullableContext.AnnotationsEnabled) != 0;
		}

		public static bool IsEligibleNullableType(TypeSyntax type, SemanticModel semanticModel, CancellationToken cancellationToken)
		{
			if (type == null || type.IsVar)
				return false;
			if (type is NullableTypeSyntax || type is RefTypeSyntax || type is PointerTypeSyntax || type is FunctionPointerTypeSyntax)
				return false;
			if (type.Parent is NullableTypeSyntax nullable && nullable.ElementType == type)
				return false;
			if (!IsValidAnnotationPosition(type))
				return false;
			if (!IsNullableAnnotationEnabled(semanticModel, type.SpanStart))
				return false;

			return IsNonNullableReferenceType(type, semanticModel, cancellationToken);
		}

		public static bool IsEligibleInitializerType(TypeSyntax type, SemanticModel semanticModel, CancellationToken cancellationToken)
		{
			if (type == null || type.IsVar)
				return false;
			if (type is NullableTypeSyntax || type is RefTypeSyntax || type is PointerTypeSyntax || type is FunctionPointerTypeSyntax)
				return false;
			if (type.Parent is NullableTypeSyntax nullable && nullable.ElementType == type)
				return false;

			return IsNonNullableReferenceType(type, semanticModel, cancellationToken);
		}

		static bool IsNonNullableReferenceType(TypeSyntax type, SemanticModel semanticModel, CancellationToken cancellationToken)
		{
			var symbol = semanticModel.GetTypeInfo(type, cancellationToken).Type;
			if (symbol == null || symbol.TypeKind == TypeKind.Error)
				return false;
			if (!symbol.IsReferenceType)
				return false;
			if (symbol.NullableAnnotation == NullableAnnotation.Annotated)
				return false;
			return true;
		}

		public static TypeSyntax FindTargetType(SyntaxNode root, TextSpan span)
		{
			if (span.Length == 0)
			{
				var token = root.FindToken(span.Start);
				return token.Parent?.AncestorsAndSelf().OfType<TypeSyntax>().FirstOrDefault();
			}

			var node = root.FindNode(span, getInnermostNodeForTie: true);
			if (node is TypeSyntax type)
				return type;

			var enclosingType = node.Ancestors().OfType<TypeSyntax>().FirstOrDefault();
			if (enclosingType != null)
				return enclosingType;

			return node.DescendantNodes()
				.OfType<TypeSyntax>()
				.Where(candidate => Intersects(candidate.Span, span))
				.OrderBy(candidate => candidate.Span.Start)
				.ThenBy(candidate => candidate.Span.Length)
				.FirstOrDefault();
		}

		static bool IsValidAnnotationPosition(TypeSyntax type)
		{
			var parent = type.Parent;
			if (parent is QualifiedNameSyntax qualified && (qualified.Left == type || qualified.Right == type))
				return false;
			if (parent is AliasQualifiedNameSyntax)
				return false;
			if (parent is NullableTypeSyntax || parent is PointerTypeSyntax)
				return false;
			if (parent is RefTypeSyntax refType)
				return IsValidAnnotationPosition(refType);
			if (parent is ArrayTypeSyntax array && array.ElementType == type)
				return IsValidAnnotationPosition(array);
			if (parent is TypeArgumentListSyntax)
			{
				var outermost = parent.Ancestors().OfType<TypeSyntax>().LastOrDefault();
				return outermost != null && IsValidAnnotationPosition(outermost);
			}

			if (parent is VariableDeclarationSyntax variable)
				return variable.Type == type;
			if (parent is PropertyDeclarationSyntax property)
				return property.Type == type;
			if (parent is ParameterSyntax parameter)
				return parameter.Type == type;
			if (parent is MethodDeclarationSyntax method)
				return method.ReturnType == type;
			if (parent is LocalFunctionStatementSyntax localFunction)
				return localFunction.ReturnType == type;
			if (parent is DelegateDeclarationSyntax @delegate)
				return @delegate.ReturnType == type;
			if (parent is OperatorDeclarationSyntax @operator)
				return @operator.ReturnType == type;
			if (parent is ConversionOperatorDeclarationSyntax conversion)
				return conversion.Type == type;
			if (parent is CastExpressionSyntax cast)
				return cast.Type == type;
			if (parent is DefaultExpressionSyntax defaultExpression)
				return defaultExpression.Type == type;
			if (parent is DeclarationExpressionSyntax declaration)
				return declaration.Type == type;
			if (parent is ForEachStatementSyntax forEach)
				return forEach.Type == type;
			if (parent is CatchDeclarationSyntax catchDeclaration)
				return catchDeclaration.Type == type;

			return false;
		}

		public static bool Contains(TextSpan outer, TextSpan inner)
		{
			return outer.Start <= inner.Start && outer.End >= inner.End;
		}

		public static bool Intersects(TextSpan first, TextSpan second)
		{
			if (first.Length == 0)
				return second.Start <= first.Start && first.Start <= second.End;
			if (second.Length == 0)
				return first.Start <= second.Start && second.Start <= first.End;
			return first.Start < second.End && second.Start < first.End;
		}
	}
}

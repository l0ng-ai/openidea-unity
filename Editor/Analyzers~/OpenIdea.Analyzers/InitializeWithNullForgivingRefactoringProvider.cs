using System.Collections.Generic;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeRefactorings;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;
using Microsoft.CodeAnalysis.Text;

namespace OpenIdea.Unity.Analyzers
{
	/// <summary>
	/// Offers "Initialize with null-forgiving operator" on uninitialized non-nullable reference
	/// fields, locals and auto-properties.
	/// </summary>
	[ExportCodeRefactoringProvider(LanguageNames.CSharp, Name = nameof(InitializeWithNullForgivingRefactoringProvider)), Shared]
	public sealed class InitializeWithNullForgivingRefactoringProvider : CodeRefactoringProvider
	{
		public const string Title = "Initialize with null-forgiving operator";
		const string EquivalenceKey = "OpenIdea.Nullable.InitializeWithNullForgiving";

		sealed class Target
		{
			public Target(TextSpan span, bool isProperty)
			{
				Span = span;
				IsProperty = isProperty;
			}

			public TextSpan Span { get; }

			public bool IsProperty { get; }
		}

		public override async Task ComputeRefactoringsAsync(CodeRefactoringContext context)
		{
			var document = context.Document;
			var cancellationToken = context.CancellationToken;
			var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
			if (root == null)
				return;

			var semanticModel = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
			if (semanticModel == null)
				return;

			var span = context.Span;
			var targets = new List<Target>();

			foreach (var property in root.DescendantNodes().OfType<PropertyDeclarationSyntax>())
			{
				if (!NullabilityRefactoringHelpers.Intersects(property.Span, span))
					continue;
				if (!IsEligibleProperty(property, semanticModel, cancellationToken))
					continue;
				targets.Add(new Target(property.Span, true));
			}

			foreach (var field in root.DescendantNodes().OfType<FieldDeclarationSyntax>())
			{
				if (!NullabilityRefactoringHelpers.Intersects(field.Span, span))
					continue;
				if (!NullabilityRefactoringHelpers.IsEligibleInitializerType(field.Declaration.Type, semanticModel, cancellationToken))
					continue;
				var declarator = SelectDeclarator(field.Declaration.Variables, span);
				if (declarator != null)
					targets.Add(new Target(declarator.Span, false));
			}

			foreach (var local in root.DescendantNodes().OfType<LocalDeclarationStatementSyntax>())
			{
				if (!NullabilityRefactoringHelpers.Intersects(local.Span, span))
					continue;
				if (local.Modifiers.Any(SyntaxKind.ConstKeyword))
					continue;
				if (!NullabilityRefactoringHelpers.IsEligibleInitializerType(local.Declaration.Type, semanticModel, cancellationToken))
					continue;
				var declarator = SelectDeclarator(local.Declaration.Variables, span);
				if (declarator != null)
					targets.Add(new Target(declarator.Span, false));
			}

			var target = targets
				.OrderBy(candidate => NullabilityRefactoringHelpers.Contains(candidate.Span, span) ? 0 : 1)
				.ThenBy(candidate => candidate.Span.Start)
				.ThenBy(candidate => candidate.Span.Length)
				.FirstOrDefault();
			if (target == null)
				return;

			var targetSpan = target.Span;
			var isProperty = target.IsProperty;
			context.RegisterRefactoring(CodeAction.Create(
				Title,
				token => InitializeAsync(document, targetSpan, isProperty, token),
				EquivalenceKey));
		}

		static VariableDeclaratorSyntax SelectDeclarator(SeparatedSyntaxList<VariableDeclaratorSyntax> variables, TextSpan span)
		{
			var intersecting = variables.Where(variable => NullabilityRefactoringHelpers.Intersects(variable.Span, span)).ToList();
			if (intersecting.Count > 0)
				return intersecting.FirstOrDefault(variable => variable.Initializer == null);
			return variables.FirstOrDefault(variable => variable.Initializer == null);
		}

		static bool IsEligibleProperty(PropertyDeclarationSyntax property, SemanticModel semanticModel, CancellationToken cancellationToken)
		{
			if (property.Initializer != null || property.ExpressionBody != null || property.AccessorList == null)
				return false;
			if (property.Modifiers.Any(SyntaxKind.AbstractKeyword) || property.Modifiers.Any(SyntaxKind.ExternKeyword))
				return false;
			if (property.Parent is InterfaceDeclarationSyntax)
				return false;
			if (property.AccessorList.Accessors.Count == 0)
				return false;
			foreach (var accessor in property.AccessorList.Accessors)
			{
				if (accessor.Body != null || accessor.ExpressionBody != null)
					return false;
			}
			return NullabilityRefactoringHelpers.IsEligibleInitializerType(property.Type, semanticModel, cancellationToken);
		}

		static async Task<Document> InitializeAsync(Document document, TextSpan targetSpan, bool isProperty, CancellationToken cancellationToken)
		{
			var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
			if (root == null)
				return document;

			SyntaxNode newRoot;
			if (isProperty)
			{
				var property = root.DescendantNodes()
					.OfType<PropertyDeclarationSyntax>()
					.FirstOrDefault(candidate => candidate.Span == targetSpan);
				if (property == null || property.AccessorList == null)
					return document;

				var trailingTrivia = property.AccessorList.GetTrailingTrivia();
				var accessorList = property.AccessorList.WithTrailingTrivia(SyntaxTriviaList.Empty);
				var semicolon = property.SemicolonToken.IsKind(SyntaxKind.SemicolonToken) && !property.SemicolonToken.IsMissing
					? property.SemicolonToken
					: SyntaxFactory.Token(SyntaxKind.SemicolonToken);
				semicolon = semicolon.WithTrailingTrivia(trailingTrivia);

				var updated = property
					.WithAccessorList(accessorList)
					.WithInitializer(CreateNullForgivingInitializer())
					.WithSemicolonToken(semicolon)
					.WithAdditionalAnnotations(Formatter.Annotation);
				newRoot = root.ReplaceNode(property, updated);
			}
			else
			{
				var declarator = root.DescendantNodes()
					.OfType<VariableDeclaratorSyntax>()
					.FirstOrDefault(candidate => candidate.Span == targetSpan && candidate.Initializer == null);
				if (declarator == null)
					return document;

				var trailingTrivia = declarator.Identifier.TrailingTrivia;
				var identifier = declarator.Identifier.WithTrailingTrivia(SyntaxTriviaList.Empty);
				var initializer = CreateNullForgivingInitializer();
				if (trailingTrivia.Count > 0)
					initializer = initializer.WithTrailingTrivia(trailingTrivia);

				var updated = declarator
					.WithIdentifier(identifier)
					.WithInitializer(initializer)
					.WithAdditionalAnnotations(Formatter.Annotation);
				newRoot = root.ReplaceNode(declarator, updated);
			}

			var newDocument = document.WithSyntaxRoot(newRoot);
			return await Formatter.FormatAsync(newDocument, Formatter.Annotation, cancellationToken: cancellationToken).ConfigureAwait(false);
		}

		static EqualsValueClauseSyntax CreateNullForgivingInitializer()
		{
			var expression = SyntaxFactory.PostfixUnaryExpression(
				SyntaxKind.SuppressNullableWarningExpression,
				SyntaxFactory.LiteralExpression(SyntaxKind.NullLiteralExpression));
			return SyntaxFactory.EqualsValueClause(expression)
				.WithEqualsToken(SyntaxFactory.Token(SyntaxKind.EqualsToken).WithLeadingTrivia(SyntaxFactory.Space));
		}
	}
}

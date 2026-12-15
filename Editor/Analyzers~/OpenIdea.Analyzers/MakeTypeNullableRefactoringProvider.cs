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
	/// Offers "Make type nullable" on a non-nullable reference type in a nullable annotations context.
	/// </summary>
	[ExportCodeRefactoringProvider(LanguageNames.CSharp, Name = nameof(MakeTypeNullableRefactoringProvider)), Shared]
	public sealed class MakeTypeNullableRefactoringProvider : CodeRefactoringProvider
	{
		public const string Title = "Make type nullable";
		const string EquivalenceKey = "OpenIdea.Nullable.MakeTypeNullable";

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
			var type = NullabilityRefactoringHelpers.FindTargetType(root, span);
			if (type == null || !NullabilityRefactoringHelpers.IsEligibleNullableType(type, semanticModel, cancellationToken))
			{
				// A selection covering more than one syntax node (for example a whole declaration or file)
				// targets the first eligible type inside it.
				if (span.Length == 0 || (type != null && NullabilityRefactoringHelpers.Contains(type.Span, span)))
					return;

				type = root.DescendantNodes()
					.OfType<TypeSyntax>()
					.Where(candidate => NullabilityRefactoringHelpers.Intersects(candidate.Span, span))
					.OrderBy(candidate => candidate.Span.Start)
					.ThenBy(candidate => candidate.Span.Length)
					.FirstOrDefault(candidate => NullabilityRefactoringHelpers.IsEligibleNullableType(candidate, semanticModel, cancellationToken));
				if (type == null)
					return;
			}

			var typeSpan = type.Span;
			var typeKind = type.RawKind;
			context.RegisterRefactoring(CodeAction.Create(
				Title,
				token => MakeNullableAsync(document, typeSpan, typeKind, token),
				EquivalenceKey));
		}

		static async Task<Document> MakeNullableAsync(Document document, TextSpan typeSpan, int typeKind, CancellationToken cancellationToken)
		{
			var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
			if (root == null)
				return document;

			var type = root.DescendantNodes()
				.OfType<TypeSyntax>()
				.FirstOrDefault(candidate => candidate.Span == typeSpan && candidate.RawKind == typeKind);
			if (type == null)
				return document;

			var nullableType = SyntaxFactory.NullableType(
					type.WithoutTrivia(),
					SyntaxFactory.Token(SyntaxKind.QuestionToken))
				.WithTriviaFrom(type)
				.WithAdditionalAnnotations(Formatter.Annotation);

			var newRoot = root.ReplaceNode(type, nullableType);
			var newDocument = document.WithSyntaxRoot(newRoot);
			return await Formatter.FormatAsync(newDocument, Formatter.Annotation, cancellationToken: cancellationToken).ConfigureAwait(false);
		}
	}
}

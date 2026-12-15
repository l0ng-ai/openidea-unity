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

namespace OpenIdea.Unity.Analyzers
{
	/// <summary>
	/// Offers "Add namespace" / "Change namespace" refactorings using the namespace Unity derives from
	/// the script's nearest .asmdef (its rootNamespace and relative folders), instead of the project or
	/// repository folder layout.
	/// </summary>
	[ExportCodeRefactoringProvider(LanguageNames.CSharp, Name = nameof(AsmdefNamespaceRefactoringProvider)), Shared]
	public sealed class AsmdefNamespaceRefactoringProvider : CodeRefactoringProvider
	{
		public const string AddTitleFormat = "Add namespace '{0}' (asmdef)";
		public const string ChangeTitleFormat = "Change namespace to '{0}' (asmdef)";

		public override async Task ComputeRefactoringsAsync(CodeRefactoringContext context)
		{
			var document = context.Document;
			var cancellationToken = context.CancellationToken;

			var resolution = AsmdefNamespaceResolver.FindForSourceFile(document.FilePath);
			if (resolution == null || string.IsNullOrEmpty(resolution.ExpectedNamespace))
				return;

			var expected = resolution.ExpectedNamespace;
			var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) as CompilationUnitSyntax;
			if (root == null)
				return;

			var namespaces = root.Members.OfType<NamespaceDeclarationSyntax>().ToArray();
			if (namespaces.Length == 0)
			{
				if (root.Members.Count == 0)
					return;

				var title = string.Format(AddTitleFormat, expected);
				context.RegisterRefactoring(CodeAction.Create(
					title,
					token => AddNamespaceAsync(document, expected, token),
					"OpenIdea.AsmdefNamespace.Add." + expected));
				return;
			}

			if (namespaces.All(ns => NameMatches(ns.Name, expected)))
				return;

			var changeTitle = string.Format(ChangeTitleFormat, expected);
			context.RegisterRefactoring(CodeAction.Create(
				changeTitle,
				token => ChangeNamespaceAsync(document, expected, token),
				"OpenIdea.AsmdefNamespace.Change." + expected));
		}

		static bool NameMatches(NameSyntax name, string expected)
		{
			return string.Equals(NormalizeName(name.ToString()), expected, System.StringComparison.Ordinal);
		}

		static string NormalizeName(string name)
		{
			// Roslyn's ToString() can keep whitespace between dotted identifiers.
			var builder = new System.Text.StringBuilder(name.Length);
			foreach (var character in name)
			{
				if (!char.IsWhiteSpace(character))
					builder.Append(character);
			}
			return builder.ToString();
		}

		static async Task<Document> AddNamespaceAsync(Document document, string expected, CancellationToken cancellationToken)
		{
			var root = (CompilationUnitSyntax)await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
			var members = root.Members;
			if (members.Count == 0)
				return document;

			var declaration = SyntaxFactory.NamespaceDeclaration(
					SyntaxFactory.ParseName(expected),
					SyntaxFactory.List<ExternAliasDirectiveSyntax>(),
					SyntaxFactory.List<UsingDirectiveSyntax>(),
					members)
				.WithAdditionalAnnotations(Formatter.Annotation);

			var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
			if (text.Length > 0 && text[text.Length - 1] == '\n')
			{
				var newline = text.ToString().Contains("\r\n") ? "\r\n" : "\n";
				declaration = declaration.WithTrailingTrivia(SyntaxFactory.EndOfLine(newline));
			}

			var newRoot = root.WithMembers(SyntaxFactory.SingletonList<MemberDeclarationSyntax>(declaration));
			var newDocument = document.WithSyntaxRoot(newRoot);
			return await Formatter.FormatAsync(newDocument, Formatter.Annotation, cancellationToken: cancellationToken).ConfigureAwait(false);
		}

		static async Task<Document> ChangeNamespaceAsync(Document document, string expected, CancellationToken cancellationToken)
		{
			var root = (CompilationUnitSyntax)await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
			var declarations = root.Members.OfType<NamespaceDeclarationSyntax>().ToArray();
			if (declarations.Length == 0)
				return document;

			var changed = root.ReplaceNodes(
				declarations.Where(ns => !NameMatches(ns.Name, expected)),
				(original, rewritten) =>
				{
					var originalNamespace = (NamespaceDeclarationSyntax)original;
					var name = SyntaxFactory.ParseName(expected).WithTriviaFrom(originalNamespace.Name);
					return ((NamespaceDeclarationSyntax)rewritten).WithName(name);
				});

			var newDocument = document.WithSyntaxRoot(changed);
			return await Formatter.FormatAsync(newDocument, Formatter.Annotation, cancellationToken: cancellationToken).ConfigureAwait(false);
		}
	}
}

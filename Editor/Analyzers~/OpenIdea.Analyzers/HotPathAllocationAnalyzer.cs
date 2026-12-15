using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace OpenIdea.Unity.Analyzers
{
	/// <summary>
	/// Reports allocations in Unity's per-frame message methods (Update, FixedUpdate, LateUpdate and OnGUI):
	/// delegates/lambdas, foreach over an interface-typed enumerable, and boxing conversions of value types.
	/// </summary>
	[DiagnosticAnalyzer(LanguageNames.CSharp)]
	public sealed class HotPathAllocationAnalyzer : DiagnosticAnalyzer
	{
		public const string DelegateAllocationId = "OI0001";
		public const string InterfaceForeachId = "OI0002";
		public const string BoxingId = "OI0003";

		const string Category = "Performance";

		public static readonly DiagnosticDescriptor DelegateAllocationRule = new DiagnosticDescriptor(
			DelegateAllocationId,
			"Avoid delegate allocation in Unity hot-path methods",
			"Delegate allocation in Unity hot-path method '{0}'",
			Category,
			DiagnosticSeverity.Info,
			isEnabledByDefault: true,
			description: "Lambdas, anonymous methods and method-group conversions allocate delegates. Cache them outside Update, FixedUpdate, LateUpdate and OnGUI.");

		public static readonly DiagnosticDescriptor InterfaceForeachRule = new DiagnosticDescriptor(
			InterfaceForeachId,
			"Avoid foreach over interface-typed enumerable in Unity hot-path methods",
			"foreach over interface-typed enumerable in Unity hot-path method '{0}'",
			Category,
			DiagnosticSeverity.Info,
			isEnabledByDefault: true,
			description: "Iterating an interface-typed enumerable boxes enumerators or adds virtual calls. Iterate a concrete type or array instead.");

		public static readonly DiagnosticDescriptor BoxingRule = new DiagnosticDescriptor(
			BoxingId,
			"Avoid value-type boxing in Unity hot-path methods",
			"Boxing '{0}' in Unity hot-path method '{1}'",
			Category,
			DiagnosticSeverity.Info,
			isEnabledByDefault: true,
			description: "Converting a value type to object, an interface or System.ValueType allocates a boxed copy on the heap. Use a generic overload or avoid the conversion.");

		static readonly HashSet<string> s_HotPathMethods = new HashSet<string>(StringComparer.Ordinal)
		{
			"Update",
			"FixedUpdate",
			"LateUpdate",
			"OnGUI",
		};

		public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
			ImmutableArray.Create(DelegateAllocationRule, InterfaceForeachRule, BoxingRule);

		public override void Initialize(AnalysisContext context)
		{
			if (context == null)
				throw new ArgumentNullException(nameof(context));

			context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
			context.EnableConcurrentExecution();
			context.RegisterSemanticModelAction(AnalyzeSemanticModel);
		}

		static void AnalyzeSemanticModel(SemanticModelAnalysisContext context)
		{
			var cancellationToken = context.CancellationToken;
			var root = context.SemanticModel.SyntaxTree.GetRoot(cancellationToken);
			foreach (var method in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
			{
				if (!s_HotPathMethods.Contains(method.Identifier.ValueText))
					continue;

				AnalyzeHotPathMethod(context, method);
			}
		}

		static void AnalyzeHotPathMethod(SemanticModelAnalysisContext context, MethodDeclarationSyntax method)
		{
			var semanticModel = context.SemanticModel;
			var cancellationToken = context.CancellationToken;
			var methodName = method.Identifier.ValueText;

			foreach (var node in method.DescendantNodes())
			{
				if (node is AnonymousFunctionExpressionSyntax)
				{
					context.ReportDiagnostic(Diagnostic.Create(
						DelegateAllocationRule,
						node.GetLocation(),
						methodName));
				}
				else if (IsMethodGroupConversion(node, semanticModel, cancellationToken))
				{
					context.ReportDiagnostic(Diagnostic.Create(
						DelegateAllocationRule,
						node.GetLocation(),
						methodName));
				}

				if (node is CommonForEachStatementSyntax forEach)
				{
					var collectionType = semanticModel.GetTypeInfo(forEach.Expression, cancellationToken).Type;
					if (IsInterfaceEnumerable(collectionType))
					{
						context.ReportDiagnostic(Diagnostic.Create(
							InterfaceForeachRule,
							forEach.ForEachKeyword.GetLocation(),
							methodName));
					}
				}

				if (node is CastExpressionSyntax cast)
				{
					var operandType = semanticModel.GetTypeInfo(cast.Expression, cancellationToken).Type;
					var castType = semanticModel.GetTypeInfo(cast, cancellationToken).Type;
					if (operandType != null && castType != null
						&& semanticModel.Compilation.ClassifyConversion(operandType, castType).IsBoxing)
					{
						ReportBoxing(context, cast, operandType, methodName);
					}
				}
				else if (node is ExpressionSyntax expression)
				{
					var conversion = semanticModel.GetConversion(expression, cancellationToken);
					if (conversion.IsBoxing)
					{
						var typeInfo = semanticModel.GetTypeInfo(expression, cancellationToken);
						ReportBoxing(context, expression, typeInfo.Type, methodName);
					}
				}
			}
		}

		static void ReportBoxing(SemanticModelAnalysisContext context, SyntaxNode node, ITypeSymbol boxedType, string methodName)
		{
			var typeName = boxedType != null
				? boxedType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)
				: node.ToString();
			context.ReportDiagnostic(Diagnostic.Create(
				BoxingRule,
				node.GetLocation(),
				typeName,
				methodName));
		}

		static bool IsMethodGroupConversion(SyntaxNode node, SemanticModel semanticModel, CancellationToken cancellationToken)
		{
			if (!(node is IdentifierNameSyntax || node is GenericNameSyntax || node is MemberAccessExpressionSyntax))
				return false;

			var typeInfo = semanticModel.GetTypeInfo(node, cancellationToken);
			if (typeInfo.Type != null || typeInfo.ConvertedType?.TypeKind != TypeKind.Delegate)
				return false;

			var symbolInfo = semanticModel.GetSymbolInfo(node, cancellationToken);
			if (symbolInfo.Symbol is IMethodSymbol)
				return true;
			foreach (var candidate in symbolInfo.CandidateSymbols)
			{
				if (candidate is IMethodSymbol)
					return true;
			}
			return false;
		}

		static bool IsInterfaceEnumerable(ITypeSymbol type)
		{
			if (type == null || type.TypeKind != TypeKind.Interface)
				return false;
			if (IsEnumerable(type))
				return true;
			foreach (var candidate in type.AllInterfaces)
			{
				if (IsEnumerable(candidate))
					return true;
			}
			return false;
		}

		static bool IsEnumerable(ITypeSymbol type)
		{
			if (type.SpecialType == SpecialType.System_Collections_IEnumerable)
				return true;
			if (type is INamedTypeSymbol named
				&& named.Name == "IEnumerable"
				&& named.Arity == 1
				&& named.ContainingNamespace?.ToDisplayString() == "System.Collections.Generic")
			{
				return true;
			}
			foreach (var member in type.GetMembers("GetEnumerator"))
			{
				if (member is IMethodSymbol method && !method.IsStatic && method.Parameters.Length == 0)
					return true;
			}
			return false;
		}
	}
}

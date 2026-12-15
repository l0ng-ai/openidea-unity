using System;
using System.IO;
using System.Linq;

namespace OpenIdea.Unity.Editor
{
	/// <summary>One analyzer DLL shipped under <c>Editor/Analyzers~</c>.</summary>
	internal sealed class PackageAnalyzer
	{
		internal PackageAnalyzer(string fileName, string path)
		{
			FileName = fileName;
			Path = path;
		}

		internal string FileName { get; }
		internal string Path { get; }
	}

	/// <summary>
	/// The analyzers shipped with the package under <c>Editor/Analyzers~</c>. Microsoft.Unity.Analyzers
	/// keeps Unity messages and serialized fields from being reported as unused without VS Code; any
	/// future analyzer DLL placed there is discovered and can be injected individually.
	/// </summary>
	internal static class OpenIdeaAnalyzers
	{
		internal const string FileName = "Microsoft.Unity.Analyzers.dll";
		const string AnalyzersRelativeDirectory = "Editor/Analyzers~";

		/// <summary>The analyzer-set switch, kept compatible with the package's earlier preference key.</summary>
		internal static bool Enabled
		{
			get => OpenIdeaSettings.AnalyzerSetEnabled;
			set => OpenIdeaSettings.AnalyzerSetEnabled = value;
		}

		static string PackageRoot()
		{
			var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(OpenIdeaEditor).Assembly);
			return package?.resolvedPath;
		}

		internal static string AnalyzersDirectory()
		{
			var root = PackageRoot();
			if (string.IsNullOrEmpty(root))
				return null;
			var directory = Path.Combine(root, "Editor", "Analyzers~");
			return Directory.Exists(directory) ? directory : null;
		}

		/// <summary>Every analyzer DLL at the root of the package's analyzer folder, sorted by name.</summary>
		internal static PackageAnalyzer[] AvailableAnalyzers()
		{
			var directory = AnalyzersDirectory();
			if (string.IsNullOrEmpty(directory))
				return Array.Empty<PackageAnalyzer>();

			try
			{
				return Directory.GetFiles(directory, "*.dll", SearchOption.TopDirectoryOnly)
					.Select(path => new PackageAnalyzer(Path.GetFileName(path), path))
					.OrderBy(analyzer => analyzer.FileName, StringComparer.OrdinalIgnoreCase)
					.ToArray();
			}
			catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
			{
				return Array.Empty<PackageAnalyzer>();
			}
		}

		/// <summary>The bundled Microsoft.Unity.Analyzers path, or null when this installation doesn't ship it.</summary>
		internal static string BundledPath() => PackagePath(FileName);

		static string PackagePath(string fileName)
		{
			var directory = AnalyzersDirectory();
			if (string.IsNullOrEmpty(directory))
				return null;
			var path = Path.Combine(directory, fileName);
			return File.Exists(path) ? path : null;
		}

		/// <summary>True when the given analyzer is selected and present in the package.</summary>
		internal static bool IsInjected(string fileName)
			=> OpenIdeaSettings.IsAnalyzerSelected(fileName)
				&& AvailableAnalyzers().Any(analyzer => string.Equals(analyzer.FileName, fileName, StringComparison.OrdinalIgnoreCase));

		/// <summary>
		/// The package analyzers to inject into generated projects, honoring the fix toggle, the analyzer-set
		/// toggle and each analyzer's checkbox.
		/// </summary>
		internal static string[] InjectedAnalyzerPaths()
		{
			if (!OpenIdeaSettings.FixGeneratedProjects || !OpenIdeaSettings.AnalyzerSetEnabled)
				return Array.Empty<string>();

			return AvailableAnalyzers()
				.Where(analyzer => OpenIdeaSettings.IsAnalyzerEnabled(analyzer.FileName))
				.Select(analyzer => analyzer.Path)
				.ToArray();
		}

		/// <summary>True when a Unity analyzer that suppresses IDE0051 is available to the project.</summary>
		internal static bool SuppressUnusedMembers()
		{
#if UNITY_MSBUILD_ENABLED
			return false;
#else
			if (MsBuildPipeline.IsEnabled)
				return false;
			if (IsInjected(FileName))
				return true;
			return ProjectGeneration.VsCodeUnityAnalyzers().Length > 0;
#endif
		}
	}
}

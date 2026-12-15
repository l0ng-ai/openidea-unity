using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using UnityEditor;
using UnityEngine;

namespace OpenIdea.Unity.Editor
{
	/// <summary>How the package should treat generated project files for the current editor session.</summary>
	internal enum ProjectGenerationStrategy
	{
		Generate,
		ConsumeOnly,
	}

	/// <summary>Which signal made the experimental MSBuild pipeline active.</summary>
	internal enum MsBuildPipelineSource
	{
		None,
		CompileTimeDefine,
		EditorSettings,
		EntryPointProject,
		MsBuildDirectory,
	}

	/// <summary>The result of checking whether Unity's experimental MSBuild pipeline is active.</summary>
	internal sealed class MsBuildPipelineDetection
	{
		internal static readonly MsBuildPipelineDetection Inactive =
			new MsBuildPipelineDetection(false, MsBuildPipelineSource.None);

		internal MsBuildPipelineDetection(bool active, MsBuildPipelineSource source)
		{
			IsActive = active;
			Source = source;
		}

		internal bool IsActive { get; }
		internal MsBuildPipelineSource Source { get; }
		internal ProjectGenerationStrategy Strategy =>
			IsActive ? ProjectGenerationStrategy.ConsumeOnly : ProjectGenerationStrategy.Generate;
	}

	/// <summary>The files a safe stale-project cleanup removed and deliberately kept.</summary>
	internal sealed class MsBuildCleanupResult
	{
		internal static readonly MsBuildCleanupResult Empty =
			new MsBuildCleanupResult(Array.Empty<string>(), Array.Empty<string>());

		internal MsBuildCleanupResult(string[] removed, string[] kept)
		{
			Removed = removed;
			Kept = kept;
		}

		internal string[] Removed { get; }
		internal string[] Kept { get; }
		internal bool Changed => Removed.Length > 0;
	}

	/// <summary>
	/// Detects Unity's experimental MSBuild compilation pipeline at runtime. The compile-time
	/// UNITY_MSBUILD_ENABLED define still forces consume-only mode for editors that enable it globally;
	/// otherwise ProjectSettings/EditorSettings.asset decides, with the generated entry-point project
	/// and Library/MSBuild folder as fallbacks. The result is cached until <see cref="Invalidate"/> is
	/// called, which the package does before each project sync/menu action.
	/// </summary>
	internal static class MsBuildPipeline
	{
		internal const string EditorSettingsAsset = "ProjectSettings/EditorSettings.asset";
		internal const string EditorSettingsProperty = "m_EnableMSBuildCompilationPipeline";
		internal const string EntryPointProject = "Main.EntryPoint.csproj";
		internal const string MsBuildLibraryDirectory = "Library/MSBuild";

		const string SolutionFolderFactoryGuid = "2150E333-8FDC-42A3-9474-1A3956D46DE8";

		static readonly Regex EditorSettingsPattern = new Regex(
			@"^\s*" + Regex.Escape(EditorSettingsProperty) + @"\s*:\s*(?<value>[^\s#]+)",
			RegexOptions.Multiline | RegexOptions.ExplicitCapture | RegexOptions.Compiled);

		static readonly Regex SolutionProjectPattern = new Regex(
			@"^Project\(\""\{(?<factory>[^}]*)\}\""\)\s*=\s*\""[^\""]*\""\s*,\s*\""(?<file>[^\""]*)\""\s*,",
			RegexOptions.Multiline | RegexOptions.ExplicitCapture | RegexOptions.Compiled);

#if UNITY_EDITOR_WIN
		static readonly Regex InvalidSolutionCharacters = new Regex(@"\?|&|\*|""|<|>|\||#|%|\^|;", RegexOptions.Compiled);
#else
		static readonly Regex InvalidSolutionCharacters = new Regex(@"\?|&|\*|""|<|>|\||#|%|\^|;|:", RegexOptions.Compiled);
#endif

		static string s_CachedProjectRoot;
		static MsBuildPipelineDetection s_CachedDetection;

		static MsBuildPipeline()
		{
			EditorApplication.projectChanged += Invalidate;
		}

#if UNITY_MSBUILD_ENABLED
		internal static bool CompileTimeEnabled => true;
#else
		internal static bool CompileTimeEnabled => false;
#endif

		internal static MsBuildPipelineDetection Current
		{
			get
			{
				var root = CurrentProjectRoot();
				if (s_CachedDetection != null && string.Equals(s_CachedProjectRoot, root, StringComparison.OrdinalIgnoreCase))
					return s_CachedDetection;

				s_CachedProjectRoot = root;
				s_CachedDetection = Detect(root);
				return s_CachedDetection;
			}
		}

		internal static bool IsEnabled => Current.IsActive;

		internal static ProjectGenerationStrategy Strategy => Current.Strategy;

		internal static MsBuildPipelineSource Source => Current.Source;

		/// <summary>Clears the cached detection result. Called before project syncs and menu actions.</summary>
		internal static void Invalidate()
		{
			s_CachedProjectRoot = null;
			s_CachedDetection = null;
		}

		/// <summary>Detects the pipeline for <paramref name="projectRoot"/> without using or filling the cache.</summary>
		internal static MsBuildPipelineDetection Detect(string projectRoot)
		{
			if (CompileTimeEnabled)
				return new MsBuildPipelineDetection(true, MsBuildPipelineSource.CompileTimeDefine);

			if (string.IsNullOrEmpty(projectRoot))
				return MsBuildPipelineDetection.Inactive;

			string root;
			try
			{
				root = Path.GetFullPath(projectRoot);
			}
			catch (Exception exception) when (exception is ArgumentException || exception is NotSupportedException || exception is PathTooLongException)
			{
				return MsBuildPipelineDetection.Inactive;
			}

			var settingsPath = Path.Combine(root, "ProjectSettings", "EditorSettings.asset");
			if (File.Exists(settingsPath))
			{
				try
				{
					if (TryReadEditorSettingsFlag(File.ReadAllText(settingsPath), out var enabled))
						return enabled
							? new MsBuildPipelineDetection(true, MsBuildPipelineSource.EditorSettings)
							: MsBuildPipelineDetection.Inactive;
				}
				catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
				{
					// Fall through to the generated-file signals.
				}
			}

			if (File.Exists(Path.Combine(root, EntryPointProject)))
				return new MsBuildPipelineDetection(true, MsBuildPipelineSource.EntryPointProject);

			var msbuildDirectory = Path.Combine(root, MsBuildLibraryDirectory.Replace('/', Path.DirectorySeparatorChar));
			if (Directory.Exists(msbuildDirectory))
				return new MsBuildPipelineDetection(true, MsBuildPipelineSource.MsBuildDirectory);

			return MsBuildPipelineDetection.Inactive;
		}

		/// <summary>
		/// Reads the MSBuild pipeline switch from EditorSettings.asset content. Returns false when the
		/// property is absent or unrecognized so the generated-file fallbacks can still apply.
		/// </summary>
		internal static bool TryReadEditorSettingsFlag(string content, out bool enabled)
		{
			enabled = false;
			if (string.IsNullOrEmpty(content))
				return false;

			var match = EditorSettingsPattern.Match(content);
			if (!match.Success)
				return false;

			var value = match.Groups["value"].Value.Trim().Trim('\'', '"');
			if (value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase))
			{
				enabled = true;
				return true;
			}

			if (value == "0" || value.Equals("false", StringComparison.OrdinalIgnoreCase))
			{
				enabled = false;
				return true;
			}

			return false;
		}

		/// <summary>Cleans stale generated files for the current project, only when MSBuild mode is active.</summary>
		internal static MsBuildCleanupResult CleanupStaleGeneratedProjects()
		{
			if (!IsEnabled)
				return MsBuildCleanupResult.Empty;

			var root = CurrentProjectRoot();
			return root == null ? MsBuildCleanupResult.Empty : CleanupStaleGeneratedProjects(root);
		}

		/// <summary>
		/// Removes only project files this package generated (recognized by their UnityProjectGenerator
		/// marker) and a generated solution that references only those files. User-authored projects,
		/// another solution, Unity's own *.gen.csproj/Main.EntryPoint.csproj and nested projects are kept.
		/// </summary>
		internal static MsBuildCleanupResult CleanupStaleGeneratedProjects(string projectRoot)
		{
			if (string.IsNullOrEmpty(projectRoot) || !Directory.Exists(projectRoot))
				return MsBuildCleanupResult.Empty;

			string root;
			try
			{
				root = Path.GetFullPath(projectRoot);
			}
			catch (Exception exception) when (exception is ArgumentException || exception is NotSupportedException || exception is PathTooLongException)
			{
				return MsBuildCleanupResult.Empty;
			}

			var removed = new List<string>();
			var kept = new List<string>();
			var generatedProjects = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

			string[] projectFiles;
			try
			{
				projectFiles = Directory.GetFiles(root, "*.csproj", SearchOption.TopDirectoryOnly);
			}
			catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
			{
				projectFiles = Array.Empty<string>();
			}

			foreach (var path in projectFiles.OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
			{
				var name = Path.GetFileName(path);
				if (IsUnityGeneratedProject(name) || !IsPackageGeneratedProject(path))
				{
					kept.Add(name);
					continue;
				}

				generatedProjects.Add(name);
				removed.Add(name);
			}

			var projectName = SanitizeProjectName(
				Path.GetFileName(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));
			foreach (var extension in new[] { ".slnx", ".sln" })
			{
				var solutionPath = Path.Combine(root, projectName + extension);
				if (!File.Exists(solutionPath))
					continue;

				var solutionName = Path.GetFileName(solutionPath);
				if (IsGeneratedSolution(solutionPath, extension, generatedProjects))
					removed.Add(solutionName);
				else
					kept.Add(solutionName);
			}

			var actuallyRemoved = new List<string>();
			foreach (var relative in removed.Distinct(StringComparer.OrdinalIgnoreCase))
			{
				if (TryDelete(Path.Combine(root, relative)))
					actuallyRemoved.Add(relative);
				else
					kept.Add(relative);
			}

			return new MsBuildCleanupResult(
				actuallyRemoved.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray(),
				kept.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray());
		}

		static string CurrentProjectRoot()
		{
			var dataPath = Application.dataPath;
			if (string.IsNullOrEmpty(dataPath))
				return null;

			var parent = Path.GetDirectoryName(dataPath);
			if (string.IsNullOrEmpty(parent))
				return null;

			try
			{
				return Path.GetFullPath(parent);
			}
			catch (Exception exception) when (exception is ArgumentException || exception is NotSupportedException || exception is PathTooLongException)
			{
				return null;
			}
		}

		static bool IsUnityGeneratedProject(string fileName)
		{
			return string.Equals(fileName, EntryPointProject, StringComparison.OrdinalIgnoreCase)
				|| FileUtility.IsMSBuildGeneratedProject(fileName);
		}

		static bool IsPackageGeneratedProject(string path)
		{
			try
			{
				var content = File.ReadAllText(path);
				return content.IndexOf("<UnityProjectGenerator>Package</UnityProjectGenerator>", StringComparison.OrdinalIgnoreCase) >= 0;
			}
			catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
			{
				return false;
			}
		}

		static bool IsGeneratedSolution(string path, string extension, HashSet<string> generatedProjects)
		{
			if (generatedProjects.Count == 0)
				return false;

			try
			{
				var content = File.ReadAllText(path);
				return extension == ".slnx"
					? IsGeneratedSlnx(content, generatedProjects)
					: IsGeneratedSln(content, generatedProjects);
			}
			catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
			{
				return false;
			}
		}

		static bool IsGeneratedSlnx(string content, HashSet<string> generatedProjects)
		{
			XDocument document;
			try
			{
				document = XDocument.Parse(content);
			}
			catch (Exception)
			{
				return false;
			}

			var root = document.Root;
			if (root == null || root.Name.LocalName != "Solution")
				return false;
			if (document.Nodes().OfType<XComment>().Any() || root.Nodes().OfType<XComment>().Any())
				return false;

			var projects = root.Elements().ToArray();
			if (projects.Length == 0 || projects.Any(project => project.Name.LocalName != "Project"))
				return false;

			foreach (var project in projects)
			{
				var path = project.Attribute("Path")?.Value;
				if (string.IsNullOrEmpty(path) || path.IndexOf('/') >= 0 || path.IndexOf('\\') >= 0)
					return false;
				if (!generatedProjects.Contains(path))
					return false;
			}

			return true;
		}

		static bool IsGeneratedSln(string content, HashSet<string> generatedProjects)
		{
			var matches = SolutionProjectPattern.Matches(content);
			if (matches.Count == 0)
				return false;

			foreach (Match match in matches)
			{
				if (string.Equals(match.Groups["factory"].Value, SolutionFolderFactoryGuid, StringComparison.OrdinalIgnoreCase))
					return false;

				var file = match.Groups["file"].Value;
				if (string.IsNullOrEmpty(file) || file.IndexOf('/') >= 0 || file.IndexOf('\\') >= 0)
					return false;
				if (!generatedProjects.Contains(file))
					return false;
			}

			return true;
		}

		static string SanitizeProjectName(string projectName)
		{
			return string.IsNullOrEmpty(projectName)
				? string.Empty
				: InvalidSolutionCharacters.Replace(projectName, "_");
		}

		static bool TryDelete(string path)
		{
			try
			{
				if (File.Exists(path))
					File.Delete(path);
				return !File.Exists(path);
			}
			catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
			{
				return false;
			}
		}
	}
}

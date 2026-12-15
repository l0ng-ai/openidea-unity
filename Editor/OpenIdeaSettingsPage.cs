using System.IO;
using System.Linq;
using Unity.CodeEditor;
using UnityEngine;

namespace OpenIdea.Unity.Editor
{
	/// <summary>One package analyzer and whether the user has selected it for injection.</summary>
	internal sealed class OpenIdeaAnalyzerState
	{
		internal OpenIdeaAnalyzerState(string fileName, string path, bool enabled, bool injected)
		{
			FileName = fileName;
			Path = path;
			Enabled = enabled;
			Injected = injected;
		}

		internal string FileName { get; }
		internal string Path { get; }
		/// <summary>The persisted per-analyzer checkbox.</summary>
		internal bool Enabled { get; }
		/// <summary>True only when the analyzer actually gets injected with the current master toggles.</summary>
		internal bool Injected { get; }
	}

	/// <summary>A snapshot of the settings page, readable without running Unity's GUI.</summary>
	internal sealed class OpenIdeaSettingsView
	{
		internal bool FixGeneratedProjects { get; set; }
		internal bool AnalyzerSetEnabled { get; set; }
		internal OpenIdeaAnalyzerState[] Analyzers { get; set; }
		internal string InstallationPath { get; set; }
		internal string InstallationWarning { get; set; }
		internal string ProjectRoot { get; set; }
		internal bool MsBuildConsumeOnly { get; set; }
		internal string MsBuildExplanation { get; set; }
		internal string EditorConfigStatus { get; set; }
		internal bool EditorConfigStatusWarning { get; set; }
	}

	/// <summary>
	/// Backs the External Tools page with testable state and actions. The page reports the detected
	/// installation, warns when its binary is missing and explains that Unity's MSBuild pipeline is
	/// consume-only for this package.
	/// </summary>
	internal static class OpenIdeaSettingsPage
	{
		internal const string MsBuildConsumeOnlyMessage =
			"Project generation is handled by Unity's MSBuild pipeline. OpenIDEA is consume-only in this mode: "
			+ "it does not rewrite generated .csproj files or inject analyzers.";

		static string s_EditorConfigStatus = string.Empty;
		static bool s_EditorConfigStatusWarning;

		internal static bool MsBuildConsumeOnly => MsBuildPipeline.Strategy == ProjectGenerationStrategy.ConsumeOnly;

		internal static string EditorConfigStatus => s_EditorConfigStatus;

		internal static bool EditorConfigStatusWarning => s_EditorConfigStatusWarning;

		internal static string ProjectDirectory()
		{
			if (string.IsNullOrEmpty(Application.dataPath))
				return null;
			var parent = Path.GetDirectoryName(Application.dataPath);
			return string.IsNullOrEmpty(parent) ? null : FileUtility.GetAbsolutePath(parent);
		}

		/// <summary>
		/// Reads the current settings into a plain view. Tests can pass the project root, installation
		/// and MSBuild mode explicitly instead of depending on the Editor's current state.
		/// </summary>
		internal static OpenIdeaSettingsView Capture(
			string projectRoot = null,
			string installation = null,
			bool? msBuildConsumeOnly = null)
		{
			var consumeOnly = msBuildConsumeOnly
				?? (string.IsNullOrEmpty(projectRoot) ? MsBuildConsumeOnly : MsBuildPipeline.Detect(projectRoot).IsActive);
			var installPath = installation ?? CodeEditor.CurrentEditorInstallation;
			var analyzers = OpenIdeaAnalyzers.AvailableAnalyzers()
				.Select(analyzer => new OpenIdeaAnalyzerState(
					analyzer.FileName,
					analyzer.Path,
					OpenIdeaSettings.IsAnalyzerEnabled(analyzer.FileName),
					OpenIdeaSettings.IsAnalyzerSelected(analyzer.FileName)))
				.ToArray();

			return new OpenIdeaSettingsView
			{
				FixGeneratedProjects = OpenIdeaSettings.FixGeneratedProjects,
				AnalyzerSetEnabled = OpenIdeaSettings.AnalyzerSetEnabled,
				Analyzers = analyzers,
				InstallationPath = installPath,
				InstallationWarning = InstallationWarning(installPath),
				ProjectRoot = projectRoot ?? ProjectDirectory(),
				MsBuildConsumeOnly = consumeOnly,
				MsBuildExplanation = consumeOnly ? MsBuildConsumeOnlyMessage : string.Empty,
				EditorConfigStatus = s_EditorConfigStatus,
				EditorConfigStatusWarning = s_EditorConfigStatusWarning,
			};
		}

		internal static string InstallationWarning(string installation)
		{
			if (string.IsNullOrEmpty(installation))
				return "No OpenIDEA installation detected. Select OpenIDEA under External Script Editor.";

			var binary = Launcher.Executable(installation);
			return File.Exists(binary)
				? string.Empty
				: $"OpenIDEA binary not found at '{binary}'. Reinstall OpenIDEA or select another installation under External Script Editor.";
		}

#if !UNITY_MSBUILD_ENABLED
		internal static OpenIdeaEditorConfig.UpdateResult UpdateEditorConfig(string projectRoot = null)
		{
			if (MsBuildPipeline.IsEnabled)
			{
				var consumed = new OpenIdeaEditorConfig.UpdateResult(false, false, MsBuildConsumeOnlyMessage);
				s_EditorConfigStatus = consumed.Message;
				s_EditorConfigStatusWarning = true;
				return consumed;
			}

			var root = projectRoot ?? ProjectDirectory();
			var result = OpenIdeaEditorConfig.Update(root, OpenIdeaAnalyzers.SuppressUnusedMembers());
			s_EditorConfigStatus = result.Message;
			s_EditorConfigStatusWarning = !result.Success;
			return result;
		}

		internal static void ResetEditorConfigStatus()
		{
			s_EditorConfigStatus = string.Empty;
			s_EditorConfigStatusWarning = false;
		}
#else
		internal static void ResetEditorConfigStatus()
		{
			s_EditorConfigStatus = string.Empty;
			s_EditorConfigStatusWarning = false;
		}
#endif
	}
}

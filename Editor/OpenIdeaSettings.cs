using UnityEditor;

namespace OpenIdea.Unity.Editor
{
	/// <summary>
	/// Persisted OpenIDEA settings shown in External Tools. Settings stay in EditorPrefs so they survive
	/// domain reloads and can be read from project generation and the settings page alike.
	/// </summary>
	internal static class OpenIdeaSettings
	{
		internal const string FixGeneratedProjectsPrefKey = "openidea_fix_generated_projects";
		internal const string AnalyzerSetPrefKey = "openidea_bundled_unity_analyzers";
		const string AnalyzerPrefix = "openidea_analyzer_enabled_";

		/// <summary>
		/// When on, OpenIDEA rewrites the generated projects and injects the selected analyzers.
		/// When off, generated .csproj files and the solution are left untouched.
		/// </summary>
		internal static bool FixGeneratedProjects
		{
			get => EditorPrefs.GetInt(FixGeneratedProjectsPrefKey, 1) != 0;
			set => EditorPrefs.SetInt(FixGeneratedProjectsPrefKey, value ? 1 : 0);
		}

		/// <summary>The master switch for the package's bundled analyzer set.</summary>
		internal static bool AnalyzerSetEnabled
		{
			get => EditorPrefs.GetInt(AnalyzerSetPrefKey, 1) != 0;
			set => EditorPrefs.SetInt(AnalyzerSetPrefKey, value ? 1 : 0);
		}

		internal static string AnalyzerEnabledPrefKey(string fileName) => AnalyzerPrefix + fileName;

		/// <summary>On by default; each discovered package analyzer can be turned off on its own.</summary>
		internal static bool IsAnalyzerEnabled(string fileName)
			=> EditorPrefs.GetInt(AnalyzerEnabledPrefKey(fileName), 1) != 0;

		internal static void SetAnalyzerEnabled(string fileName, bool enabled)
			=> EditorPrefs.SetInt(AnalyzerEnabledPrefKey(fileName), enabled ? 1 : 0);

		/// <summary>True when the analyzer is part of the enabled set and not unchecked individually.</summary>
		internal static bool IsAnalyzerSelected(string fileName)
			=> FixGeneratedProjects && AnalyzerSetEnabled && IsAnalyzerEnabled(fileName);
	}
}

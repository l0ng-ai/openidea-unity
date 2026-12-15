using System;
using System.IO;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEngine;

namespace OpenIdea.Unity.Editor
{
	/// <summary>Unity menu entries for project files, the .editorconfig fallback and the package documentation.</summary>
	internal static class OpenIdeaMenu
	{
		internal const string MenuRoot = "OpenIDEA/Unity";
		internal const string RegenerateProjectFilesMenu = MenuRoot + "/Regenerate Project Files";
		internal const string UpdateEditorConfigMenu = MenuRoot + "/Update .editorconfig";
		internal const string OpenDocumentationMenu = MenuRoot + "/Open Documentation";

		[MenuItem(RegenerateProjectFilesMenu, true)]
		static bool ValidateRegenerateProjectFiles() => CanRegenerateProjectFiles();

		[MenuItem(RegenerateProjectFilesMenu)]
		static void RegenerateProjectFilesMenuCommand() => RegenerateProjectFiles();

		[MenuItem(UpdateEditorConfigMenu, true)]
		static bool ValidateUpdateEditorConfig() => CanUpdateEditorConfig();

		[MenuItem(UpdateEditorConfigMenu)]
		static void UpdateEditorConfigMenuCommand() => UpdateEditorConfig();

		[MenuItem(OpenDocumentationMenu, true)]
		static bool ValidateOpenDocumentation() => CanOpenDocumentation();

		[MenuItem(OpenDocumentationMenu)]
		static void OpenDocumentationMenuCommand() => OpenDocumentation();

		internal static bool CanRegenerateProjectFiles()
		{
			MsBuildPipeline.Invalidate();
			return !OpenIdeaSettingsPage.MsBuildConsumeOnly && !string.IsNullOrEmpty(OpenIdeaSettingsPage.ProjectDirectory());
		}

		internal static bool CanUpdateEditorConfig() => CanRegenerateProjectFiles();

		internal static bool CanOpenDocumentation() => !string.IsNullOrEmpty(DocumentationLocation());

		internal static void RegenerateProjectFiles()
		{
#if !UNITY_MSBUILD_ENABLED
			if (CanRegenerateProjectFiles())
				OpenIdeaEditor.RegenerateProjectFiles();
#endif
		}

		internal static void UpdateEditorConfig()
		{
#if !UNITY_MSBUILD_ENABLED
			if (!CanUpdateEditorConfig())
				return;

			var result = OpenIdeaSettingsPage.UpdateEditorConfig();
			if (!result.Success)
				Debug.LogWarning("[OpenIDEA] " + result.Message);
#endif
		}

		/// <summary>
		/// The package's documentation URL, or its README when no URL is configured. Unity fills the URL
		/// from package.json when it loads the package.
		/// </summary>
		internal static string DocumentationLocation()
		{
			var package = PackageInfo.FindForAssembly(typeof(OpenIdeaMenu).Assembly);
			if (package == null)
				return null;

			if (!string.IsNullOrEmpty(package.documentationUrl))
				return package.documentationUrl;

			if (string.IsNullOrEmpty(package.resolvedPath))
				return null;

			var readme = Path.Combine(package.resolvedPath, "README.md");
			return File.Exists(readme) ? readme : null;
		}

		internal static bool OpenDocumentation()
		{
			var location = DocumentationLocation();
			if (string.IsNullOrEmpty(location))
			{
				Debug.LogWarning("[OpenIDEA] Could not locate the package documentation.");
				return false;
			}

			if (Uri.TryCreate(location, UriKind.Absolute, out var uri)
				&& (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
			{
				Application.OpenURL(location);
				return true;
			}

			EditorUtility.OpenWithDefaultApp(location);
			return true;
		}
	}
}

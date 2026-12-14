using System.IO;
using UnityEditor;

namespace OpenIdea.Unity.Editor
{
	/// <summary>
	/// The Microsoft.Unity.Analyzers copy shipped with the package. It keeps Unity messages and serialized
	/// fields from being reported as unused without requiring VS Code and its Unity extension.
	/// </summary>
	internal static class OpenIdeaAnalyzers
	{
		const string PrefKey = "openidea_bundled_unity_analyzers";
		internal const string FileName = "Microsoft.Unity.Analyzers.dll";
		static readonly string RelativePath = Path.Combine("Editor", "Analyzers~", FileName);

		/// <summary>On until the user turns the bundled analyzer off in External Tools.</summary>
		internal static bool Enabled
		{
			get => EditorPrefs.GetInt(PrefKey, 1) != 0;
			set => EditorPrefs.SetInt(PrefKey, value ? 1 : 0);
		}

		/// <summary>The bundled analyzer, or null when this installation doesn't ship it.</summary>
		internal static string BundledPath()
		{
			var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(OpenIdeaEditor).Assembly);
			var root = package?.resolvedPath;
			if (string.IsNullOrEmpty(root))
				return null;

			var path = Path.Combine(root, RelativePath);
			return File.Exists(path) ? path : null;
		}
	}
}

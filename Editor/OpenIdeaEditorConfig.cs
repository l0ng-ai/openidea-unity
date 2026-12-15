#if !UNITY_MSBUILD_ENABLED
using System;
using System.IO;
using UnityEngine;

namespace OpenIdea.Unity.Editor
{
	/// <summary>
	/// Keeps the project-root <c>.editorconfig</c> in step with Unity's reflection-driven code.
	///
	/// Unity invokes message methods (Awake, OnEnable, OnValidate, Update, ...) through reflection, so
	/// Roslyn has no call sites and reports them as unused (IDE0051). When the package injects a Unity
	/// analyzer, its suppressors handle that precisely and this fallback is removed. Without one, the
	/// rule is disabled for the project through <c>.editorconfig</c>. A file that already sets the rule,
	/// or any other user-authored rule, is left untouched.
	/// </summary>
	internal static class OpenIdeaEditorConfig
	{
		internal const string RuleKey = "dotnet_diagnostic.IDE0051.severity";

		const string SectionHeader = "[*.cs]";
		const string CommentOne = "# Unity message methods are invoked by the engine through reflection and must not be";
		const string CommentTwo = "# reported as unused by Roslyn (IDE0051).";
		const string Rule = "dotnet_diagnostic.IDE0051.severity = none";

		/// <summary>The outcome of a <see cref="Sync"/> or explicit settings-page update.</summary>
		internal sealed class UpdateResult
		{
			internal UpdateResult(bool success, bool changed, string message)
			{
				Success = success;
				Changed = changed;
				Message = message;
			}

			internal bool Success { get; }
			internal bool Changed { get; }
			internal string Message { get; }
		}

		/// <summary>Writes or removes the fallback to match whether a Unity analyzer is injected.</summary>
		public static void Sync(string projectRoot, bool analyzersSuppressUnusedMembers)
		{
			Update(projectRoot, analyzersSuppressUnusedMembers);
		}

		/// <summary>
		/// Writes or removes the fallback and reports the outcome so the settings page can show feedback
		/// for an explicit update.
		/// </summary>
		internal static UpdateResult Update(string projectRoot, bool analyzersSuppressUnusedMembers)
		{
			if (string.IsNullOrEmpty(projectRoot))
				return new UpdateResult(false, false, "No Unity project folder found.");

			var path = Path.Combine(projectRoot, ".editorconfig");

			string existing;
			try
			{
				existing = File.Exists(path) ? File.ReadAllText(path) : string.Empty;
			}
			catch (Exception exception)
			{
				Debug.LogWarning($"[OpenIDEA] Could not read '{path}': {exception.Message}");
				return new UpdateResult(false, false, $"Could not read .editorconfig: {exception.Message}");
			}

			var merged = SyncContent(existing, analyzersSuppressUnusedMembers);
			if (string.Equals(merged, existing, StringComparison.Ordinal))
				return new UpdateResult(true, false, ".editorconfig is already up to date.");

			try
			{
				File.WriteAllText(path, merged);
				Debug.Log(
					analyzersSuppressUnusedMembers
						? "[OpenIDEA] Removed the IDE0051 fallback from .editorconfig; the injected Unity analyzer suppresses it."
						: "[OpenIDEA] Wrote the IDE0051 fallback to .editorconfig for Unity's reflection-driven code.");
				return new UpdateResult(
					true,
					true,
					analyzersSuppressUnusedMembers
						? "Updated .editorconfig: removed the IDE0051 fallback."
						: "Updated .editorconfig: added the IDE0051 fallback.");
			}
			catch (Exception exception)
			{
				Debug.LogWarning($"[OpenIDEA] Could not write '{path}': {exception.Message}");
				return new UpdateResult(false, false, $"Could not write .editorconfig: {exception.Message}");
			}
		}

		/// <summary>
		/// The content for a given analyzer state. Pure so the harness can cover both branches
		/// without touching EditorPrefs or the package installation.
		/// </summary>
		internal static string SyncContent(string existing, bool analyzersSuppressUnusedMembers)
			=> analyzersSuppressUnusedMembers ? Remove(existing) : Merge(existing);

		/// <summary>
		/// Returns <paramref name="existing"/> unchanged when it already configures the rule;
		/// otherwise appends the package section, preserving the file's newline style.
		/// </summary>
		internal static string Merge(string existing)
		{
			if (existing == null)
				existing = string.Empty;

			if (existing.IndexOf(RuleKey, StringComparison.OrdinalIgnoreCase) >= 0)
				return existing;

			var newline = existing.Contains("\r\n") ? "\r\n" : "\n";
			var section = string.Join(newline, new[] { SectionHeader, CommentOne, CommentTwo, Rule }) + newline;

			if (existing.Length == 0)
				return section;

			if (!existing.EndsWith(newline, StringComparison.Ordinal))
				existing += newline;

			return existing + newline + section;
		}

		/// <summary>
		/// Removes the exact section <see cref="Merge"/> writes, including the blank separator line,
		/// and leaves every user-authored rule untouched.
		/// </summary>
		internal static string Remove(string existing)
		{
			if (string.IsNullOrEmpty(existing))
				return existing ?? string.Empty;

			var newline = existing.Contains("\r\n") ? "\r\n" : "\n";
			var section = string.Join(newline, new[] { SectionHeader, CommentOne, CommentTwo, Rule }) + newline;

			var index = existing.IndexOf(section, StringComparison.Ordinal);
			if (index < 0)
				return existing;

			var before = existing.Substring(0, index);
			var after = existing.Substring(index + section.Length);

			// Merge inserted one blank line before the section; drop it with the section.
			var separator = newline + newline;
			if (before.EndsWith(separator, StringComparison.Ordinal))
				before = before.Substring(0, before.Length - newline.Length);

			return before + after;
		}
	}
}
#endif

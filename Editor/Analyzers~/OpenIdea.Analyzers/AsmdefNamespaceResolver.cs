using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Microsoft.CodeAnalysis.CSharp;

namespace OpenIdea.Unity.Analyzers
{
	/// <summary>
	/// The namespace Unity/Roslyn expect for a script, derived from its owning assembly definition.
	/// </summary>
	public sealed class AsmdefNamespace
	{
		public AsmdefNamespace(string asmdefPath, string rootNamespace, string expectedNamespace)
		{
			AsmdefPath = asmdefPath;
			RootNamespace = rootNamespace;
			ExpectedNamespace = expectedNamespace;
		}

		/// <summary>The nearest .asmdef file that owns the script.</summary>
		public string AsmdefPath { get; }

		/// <summary>The asmdef's rootNamespace, or an empty string when it has none.</summary>
		public string RootNamespace { get; }

		/// <summary>
		/// The script's expected namespace: the asmdef's rootNamespace followed by the folders below the
		/// asmdef directory. Empty when the asmdef has no rootNamespace and the script sits beside it.
		/// </summary>
		public string ExpectedNamespace { get; }
	}

	/// <summary>
	/// Finds the nearest .asmdef above a script and computes the namespace Unity expects, without
	/// relying on the project/solution folder layout (which is wrong for package sources).
	/// </summary>
	public static class AsmdefNamespaceResolver
	{
		public const string AsmdefExtension = ".asmdef";

		/// <summary>
		/// Finds the nearest .asmdef containing <paramref name="sourceFilePath"/>, or null when no
		/// assembly definition owns it. Only the directory hierarchy is consulted, so the script need
		/// not exist on disk for the owning asmdef to be found.
		/// </summary>
		public static AsmdefNamespace FindForSourceFile(string sourceFilePath)
		{
			if (string.IsNullOrWhiteSpace(sourceFilePath))
				return null;

			string fullPath;
			try
			{
				fullPath = Path.GetFullPath(sourceFilePath);
			}
			catch (Exception)
			{
				return null;
			}

			var directory = Path.GetDirectoryName(fullPath);
			while (!string.IsNullOrEmpty(directory))
			{
				var asmdefPath = FindAsmdef(directory);
				if (asmdefPath != null)
				{
					var rootNamespace = ReadRootNamespace(asmdefPath);
					var expected = ComputeExpectedNamespace(directory, rootNamespace, fullPath);
					return new AsmdefNamespace(asmdefPath, rootNamespace, expected);
				}

				var parent = Path.GetDirectoryName(directory);
				if (string.IsNullOrEmpty(parent) || string.Equals(parent, directory, StringComparison.Ordinal))
					break;
				directory = parent;
			}

			return null;
		}

		/// <summary>
		/// Computes the expected namespace for a source file from an asmdef directory and its
		/// rootNamespace. Folder names below the asmdef become namespace segments; invalid identifier
		/// characters are replaced with underscores.
		/// </summary>
		public static string ComputeExpectedNamespace(string asmdefDirectory, string rootNamespace, string sourceFilePath)
		{
			if (string.IsNullOrWhiteSpace(asmdefDirectory) || string.IsNullOrWhiteSpace(sourceFilePath))
				return string.Empty;

			string asmdefFullPath;
			string sourceFullPath;
			try
			{
				asmdefFullPath = Path.GetFullPath(asmdefDirectory);
				sourceFullPath = Path.GetFullPath(sourceFilePath);
			}
			catch (Exception)
			{
				return string.Empty;
			}

			var sourceDirectory = Path.GetDirectoryName(sourceFullPath);
			var relativeDirectory = RelativeDirectory(asmdefFullPath, sourceDirectory);
			if (relativeDirectory == null)
				return string.Empty;

			var segments = new List<string>();
			var root = NormalizeRootNamespace(rootNamespace);
			if (root.Length > 0)
				segments.Add(root);

			foreach (var part in relativeDirectory.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries))
			{
				var segment = SanitizeIdentifier(part);
				if (segment.Length > 0)
					segments.Add(segment);
			}

			return string.Join(".", segments);
		}

		internal static string ReadRootNamespace(string asmdefPath)
		{
			try
			{
				var json = File.ReadAllText(asmdefPath);
				return ReadStringProperty(json, "rootNamespace") ?? string.Empty;
			}
			catch (Exception)
			{
				return string.Empty;
			}
		}

		static string FindAsmdef(string directory)
		{
			try
			{
				if (!Directory.Exists(directory))
					return null;

				string best = null;
				foreach (var path in Directory.EnumerateFiles(directory, "*" + AsmdefExtension, SearchOption.TopDirectoryOnly))
				{
					if (!path.EndsWith(AsmdefExtension, StringComparison.OrdinalIgnoreCase))
						continue;
					if (best == null || string.CompareOrdinal(path, best) < 0)
						best = path;
				}
				return best;
			}
			catch (Exception)
			{
				return null;
			}
		}

		static string RelativeDirectory(string asmdefDirectory, string sourceDirectory)
		{
			if (string.IsNullOrEmpty(sourceDirectory))
				return null;

			var separator = Path.DirectorySeparatorChar;
			var comparison = separator == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
			var ancestor = asmdefDirectory.TrimEnd(separator, Path.AltDirectorySeparatorChar);
			var directory = sourceDirectory.TrimEnd(separator, Path.AltDirectorySeparatorChar);

			if (string.Equals(directory, ancestor, comparison))
				return string.Empty;

			var prefix = ancestor.Length == 0 ? separator.ToString() : ancestor + separator;
			if (directory.StartsWith(prefix, comparison))
				return directory.Substring(prefix.Length);

			return null;
		}

		static string NormalizeRootNamespace(string rootNamespace)
		{
			if (string.IsNullOrWhiteSpace(rootNamespace))
				return string.Empty;

			return rootNamespace.Trim().Trim('.');
		}

		static string SanitizeIdentifier(string segment)
		{
			if (string.IsNullOrEmpty(segment))
				return string.Empty;

			var builder = new StringBuilder(segment.Length + 1);
			for (var i = 0; i < segment.Length; i++)
			{
				var character = segment[i];
				var valid = character == '_' || char.IsLetter(character) || char.IsDigit(character);
				if (valid)
				{
					if (i == 0 && char.IsDigit(character))
						builder.Append('_');
					builder.Append(character);
				}
				else
				{
					builder.Append('_');
				}
			}

			var identifier = builder.ToString();
			if (SyntaxFacts.GetKeywordKind(identifier) != SyntaxKind.None)
				identifier = "_" + identifier;
			return identifier;
		}

		/// <summary>Reads a top-level string property from an asmdef's JSON without a JSON dependency.</summary>
		internal static string ReadStringProperty(string json, string propertyName)
		{
			if (string.IsNullOrEmpty(json))
				return null;

			for (var index = 0; index < json.Length; index++)
			{
				if (json[index] != '"')
					continue;

				var key = ReadJsonString(json, ref index);
				if (key != propertyName)
					continue;

				while (index < json.Length && char.IsWhiteSpace(json[index]))
					index++;
				if (index >= json.Length || json[index] != ':')
					continue;

				index++;
				while (index < json.Length && char.IsWhiteSpace(json[index]))
					index++;
				if (index < json.Length && json[index] == '"')
					return ReadJsonString(json, ref index);
			}

			return null;
		}

		static string ReadJsonString(string json, ref int index)
		{
			// index points at the opening quote; return with index just past the closing quote.
			index++;
			var builder = new StringBuilder();
			while (index < json.Length)
			{
				var character = json[index++];
				if (character == '"')
					break;

				if (character != '\\' || index >= json.Length)
				{
					builder.Append(character);
					continue;
				}

				var escape = json[index++];
				switch (escape)
				{
					case '"': builder.Append('"'); break;
					case '\\': builder.Append('\\'); break;
					case '/': builder.Append('/'); break;
					case 'b': builder.Append('\b'); break;
					case 'f': builder.Append('\f'); break;
					case 'n': builder.Append('\n'); break;
					case 'r': builder.Append('\r'); break;
					case 't': builder.Append('\t'); break;
					case 'u':
						if (index + 4 <= json.Length && ushort.TryParse(json.Substring(index, 4), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out var code))
						{
							builder.Append((char)code);
							index += 4;
						}
						break;
					default:
						builder.Append(escape);
						break;
				}
			}
			return builder.ToString();
		}
	}
}

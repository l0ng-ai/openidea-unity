// Runs the package against the stubs: `dotnet run --project unity/com.openidea.ide/Tests~`.
// Exit code 0 when every check passes.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeRefactorings;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using OpenIdea.Unity.Analyzers;
using OpenIdea.Unity.Editor;
using Unity.CodeEditor;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.PackageManager;
using UnityEngine;
using Assembly = UnityEditor.Compilation.Assembly;
using BindingFlags = System.Reflection.BindingFlags;
using MessageType = OpenIdea.Unity.Editor.MessageType;

static class Program
{
	static readonly string PackageRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../.."));
	// The files OpenIDEA's fixtures/unity-app checks in, as Unity generates them for that project.
	static readonly string Fixture = Path.Combine(PackageRoot, "Tests~", "Expected");
	// Everything the checks write goes under this folder, deleted when they finish.
	static readonly string Scratch = Path.Combine(Path.GetTempPath(), "openidea-unity-" + Guid.NewGuid().ToString("N"));
	static int s_Failures;

	static string NewScratchFolder() => Directory.CreateDirectory(Path.Combine(Scratch, Guid.NewGuid().ToString("N"))).FullName;

	static int Main()
	{
		try
		{
			return RunAll();
		}
		finally
		{
			// Never let a cleanup error replace the result.
			if (Directory.Exists(Scratch))
				Directory.Delete(Scratch, true);
		}
	}

	static int RunAll()
	{
		// A home without VS Code, so the developer's own extensions never leak into the output.
		Environment.SetEnvironmentVariable("HOME", NewScratchFolder());
		Run(nameof(GeneratesTheFixtureProjects), GeneratesTheFixtureProjects);
		Run(nameof(PreservesExternalProjectsWhenMigratingToSlnx), PreservesExternalProjectsWhenMigratingToSlnx);
		Run(nameof(DeclaresTheUnity7VersionSymbol), DeclaresTheUnity7VersionSymbol);
		Run(nameof(UpdatesOnlyTheAffectedProjectWhenAScriptIsAdded), UpdatesOnlyTheAffectedProjectWhenAScriptIsAdded);
		Run(nameof(ListsUnityAnalyzersAndSourceGenerators), ListsUnityAnalyzersAndSourceGenerators);
		Run(nameof(ListsTheVsCodeUnityExtensionsAnalyzers), ListsTheVsCodeUnityExtensionsAnalyzers);
		Run(nameof(ReadsCscRspWarningOptions), ReadsCscRspWarningOptions);
		Run(nameof(KeepsDefaultWarningPolicyWithoutCscRsp), KeepsDefaultWarningPolicyWithoutCscRsp);
		Run(nameof(ReadsBareAndDisabledWarningsAsErrors), ReadsBareAndDisabledWarningsAsErrors);
		Run(nameof(ReadsCscRspNullableForms), ReadsCscRspNullableForms);
		Run(nameof(ReadsCscRspBareNoWarn), ReadsCscRspBareNoWarn);
		Run(nameof(FallsBackToCSharp9ForUnknownLanguageVersion), FallsBackToCSharp9ForUnknownLanguageVersion);
		Run(nameof(BundlesTheUnityAnalyzers), BundlesTheUnityAnalyzers);
		Run(nameof(DeduplicatesTheBundledAnalyzerWithVsCode), DeduplicatesTheBundledAnalyzerWithVsCode);
		Run(nameof(BundledAnalyzersCanBeDisabled), BundledAnalyzersCanBeDisabled);
		Run(nameof(ShipsAndInjectsTheAsmdefNamespaceRefactoring), ShipsAndInjectsTheAsmdefNamespaceRefactoring);
		Run(nameof(ComputesAsmdefNamespaces), ComputesAsmdefNamespaces);
		Run(nameof(ComputesPackageAsmdefNamespaces), ComputesPackageAsmdefNamespaces);
		Run(nameof(OffersAsmdefNamespaceRefactorings), OffersAsmdefNamespaceRefactorings);
		Run(nameof(MakesTypesNullable), MakesTypesNullable);
		Run(nameof(InitializesWithNullForgivingOperator), InitializesWithNullForgivingOperator);
		Run(nameof(ReportsHotPathAllocationPatterns), ReportsHotPathAllocationPatterns);
		Run(nameof(IgnoresAllocationsOutsideHotPathMethods), IgnoresAllocationsOutsideHotPathMethods);
		Run(nameof(IgnoresNonAllocatingCodeInHotPathMethods), IgnoresNonAllocatingCodeInHotPathMethods);
		Run(nameof(HotPathAllocationRulesAreConfigurable), HotPathAllocationRulesAreConfigurable);
		Run(nameof(ShipsTheHotPathAllocationAnalyzer), ShipsTheHotPathAllocationAnalyzer);
		Run(nameof(WritesTheEditorConfigFallbackWithoutAUnityAnalyzer), WritesTheEditorConfigFallbackWithoutAUnityAnalyzer);
		Run(nameof(RemovesTheEditorConfigFallbackWhenTheBundledAnalyzerIsActive), RemovesTheEditorConfigFallbackWhenTheBundledAnalyzerIsActive);
		Run(nameof(LeavesAUserConfiguredEditorConfigRuleAlone), LeavesAUserConfiguredEditorConfigRuleAlone);
		Run(nameof(KeepsEditorConfigLineEndings), KeepsEditorConfigLineEndings);
		Run(nameof(PersistsSettingsAndDescribesTheSettingsPage), PersistsSettingsAndDescribesTheSettingsPage);
		Run(nameof(DisablesGeneratedProjectRewritesAndAnalyzerInjection), DisablesGeneratedProjectRewritesAndAnalyzerInjection);
		Run(nameof(DiscoversAndInjectsSelectedPackageAnalyzers), DiscoversAndInjectsSelectedPackageAnalyzers);
		Run(nameof(UpdatesEditorConfigFromTheSettingsPage), UpdatesEditorConfigFromTheSettingsPage);
		Run(nameof(RegistersOpenIdeaMenuEntriesAndValidation), RegistersOpenIdeaMenuEntriesAndValidation);
		Run(nameof(MenuRegeneratesProjectFilesAndUpdatesEditorConfig), MenuRegeneratesProjectFilesAndUpdatesEditorConfig);
		Run(nameof(MenuOpensPackageDocumentation), MenuOpensPackageDocumentation);
		Run(nameof(ShowsInstallationAndMsBuildMessages), ShowsInstallationAndMsBuildMessages);
		Run(nameof(DetectsMsBuildPipelineAndItsFallbacks), DetectsMsBuildPipelineAndItsFallbacks);
		Run(nameof(CleansOnlyStaleGeneratedFilesSafely), CleansOnlyStaleGeneratedFilesSafely);
		Run(nameof(RuntimeMsBuildModeIsConsumeOnlyAndCleansStaleProjects), RuntimeMsBuildModeIsConsumeOnlyAndCleansStaleProjects);
		Run(nameof(PicksTheNewestVsCodeUnityExtensionByVersion), PicksTheNewestVsCodeUnityExtensionByVersion);
		Run(nameof(KeepsTheUncPrefixWhenCollapsingSeparators), KeepsTheUncPrefixWhenCollapsingSeparators);
		Run(nameof(FindsAppImagesInAnyCaseAndSkipsUnreadableFolders), FindsAppImagesInAnyCaseAndSkipsUnreadableFolders);
		Run(nameof(LeavesPackageScriptsOutUnlessTheirKindIsTicked), LeavesPackageScriptsOutUnlessTheirKindIsTicked);
		Run(nameof(RegistersAndRecognizesInstallations), RegistersAndRecognizesInstallations);
		Run(nameof(ReadsTheInstallFolderFromAnUninstallEntry), ReadsTheInstallFolderFromAnUninstallEntry);
		Run(nameof(BuildsTheApplicationArguments), BuildsTheApplicationArguments);
		Run(nameof(ReadsAndWritesMessages), ReadsAndWritesMessages);
		Run(nameof(ListensOnLoopbackWhileOpenIdeaIsSelected), ListensOnLoopbackWhileOpenIdeaIsSelected);
		Run(nameof(AnswersAndRunsCommands), AnswersAndRunsCommands);
		Run(nameof(RefreshesAsUnityPreferencesSay), RefreshesAsUnityPreferencesSay);
		Run(nameof(RefreshesWhenAutoRefreshHasNoPreference), RefreshesWhenAutoRefreshHasNoPreference);
		Run(nameof(ReleasesThePortForAReloadAndBindsAgain), ReleasesThePortForAReloadAndBindsAgain);
		Run(nameof(WaitsForAPortInUse), WaitsForAPortInUse);
		Run(nameof(EveryPackageAssetHasAMetaFile), EveryPackageAssetHasAMetaFile);
		Console.WriteLine(s_Failures == 0 ? "all checks passed" : $"{s_Failures} check(s) failed");
		return s_Failures == 0 ? 0 : 1;
	}

	static void Run(string name, Action check)
	{
		try
		{
			check();
			Console.WriteLine($"ok   {name}");
		}
		catch (Exception exception)
		{
			s_Failures++;
			Console.WriteLine($"FAIL {name}: {exception.Message}");
		}
	}

	static void Check(bool condition, string message)
	{
		if (!condition)
			throw new Exception(message);
	}

	static readonly string[] Defines = "UNITY_6000_0_62;UNITY_6000_0;UNITY_6000;UNITY_5_3_OR_NEWER;UNITY_EDITOR;UNITY_EDITOR_64;UNITY_EDITOR_OSX;UNITY_STANDALONE_OSX;UNITY_STANDALONE;ENABLE_MONO;NET_STANDARD_2_1;NET_STANDARD;NET_UNITY_4_8;DEBUG;TRACE".Split(';');

	/// <summary>A fresh project folder named like the fixture, described to the stubs as the fixture's three assemblies.</summary>
	static string NewProject(ScriptCompilerOptions options = null)
	{
		var root = Path.Combine(NewScratchFolder(), "unity-app");
		Directory.CreateDirectory(Path.Combine(root, "Assets"));
		Application.dataPath = Path.Combine(root, "Assets");
		string Managed(string path) => Path.Combine(root, "UnityStubs", "Managed", path);
		options = options ?? new ScriptCompilerOptions { RoslynAnalyzerDllPaths = new[] { Managed("Analyzers/Microsoft.Unity.Analyzers.dll") } };

		var engine = new[] { Managed("NetStandard/netstandard.dll"), Managed("UnityEngine/UnityEngine.CoreModule.dll") };
		Assembly Make(string name, string[] sources, Assembly[] references, string[] compiled) =>
			new Assembly(name, "Library/ScriptAssemblies/" + name + ".dll", sources, Defines, references, compiled, AssemblyFlags.None, options, "");

		var core = Make("Game.Core", new[] { "Assets/Core/Health.cs" }, new Assembly[0], engine);
		var game = Make("Assembly-CSharp", new[] { "Assets/Scripts/PlayerController.cs", "Assets/Scripts/Spawner.cs" }, new[] { core }, engine);
		var editor = Make("Assembly-CSharp-Editor", new[] { "Assets/Editor/PlayerControllerEditor.cs" }, new[] { game, core },
			engine.Append(Managed("UnityEditor/UnityEditor.CoreModule.dll")).ToArray());
		CompilationPipeline.Editor = new[] { game, editor, core };
		AssetDatabase.AllAssetPaths = CompilationPipeline.Editor.SelectMany(a => a.sourceFiles).ToArray();
		PackageInfo.All.Clear();
		return root;
	}

	static IGenerator NewGenerator() => new SdkStyleProjectGeneration();

	/// <summary>
	/// The fixture reproduces the Visual Studio Editor package's output with paths relative to the project;
	/// only its version stamp may differ.
	/// </summary>
	static string Comparable(string text, string root = null) => string.Join("\n", text.Replace("\r\n", "\n")
		.Replace(root == null ? "\0" : root + "/", "").Split('\n')
		.Where(line => !line.Contains("<UnityProjectGeneratorVersion>") && !line.Contains("<ProjectTypeGuids>")));

	static string FirstDifference(string expected, string actual)
	{
		var e = expected.Split('\n');
		var a = actual.Split('\n');
		var i = 0;
		while (i < e.Length && i < a.Length && e[i] == a[i])
			i++;
		return $"line {i + 1}:\n  expected: {(i < e.Length ? e[i] : "<end>")}\n  actual:   {(i < a.Length ? a[i] : "<end>")}";
	}

	static void GeneratesTheFixtureProjects()
	{
		var root = NewProject();
		File.WriteAllText(Path.Combine(root, "unity-app.sln"), "");
		NewGenerator().Sync();

		foreach (var name in new[] { "unity-app.slnx", "Assembly-CSharp.csproj", "Assembly-CSharp-Editor.csproj", "Game.Core.csproj" })
		{
			var expected = Comparable(File.ReadAllText(Path.Combine(Fixture, name)));
			var actual = Comparable(File.ReadAllText(Path.Combine(root, name)), root);
			Check(expected == actual, $"{name} differs from the fixture at {FirstDifference(expected, actual)}");
		}
		Check(!File.Exists(Path.Combine(root, "unity-app.sln")), "the .sln next to the .slnx was not removed");
		Check(!Directory.Exists(Path.Combine(root, ".vscode")), "wrote .vscode");
	}

	/// <summary>
	/// A hand-maintained .sln may list projects outside the Unity root. Moving to .slnx must keep them,
	/// or the first sync silently drops the user's solution entries.
	/// </summary>
	static void PreservesExternalProjectsWhenMigratingToSlnx()
	{
		var root = NewProject();
		var legacy = Path.Combine(root, "unity-app.sln");
		File.WriteAllText(legacy, string.Join("\r\n", new[]
		{
			"Microsoft Visual Studio Solution File, Format Version 12.00",
			"# Visual Studio 15",
			"Project(\"{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}\") = \"External\", \"tools\\External.csproj\", \"{11111111-1111-1111-1111-111111111111}\"",
			"EndProject",
			"Project(\"{2150E333-8FDC-42A3-9474-1A3956D46DE8}\") = \"Docs\", \"Docs\", \"{22222222-2222-2222-2222-222222222222}\"",
			"EndProject",
			"Global",
			"EndGlobal",
			"",
		}));

		NewGenerator().Sync();

		var solutionFile = Path.Combine(root, "unity-app.slnx");
		var solution = File.ReadAllText(solutionFile);
		Check(solution.Contains("External.csproj"), "the external project was dropped when the .sln became .slnx:\n" + solution);
		Check(!solution.Contains("Docs"), "a solution folder was written as a project:\n" + solution);
		Check(!File.Exists(legacy), "the .sln next to the .slnx was not removed");

		// Later syncs have no .sln to read: the .slnx itself must keep the project.
		NewGenerator().Sync();
		Check(File.ReadAllText(solutionFile) == solution, "the next sync changed the migrated .slnx:\n" + File.ReadAllText(solutionFile));
	}

	/// <summary>
	/// Unity 7's project APIs are selected by this symbol. Without the asmdef entry the generator compiles
	/// Unity 7's legacy path against the older assembly APIs, which do not exist there any more.
	/// </summary>
	static void DeclaresTheUnity7VersionSymbol()
	{
		var path = Path.Combine(PackageRoot, "Editor", "OpenIdea.Unity.Editor.asmdef");
		using var document = JsonDocument.Parse(File.ReadAllText(path));
		var found = document.RootElement.GetProperty("versionDefines").EnumerateArray().Any(define =>
			define.GetProperty("name").GetString() == "Unity"
			&& define.GetProperty("expression").GetString() == "7000.0.0a23"
			&& define.GetProperty("define").GetString() == "UNITY_7000_0_A23_OR_NEWER");
		Check(found, "the package does not define UNITY_7000_0_A23_OR_NEWER for Unity 7");
	}

	static void ListsTheVsCodeUnityExtensionsAnalyzers()
	{
		var home = Environment.GetEnvironmentVariable("HOME");
		var extensions = Path.Combine(home, ".vscode", "extensions");
		foreach (var version in new[] { "1.0.5", "1.2.1" })
		{
			var dir = Directory.CreateDirectory(Path.Combine(extensions, $"visualstudiotoolsforunity.vstuc-{version}", "Analyzers"));
			File.WriteAllText(Path.Combine(dir.FullName, "Microsoft.Unity.Analyzers.dll"), "");
		}
		try
		{
			var root = NewProject(new ScriptCompilerOptions());
			NewGenerator().Sync();
			var project = File.ReadAllText(Path.Combine(root, "Assembly-CSharp.csproj"));
			var expected = Path.Combine(extensions, "visualstudiotoolsforunity.vstuc-1.2.1", "Analyzers", "Microsoft.Unity.Analyzers.dll");
			Check(project.Contains($"<Analyzer Include=\"{expected}\" />"), "the extension's analyzer is not listed:\n" + project);
			Check(!project.Contains("vstuc-1.0.5"), "listed an older extension version");
		}
		finally
		{
			Directory.Delete(Path.Combine(home, ".vscode"), true);
		}
	}

	/// <summary>Options whose response file carries the given csc arguments.</summary>
	static ScriptCompilerOptions CscRsp(params string[] arguments)
	{
		const string path = "Assets/csc.rsp";
		CompilationPipeline.ResponseFiles[path] = new ResponseFileData { OtherArguments = arguments };
		return new ScriptCompilerOptions { ResponseFiles = new[] { path } };
	}

	static string ProjectWithCscRsp(params string[] arguments)
	{
		try
		{
			var root = NewProject(CscRsp(arguments));
			NewGenerator().Sync();
			return File.ReadAllText(Path.Combine(root, "Assembly-CSharp.csproj"));
		}
		finally
		{
			CompilationPipeline.ResponseFiles.Clear();
		}
	}

	static void ReadsCscRspWarningOptions()
	{
		try
		{
			var root = NewProject(CscRsp("-nowarn:CS0618", "-warnaserror:CS0168", "-warn:0"));
			NewGenerator().Sync();
			var project = File.ReadAllText(Path.Combine(root, "Assembly-CSharp.csproj"));
			Check(project.Contains("<NoWarn>0169;USG0001;CS0618</NoWarn>"), "NoWarn did not merge:\n" + project);
			Check(project.Contains("<WarningLevel>0</WarningLevel>"), "WarningLevel missing:\n" + project);
			Check(project.Contains("<WarningsAsErrors>CS0168</WarningsAsErrors>"), "WarningsAsErrors missing:\n" + project);
		}
		finally
		{
			CompilationPipeline.ResponseFiles.Clear();
		}
	}

	static void KeepsDefaultWarningPolicyWithoutCscRsp()
	{
		var root = NewProject(new ScriptCompilerOptions());
		NewGenerator().Sync();
		var project = File.ReadAllText(Path.Combine(root, "Assembly-CSharp.csproj"));
		Check(project.Contains("<NoWarn>0169;USG0001</NoWarn>"), "default NoWarn changed:\n" + project);
		Check(!project.Contains("<WarningLevel>"), "unexpected WarningLevel:\n" + project);
		Check(!project.Contains("<WarningsAsErrors>"), "unexpected WarningsAsErrors:\n" + project);
		Check(!project.Contains("<TreatWarningsAsErrors>"), "unexpected TreatWarningsAsErrors:\n" + project);
	}

	static void ReadsBareAndDisabledWarningsAsErrors()
	{
		try
		{
			var root = NewProject(CscRsp("-warnaserror", "-warnaserror-"));
			NewGenerator().Sync();
			var project = File.ReadAllText(Path.Combine(root, "Assembly-CSharp.csproj"));
			Check(project.Contains("<TreatWarningsAsErrors>false</TreatWarningsAsErrors>"), "the last -warnaserror- did not win:\n" + project);
		}
		finally
		{
			CompilationPipeline.ResponseFiles.Clear();
		}

		try
		{
			var root = NewProject(CscRsp("-warnaserror+"));
			NewGenerator().Sync();
			var project = File.ReadAllText(Path.Combine(root, "Assembly-CSharp.csproj"));
			Check(project.Contains("<TreatWarningsAsErrors>true</TreatWarningsAsErrors>"), "bare -warnaserror+ did not enable it:\n" + project);
		}
		finally
		{
			CompilationPipeline.ResponseFiles.Clear();
		}

		try
		{
			var root = NewProject(CscRsp("-warnaserror-:CS0618"));
			NewGenerator().Sync();
			var project = File.ReadAllText(Path.Combine(root, "Assembly-CSharp.csproj"));
			Check(project.Contains("<WarningsNotAsErrors>CS0618</WarningsNotAsErrors>"), "WarningsNotAsErrors missing:\n" + project);
		}
		finally
		{
			CompilationPipeline.ResponseFiles.Clear();
		}

		try
		{
			var root = NewProject(CscRsp("-warnaserror", "-warnaserror-:CS0618"));
			NewGenerator().Sync();
			var project = File.ReadAllText(Path.Combine(root, "Assembly-CSharp.csproj"));
			Check(project.Contains("<TreatWarningsAsErrors>true</TreatWarningsAsErrors>"), "a code exception disabled all warnings as errors:\n" + project);
			Check(project.Contains("<WarningsNotAsErrors>CS0618</WarningsNotAsErrors>"), "WarningsNotAsErrors missing after -warnaserror:\n" + project);
		}
		finally
		{
			CompilationPipeline.ResponseFiles.Clear();
		}
	}

	/// <summary>A package installation with the bundled analyzer next to the Editor sources.</summary>
	static string NewPackageWithBundledAnalyzer()
	{
		var root = NewScratchFolder();
		var analyzers = Directory.CreateDirectory(Path.Combine(root, "Editor", "Analyzers~")).FullName;
		File.WriteAllText(Path.Combine(analyzers, OpenIdeaAnalyzers.FileName), "");
		PackageInfo.ForAssembly = new PackageInfo { resolvedPath = root };
		return root;
	}

	static void BundlesTheUnityAnalyzers()
	{
		var package = NewPackageWithBundledAnalyzer();
		try
		{
			OpenIdeaAnalyzers.Enabled = true;
			var root = NewProject(new ScriptCompilerOptions());
			NewGenerator().Sync();
			var project = File.ReadAllText(Path.Combine(root, "Assembly-CSharp.csproj"));
			var bundled = Path.Combine(package, "Editor", "Analyzers~", OpenIdeaAnalyzers.FileName).NormalizePathSeparators();
			Check(project.Contains($"<Analyzer Include=\"{bundled}\" />"), "the bundled analyzer is not listed:\n" + project);
		}
		finally
		{
			PackageInfo.ForAssembly = null;
			OpenIdeaAnalyzers.Enabled = true;
		}
	}

	static void DeduplicatesTheBundledAnalyzerWithVsCode()
	{
		var package = NewPackageWithBundledAnalyzer();
		var home = Environment.GetEnvironmentVariable("HOME");
		try
		{
			OpenIdeaAnalyzers.Enabled = true;
			var analyzers = Directory.CreateDirectory(Path.Combine(home, ".vscode", "extensions", "visualstudiotoolsforunity.vstuc-1.2.1", "Analyzers")).FullName;
			File.WriteAllText(Path.Combine(analyzers, OpenIdeaAnalyzers.FileName), "");
			var root = NewProject(new ScriptCompilerOptions());
			NewGenerator().Sync();
			var project = File.ReadAllText(Path.Combine(root, "Assembly-CSharp.csproj"));
			var listed = project.Split('\n')
				.Where(line => line.Contains("<Analyzer Include=") && line.Contains(OpenIdeaAnalyzers.FileName))
				.ToArray();
			Check(listed.Length == 1, $"listed {OpenIdeaAnalyzers.FileName} {listed.Length} times:\n" + project);
			var bundled = Path.Combine(package, "Editor", "Analyzers~", OpenIdeaAnalyzers.FileName).NormalizePathSeparators();
			Check(listed[0].Contains(bundled), "the VS Code copy won over the bundled one");
		}
		finally
		{
			PackageInfo.ForAssembly = null;
			OpenIdeaAnalyzers.Enabled = true;
			Directory.Delete(Path.Combine(home, ".vscode"), true);
		}
	}

	static void BundledAnalyzersCanBeDisabled()
	{
		var package = NewPackageWithBundledAnalyzer();
		try
		{
			OpenIdeaAnalyzers.Enabled = false;
			var root = NewProject(new ScriptCompilerOptions());
			NewGenerator().Sync();
			var project = File.ReadAllText(Path.Combine(root, "Assembly-CSharp.csproj"));
			var bundled = Path.Combine(package, "Editor", "Analyzers~", OpenIdeaAnalyzers.FileName).NormalizePathSeparators();
			Check(!project.Contains(bundled), "listed the bundled analyzer while disabled:\n" + project);
		}
		finally
		{
			PackageInfo.ForAssembly = null;
			OpenIdeaAnalyzers.Enabled = true;
		}
	}

	/// <summary>Without the package and without VS Code, the editorconfig fallback is the only suppression.</summary>
	static void WritesTheEditorConfigFallbackWithoutAUnityAnalyzer()
	{
		PackageInfo.ForAssembly = null;
		OpenIdeaAnalyzers.Enabled = false;
		try
		{
			var root = NewProject(new ScriptCompilerOptions());
			NewGenerator().Sync();
			var path = Path.Combine(root, ".editorconfig");
			Check(File.Exists(path), "no .editorconfig was written");
			var text = File.ReadAllText(path);
			Check(text.Contains("[*.cs]"), "the fallback section is missing:\n" + text);
			Check(text.Contains("dotnet_diagnostic.IDE0051.severity = none"), "the IDE0051 rule is missing:\n" + text);
		}
		finally
		{
			OpenIdeaAnalyzers.Enabled = true;
		}
	}

	static void RemovesTheEditorConfigFallbackWhenTheBundledAnalyzerIsActive()
	{
		var package = NewPackageWithBundledAnalyzer();
		try
		{
			const string existing = "root = true\n";
			var root = NewProject(new ScriptCompilerOptions());
			var path = Path.Combine(root, ".editorconfig");
			File.WriteAllText(path, existing);

			OpenIdeaAnalyzers.Enabled = false;
			NewGenerator().Sync();
			Check(File.ReadAllText(path).Contains("dotnet_diagnostic.IDE0051.severity = none"), "the fallback was not written first");

			OpenIdeaAnalyzers.Enabled = true;
			NewGenerator().Sync();
			Check(File.ReadAllText(path) == existing, "the fallback was not removed:\n" + File.ReadAllText(path));
		}
		finally
		{
			PackageInfo.ForAssembly = null;
			OpenIdeaAnalyzers.Enabled = true;
		}
	}

	static void LeavesAUserConfiguredEditorConfigRuleAlone()
	{
		PackageInfo.ForAssembly = null;
		OpenIdeaAnalyzers.Enabled = false;
		try
		{
			const string existing = "[*.cs]\ndotnet_diagnostic.IDE0051.severity = warning\n";
			var root = NewProject(new ScriptCompilerOptions());
			var path = Path.Combine(root, ".editorconfig");
			File.WriteAllText(path, existing);
			NewGenerator().Sync();
			Check(File.ReadAllText(path) == existing, "a user rule was changed:\n" + File.ReadAllText(path));
		}
		finally
		{
			OpenIdeaAnalyzers.Enabled = true;
		}
	}

	static void KeepsEditorConfigLineEndings()
	{
		PackageInfo.ForAssembly = null;
		OpenIdeaAnalyzers.Enabled = false;
		try
		{
			var root = NewProject(new ScriptCompilerOptions());
			var path = Path.Combine(root, ".editorconfig");
			File.WriteAllText(path, "root = true\r\n");
			NewGenerator().Sync();
			var text = File.ReadAllText(path);
			Check(text.Contains("\r\n[*.cs]\r\n"), "the fallback is not CRLF:\n" + text);
		}
		finally
		{
			OpenIdeaAnalyzers.Enabled = true;
		}
	}

	static string WriteFile(string root, string relativePath, string content)
	{
		var path = Path.Combine(root, relativePath);
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		File.WriteAllText(path, content);
		return path;
	}

	static void ShipsAndInjectsTheAsmdefNamespaceRefactoring()
	{
		const string analyzerFileName = "OpenIdea.Analyzers.dll";
		var shipped = Path.Combine(PackageRoot, "Editor", "Analyzers~", analyzerFileName);
		Check(File.Exists(shipped), "the package does not ship " + analyzerFileName);

		var package = NewScratchFolder();
		var analyzers = Directory.CreateDirectory(Path.Combine(package, "Editor", "Analyzers~")).FullName;
		File.WriteAllText(Path.Combine(analyzers, analyzerFileName), "");
		File.WriteAllText(Path.Combine(analyzers, OpenIdeaAnalyzers.FileName), "");
		PackageInfo.ForAssembly = new PackageInfo { resolvedPath = package };
		try
		{
			OpenIdeaSettings.FixGeneratedProjects = true;
			OpenIdeaAnalyzers.Enabled = true;
			OpenIdeaSettings.SetAnalyzerEnabled(OpenIdeaAnalyzers.FileName, true);
			OpenIdeaSettings.SetAnalyzerEnabled(analyzerFileName, true);

			var root = NewProject(new ScriptCompilerOptions());
			var generator = NewGenerator();
			generator.Sync();
			var projectPath = Path.Combine(root, "Assembly-CSharp.csproj");
			var refactorings = Path.Combine(package, "Editor", "Analyzers~", analyzerFileName).NormalizePathSeparators();
			var project = File.ReadAllText(projectPath);
			Check(project.Contains($"<Analyzer Include=\"{refactorings}\" />"), "the asmdef refactoring is not listed:\n" + project);

			OpenIdeaSettings.SetAnalyzerEnabled(analyzerFileName, false);
			generator.Sync();
			project = File.ReadAllText(projectPath);
			Check(!project.Contains(refactorings), "an unchecked asmdef refactoring was still injected:\n" + project);

			OpenIdeaSettings.SetAnalyzerEnabled(analyzerFileName, true);
			OpenIdeaAnalyzers.Enabled = false;
			generator.Sync();
			project = File.ReadAllText(projectPath);
			Check(!project.Contains(refactorings), "the asmdef refactoring was injected while the analyzer set was disabled:\n" + project);
			Check(!project.Contains(OpenIdeaAnalyzers.FileName), "listed the Unity analyzer while disabled:\n" + project);
		}
		finally
		{
			PackageInfo.ForAssembly = null;
			OpenIdeaSettings.FixGeneratedProjects = true;
			OpenIdeaAnalyzers.Enabled = true;
			OpenIdeaSettings.SetAnalyzerEnabled(OpenIdeaAnalyzers.FileName, true);
			OpenIdeaSettings.SetAnalyzerEnabled(analyzerFileName, true);
		}
	}

	static void ComputesAsmdefNamespaces()
	{
		var root = NewScratchFolder();
		var asmdef = WriteFile(root, "Assets/Core/Game.Core.asmdef", "{\n  \"name\": \"Game.Core\",\n  \"rootNamespace\": \"Example.Game\"\n}\n");
		var health = Path.Combine(root, "Assets/Core/Health.cs");
		var resolved = AsmdefNamespaceResolver.FindForSourceFile(health);
		Check(resolved != null, "no asmdef found for a script beside it");
		Check(resolved.AsmdefPath == asmdef, "wrong asmdef path: " + resolved.AsmdefPath);
		Check(resolved.RootNamespace == "Example.Game", "wrong rootNamespace: " + resolved.RootNamespace);
		Check(resolved.ExpectedNamespace == "Example.Game", "wrong expected namespace: " + resolved.ExpectedNamespace);
		Check(AsmdefNamespaceResolver.ComputeExpectedNamespace(Path.Combine(root, "Assets/Core"), "Example.Game",
			Path.Combine(root, "Assets/Core/My Folder/123 Thing/File.cs")) == "Example.Game.My_Folder._123_Thing",
			"folder names were not converted to valid namespace identifiers");

		var nested = Path.Combine(root, "Assets/Core/Units/Enemy.cs");
		Check(AsmdefNamespaceResolver.FindForSourceFile(nested).ExpectedNamespace == "Example.Game.Units",
			"subfolders below the asmdef were not appended");

		// The nearest asmdef owns the script, not an ancestor's.
		WriteFile(root, "Assets/Core/Units/Units.asmdef", "{ \"name\": \"Units\", \"rootNamespace\": \"Example.Units\" }");
		Check(AsmdefNamespaceResolver.FindForSourceFile(nested).ExpectedNamespace == "Example.Units",
			"did not pick the nearest asmdef");

		// Without a rootNamespace the asmdef-relative folders are the namespace.
		var legacyRoot = NewScratchFolder();
		WriteFile(legacyRoot, "Assets/Legacy/Legacy.asmdef", "{ \"name\": \"Legacy\" }");
		Check(AsmdefNamespaceResolver.FindForSourceFile(Path.Combine(legacyRoot, "Assets/Legacy/Sub/Thing.cs")).ExpectedNamespace == "Sub",
			"asmdef-relative path was not used without a rootNamespace");
		Check(AsmdefNamespaceResolver.FindForSourceFile(Path.Combine(legacyRoot, "Assets/Legacy/Thing.cs")).ExpectedNamespace == "",
			"a script beside a rootless asmdef should have no expected namespace");

		var orphan = WriteFile(NewScratchFolder(), "Assets/Scripts/Orphan.cs", "class Orphan {}");
		Check(AsmdefNamespaceResolver.FindForSourceFile(orphan) == null, "an asmdef was found outside any assembly");

		var escapedRoot = NewScratchFolder();
		WriteFile(escapedRoot, "Assets/Escaped/Escaped.asmdef", "{ \"name\": \"Escaped\", \"rootNamespace\": \"Escaped\\u002eName\" }");
		Check(AsmdefNamespaceResolver.FindForSourceFile(Path.Combine(escapedRoot, "Assets/Escaped/A.cs")).ExpectedNamespace == "Escaped.Name",
			"JSON escapes in rootNamespace were not decoded");
	}

	static void ComputesPackageAsmdefNamespaces()
	{
		var root = NewScratchFolder();
		WriteFile(root, "Packages/com.example.tool/Runtime/Example.Tool.asmdef",
			"{ \"name\": \"Example.Tool\", \"rootNamespace\": \"Example.Tool\" }");
		var direct = Path.Combine(root, "Packages/com.example.tool/Runtime/ToolBehaviour.cs");
		var nested = Path.Combine(root, "Packages/com.example.tool/Runtime/Internal/ToolBehaviour.cs");

		var resolved = AsmdefNamespaceResolver.FindForSourceFile(direct);
		Check(resolved != null && resolved.ExpectedNamespace == "Example.Tool",
			"package source got the wrong namespace: " + resolved?.ExpectedNamespace);
		Check(!resolved.ExpectedNamespace.Contains("Packages") && !resolved.ExpectedNamespace.Contains("com.example.tool"),
			"the package folder leaked into the namespace: " + resolved.ExpectedNamespace);
		Check(AsmdefNamespaceResolver.FindForSourceFile(nested).ExpectedNamespace == "Example.Tool.Internal",
			"package subfolder got the wrong namespace");
	}

	static List<CodeAction> NamespaceRefactorings(string filePath, string source, out DocumentId documentId)
	{
		using var workspace = new AdhocWorkspace();
		var projectId = ProjectId.CreateNewId();
		documentId = DocumentId.CreateNewId(projectId);
		var solution = workspace.CurrentSolution
			.AddProject(projectId, "TestProject", "TestProject", LanguageNames.CSharp)
			.WithProjectParseOptions(projectId, new CSharpParseOptions(LanguageVersion.CSharp9))
			.AddDocument(documentId, Path.GetFileName(filePath), SourceText.From(source), filePath: filePath);
		workspace.TryApplyChanges(solution);
		var document = workspace.CurrentSolution.GetDocument(documentId);
		var actions = new List<CodeAction>();
		var provider = new AsmdefNamespaceRefactoringProvider();
		var context = new CodeRefactoringContext(document, new TextSpan(0, source.Length), actions.Add, CancellationToken.None);
		provider.ComputeRefactoringsAsync(context).GetAwaiter().GetResult();
		return actions;
	}

	static string ApplyCodeAction(CodeAction action, DocumentId documentId)
	{
		var operations = action.GetOperationsAsync(CancellationToken.None).GetAwaiter().GetResult();
		var apply = operations.OfType<ApplyChangesOperation>().Single();
		var document = apply.ChangedSolution.GetDocument(documentId);
		return document.GetTextAsync(CancellationToken.None).GetAwaiter().GetResult().ToString();
	}

	static void OffersAsmdefNamespaceRefactorings()
	{
		var root = NewScratchFolder();
		WriteFile(root, "Assets/Core/Game.Core.asmdef", "{ \"name\": \"Game.Core\", \"rootNamespace\": \"Example.Game\" }");
		var path = Path.Combine(root, "Assets/Core/Health.cs");

		const string withoutNamespace = "using System;\n\npublic class Health\n{\n}\n";
		var actions = NamespaceRefactorings(path, withoutNamespace, out var documentId);
		Check(actions.Count == 1, $"expected one refactoring, got {actions.Count}");
		Check(actions[0].Title == "Add namespace 'Example.Game' (asmdef)", "wrong add title: " + actions[0].Title);
		var added = ApplyCodeAction(actions[0], documentId);
		Check(added == "using System;\n\nnamespace Example.Game\n{\n    public class Health\n    {\n    }\n}\n", "added formatting: " + added.Replace("\r", "\\r").Replace("\n", "\\n"));
		Check(added.Contains("namespace Example.Game"), "the namespace was not added:\n" + added);
		Check(added.Contains("public class Health"), "the type was lost:\n" + added);
		Check(added.IndexOf("using System;", StringComparison.Ordinal) < added.IndexOf("namespace Example.Game", StringComparison.Ordinal),
			"usings moved inside the namespace:\n" + added);

		const string wrongNamespace = "namespace Wrong\n{\n    public class Health\n    {\n    }\n}\n";
		actions = NamespaceRefactorings(path, wrongNamespace, out documentId);
		Check(actions.Count == 1, $"expected one refactoring, got {actions.Count}");
		Check(actions[0].Title == "Change namespace to 'Example.Game' (asmdef)", "wrong change title: " + actions[0].Title);
		var changed = ApplyCodeAction(actions[0], documentId);
		Check(changed.Contains("namespace Example.Game") && !changed.Contains("namespace Wrong"), "the namespace was not changed:\n" + changed);

		const string correctNamespace = "namespace Example.Game\n{\n    public class Health\n    {\n    }\n}\n";
		Check(NamespaceRefactorings(path, correctNamespace, out _).Count == 0, "offered an action for the expected namespace");

		var orphan = WriteFile(NewScratchFolder(), "Assets/Scripts/Orphan.cs", withoutNamespace);
		Check(NamespaceRefactorings(orphan, withoutNamespace, out _).Count == 0, "offered an action without an asmdef");

		// Package sources use the same asmdef-based namespace instead of Packages/com.example.tool.
		WriteFile(root, "Packages/com.example.tool/Runtime/Example.Tool.asmdef",
			"{ \"name\": \"Example.Tool\", \"rootNamespace\": \"Example.Tool\" }");
		var packagePath = Path.Combine(root, "Packages/com.example.tool/Runtime/Internal/ToolBehaviour.cs");
		actions = NamespaceRefactorings(packagePath, "public class ToolBehaviour {}\n", out _);
		Check(actions.Count == 1 && actions[0].Title == "Add namespace 'Example.Tool.Internal' (asmdef)",
			"package source did not offer the asmdef namespace");
	}

	static List<CodeAction> NullableRefactorings(CodeRefactoringProvider provider, string source, TextSpan span,
		NullableContextOptions nullableOptions, out DocumentId documentId)
	{
		using var workspace = new AdhocWorkspace();
		var projectId = ProjectId.CreateNewId();
		documentId = DocumentId.CreateNewId(projectId);
		var solution = workspace.CurrentSolution
			.AddProject(projectId, "TestProject", "TestProject", LanguageNames.CSharp)
			.WithProjectParseOptions(projectId, new CSharpParseOptions(LanguageVersion.CSharp9))
			.WithProjectCompilationOptions(projectId, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
				.WithNullableContextOptions(nullableOptions))
			.AddMetadataReference(projectId, MetadataReference.CreateFromFile(typeof(object).Assembly.Location))
			.AddDocument(documentId, "Test.cs", SourceText.From(source));
		workspace.TryApplyChanges(solution);
		var document = workspace.CurrentSolution.GetDocument(documentId);
		var actions = new List<CodeAction>();
		var context = new CodeRefactoringContext(document, span, actions.Add, CancellationToken.None);
		provider.ComputeRefactoringsAsync(context).GetAwaiter().GetResult();
		return actions;
	}

	static TextSpan SpanOf(string source, string text, int occurrence = 0)
	{
		var index = -1;
		for (var i = 0; i <= occurrence; i++)
		{
			index = source.IndexOf(text, index + 1, StringComparison.Ordinal);
			if (index < 0)
				throw new Exception($"'{text}' was not found in the source");
		}
		return new TextSpan(index, text.Length);
	}

	static void MakesTypesNullable()
	{
		var provider = new MakeTypeNullableRefactoringProvider();
		const string field = "#nullable enable\nclass Sample\n{\n    private string _name;\n}\n";
		var actions = NullableRefactorings(provider, field, SpanOf(field, "string"), NullableContextOptions.Disable, out var documentId);
		Check(actions.Count == 1, $"expected one refactoring, got {actions.Count}");
		Check(actions[0].Title == MakeTypeNullableRefactoringProvider.Title, "wrong title: " + actions[0].Title);
		var result = ApplyCodeAction(actions[0], documentId);
		Check(result == "#nullable enable\nclass Sample\n{\n    private string? _name;\n}\n",
			"field type was not made nullable: " + result.Replace("\r", "\\r").Replace("\n", "\\n"));

		const string wholeFile = "#nullable enable\nusing System;\nclass Sample\n{\n    private string _name;\n}\n";
		actions = NullableRefactorings(provider, wholeFile, new TextSpan(0, wholeFile.Length), NullableContextOptions.Disable, out documentId);
		Check(actions.Count == 1, $"expected one refactoring for a whole-file selection, got {actions.Count}");
		Check(ApplyCodeAction(actions[0], documentId).Contains("private string? _name;"), "whole-file selection did not make the field nullable");

		const string generic = "#nullable enable\nusing System.Collections.Generic;\nclass Sample\n{\n    private List<string> _items;\n}\n";
		actions = NullableRefactorings(provider, generic, SpanOf(generic, "List<string>"), NullableContextOptions.Disable, out documentId);
		Check(actions.Count == 1, $"expected one refactoring for a generic type, got {actions.Count}");
		result = ApplyCodeAction(actions[0], documentId);
		Check(result.Contains("private List<string>? _items;"), "generic type was not made nullable:\n" + result);

		const string array = "#nullable enable\nclass Sample\n{\n    private string[] _values;\n}\n";
		actions = NullableRefactorings(provider, array, SpanOf(array, "string[]"), NullableContextOptions.Disable, out documentId);
		Check(actions.Count == 1, $"expected one refactoring for an array, got {actions.Count}");
		Check(ApplyCodeAction(actions[0], documentId).Contains("private string[]? _values;"), "array type was not made nullable");

		const string parameter = "#nullable enable\nclass Sample\n{\n    void Run(string value) { }\n}\n";
		actions = NullableRefactorings(provider, parameter, SpanOf(parameter, "string"), NullableContextOptions.Disable, out documentId);
		Check(actions.Count == 1, $"expected one refactoring for a parameter, got {actions.Count}");
		Check(ApplyCodeAction(actions[0], documentId).Contains("void Run(string? value)"), "parameter type was not made nullable");

		// Value types, already nullable types and implicit types are not eligible.
		const string valueType = "#nullable enable\nclass Sample\n{\n    private int _count;\n}\n";
		Check(NullableRefactorings(provider, valueType, SpanOf(valueType, "int"), NullableContextOptions.Disable, out _).Count == 0,
			"offered to make a value type nullable");

		const string existingNullable = "#nullable enable\nclass Sample\n{\n    private string? _name;\n}\n";
		Check(NullableRefactorings(provider, existingNullable, SpanOf(existingNullable, "string?"), NullableContextOptions.Disable, out _).Count == 0,
			"offered to make an already nullable type nullable again");
		Check(NullableRefactorings(provider, existingNullable, SpanOf(existingNullable, "string"), NullableContextOptions.Disable, out _).Count == 0,
			"offered a duplicate '?' inside an existing nullable type");

		const string implicitType = "#nullable enable\nclass Sample\n{\n    void Run()\n    {\n        var value = \"x\";\n    }\n}\n";
		Check(NullableRefactorings(provider, implicitType, SpanOf(implicitType, "var"), NullableContextOptions.Disable, out _).Count == 0,
			"offered to make an implicit type nullable");

		const string variableName = "#nullable enable\nclass Sample\n{\n    private string _name;\n}\n";
		Check(NullableRefactorings(provider, variableName, SpanOf(variableName, "_name"), NullableContextOptions.Disable, out _).Count == 0,
			"offered the refactoring on the variable name instead of its type");

		const string creation = "#nullable enable\nusing System.Collections.Generic;\nclass Sample\n{\n    void Run() { var list = new List<string>(); }\n}\n";
		Check(NullableRefactorings(provider, creation, SpanOf(creation, "List<string>"), NullableContextOptions.Disable, out _).Count == 0,
			"offered a nullable annotation in an object creation expression");

		const string attribute = "#nullable enable\n[System.Serializable]\nclass Sample\n{\n}\n";
		Check(NullableRefactorings(provider, attribute, SpanOf(attribute, "Serializable"), NullableContextOptions.Disable, out _).Count == 0,
			"offered a nullable annotation on an attribute name");

		// Nullable annotations must be enabled, either by a directive or project options.
		const string disabledContext = "class Sample\n{\n    private string _name;\n}\n";
		Check(NullableRefactorings(provider, disabledContext, SpanOf(disabledContext, "string"), NullableContextOptions.Disable, out _).Count == 0,
			"offered a nullable annotation outside a nullable context");
		const string disabledDirective = "#nullable disable\nclass Sample\n{\n    private string _name;\n}\n";
		Check(NullableRefactorings(provider, disabledDirective, SpanOf(disabledDirective, "string"), NullableContextOptions.Enable, out _).Count == 0,
			"offered a nullable annotation in a '#nullable disable' region");

		actions = NullableRefactorings(provider, disabledContext, SpanOf(disabledContext, "string"), NullableContextOptions.Enable, out documentId);
		Check(actions.Count == 1, $"expected one refactoring with project nullable enabled, got {actions.Count}");
		Check(ApplyCodeAction(actions[0], documentId).Contains("private string? _name;"), "project nullable context was not honored");
	}

	static void InitializesWithNullForgivingOperator()
	{
		var provider = new InitializeWithNullForgivingRefactoringProvider();

		const string field = "#nullable enable\nclass Sample\n{\n    private string _name;\n}\n";
		var actions = NullableRefactorings(provider, field, SpanOf(field, "_name"), NullableContextOptions.Disable, out var documentId);
		Check(actions.Count == 1, $"expected one refactoring, got {actions.Count}");
		Check(actions[0].Title == InitializeWithNullForgivingRefactoringProvider.Title, "wrong title: " + actions[0].Title);
		var result = ApplyCodeAction(actions[0], documentId);
		Check(result == "#nullable enable\nclass Sample\n{\n    private string _name = null!;\n}\n",
			"field was not initialized with null!: " + result.Replace("\r", "\\r").Replace("\n", "\\n"));

		const string local = "#nullable enable\nclass Sample\n{\n    void Run()\n    {\n        string value;\n    }\n}\n";
		actions = NullableRefactorings(provider, local, SpanOf(local, "value"), NullableContextOptions.Disable, out documentId);
		Check(actions.Count == 1, $"expected one refactoring for a local, got {actions.Count}");
		result = ApplyCodeAction(actions[0], documentId);
		Check(result == "#nullable enable\nclass Sample\n{\n    void Run()\n    {\n        string value = null!;\n    }\n}\n",
			"local was not initialized with null!: " + result.Replace("\r", "\\r").Replace("\n", "\\n"));

		const string property = "#nullable enable\nclass Sample\n{\n    public string Name { get; set; }\n}\n";
		actions = NullableRefactorings(provider, property, SpanOf(property, "Name"), NullableContextOptions.Disable, out documentId);
		Check(actions.Count == 1, $"expected one refactoring for a property, got {actions.Count}");
		result = ApplyCodeAction(actions[0], documentId);
		Check(result == "#nullable enable\nclass Sample\n{\n    public string Name { get; set; } = null!;\n}\n",
			"property was not initialized with null!: " + result.Replace("\r", "\\r").Replace("\n", "\\n"));

		const string getOnlyProperty = "#nullable enable\nclass Sample\n{\n    public string Name { get; }\n}\n";
		actions = NullableRefactorings(provider, getOnlyProperty, SpanOf(getOnlyProperty, "Name"), NullableContextOptions.Disable, out documentId);
		Check(actions.Count == 1, $"expected one refactoring for a get-only property, got {actions.Count}");
		Check(ApplyCodeAction(actions[0], documentId).Contains("public string Name { get; } = null!;"),
			"get-only property was not initialized with null!");

		// Value types, nullable types and declarations that already have an initializer are skipped.
		const string valueType = "#nullable enable\nclass Sample\n{\n    private int _count;\n}\n";
		Check(NullableRefactorings(provider, valueType, SpanOf(valueType, "_count"), NullableContextOptions.Disable, out _).Count == 0,
			"offered null! for a value type");

		const string existingNullable = "#nullable enable\nclass Sample\n{\n    private string? _name;\n}\n";
		Check(NullableRefactorings(provider, existingNullable, SpanOf(existingNullable, "_name"), NullableContextOptions.Disable, out _).Count == 0,
			"offered null! for a nullable type");

		const string initializedField = "#nullable enable\nclass Sample\n{\n    private string _name = \"x\";\n}\n";
		Check(NullableRefactorings(provider, initializedField, SpanOf(initializedField, "string"), NullableContextOptions.Disable, out _).Count == 0,
			"offered null! for an initialized field");
		Check(NullableRefactorings(provider, initializedField, SpanOf(initializedField, "_name"), NullableContextOptions.Disable, out _).Count == 0,
			"offered null! when selecting an initialized field");

		const string initializedLocal = "#nullable enable\nclass Sample\n{\n    void Run()\n    {\n        string value = \"x\";\n    }\n}\n";
		Check(NullableRefactorings(provider, initializedLocal, SpanOf(initializedLocal, "value"), NullableContextOptions.Disable, out _).Count == 0,
			"offered null! for an initialized local");

		const string existingNullForgiving = "#nullable enable\nclass Sample\n{\n    private string _name = null!;\n}\n";
		Check(NullableRefactorings(provider, existingNullForgiving, SpanOf(existingNullForgiving, "_name"), NullableContextOptions.Disable, out _).Count == 0,
			"offered null! for a field that already uses null!");

		const string initializedProperty = "#nullable enable\nclass Sample\n{\n    public string Name { get; set; } = \"x\";\n}\n";
		Check(NullableRefactorings(provider, initializedProperty, SpanOf(initializedProperty, "Name"), NullableContextOptions.Disable, out _).Count == 0,
			"offered null! for an initialized property");

		const string nonAutoProperty = "#nullable enable\nclass Sample\n{\n    public string Name { get { return \"\"; } set { } }\n}\n";
		Check(NullableRefactorings(provider, nonAutoProperty, SpanOf(nonAutoProperty, "Name"), NullableContextOptions.Disable, out _).Count == 0,
			"offered null! for a property with accessor bodies");

		const string expressionProperty = "#nullable enable\nclass Sample\n{\n    public string Name => \"\";\n}\n";
		Check(NullableRefactorings(provider, expressionProperty, SpanOf(expressionProperty, "Name"), NullableContextOptions.Disable, out _).Count == 0,
			"offered null! for an expression-bodied property");

		const string initializedVariable = "#nullable enable\nclass Sample\n{\n    void Run()\n    {\n        var value = \"x\";\n    }\n}\n";
		Check(NullableRefactorings(provider, initializedVariable, SpanOf(initializedVariable, "var"), NullableContextOptions.Disable, out _).Count == 0,
			"offered null! for an implicitly typed initialized variable");

		// Project-level nullable annotations work without a directive.
		const string projectNullable = "class Sample\n{\n    private string _name;\n}\n";
		actions = NullableRefactorings(provider, projectNullable, SpanOf(projectNullable, "_name"), NullableContextOptions.Enable, out documentId);
		Check(actions.Count == 1, $"expected one refactoring with project nullable enabled, got {actions.Count}");
		Check(ApplyCodeAction(actions[0], documentId).Contains("private string _name = null!;"), "project nullable context was not honored");
	}

	static List<Diagnostic> AnalyzeHotPathAllocations(string source, string editorConfig = null)
	{
		var tree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp9),
			path: "/tmp/OpenIdeaHotPathTest/Test.cs");
		var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);
		if (editorConfig != null)
			options = options.WithSyntaxTreeOptionsProvider(new EditorConfigOptionsProvider(editorConfig));
		var references = new[]
		{
			typeof(object),
			typeof(Action),
			typeof(IEnumerable<>),
			typeof(List<>),
			typeof(System.Collections.IEnumerable),
			typeof(System.Collections.IList),
		}.Select(type => type.Assembly.Location).Distinct().Select(path => MetadataReference.CreateFromFile(path));
		var compilation = CSharpCompilation.Create("HotPathTest", new[] { tree }, references, options);
		var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
		Check(errors.Length == 0, "test source does not compile: " + string.Join("\n", errors.Select(d => d.ToString())));
		var analyzer = new HotPathAllocationAnalyzer();
		return compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(analyzer))
			.GetAnalyzerDiagnosticsAsync().GetAwaiter().GetResult().ToList();
	}

	sealed class EditorConfigOptionsProvider : SyntaxTreeOptionsProvider
	{
		readonly AnalyzerConfigSet _config;

		public EditorConfigOptionsProvider(string text)
		{
			_config = AnalyzerConfigSet.Create(ImmutableArray.Create(
				AnalyzerConfig.Parse(text, "/tmp/OpenIdeaHotPathTest/.editorconfig")));
		}

		public override GeneratedKind IsGenerated(SyntaxTree tree, CancellationToken cancellationToken) => GeneratedKind.NotGenerated;

		public override bool TryGetDiagnosticValue(SyntaxTree tree, string diagnosticId, CancellationToken cancellationToken, out ReportDiagnostic severity)
		{
			return _config.GetOptionsForSourcePath(tree.FilePath).TreeOptions.TryGetValue(diagnosticId.ToLowerInvariant(), out severity);
		}

		public override bool TryGetGlobalDiagnosticValue(string diagnosticId, CancellationToken cancellationToken, out ReportDiagnostic severity)
		{
			return _config.GlobalConfigOptions.TreeOptions.TryGetValue(diagnosticId.ToLowerInvariant(), out severity);
		}
	}

	static string DescribeDiagnostics(IEnumerable<Diagnostic> diagnostics)
	{
		return string.Join("; ", diagnostics.Select(d => $"{d.Id} {d.Severity} {d.GetMessage()} @ {d.Location.GetLineSpan().StartLinePosition}"));
	}

	static void CheckDiagnosticCount(IEnumerable<Diagnostic> diagnostics, string id, int expected)
	{
		var actual = diagnostics.Count(d => d.Id == id);
		Check(actual == expected, $"expected {expected} {id} diagnostic(s), got {actual}: {DescribeDiagnostics(diagnostics)}");
	}

	static void ReportsHotPathAllocationPatterns()
	{
		const string source = @"
using System;
using System.Collections.Generic;

interface ISequence
{
    IEnumerator<int> GetEnumerator();
}

class Sample
{
    Action _cached;
    object _boxed;
    List<int> _list = new List<int>();
    ISequence _sequence;

    static void Helper() { }
    IEnumerable<int> Values() => new List<int>();

    void Update()
    {
        Action a = () => { };
        foreach (var item in (IEnumerable<int>)_list) { }
        object boxed = 42;
    }

    void FixedUpdate()
    {
        _cached = delegate { };
        IList<int> list = _list;
        foreach (var item in list) { }
        _boxed = 3.14;
    }

    void LateUpdate()
    {
        Action b = Helper;
        IEnumerable<int> values = Values();
        foreach (var value in values) { }
        IComparable comparable = 7;
    }

    void OnGUI()
    {
        Func<int, int> f = x => x + 1;
        foreach (var value in Values()) { }
        foreach (var value in _sequence) { }
        object boxed = (object)5;
    }
}
";
		var diagnostics = AnalyzeHotPathAllocations(source);
		CheckDiagnosticCount(diagnostics, HotPathAllocationAnalyzer.DelegateAllocationId, 4);
		CheckDiagnosticCount(diagnostics, HotPathAllocationAnalyzer.InterfaceForeachId, 5);
		CheckDiagnosticCount(diagnostics, HotPathAllocationAnalyzer.BoxingId, 4);
		foreach (var diagnostic in diagnostics)
		{
			Check(diagnostic.Severity == DiagnosticSeverity.Info, $"{diagnostic.Id} is not Info: {diagnostic.Severity}");
			Check(diagnostic.DefaultSeverity == DiagnosticSeverity.Info, $"{diagnostic.Id} default severity is not Info: {diagnostic.DefaultSeverity}");
		}
		var messages = string.Join("\n", diagnostics.Select(d => d.GetMessage()));
		foreach (var method in new[] { "Update", "FixedUpdate", "LateUpdate", "OnGUI" })
			Check(messages.Contains("'" + method + "'"), $"no diagnostic named the hot-path method {method}:\n{messages}");
	}

	static void IgnoresAllocationsOutsideHotPathMethods()
	{
		const string source = @"
using System;
using System.Collections.Generic;

class Sample
{
    Action _field = () => { };
    object _boxed = 1;

    void Start()
    {
        Action a = () => { };
        Action b = delegate { };
        foreach (var item in (IEnumerable<int>)new List<int>()) { }
        object boxed = 42;
        IComparable comparable = 7;
    }

    void UpdateSomething()
    {
        Action a = () => { };
        foreach (var item in (IEnumerable<int>)new List<int>()) { }
        object boxed = 42;
    }

    void update()
    {
        Action a = () => { };
        foreach (var item in (IEnumerable<int>)new List<int>()) { }
        object boxed = 42;
    }

    void Awake()
    {
        Func<int> f = () => 1;
        object boxed = 2;
    }

    Sample()
    {
        Action a = () => { };
        object boxed = 1;
    }

    int Property
    {
        get
        {
            object boxed = 1;
            return 0;
        }
    }
}
";
		var diagnostics = AnalyzeHotPathAllocations(source);
		Check(diagnostics.Count == 0, "reported allocations outside hot-path methods: " + DescribeDiagnostics(diagnostics));
	}

	static void IgnoresNonAllocatingCodeInHotPathMethods()
	{
		const string source = @"
using System;
using System.Collections.Generic;

class Sample
{
    Action _cached = () => { };
    List<int> _list = new List<int>();
    int[] _array = new int[0];
    object _boxed = null;

    void Update()
    {
        Action reference = _cached;
        reference?.Invoke();
        int count = 7;
        string text = count.ToString();
        Process(count);
        foreach (var item in _list) { count += item; }
        foreach (var item in _array) { count += item; }
        IEnumerable<int> values = _list;
        List<int> concrete = (List<int>)values;
        int unboxed = (int)_boxed;
        bool check = text == ""7"";
        _ = check;
    }

    void Process(int value) { }
}
";
		var diagnostics = AnalyzeHotPathAllocations(source);
		Check(diagnostics.Count == 0, "reported non-allocating code in a hot-path method: " + DescribeDiagnostics(diagnostics));
	}

	static void HotPathAllocationRulesAreConfigurable()
	{
		var analyzer = new HotPathAllocationAnalyzer();
		var rules = analyzer.SupportedDiagnostics;
		Check(rules.Length == 3, $"expected 3 rules, got {rules.Length}");
		Check(rules.Select(rule => rule.Id).Distinct().Count() == 3, "the rule IDs are not distinct");
		Check(rules.Select(rule => rule.Id).OrderBy(id => id, StringComparer.Ordinal)
			.SequenceEqual(new[] { HotPathAllocationAnalyzer.DelegateAllocationId, HotPathAllocationAnalyzer.InterfaceForeachId, HotPathAllocationAnalyzer.BoxingId }),
			"unexpected rule IDs: " + string.Join(", ", rules.Select(rule => rule.Id)));
		foreach (var rule in rules)
		{
			Check(rule.DefaultSeverity == DiagnosticSeverity.Info, $"{rule.Id} is not Info by default");
			Check(rule.IsEnabledByDefault, $"{rule.Id} is disabled by default");
		}

		const string source = @"
using System;
using System.Collections.Generic;

class Sample
{
    void Update()
    {
        Action a = () => { };
        foreach (var item in (IEnumerable<int>)new List<int>()) { }
        object boxed = 42;
    }
}
";
		var defaults = AnalyzeHotPathAllocations(source);
		CheckDiagnosticCount(defaults, HotPathAllocationAnalyzer.DelegateAllocationId, 1);
		CheckDiagnosticCount(defaults, HotPathAllocationAnalyzer.InterfaceForeachId, 1);
		CheckDiagnosticCount(defaults, HotPathAllocationAnalyzer.BoxingId, 1);
		Check(defaults.All(d => d.Severity == DiagnosticSeverity.Info), "default severity is not Info: " + DescribeDiagnostics(defaults));

		const string config = @"root = true

[*.cs]
dotnet_diagnostic.OI0001.severity = none
dotnet_diagnostic.OI0002.severity = warning
dotnet_diagnostic.OI0003.severity = error
";
		var configured = AnalyzeHotPathAllocations(source, config);
		CheckDiagnosticCount(configured, HotPathAllocationAnalyzer.DelegateAllocationId, 0);
		CheckDiagnosticCount(configured, HotPathAllocationAnalyzer.InterfaceForeachId, 1);
		CheckDiagnosticCount(configured, HotPathAllocationAnalyzer.BoxingId, 1);
		var foreachDiagnostic = configured.Single(d => d.Id == HotPathAllocationAnalyzer.InterfaceForeachId);
		Check(foreachDiagnostic.Severity == DiagnosticSeverity.Warning, "OI0002 was not configured as warning: " + foreachDiagnostic.Severity);
		Check(foreachDiagnostic.DefaultSeverity == DiagnosticSeverity.Info, "OI0002 lost its Info default severity");
		var boxingDiagnostic = configured.Single(d => d.Id == HotPathAllocationAnalyzer.BoxingId);
		Check(boxingDiagnostic.Severity == DiagnosticSeverity.Error, "OI0003 was not configured as error: " + boxingDiagnostic.Severity);
	}

	static void ShipsTheHotPathAllocationAnalyzer()
	{
		const string analyzerFileName = "OpenIdea.Analyzers.dll";
		var shipped = Path.Combine(PackageRoot, "Editor", "Analyzers~", analyzerFileName);
		Check(File.Exists(shipped), "the package does not ship " + analyzerFileName);
		using var stream = File.OpenRead(shipped);
		using var pe = new PEReader(stream);
		var reader = pe.GetMetadataReader();
		var types = reader.TypeDefinitions
			.Select(handle => reader.GetTypeDefinition(handle))
			.Select(definition => reader.GetString(definition.Namespace) + "." + reader.GetString(definition.Name))
			.ToList();
		foreach (var type in new[]
		{
			typeof(HotPathAllocationAnalyzer),
			typeof(AsmdefNamespaceRefactoringProvider),
			typeof(MakeTypeNullableRefactoringProvider),
			typeof(InitializeWithNullForgivingRefactoringProvider),
		})
		{
			Check(types.Contains(type.Namespace + "." + type.Name),
				"the shipped analyzer assembly is stale and does not contain " + type.FullName);
		}

		PackageInfo.ForAssembly = new PackageInfo { resolvedPath = PackageRoot };
		try
		{
			var analyzer = OpenIdeaAnalyzers.AvailableAnalyzers().SingleOrDefault(candidate => candidate.FileName == analyzerFileName);
			Check(analyzer != null, "the shipped analyzer was not discovered in Editor/Analyzers~");
			var view = OpenIdeaSettingsPage.Capture("", "", false);
			Check(view.Analyzers.Any(candidate => candidate.FileName == analyzerFileName),
				"the shipped analyzer is missing from the External Tools analyzer list");
		}
		finally
		{
			PackageInfo.ForAssembly = null;
		}
	}

	static void PersistsSettingsAndDescribesTheSettingsPage()
	{
		var package = NewPackageWithBundledAnalyzer();
		const string extraAnalyzer = "OpenIdea.Analyzers.dll";
		File.WriteAllText(Path.Combine(package, "Editor", "Analyzers~", extraAnalyzer), "");
		var install = Path.Combine(NewScratchFolder(), "OpenIDEA.app");
		var binary = Path.Combine(install, "Contents", "MacOS", "openidea");
		Directory.CreateDirectory(Path.GetDirectoryName(binary));
		File.WriteAllText(binary, "");
		try
		{
			OpenIdeaSettings.FixGeneratedProjects = true;
			OpenIdeaAnalyzers.Enabled = true;
			OpenIdeaSettings.SetAnalyzerEnabled(OpenIdeaAnalyzers.FileName, true);
			OpenIdeaSettings.SetAnalyzerEnabled(extraAnalyzer, false);
			Check(EditorPrefs.GetInt(OpenIdeaSettings.AnalyzerEnabledPrefKey(extraAnalyzer), 1) == 0,
				"the per-analyzer checkbox was not persisted");

			var view = OpenIdeaSettingsPage.Capture("", install, false);
			Check(view.FixGeneratedProjects && view.AnalyzerSetEnabled, "enabled toggles were not read back");
			var extra = view.Analyzers.SingleOrDefault(a => a.FileName == extraAnalyzer);
			var microsoft = view.Analyzers.SingleOrDefault(a => a.FileName == OpenIdeaAnalyzers.FileName);
			Check(extra != null && microsoft != null, "not all package analyzers were discovered: " + string.Join(", ", view.Analyzers.Select(a => a.FileName)));
			Check(!extra.Enabled && !extra.Injected, "the unchecked analyzer is still injected");
			Check(microsoft.Enabled && microsoft.Injected, "the checked analyzer is not injected");
			Check(view.InstallationPath == install && string.IsNullOrEmpty(view.InstallationWarning), "the detected installation was not shown");
			Check(!view.MsBuildConsumeOnly && string.IsNullOrEmpty(view.MsBuildExplanation), "the MSBuild explanation was shown outside MSBuild mode");

			OpenIdeaSettings.SetAnalyzerEnabled(extraAnalyzer, true);
			OpenIdeaSettings.FixGeneratedProjects = false;
			Check(EditorPrefs.GetInt(OpenIdeaSettings.FixGeneratedProjectsPrefKey, 1) == 0, "the fix toggle was not persisted");
			var disabled = OpenIdeaSettingsPage.Capture("", install, false);
			Check(!disabled.FixGeneratedProjects, "the persisted fix toggle was not read back");
			Check(disabled.Analyzers.All(a => !a.Injected), "analyzers are injected while project fixes are off");
		}
		finally
		{
			PackageInfo.ForAssembly = null;
			OpenIdeaSettings.FixGeneratedProjects = true;
			OpenIdeaAnalyzers.Enabled = true;
			OpenIdeaSettings.SetAnalyzerEnabled(OpenIdeaAnalyzers.FileName, true);
			OpenIdeaSettings.SetAnalyzerEnabled(extraAnalyzer, true);
		}
	}

	static void DisablesGeneratedProjectRewritesAndAnalyzerInjection()
	{
		var package = NewPackageWithBundledAnalyzer();
		try
		{
			OpenIdeaSettings.FixGeneratedProjects = false;
			OpenIdeaAnalyzers.Enabled = true;
			var root = NewProject(new ScriptCompilerOptions());
			var existing = Path.Combine(root, "Assembly-CSharp.csproj");
			const string sentinel = "existing csproj untouched";
			File.WriteAllText(existing, sentinel);
			var generator = NewGenerator();
			generator.Sync();

			Check(File.ReadAllText(existing) == sentinel, "rewrote a generated .csproj while project fixes are off");
			Check(!File.Exists(Path.Combine(root, "unity-app.slnx")), "generated a solution while project fixes are off");
			Check(!File.Exists(Path.Combine(root, "Game.Core.csproj")), "generated a new .csproj while project fixes are off");
			Check(!generator.SyncIfNeeded(new[] { "Assets/Scripts/Enemy.cs" }, new string[0]), "synced project files while project fixes are off");
			Check(File.ReadAllText(existing) == sentinel, "SyncIfNeeded rewrote the generated .csproj");

			var editorConfig = Path.Combine(root, ".editorconfig");
			Check(File.Exists(editorConfig), "the .editorconfig fallback was not written");
			Check(File.ReadAllText(editorConfig).Contains("dotnet_diagnostic.IDE0051.severity = none"), "the .editorconfig fallback is missing");

			OpenIdeaSettings.FixGeneratedProjects = true;
			generator.Sync();
			var generated = File.ReadAllText(existing);
			var bundled = Path.Combine(package, "Editor", "Analyzers~", OpenIdeaAnalyzers.FileName).NormalizePathSeparators();
			Check(generated.Contains($"<Analyzer Include=\"{bundled}\" />"), "the bundled analyzer was not injected after fixes were re-enabled:\n" + generated);
		}
		finally
		{
			PackageInfo.ForAssembly = null;
			OpenIdeaSettings.FixGeneratedProjects = true;
			OpenIdeaAnalyzers.Enabled = true;
		}
	}

	static void DiscoversAndInjectsSelectedPackageAnalyzers()
	{
		var package = NewPackageWithBundledAnalyzer();
		const string extraAnalyzer = "OpenIdea.Analyzers.dll";
		File.WriteAllText(Path.Combine(package, "Editor", "Analyzers~", extraAnalyzer), "");
		try
		{
			OpenIdeaSettings.FixGeneratedProjects = true;
			OpenIdeaAnalyzers.Enabled = true;
			OpenIdeaSettings.SetAnalyzerEnabled(OpenIdeaAnalyzers.FileName, true);
			OpenIdeaSettings.SetAnalyzerEnabled(extraAnalyzer, true);
			var root = NewProject(new ScriptCompilerOptions());
			var generator = NewGenerator();
			generator.Sync();
			var projectPath = Path.Combine(root, "Assembly-CSharp.csproj");
			var microsoft = Path.Combine(package, "Editor", "Analyzers~", OpenIdeaAnalyzers.FileName).NormalizePathSeparators();
			var openidea = Path.Combine(package, "Editor", "Analyzers~", extraAnalyzer).NormalizePathSeparators();

			var project = File.ReadAllText(projectPath);
			Check(project.Contains($"<Analyzer Include=\"{microsoft}\" />"), "the bundled analyzer is not listed:\n" + project);
			Check(project.Contains($"<Analyzer Include=\"{openidea}\" />"), "a newly added package analyzer is not discovered and injected:\n" + project);

			OpenIdeaSettings.SetAnalyzerEnabled(extraAnalyzer, false);
			generator.Sync();
			project = File.ReadAllText(projectPath);
			Check(project.Contains(microsoft) && !project.Contains(openidea), "per-analyzer injection checkbox was not applied:\n" + project);

			OpenIdeaSettings.SetAnalyzerEnabled(OpenIdeaAnalyzers.FileName, false);
			OpenIdeaSettings.SetAnalyzerEnabled(extraAnalyzer, true);
			generator.Sync();
			project = File.ReadAllText(projectPath);
			Check(project.Contains(openidea) && !project.Contains(microsoft), "per-analyzer injection for the Unity analyzer was not applied:\n" + project);
			var editorConfig = Path.Combine(root, ".editorconfig");
			Check(File.Exists(editorConfig) && File.ReadAllText(editorConfig).Contains("dotnet_diagnostic.IDE0051.severity = none"),
				"the .editorconfig fallback was not synchronized when only non-Unity analyzers are injected");

			OpenIdeaAnalyzers.Enabled = false;
			generator.Sync();
			project = File.ReadAllText(projectPath);
			Check(!project.Contains(openidea) && !project.Contains(microsoft), "the analyzer-set toggle did not disable package analyzer injection:\n" + project);
		}
		finally
		{
			PackageInfo.ForAssembly = null;
			OpenIdeaSettings.FixGeneratedProjects = true;
			OpenIdeaAnalyzers.Enabled = true;
			OpenIdeaSettings.SetAnalyzerEnabled(OpenIdeaAnalyzers.FileName, true);
			OpenIdeaSettings.SetAnalyzerEnabled(extraAnalyzer, true);
		}
	}

	static void UpdatesEditorConfigFromTheSettingsPage()
	{
		var package = NewPackageWithBundledAnalyzer();
		try
		{
			OpenIdeaSettings.FixGeneratedProjects = true;
			OpenIdeaAnalyzers.Enabled = false;
			var root = NewProject(new ScriptCompilerOptions());
			var path = Path.Combine(root, ".editorconfig");
			const string existing = "root = true\n";
			File.WriteAllText(path, existing);
			OpenIdeaSettingsPage.ResetEditorConfigStatus();

			var added = OpenIdeaSettingsPage.UpdateEditorConfig(root);
			Check(added.Success && added.Changed, "the explicit update did not report adding the fallback: " + added.Message);
			Check(added.Message.Contains(".editorconfig"), "the update feedback does not mention .editorconfig: " + added.Message);
			Check(File.ReadAllText(path).Contains("dotnet_diagnostic.IDE0051.severity = none"), "the explicit update did not write the fallback");
			var addedView = OpenIdeaSettingsPage.Capture(root, "", false);
			Check(addedView.EditorConfigStatus == added.Message && !addedView.EditorConfigStatusWarning, "the settings page did not show the update feedback");

			var unchanged = OpenIdeaSettingsPage.UpdateEditorConfig(root);
			Check(unchanged.Success && !unchanged.Changed, "a no-op update was reported as changed");
			Check(unchanged.Message.Contains("up to date"), "a no-op update had no up-to-date feedback: " + unchanged.Message);
			var unchangedView = OpenIdeaSettingsPage.Capture(root, "", false);
			Check(unchangedView.EditorConfigStatus == unchanged.Message && !unchangedView.EditorConfigStatusWarning, "the settings page did not show the no-op feedback");

			OpenIdeaAnalyzers.Enabled = true;
			var removed = OpenIdeaSettingsPage.UpdateEditorConfig(root);
			Check(removed.Success && removed.Changed, "the explicit update did not report removing the fallback: " + removed.Message);
			Check(File.ReadAllText(path) == existing, "the explicit update did not restore the user's .editorconfig:\n" + File.ReadAllText(path));
			var removedView = OpenIdeaSettingsPage.Capture(root, "", false);
			Check(removedView.EditorConfigStatus == removed.Message && !removedView.EditorConfigStatusWarning, "the settings page did not show the removal feedback");

			var missingRoot = OpenIdeaSettingsPage.UpdateEditorConfig("");
			Check(!missingRoot.Success && missingRoot.Message.Contains("No Unity project"), "a missing project root had no failure feedback");
		}
		finally
		{
			PackageInfo.ForAssembly = null;
			OpenIdeaSettings.FixGeneratedProjects = true;
			OpenIdeaAnalyzers.Enabled = true;
			OpenIdeaSettingsPage.ResetEditorConfigStatus();
		}
	}

	static object InvokeMenuItem(string menuPath, bool validate)
	{
		var method = typeof(OpenIdeaMenu)
			.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
			.SingleOrDefault(candidate => candidate.GetCustomAttributes(typeof(MenuItem), false)
				.OfType<MenuItem>()
				.Any(attribute => attribute.menuItem == menuPath && attribute.validate == validate));
		Check(method != null, $"no {(validate ? "validation" : "command")} menu entry for '{menuPath}'");
		return method.Invoke(null, null);
	}

	static void RegistersOpenIdeaMenuEntriesAndValidation()
	{
		Check(OpenIdeaMenu.MenuRoot == "OpenIDEA/Unity", "the menu root is not OpenIDEA/Unity");
		NewProject();
		PackageInfo.ForAssembly = new PackageInfo
		{
			documentationUrl = "https://example.test/openidea/unity",
			resolvedPath = PackageRoot,
		};
		try
		{
			foreach (var path in new[]
			{
				OpenIdeaMenu.RegenerateProjectFilesMenu,
				OpenIdeaMenu.UpdateEditorConfigMenu,
				OpenIdeaMenu.OpenDocumentationMenu,
			})
			{
				Check(path.StartsWith(OpenIdeaMenu.MenuRoot + "/", StringComparison.Ordinal), $"'{path}' is outside {OpenIdeaMenu.MenuRoot}");
				Check((bool)InvokeMenuItem(path, true), $"the menu entry '{path}' is disabled");
			}

			var dataPath = Application.dataPath;
			Application.dataPath = "";
			try
			{
				Check(!(bool)InvokeMenuItem(OpenIdeaMenu.RegenerateProjectFilesMenu, true), "regeneration is enabled without a Unity project");
				Check(!(bool)InvokeMenuItem(OpenIdeaMenu.UpdateEditorConfigMenu, true), "the .editorconfig update is enabled without a Unity project");
			}
			finally
			{
				Application.dataPath = dataPath;
			}
		}
		finally
		{
			PackageInfo.ForAssembly = null;
		}

		Check(!(bool)InvokeMenuItem(OpenIdeaMenu.OpenDocumentationMenu, true), "documentation is enabled without a package");
		Check(!OpenIdeaMenu.OpenDocumentation(), "documentation opened without a package");
	}

	static void MenuRegeneratesProjectFilesAndUpdatesEditorConfig()
	{
		NewPackageWithBundledAnalyzer();
		OpenIdeaSettings.FixGeneratedProjects = true;
		OpenIdeaAnalyzers.Enabled = false;
		try
		{
			var root = NewProject(new ScriptCompilerOptions());
			InvokeMenuItem(OpenIdeaMenu.RegenerateProjectFilesMenu, false);
			Check(File.Exists(Path.Combine(root, "unity-app.slnx")), "the menu did not generate the solution");
			Check(File.Exists(Path.Combine(root, "Assembly-CSharp.csproj")), "the menu did not generate the project files");

			var path = Path.Combine(root, ".editorconfig");
			const string existing = "root = true\n";
			File.WriteAllText(path, existing);
			InvokeMenuItem(OpenIdeaMenu.UpdateEditorConfigMenu, false);
			Check(File.ReadAllText(path).Contains("dotnet_diagnostic.IDE0051.severity = none"), "the menu did not add the .editorconfig fallback");

			OpenIdeaAnalyzers.Enabled = true;
			InvokeMenuItem(OpenIdeaMenu.UpdateEditorConfigMenu, false);
			Check(File.ReadAllText(path) == existing, "the menu did not remove the .editorconfig fallback:\n" + File.ReadAllText(path));
		}
		finally
		{
			PackageInfo.ForAssembly = null;
			OpenIdeaSettings.FixGeneratedProjects = true;
			OpenIdeaAnalyzers.Enabled = true;
			OpenIdeaSettingsPage.ResetEditorConfigStatus();
		}
	}

	static void MenuOpensPackageDocumentation()
	{
		const string documentationUrl = "https://example.test/openidea/unity";
		PackageInfo.ForAssembly = new PackageInfo
		{
			documentationUrl = documentationUrl,
			resolvedPath = PackageRoot,
		};
		try
		{
			var before = Application.OpenedURLs.Count;
			InvokeMenuItem(OpenIdeaMenu.OpenDocumentationMenu, false);
			Check(Application.OpenedURLs.Count == before + 1
				&& Application.OpenedURLs[Application.OpenedURLs.Count - 1] == documentationUrl,
				"the menu did not open the package documentation URL");
		}
		finally
		{
			PackageInfo.ForAssembly = null;
		}

		var dir = NewScratchFolder();
		var readme = Path.Combine(dir, "README.md");
		File.WriteAllText(readme, "# OpenIDEA Editor for Unity\n");
		PackageInfo.ForAssembly = new PackageInfo { resolvedPath = dir };
		try
		{
			var before = EditorUtility.OpenedWithDefaultApp.Count;
			InvokeMenuItem(OpenIdeaMenu.OpenDocumentationMenu, false);
			Check(EditorUtility.OpenedWithDefaultApp.Count == before + 1
				&& EditorUtility.OpenedWithDefaultApp[EditorUtility.OpenedWithDefaultApp.Count - 1] == readme,
				"the menu did not open the package README when no URL is configured");
		}
		finally
		{
			PackageInfo.ForAssembly = null;
		}
	}

	static void ShowsInstallationAndMsBuildMessages()
	{
		var dir = NewScratchFolder();
		var app = Path.Combine(dir, "OpenIDEA.app");
		var binary = Path.Combine(app, "Contents", "MacOS", "openidea");
		Directory.CreateDirectory(Path.GetDirectoryName(binary));
		File.WriteAllText(binary, "");

		var valid = OpenIdeaSettingsPage.Capture("", app, false);
		Check(valid.InstallationPath == app, "the detected installation path was not shown");
		Check(string.IsNullOrEmpty(valid.InstallationWarning), "a valid installation warned: " + valid.InstallationWarning);

		var missing = OpenIdeaSettingsPage.Capture("", Path.Combine(dir, "Missing.app"), false);
		Check(!string.IsNullOrEmpty(missing.InstallationWarning) && missing.InstallationWarning.Contains("not found"),
			"a missing binary did not warn: " + missing.InstallationWarning);

		var emptyApp = Path.Combine(dir, "Empty.app");
		Directory.CreateDirectory(emptyApp);
		var noBinary = OpenIdeaSettingsPage.Capture("", emptyApp, false);
		Check(!string.IsNullOrEmpty(noBinary.InstallationWarning) && noBinary.InstallationWarning.Contains("openidea"),
			"an app bundle without its binary did not warn: " + noBinary.InstallationWarning);

		var none = OpenIdeaSettingsPage.Capture("", "", false);
		Check(!string.IsNullOrEmpty(none.InstallationWarning), "no detected installation did not warn");

		var msbuild = OpenIdeaSettingsPage.Capture("", app, true);
		Check(msbuild.MsBuildConsumeOnly, "the MSBuild flag was not shown");
		Check(msbuild.MsBuildExplanation == OpenIdeaSettingsPage.MsBuildConsumeOnlyMessage, "the MSBuild explanation differs from the displayed message");
		Check(msbuild.MsBuildExplanation.Contains("consume-only") && msbuild.MsBuildExplanation.Contains(".csproj") && msbuild.MsBuildExplanation.Contains("analyzers"),
			"the MSBuild explanation is not consume-only: " + msbuild.MsBuildExplanation);
	}

	static void DetectsMsBuildPipelineAndItsFallbacks()
	{
		var root = NewScratchFolder();
		Directory.CreateDirectory(Path.Combine(root, "ProjectSettings"));
		var settings = Path.Combine(root, "ProjectSettings", "EditorSettings.asset");
		var entryProject = Path.Combine(root, MsBuildPipeline.EntryPointProject);
		var msBuildDirectory = Path.Combine(root, "Library", "MSBuild");

		var inactive = MsBuildPipeline.Detect(root);
		Check(!inactive.IsActive && inactive.Source == MsBuildPipelineSource.None, "a clean project was detected as MSBuild");

		File.WriteAllText(settings, "EditorSettings:\n  m_EnableMSBuildCompilationPipeline: 1\n");
		var enabled = MsBuildPipeline.Detect(root);
		Check(enabled.IsActive && enabled.Source == MsBuildPipelineSource.EditorSettings, "EditorSettings did not enable MSBuild mode");
		Check(enabled.Strategy == ProjectGenerationStrategy.ConsumeOnly, "MSBuild mode did not select the consume-only strategy");

		File.WriteAllText(entryProject, "");
		Directory.CreateDirectory(msBuildDirectory);
		File.WriteAllText(settings, "EditorSettings:\n  m_EnableMSBuildCompilationPipeline: 0\n");
		Check(!MsBuildPipeline.Detect(root).IsActive, "an explicit EditorSettings false was overridden by old stage files");

		File.WriteAllText(settings, "EditorSettings:\n  m_OtherSetting: 1\n");
		var byEntryPoint = MsBuildPipeline.Detect(root);
		Check(byEntryPoint.IsActive && byEntryPoint.Source == MsBuildPipelineSource.EntryPointProject,
			"Main.EntryPoint.csproj was not a fallback signal");
		File.Delete(entryProject);
		var byDirectory = MsBuildPipeline.Detect(root);
		Check(byDirectory.IsActive && byDirectory.Source == MsBuildPipelineSource.MsBuildDirectory,
			"Library/MSBuild was not a fallback signal");
		File.Delete(settings);
		Check(MsBuildPipeline.Detect(root).Source == MsBuildPipelineSource.MsBuildDirectory, "the fallback changed when EditorSettings.asset was absent");

		Check(MsBuildPipeline.TryReadEditorSettingsFlag("  m_EnableMSBuildCompilationPipeline: true\n", out var flag) && flag,
			"a true setting was not recognized");
		Check(MsBuildPipeline.TryReadEditorSettingsFlag("  m_EnableMSBuildCompilationPipeline: 0\n", out flag) && !flag,
			"a false setting was not recognized");
		Check(!MsBuildPipeline.TryReadEditorSettingsFlag("  m_OtherSetting: 1\n", out _),
			"an unrelated setting was taken for the MSBuild switch");

		var cacheRoot = NewScratchFolder();
		Directory.CreateDirectory(Path.Combine(cacheRoot, "Assets"));
		Directory.CreateDirectory(Path.Combine(cacheRoot, "ProjectSettings"));
		Application.dataPath = Path.Combine(cacheRoot, "Assets");
		MsBuildPipeline.Invalidate();
		try
		{
			Check(!MsBuildPipeline.IsEnabled, "cached mode enabled without a signal");
			File.WriteAllText(Path.Combine(cacheRoot, "ProjectSettings", "EditorSettings.asset"),
				"EditorSettings:\n  m_EnableMSBuildCompilationPipeline: 1\n");
			Check(!MsBuildPipeline.IsEnabled, "the cached detection changed before invalidation");

			EditorApplication.NotifyProjectChanged();
			Check(MsBuildPipeline.IsEnabled && MsBuildPipeline.Source == MsBuildPipelineSource.EditorSettings,
				"projectChanged did not invalidate the cached detection");
			Check(MsBuildPipeline.CleanupStaleGeneratedProjects().Removed.Length == 0, "cleanup ran on files that were not present");

			File.Delete(Path.Combine(cacheRoot, "ProjectSettings", "EditorSettings.asset"));
			MsBuildPipeline.Invalidate();
			Check(!MsBuildPipeline.IsEnabled, "explicit invalidation did not clear the cache");
		}
		finally
		{
			MsBuildPipeline.Invalidate();
		}
	}

	static void CleansOnlyStaleGeneratedFilesSafely()
	{
		const string marker = "<UnityProjectGenerator>Package</UnityProjectGenerator>";
		var root = NewScratchFolder();
		var projectName = Path.GetFileName(root);
		Directory.CreateDirectory(Path.Combine(root, "Tools"));
		File.WriteAllText(Path.Combine(root, "Generated.csproj"), "<Project>" + marker + "</Project>");
		File.WriteAllText(Path.Combine(root, "OtherGenerated.csproj"), "<Project>" + marker + "</Project>");
		File.WriteAllText(Path.Combine(root, "User.csproj"), "<Project><PropertyGroup /></Project>");
		File.WriteAllText(Path.Combine(root, MsBuildPipeline.EntryPointProject), "<Project>" + marker + "</Project>");
		File.WriteAllText(Path.Combine(root, "Assembly-CSharp.gen.csproj"), "<Project>" + marker + "</Project>");
		File.WriteAllText(Path.Combine(root, "Tools", "Nested.csproj"), "<Project>" + marker + "</Project>");
		File.WriteAllText(Path.Combine(root, projectName + ".slnx"), string.Join("\r\n", new[]
		{
			"<Solution>",
			"  <Project Path=\"Generated.csproj\" />",
			"  <Project Path=\"OtherGenerated.csproj\" />",
			"</Solution>",
			"",
		}));

		var result = MsBuildPipeline.CleanupStaleGeneratedProjects(root);
		Check(result.Changed, "no stale generated files were removed");
		Check(result.Removed.Contains("Generated.csproj") && result.Removed.Contains("OtherGenerated.csproj")
			&& result.Removed.Contains(projectName + ".slnx"),
			"the generated projects/solution were not removed: " + string.Join(", ", result.Removed));
		Check(!File.Exists(Path.Combine(root, "Generated.csproj")) && !File.Exists(Path.Combine(root, "OtherGenerated.csproj"))
			&& !File.Exists(Path.Combine(root, projectName + ".slnx")),
			"a removed generated file still exists");
		foreach (var kept in new[] { "User.csproj", MsBuildPipeline.EntryPointProject, "Assembly-CSharp.gen.csproj", Path.Combine("Tools", "Nested.csproj") })
			Check(File.Exists(Path.Combine(root, kept)), kept + " was deleted");
		Check(result.Kept.Contains("User.csproj") && result.Kept.Contains(MsBuildPipeline.EntryPointProject)
			&& result.Kept.Contains("Assembly-CSharp.gen.csproj"), "kept files were not reported");
		Check(File.ReadAllText(Path.Combine(root, MsBuildPipeline.EntryPointProject)).Contains(marker), "Main.EntryPoint.csproj was modified");

		var second = MsBuildPipeline.CleanupStaleGeneratedProjects(root);
		Check(!second.Changed, "a second cleanup removed more files: " + string.Join(", ", second.Removed));

		// A solution that references a user/external project must be left alone.
		var customRoot = NewScratchFolder();
		var customName = Path.GetFileName(customRoot);
		File.WriteAllText(Path.Combine(customRoot, "Generated.csproj"), "<Project>" + marker + "</Project>");
		var customSolution = Path.Combine(customRoot, customName + ".slnx");
		var customSolutionText = string.Join("\r\n", new[]
		{
			"<Solution>",
			"  <Project Path=\"Generated.csproj\" />",
			"  <Project Path=\"Tools/External.csproj\" />",
			"</Solution>",
			"",
		});
		File.WriteAllText(customSolution, customSolutionText);
		var customResult = MsBuildPipeline.CleanupStaleGeneratedProjects(customRoot);
		Check(customResult.Removed.SequenceEqual(new[] { "Generated.csproj" }), "the generated project was not cleaned next to a custom solution");
		Check(File.ReadAllText(customSolution) == customSolutionText, "a solution with an external project was changed");

		// A hand-written solution and project are never removed.
		var userRoot = NewScratchFolder();
		var userName = Path.GetFileName(userRoot);
		File.WriteAllText(Path.Combine(userRoot, "User.csproj"), "<Project />");
		var userSolution = Path.Combine(userRoot, userName + ".slnx");
		File.WriteAllText(userSolution, "<Solution>\r\n  <Project Path=\"User.csproj\" />\r\n</Solution>\r\n");
		var userResult = MsBuildPipeline.CleanupStaleGeneratedProjects(userRoot);
		Check(!userResult.Changed && File.Exists(Path.Combine(userRoot, "User.csproj")) && File.Exists(userSolution),
			"a user-authored project/solution was touched");

		// A legacy generated .sln is cleaned, while one with an external project is kept.
		var legacyRoot = NewScratchFolder();
		var legacyName = Path.GetFileName(legacyRoot);
		File.WriteAllText(Path.Combine(legacyRoot, "Legacy.csproj"), "<Project>" + marker + "</Project>");
		var legacySolution = Path.Combine(legacyRoot, legacyName + ".sln");
		File.WriteAllText(legacySolution, string.Join("\r\n", new[]
		{
			"Microsoft Visual Studio Solution File, Format Version 12.00",
			"Project(\"{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}\") = \"Legacy\", \"Legacy.csproj\", \"{11111111-1111-1111-1111-111111111111}\"",
			"EndProject",
			"",
		}));
		var legacyResult = MsBuildPipeline.CleanupStaleGeneratedProjects(legacyRoot);
		Check(legacyResult.Removed.Contains("Legacy.csproj") && legacyResult.Removed.Contains(legacyName + ".sln"),
			"a generated legacy solution/project was not removed");
		Check(!File.Exists(legacySolution), "the generated legacy solution still exists");

		File.WriteAllText(Path.Combine(legacyRoot, "Legacy.csproj"), "<Project>" + marker + "</Project>");
		File.WriteAllText(legacySolution, string.Join("\r\n", new[]
		{
			"Microsoft Visual Studio Solution File, Format Version 12.00",
			"Project(\"{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}\") = \"Legacy\", \"Legacy.csproj\", \"{11111111-1111-1111-1111-111111111111}\"",
			"EndProject",
			"Project(\"{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}\") = \"External\", \"tools\\External.csproj\", \"{22222222-2222-2222-2222-222222222222}\"",
			"EndProject",
			"",
		}));
		var externalResult = MsBuildPipeline.CleanupStaleGeneratedProjects(legacyRoot);
		Check(externalResult.Removed.SequenceEqual(new[] { "Legacy.csproj" }) && File.Exists(legacySolution),
			"a legacy solution with an external project was removed");
	}

	static void RuntimeMsBuildModeIsConsumeOnlyAndCleansStaleProjects()
	{
		var previousFix = OpenIdeaSettings.FixGeneratedProjects;
		var previousAnalyzers = OpenIdeaSettings.AnalyzerSetEnabled;
		try
		{
			OpenIdeaSettings.FixGeneratedProjects = true;
			OpenIdeaSettings.AnalyzerSetEnabled = true;
			PackageInfo.ForAssembly = null;
			var root = NewProject(new ScriptCompilerOptions());
			var generator = NewGenerator();
			generator.Sync();
			Check(File.Exists(Path.Combine(root, "Assembly-CSharp.csproj")), "the initial legacy project was not generated");
			Check(File.Exists(Path.Combine(root, "unity-app.slnx")), "the initial legacy solution was not generated");

			var userProject = Path.Combine(root, "User.csproj");
			File.WriteAllText(userProject, "<Project>user</Project>");
			var userSolution = Path.Combine(root, "Manual.slnx");
			File.WriteAllText(userSolution, "<Solution>\r\n  <Project Path=\"User.csproj\" />\r\n</Solution>\r\n");
			var editorConfig = Path.Combine(root, ".editorconfig");
			File.WriteAllText(editorConfig, "root = true\n");
			var entryPoint = Path.Combine(root, MsBuildPipeline.EntryPointProject);
			File.WriteAllText(entryPoint, "<Project />");

			Directory.CreateDirectory(Path.Combine(root, "ProjectSettings"));
			File.WriteAllText(Path.Combine(root, "ProjectSettings", "EditorSettings.asset"),
				"EditorSettings:\n  m_EnableMSBuildCompilationPipeline: 1\n");
			MsBuildPipeline.Invalidate();

			Check(OpenIdeaSettingsPage.MsBuildConsumeOnly, "runtime MSBuild mode was not consume-only");
			var view = OpenIdeaSettingsPage.Capture(root);
			Check(view.MsBuildConsumeOnly && view.MsBuildExplanation == OpenIdeaSettingsPage.MsBuildConsumeOnlyMessage,
				"the settings page did not show the runtime MSBuild consume-only message");
			Check(!OpenIdeaMenu.CanRegenerateProjectFiles(), "regeneration stayed enabled in runtime MSBuild mode");
			Check(!OpenIdeaMenu.CanUpdateEditorConfig(), "the .editorconfig update stayed enabled in runtime MSBuild mode");
			Check(!OpenIdeaAnalyzers.SuppressUnusedMembers(), "analyzers suppress members in runtime MSBuild mode");

			var update = OpenIdeaSettingsPage.UpdateEditorConfig(root);
			Check(!update.Success && update.Message == OpenIdeaSettingsPage.MsBuildConsumeOnlyMessage,
				"an explicit .editorconfig update ran in runtime MSBuild mode: " + update.Message);
			Check(File.ReadAllText(editorConfig) == "root = true\n", "the .editorconfig was modified in runtime MSBuild mode");

			generator.Sync();
			Check(!File.Exists(Path.Combine(root, "Assembly-CSharp.csproj")), "a generated project was not cleaned in runtime MSBuild mode");
			Check(!File.Exists(Path.Combine(root, "Game.Core.csproj")) && !File.Exists(Path.Combine(root, "unity-app.slnx")),
				"a stale generated project/solution was left behind in runtime MSBuild mode");
			Check(File.ReadAllText(userProject) == "<Project>user</Project>" && File.Exists(userSolution),
				"a user project/solution was removed in runtime MSBuild mode");
			Check(File.Exists(entryPoint), "Unity's entry point project was removed");
			Check(File.ReadAllText(editorConfig) == "root = true\n", "Sync modified .editorconfig in runtime MSBuild mode");
			Check(!generator.SyncIfNeeded(new[] { "Assets/Scripts/Enemy.cs" }, new string[0]),
				"SyncIfNeeded claimed to sync in runtime MSBuild mode");

			// The editor's sync entry points also clean stale files without generating replacements.
			var editor = new OpenIdeaEditor();
			foreach (var entry in new[] { "StaleFromSyncAll.csproj", "StaleFromSyncIfNeeded.csproj" })
				File.WriteAllText(Path.Combine(root, entry), "<Project><UnityProjectGenerator>Package</UnityProjectGenerator></Project>");
			editor.SyncAll();
			Check(!File.Exists(Path.Combine(root, "StaleFromSyncAll.csproj")), "SyncAll did not clean a stale generated project");
			editor.SyncIfNeeded(new string[0], new string[0], new string[0], new string[0], new string[0]);
			Check(!File.Exists(Path.Combine(root, "StaleFromSyncIfNeeded.csproj")), "SyncIfNeeded did not clean a stale generated project");

			File.WriteAllText(Path.Combine(root, "StaleFromRegenerate.csproj"),
				"<Project><UnityProjectGenerator>Package</UnityProjectGenerator></Project>");
			OpenIdeaEditor.RegenerateProjectFiles();
			Check(!File.Exists(Path.Combine(root, "StaleFromRegenerate.csproj")), "RegenerateProjectFiles did not clean a stale generated project");
			Check(!editor.OpenProject("Assets/Textures/Grass.png", -1, -1), "consume-only OpenProject claimed a texture");
			Check(File.ReadAllText(userProject) == "<Project>user</Project>", "the user project was modified");
		}
		finally
		{
			PackageInfo.ForAssembly = null;
			OpenIdeaSettings.FixGeneratedProjects = previousFix;
			OpenIdeaSettings.AnalyzerSetEnabled = previousAnalyzers;
			OpenIdeaSettingsPage.ResetEditorConfigStatus();
			MsBuildPipeline.Invalidate();
		}
	}

	static void ReadsCscRspNullableForms()
	{
		var bare = ProjectWithCscRsp("-nullable");
		Check(bare.Contains("<Nullable>enable</Nullable>"), "bare -nullable did not enable nullable:\n" + bare);

		var plus = ProjectWithCscRsp("-nullable+");
		Check(plus.Contains("<Nullable>enable</Nullable>"), "-nullable+ did not enable nullable:\n" + plus);

		var minus = ProjectWithCscRsp("-nullable-");
		Check(minus.Contains("<Nullable>disable</Nullable>"), "-nullable- did not disable nullable:\n" + minus);

		foreach (var value in new[] { "enable", "disable", "warnings", "annotations" })
		{
			var project = ProjectWithCscRsp("-nullable:" + value);
			Check(project.Contains($"<Nullable>{value}</Nullable>"), $"-nullable:{value} changed:\n" + project);
		}
	}

	static void ReadsCscRspBareNoWarn()
	{
		var bare = ProjectWithCscRsp("-nowarn");
		Check(bare.Contains("<WarningLevel>0</WarningLevel>"), "bare -nowarn did not suppress all warnings:\n" + bare);
		Check(bare.Contains("<NoWarn>0169;USG0001</NoWarn>"), "bare -nowarn changed the default NoWarn:\n" + bare);

		var codes = ProjectWithCscRsp("-nowarn:CS0618;CS0168");
		Check(codes.Contains("<NoWarn>0169;USG0001;CS0618;CS0168</NoWarn>"), "-nowarn codes were not merged:\n" + codes);
		Check(!codes.Contains("<WarningLevel>"), "-nowarn codes suppressed all warnings:\n" + codes);
	}

	static void FallsBackToCSharp9ForUnknownLanguageVersion()
	{
		foreach (var languageVersion in new[] { null, "unknown" })
		{
			var root = NewProject(new ScriptCompilerOptions { LanguageVersion = languageVersion });
			NewGenerator().Sync();
			var project = File.ReadAllText(Path.Combine(root, "Assembly-CSharp.csproj"));
			Check(project.Contains("<LangVersion>9.0</LangVersion>"), $"unknown language version {languageVersion ?? "<null>"} did not fall back to 9.0:\n" + project);
		}

		var overrideProject = ProjectWithCscRsp("-langversion:7.3");
		Check(overrideProject.Contains("<LangVersion>7.3</LangVersion>"), "-langversion from csc.rsp was not kept:\n" + overrideProject);
	}

	static void PicksTheNewestVsCodeUnityExtensionByVersion()
	{
		string Newest(params string[] versions) =>
			ProjectGeneration.NewestVersion(versions.Select(v => "/ext/visualstudiotoolsforunity.vstuc-" + v));

		Check(Newest("1.9.0", "1.10.0") == "/ext/visualstudiotoolsforunity.vstuc-1.10.0", "1.10.0 must beat 1.9.0");
		Check(Newest("1.2.1", "1.10.0", "1.9.9") == "/ext/visualstudiotoolsforunity.vstuc-1.10.0", "1.10.0 must beat 1.2.1 and 1.9.9");
		Check(Newest("1.2.0-darwin-arm64", "1.1.9") == "/ext/visualstudiotoolsforunity.vstuc-1.2.0-darwin-arm64", "a platform-tagged version");
		Check(Newest("preview", "0.1.0") == "/ext/visualstudiotoolsforunity.vstuc-0.1.0", "a non-version suffix sorts last");
		Check(Newest() == null, "no extension");
	}

	static void KeepsTheUncPrefixWhenCollapsingSeparators()
	{
		string Collapse(string path) => FileUtility.CollapseDoubledWinSeparators(path);
		Check(Collapse(@"\\server\share\dir") == @"\\server\share\dir", "a UNC path");
		Check(Collapse(@"\\server\share\\Game") == @"\\server\share\Game", "doubled separators after the UNC prefix");
		Check(Collapse(@"C:\\Games\\My Game") == @"C:\Games\My Game", "a drive path");
		Check(Collapse(@"\\\\server\share") == @"\\server\share", "four leading separators become a UNC prefix");
		Check(Collapse(@"\\\\\\server\\\share") == @"\\server\share", "longer runs, at the start and inside");
	}

	static void FindsAppImagesInAnyCaseAndSkipsUnreadableFolders()
	{
		var dir = NewScratchFolder();
		foreach (var name in new[] { "OpenIDEA_0.1.59_amd64.AppImage", "openidea.appimage", "notes.txt" })
			File.WriteAllText(Path.Combine(dir, name), "");
		var found = Discovery.AppImages(dir).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToArray();
		Check(found.SequenceEqual(new[] { "OpenIDEA_0.1.59_amd64.AppImage", "openidea.appimage" }), "found: " + string.Join(", ", found));
		Check(Discovery.AppImages(Path.Combine(dir, "missing")).Length == 0, "a missing folder");

		// Root reads a mode-000 folder anyway, and Windows has no Unix modes.
		if (OperatingSystem.IsWindows() || Environment.IsPrivilegedProcess)
			return;
		var locked = Directory.CreateDirectory(Path.Combine(dir, "locked")).FullName;
		File.SetUnixFileMode(locked, UnixFileMode.None);
		try
		{
			Check(Discovery.AppImages(locked).Length == 0, "an unreadable folder");
		}
		finally
		{
			File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		}
	}

	static void UpdatesOnlyTheAffectedProjectWhenAScriptIsAdded()
	{
		var root = NewProject();
		var generator = NewGenerator();
		generator.Sync();
		var core = Path.Combine(root, "Game.Core.csproj");
		var before = File.GetLastWriteTimeUtc(core);
		File.SetLastWriteTimeUtc(core, before.AddMinutes(-5));
		var stamped = File.GetLastWriteTimeUtc(core);

		Check(!generator.SyncIfNeeded(new[] { "Assets/Textures/Grass.png" }, new string[0]), "synced for a texture");

		var game = CompilationPipeline.Editor[0];
		CompilationPipeline.Editor[0] = new Assembly(game.name, game.outputPath, game.sourceFiles.Append("Assets/Scripts/Enemy.cs").ToArray(),
			game.defines, game.assemblyReferences, game.compiledAssemblyReferences, game.flags, game.compilerOptions, game.rootNamespace);
		Check(generator.SyncIfNeeded(new[] { "Assets/Scripts/Enemy.cs" }, new string[0]), "did not sync for a new script");

		Check(File.ReadAllText(Path.Combine(root, "Assembly-CSharp.csproj")).Contains("<Compile Include=\"Assets/Scripts/Enemy.cs\" />"),
			"the new script is missing from Assembly-CSharp.csproj");
		Check(File.GetLastWriteTimeUtc(core) == stamped, "rewrote Game.Core.csproj");
	}

	static void ListsUnityAnalyzersAndSourceGenerators()
	{
		var analyzer = "/Applications/Unity/Hub/Editor/6000.0.62f1/Unity.app/Contents/Tools/Unity.SourceGenerators/Unity.SourceGenerators.dll";
		var root = NewProject(new ScriptCompilerOptions { RoslynAnalyzerDllPaths = new[] { analyzer }, LanguageVersion = "latest" });
		NewGenerator().Sync();
		var project = File.ReadAllText(Path.Combine(root, "Assembly-CSharp.csproj"));
		Check(project.Contains($"<Analyzer Include=\"{analyzer}\" />"), "no <Analyzer> item:\n" + project);
		Check(project.Contains("<LangVersion>14.0</LangVersion>"), "\"latest\" was not resolved to Unity's C# version");
	}

	static void LeavesPackageScriptsOutUnlessTheirKindIsTicked()
	{
		var root = NewProject();
		PackageInfo.All.Add(new PackageInfo { name = "com.example.tool", assetPath = "Packages/com.example.tool", source = PackageSource.Registry });
		var tool = new Assembly("Example.Tool", "Library/ScriptAssemblies/Example.Tool.dll", new[] { "Packages/com.example.tool/Tool.cs" },
			Defines, new Assembly[0], new string[0], AssemblyFlags.None, new ScriptCompilerOptions(), "");
		CompilationPipeline.Editor = CompilationPipeline.Editor.Append(tool).ToArray();
		var generator = NewGenerator();

		generator.Sync();
		Check(!File.Exists(Path.Combine(root, "Example.Tool.csproj")), "generated a registry package project by default");

		generator.AssemblyNameProvider.ToggleProjectGeneration(ProjectGenerationFlag.Registry);
		try
		{
			generator.Sync();
			Check(File.Exists(Path.Combine(root, "Example.Tool.csproj")), "Registry packages ticked, but no project");
		}
		finally
		{
			generator.AssemblyNameProvider.ToggleProjectGeneration(ProjectGenerationFlag.Registry);
		}
	}

	static void ReadsTheInstallFolderFromAnUninstallEntry()
	{
		var folder = Path.Combine("Tools", "My IDEs", "OpenIDEA");
		var exe = Path.Combine(folder, "openidea.exe");
		var quoted = Discovery.InstalledApp("OpenIDEA", "\"" + folder + "\"");
		Check(quoted == exe, $"the setup program's quoted folder gave {quoted}");
		var plain = Discovery.InstalledApp("OpenIDEA", folder + Path.DirectorySeparatorChar);
		Check(plain == exe, $"the MSI's folder gave {plain}");
		Check(Discovery.InstalledApp("OpenIDEA Dev", folder) == null, "took another program's entry");
		Check(Discovery.InstalledApp(null, folder) == null, "took an entry without a name");
		Check(Discovery.InstalledApp("OpenIDEA", null) == null, "took an entry without a folder");
		Check(Discovery.InstalledApp("OpenIDEA", "\"\"") == null, "took an empty folder");
	}

	static void RegistersAndRecognizesInstallations()
	{
		RuntimeHelpers.RunClassConstructor(typeof(OpenIdeaEditor).TypeHandle);
		var editor = CodeEditor.Registered.OfType<OpenIdeaEditor>().SingleOrDefault();
		Check(editor != null, "not registered with CodeEditor");

		var dir = NewScratchFolder();
		string Make(string relative, string content)
		{
			var path = Path.Combine(dir, relative);
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			File.WriteAllText(path, content);
			return path;
		}

		Make("OpenIDEA.app/Contents/MacOS/openidea", "\x7fELF");
		Directory.CreateDirectory(Path.Combine(dir, "Empty.app"));
		var exe = Make("win/openidea.exe", "MZ");
		var linux = Make("usr/bin/openidea", "\x7fELF");
		var command = Make("local/bin/openidea", "#!/bin/sh\nexec app \"$@\"\n");
		var appImage = Make("Applications/OpenIDEA_0.1.59_amd64.AppImage", "\x7fELF");
		var other = Make("Applications/Other.AppImage", "\x7fELF");

		Check(editor.TryGetInstallationForPath(Path.Combine(dir, "OpenIDEA.app"), out var installation) && installation.Name == "OpenIDEA",
			"OpenIDEA.app not recognized");
		Check(editor.TryGetInstallationForPath(Path.Combine(dir, "OpenIDEA.app") + "/", out _), "OpenIDEA.app/ not recognized");
		Check(!editor.TryGetInstallationForPath(Path.Combine(dir, "Empty.app"), out _), "an app without the openidea binary was recognized");
		Check(editor.TryGetInstallationForPath(exe, out _), "openidea.exe not recognized");
		Check(editor.TryGetInstallationForPath(linux, out _), "/usr/bin/openidea not recognized");
		Check(editor.TryGetInstallationForPath(appImage, out _), "the OpenIDEA AppImage not recognized");
		Check(!editor.TryGetInstallationForPath(command, out _), "the 'openidea' shell command was taken for the app");
		Check(!editor.TryGetInstallationForPath(other, out _), "another AppImage was recognized");
		Check(!editor.TryGetInstallationForPath(Path.Combine(dir, "missing.exe"), out _), "a missing file was recognized");

		Check(Launcher.Executable(Path.Combine(dir, "OpenIDEA.app")) == Path.Combine(dir, "OpenIDEA.app", "Contents", "MacOS", "openidea"),
			"the app bundle's binary");
		Check(Launcher.Executable(exe) == exe, "a binary is started as it is");

		NewProject();
		Check(!editor.OpenProject("Assets/Textures/Grass.png", -1, -1), "claimed a texture");
	}

	static void BuildsTheApplicationArguments()
	{
		var project = "/Users/me/My Game";
		Check(Launcher.Arguments(project, "", -1, -1) == "\"/Users/me/My Game\"", "Open C# Project");
		Check(Launcher.Arguments(project, "/Users/me/My Game/Assets/A.cs", 12, 5)
			== "\"/Users/me/My Game\" --file \"/Users/me/My Game/Assets/A.cs\" --line 12 --column 5", "file, line and column");
		Check(Launcher.Arguments(project, "/p/A.cs", -1, -1) == "\"/Users/me/My Game\" --file \"/p/A.cs\"", "unknown position");
		Check(Launcher.Arguments(project, "/p/A.cs", 3, 0) == "\"/Users/me/My Game\" --file \"/p/A.cs\" --line 3", "unknown column");

		Check(Launcher.Quote(@"C:\Games\My Game") == "\"C:\\Games\\My Game\"", "backslashes inside");
		Check(Launcher.Quote(@"C:\Games\") == "\"C:\\Games\\\\\"", "trailing backslash");
		Check(Launcher.Quote("a\"b") == "\"a\\\"b\"", "a quote");
		Check(Launcher.Quote("a\\\"b") == "\"a\\\\\\\"b\"", "a backslash before a quote");
	}

	static void ReadsAndWritesMessages()
	{
		// The bytes com.unity.ide.visualstudio sends for ProjectPath "/é".
		var bytes = EditorConnection.Write(MessageType.ProjectPath, "/é");
		Check(bytes.SequenceEqual(new byte[] { 15, 0, 0, 0, 3, 0, 0, 0, 0x2f, 0xc3, 0xa9 }), BitConverter.ToString(bytes));
		Check(EditorConnection.TryRead(bytes, bytes.Length, out var type, out var value) && type == MessageType.ProjectPath && value == "/é", "round trip");
		Check(!EditorConnection.TryRead(bytes, 7, out _, out _), "a truncated header");
		Check(!EditorConnection.TryRead(bytes, 10, out _, out _), "a value longer than the datagram");
		Check(!EditorConnection.TryRead(new byte[] { 1, 0, 0, 0, 0xff, 0xff, 0xff, 0xff }, 8, out _, out _), "a negative length");
	}

	/// <summary>Runs the Editor's update loop once, far enough ahead for the once-a-second checks.</summary>
	static void Tick()
	{
		EditorApplication.timeSinceStartup += 2;
		EditorApplication.update?.Invoke();
	}

	static void Connect()
	{
		RuntimeHelpers.RunClassConstructor(typeof(EditorConnection).TypeHandle);
		CodeEditor.CurrentEditor = new OpenIdeaEditor();
		Tick();
		Check(EditorConnection.LocalEndPoint != null, $"not listening on port {EditorConnection.Port}");
	}

	static UdpClient NewClient()
	{
		var client = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
		client.Connect(IPAddress.Loopback, EditorConnection.Port);
		return client;
	}

	/// <summary>Sends a message, then a Ping, and runs the update loop until the Pong: the message is handled by then.</summary>
	static string Send(UdpClient client, MessageType type, string value = "")
	{
		foreach (var bytes in new[] { EditorConnection.Write(type, value), EditorConnection.Write(MessageType.Ping, "") })
			client.Send(bytes, bytes.Length);

		string answer = null;
		for (var tries = 0; tries < 500; tries++)
		{
			Tick();
			while (client.Available > 0)
			{
				IPEndPoint from = null;
				var bytes = client.Receive(ref from);
				Check(EditorConnection.TryRead(bytes, bytes.Length, out var got, out var text), "an unreadable answer");
				if (got == MessageType.Pong)
					return answer;
				Check(got == type, $"{type} was answered with {got}");
				answer = text;
			}
			System.Threading.Thread.Sleep(10);
		}
		throw new Exception($"no answer after {type}");
	}

	static void ListensOnLoopbackWhileOpenIdeaIsSelected()
	{
		RuntimeHelpers.RunClassConstructor(typeof(EditorConnection).TypeHandle);
		CodeEditor.CurrentEditor = null;
		Tick();
		Check(EditorConnection.LocalEndPoint == null, "listens with another editor selected");

		Connect();
		var local = (IPEndPoint)EditorConnection.LocalEndPoint;
		Check(local.Address.Equals(IPAddress.Loopback), $"listens on {local.Address}, not only on loopback");
		Check(local.Port == 56000 + Environment.ProcessId % 1000 + 2, $"listens on port {local.Port}");

		CodeEditor.CurrentEditor = null;
		Tick();
		Check(EditorConnection.LocalEndPoint == null, "still listens after another editor was selected");
	}

	static void AnswersAndRunsCommands()
	{
		var root = NewProject();
		Connect();
		using var client = NewClient();

		Check(Send(client, MessageType.ProjectPath) == root, "the project path");
		Check(Send(client, MessageType.Version) == OpenIdeaEditor.PackageVersion(), "the package version");
		Check(Send(client, MessageType.State) == "", "the state in Edit mode");

		Send(client, MessageType.Step);
		Check(EditorApplication.Steps == 0, "stepped in Edit mode");
		Send(client, MessageType.Play);
		Check(EditorApplication.isPlaying, "Play");
		Send(client, MessageType.Pause);
		Check(EditorApplication.isPaused, "Pause");
		Check(Send(client, MessageType.State) == "playing paused", "the state while paused");
		Send(client, MessageType.Step);
		Check(EditorApplication.Steps == 1, "Step");
		Send(client, MessageType.Unpause);
		Check(!EditorApplication.isPaused, "Unpause");
		Send(client, MessageType.Stop);
		Check(!EditorApplication.isPlaying, "Stop");

		EditorApplication.isCompiling = EditorUtility.scriptCompilationFailed = true;
		Check(Send(client, MessageType.State) == "compiling errors", "the state while compiling");
		EditorApplication.isCompiling = EditorUtility.scriptCompilationFailed = false;

		// Unknown, empty, malformed and oversized (macOS sends 9216 bytes at most) datagrams leave it answering.
		Send(client, (MessageType)24, "{}");
		foreach (var length in new[] { 0, 3, 9000 })
			client.Send(new byte[length], length);
		Check(Send(client, MessageType.State) == "", "the state after malformed datagrams");
	}

	static void RefreshesAsUnityPreferencesSay()
	{
		Connect();
		using var client = NewClient();
		int Refreshes(string value)
		{
			var before = AssetDatabase.Refreshes;
			Send(client, MessageType.Refresh, value);
			return AssetDatabase.Refreshes - before;
		}

		EditorPrefs.SetInt("kAutoRefreshMode", 0);
		Check(Refreshes("") == 0, "refreshed with Auto Refresh disabled");
		Check(Refreshes(EditorConnection.ForceRefresh) == 1, "an explicit refresh was skipped");
		EditorPrefs.SetInt("kAutoRefreshMode", 1);
		Check(Refreshes("") == 1, "did not refresh with Auto Refresh enabled");
		EditorPrefs.SetInt("kAutoRefreshMode", 2);
		Check(Refreshes("") == 1, "did not refresh outside Play mode");
		EditorApplication.isPlaying = true;
		Check(Refreshes("") == 0, "refreshed in Play mode with Enabled Outside Playmode");
		EditorApplication.isPlaying = false;
	}

	/// <summary>Unity's default is Auto Refresh enabled; no stored preference must not mean disabled.</summary>
	static void RefreshesWhenAutoRefreshHasNoPreference()
	{
		Connect();
		using var client = NewClient();
		EditorPrefs.Clear();
		var before = AssetDatabase.Refreshes;
		Send(client, MessageType.Refresh, "");
		Check(AssetDatabase.Refreshes - before == 1, "refreshed with no Auto Refresh preference stored");

		EditorPrefs.SetInt("kAutoRefresh", 0);
		before = AssetDatabase.Refreshes;
		Send(client, MessageType.Refresh, "");
		Check(AssetDatabase.Refreshes == before, "refreshed with the legacy Auto Refresh preference off");
	}

	static void ReleasesThePortForAReloadAndBindsAgain()
	{
		Connect();
		AssemblyReloadEvents.Reload();
		Check(EditorConnection.LocalEndPoint == null, "kept the socket over a domain reload");
		new UdpClient(new IPEndPoint(IPAddress.Loopback, EditorConnection.Port)).Dispose();
		Connect();
		EditorApplication.Quit();
		Check(EditorConnection.LocalEndPoint == null, "kept the socket after Unity quit");
	}

	static void WaitsForAPortInUse()
	{
		CodeEditor.CurrentEditor = null;
		Tick();
		using (new UdpClient(new IPEndPoint(IPAddress.Loopback, EditorConnection.Port)))
		{
			CodeEditor.CurrentEditor = new OpenIdeaEditor();
			Tick();
			Check(EditorConnection.LocalEndPoint == null, "shared a port another process listens on");

			int Warnings() => Debug.Messages.Count(message => message.Contains($"UDP port {EditorConnection.Port} is not available"));
			Check(Warnings() == 0, "warned before the port had time to become free");
			for (var i = 0; i < 20; i++)
				Tick();
			Check(Warnings() == 1, $"warned {Warnings()} times about the port in use");
		}
		Connect();
	}

	/// <summary>Unity ignores files without a .meta file in an immutable (git) package.</summary>
	static void EveryPackageAssetHasAMetaFile()
	{
		var missing = new List<string>();
		foreach (var path in Directory.EnumerateFileSystemEntries(PackageRoot, "*", SearchOption.AllDirectories))
		{
			var relative = Path.GetRelativePath(PackageRoot, path);
			// Unity skips hidden names and names ending in '~'.
			if (relative.Split(Path.DirectorySeparatorChar).Any(part => part.StartsWith(".") || part.EndsWith("~")))
				continue;
			if (path.EndsWith(".meta"))
				Check(File.Exists(path[..^5]) || Directory.Exists(path[..^5]), $"{relative} has no asset");
			else if (!File.Exists(path + ".meta"))
				missing.Add(relative);
		}
		Check(missing.Count == 0, "no .meta file: " + string.Join(", ", missing));
	}
}

# OpenIDEA Editor for Unity

Unity package `com.openidea.ide`: lists [OpenIDEA](https://github.com/l0ng-ai/openidea) under
**Preferences › External Tools › External Script Editor**, opens scripts in it, generates and updates
the `.slnx` / `.csproj` files its C# language server reads, and lets OpenIDEA refresh, play, pause and step the
running Editor.

## Install

In Unity, open **Window › Package Manager**, choose **+ › Install package from git URL…** and enter:

```
https://github.com/l0ng-ai/openidea-unity.git#v1.1.2
```

Then pick OpenIDEA under **Preferences › External Tools › External Script Editor**. See
[Unity](https://github.com/l0ng-ai/openidea/blob/main/docs/en/languages/unity.mdx) in the OpenIDEA
documentation for the rest.

The **OpenIDEA › Unity** menu regenerates project files, runs the `.editorconfig` update explicitly
and opens the package documentation.

## Connection to the Editor

While OpenIDEA is the selected External Script Editor, the package listens on UDP port
`56000 + <Unity's process id> % 1000 + 2`, on the loopback interface only. It speaks the protocol of Unity's
Visual Studio Editor package (`Ping`, `Play`, `Stop`, `Pause`, `Unpause`, `Refresh`, `Version`, `ProjectPath`)
with two messages of its own:

- `Step` (1000) advances one frame in Play mode.
- `State` (1001) is answered with the words that apply: `playing`, `paused`, `compiling`, `errors` (the scripts
  don't compile).

`Refresh` follows Unity's Auto Refresh preference, unless its value is `force`.

When the port is not available for 10 seconds, because another program uses it or the system reserved it, the
package says so once in the Console and keeps trying. Restarting Unity gives it another port.

## Unity analyzers

Generated projects include the `Microsoft.Unity.Analyzers` copy shipped in `Editor/Analyzers~`, so Unity
message methods and serialized fields are not reported as unused without VS Code. When VS Code's Unity
extension is installed too, the same analyzer is listed once; the bundled copy wins. Turn **Bundle Unity
analyzers** off in External Tools to stop injecting the package analyzer set, or untick an individual
analyzer below it. Any analyzer DLL placed in `Editor/Analyzers~` appears there automatically.

Turn **Fix generated projects** off to stop rewriting generated `.csproj` files and injecting analyzers
altogether. The External Tools page also shows the detected installation, warns when its binary is missing,
and explains that Unity's MSBuild pipeline is consume-only. The package detects that experimental pipeline
at runtime from `ProjectSettings/EditorSettings.asset`, with `Main.EntryPoint.csproj` and `Library/MSBuild`
as fallbacks: in that mode it generates nothing and removes only its own stale generated projects and
solutions, never user files or Unity's generated projects. Use **Update .editorconfig** to run the
`.editorconfig` synchronization explicitly and see its result.

With the bundled copy off and no VS Code extension, the package adds an `IDE0051` fallback section to the
project-root `.editorconfig`, so Unity message methods are not reported unused there either. It removes the
section again once a Unity analyzer is active, and it never changes a rule you wrote.

## Namespace refactorings

The package also ships an `OpenIdea.Analyzers` refactoring provider next to the bundled Unity analyzer in
`Editor/Analyzers~`, so it is discovered and controlled by the same analyzer-set, per-analyzer and
**Fix generated projects** toggles. It derives a script's namespace from the nearest `.asmdef`: the asmdef's
`rootNamespace` followed by the folders below the asmdef directory. Package sources under `Packages/...`
therefore get their real namespace instead of the repository folder path. The provider offers **Add
namespace '…' (asmdef)** when a file has no namespace and **Change namespace to '…' (asmdef)** when its
namespace differs, and offers nothing when it already matches.

## Nullable refactorings

The same `OpenIdea.Analyzers` assembly also provides nullable C# refactorings:

- **Make type nullable** adds `?` to non-nullable reference type syntax when nullable annotations are
  enabled, including fields, locals, properties, parameters and return types. It skips value types,
  implicit `var`, and types that already have `?`.
- **Initialize with null-forgiving operator** adds `= null!` to uninitialized non-nullable reference
  fields, locals and auto-properties. Declarations that already have an initializer are left alone.

## Hot-path allocation analyzer

The same `OpenIdea.Analyzers` assembly contains a Roslyn analyzer for Unity's per-frame message
methods (`Update`, `FixedUpdate`, `LateUpdate` and `OnGUI`). It reports three allocations, all Info
severity by default:

- `OI0001` — delegate or lambda allocation (lambdas, anonymous methods and method-group conversions).
- `OI0002` — `foreach` over an interface-typed enumerable.
- `OI0003` — boxing conversion of a value type.

Code outside those methods is not reported. Configure or suppress each rule in `.editorconfig`:

```ini
[*.cs]
dotnet_diagnostic.OI0001.severity = warning
dotnet_diagnostic.OI0002.severity = none
dotnet_diagnostic.OI0003.severity = error
```

## License

App-owned code is under the Apache-2.0 license. The project generator and the connection are adapted
from Unity's Visual Studio Editor package (MIT), and the bundled analyzer is from Microsoft.Unity.Analyzers
(MIT); see [Third Party Notices](Third%20Party%20Notices.md).

## Development

`Tests~` (ignored by Unity) builds the package against a small stub of the UnityEditor API and checks it
with the .NET SDK, without Unity:

```bash
dotnet run --project Tests~
dotnet build Tests~/Unity7
```

The second command compiles the branches for Unity 6.5 and later and for Unity's own MSBuild project
generation, which the checks leave out. `Tests~/Expected` holds the project files Unity generates for
OpenIDEA's `fixtures/unity-app`; the first check compares the package's output with them.

Releases are tagged `v<version>`, matching `version` in `package.json`.

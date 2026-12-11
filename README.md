# OpenIDEA Editor for Unity

Unity package `com.openidea.ide`: lists [OpenIDEA](https://github.com/l0ng-ai/openidea) under
**Preferences › External Tools › External Script Editor**, opens scripts in it, and generates and updates
the `.slnx` / `.csproj` files its C# language server reads.

## Install

In Unity, open **Window › Package Manager**, choose **+ › Install package from git URL…** and enter:

```
https://github.com/l0ng-ai/openidea-unity.git#v1.0.0
```

Then pick OpenIDEA under **Preferences › External Tools › External Script Editor**. See
[Unity](https://github.com/l0ng-ai/openidea/blob/main/docs/en/languages/unity.mdx) in the OpenIDEA
documentation for the rest.

## License

App-owned code is under the Apache-2.0 license. The project generator is adapted from Unity's Visual
Studio Editor package (MIT); see [Third Party Notices](Third%20Party%20Notices.md).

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

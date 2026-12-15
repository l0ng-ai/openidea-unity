; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
OI0001 | Performance | Info | Delegate allocation in Unity hot-path methods
OI0002 | Performance | Info | foreach over interface-typed enumerable in Unity hot-path methods
OI0003 | Performance | Info | Value-type boxing in Unity hot-path methods

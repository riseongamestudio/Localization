# Generator maintenance

Maintainers run tools/build-generator.ps1 with .NET SDK 8.0.408 and verify -Check parity. Generator~/Tests tests typed generation and ROLLOC001/ROLLOC002 scope, exemptions, pragma, collisions and stable output. Unity loads Runtime/Analyzer/RiseOn.Localization.Generator.dll via its RoslynAnalyzer label. The DLL depends on Unity-compatible Roslyn 4.3.1, not bundled compiler assemblies.

Apply invokes the DLL's pure emitter using Unity's bundled compiler/runtime and writes deterministic C# with studio bytes. The P row marks a persisted declaration input, so the compiler generator does not emit duplicate declarations. The physical file can live in the game assembly chosen by its folder/asmdef; it is not regenerated on domain reload or build. Additionalfile-only generator mode remains covered by generator tests.

# Generator and analyzer

Maintainers build DLLs with .NET SDK 8.0.408 through `tools/build-generator.ps1`; use `-Check` to compare bytes with the packaged DLL. Package consumers do not need the SDK.

Apply catalog declarations invokes the pure DLL emitter with Unity's compiler/runtime and writes deterministic C#. The P record marks persisted input so the compiler generator does not emit duplicate declarations. Choose an output directory in the game assembly that needs the keys. Domain reload/build does not regenerate files automatically. Generator checks cover additionalfile-only mode and the action-label contract shared with Runtime/Editor.

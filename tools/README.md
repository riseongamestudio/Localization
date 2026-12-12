# Unity verification tools

Maintainers run `verify-unity.ps1 -Tooling <UPM checkout> -Project <private copy> -Output <evidence>`. Tooling requires `tools/unity.py`, `riseon.unity_process`, and `UnityLifetime.cs`. Every operation and the Prepare phase uses the shared CLI; `-Graphics` selects D3D11 on a hidden desktop and is forwarded through Compile/CompletePrepare.

The helper preserves the shared Licensing Client, records canonical logs per invocation, and writes `<log>.process.json` receipts. Callers preserve exit codes 124/126. Release maintainers update the public pin after tooling is released; never pin a local unpublished commit.

For shaping changes, maintainers regenerate the independent mark oracle with `python tools/generate-mark-oracle.py --fonts <pinned-font-folder>`. Use a private Python environment with `uharfbuzz==0.57.0` and `fonttools==4.69.1`; fetch fonts with `tools/fetch-acceptance-fonts.py`. The generator shapes logical text without calling the package or TMP. Review changes to `Tests/Editor/MarkOracle.json`, whose font hashes are checked by the Unity test.

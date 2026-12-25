# Changelog

Notable changes follow Keep a Changelog.

## [6.1.1] - 2026-12-25

- A checkout that changes line endings, which Git does on Windows, no longer makes the generated files look edited or out of date. It stopped Android and iOS builds and **Apply catalog declarations**.

## [6.1.0] - 2026-12-25

- Needs RiseOn.Bootstrap 10. Addressables now starts in the step of `com.riseon.addressable`, which comes with this pack.

## [6.0.1] - 2026-12-23

- Every message that stops a build names the settings page and the button that fixes it.

## [6.0.0] - 2026-12-23

- **Breaking:** needs RiseOn.Bootstrap 9. What happens when the step fails is now chosen in the step's own settings on the Bootstrap page. By default the player is asked to try again, and may go on from the third failure.

## [5.0.1] - 2026-12-23

- Declare the dependency on `com.unity.nuget.newtonsoft-json`.

## [5.0.0] - 2026-12-23

- Latin text with a line break in a right-to-left language stays on the native TextMesh Pro path, so reveal limits work.
- **Breaking:** `LocalizationSdk.Observe(observer)` -> the `LocalizationSdk.Changed` event. It does not replay the current state: read `Snapshot` first.
- **Breaking:** needs RiseOn.Bootstrap 7, whose boot steps return `UniTask`.
- **Breaking:** `Task<LocaleSelectionResult> SelectLocaleAsync(selection)` -> `UniTask<Result<LocaleSelection, LocaleCode>> SelectLocaleAsync(selection, token)`, which waits for Boot instead of returning NotReady.
- **Breaking:** `LocaleSelectionOutcome` and `LocalizationErrorCode` -> `LocaleCode`; `LocalizedTextResult.Success` -> `IsSuccess`, its `Error` is a `ResultError` and `Code` says why.
- **Breaking:** `LocalizationError` -> `Result<LocaleCode>` and `LastError` -> `LastFailure` (snapshot and bindings); `Cause` -> `Error.Exception`; key and locale are in `Error.Message`.
- **Breaking:** `PreparePresentationAsync` returns `UniTask`.
- `LocalizationSdk.IsReady` says whether a language is loaded.
- A Player build no longer blocks the next one: TextMesh Pro empties dynamic fonts while building and fills them in Play mode, and the pack took that for a changed table. Run Apply catalog declarations once after updating.
- Editing a localized sprite, sound or font needs new content only, not Apply catalog declarations.
- Remove the separate acceptance checklist and its documentation links.
- The link to Bootstrap is the shared one, in the same place on every settings page.

## [4.0.8] - 2026-12-20

### Added

- Add typed headless settings, validation, preview, Apply and content-build actions with stale/no-op/readback guards.
- Pin RiseOn Core 8.0.21.

## [4.0.7] - 2026-12-20

### Added

- Prepare shared local font assets and validate Addressables catalog coverage before building content.
- Resolve TMP direction and shaping against parsed characters and retain the source text.

## [4.0.6] - 2026-12-20

### Changed

- Declare Unity Localization 2.0.0 shipped with Unity 6000.7. Use EntityId in the adapter tests and target the same Editor in the verification script.

## [4.0.5] - 2026-12-20

### Fixed

- Correct the singular Notification localization adapter and assembly names for the Unity 6.7 package graph.


## [4.0.4] - 2026-12-20

### Fixed

- Rename the optional notification localization adapter and assemblies to the canonical singular Notification API.


## [4.0.3] - 2026-12-20

### Fixed

- Use Unity Localization 2.0.0 on Unity 6000.7 and declare the matching Addressables 4.2.0 and Scriptable Build Pipeline 4.0.3 closure. This removes the stale 1.5.14 dependency that pulled the incompatible Unity Localization API.

## [4.0.1] - 2026-12-19

### Changed

- Use Core 7 and Bootstrap 5. Preserve existing Addressables groups during Unity Localization 2 migration.
- Share shaping payloads and prepare only the sources required by the declared scripts. Keep all locale mappings and fallback identities.

## [3.3.0] - 2026-12-13

### Added

- Serialized TMP presentation roots bind raw labels loaded from separate bundles to the exact prepared font and fallback graph. Capture the original label font in the Editor, apply the catalog and pass the captured root to `CreateTmpPresentation`.

### Fixed

- `LocalizedTmpText` subclasses can present preformatted values before the first key lookup and after a locale switch. Direct calls use the active locale for text direction and shaping.

## [3.2.0] - 2026-12-13

### Added

- Resource-only `PreparePresentationAsync` and a disposable single-owner `TmpTextPresentation` for logical native language names, player names and mixed-script labels, with explicit paragraph direction and plain/rich text options.
- Applied declarations for additional user-content script capabilities and TMP font roots; native shaping/font data and the Thai dictionary follow their union with enabled UI languages.

### Fixed

- Shape actual Arabic, Hebrew and Thai content even in an English UI, preserving LTR paragraph order around embedded RTL runs and original Thai source indices.
- Coalesce presentation preparation across callers without allowing individual cancellation or stale reset generations to poison shared resources; share the same presenter with existing catalog TMP bindings.
- Resolve localized TMP fonts by the applied table address and font identity when Addressables loads a separate copy. The binding renders with the prepared fallback graph and retains its acquisition until release.

## [3.1.0] - 2026-12-12

### Fixed

- The CLDR provider accepts `tr`; README no longer categorically blocks `ar`/`th`.
- Keep temporary Google Sheets formula syntax independent of the account locale, report provider cell errors, and verify cleanup in live acceptance.
- Keep component tint, alpha and vertex gradients live after shaping, including source-tag decoration on ligatures and marks.

- Preserve Arabic joining across accepted color/alpha tags, including source spans and per-character decoration.
- Prepare shaping data only for localized binding/catalog roots and their fallback/weight graphs; unrelated static fonts no longer block Apply.

- Keep native TMP runs and logical source text intact during shaped rendering; preserve parsed case/line-break semantics, original material appearance and fallback/style font coverage. Reject shaped tags/layout state that cannot be preserved at Apply.
- Cover all 225 CLDR 49 cardinal locales using generated shared integer rules and the complete CLDR integer-sample oracle.
- Exclude shaping native libraries from Players with no shaped language, and emit the Thai dictionary only for Thai catalogs.

- Replace the table-based Arabic shaper with standard HarfBuzz OpenType shaping and source-cluster ownership, retaining the official TMP package.
- Keep TMP special-character allocation on a separate atlas texture so ellipsis and underline insertion cannot overwrite shaped glyphs. Check actual mesh bounds and atlas allocation in the independent mark regression.
- Enable TMP mark-to-base and mark-to-mark GPOS before bidi layout, preserve game font features, and restore the original component features when a binding releases them.
- Prepare Thai resources asynchronously during Boot/language switches; decode the dictionary and build its trie on a worker before the locale becomes current. Presentation does not initialize resources.
- Preserve supplementary Unicode scalars through Arabic shaping, number conversion, and bidi mirroring; cover emoji and ZWJ sequences in RTL and Thai TMP meshes.
- Keep TMP's logical layout in LTR mode and apply Unicode bidi order to complete .NET text elements. Mixed Latin/digit runs remain readable; Arabic bases and marks retain TMP spacing, positioning, wrapping, and alignment together.
- Exercise real TMP meshes across spacing, alignment, mixed scripts, rich text, and line wrapping; reject empty corpus captures.
- Resolve Arabic bidi using UAX #9 after TMP wraps lines, choose Arabic/Farsi Yeh by locale, and preserve Thai surrogate/grapheme clusters.
- Batch free Google translation through typed Sheets cells, inspect effective cell errors, and respect quota before writing target cells.
- Translate package documentation into English, preserving released history and stated acceptance limits.

### Added

- `LocalizedTmpText` handles Arabic RTL/contextual OpenType shaping through HarfBuzz and Thai word boundaries through zero-width spaces with the MIT ThaiTextCare dictionary on TMP uGUI.
- `SupportedLocale.IsRightToLeft`, `LocalizationSdk.FormatNumber`, and `LocalizationSdk.FormatDate`.
- Font/fallback guidance, CJK kinsoku, and layout-mirroring limits in `Documentation~/Shaping.md`.

### Translation service

- Added `Google (free, sign in)` to the existing Translate Empty Cells flow. Desktop OAuth uses PKCE, loopback, and the minimum `drive.file` scope; it creates a temporary spreadsheet, runs GOOGLETRANSLATE, reads results, and deletes the file. Refresh tokens stay in the user's local EditorPrefs.

## [3.0.0] - 2026-12-08

- Usage checks no longer report native plugin directories (Android libraries/frameworks/bundles) as missing files. The scanner skips only directories with PluginImporter; missing/corrupt Unity assets still block deletion certification.

### Changed

- Boot scheduling uses Bootstrapper 4.0.0 profiles. The pack declares defaults through `CreateDefaults()` and retains its own business settings.
- Consumers receive explicit errors when waiting before activation or for disabled steps; RiseOn dependencies match versions verified in the local sandbox.

## [2.0.1] - 2026-12-07

### Changed

- Integration requires at least `com.riseon.core` 5.1.3 so settings renames (Preview/Refactor/Undo through CodeRename) run analysis with workstation GC and stay within the first-run 60-second limit.
- Install at least Bootstrapper 3.0.1 from the RiseOn registry for valid loading prefabs on fresh imports.

## [2.0.0] - 2026-12-06

### Fixed

- Buttons, confirmations, Undo, validation, SDK, and ROLLOC002 share one action contract. Generator checks inspect source and README text, plus CHANGELOG [Unreleased].
- ROLLOC002, Undo history, and SDK initialization errors use the exact Apply catalog declarations label.
- Clones can Discard declaration edits without a local applied snapshot: declarations return to page-entry state while translations and generated files remain. Revert declaration edits appears only with a local applied snapshot.
- Viewing a pending page does not prompt when leaving; Apply catalog declarations/Discard is requested only for declarations changed during that visit.

### Changed

- Requires Utils 5.1.1, Bootstrapper 3.0.0, and Debug 3.0.0; Localization's API is unchanged.
- On macOS, Apply catalog declarations generates keys with Unity's bundled compiler/runtime without a separately installed .NET SDK.
- Apply catalog declarations generates all typed keys under ODIN_INSPECTOR_4_1; removing Odin produces only the packs' Requirements diagnostics.
- Compiler input and generated code use Assets/RiseOn/Localization/Generated. Move files and their .meta files from Assets/RiseOn/Generated and update Output before Apply catalog declarations; tools do not move them automatically.
- Apply catalog declarations / Revert declaration edits and the Apply catalog declarations/Discard leave-page choices manage declarations. Refactored scripts and translations use separate Undo/source control.
- The Localization Debug group uses action captions without repeating the pack name.

## [1.0.0] - 2026-12-04

### Released

- Install Utils 4.1.0, Bootstrapper 1.0.0, and Debug 1.0.0 from the RiseOn registry without local dependency paths.

### Added

- Declare keys/text/fonts/sprites in Project Settings and generate typed keys/scalar arguments with Apply. Member renames support preview and semantic refactoring through Utils.
- Bootstrapper Boot, synchronous resolution, Auto/explicit selection, versioned locale commits, and sticky observers.
- TMP, legacy Text, and Image bindings hold independent Addressables leases for each consumer.
- Integer cardinal CLDR 49 provider, Editor empty-cell translation, and Unity CSV/XLIFF entry points.
- Explicit setup, drift/content-build checks, native languages, analyzer, and Debug tools.
- Optional Notifications adapter; generator/EditMode/PlayMode tests and a Player probe.

### Fixed

- Removing the final asset preserves valid Boot/Text/switch behavior for text-only catalogs; unrelated asset tables are not loaded/released.
- Find usages and Delete share Unity's authoring graph: open/unsaved scenes, Prefab Mode, prefab/variants, unopened scenes, and SO/subassets. In-memory edits are not replaced by saved data. Actual CLR types reject same-name false references; Unity reads text/binary assets and subassets outside the .asset extension. Scan failures retain path/cause and block before mutation.
- Smart errors become key/locale issues; mapped legacy fonts use the corpus; corrupt/missing applied schema metadata requires explicit restoration.
- Notifications supports scalar title/body arguments and definition checks; settings provides read-only locale/key/sample/pseudo preview.
- Prepare imports TMP Resources before the fixture invocation, reloads font assets, and applies Debug in the private test project.

### Limits

- Moving keys between classes/namespaces or changing argument declarations remains blocked until Utils exposes the corresponding semantic API; no aliases are generated.
- Shipping locales requiring shaping and device/native/performance validation have release gates; Editor compilation alone does not certify them.

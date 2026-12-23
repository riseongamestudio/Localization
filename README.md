# RiseOn Localization

Developers use typed keys to resolve text, select languages, and bind fonts/sprites on Unity Localization. Content authors declare keys and edit tables in **Project Settings > RiseOn > Localization**.

## Contents

- [Requirements](#requirements)
- [Installation](#installation)
- [Overview](#overview)
- [Quick start](#quick-start)
- [Components](#components)
- [Data validation](#data-validation)
- [Translation and import/export](#translation-and-importexport)
- [Acceptance limits](#acceptance-limits)
- [Change log](#change-log)
- [Boot profiles](#boot-profiles)
- [License](#license)

## Requirements

| Dependency | Installation | Purpose |
|---|---|---|
| Unity 6000.7.0f1 or newer | Unity Hub | Editor and builds |
| [Odin Inspector](https://odininspector.com) 4.1 | By hand from the Asset Store, before this package | Editor controls; every RiseOn package requires it |
| `com.cysharp.unitask` | Automatic, OpenUPM registry | Async API |
| `com.unity.localization` | Automatic, Unity registry | String and Asset Tables, Smart Strings, CSV and XLIFF |
| `com.unity.ugui` | Automatic, Unity registry | Text, TMP and Image bindings |
| `com.unity.addressables` | Automatic, Unity registry | Local bundled content |
| `com.unity.scriptablebuildpipeline` | Automatic, Unity registry | Content builds |
| `com.unity.nuget.newtonsoft-json` | Automatic, Unity registry | Editor translation tools |
| `com.riseon.core` | Automatic, RiseOn registry | Settings, pickers, CodeRename |
| `com.riseon.bootstrap` | Automatic, RiseOn registry | Boot step |
| `com.riseon.debug` | Automatic, RiseOn registry | Developer commands |
| `com.riseon.notification` | Optional, add it yourself | Localized notifications |

## Installation

Install Odin Inspector first. Then add this to `Packages/manifest.json`. Keep the registries and packages the project already has.

<!-- riseon:self-install -->
```json
{
  "scopedRegistries": [
    { "name": "RiseOn", "url": "https://upm.riseongamestudio.com", "scopes": ["com.riseon"] },
    { "name": "OpenUPM", "url": "https://package.openupm.com", "scopes": ["com.cysharp", "com.annulusgames"] }
  ],
  "dependencies": {
    "com.riseon.localization": "6.0.1"
  }
}
```
<!-- /riseon:self-install -->

Git: in Package Manager, choose **Add package from git URL** and enter `https://github.com/riseongamestudio/Localization.git`. Keep the registries above: the dependencies come from them.

Local: set the dependency to a `file:` path, `"com.riseon.localization": "file:D:/path/to/Localization"`. Keep the registries above: the dependencies come from them.

## Headless Core actions

The package registers typed actions for project-owned Localization authoring. They run without modals or game changes:

- `localization.settings.create` creates the catalog settings asset.
- `localization.catalog.validate` checks declarations, bindings and integration.
- `localization.catalog.preview` previews generated declaration outputs without writing.
- `localization.catalog.apply` invokes the official Apply catalog declarations path.
- `localization.content.build` invokes the official Addressables content build and receipt validation path.

## Overview

Unity Tables store text. Settings retain GUID identities, schema, and references. Apply catalog declarations generates TextKeys, Languages, AssetKeys, and scalar argument types in the assembly containing the output file; the default is Assets/RiseOn/Localization/Generated in namespace Game.Localization. Renames preserve GUIDs and numeric entry IDs.

Bootstrap runs `LocalizationSdk.Boot` to load the current tables and font/sprite assets. Getters/Awake do not initialize implicitly. Text resolution is synchronous without I/O. A switch prepares its candidate, updates Unity and the preference, publishes a new Version, then releases the old state after observers.

Auto reads app/system preferences; explicit selection stores the full tag. A valid unsupported OS locale selects the source with a reason. Corrupt preferences, native errors, missing translations, and load errors fail with a cause. Keys do not fall back individually to English.

## Quick start

1. Create settings on the settings page. Use the actions to create missing Unity settings, Apply Languages, Create Tables, and Configure Localization; read their stated scope first.
2. Add keys/schema and text for every enabled locale. Map fonts/sprites explicitly; locales may share assets.
3. Preview renames, Refactor when callers exist, then Apply catalog declarations. Configure Native Languages and Build Localization Content before building a Player. The selected Unity content pipeline may also build game content.
4. Enable/order LocalizationSdk.Boot in Bootstrap. Scenes containing localized UI must depend on that step.

Configure Native Languages declares build locales. Builds write localeConfig on the Android launcher and CFBundleLocalizations on iOS, preserving other fields. A conflicting launcher localeConfig blocks the build so the developer resolves ownership; game configuration is not overwritten.

```csharp
using RiseOn.Localization;
using Game.Localization;   // the namespace set on the Localization page
using UnityEngine;
using UnityEngine.UI;

public sealed class ShopLabel : MonoBehaviour {
    // TextKeys, ShopBuyArgs and Languages are generated from your rows: the key "Shop/Buy" with a {price}
    // argument, and a Vietnamese locale.
    [SerializeField] private Text label;

    public async void Show(string storePrice) {
        var text = LocalizationSdk.Text(TextKeys.Shop.Buy, new ShopBuyArgs(price: storePrice));
        if (text.IsSuccess) label.text = text.Value;
        else Debug.LogWarning($"{text.Code}: {text.Error.Message}");

        var change = await LocalizationSdk.SelectLocaleAsync(
            LocaleSelection.Explicit(Languages.Vietnamese), destroyCancellationToken);
        if (!change.IsSuccess) Debug.LogWarning(change);
    }
}
```

`SelectLocaleAsync` waits for Boot and returns `Result<LocaleSelection, LocaleCode>`; Changed and Unchanged are successes. Canceling the token ends only the wait: a switch that started finishes.

Build a language picker with SupportedLocales and Snapshot. For raw native names or player names, see the [presentation API](Documentation~/Shaping.md#raw-tmp-presentation), which operates independently of the selected UI language. `SupportedLocale.IsRightToLeft` supplies direction for game alignment and mirrored layout; the pack handles text presentation on TMP. `LocalizationSdk.Changed` reports each later Version on the main thread; read Snapshot first, subscribing does not replay it. The pack does not create its own canvas/sorting order.

Authors use Unity Smart, for example `{count:plural:{} item|{} items}`. Count is a nonnegative integer; decimals format numbers only. The provider pins CLDR 49 and covers all 225 CLDR cardinal locales with shared integer rules. Use `LocalizationSdk.FormatNumber` and `LocalizationSdk.FormatDate` for locale display, for example `FormatDate(day, "dd/MM/yyyy")`. See [formatting](Runtime/Formatting/README.md).

## Components

| Component | Use |
|---|---|
| [SDK](Runtime/Sdk/README.md) | Boot, synchronous Text, staged switches, the Changed event |
| [Typed keys](Runtime/Keys/README.md) | Generated keys or prefab/SO pickers |
| [Bindings](Runtime/Binding/README.md) | LocalizedTmpText, LocalizedLegacyText, LocalizedImage; Bind(key, args) for changing data |
| [Catalog](Runtime/Catalog/README.md) | Tables, mappings, ownership |
| [Selection](Runtime/Selection/README.md) | Auto/explicit, read-only native preferences |
| [Notification](Runtime/Notification/README.md) | Optional source resolving title/body/locale at one Version |

Binding failures clear text and retain their cause. Bindings acquire independent asset leases and restore original fonts/materials/sprites before releasing on disable/destroy. String arguments escape angle brackets so player data does not become rich tags. `LocalizedTmpText` performs OpenType shaping through HarfBuzz and Thai dictionary word breaks using zero-width spaces; tables remain logical Unicode. TMP presentation enables mark/mkmk GPOS while preserving game features and restores the original feature list on release. Fonts need appropriate glyphs and GPOS tables. Apply catalog declarations prepares glyph-addressable font banks and a Resources font-data asset under Assets/RiseOn/Localization; keep these generated assets in the game project and rerun the action after changing font files. No font parser or shaping tables are maintained by the game. Players with neither shaped locales nor declared shaped user content exclude HarfBuzz automatically; Thai locales or declared Thai user content include the dictionary. See the [TMP state and validation limits](Documentation~/Shaping.md#tmp-state-and-validation) before using rich text or reveal effects in shaped labels. The game still mirrors layout, alignment, button order, and touch regions when `IsRightToLeft` is true.

For a player name or language selector, declare the extra scripts and TMP font roots, then run Apply catalog declarations and rebuild Localization Content. Before catalog Boot, await `LocalizationSdk.PreparePresentationAsync` and keep one [presentation handle](Documentation~/Shaping.md#raw-tmp-presentation) per label. Use `ForUserText()` for names so markup is displayed literally. Boot prepares the same resources before Ready. Calling SetText before the required preparation finishes fails explicitly. Resource loading stays on Unity's main thread; UTF-8 decoding and trie construction run on a worker.

Use Validation / Preview in Project Settings to select a key, locale, temporary sample arguments, and Unity pseudo preset, then Preview. Reset preview clears temporary output/samples without changing SelectedLocale, preferences, or tables.

The Localization Debug group shows state/failures, selects a locale, resolves samples, and temporarily applies UI pseudo localization. Tools assemblies exist only with UNITY_EDITOR or DEBUG_TOOLS. Pseudo localization does not change logical SDK/Notification output or preferences.

For raw labels loaded through Addressables or AssetBundles, [capture the declared TMP root](Documentation~/Shaping.md#raw-labels-in-asset-bundles) on the prefab and pass it to `LocalizationSdk.CreateTmpPresentation(label, root)`. When upgrading a project with declared presentation roots, run Apply catalog declarations and rebuild Localization Content before rebuilding the player and its bundles.

## Data validation

Resolve SettingsIssue entries before building. Direct table edits/imports use the same drift flow: Use table changes, Preview renames, then Apply catalog declarations. Recover missing/corrupt schema metadata in the shared table from source control before Use table changes or Apply catalog declarations. Validation compares metadata with the applied schema while allowing pending declaration edits; there is no backup text database.

The pack owns its local RiseOn Localization group and newly created entries. Existing Addressable game assets retain their group/address. Unity/the game owns profiles, databases, the default group, Play Mode Script, and build policy. Callbacks/validators do not silently repair settings; Configure/Repair actions are explicit. Builds reject missing/stale schema, generated code, or content receipts, including target/profile mismatches.

Member renames use Utility CodeRename with a preview and source revision. Moving keys between classes, changing namespace/argument type/argument names, and deleting keys with argument types remain blocked until Utility provides the corresponding semantic usage API. Revert declaration edits restores the local applied schema snapshot; scripts/text use separate Undo/source control. Leaving the page after editing declarations in that visit offers Apply catalog declarations or Discard declaration edits. On clones without a local applied snapshot, Discard restores declarations from page entry. Viewing pending state alone does not prompt. Neither action reverses refactored scripts or translations.

Deletion is blocked while callers or prefab/variant, scene, or ScriptableObject references remain, with locations listed. Find usages/Delete reads current edits in every open scene (including unsaved scenes), Prefab Mode, and SO/subassets; unopened scenes use saved assets. These checks preserve edits, dirty state, and scene setup without requiring Save. Restore reported missing scripts/types/assets before deletion. Unity inspects valid binary assets as well as text assets.

ROLLOC001 warns on semantic Unity Localization API calls and Addressables references recognized as pack content, only in assemblies referencing this pack. Exemptions apply to exact internal/adapter assemblies; intentional bypasses use a local pragma with a reason. Runtime guards detect locale/settings/database/handle drift at event/API boundaries without polling.

## Translation and import/export

Open Localization Tables uses Unity's CSV/XLIFF workflow. After import, inspect issues and Apply catalog declarations.

Auto Translation offers Microsoft by default, DeepL Free, Google Basic v2, Google (free, sign in), and Gemini. Google (free, sign in) first uses Sign in to Google for desktop loopback OAuth. The pack requests only `drive.file`, creates a temporary spreadsheet, runs batched `GOOGLETRANSLATE`, reads results, then deletes it through Drive API. Refresh tokens remain in the user's local EditorPrefs; Sign out deletes them. Sheets/Drive quota or HTTP errors stop the report explicitly, without unlimited retries. Check actual provider plan/quota and the text/key/context to be sent before confirming Send. Keys are masked and stored in local EditorPrefs with Clear Key; this is not encrypted storage. Apply catalog declarations, CI, and Players do not translate.

Only empty cells passing token/tag/Smart checks are filled, with Undo. Source/schema/target changes or cancellation prevent stale writes. Errors are reported per cell; there is no paid-service retry. Live provider tests need separate credentials.

## Local font ownership

For a full local Addressables build, open **Project Settings > RiseOn > Localization > Local font ownership**. Enable **Use prepared local font owners**, choose **Apply catalog declarations**, then run **Build Localization Content** for the active platform. The builder compares the original catalog with the prepared catalog and checks each address and subasset before accepting the build.

This option keeps the selected locales and source groups. It moves the exact prefabs that share font references into the base player so the same font can serve TMP and localized content. Compare total player size and startup memory on the target device. Remote catalogs, content updates, folder entries and scenes with font dependencies are unsupported. To return to the previous builder, clear the option and choose **Apply catalog declarations** again.

## Acceptance limits

Release maintainers verify native preference/resume, bundle lifecycle, native-language QA, and baseline/incremental costs on physical Android/iOS before release. The 15 FishSort locales, including `ar` and `th`, target TMP uGUI; see [shaping](Documentation~/Shaping.md). Glyph coverage alone does not certify every font or username. Native shaping supports Windows x64, macOS, Linux x64, Android ARMv7/ARM64/x64, and iOS. WebGL Arabic/Thai preparation reports an unsupported-platform error. iOS device behavior has not yet been verified.

## Change log

See [CHANGELOG](CHANGELOG.md).

## Boot profiles

Configure enablement, blocking/background behavior, predecessors, weight, text, error actions, and slow thresholds per profile in **Project Settings > RiseOn > Bootstrap**. The pack declares `CreateDefaults()` and required dependencies; business settings remain in this pack.

Auto starts Boot once from the first scene by default (unassigned scenes use Default). For explicit activation, disable Auto and call `BootstrapSdk.Start(BootProfiles.Gameplay)` after generating profile keys in Bootstrap settings. Repeated calls for the same profile immediately return the same BootRun. Await `BootstrapSdk.WhenReady()` for blocking steps, or the corresponding BootStep's `WhenReady()` for its result. Waiting before activation or for a disabled step fails explicitly; another profile after activation is rejected. Snapshot/Report includes background steps.

## License

See [LICENSE](LICENSE.md) and [Third Party Notices](<Third Party Notices.md>). Acceptance fonts are temporary test data and are not distributed in the package.

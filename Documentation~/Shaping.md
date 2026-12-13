# Text shaping and line breaks

Game developers use `LocalizedTmpText` with the official TMP uGUI package. Tables, SDK results, and notification content remain logical Unicode. Latin-only messages stay entirely in native TMP. For shaped messages, the binding keeps the logical `TMP_Text.text` through `ITextPreprocessor`, clones the original font graph, and sends only the shaping runs parsed by TMP to HarfBuzz, which supplies OpenType glyph IDs, substitutions, positions, and original cluster indices. Unicode bidi moves these complete source clusters after TMP lays out wrapped lines. TMP owns rich text, spacing, alignment, and wrapping; a presentation-form character's Unicode category is never used to recover mark ownership.

The binding enables mark/mkmk without removing the game's font features, and restores the original list, font, and material when released. HarfBuzz positioning is carried in private glyph metrics so TMP does not apply GPOS twice. Public TMP mesh metadata retains source indices and Unicode values, including supplementary scalars. Glyph count may differ from character count because OpenType may decompose or combine glyphs.

Apply catalog declarations explicitly prepares primary fonts referenced by localized TMP bindings, enabled catalog mappings or declared additional presentation roots, plus global fallbacks and each reachable fallback/weight/style graph. This includes a primary whose Arabic/Thai/Hebrew characters come from a fallback. Discovery reads project prefabs, loaded scenes and Prefab Mode, and enabled build scenes. Unrelated static font assets do not require recoverable source fonts; required roots and descendants still fail explicitly when their source is missing. It prepares glyph-addressable font banks and a Resources font-data asset under Assets/RiseOn/Localization. HarfBuzz's face builder preserves the original font tables and exposes glyph IDs through a private BMP cmap because TMP's bulk character-import APIs narrow supplementary input. This is an atlas adapter, not another shaping algorithm. No runtime reflection or TMP fork is required. Developers rerun the action after changing bindings, mappings, fallbacks or font files and retain the generated assets in the game project. Dynamically created localized targets must use a font reachable from those prepared roots. Font licensing must permit use and derived font data in the shipped game.

Thai uses the MIT ThaiTextCare dictionary tokenizer and inserts U+200B at word boundaries. Presentation preparation, awaited by Boot, loads the declared resource asynchronously and decodes/builds the trie on a worker; language switches reuse the prepared data. Presentation never constructs the tokenizer. Early Thai presentation fails explicitly. Non-Thai scalar runs remain intact.

Developers supply appropriate fonts and fallback chains for every script and emoji in user content. Check reports missing glyphs and missing dynamic/static mark tables; glyph coverage alone does not certify typography. HarfBuzz can select glyphs only when the font supplies them. The game verifies its own font/fallback choices and CJK punctuation/wrapping in a Player.

The game mirrors containers, button order, directional icons, swipe direction, and touch regions using `SupportedLocale.IsRightToLeft`, and formats numbers/dates with LocalizationSdk.FormatNumber/FormatDate. TMP's whole-text RTL switch remains disabled to avoid reversing layout twice.

Maintainers run the independent HarfBuzz fixture in LocalizationMarkTests and the complete text/lifecycle classes, then the corpus Player checks in [Acceptance](Acceptance.md). Native shaping libraries cover Windows x64, macOS, Linux x64, Android ARMv7/ARM64/x64, and iOS; iOS device behavior remains unverified. WebGL is unsupported for Arabic/Thai shaping, and locale preparation reports an explicit unsupported-platform error before native code is called. Text without supported shaped scripts continues to use native TMP.

References: [HarfBuzz shaping](https://harfbuzz.github.io/shaping-concepts.html), [HarfBuzz clusters](https://harfbuzz.github.io/working-with-harfbuzz-clusters.html), [Unicode bidi](https://www.unicode.org/reports/tr9/), and [TMP font settings](https://docs.unity.cn/Packages/com.unity.ugui@2.0/manual/TextMeshPro/Settings.html).

## TMP state and validation

The original font, material and preprocessor remain game-owned. The adapter owns only cloned fonts/materials and glyph atlases. It copies the active shader and appearance properties, replaces atlas-dependent state, and detaches borrowed textures before destroying a clone. Native runs, case transforms, line breaks, colors, component gradients, sizes, auto-size, alignment, indentation, margins, spacing and wrapping continue through TMP. Accepted color/alpha tags do not split a semantic shaping run. Each emitted glyph retains its source span and source-tag decoration, resolved against the current component tint, alpha and gradient on every mesh rebuild; a glyph combining multiple source characters uses its first source character's decoration.

Apply rejects shaped translations containing font, material, style, named gradient, sprite, link, underline, strike or mark tags, or an unknown shaped tag. Their separate meshes/source semantics cannot currently be preserved. Use independent native labels for those features. Apply also rejects shaped bindings with character/word reveal limits, a nonzero first-visible character, linked overflow, an additional text preprocessor, or component underline/strikethrough. Runtime validation enforces the same boundary for dynamically created targets. Plain/native labels retain TMP's behavior. Public mesh entries for shaped runs describe glyphs with original source spans; OpenType ligatures/decompositions can change the number of entries.

## Conditional Player content

No separate native-library build toggle or manual copy step is required. The official PluginImporter include callback reads the union of applied enabled-language declarations and additional user-content script capabilities. HarfBuzz is excluded when neither set needs shaping. Apply writes the dictionary resource only when that union needs Thai, and removes generated shaping Resources when the union is empty. The package's dictionary source is Editor-only. Bidi tables are managed code, outside Resources. iOS uses runtime framework resolution so excluding the dynamic framework leaves no unconditional `__Internal` linker symbols. Rerun Apply after changing enabled languages or additional script/font declarations; the normal build validation still rejects stale declarations.

## Raster scope

The retained same-font TMP/Chromium comparisons show softer/lighter TMP ink edges and sharper/darker Chromium edges. Matching glyphs, mark attachment, ordering and line breaks are required; identical rasterization across SDF TMP and Chromium is not claimed. The game chooses its SDF sampling/material appearance. This does not permit discarding a material preset.


### Upgrading localized TMP fonts

After upgrading from 3.1, open the project's normal authoring scenes, check the enabled build scenes and run **Apply catalog declarations**. Rebuild Localization Content before building the Player. Keep the generated Resources asset and glyph banks with the corresponding tables. For a mapped font, Apply records the exact table address, local file ID and prepared TMP asset. The binding keeps an Addressables lease alive even when it uses a separate prepared copy for presentation. Two fonts with the same display name remain distinct. A missing or conflicting mapping stops the locale change.

A raw label must use a declared font or a member of its prepared graph. Assign the original prepared font to that label. Arbitrary runtime copies and unrelated bundle instances do not acquire a mapping by name. If TMP clears a dynamic atlas during the first build, review the resulting font asset diff. Once the intended font inputs have settled, run Apply again and verify the content build in a fresh Editor. Keep validation enabled.

## Raw TMP presentation

Localization 3.2 adds presentation independent of catalog selection. In Project Settings > RiseOn > Localization, declare additional user-content scripts (Arabic, Hebrew and/or Thai) and the TMP font roots used by runtime-created labels, including their fallback/weight graphs. Run Apply catalog declarations after changing declarations or font sources. These capabilities do not create selectable locales. Apply verifies each declared root's native-language-name coverage and relevant mark positioning. Coverage still does not guarantee every possible player name; unsupported glyphs or other complex script families need a separately verified renderer/font contract.

```csharp
await LocalizationSdk.PreparePresentationAsync(cancellationToken);
using var presentation = LocalizationSdk.CreateTmpPresentation(label);
presentation.SetText(nativeName, TextPresentationOptions.ForLocale(nativeLocaleTag));
presentation.SetText(playerName, TextPresentationOptions.ForUserText());
// An English message containing an Arabic name keeps an LTR paragraph.
presentation.SetText("Shop " + playerName, TextPresentationOptions.ForLocale("en"));
```

Keep the handle for the label's lifetime and dispose it on disable/destroy. Call these APIs on the Unity main thread. Preparation only loads applied presentation resources; it does not select a locale, resolve keys, load another table, write preferences or require GUIManager. Localization Boot awaits the same preparation before Ready. Caller cancellation does not cancel another caller's shared work; reset invalidates stale completions. Lookup APIs continue to require ordinary catalog Boot.

`TextPresentationOptions` carries a normalized optional Locale hint, explicit LeftToRight/RightToLeft/FirstStrong direction, and RichText (default false). ForLocale chooses the locale's paragraph base; ForUserText chooses FirstStrong per paragraph with neutral-only LTR fallback. Actual characters always decide shaping and Thai breaking, independently of that hint. Plain text renders angle brackets literally. The original string stays in TMP.text, and public character source spans refer to that string even when the presentation buffer contains Thai word separators. The handle restores captured font/material/preprocessor/features/RTL/rich-text state on disposal, enforces one writer per target, and clears failed presentation with an explicit exception. Shaping requires an enabled initialized TMP target and retains the layout/tag restrictions above. Arabic, Persian, Urdu, Hebrew and Thai are the initial shaped families; this API is not an all-Unicode typography guarantee. Other detected complex script families fail explicitly. Latin-only labels use TMP directly.

### Raw labels in asset bundles

A prefab loaded from an asset bundle can carry a second copy of a TMP font and its fallbacks. Use the following workflow for a raw display label. The existing single-argument factory continues to work for labels using the prepared assets directly.

1. Declare the original TMP font under additional presentation roots. Declare each root once. Run **Apply catalog declarations**. When upgrading to 3.3, projects with declared roots and shaping enabled need this step to generate exact root mappings. Existing localized asset-table keys remain unchanged.
2. Store a serialized `TmpPresentationRoot` field on the label's prefab. In Editor authoring code referencing `RiseOn.Localization.Editor`, call `view.root = RiseOn.Localization.Editor.TmpPresentationRootAuthoring.Capture(view.label.font);` before saving the prefab. Recapture when replacing the authored font. The key stores its object reference, file GUID and local file ID. Capture the root, including when the required script is supplied by a fallback face.
3. Rebuild Localization Content, prefab bundles and the player together. At runtime use a key and a label from the same loaded object graph. For a dynamically created label, assign the exact font reference from the same source as the key before creating the handle.

```csharp
// After Boot is Ready or PreparePresentationAsync has completed.
writer = LocalizationSdk.CreateTmpPresentation(view.label, view.root);
writer.SetText(committedName, TextPresentationOptions.ForUserText());
// On disable or destruction, before releasing the prefab lease.
writer?.Dispose();
writer = null;
```

Keep the handle across text updates and create a fresh handle when re-enabling the label or after resetting preparation. The prepared root and derived material are active during shaping. Plain text uses the original font and material. A failed update clears the label and keeps its writer lease until disposal. A mismatched source reference, absent mapping or ambiguous identity is an error. The serialized key is trusted authored data. A player cannot recover the original AssetDatabase identity of an arbitrary copy. Never use the input field's editing buffer as the committed display.

## UI Toolkit native text

There is no RiseOn UI Toolkit adapter. On Unity 6000.3, a game-owned UIDocument/PanelSettings hierarchy may opt into Unity's Advanced Text Generator project setting and use `element.style.unityTextGenerator = new StyleEnum<TextGeneratorType>(TextGeneratorType.Advanced)`. Use dynamic TextCore fonts, suitable PanelTextSettings/fallbacks, logical Unicode and plain raw-name text. Set `languageDirection` to LTR or RTL per paragraph; Unity's enum has Inherit/LTR/RTL, not Auto. Direction alone does not provide Arabic shaping. Do not feed TMP glyph aliases or pre-reversed text to ATG. Existing Text/Observe lookup contracts can drive locale refresh once catalog Boot is Ready. The game owns chooser callbacks, cancellation and layout mirroring. Native ATG shaping, wrapping and Thai behavior require their own target render acceptance; TMP evidence does not certify ATG. A Unity 6000.3.19f1 Android x86_64 test with host GPU acceleration rendered the Arabic, Hebrew and Thai samples, mixed names and chooser controls. The same APK showed solid glyph rectangles in the native UI Toolkit column on the tested SwiftShader GLES 3.0 emulator. The TMP column remained readable on both. Validate the target graphics backend and allow for different line breaks. The narrow Thai sample used three lines in ATG and two in TMP.

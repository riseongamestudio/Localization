# Text shaping and line breaks

Game developers use `LocalizedTmpText` with the official TMP uGUI package. Tables, SDK results, and notification content remain logical Unicode. Latin-only messages stay entirely in native TMP. For shaped messages, the binding keeps the logical `TMP_Text.text` through `ITextPreprocessor`, clones the original font graph, and sends only the shaping runs parsed by TMP to HarfBuzz, which supplies OpenType glyph IDs, substitutions, positions, and original cluster indices. Unicode bidi moves these complete source clusters after TMP lays out wrapped lines. TMP owns rich text, spacing, alignment, and wrapping; a presentation-form character's Unicode category is never used to recover mark ownership.

The binding enables mark/mkmk without removing the game's font features, and restores the original list, font, and material when released. HarfBuzz positioning is carried in private glyph metrics so TMP does not apply GPOS twice. Public TMP mesh metadata retains source indices and Unicode values, including supplementary scalars. Glyph count may differ from character count because OpenType may decompose or combine glyphs.

Apply catalog declarations explicitly prepares every project primary and its fallback/weight/style graph, including a primary whose Arabic/Thai/Hebrew characters come from a fallback. It prepares glyph-addressable font banks and a Resources font-data asset under Assets/RiseOn/Localization. HarfBuzz's face builder preserves the original font tables and exposes glyph IDs through a private BMP cmap because TMP's bulk character-import APIs narrow supplementary input. This is an atlas adapter, not another shaping algorithm. No runtime reflection or TMP fork is required. Rerun the action after changing font files and retain the generated assets in the game project. Font licensing must permit use and derived font data in the shipped game.

Thai uses the MIT ThaiTextCare dictionary tokenizer and inserts U+200B at word boundaries. Boot and language switches load the resource asynchronously and decode/build the trie on a worker before committing the locale. Presentation never constructs the tokenizer. Early Thai presentation fails explicitly. Non-Thai scalar runs remain intact.

Developers supply appropriate fonts and fallback chains for every script and emoji in user content. Check reports missing glyphs and missing dynamic/static mark tables; glyph coverage alone does not certify typography. HarfBuzz can select glyphs only when the font supplies them. The game verifies its own font/fallback choices and CJK punctuation/wrapping in a Player.

The game mirrors containers, button order, directional icons, swipe direction, and touch regions using `SupportedLocale.IsRightToLeft`, and formats numbers/dates with LocalizationSdk.FormatNumber/FormatDate. TMP's whole-text RTL switch remains disabled to avoid reversing layout twice.

Maintainers run the independent HarfBuzz fixture in LocalizationMarkTests and the complete text/lifecycle classes, then the corpus Player checks in [Acceptance](Acceptance.md). Native shaping libraries cover Windows x64, macOS, Linux x64, Android ARMv7/ARM64/x64, and iOS; iOS device behavior remains unverified. WebGL is unsupported for Arabic/Thai shaping, and locale preparation reports an explicit unsupported-platform error before native code is called. Other locales continue to use TMP without the native shaper.

References: [HarfBuzz shaping](https://harfbuzz.github.io/shaping-concepts.html), [HarfBuzz clusters](https://harfbuzz.github.io/working-with-harfbuzz-clusters.html), [Unicode bidi](https://www.unicode.org/reports/tr9/), and [TMP font settings](https://docs.unity.cn/Packages/com.unity.ugui@2.0/manual/TextMeshPro/Settings.html).

## TMP state and validation

The original font, material and preprocessor remain game-owned. The adapter owns only cloned fonts/materials and glyph atlases. It copies the active shader and appearance properties, replaces atlas-dependent state, and detaches borrowed textures before destroying a clone. Native runs, case transforms, line breaks, colors, component gradients, sizes, auto-size, alignment, indentation, margins, spacing and wrapping continue through TMP.

Apply rejects shaped translations containing font, material, style, named gradient, sprite, link, underline, strike or mark tags, or an unknown shaped tag. Their separate meshes/source semantics cannot currently be preserved. Use independent native labels for those features. Apply also rejects shaped bindings with character/word reveal limits, a nonzero first-visible character, linked overflow, an additional text preprocessor, or component underline/strikethrough. Runtime validation enforces the same boundary for dynamically created targets. Plain/native labels retain TMP's behavior. Public mesh entries for shaped runs describe glyphs with original source spans; OpenType ligatures/decompositions can change the number of entries.

## Conditional Player content

No setting or manual build step is required. The official PluginImporter include callback reads the applied enabled language declarations: without Arabic, Hebrew, Persian, Urdu or Thai, HarfBuzz is excluded from Player builds. Apply writes the dictionary resource only when Thai ships, and removes generated shaping Resources when no shaped locale ships. The package's dictionary source is Editor-only. Bidi tables are managed code, outside Resources. iOS uses runtime framework resolution so excluding the dynamic framework leaves no unconditional `__Internal` linker symbols. Rerun Apply after changing enabled languages; the normal build validation still rejects stale declarations.

## Raster scope

The retained same-font TMP/Chromium comparisons show softer/lighter TMP ink edges and sharper/darker Chromium edges. Matching glyphs, mark attachment, ordering and line breaks are required; identical rasterization across SDF TMP and Chromium is not claimed. The game chooses its SDF sampling/material appearance. This does not permit discarding a material preset.

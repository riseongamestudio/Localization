# Renderer spike

Maintainers compare logical Unicode against the exact Player renderer before enabling a shaping locale. Baseline: Unity 6000.3.19f1, uGUI/TMP 2.0.0, Localization 1.5.14, Addressables 2.9.1. TMP reversal is not a Unicode bidi/shaping implementation; UI Toolkit ATG does not add shaping to uGUI.

The local spike downloads Noto Sans Arabic/Hebrew/Thai/Devanagari/SC, preserves OFL notices and records source blob IDs/SHA-256 in D:/Temp/locimpl/logs/font-sources.json. HarfBuzz reference glyphs/clusters/positions cover marks, joining/conjunct samples, numbers and punctuation; D:/Temp/locimpl/logs/shaping-reference.json records exact results. Fonts remain temporary test data.

Offline reference generation does not certify Android/iOS TMP output. No ar/he/th/hi locale is shipping-enabled in this revision. Maintainers must record device/OS, IL2CPP/stripping, exact font/plugin revisions, narrow layouts, multiline/rich tags/placeholders/plural, wrap/ellipsis/autosize, bundle lifetimes and native reader QA. Notification content remains logical Unicode. No plugin is selected merely from an RTL claim.

Maintainers reproduce test fonts with tools/fetch-acceptance-fonts.py and Documentation~/AcceptanceFonts.json. The manifest pins Git blob IDs, SHA-256 and OFL files; font binaries are excluded from the package. LocalizationRenderingSpike.Run records baseline TMP glyph indices against logical text and preserves errors per locale; it does not turn a glyph-only result into native-reader approval.

The batch graphics corpus produced the following baseline observations against HarfBuzz 15.0.0 using the pinned fonts:

| Locale | TMP character records | Reference glyph records | Same glyph order |
|---|---:|---:|---|
| ar | 59 | 62 | No |
| he | 35 | 35 | No |
| th | 46 | 47 | No |
| hi | 57 | 44 | No |
| zh-Hans | 18 | 18 | Yes |

These are separate rendering models; record counts/order are diagnostic evidence, not a full bidi/layout oracle. The four multiline shaping samples include a zero glyph for a control in both the reference and baseline; it is not reported as a missing visible glyph. No per-row exception occurred after the spike supplied a Canvas and persisted font material/atlas subassets. Arabic/Hebrew/Thai/Hindi remain disabled because Player layout/native-reader acceptance and candidate plugin integration are unverified. RTLTMPro is a candidate for Arabic/Hebrew, not an asserted solution for Thai/Hindi. CJK matching glyph order still requires line-break/layout QA on device.

Latin/CJK use typed keys and locale font mappings. Content owners supply region-appropriate CJK fonts and inspect punctuation, line breaks and layout on Player. Glyph validation is limited to literals/sample args; no invented atlas size or performance budget is used.

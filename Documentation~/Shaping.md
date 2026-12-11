# Text shaping and line breaks

Game developers integrating TMP uGUI use `LocalizedTmpText` for shaped presentation while tables and SDK results remain logical Unicode. Unity 6000.3 Advanced Text Generator is a UI Toolkit facility; TMP's RTL flag alone does not shape contextual Arabic letters.

The binding uses the MIT-licensed RTLTMPro shaper and the internal RichTextKit bidi algorithm. TMP lays out logical text with its whole-text RTL switch disabled; the binding supplies paragraph direction separately. TMP owns wrapping, spacing, kerning, alignment, rich text and mark positioning. After wrapping, Unicode bidi order moves complete `StringInfo` text elements with their measured TMP pen intervals. A base and its combining marks receive the same translation, preserving glyph offsets and advances. No font-metric reconstruction or character-origin slot permutation is used. Use `SupportedLocale.IsRightToLeft` for game layout direction rather than TMP's `isRightToLeftText` property.

Thai uses the MIT-licensed ThaiTextCare dictionary with an internal trie tokenizer and inserts U+200B at token boundaries. Non-Thai runs, surrogate pairs and combining sequences remain intact. The dictionary loads on the first Thai message; missing data raises an error that the binding reports through `LastError`.

Developers provide locale-specific TMP fonts and fallback chains for zh-Hans, zh-Hant, ja and ko, enable multiple atlases when needed, and verify CJK punctuation and line breaks in a Player. Large fallback chains add lookup and draw-call cost. Arabic and Thai require suitable glyphs and mark positioning; codepoint coverage alone does not certify a font's typography.

The game mirrors containers, button order, directional icons, swipe direction and touch regions according to `SupportedLocale.IsRightToLeft`. It formats numbers and dates with `LocalizationSdk.FormatNumber` and `FormatDate`, and checks long text, protected arguments, rich tags and mixed numeric/Latin runs in narrow layouts on its target devices.

Maintainers use the corpus, browser references and Player checks in [Acceptance](Acceptance.md). Sources: [Unity ATG](https://docs.unity3d.com/6000.3/Documentation/Manual/UIE-advanced-text-generator.html), [TMP font settings](https://docs.unity.cn/Packages/com.unity.ugui@2.0/manual/TextMeshPro/Settings.html), [RTLTMPro](https://github.com/pnarimani/RTLTMPro), [ThaiTextCare](https://github.com/phanphantz/ThaiTextCare-for-Unity), [Unicode bidi](https://www.unicode.org/reports/tr9/) and [Unicode line breaking](https://www.unicode.org/reports/tr14/).

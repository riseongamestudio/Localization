using System.Diagnostics;
using System.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Localization.Tests {
    internal sealed class LocalizationTextProcessingTests {
        [Test] public void ArabicUsesContextualPresentationFormsAndKeepsMixedRuns() {
            var value = TextProcessing.Present("السَّلَامُ (123) Shop $4.99", "ar", out var rtl, out _);
            Assert.That(rtl, Is.True);
            Assert.That(value.Any(character => character >= '\uFE70' && character <= '\uFEFF'), Is.True);
            Assert.That(value.Any(char.IsSurrogate), Is.False, "Shaping must not emit unmatched UTF-16 units.");
        }
        [Test] public void ThaiAddsBreakOpportunitiesWithoutChangingLetters() {
            const string source = "สวัสดีผู้เล่นเก้าอี้น้ำชา 22 Shop";
            var value = TextProcessing.Present(source, "th", out var rtl, out _);
            Assert.That(rtl, Is.False);
            Assert.That(value, Does.Contain("\u200B"));
            Assert.That(value.Replace("\u200B", ""), Is.EqualTo(source));
        }
        [TestCase("ي", '\uFEF1')][TestCase("بي", '\uFEF2')][TestCase("يب", '\uFEF3')][TestCase("بييب", '\uFEF4')]
        public void ArabicYehRetainsItsContextualArabicForm(string source, char expected) {
            var result = TextProcessing.Present(source, "ar", out _, out _);
            Assert.That(result, Does.Contain(expected.ToString()));
            Assert.That(result.Any(character => character >= '\uFBFC' && character <= '\uFBFF'), Is.False);
        }
        [TestCase("\U0001F600")][TestCase("\U0001F469\u200D\U0001F4BB")][TestCase("e\u0301")]
        public void ThaiDoesNotSplitSupplementaryOrNonThaiGraphemes(string cluster) {
            var value = TextProcessing.Present("สวัสดี " + cluster + " Shop", "th", out _, out _);
            Assert.That(value, Does.Contain(cluster));
            for (var index = 0; index < value.Length; index++) {
                if (char.IsHighSurrogate(value[index])) { Assert.That(index + 1, Is.LessThan(value.Length)); Assert.That(char.IsLowSurrogate(value[++index]), Is.True); }
                else Assert.That(char.IsLowSurrogate(value[index]), Is.False);
            }
        }
        [TestCase("ar")][TestCase("fa")][TestCase("he")][TestCase("ur")][TestCase("th")]
        public void PresentationPreservesSupplementaryScalarsAndZwjSequences(string locale) {
            // Low words alias an Arabic base, a digit, and a shadda presentation form.
            const string scalars = "\U0001F600 \U0001F469\u200D\U0001F4BB \U00010628 \U00010031 \U0001FC60";
            var source = locale is "th" ? "สวัสดี " + scalars + " ผู้เล่น" : "بِسْمِ " + scalars + " Shop 123";
            var presented = TextProcessing.Present(source, locale, out var rtl, out _);
            Assert.That(presented, Does.Contain(scalars));
            Assert.That(TmpBidi.Mirror(presented), Does.Contain(scalars));
            if (rtl) {
                var output = new RTLTMPro.FastStringBuilder(128);
                RTLTMPro.RTLSupport.FixRTL(source, output, farsi: locale is "fa", preserveNumbers: false);
                Assert.That(output.ToString(), Does.Contain(scalars), "Number conversion must not alias supplementary scalars.");
            }
        }
        [TestCase(TextAlignmentOptions.TopLeft, 0)]
        [TestCase(TextAlignmentOptions.TopLeft, 12)]
        [TestCase(TextAlignmentOptions.Top, 0)]
        [TestCase(TextAlignmentOptions.Top, 12)]
        [TestCase(TextAlignmentOptions.TopRight, 0)]
        [TestCase(TextAlignmentOptions.TopRight, 12)]
        [TestCase(TextAlignmentOptions.TopJustified, 0)]
        [TestCase(TextAlignmentOptions.TopJustified, 12)]
        public void BidiReordersRealTmpTextElementsWithoutReimplementingLayout(TextAlignmentOptions alignment, int spacing) {
            const string fontPath = "Assets/LocalizationBidiTest.ttf";
            File.Copy(Path.Combine(LocalizationAcceptance.Fonts, "notosansarabic.ttf"), fontPath, true);
            AssetDatabase.ImportAsset(fontPath, ImportAssetOptions.ForceSynchronousImport);
            var font = TMP_FontAsset.CreateFontAsset(AssetDatabase.LoadAssetAtPath<Font>(fontPath), 90, 9, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true);
            var fallbackFonts = new List<TMP_FontAsset>();
            font.fallbackFontAssetTable ??= new List<TMP_FontAsset>();
            foreach (var family in new[] { "notosansthai", "symbols" }) {
                var fallbackPath = "Assets/LocalizationBidi-" + family + ".ttf";
                File.Copy(Path.Combine(LocalizationAcceptance.Fonts, family + ".ttf"), fallbackPath, true);
                AssetDatabase.ImportAsset(fallbackPath, ImportAssetOptions.ForceSynchronousImport);
                var fallback = TMP_FontAsset.CreateFontAsset(AssetDatabase.LoadAssetAtPath<Font>(fallbackPath), 90, 9, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true);
                fallbackFonts.Add(fallback); font.fallbackFontAssetTable.Add(fallback);
            }
            var canvasObject = new GameObject("Bidi canvas", typeof(Canvas));
            canvasObject.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var go = new GameObject("Bidi regression", typeof(RectTransform));
            go.transform.SetParent(canvasObject.transform, false);
            var rows = new List<string>();
            var receipt = new BidiReceipt();
            try {
                var target = go.AddComponent<TextMeshProUGUI>(); target.font = font; target.fontSize = 32; target.color = Color.black;
                        target.alignment = alignment; target.characterSpacing = spacing;
                                var sources = new[] { "Shop 123", "بِسْمِ Shop 123 (Level 22)", "Shop 123 Level 22 Buy 45 Coins", "بِسْمِ اللَّهِ الرَّحْمَٰنِ الرَّحِيمِ", "<color=red>بِسْمِ</color> <b>Shop 123</b>\r\nLevel 22", "بِسْمِ e\u0301 Shop 123", "بِسْمِ <size=140%>Shop</size> 123", "ب\u0651\u064E Shop", "ب\u064E\u0651 Shop" }
                                    .Concat(RTLTMPro.TashkeelFixer.ShaddaCombinationMap.Keys.Select(mark => "ب\u0651" + mark + " Shop"))
                                    .Concat(RTLTMPro.TashkeelFixer.ShaddaCombinationMap.Keys.Select(mark => ("ب\u0651" + mark + " Shop").Normalize(NormalizationForm.FormC)))
                                    .Select(source => (source, locale: "ar"))
                                    .Concat(new[] { ("بِسْمِ \U0001F600 \U0001F469\u200D\U0001F4BB Shop 123", "ar"), ("สวัสดี \U0001F600 \U0001F469\u200D\U0001F4BB ผู้เล่น 123", "th") })
                                    .ToArray();
                        foreach (var (source, locale) in sources) {
                            var logical = TextProcessing.Present(source, locale, out var rtl, out _);
                            target.rectTransform.sizeDelta = new Vector2(280, 450);
                            TMP_CharacterInfo[] before = null;
                            void Reorder(TMP_TextInfo textInfo) {
                                before = textInfo.characterInfo.Take(textInfo.characterCount).ToArray();
                                if (rtl) TmpBidi.Apply(textInfo, logical);
                            }
                            target.OnPreRenderText += Reorder;
                            try {
                            // Use the same configuration and callback as LocalizedTmpText.
                            target.isRightToLeftText = true;
                            TmpBidi.SetText(target, logical, rtl); target.ForceMeshUpdate(true, true);
                            Assert.That(target.isRightToLeftText, Is.False, "TMP must not reverse a second time");
                            var info = target.textInfo;
                            Assert.That(before, Is.Not.Null);
                            var expectedSequence = Enumerable.Range(0, logical.Length).Where(index => !char.IsLowSurrogate(logical[index])).Select(index => char.ConvertToUtf32(logical, index)).Where(scalar => scalar > 0xFFFF || scalar is 0x200D).ToArray();
                            var meshSequence = info.characterInfo.Take(info.characterCount).Select(character => char.ConvertToUtf32(logical, character.index)).Where(scalar => scalar > 0xFFFF || scalar is 0x200D).ToArray();
                            Assert.That(meshSequence, Is.EqualTo(expectedSequence), "TMP changed the emoji/ZWJ scalar sequence");
                            receipt.rows.Add(new BidiLayout {
                                source = source, alignment = alignment.ToString(), spacing = spacing,
                                characters = Enumerable.Range(0, info.characterCount).Select(index => new BidiCharacter {
                                    code = char.ConvertToUtf32(logical, info.characterInfo[index].index).ToString("X4"), line = info.characterInfo[index].lineNumber,
                                    beforeOrigin = before[index].origin, beforeAdvance = before[index].xAdvance,
                                    afterOrigin = info.characterInfo[index].origin, afterAdvance = info.characterInfo[index].xAdvance
                                }).ToArray()
                            });
                            for (var index = 0; index < info.characterCount; index++) {
                                var current = info.characterInfo[index]; var previous = before[index];
                                var scalar = char.ConvertToUtf32(logical, current.index);
                                if (scalar > 0xFFFF) {
                                    Assert.That(current.textElement, Is.Not.Null);
                                    Assert.That(current.textElement.unicode, Is.EqualTo((uint)scalar), "TMP lost a supplementary scalar");
                                    Assert.That(current.textElement.glyphIndex, Is.Not.Zero, "The corpus font must contain the supplementary glyph");
                                    Assert.That(current.isVisible, Is.True);
                                }
                                Assert.That(current.textElement, Is.SameAs(previous.textElement), "Reordering must not replace a glyph");
                                Assert.That(current.lineNumber, Is.EqualTo(previous.lineNumber), "Wrapping changed");
                                Assert.That(current.xAdvance - current.origin, Is.EqualTo(previous.xAdvance - previous.origin).Within(.001f), "TMP advance changed");
                                Assert.That(current.bottomLeft.x - current.origin, Is.EqualTo(previous.bottomLeft.x - previous.origin).Within(.001f), "Glyph placement changed");
                                Assert.That(current.baseLine, Is.EqualTo(previous.baseLine), "Mark baseline changed");
                                if (index > 0 && CharUnicodeInfo.GetUnicodeCategory(logical, current.index) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark) {
                                    Assert.That(current.origin - previous.origin, Is.EqualTo(info.characterInfo[index - 1].origin - before[index - 1].origin).Within(.001f), "A mark moved independently of its base");
                                }
                            }
                            for (var lineIndex = 0; lineIndex < info.lineCount; lineIndex++) {
                                var line = info.lineInfo[lineIndex];
                                var count = line.lastVisibleCharacterIndex - line.firstCharacterIndex + 1;
                                if (count <= 0) continue;
                                var chars = info.characterInfo.Skip(line.firstCharacterIndex).Take(count).ToArray();
                                // A mark's placed origin/advance is not a pen boundary (GPOS/justification).
                                var ends = Enumerable.Range(line.firstCharacterIndex, count).Where(index => index == line.lastVisibleCharacterIndex || !IsMark(logical, info.characterInfo[index + 1].index)).ToArray();
                                Assert.That(ends.Max(index => info.characterInfo[index].xAdvance), Is.EqualTo(ends.Max(index => before[index].xAdvance)).Within(.001f), "Aligned cluster edge changed: " + alignment + " / " + source);
                                var visual = string.Concat(chars.OrderBy(character => character.origin).Select(character => char.ConvertFromUtf32(char.ConvertToUtf32(logical, character.index))));
                                var latin = new string(chars.Where(character => character.character <= 127 && !char.IsControl(character.character)).Select(character => character.character).ToArray()).Trim();
                                var actualLatin = new string(visual.Where(character => character <= 127 && !char.IsControl(character)).ToArray()).Trim();
                                Assert.That(actualLatin, Is.EqualTo(latin), "Latin/digit reading order changed: " + visual);
                                var arabic = chars.Where(character => char.IsLetter(character.character) && character.character > 127).Select(character => character.character).Reverse().ToArray();
                                if (rtl) Assert.That(visual.Where(character => char.IsLetter(character) && character > 127).ToArray(), Is.EqualTo(arabic), "Arabic reading order changed");
                                if (source is "Shop 123") Assert.That(chars.Select(character => character.origin), Is.EqualTo(before.Take(count).Select(character => character.origin)).Within(.001f), "Pure LTR layout must be identical to native TMP");
                                rows.Add(alignment + " spacing=" + spacing + " " + visual);
                            }
                            if (alignment is TextAlignmentOptions.TopRight && (Array.IndexOf(sources, (source, locale)) < 9 || source.Contains("\U0001F600"))) {
                                target.UpdateVertexData(TMP_VertexDataUpdateFlags.Vertices);
                                CaptureBidi(target, "bidi-" + Array.IndexOf(sources, (source, locale)) + "-" + spacing);
                            }
                            } finally { target.OnPreRenderText -= Reorder; }
                        }
                File.WriteAllLines(Path.Combine(LocalizationAcceptance.Evidence, "bidi-corpus-" + alignment + "-" + spacing + ".txt"), rows, new System.Text.UTF8Encoding(false));
            } finally {
                File.WriteAllText(Path.Combine(LocalizationAcceptance.Evidence, "bidi-corpus-" + alignment + "-" + spacing + ".json"), JsonUtility.ToJson(receipt, true), new System.Text.UTF8Encoding(false));
                UnityEngine.Object.DestroyImmediate(canvasObject); UnityEngine.Object.DestroyImmediate(font); AssetDatabase.DeleteAsset(fontPath);
                foreach (var fallback in fallbackFonts) UnityEngine.Object.DestroyImmediate(fallback);
                foreach (var family in new[] { "notosansthai", "symbols" }) AssetDatabase.DeleteAsset("Assets/LocalizationBidi-" + family + ".ttf");
            }
            static bool IsMark(string text, int index) { return CharUnicodeInfo.GetUnicodeCategory(text, index) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark; }
            static void CaptureBidi(TMP_Text target, string name) {
                var cameraObject = new GameObject("Bidi camera", typeof(Camera));
                var render = new RenderTexture(600, 500, 24);
                var pixels = new Texture2D(600, 500, TextureFormat.RGB24, false);
                var previous = RenderTexture.active;
                try {
                    var camera = cameraObject.GetComponent<Camera>();
                    camera.transform.position = new Vector3(0, 0, -10); camera.orthographic = true; camera.orthographicSize = 250;
                    camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.white; camera.targetTexture = render;
                    Canvas.ForceUpdateCanvases();
                    camera.Render(); RenderTexture.active = render;
                    pixels.ReadPixels(new Rect(0, 0, 600, 500), 0, 0); pixels.Apply();
                    File.WriteAllBytes(Path.Combine(LocalizationAcceptance.Evidence, name + ".png"), pixels.EncodeToPNG());
                    Assert.That(pixels.GetPixels32().Count(pixel => pixel.r < 200 && pixel.g < 200 && pixel.b < 200), Is.GreaterThan(100), "The corpus capture contains no readable text");
                } finally { RenderTexture.active = previous; UnityEngine.Object.DestroyImmediate(cameraObject); UnityEngine.Object.DestroyImmediate(render); UnityEngine.Object.DestroyImmediate(pixels); }
            }
        }
        [Serializable] private sealed class BidiReceipt { public List<BidiLayout> rows = new(); }
        [Serializable] private sealed class BidiLayout { public string source, alignment; public int spacing; public BidiCharacter[] characters; }
        [Serializable] private sealed class BidiCharacter { public string code; public int line; public float beforeOrigin, beforeAdvance, afterOrigin, afterAdvance; }
        [Test] public void ShaddaSubstitutionsStayAsAttachedCombiningMarks() {
            foreach (var pair in RTLTMPro.TashkeelFixer.ShaddaCombinationMap) {
                foreach (var source in new[] { "ب\u0651" + pair.Key + " Shop", ("ب\u0651" + pair.Key + " Shop").Normalize(NormalizationForm.FormC) }) {
                    var presented = TextProcessing.Present(source, "ar", out var rtl, out _);
                    Assert.That(rtl, Is.True);
                    Assert.That(presented, Does.Contain(pair.Key.ToString()), "The original mark was lost for U+" + ((int)pair.Key).ToString("X4"));
                    Assert.That(presented, Does.Contain("\u0651"), "The shadda was lost for U+" + ((int)pair.Key).ToString("X4"));
                    Assert.That(presented.Any(character => character == pair.Value), Is.False, "The shaper emitted combined form U+" + ((int)pair.Value).ToString("X4") + ": " + string.Join(" ", presented.Select(character => ((int)character).ToString("X4"))));
                }
            }
        }
        [Test] public void TextProcessingKeepsEquivalentNfcMarkOrders() {
            const string source = "ب\u0651\u064E";
            var normalized = source.Normalize(NormalizationForm.FormC);
            var first = TextProcessing.Present(source, "ar", out _, out _);
            var second = TextProcessing.Present(normalized, "ar", out _, out _);
            Assert.That(first, Does.Contain("\u0651\u064E"));
            Assert.That(second, Does.Contain("\u064E"));
            Assert.That(second, Does.Contain("\u0651"));
            Assert.That(first.Any(character => character == '\uFC60'), Is.False, string.Join(" ", first.Select(character => ((int)character).ToString("X4"))));
            Assert.That(second.Any(character => character == '\uFC60'), Is.False, string.Join(" ", second.Select(character => ((int)character).ToString("X4"))));
        }
        [Test] public void TurkishUsesDeclaredCultureRule() {
            Assert.That(CldrProvider.Category("tr", 1), Is.EqualTo("one"));
            Assert.That(CldrProvider.Category("tr", 2), Is.EqualTo("other"));
        }
        [Test] public void TextProcessingStaysBoundedForRepeatedShortUpdates() {
            var timer = Stopwatch.StartNew();
            for (var index = 0; index < 100; index++) TextProcessing.Present("السَّلَامُ على اللاعبين في المستوى 123", "ar", out _, out _);
            timer.Stop();
            Assert.That(timer.ElapsedMilliseconds, Is.LessThan(1000), "Arabic shaping of 100 short UI updates exceeded the one-second editor budget.");
        }
    }
}
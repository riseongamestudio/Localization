using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Threading.Tasks;
using System.Collections;
using UnityEngine.TestTools;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Localization.Tests {
    internal sealed class LocalizationMarkTests {
        [UnitySetUp] public IEnumerator PrepareThai() {
            var task = TextProcessing.Prepare("th");
            var deadline = EditorApplication.timeSinceStartup + 30;
            while (!task.IsCompleted && EditorApplication.timeSinceStartup < deadline) yield return null;
            Assert.That(task.IsCompleted, Is.True, "Thai preparation timed out");
            if (task.IsFaulted) throw task.Exception;
        }
        [Serializable] private sealed class Oracle { public string harfbuzz; public Sample[] rows; }
        [Serializable] private sealed class Sample { public string source, locale, family, sha256; public Mark[] marks; }
        [Serializable] private sealed class Mark { public int index, baseIndex; public uint gid; public float x, y, width, height; }
        [Serializable] private sealed class Receipt { public List<Position> positions = new(); }
        [Serializable] private sealed class Position { public string source, locale; public int spacing, index; public float x, y, width, height; public uint gid; }
        [TestCase("ar")][TestCase("th")]
        public void NativeMeshPreservesSupplementarySourceIdentity(string locale) {
            var primary = Create(locale is "ar" ? "notosansarabic" : "notosansthai");
            var symbols = Create("symbols"); primary.fallbackFontAssetTable = new List<TMP_FontAsset> { symbols };
            var canvas = new GameObject("Supplementary corpus", typeof(Canvas)); canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var owner = new GameObject("Text", typeof(RectTransform)); owner.transform.SetParent(canvas.transform, false);
            try {
                var target = owner.AddComponent<TextMeshProUGUI>(); target.font = primary; target.fontSize = 32;
                target.rectTransform.sizeDelta = new Vector2(1000, 300);
                var source = locale is "ar" ? "بِسْمِ 😀 👩‍💻 Shop 123" : "ที่ 😀 👩‍💻 Shop 123";
                var logical = TextProcessing.Present(source, locale, out var rtl, out _);
                using var shaping = new ShapedTmp(target); shaping.SetText(logical, rtl); target.ForceMeshUpdate(true, true);
                var characters = target.textInfo.characterInfo.Take(target.textInfo.characterCount).ToArray();
                foreach (var character in characters) {
                    Assert.That(char.IsLowSurrogate(logical[character.index]), Is.False);
                    Assert.That(character.textElement.unicode, Is.EqualTo((uint)char.ConvertToUtf32(logical, character.index)));
                    if (character.isVisible) Assert.That(character.textElement.glyphIndex, Is.Not.Zero);
                }
                Assert.That(characters.Any(c => c.textElement.unicode is 0x1F600), Is.True);
            } finally {
                UnityEngine.Object.DestroyImmediate(canvas);
                foreach (var font in new[] { primary, symbols }) {
                    FontData.registered.Remove(font); UnityEngine.Object.DestroyImmediate(font);
                }
                foreach (var family in new[] { locale is "ar" ? "notosansarabic" : "notosansthai", "symbols" }) {
                    AssetDatabase.DeleteAsset("Assets/Supplementary-" + family + ".ttf"); AssetDatabase.DeleteAsset("Assets/Supplementary-" + family + "-glyphs.ttf");
                }
            }
            static TMP_FontAsset Create(string family) {
                var path = "Assets/Supplementary-" + family + ".ttf"; var glyphPath = "Assets/Supplementary-" + family + "-glyphs.ttf";
                var bytes = File.ReadAllBytes(Path.Combine(LocalizationAcceptance.Fonts, family + ".ttf")); File.WriteAllBytes(path, bytes);
                using (var native = new HarfBuzz(bytes)) File.WriteAllBytes(glyphPath, native.GlyphFont());
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport); AssetDatabase.ImportAsset(glyphPath, ImportAssetOptions.ForceSynchronousImport);
                var font = TMP_FontAsset.CreateFontAsset(AssetDatabase.LoadAssetAtPath<Font>(path), 90, 9, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true);
                FontData.registered[font] = new FontData.Entry { asset = font, source = font.sourceFontFile, glyphSource = AssetDatabase.LoadAssetAtPath<Font>(glyphPath), bytes = bytes }; return font;
            }
        }
        [Test] public void CheckDistinguishesDynamicFeaturesFromBakedStaticTables() {
            const string path = "Assets/MarkValidation.ttf";
            File.Copy(Path.Combine(LocalizationAcceptance.Fonts, "notosansthai.ttf"), path, true);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var font = TMP_FontAsset.CreateFontAsset(AssetDatabase.LoadAssetAtPath<Font>(path), 90, 9, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
            const string fallbackPath = "Assets/MarkValidationFallback.ttf";
            File.Copy(Path.Combine(LocalizationAcceptance.Fonts, "symbols.ttf"), fallbackPath, true);
            AssetDatabase.ImportAsset(fallbackPath, ImportAssetOptions.ForceSynchronousImport);
            var fallback = TMP_FontAsset.CreateFontAsset(AssetDatabase.LoadAssetAtPath<Font>(fallbackPath));
            font.fallbackFontAssetTable = new List<TMP_FontAsset> { fallback };
            try {
                Assert.That(Editor.LocalizationFontData.Contains(fallback.sourceFontFile, 0x1F600), Is.True, "Inspect complete Unicode scalars");
                Assert.That(Editor.LocalizationFontData.Contains(fallback.sourceFontFile, 0x0E17), Is.False, "Do not accept an OS fallback as this font's glyph");
                Assert.That(Editor.LocalizationValidation.MarkErrors(font, "th"), Is.Empty, "An emoji fallback does not position Thai marks");
                font.getFontFeatures = false;
                Assert.That(Editor.LocalizationValidation.MarkErrors(font, "th"), Is.Not.Empty);
                font.getFontFeatures = true;
                font.TryAddCharacters("ที่อี้น้ำ", true);
                font.atlasPopulationMode = AtlasPopulationMode.Static;
                Assert.That(Editor.LocalizationValidation.MarkErrors(font, "th"), Is.Empty);
                font.fontFeatureTable.MarkToMarkAdjustmentRecords.Clear();
                Assert.That(Editor.LocalizationValidation.MarkErrors(font, "th"), Is.Not.Empty);
            } finally {
                foreach (var texture in font.atlasTextures) UnityEngine.Object.DestroyImmediate(texture);
                UnityEngine.Object.DestroyImmediate(font.material); UnityEngine.Object.DestroyImmediate(font); AssetDatabase.DeleteAsset(path);
                foreach (var texture in fallback.atlasTextures) UnityEngine.Object.DestroyImmediate(texture);
                UnityEngine.Object.DestroyImmediate(fallback.material); UnityEngine.Object.DestroyImmediate(fallback); AssetDatabase.DeleteAsset(fallbackPath);
            }
        }
        [TestCase(0, 36, 3)][TestCase(12, 90, 9)]
        public void MarksMatchIndependentLogicalHarfBuzzLayout(int spacing, int pointSize, int padding) {
            var oracle = JsonUtility.FromJson<Oracle>(File.ReadAllText("Packages/com.riseon.localization/Tests/Editor/MarkOracle.json"));
            var receipt = new Receipt();
            var errors = new List<string>();
            foreach (var sample in oracle.rows) {
                var sourceBytes = File.ReadAllBytes(Path.Combine(LocalizationAcceptance.Fonts, sample.family + ".ttf"));
                using (var hash = System.Security.Cryptography.SHA256.Create())
                    Assert.That(BitConverter.ToString(hash.ComputeHash(sourceBytes)).Replace("-", "").ToLowerInvariant(), Is.EqualTo(sample.sha256), "The oracle requires the identical font bytes");
                var sourcePath = "Assets/MarkOracle.ttf";
                File.Copy(Path.Combine(LocalizationAcceptance.Fonts, sample.family + ".ttf"), sourcePath, true);
                AssetDatabase.ImportAsset(sourcePath, ImportAssetOptions.ForceSynchronousImport);
                var font = TMP_FontAsset.CreateFontAsset(AssetDatabase.LoadAssetAtPath<Font>(sourcePath), pointSize, padding, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true);
                var canvas = new GameObject("Mark oracle canvas", typeof(Canvas));
                canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
                var owner = new GameObject("Mark oracle", typeof(RectTransform));
                owner.transform.SetParent(canvas.transform, false);
                try {
                    var target = owner.AddComponent<TextMeshProUGUI>(); target.font = font; target.fontSize = 32;
                    target.characterSpacing = spacing; target.rectTransform.sizeDelta = new Vector2(2000, 450);
                    var logical = sample.source; var rtl = LocaleDirection.IsRightToLeft(sample.locale);
                    var bytes = File.ReadAllBytes(Path.Combine(LocalizationAcceptance.Fonts, sample.family + ".ttf"));
                    using (var native = new HarfBuzz(bytes)) {
                        var generated = native.GlyphFont(); File.WriteAllBytes("Assets/MarkGlyphs.ttf", generated);
                        File.WriteAllBytes(Path.Combine(LocalizationAcceptance.Evidence, "generated-" + sample.family + ".ttf"), generated);
                    }
                    AssetDatabase.ImportAsset("Assets/MarkGlyphs.ttf", ImportAssetOptions.ForceSynchronousImport);
                    FontData.registered[font] = new FontData.Entry { asset = font, source = font.sourceFontFile, glyphSource = AssetDatabase.LoadAssetAtPath<Font>("Assets/MarkGlyphs.ttf"), bytes = bytes };
                    using var shaped = new ShapedTmp(target);
                    shaped.SetText(logical, rtl); target.ForceMeshUpdate(true, true);
                    // Geometry alone cannot detect TMP's special-character allocator
                    // overwriting a borrowed atlas. Each distinct glyph rectangle owns its pixels.
                    foreach (var page in target.font.glyphTable.Where(g => g.glyphRect.width > 0 && g.glyphRect.height > 0).GroupBy(g => g.atlasIndex)) {
                        var rectangles = page.Select(g => g.glyphRect).Distinct().ToArray();
                        for (var first = 0; first < rectangles.Length; first++) for (var second = first + 1; second < rectangles.Length; second++) {
                            var a = rectangles[first]; var b = rectangles[second];
                            Assert.That(a.x >= b.x + b.width || b.x >= a.x + a.width || a.y >= b.y + b.height || b.y >= a.y + a.height,
                                Is.True, "Two distinct glyphs overlap in atlas page " + page.Key);
                        }
                    }
                    var marks = target.textInfo.characterInfo.Take(target.textInfo.characterCount).Where(c => CharUnicodeInfo.GetUnicodeCategory(logical, shaped.SourceIndex(c)) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark).ToArray();
                    Assert.That(marks.Length, Is.EqualTo(sample.marks.Length));
                    for (var markIndex = 0; markIndex < sample.marks.Length; markIndex++) {
                        var mark = sample.marks[markIndex];
                        var glyph = marks.Single(c => shaped.SourceIndex(c) == mark.index);
                        var baseGlyph = target.textInfo.characterInfo.Take(target.textInfo.characterCount).First(c => shaped.SourceIndex(c) == mark.baseIndex);
                        var vertices = target.textInfo.meshInfo[glyph.materialReferenceIndex].vertices;
                        var meshPadding = ShaderUtilities.GetPadding(target.fontSharedMaterial, target.extraPadding, false) * glyph.scale;
                        var actual = new Position { source = sample.source, locale = sample.locale, index = mark.index, spacing = spacing,
                            gid = glyph.textElement.glyphIndex, x = vertices[glyph.vertexIndex].x + meshPadding - baseGlyph.origin,
                            y = vertices[glyph.vertexIndex].y + meshPadding - baseGlyph.baseLine,
                            width = vertices[glyph.vertexIndex + 2].x - vertices[glyph.vertexIndex].x - 2 * meshPadding,
                            height = vertices[glyph.vertexIndex + 2].y - vertices[glyph.vertexIndex].y - 2 * meshPadding };
                        receipt.positions.Add(actual);
                        if (actual.gid != mark.gid || Math.Abs(actual.x - mark.x) > 1 || Math.Abs(actual.y - mark.y) > 1 || Math.Abs(actual.width - mark.width) > 1 || Math.Abs(actual.height - mark.height) > 1)
                            errors.Add(sample.source + " index=" + mark.index + " gid=" + actual.gid + "/" + mark.gid + " actual=" + actual.x + "," + actual.y + "," + actual.width + "," + actual.height + " expected=" + mark.x + "," + mark.y + "," + mark.width + "," + mark.height);
                    }
                } finally { UnityEngine.Object.DestroyImmediate(canvas); UnityEngine.Object.DestroyImmediate(font); AssetDatabase.DeleteAsset(sourcePath); AssetDatabase.DeleteAsset("Assets/MarkGlyphs.ttf"); FontData.registered.Remove(font); }
            }
            File.WriteAllText(Path.Combine(LocalizationAcceptance.Evidence, "marks-" + spacing + ".json"), JsonUtility.ToJson(receipt, true));
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
        }
    }
}
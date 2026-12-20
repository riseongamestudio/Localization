using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Localization.Tests {
    // The ordinary native TMP fonts below are intentionally NOT registered as
    // shaping payloads. A mirror must use their native atlas/fallback lookup.
    internal sealed class LocalizationNativeMirrorTests {
        private const string DirectoryPath = "Assets/NativeMirrorRegression";
        private readonly List<TMP_FontAsset> fonts = new();
        private GameObject canvas;

        [SetUp] public void SetUp() {
            Directory.CreateDirectory(DirectoryPath);
            File.Copy(Path.Combine(LocalizationAcceptance.Fonts, "notosansarabic.ttf"), DirectoryPath + "/Arabic.ttf", true);
            AssetDatabase.ImportAsset(DirectoryPath + "/Arabic.ttf", ImportAssetOptions.ForceSynchronousImport);
            canvas = new GameObject("Native mirrors", typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        }

        [TearDown] public void TearDown() {
            UnityEngine.Object.DestroyImmediate(canvas);
            foreach (var font in fonts) {
                FontData.registered.Remove(font);
                foreach (var texture in font.atlasTextures) if (texture != null) UnityEngine.Object.DestroyImmediate(texture);
                UnityEngine.Object.DestroyImmediate(font.material);
                UnityEngine.Object.DestroyImmediate(font);
            }
            fonts.Clear();
            AssetDatabase.DeleteAsset(DirectoryPath);
        }

        [TestCase("(ABC)", false)]
        [TestCase("\u202E>b>\u202C", true)]
        [TestCase("\u202E<noparse>>b></noparse>\u202C", true)]
        public void RtlNativeOnlyTextMirrorsWithoutAnyPreparedPayload(string text, bool rich) {
            var font = Font(); var target = Target(font); target.richText = rich;
            target.text = text; target.ForceMeshUpdate(true, true);
            var originalCount = target.textInfo.characterCount;
            using var shaping = new ShapedTmp(target);
            Assert.DoesNotThrow(() => shaping.SetText(text, new TextPresentationOptions(TextPresentationDirection.RightToLeft, rich)));
            target.ForceMeshUpdate(true, true);
            Assert.That(target.font, Is.SameAs(font), "No synthetic glyph bank is needed for native-only bidi text");
            Assert.That(target.textInfo.characterCount, Is.EqualTo(originalCount), "Mirroring must not synthesize rich tags");
            Assert.That(FontData.registered.ContainsKey(font), Is.False);
            var sourceIndex = text.IndexOf(rich ? '>' : '(');
            if (rich) sourceIndex = text.IndexOf(">b>", StringComparison.Ordinal);
            var actual = target.textInfo.characterInfo.Take(target.textInfo.characterCount).Single(c => c.index == sourceIndex);
            var displayed = rich ? '<' : ')';
            Assert.That(font.characterLookupTable.ContainsKey(displayed), Is.True, "TMP must have resolved the mirrored glyph");
            Assert.That(actual.textElement.glyphIndex, Is.EqualTo(font.characterLookupTable[displayed].glyphIndex));
            Assert.That(actual.textElement.unicode, Is.EqualTo((uint)text[sourceIndex]), "Expose source identity, not the mirror scalar");
            Assert.That(actual.stringLength, Is.EqualTo(1));
        }

        [Test] public void ArabicMarksAndNativeMirrorFallbackKeepSourceAndDecoration() {
            var font = Font();
            font.TryAddCharacters("بِسْمِABC ", false);
            // Keep brackets outside the primary static atlas so TMP must resolve
            // the fallback, while Arabic and its marks still use HarfBuzz.
            font.atlasPopulationMode = AtlasPopulationMode.Static;
            var fallback = Font(); font.fallbackFontAssetTable = new List<TMP_FontAsset> { fallback };
            var bytes = File.ReadAllBytes(DirectoryPath + "/Arabic.ttf");
            using (var native = new HarfBuzz(bytes)) File.WriteAllBytes(DirectoryPath + "/Glyphs.ttf", native.GlyphFont());
            AssetDatabase.ImportAsset(DirectoryPath + "/Glyphs.ttf", ImportAssetOptions.ForceSynchronousImport);
            FontData.registered[font] = new FontData.Entry { asset = font, source = font.sourceFontFile,
                glyphSource = AssetDatabase.LoadAssetAtPath<Font>(DirectoryPath + "/Glyphs.ttf"), bytes = bytes };
            const string text = "بِسْمِ <color=#00FF00>(ABC)</color>";
            var target = Target(font); target.richText = true;
            using var shaping = new ShapedTmp(target);
            Assert.DoesNotThrow(() => shaping.SetText(text, true)); target.ForceMeshUpdate(true, true);
            Assert.That(FontData.registered.ContainsKey(fallback), Is.False, "Mirror-only fallback must not require source payloads");
            var characters = target.textInfo.characterInfo.Take(target.textInfo.characterCount).ToArray();
            foreach (var item in characters) {
                Assert.That(item.textElement.unicode, Is.EqualTo((uint)char.ConvertToUtf32(text, item.index)));
                if (item.isVisible) Assert.That(item.textElement.glyphIndex, Is.Not.Zero);
            }
            var bracket = characters.Single(c => c.index == text.IndexOf('('));
            Assert.That(bracket.fontAsset, Is.SameAs(fallback));
            Assert.That(bracket.textElement.glyphIndex, Is.EqualTo(fallback.characterLookupTable[')'].glyphIndex));
            Assert.That(bracket.color.g, Is.EqualTo(255)); Assert.That(bracket.color.r, Is.Zero);
            Assert.That(characters.Count(c => text[c.index] is '\u0650' or '\u0652'), Is.EqualTo(3), "Arabic marks remain separate source-owned glyphs");
        }

        [TestCase("\u0301")][TestCase("\u0301\u0300")]
        public void CrossFaceInheritedMarksKeepNativeCjkGlyphsWithoutShapingBanks(string marks) {
            var primary = Font();
            primary.TryAddCharacters("ب ", false);
            primary.atlasPopulationMode = AtlasPopulationMode.Static;
            var cjkPath = DirectoryPath + "/Cjk.ttf";
            File.Copy(Path.Combine(LocalizationAcceptance.Fonts, "notosanssc.ttf"), cjkPath, true);
            AssetDatabase.ImportAsset(cjkPath, ImportAssetOptions.ForceSynchronousImport);
            var fallback = TMP_FontAsset.CreateFontAsset(AssetDatabase.LoadAssetAtPath<Font>(cjkPath),
                90, 9, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true);
            fonts.Add(fallback); primary.fallbackFontAssetTable = new List<TMP_FontAsset> { fallback };
            Assert.That(fallback.TryAddCharacters(marks, false), Is.True);
            var bytes = File.ReadAllBytes(DirectoryPath + "/Arabic.ttf");
            using (var native = new HarfBuzz(bytes)) File.WriteAllBytes(DirectoryPath + "/Glyphs.ttf", native.GlyphFont());
            AssetDatabase.ImportAsset(DirectoryPath + "/Glyphs.ttf", ImportAssetOptions.ForceSynchronousImport);
            FontData.registered[primary] = new FontData.Entry { asset = primary, source = primary.sourceFontFile,
                glyphSource = AssetDatabase.LoadAssetAtPath<Font>(DirectoryPath + "/Glyphs.ttf"), bytes = bytes };
            // Independent old isolated-mark run oracle. These CJK marks have no
            // contextual substitution/positioning: native metrics are equivalent.
            using (var oracle = new HarfBuzz(File.ReadAllBytes(cjkPath))) {
                var shaped = oracle.Shape(marks, true);
                Assert.That(shaped.Count, Is.EqualTo(marks.Length));
                Assert.That(shaped.All(glyph => glyph.x == 0 && glyph.y == 0 && glyph.advance == 0), Is.True,
                    "If the source changes, re-establish native equivalence before accepting this regression");
                Assert.That(shaped.Select(glyph => glyph.id).OrderBy(id => id),
                    Is.EqualTo(marks.Select(mark => fallback.characterLookupTable[mark].glyphIndex).OrderBy(id => id)));
                Assert.That(marks.All(mark => Mathf.Abs(fallback.characterLookupTable[mark].glyph.metrics.horizontalAdvance) < .01f), Is.True);
            }
            FontData.registered[fallback] = new FontData.Entry { asset = fallback, payloadIndex = -1 };
            var text = "ب" + marks; var target = Target(primary);
            using var presentation = new ShapedTmp(target);
            Assert.DoesNotThrow(() => presentation.SetText(text, true)); target.ForceMeshUpdate(true, true);
            var characters = target.textInfo.characterInfo.Take(target.textInfo.characterCount).ToArray();
            // A single Arabic scalar can decompose into multiple shaped glyphs (base and dot).
            // Compare its exact glyph IDs against HarfBuzz, then verify every native mark independently.
            using var arabic = new HarfBuzz(bytes);
            var expected = arabic.Shape("ب", true).Select(g => g.id).ToArray();
            Assert.That(characters.Where(c => c.index == 0).Select(c => c.textElement.glyphIndex), Is.EquivalentTo(expected));
            Assert.That(characters.Length, Is.EqualTo(expected.Length + marks.Length), "No missing mark or dotted-circle substitute");
            for (var index = 1; index < text.Length; index++) {
                var mark = characters.Single(item => item.index == index);
                Assert.That(mark.fontAsset, Is.SameAs(fallback));
                Assert.That(mark.textElement.unicode, Is.EqualTo((uint)text[index]));
                Assert.That(mark.textElement.glyphIndex, Is.EqualTo(fallback.characterLookupTable[text[index]].glyphIndex));
                Assert.That(mark.stringLength, Is.EqualTo(1));
            }
            Assert.That(FontData.registered[fallback].bytes, Is.Null, "Native CJK mark fallback does not require a 17MB shaping source");
            Assert.That(FontData.IsNativeOnly(fallback), Is.True);
        }

        private TMP_FontAsset Font() {
            var font = TMP_FontAsset.CreateFontAsset(AssetDatabase.LoadAssetAtPath<Font>(DirectoryPath + "/Arabic.ttf"),
                90, 9, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true);
            fonts.Add(font); return font;
        }
        private TMP_Text Target(TMP_FontAsset font) {
            var owner = new GameObject("Label", typeof(RectTransform)); owner.transform.SetParent(canvas.transform, false);
            var target = owner.AddComponent<TextMeshProUGUI>(); target.font = font; target.fontSize = 32;
            target.rectTransform.sizeDelta = new Vector2(2000, 400); return target;
        }
    }
}
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace RiseOn.Localization.Tests {
    // U+302E/F are Hangul spacing marks, not Script=Inherited. They must not
    // acquire the adjacent Arabic run solely because their category is Mc.
    internal sealed class LocalizationHangulToneBoundaryTests {
        private const string Root = "Assets/HangulToneBoundaryRegression";
        private readonly List<TMP_FontAsset> fonts = new();
        private GameObject canvas;

        [SetUp] public void SetUp() {
            Directory.CreateDirectory(Root);
            canvas = new GameObject("Hangul tone boundary", typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        }
        [TearDown] public void TearDown() {
            UnityEngine.Object.DestroyImmediate(canvas);
            foreach (var font in fonts) {
                FontData.registered.Remove(font);
                foreach (var texture in font.atlasTextures) if (texture != null) UnityEngine.Object.DestroyImmediate(texture);
                UnityEngine.Object.DestroyImmediate(font.material); UnityEngine.Object.DestroyImmediate(font);
            }
            fonts.Clear(); AssetDatabase.DeleteAsset(Root);
        }

        [TestCase('\u302E', false)] [TestCase('\u302F', false)]
        [TestCase('\u302E', true)] [TestCase('\u302F', true)]
        public void HangulToneDoesNotBecomeAnIsolatedComplexRun(char tone, bool nativeOnly) {
            var primary = Create("Arabic", "notosansarabic.ttf", true);
            var fallback = Create("Cjk", "notosanskr.ttf", !nativeOnly);
            primary.fallbackFontAssetTable = new List<TMP_FontAsset> { fallback };
            Assert.That(fallback.TryAddCharacters(new[] { (uint)tone }, false), Is.True);
            // The override gives both scalars the same bidi level. Without it,
            // Hangul's L bidi class masks the over-broad inheritance condition.
            var text = "\u202Eب" + tone + "\u202C";
            var owner = new GameObject("Label", typeof(RectTransform)); owner.transform.SetParent(canvas.transform, false);
            var target = owner.AddComponent<TextMeshProUGUI>(); target.font = primary; target.fontSize = 32;
            target.rectTransform.sizeDelta = new Vector2(2000, 400);
            using var presentation = new ShapedTmp(target);
            Assert.DoesNotThrow(() => presentation.SetText(text, true)); target.ForceMeshUpdate(true, true);
            var characters = target.textInfo.characterInfo.Take(target.textInfo.characterCount).ToArray();
            var marked = characters.Where(item => item.index == 2).ToArray();
            Assert.That(marked.Length, Is.EqualTo(1), "Do not insert a dotted circle by shaping a detached Hangul tone run");
            Assert.That(marked[0].fontAsset, Is.SameAs(fallback));
            Assert.That(marked[0].textElement.unicode, Is.EqualTo((uint)tone));
            Assert.That(marked[0].textElement.glyphIndex, Is.EqualTo(fallback.characterLookupTable[tone].glyphIndex));
            Assert.That(marked[0].stringLength, Is.EqualTo(1));
            Assert.That(FontData.IsNativeOnly(fallback), Is.EqualTo(nativeOnly), "Routing is independent of legacy/new payload classification");
        }

        [TestCase('\u302E')] [TestCase('\u302F')]
        public void DetachedHangulToneOracleHasASyntheticCircleUnlikeNative(char tone) {
            var bytes = File.ReadAllBytes(Path.Combine(LocalizationAcceptance.Fonts, "notosanskr.ttf"));
            using var oracle = new HarfBuzz(bytes);
            var shaped = oracle.Shape(tone.ToString(), true);
            Assert.That(shaped.Count, Is.EqualTo(2), "This font's Hangul shaper supplies a dotted-circle base");
            Assert.That(shaped.All(glyph => glyph.cluster == 0), Is.True);
            Assert.That(shaped.Any(glyph => glyph.advance > 0), Is.True);
        }

        private TMP_FontAsset Create(string name, string sourceName, bool payload) {
            var path = Root + "/" + name + ".ttf";
            var bytes = File.ReadAllBytes(Path.Combine(LocalizationAcceptance.Fonts, sourceName));
            File.WriteAllBytes(path, bytes); AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var source = AssetDatabase.LoadAssetAtPath<Font>(path);
            var font = TMP_FontAsset.CreateFontAsset(source, 90, 9, GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true);
            fonts.Add(font);
            if (!payload) { FontData.registered[font] = new FontData.Entry { asset = font, payloadIndex = -1 }; return font; }
            var glyphPath = Root + "/" + name + "-glyphs.ttf";
            using (var native = new HarfBuzz(bytes)) File.WriteAllBytes(glyphPath, native.GlyphFont());
            AssetDatabase.ImportAsset(glyphPath, ImportAssetOptions.ForceSynchronousImport);
            FontData.registered[font] = new FontData.Entry { asset = font, source = source, bytes = bytes,
                glyphSource = AssetDatabase.LoadAssetAtPath<Font>(glyphPath) };
            return font;
        }
    }
}
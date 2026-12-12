using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseOn.Localization.Tests {
    internal sealed class LocalizationTextProcessingTests {
        [UnitySetUp] public IEnumerator PrepareThai() {
            var task = TextProcessing.Prepare("th");
            Assert.That(TextProcessing.Prepare("th-TH"), Is.SameAs(task));
            if (!task.IsCompleted) Assert.Throws<InvalidOperationException>(() => TextProcessing.Present("สวัสดี", "th", out _, out _));
            var deadline = EditorApplication.timeSinceStartup + 30;
            while (!task.IsCompleted && EditorApplication.timeSinceStartup < deadline) yield return null;
            Assert.That(task.IsCompleted, Is.True, "Thai preparation timed out");
            if (task.IsFaulted) throw task.Exception;
            Assert.That(TextProcessing.ThaiPreparationThread, Is.Not.EqualTo(Environment.CurrentManagedThreadId));
        }
        [TestCase("ar")][TestCase("fa")][TestCase("he")][TestCase("ur")][TestCase("th")]
        public void PresentationPreservesLogicalScalarsAndMarkOwnership(string locale) {
            const string scalars = "😀 👩‍💻 𐘨 𐀱 🱠";
            var source = locale is "th" ? "สวัสดี " + scalars + " ผู้เล่น" : "بِسْمِ " + scalars + " Shop 123";
            var actual = TextProcessing.Present(source, locale, out var rtl, out _);
            Assert.That(actual.Replace("\u200B", ""), Is.EqualTo(source));
            Assert.That(actual, Does.Contain(scalars));
            Assert.That(rtl, Is.EqualTo(locale is not "th"));
        }
        [Test] public void ThaiPreparationIsSharedAndPresentationOnlyTokenizes() {
            var first = TextProcessing.Prepare("th");
            Assert.That(first.IsCompleted, Is.True);
            const string source = "สวัสดีผู้เล่นเก้าอี้น้ำชา 22 Shop";
            var value = TextProcessing.Present(source, "th", out _, out _);
            Assert.That(value, Does.Contain("\u200B"));
            Assert.That(value.Replace("\u200B", ""), Is.EqualTo(source));
            Assert.That(TextProcessing.Prepare("th-TH"), Is.SameAs(first));
        }
        [TestCase(TextAlignmentOptions.TopLeft, 0)][TestCase(TextAlignmentOptions.TopLeft, 12)]
        [TestCase(TextAlignmentOptions.Top, 0)][TestCase(TextAlignmentOptions.Top, 12)]
        [TestCase(TextAlignmentOptions.TopRight, 0)][TestCase(TextAlignmentOptions.TopRight, 12)]
        [TestCase(TextAlignmentOptions.TopJustified, 0)][TestCase(TextAlignmentOptions.TopJustified, 12)]
        public void ShapedClustersKeepTmpWrappingSpacingAndBidiOrder(TextAlignmentOptions alignment, int spacing) {
            const string path = "Assets/ShapedCorpus.ttf";
            File.Copy(Path.Combine(LocalizationAcceptance.Fonts, "notosansarabic.ttf"), path, true);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var font = TMP_FontAsset.CreateFontAsset(AssetDatabase.LoadAssetAtPath<Font>(path), 90, 9, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true);
            var bytes = File.ReadAllBytes(path);
            using (var native = new HarfBuzz(bytes)) File.WriteAllBytes("Assets/CorpusGlyphs.ttf", native.GlyphFont());
            AssetDatabase.ImportAsset("Assets/CorpusGlyphs.ttf", ImportAssetOptions.ForceSynchronousImport);
            FontData.registered[font] = new FontData.Entry { asset = font, source = font.sourceFontFile, glyphSource = AssetDatabase.LoadAssetAtPath<Font>("Assets/CorpusGlyphs.ttf"), bytes = bytes };
            var canvas = new GameObject("Shaped corpus", typeof(Canvas)); canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var owner = new GameObject("Text", typeof(RectTransform)); owner.transform.SetParent(canvas.transform, false);
            try {
                var target = owner.AddComponent<TextMeshProUGUI>(); target.font = font; target.fontSize = 32; target.characterSpacing = spacing; target.alignment = alignment;
                target.rectTransform.sizeDelta = new Vector2(280, 450);
                using var shaping = new ShapedTmp(target);
                foreach (var source in new[] { "Shop 123", "بِسْمِ Shop 123 (Level 22)", "Shop 123 Level 22 Buy 45 Coins", "السَّلَامُ عَلَيْكُمْ", "<color=red>بِسْمِ</color> <b>Shop 123</b>\nLevel 22", "بِسْمِ <size=140%>Shop</size> 123" }) {
                    shaping.SetText(source, true); target.ForceMeshUpdate(true, true);
                    Assert.That(target.textInfo.characterCount, Is.GreaterThan(0));
                    if (source is "Shop 123 Level 22 Buy 45 Coins") Assert.That(target.textInfo.lineCount, Is.GreaterThan(1), "TMP must wrap at the original spaces");
                    Assert.That(target.isRightToLeftText, Is.False);
                    foreach (var line in target.textInfo.characterInfo.Take(target.textInfo.characterCount).Where(c => c.isVisible).GroupBy(c => c.lineNumber)) {
                        var logical = line.Select(c => shaping.SourceIndex(c)).Distinct().Where(i => source[i] <= 127 && char.IsLetterOrDigit(source[i])).ToArray();
                        var visual = line.OrderBy(c => c.origin).Select(c => shaping.SourceIndex(c)).Distinct().Where(i => source[i] <= 127 && char.IsLetterOrDigit(source[i])).ToArray();
                        Assert.That(visual, Is.EqualTo(logical), "Latin/digit order changed: " + source);
                    }
                }
            } finally {
                UnityEngine.Object.DestroyImmediate(canvas); UnityEngine.Object.DestroyImmediate(font); AssetDatabase.DeleteAsset(path); AssetDatabase.DeleteAsset("Assets/CorpusGlyphs.ttf"); FontData.registered.Remove(font);
            }
        }
        [Test] public void TurkishUsesDeclaredCultureRule() {
            Assert.That(CldrProvider.Category("tr", 1), Is.EqualTo("one")); Assert.That(CldrProvider.Category("tr", 2), Is.EqualTo("other"));
        }
    }
}
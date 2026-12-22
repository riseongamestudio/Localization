using Cysharp.Threading.Tasks;
using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseOn.Localization.Tests {
    internal sealed class LocTruncateNativeTests {
        private GameObject canvas;
        private TMP_Text target;
        private TMP_FontAsset root;
        private Material material;
        private TmpPresentationRoot binding;
        [UnitySetUp]
        public IEnumerator Setup() {
            TmpTextPresentation.Reset();
            PresentationPreparation.Reset();
            var prepare = LocalizationSdk.PreparePresentationAsync().AsTask();
            while (!prepare.IsCompleted)
                yield return null;
            Assert.That(prepare.IsCompletedSuccessfully, Is.True, prepare.Exception?.ToString());
            var settings = Editor.LocalizationAuthoring.Find();
            LocNativeRegressionFixture.RequirePrepared();
            root = settings.presentationFonts[0].asset;
            binding = Editor.TmpPresentationRootAuthoring.Capture(root);
            canvas = new GameObject("Private truncate fixture", typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var label = new GameObject("Label", typeof(RectTransform));
            label.transform.SetParent(canvas.transform, false);
            target = label.AddComponent<TextMeshProUGUI>();
            target.font = root;
            target.fontSize = 32;
            target.enableAutoSizing = false;
            target.rectTransform.sizeDelta = new Vector2(12, 1);
            material = new Material(root.material);
            target.fontSharedMaterial = material;
            target.richText = true;
        }
        [TearDown]
        public void Teardown() {
            TmpTextPresentation.Reset();
            UnityEngine.Object.DestroyImmediate(canvas);
            UnityEngine.Object.DestroyImmediate(material);
            PresentationPreparation.Reset();
        }
        private void Clip(TextOverflowModes mode, string logical, int hidden) {
            target.overflowMode = mode;
            var parsed = target.GetTextInfo(logical);
            Assert.That(parsed.characterInfo.Take(parsed.characterCount).Any(c => c.index >= hidden), Is.False, "The actual pinned TMP layout must hide the suffix before the routing check");
        }
        [TestCase(TextOverflowModes.Truncate)]
        [TestCase(TextOverflowModes.Ellipsis)]
        public void HiddenUnsupportedSourceStillRejectsAndRestoresLayout(TextOverflowModes mode) {
            const string logical = "<b>A\nX नमस्ते</b>";
            Clip(mode, logical, logical.IndexOf("न", StringComparison.Ordinal));
            var before = Layout();
            using var writer = LocalizationSdk.CreateTmpPresentation(target, binding);
            Assert.Throws<NotSupportedException>(() => writer.SetText(logical, new TextPresentationOptions(TextPresentationDirection.FirstStrong, true)));
            Assert.That(target.text, Is.Empty);
            Assert.That(Layout(), Is.EqualTo(before));
        }
        [TestCase(TextOverflowModes.Truncate)]
        [TestCase(TextOverflowModes.Ellipsis)]
        public void HiddenMalformedUtf16StillRejectsAndRestoresLayout(TextOverflowModes mode) {
            const string logical = "<b>A\nX \uD800</b>";
            Clip(mode, logical, logical.IndexOf('\uD800'));
            var before = Layout();
            using var writer = LocalizationSdk.CreateTmpPresentation(target, binding);
            Assert.Throws<ArgumentException>(() => writer.SetText(logical, new TextPresentationOptions(TextPresentationDirection.FirstStrong, true)));
            Assert.That(target.text, Is.Empty);
            Assert.That(Layout(), Is.EqualTo(before));
        }
        [TestCase(TextOverflowModes.Truncate)]
        [TestCase(TextOverflowModes.Ellipsis)]
        public void HiddenArabicCannotBypassPresentationPreparation(TextOverflowModes mode) {
            const string logical = "<b>A\nX سلام</b>";
            Clip(mode, logical, logical.IndexOf("س", StringComparison.Ordinal));
            var before = Layout();
            PresentationPreparation.Reset();
            using var writer = LocalizationSdk.CreateTmpPresentation(target);
            Assert.Throws<InvalidOperationException>(() => writer.SetText(logical, new TextPresentationOptions(TextPresentationDirection.FirstStrong, true)));
            Assert.That(target.text, Is.Empty);
            Assert.That(Layout(), Is.EqualTo(before));
        }
        [TestCase(TextOverflowModes.Truncate)]
        [TestCase(TextOverflowModes.Ellipsis)]
        public void PreparedHiddenArabicIsAttachedBeforeResizeAndKeepsSourceSpans(TextOverflowModes mode) {
            const string logical = "<b>A\nX سلام</b>";
            Clip(mode, logical, logical.IndexOf("س", StringComparison.Ordinal));
            var before = Layout();
            using var writer = LocalizationSdk.CreateTmpPresentation(target, binding);
            Assert.DoesNotThrow(() => writer.SetText(logical, new TextPresentationOptions(TextPresentationDirection.FirstStrong, true)));
            Assert.That(Layout(), Is.EqualTo(before));
            Assert.That(target.text, Is.EqualTo(logical));
            Assert.That(target.textPreprocessor, Is.TypeOf<ShapedTmp>());
            target.rectTransform.sizeDelta = new Vector2(1800, 500);
            target.ForceMeshUpdate(true, true);
            var start = logical.IndexOf("سلام", StringComparison.Ordinal);
            var chars = target.textInfo.characterInfo.Take(target.textInfo.characterCount).Where(c => c.index >= start && c.index < start + 4 && c.isVisible).OrderBy(c => c.index).ToArray();
            Assert.That(chars.Length, Is.GreaterThan(1));
            Assert.That(chars.All(c => c.textElement.glyphIndex != 0), Is.True);
            Assert.That(chars.First().origin, Is.GreaterThan(chars.Last().origin));
            Assert.That(target.text, Is.EqualTo(logical));
            Assert.That(target.overflowMode, Is.EqualTo(mode));
        }
        [TestCase(TextOverflowModes.Truncate)]
        [TestCase(TextOverflowModes.Ellipsis)]
        public void ConsumedLocalizedMetadataStaysNativeWithoutPreparation(TextOverflowModes mode) {
            const string logical = "<link=\"سلام\">A\nPlayer</link>";
            Clip(mode, logical, logical.IndexOf("Player", StringComparison.Ordinal));
            var before = Layout();
            PresentationPreparation.Reset();
            using var writer = LocalizationSdk.CreateTmpPresentation(target);
            Assert.DoesNotThrow(() => writer.SetText(logical, new TextPresentationOptions(TextPresentationDirection.FirstStrong, true)));
            Assert.That(Layout(), Is.EqualTo(before));
            Assert.That(target.textPreprocessor, Is.Null);
            Assert.That(target.text, Is.EqualTo(logical));
            target.rectTransform.sizeDelta = new Vector2(1800, 500);
            target.ForceMeshUpdate(true, true);
            Assert.That(string.Concat(target.textInfo.characterInfo.Take(target.textInfo.characterCount).Select(c => c.character)), Is.EqualTo("A\nPlayer"));
        }
        [TestCase(TextOverflowModes.Truncate)]
        [TestCase(TextOverflowModes.Ellipsis)]
        public void CompleteClassificationRestoresAllRevealAndSizingLimitsOnException(TextOverflowModes mode) {
            target.overflowMode = mode;
            target.enableAutoSizing = true;
            target.fontSizeMin = 10;
            target.fontSizeMax = 40;
            target.maxVisibleCharacters = 1;
            target.maxVisibleWords = 1;
            target.maxVisibleLines = 1;
            target.firstVisibleCharacter = 1;
            target.pageToDisplay = 2;
            var before = Layout();
            var originalFont = target.font;
            var originalMaterial = target.fontSharedMaterial;
            const string logical = "<b>A\nX \uD800</b>";
            Assert.Throws<ArgumentException>(() => PresentationRequirements.ParsedScalars(target, logical).ToArray());
            Assert.That(Layout(), Is.EqualTo(before));
            Assert.That(target.font, Is.SameAs(originalFont));
            Assert.That(target.fontSharedMaterial, Is.SameAs(originalMaterial));
        }
        [UnityTest]
        public IEnumerator CompletedPresentationDoesNotRedrawOnIdle() {
            target.overflowMode = TextOverflowModes.Truncate;
            using var writer = LocalizationSdk.CreateTmpPresentation(target, binding);
            writer.SetText("<b>A\nX سلام</b>", new TextPresentationOptions(TextPresentationDirection.FirstStrong, true));
            target.rectTransform.sizeDelta = new Vector2(1800, 500);
            target.ForceMeshUpdate(true, true);
            yield return null;
            yield return null;
            var updates = 0;
            Action<TMP_TextInfo> count = _ => updates++;
            target.OnPreRenderText += count;
            try {
                target.ForceMeshUpdate(true, true);
                Assert.That(updates, Is.GreaterThan(0), "The real visible label must emit the observed mesh callback for this counter to prove anything");
                updates = 0;
                yield return null;
                yield return null;
                Assert.That(updates, Is.Zero, "Complete-source parsing must run on presentation writes, not create an idle update loop");
            } finally { target.OnPreRenderText -= count; }
        }
        private string Layout() => string.Join("|", target.overflowMode, target.enableAutoSizing, target.fontSize.ToString("R"), target.fontSizeMin.ToString("R"), target.fontSizeMax.ToString("R"), target.maxVisibleCharacters, target.maxVisibleWords, target.maxVisibleLines, target.firstVisibleCharacter, target.pageToDisplay, target.rectTransform.sizeDelta.ToString("R"), target.margin.ToString("R"), target.isRightToLeftText, Wrapping());
        private object Wrapping() {
            return target.textWrappingMode;
        }
    }
}
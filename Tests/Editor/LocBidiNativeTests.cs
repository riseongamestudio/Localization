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
    internal sealed class LocBidiNativeTests {
        private GameObject canvas;
        private TMP_Text target;
        private TMP_FontAsset root;
        private TmpPresentationRoot binding;
        private Material material;
        [UnitySetUp]
        public IEnumerator SetUp() {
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
            canvas = new GameObject("Private bidi fixture", typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var label = new GameObject("Raw label", typeof(RectTransform));
            label.transform.SetParent(canvas.transform, false);
            target = label.AddComponent<TextMeshProUGUI>();
            target.font = root;
            target.fontSize = 32;
            target.rectTransform.sizeDelta = new Vector2(1800, 400);
            material = new Material(root.material);
            material.SetFloat("_OutlineWidth", .17f);
            target.fontSharedMaterial = material;
            target.richText = true;
        }
        [TearDown]
        public void TearDown() {
            TmpTextPresentation.Reset();
            UnityEngine.Object.DestroyImmediate(canvas);
            UnityEngine.Object.DestroyImmediate(material);
            PresentationPreparation.Reset();
        }
        [TestCase("سلام (ABC)", false)]
        [TestCase("สวัสดี ท่าน", false)]
        [TestCase("<color=#00FF00>سلام</color> (ABC)", true)]
        [TestCase("<b>สวัสดี</b> ABC", true)]
        public void PreparedRawScriptsUseRealGlyphsAndRestoreTheWriter(string text, bool rich) {
            var features = target.fontFeatures.ToArray();
            var processor = target.textPreprocessor;
            using (var writer = LocalizationSdk.CreateTmpPresentation(target, binding)) {
                Assert.Throws<InvalidOperationException>(() => LocalizationSdk.CreateTmpPresentation(target));
                writer.SetText(text, new TextPresentationOptions(TextPresentationDirection.FirstStrong, rich));
                CheckSource(text);
                var glyphs = target.textInfo.characterInfo.Take(target.textInfo.characterCount).Where(c => c.isVisible).ToArray();
                Assert.That(glyphs.Length, Is.GreaterThan(2));
                Assert.That(glyphs.All(c => c.textElement.glyphIndex != 0), Is.True);
                if (text.Contains("سلام")) {
                    var start = text.IndexOf("سلام", StringComparison.Ordinal);
                    var ar = glyphs.Where(c => c.index >= start && c.index < start + 4).OrderBy(c => c.index).ToArray();
                    Assert.That(ar.First().origin, Is.GreaterThan(ar.Last().origin));
                    if (rich)
                        Assert.That(ar.All(c => c.color.g == 255 && c.color.r == 0), Is.True);
                }
                writer.SetText("Player 123", TextPresentationOptions.ForUserText());
                Assert.That(target.font, Is.SameAs(root));
                Assert.That(target.fontSharedMaterial, Is.SameAs(material));
            }
            Assert.That(target.fontFeatures, Is.EqualTo(features));
            Assert.That(target.textPreprocessor, Is.SameAs(processor));
            Assert.That(target.font, Is.SameAs(root));
            Assert.That(target.fontSharedMaterial, Is.SameAs(material));
            using var next = LocalizationSdk.CreateTmpPresentation(target, binding);
            next.SetText("again", TextPresentationOptions.ForUserText());
        }
        [TestCase("(ABC)", false, 0)]
        [TestCase("<color=#00FF00>(ABC)</color>", true, 15)]
        public void NativeRtlMirrorsRealBracketsAndRetainsSourceSpans(string text, bool rich, int opening) {
            using var writer = LocalizationSdk.CreateTmpPresentation(target, binding);
            writer.SetText(text, new TextPresentationOptions(TextPresentationDirection.RightToLeft, rich));
            CheckSource(text);
            var chars = target.textInfo.characterInfo.Take(target.textInfo.characterCount).ToArray();
            var bracket = chars.Single(c => c.index == opening);
            Assert.That(bracket.textElement.glyphIndex, Is.EqualTo(bracket.fontAsset.characterLookupTable[')'].glyphIndex));
            Assert.That(bracket.stringLength, Is.EqualTo(1));
            Assert.That(bracket.textElement.unicode, Is.EqualTo((uint)'('));
            Assert.That(bracket.origin, Is.GreaterThan(chars.Single(c => c.index == opening + 4).origin));
            Assert.That(target.font, Is.SameAs(root));
            if (rich)
                Assert.That(bracket.color.r, Is.Zero);
        }
        [Test]
        public void NativeOverrideAndIsolateUseRealTmpLayout() {
            using var writer = LocalizationSdk.CreateTmpPresentation(target);
            const string over = "A \u202EABC\u202C Z";
            writer.SetText(over, TextPresentationOptions.ForUserText());
            CheckSource(over);
            var chars = target.textInfo.characterInfo.Take(target.textInfo.characterCount).ToArray();
            Assert.That(chars.Single(c => c.index == 3).origin, Is.GreaterThan(chars.Single(c => c.index == 5).origin));
            const string isolate = "A \u2067(123)\u2069 Z";
            writer.SetText(isolate, TextPresentationOptions.ForUserText());
            CheckSource(isolate);
            chars = target.textInfo.characterInfo.Take(target.textInfo.characterCount).ToArray();
            var bracket = chars.Single(c => c.index == 3);
            Assert.That(bracket.textElement.glyphIndex, Is.EqualTo(bracket.fontAsset.characterLookupTable[')'].glyphIndex));
        }
        [TestCase("Player 123")]
        [TestCase("<link=\"אב\">Player 123</link>")]
        [TestCase("<color=#FF0000><b>Player</b></color> e\u0301 123")]
        public void LtrRemainsNativeIdentityIncludingBidiInTagMetadata(string text) {
            target.richText = true;
            target.text = text;
            target.ForceMeshUpdate(true, true);
            var expected = Snapshot();
            using var writer = LocalizationSdk.CreateTmpPresentation(target);
            Assert.DoesNotThrow(() => writer.SetText(text, new TextPresentationOptions(TextPresentationDirection.FirstStrong, true)));
            target.ForceMeshUpdate(true, true);
            Assert.That(Snapshot(), Is.EqualTo(expected));
            Assert.That(target.fontSharedMaterial, Is.SameAs(material));
            Assert.That(target.font, Is.SameAs(root));
        }
        [Test]
        public void InvalidInputsInactiveTargetAndOwnershipFailClosedThenRecover() {
            Assert.Throws<ArgumentOutOfRangeException>(() => new TextPresentationOptions((TextPresentationDirection)999));
            Assert.Throws<ArgumentNullException>(() => LocalizationSdk.CreateTmpPresentation(null));
            var wrong = binding;
            wrong.localId++;
            Assert.Throws<InvalidOperationException>(() => LocalizationSdk.CreateTmpPresentation(target, wrong));
            using var writer = LocalizationSdk.CreateTmpPresentation(target, binding);
            Assert.Throws<ArgumentException>(() => writer.SetText("\uD800", TextPresentationOptions.ForUserText()));
            Assert.That(target.text, Is.Empty);
            Assert.Throws<NotSupportedException>(() => writer.SetText("नमस्ते", TextPresentationOptions.ForUserText()));
            Assert.That(target.text, Is.Empty);
            Assert.Throws<FormatException>(() => writer.SetText("<link=x>سلام</link>", new TextPresentationOptions(TextPresentationDirection.RightToLeft, true)));
            target.gameObject.SetActive(false);
            Assert.Throws<InvalidOperationException>(() => writer.SetText("(ABC)", TextPresentationOptions.ForLocale("ar")));
            Assert.That(target.text, Is.Empty);
            target.gameObject.SetActive(true);
            writer.SetText(null, TextPresentationOptions.ForUserText());
            Assert.That(target.text, Is.Empty);
            writer.SetText("سلام", TextPresentationOptions.ForUserText());
            CheckSource("سلام");
            PresentationPreparation.Reset();
            Assert.Throws<InvalidOperationException>(() => writer.SetText("Player", TextPresentationOptions.ForUserText()));
            writer.Dispose();
            Assert.Throws<ObjectDisposedException>(() => writer.SetText("x", TextPresentationOptions.ForUserText()));
        }
        [Test]
        public void UnicodeRoutingUsesSupplementaryScalarsAndNoparseIsLiteral() {
            Assert.That(PresentationRequirements.RequiresBidi("\U0001E900", TextPresentationDirection.FirstStrong), Is.True);
            Assert.That(PresentationRequirements.RequiresBidi("A\u200F", TextPresentationDirection.FirstStrong), Is.True);
            Assert.That(PresentationRequirements.RequiresBidi("<link=\"אב\">Player</link>", TextPresentationDirection.FirstStrong, true), Is.False);
            Assert.That(PresentationRequirements.RequiresBidi("<noparse><link=\"אב\"></noparse>", TextPresentationDirection.FirstStrong, true), Is.True);
            Assert.That(PresentationRequirements.RequiresBidi("<unknown=\"אב\">", TextPresentationDirection.FirstStrong, true), Is.True);
            Assert.That(PresentationRequirements.Analyze("<noparse><اسم></noparse>", true), Is.EqualTo(PresentationScripts.Arabic));
            using var writer = LocalizationSdk.CreateTmpPresentation(target);
            const string text = "\u202E<noparse>>b></noparse>\u202C";
            writer.SetText(text, new TextPresentationOptions(TextPresentationDirection.LeftToRight, true));
            CheckSource(text);
            var bracket = target.textInfo.characterInfo.Take(target.textInfo.characterCount).Single(c => c.index == text.IndexOf(">b>", StringComparison.Ordinal));
            Assert.That(bracket.textElement.glyphIndex, Is.EqualTo(bracket.fontAsset.characterLookupTable['<'].glyphIndex));
        }
        [Test]
        public void InactiveLtrTagMetadataDoesNotRequireBidiLayout() {
            using var writer = LocalizationSdk.CreateTmpPresentation(target);
            target.gameObject.SetActive(false);
            const string text = "<link=\"אב\">Player 123</link>";
            Assert.DoesNotThrow(() => writer.SetText(text, new TextPresentationOptions(TextPresentationDirection.FirstStrong, true)));
            Assert.That(target.text, Is.EqualTo(text));
        }
        [Test]
        public void PreparedBundleCopyUsesCanonicalGraphAndRestoresBorrowedObjects() {
            var copy = UnityEngine.Object.Instantiate(root);
            var sibling = UnityEngine.Object.Instantiate(root);
            try {
                target.font = copy;
                target.fontSharedMaterial = material;
                var key = binding;
                key.asset = copy;
                var wrong = key;
                wrong.asset = sibling;
                Assert.Throws<InvalidOperationException>(() => LocalizationSdk.CreateTmpPresentation(target, wrong));
                using (var writer = LocalizationSdk.CreateTmpPresentation(target, key)) {
                    writer.SetText("سلام (ABC)", TextPresentationOptions.ForUserText());
                    CheckSource("سلام (ABC)");
                    Assert.That(FontData.registered.ContainsKey(copy), Is.False);
                    Assert.That(target.font, Is.Not.SameAs(copy));
                    writer.SetText("Player 123", TextPresentationOptions.ForUserText());
                    Assert.That(target.font, Is.SameAs(copy));
                    Assert.That(target.fontSharedMaterial, Is.SameAs(material));
                }
                Assert.That(target.font, Is.SameAs(copy));
                Assert.That(target.fontSharedMaterial, Is.SameAs(material));
            } finally {
                target.font = root;
                target.fontSharedMaterial = material;
                foreach (var clone in new[] { copy, sibling }) {
                    clone.atlasTextures = Array.Empty<Texture2D>();
                    clone.material = null;
                    UnityEngine.Object.DestroyImmediate(clone);
                }
            }
        }
        private void CheckSource(string logical) {
            target.ForceMeshUpdate(true, true);
            Assert.That(target.text, Is.EqualTo(logical));
            Assert.That(target.textInfo.characterCount, Is.GreaterThan(0));
            foreach (var c in target.textInfo.characterInfo.Take(target.textInfo.characterCount)) {
                if (c.character == '\u200B') {
                    Assert.That(c.stringLength, Is.EqualTo(0), "Inserted Thai word boundaries own zero original source units");
                    continue;
                }
                Assert.That(c.index, Is.InRange(0, logical.Length - 1));
                Assert.That(c.textElement.unicode, Is.EqualTo((uint)char.ConvertToUtf32(logical, c.index)), "Source identity at " + c.index);
                Assert.That(c.stringLength, Is.GreaterThanOrEqualTo(1));
            }
        }
        private string Snapshot() {
            var info = target.textInfo;
            return string.Join("|", info.characterInfo.Take(info.characterCount).Select(c => $"{c.index}:{c.stringLength}:{c.textElement.glyphIndex}:{c.origin:R}:{c.xAdvance:R}:{c.color}"))
                + "|" + string.Join("|", info.meshInfo.Take(info.materialCount).SelectMany(m => m.vertices.Take(m.vertexCount)).Select(v => v.ToString("R")))
                + $"|{info.lineCount}:{info.linkCount}:{target.preferredWidth:R}:{target.preferredHeight:R}";
        }
    }
}
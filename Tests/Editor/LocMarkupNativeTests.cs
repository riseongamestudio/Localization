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
    internal sealed class LocMarkupNativeTests {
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
            canvas = new GameObject("Private markup fixture", typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var label = new GameObject("Label", typeof(RectTransform));
            label.transform.SetParent(canvas.transform, false);
            target = label.AddComponent<TextMeshProUGUI>();
            target.font = root;
            target.fontSize = 32;
            target.rectTransform.sizeDelta = new Vector2(1800, 500);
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
        [TestCase("<color=אב>ABC</color>", PresentationScripts.Hebrew)]
        [TestCase("<color=سلام>ABC</color>", PresentationScripts.Arabic)]
        [TestCase("<align=سلام>ABC</align>", PresentationScripts.Arabic)]
        [TestCase("<color=\u202E>ABC</color>", PresentationScripts.None)]
        public void RejectedMarkupUsesTheActualNativeTmpVisibleSpans(string logical, PresentationScripts expected) {
            var info = target.GetTextInfo(logical);
            Assert.That(info.characterInfo.Take(info.characterCount).Any(c => c.index == 0 && c.character == '<'), Is.True, "The real pinned TMP rejects this opening markup and leaves it visible");
            var scalars = PresentationRequirements.ParsedScalars(target, logical).ToArray();
            Assert.That(PresentationRequirements.Analyze(scalars), Is.EqualTo(expected));
            Assert.That(PresentationRequirements.RequiresBidi(scalars, TextPresentationDirection.FirstStrong), Is.True);
        }
        [TestCase("<color=سلام>ABC</color>")]
        public void VisibleMalformedMarkupShapesItsActualArabicAndRetainsOriginalText(string logical) {
            using var writer = LocalizationSdk.CreateTmpPresentation(target, binding);
            writer.SetText(logical, new TextPresentationOptions(TextPresentationDirection.FirstStrong, true));
            target.ForceMeshUpdate(true, true);
            Assert.That(target.text, Is.EqualTo(logical));
            var start = logical.IndexOf("سلام", StringComparison.Ordinal);
            var chars = target.textInfo.characterInfo.Take(target.textInfo.characterCount).Where(c => c.index >= start && c.index < start + 4 && c.isVisible).OrderBy(c => c.index).ToArray();
            Assert.That(chars.Length, Is.GreaterThan(1));
            Assert.That(chars.All(c => c.textElement.glyphIndex != 0), Is.True);
            Assert.That(chars.First().origin, Is.GreaterThan(chars.Last().origin));
            Assert.That(target.textInfo.characterInfo.Take(target.textInfo.characterCount).Any(c => c.index == 0 && c.textElement.unicode == '<'), Is.True);
        }
        [TestCase("<link=\"אב\">Player 123</link>")]
        [TestCase("<link=\"سلام\">Player 123</link>")]
        [TestCase("<color=#FF0000><b>Player</b></color>")]
        [TestCase("<size=سلام>ABC</size>")]
        [TestCase("<noparse><link=\"אב\"></noparse>")]
        [TestCase("<unknown=\"אב\">Player</unknown>")]
        public void NativeParserIdentityIsPreservedForConsumedAndVisibleMarkup(string logical) {
            var expected = PresentationRequirements.ParsedScalars(target, logical).ToArray();
            var metadata = logical.StartsWith("<link", StringComparison.Ordinal) || logical.StartsWith("<color=#", StringComparison.Ordinal) || logical.StartsWith("<size", StringComparison.Ordinal);
            Assert.That(PresentationRequirements.RequiresBidi(expected, TextPresentationDirection.FirstStrong), Is.EqualTo(!metadata));
            if (metadata) {
                target.text = logical;
                target.ForceMeshUpdate(true, true);
                var before = Snapshot();
                using var writer = LocalizationSdk.CreateTmpPresentation(target);
                writer.SetText(logical, new TextPresentationOptions(TextPresentationDirection.FirstStrong, true));
                target.ForceMeshUpdate(true, true);
                Assert.That(Snapshot(), Is.EqualTo(before));
            }
        }
        [Test]
        public void ActualResourceTagWithLocalizedFontMetadataStaysNative() {
            var localized = UnityEngine.Object.Instantiate(root);
            localized.name = "אב سلام";
            localized.ReadFontAssetDefinition();
            var fontMaterial = new Material(root.material);
            localized.material = fontMaterial;
            fontMaterial.name = "Private localized font metadata";
            localized.materialHashCode = TMP_TextUtilities.GetSimpleHashCode(fontMaterial.name);
            MaterialReferenceManager.AddFontAsset(localized);
            try {
                const string logical = "<font=\"אב سلام\">Player</font>";
                target.text = logical;
                target.ForceMeshUpdate(true, true);
                var visible = target.textInfo.characterInfo.Take(target.textInfo.characterCount).ToArray();
                Assert.That(visible.Length, Is.EqualTo(6));
                Assert.That(visible.All(c => c.fontAsset == localized), Is.True, "The real TMP resource lookup consumed the localized font metadata");
                var before = Snapshot();
                using var writer = LocalizationSdk.CreateTmpPresentation(target);
                writer.SetText(logical, new TextPresentationOptions(TextPresentationDirection.FirstStrong, true));
                target.ForceMeshUpdate(true, true);
                Assert.That(Snapshot(), Is.EqualTo(before));
            } finally { target.font = root; target.fontSharedMaterial = material; localized.atlasTextures = Array.Empty<Texture2D>(); localized.material = null; UnityEngine.Object.DestroyImmediate(localized); UnityEngine.Object.DestroyImmediate(fontMaterial); }
        }
        [Test]
        public void VisibleMalformedSurrogateAndUnsupportedMetadataFailClosedThenRecover() {
            using var writer = LocalizationSdk.CreateTmpPresentation(target, binding);
            Assert.Throws<ArgumentException>(() => writer.SetText("<color=\uD800>ABC</color>", new TextPresentationOptions(TextPresentationDirection.FirstStrong, true)));
            Assert.That(target.text, Is.Empty);
            Assert.Throws<NotSupportedException>(() => writer.SetText("<color=नमस्ते>ABC</color>", new TextPresentationOptions(TextPresentationDirection.FirstStrong, true)));
            Assert.That(target.text, Is.Empty);
            writer.SetText("<link=\"אב\">Player</link>", new TextPresentationOptions(TextPresentationDirection.FirstStrong, true));
            Assert.That(target.text, Is.EqualTo("<link=\"אב\">Player</link>"));
        }
        [Test]
        public void RichFalseAlwaysKeepsAllMetadataLiteral() {
            const string logical = "<link=\"سلام\">ABC</link>";
            using var writer = LocalizationSdk.CreateTmpPresentation(target, binding);
            writer.SetText(logical, new TextPresentationOptions(TextPresentationDirection.FirstStrong, false));
            target.ForceMeshUpdate(true, true);
            Assert.That(target.richText, Is.False);
            Assert.That(target.textInfo.characterInfo.Take(target.textInfo.characterCount).Any(c => c.textElement.unicode == '<'), Is.True);
        }
        [Test]
        public void MissingGlyphReplacementCannotHideTheVisibleSourceScript() {
            var source = LocNativeRegressionFixture.LatinSource();
            Assert.That(source, Is.Not.Null);
            var latin = TMP_FontAsset.CreateFontAsset(source);
            Assert.That(latin.TryAddCharacters("<color=>ABC/ □"), Is.True);
            latin.atlasPopulationMode = AtlasPopulationMode.Static;
            var previousDefault = TMP_Settings.defaultFontAsset;
            var previousFallbacks = TMP_Settings.fallbackFontAssets;
            var previousOsFallbacks = TMP_Settings.useOSFontFallbacks;
            try {
                TMP_Settings.defaultFontAsset = latin;
                TMP_Settings.fallbackFontAssets = new System.Collections.Generic.List<TMP_FontAsset>();
                TMP_Settings.useOSFontFallbacks = false;
                target.font = latin;
                target.fontSharedMaterial = latin.material;
                const string logical = "<color=سلام>ABC</color>";
                var info = target.GetTextInfo(logical);
                var start = logical.IndexOf("سلام", StringComparison.Ordinal);
                Assert.That(info.characterInfo.Take(info.characterCount).Any(c => c.index == start && c.textElement.unicode != logical[start]), Is.True, "Real TMP substituted a missing source glyph before script dispatch: " + string.Join("|", info.characterInfo.Take(info.characterCount).Select(c => $"{c.index}:{c.textElement.unicode}")));
                Assert.That(PresentationRequirements.Analyze(PresentationRequirements.ParsedScalars(target, logical)), Is.EqualTo(PresentationScripts.Arabic));
            } finally {
                TMP_Settings.defaultFontAsset = previousDefault;
                TMP_Settings.fallbackFontAssets = previousFallbacks;
                target.font = root;
                target.fontSharedMaterial = material;
                TMP_Settings.useOSFontFallbacks = previousOsFallbacks;
                foreach (var texture in latin.atlasTextures)
                    UnityEngine.Object.DestroyImmediate(texture);
                UnityEngine.Object.DestroyImmediate(latin.material);
                UnityEngine.Object.DestroyImmediate(latin);
            }
        }
        private string Snapshot() => string.Join("|", target.textInfo.characterInfo.Take(target.textInfo.characterCount).Select(c => $"{c.index}:{c.stringLength}:{c.textElement?.unicode}:{c.textElement?.glyphIndex}:{c.origin:R}:{c.xAdvance:R}:{c.color}")) + "|" + string.Join("|", target.textInfo.meshInfo.Take(target.textInfo.materialCount).SelectMany(m => m.vertices.Take(m.vertexCount)).Select(v => v.ToString("R")));
    }
}
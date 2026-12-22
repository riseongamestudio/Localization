using Cysharp.Threading.Tasks;
using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseOn.Localization.Tests {
    // Writer cases require the existing applied Arabic/Hebrew presentation fixture.
    internal sealed class LocLiteralShapedTagTests {
        private GameObject canvas;
        private TMP_Text target;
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
            Assert.That(settings.presentationFonts.Count, Is.GreaterThan(0));
            var font = settings.presentationFonts[0].asset;
            binding = Editor.TmpPresentationRootAuthoring.Capture(font);
            canvas = new GameObject("Literal shaped tag fixture", typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var label = new GameObject("Label", typeof(RectTransform));
            label.transform.SetParent(canvas.transform, false);
            target = label.AddComponent<TextMeshProUGUI>();
            target.font = font;
            target.fontSize = 32;
            target.rectTransform.sizeDelta = new Vector2(1800, 500);
            target.richText = true;
        }
        [TearDown]
        public void Teardown() {
            TmpTextPresentation.Reset();
            UnityEngine.Object.DestroyImmediate(canvas);
            PresentationPreparation.Reset();
        }
        [TestCase("<noparse><link=\"אב\"></noparse>", 9, "אב")]
        [TestCase("<noparse><link=\"سلام\"></noparse>", 9, "سلام")]
        [TestCase("<unknown=\"אב\">Player</unknown>", 0, "אב")]
        [TestCase("<unknown=\"سلام\">Player</unknown>", 0, "سلام")]
        [TestCase("<font=\"missing-loc-literal-אב\">", 0, "אב")]
        public void ActualTmpLiteralTagsReachTheWriterAndKeepOriginalSourceSpans(string logical, int literalStart, string rtl) {
            var info = target.GetTextInfo(logical);
            Assert.That(info.characterInfo.Take(info.characterCount).Any(c => c.index == literalStart && c.stringLength == 1), Is.True,
                "The actual TMP parser must leave this opening delimiter literal.");
            var expected = info.characterInfo.Take(info.characterCount).Select(c => (c.index, c.stringLength)).ToArray();
            using var writer = LocalizationSdk.CreateTmpPresentation(target, binding);
            Assert.DoesNotThrow(() => writer.SetText(logical, new TextPresentationOptions(TextPresentationDirection.FirstStrong, true)));
            target.ForceMeshUpdate(true, true);
            Assert.That(target.text, Is.EqualTo(logical));
            var actual = target.textInfo.characterInfo.Take(target.textInfo.characterCount).ToArray();
            Assert.That(actual.Any(c => c.index == literalStart && c.stringLength == 1 && c.textElement.unicode == '<'), Is.True);
            Assert.That(actual.All(c => c.index >= 0 && c.stringLength > 0 && c.index + c.stringLength <= logical.Length), Is.True);
            Assert.That(actual.All(c => expected.Any(span => span.index == c.index)), Is.True, "Every glyph starts at an actual original TMP source span.");
            var start = logical.IndexOf(rtl, StringComparison.Ordinal);
            var shaped = actual.Where(c => c.index >= start && c.index < start + rtl.Length && c.isVisible).OrderBy(c => c.index).ToArray();
            Assert.That(shaped.Length, Is.GreaterThan(1));
            Assert.That(shaped.All(c => c.textElement.glyphIndex != 0), Is.True);
            Assert.That(shaped.First().origin, Is.GreaterThan(shaped.Last().origin));
        }
        [TestCase("<link=shop>سلام</link>")]
        [TestCase("<u>אב</u>")]
        [TestCase("<s>אב</s>")]
        [TestCase("<mark=#FFFF0080>אב</mark>")]
        [TestCase("<noparse><u=אב></noparse><u>سلام</u>")]
        public void ActuallyConsumedUnsupportedMarkupStillFailsClearsAndRecovers(string logical) {
            var info = target.GetTextInfo(logical);
            var parsed = info.characterInfo.Take(info.characterCount).ToArray();
            Assert.Throws<FormatException>(() => MessageValidation.ValidateShapedTags(logical, parsed));
            using var writer = LocalizationSdk.CreateTmpPresentation(target, binding);
            Assert.Throws<FormatException>(() => writer.SetText(logical, new TextPresentationOptions(TextPresentationDirection.FirstStrong, true)));
            Assert.That(target.text, Is.Empty);
            const string recovery = "<noparse><link=אב></noparse>";
            Assert.DoesNotThrow(() => writer.SetText(recovery, new TextPresentationOptions(TextPresentationDirection.FirstStrong, true)));
            Assert.That(target.text, Is.EqualTo(recovery));
        }
        [Test]
        public void ParsedSpanClassificationDoesNotDependOnTheResolvedGlyph() {
            const string logical = "<unknown=אב>";
            var literal = new TMP_CharacterInfo { index = 0, stringLength = 1, elementType = TMP_TextElementType.Character, character = '\u25A1' };
            Assert.DoesNotThrow(() => MessageValidation.ValidateShapedTags(logical, new[] { literal }));
            literal.stringLength = logical.Length;
            Assert.Throws<FormatException>(() => MessageValidation.ValidateShapedTags(logical, new[] { literal }));
            literal.stringLength = 1;
            literal.elementType = TMP_TextElementType.Sprite;
            Assert.Throws<FormatException>(() => MessageValidation.ValidateShapedTags(logical, new[] { literal }));
            Assert.Throws<FormatException>(() => MessageValidation.ValidateShapedTags(logical));
        }
    }
}
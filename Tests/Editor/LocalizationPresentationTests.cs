using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace RiseOn.Localization.Tests {
    internal sealed class LocalizationPresentationTests {
        [Test] public void AdditionalScriptsAreIndependentOfSelectableLocalesAndEnterTheSchema() {
            var settings = ScriptableObject.CreateInstance<LocalizationSettings>();
            try {
                var plain = AuthoringSchema.Encode(settings);
                Assert.That(PresentationRequirements.Required(settings), Is.EqualTo(PresentationScripts.None));
                settings.presentationScripts = PresentationScripts.Arabic | PresentationScripts.Thai;
                Assert.That(settings.languages.Single().tag, Is.EqualTo("en"));
                Assert.That(PresentationRequirements.Required(settings), Is.EqualTo(PresentationScripts.Arabic | PresentationScripts.Thai));
                Assert.That(AuthoringSchema.Encode(settings), Is.Not.EqualTo(plain));
                settings.presentationScripts = PresentationScripts.None;
                settings.languages.Add(new LanguageDefinition { tag = "he" });
                Assert.That(PresentationRequirements.Required(settings), Is.EqualTo(PresentationScripts.Hebrew));
            } finally { UnityEngine.Object.DestroyImmediate(settings); }
        }
        [Test] public void ContentAnalysisAndPlainNamesDoNotUseTheUiLanguage() {
            Assert.That(PresentationRequirements.Analyze("Shop سلام สวัสดี", false), Is.EqualTo(PresentationScripts.Arabic | PresentationScripts.Thai));
            Assert.That(PresentationRequirements.Analyze("<noparse><اسم></noparse>", true), Is.EqualTo(PresentationScripts.Arabic));
            Assert.That(PresentationRequirements.Analyze("<color=red>Shop</color>", true), Is.EqualTo(PresentationScripts.None));
            Assert.That(PresentationRequirements.Analyze("<اسم>", false), Is.EqualTo(PresentationScripts.Arabic));
            Assert.Throws<NotSupportedException>(() => PresentationRequirements.Analyze("नमस्ते", false));
            Assert.That(PresentationRequirements.Analyze("नमस्ते", false, false), Is.EqualTo(PresentationScripts.None), "Catalog validation is renderer independent; only TMP presentation rejects unsupported complex scripts");
            Assert.That(TextPresentationOptions.ForLocale("ar-EG").Direction, Is.EqualTo(TextPresentationDirection.RightToLeft));
            Assert.That(TextPresentationOptions.ForUserText().Direction, Is.EqualTo(TextPresentationDirection.FirstStrong));
            Assert.Throws<FormatException>(() => TextPresentationOptions.ForLocale("not_a_tag"));
        }
        [Test] public void MixedRtlRunReordersInsideAnLtrParagraphAndFirstStrongSkipsIsolates() {
            var text = "A אב B"; var scalars = text.Select(character => (int)character).ToArray();
            var order = TmpBidi.Order(scalars, TmpBidi.Levels(scalars, 0), 0, scalars.Length, 0);
            Assert.That(new string(order.Select(index => text[index]).ToArray()), Is.EqualTo("A בא B"));
            var isolated = "\u2067אב\u2069 A".Select(character => (int)character).ToArray();
            var firstStrong = TmpBidi.Levels(isolated, 2);
            Assert.That(firstStrong.Last(), Is.EqualTo(0), "First-strong paragraph resolution ignores nested isolate content");
        }
        [Test] public void NewPreparationStampRejectsModifiedFontSources() {
            var settings = Editor.LocalizationAuthoring.Find();
            Assert.That(settings.source, Is.EqualTo("en"));
            Assert.That(Editor.LocalizationPresentationBuild.Errors(settings), Is.Empty);
            var root = settings.presentationFonts[0]; var original = root.asset;
            try {
                root.asset = original.fallbackFontAssetTable[0];
                Assert.That(Editor.LocalizationAuthoring.IsPending(settings), Is.True, "Changing a root reference invalidates Apply even before its stored GUID is regenerated");
            } finally { root.asset = original; }
            var stamp = settings.appliedPresentation;
            try {
                settings.appliedPresentation = "stale";
                Assert.That(Editor.LocalizationPresentationBuild.Errors(settings), Is.Not.Empty);
            } finally { settings.appliedPresentation = stamp; }
        }
    }
}
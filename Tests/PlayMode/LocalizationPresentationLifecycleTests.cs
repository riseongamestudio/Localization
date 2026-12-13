using System;
using System.Collections;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseOn.Localization.Tests {
    [PrebuildSetup("RiseOn.Bootstrapper.Testing.BootTestSetup")]
    internal sealed class LocalizationPresentationLifecycleTests {
        [TearDown] public void TearDown() { LocalizationSdk.ResetStatics(); }
        [UnityTest] public IEnumerator ResourceOnlyPreparationCoalescesAndCallerCancellationDoesNotCancelAnother() {
            LocalizationSdk.ResetStatics();
            using var canceled = new CancellationTokenSource();
            var first = LocalizationSdk.PreparePresentationAsync(canceled.Token);
            var second = LocalizationSdk.PreparePresentationAsync();
            Assert.That(first.IsCompleted, Is.False, "A cold shared preparation yields before loading resources");
            canceled.Cancel();
            var third = LocalizationSdk.PreparePresentationAsync();
            while (!second.IsCompleted || !third.IsCompleted) yield return null;
            Assert.That(first.IsCanceled, Is.True);
            Assert.That(second.IsCompletedSuccessfully && third.IsCompletedSuccessfully, Is.True);
            Assert.That(LocalizationSdk.Snapshot.Status, Is.EqualTo(LocalizationStatus.Uninitialized));
            Assert.That(TextProcessing.Prepare("th").IsCompletedSuccessfully, Is.True);
            PresentationPreparation.Reset();
            Assert.Throws<InvalidOperationException>(() => PresentationPreparation.Require(PresentationScripts.Thai));
            var stale = LocalizationSdk.PreparePresentationAsync();
            PresentationPreparation.Reset();
            var renewed = LocalizationSdk.PreparePresentationAsync(); while (!renewed.IsCompleted || !stale.IsCompleted) yield return null;
            Assert.That(stale.IsCanceled, Is.True, "A reset cannot publish a stale loading generation");
            Assert.That(renewed.IsCompletedSuccessfully, Is.True);
        }
        [UnityTest] public IEnumerator DirectLiteralBeforeAnyKeyAndAfterCatalogReuseUsesCommittedLocale() {
            LocalizationSdk.ResetStatics(); LocalizationSdk.readPreferences = () => new[] { "en" };
            var boot = LocalizationSdk.Initialize(CancellationToken.None); while (!boot.IsCompleted) yield return null;
            Assert.That(boot.IsCompletedSuccessfully, Is.True, boot.Exception?.ToString());
            Assert.That(LocalizationSdk.Snapshot.Locale, Is.EqualTo("en"));
            var version = LocalizationSdk.Snapshot.Version;
            var canvas = new GameObject("Literal binding canvas", typeof(Canvas));
            try {
                var owner = new GameObject("Formatted literal", typeof(RectTransform)); owner.SetActive(false);
                owner.transform.SetParent(canvas.transform, false);
                var target = owner.AddComponent<TextMeshProUGUI>(); target.font = Resources.Load<TMP_FontAsset>("notosansthai");
                var original = target.font; Assert.That(original, Is.Not.Null);
                var binding = owner.AddComponent<LiteralLocaleProbe>(); binding.target = target;
                binding.SetLiteral("500"); owner.SetActive(true);
                Check("500");
                binding.SetKey(new TextKey("9b0d3076849b4b8fada18cefdd560175"));
                Check("Shop \u0633\u0644\u0627\u0645 123");
                binding.SetLiteral("1,000"); Check("1,000");
                owner.SetActive(false); Assert.That(target.text, Is.Empty); Assert.That(target.font, Is.SameAs(original));
                owner.SetActive(true); Check("1,000");
                owner.SetActive(false);
                Assert.That(LocalizationSdk.Snapshot.Version, Is.EqualTo(version));
                Assert.That(LocalizationSdk.Snapshot.LastError, Is.Null);

                void Check(string expected) {
                    target.ForceMeshUpdate(true, true);
                    Assert.That(binding.PresentedLocale, Is.EqualTo("en"));
                    Assert.That(binding.LastError, Is.Null);
                    Assert.That(target.text, Is.EqualTo(expected));
                    Assert.That(target.textInfo.characterCount, Is.GreaterThan(0));
                }
            } finally { UnityEngine.Object.DestroyImmediate(canvas); }
        }
        [UnityTest] public IEnumerator EnglishBootShapesRawNamesAndTheExistingCatalogBindingWithoutChangingSelection() {
            LocalizationSdk.ResetStatics(); LocalizationSdk.readPreferences = () => new[] { "en" };
            var boot = LocalizationSdk.Initialize(CancellationToken.None); while (!boot.IsCompleted) yield return null;
            Assert.That(boot.IsCompletedSuccessfully, Is.True, boot.Exception?.ToString());
            Assert.That(LocalizationSdk.Snapshot.Locale, Is.EqualTo("en"));
            var version = LocalizationSdk.Snapshot.Version;
            var canvas = new GameObject("Presentation proof canvas", typeof(Canvas));
            var owner = new GameObject("Raw label", typeof(RectTransform)); owner.transform.SetParent(canvas.transform, false);
            var target = owner.AddComponent<TextMeshProUGUI>(); target.font = Resources.Load<TMP_FontAsset>("notosansthai");
            var original = target.font; var material = target.fontSharedMaterial; var rich = target.richText;
            target.fontFeatures = target.fontFeatures.Where(feature => feature is not (UnityEngine.TextCore.OTL_FeatureTag.mark or UnityEngine.TextCore.OTL_FeatureTag.mkmk)).ToList();
            Material shapedMaterial = null;
            try {
                using (var presenter = LocalizationSdk.CreateTmpPresentation(target)) {
                    Assert.Throws<InvalidOperationException>(() => LocalizationSdk.CreateTmpPresentation(target));
                    var features = target.fontFeatures.ToArray(); var preprocessor = target.textPreprocessor;
                    presenter.SetText("Native <name> Á", TextPresentationOptions.ForUserText());
                    Assert.That(target.font, Is.SameAs(original)); Assert.That(target.fontSharedMaterial, Is.SameAs(material));
                    Assert.That(target.textPreprocessor, Is.SameAs(preprocessor)); Assert.That(target.fontFeatures, Is.EqualTo(features));
                    foreach (var row in new[] { ("سلام", TextPresentationOptions.ForLocale("ar")), ("Shop سلام 123", TextPresentationOptions.ForLocale("en")), ("<name>สวัสดีผู้เล่น Á", TextPresentationOptions.ForUserText()) }) {
                        presenter.SetText(row.Item1, row.Item2); target.ForceMeshUpdate(true, true);
                        shapedMaterial = target.fontSharedMaterial; Assert.That(shapedMaterial, Is.Not.SameAs(material));
                        Assert.That(target.text, Is.EqualTo(row.Item1), "The public string remains original logical Unicode");
                        Assert.That(target.textInfo.characterCount, Is.GreaterThan(0));
                        foreach (var character in target.textInfo.characterInfo.Take(target.textInfo.characterCount)) {
                            Assert.That(character.index, Is.InRange(0, row.Item1.Length));
                            Assert.That(character.index + character.stringLength, Is.InRange(0, row.Item1.Length));
                            if (character.character is '\u200B') Assert.That(character.stringLength, Is.EqualTo(0), "Inserted Thai boundaries have zero-length original spans");
                        }
                        if (row.Item1.Contains("سلام")) {
                            var first = row.Item1.IndexOf("سلام", StringComparison.Ordinal);
                            var word = target.textInfo.characterInfo.Take(target.textInfo.characterCount).Where(character => character.index >= first && character.index < first + 4).OrderBy(character => character.index).ToArray();
                            Assert.That(word.First().origin, Is.GreaterThan(word.Last().origin), "Arabic source order is visually RTL even in an English LTR paragraph");
                        }
                    }
                    presenter.SetText("Native <name> Á", TextPresentationOptions.ForUserText());
                    Assert.That(shapedMaterial == null, Is.True, "Switching to native text releases owned shaping material");
                    Assert.That(target.font, Is.SameAs(original)); Assert.That(target.fontSharedMaterial, Is.SameAs(material));
                    Assert.That(target.textPreprocessor, Is.SameAs(preprocessor)); Assert.That(target.fontFeatures, Is.EqualTo(features), "Shaped-to-plain reuse restores exact original native features before owner disposal");
                    presenter.SetText("سلام", TextPresentationOptions.ForLocale("ar")); shapedMaterial = target.fontSharedMaterial;
                    Assert.Throws<NotSupportedException>(() => presenter.SetText("नमस्ते", TextPresentationOptions.ForUserText()));
                    Assert.That(target.text, Is.Empty); Assert.That(shapedMaterial == null, Is.True);
                    Assert.That(target.font, Is.SameAs(original)); Assert.That(target.fontSharedMaterial, Is.SameAs(material));
                    Assert.That(target.textPreprocessor, Is.SameAs(preprocessor)); Assert.That(target.fontFeatures, Is.EqualTo(features), "A failed shaped owner releases feature changes too");
                    Assert.Throws<InvalidOperationException>(() => LocalizationSdk.CreateTmpPresentation(target), "Failure clears presentation but retains the one-writer lease");
                    presenter.SetText("Recovery Á", TextPresentationOptions.ForUserText()); Assert.That(target.fontFeatures, Is.EqualTo(features));
                    presenter.SetText("سلام", TextPresentationOptions.ForLocale("ar")); shapedMaterial = target.fontSharedMaterial;
                }
                Assert.That(shapedMaterial == null, Is.True, "Dispose releases its owned atlas material");
                Assert.That(target.font, Is.SameAs(original)); Assert.That(target.fontSharedMaterial, Is.SameAs(material)); Assert.That(target.richText, Is.EqualTo(rich));
                owner.SetActive(false);
                var binding = owner.AddComponent<LocalizedTmpText>(); binding.target = target; binding.Bind(new TextKey("9b0d3076849b4b8fada18cefdd560175"));
                owner.SetActive(true); target.ForceMeshUpdate(true, true);
                Assert.That(binding.LastError, Is.Null); Assert.That(target.text, Is.EqualTo("Shop سلام 123"));
                owner.SetActive(false); Assert.That(target.font, Is.SameAs(original));
                owner.SetActive(true); target.ForceMeshUpdate(true, true); Assert.That(binding.LastError, Is.Null);
                owner.SetActive(false);
                var temporary = new GameObject("Destroyed raw target", typeof(RectTransform)); temporary.transform.SetParent(canvas.transform, false);
                var destroyed = temporary.AddComponent<TextMeshProUGUI>(); destroyed.font = original;
                var destroyedOwner = LocalizationSdk.CreateTmpPresentation(destroyed); destroyedOwner.SetText("سلام", TextPresentationOptions.ForUserText());
                var destroyedMaterial = destroyed.fontSharedMaterial;
                UnityEngine.Object.DestroyImmediate(temporary); Assert.DoesNotThrow(destroyedOwner.Dispose);
                Assert.That(destroyedMaterial == null, Is.True, "Destroyed-target disposal releases the same owned material");
                Assert.That(LocalizationSdk.Snapshot.Locale, Is.EqualTo("en")); Assert.That(LocalizationSdk.Snapshot.Version, Is.EqualTo(version));
            } finally { UnityEngine.Object.DestroyImmediate(canvas); }
        }
    }
}
using Cysharp.Threading.Tasks;
using System;
using System.Collections;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseOn.Localization.Tests {
    [PrebuildSetup("RiseOn.Bootstrap.Testing.BootTestSetup")]
    internal sealed class LocalizationPresentationLifecycleTests {
        [TearDown] public void TearDown() { LocalizationSdk.ResetStatics(); }
        [UnityTest] public IEnumerator ResourceOnlyPreparationCoalescesAndCallerCancellationDoesNotCancelAnother() {
            LocalizationSdk.ResetStatics();
            using var canceled = new CancellationTokenSource();
            var first = LocalizationSdk.PreparePresentationAsync(canceled.Token).AsTask();
            var second = LocalizationSdk.PreparePresentationAsync().AsTask();
            Assert.That(first.IsCompleted, Is.False, "A cold shared preparation yields before loading resources");
            canceled.Cancel();
            var third = LocalizationSdk.PreparePresentationAsync().AsTask();
            while (!second.IsCompleted || !third.IsCompleted) yield return null;
            Assert.That(first.Exception?.GetBaseException() is OperationCanceledException, Is.True);
            Assert.That(second.IsCompletedSuccessfully && third.IsCompletedSuccessfully, Is.True);
            Assert.That(LocalizationSdk.Snapshot.Status, Is.EqualTo(LocalizationStatus.Uninitialized));
            Assert.That(TextProcessing.Prepare("th").IsCompletedSuccessfully, Is.True);
            PresentationPreparation.Reset();
            Assert.Throws<InvalidOperationException>(() => PresentationPreparation.Require(PresentationScripts.Thai));
            var stale = LocalizationSdk.PreparePresentationAsync().AsTask();
            PresentationPreparation.Reset();
            var renewed = LocalizationSdk.PreparePresentationAsync().AsTask(); while (!renewed.IsCompleted || !stale.IsCompleted) yield return null;
            Assert.That(stale.Exception?.GetBaseException() is OperationCanceledException, Is.True, "A reset cannot publish a stale loading generation");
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
                Assert.That(LocalizationSdk.Snapshot.LastFailure, Is.Null);

                void Check(string expected) {
                    target.ForceMeshUpdate(true, true);
                    Assert.That(binding.PresentedLocale, Is.EqualTo("en"));
                    Assert.That(binding.LastFailure, Is.Null);
                    Assert.That(target.text, Is.EqualTo(expected));
                    Assert.That(target.textInfo.characterCount, Is.GreaterThan(0));
                }
            } finally { UnityEngine.Object.DestroyImmediate(canvas); }
        }
        [UnityTest] public IEnumerator RawPrefabCopyNeedsItsOwnPreparedRootAndReleasesTheWriter() {
            LocalizationSdk.ResetStatics();
            var prepare = LocalizationSdk.PreparePresentationAsync().AsTask();
            while (!prepare.IsCompleted) yield return null;
            Assert.That(prepare.IsCompletedSuccessfully, Is.True, prepare.Exception?.ToString());
            var data = Resources.Load<FontData>("LocalizationFontData");
            var row = data.mappings.Single(item => item.address.StartsWith("raw:", StringComparison.Ordinal));
            var original = Resources.Load<TMP_FontAsset>("notosansthai");
            Assert.That(row.asset, Is.SameAs(original));
            var arabic = original.fallbackFontAssetTable[0];
            Assert.That(arabic, Is.SameAs(Resources.Load<TMP_FontAsset>("notosansarabic")));
            const string word = "\u0633\u0644\u0627\u0645";
            const string thai = "\u0E17\u0E48";
            // Populate dynamic faces before making static copies that borrow the fixture's atlas pages.
            foreach (char c in word) Assert.That(arabic.HasCharacter(c, false, true), Is.True);
            foreach (char c in "ABC" + thai) Assert.That(original.HasCharacter(c, false, true), Is.True);
            var copy = UnityEngine.Object.Instantiate(original);
            var sibling = UnityEngine.Object.Instantiate(original);
            var fallback = UnityEngine.Object.Instantiate(arabic);
            var canvas = new GameObject("Raw bundle proof", typeof(Canvas));
            try {
                copy.name = sibling.name = original.name; fallback.name = arabic.name;
                copy.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset> { fallback };
                foreach (var face in new[] { copy, sibling, fallback }) {
                    face.atlasPopulationMode = AtlasPopulationMode.Static;
                    face.ReadFontAssetDefinition();
                    Assert.That(FontData.registered.ContainsKey(face), Is.False);
                }
                var label = new GameObject("Committed display", typeof(RectTransform));
                label.transform.SetParent(canvas.transform, false);
                var target = label.AddComponent<TextMeshProUGUI>();
                target.rectTransform.sizeDelta = new Vector2(1200, 250);
                target.font = copy; target.richText = true; target.isRightToLeftText = false;
                var material = target.fontSharedMaterial; var features = target.fontFeatures.ToArray();
                var preprocessor = target.textPreprocessor;
                var user = TextPresentationOptions.ForUserText();
                var locale = TextPresentationOptions.ForLocale("ar");
                var key = new TmpPresentationRoot { asset = copy, guid = row.address.Split(':')[1], localId = row.localId };
                Assert.That(key.Address, Is.EqualTo(row.address));

                // A name or global fallback match must not turn an unregistered copy into an authorized face.
                target.text = word; target.ForceMeshUpdate(true, true);
                Assert.That(target.textInfo.characterInfo[0].fontAsset, Is.SameAs(fallback));
                using (var unbound = LocalizationSdk.CreateTmpPresentation(target)) {
                    var missing = Assert.Throws<InvalidOperationException>(() => unbound.SetText(word, user));
                    StringAssert.Contains("Missing shaping data for TMP font " + fallback.name, missing.Message);
                    Assert.That(target.text, Is.Empty);
                }
                Restored();
                var wrong = key; wrong.asset = sibling;
                Assert.Throws<InvalidOperationException>(() => LocalizationSdk.CreateTmpPresentation(target, wrong));
                wrong = key; wrong.localId++;
                Assert.Throws<InvalidOperationException>(() => LocalizationSdk.CreateTmpPresentation(target, wrong));
                wrong = key; wrong.guid = new string(key.guid[0] == '0' ? '1' : '0', 32);
                Assert.Throws<InvalidOperationException>(() => LocalizationSdk.CreateTmpPresentation(target, wrong));
                Assert.Throws<InvalidOperationException>(() => LocalizationSdk.CreateTmpPresentation(target, default));
                target.font = arabic; wrong = key; wrong.asset = arabic;
                Assert.Throws<InvalidOperationException>(() => LocalizationSdk.CreateTmpPresentation(target, wrong),
                    "An already registered face cannot be rebound to a different canonical root");
                target.font = copy; target.fontSharedMaterial = material;
                Restored();

                Material shaped;
                using (var writer = LocalizationSdk.CreateTmpPresentation(target, key)) {
                    Assert.Throws<InvalidOperationException>(() => LocalizationSdk.CreateTmpPresentation(target));
                    writer.SetText("ABC " + word + " " + thai, user);
                    CheckMesh("ABC " + word + " " + thai);
                    shaped = target.fontSharedMaterial;
                    writer.SetText("ABC", user);
                    Assert.That(shaped == null, Is.True);
                    Assert.That(target.text, Is.EqualTo("ABC"));
                    Assert.That(target.font, Is.SameAs(copy)); Assert.That(target.fontSharedMaterial, Is.SameAs(material));
                    writer.SetText(word, locale); CheckMesh(word); shaped = target.fontSharedMaterial;
                    Assert.Throws<NotSupportedException>(() => writer.SetText("\u0928", user));
                    Assert.That(shaped == null, Is.True); Assert.That(target.text, Is.Empty); Restored();
                    Assert.Throws<InvalidOperationException>(() => LocalizationSdk.CreateTmpPresentation(target, key));
                    writer.SetText(thai, user); CheckMesh(thai); shaped = target.fontSharedMaterial;
                }
                Assert.That(shaped == null, Is.True); Restored();
                label.SetActive(false); label.SetActive(true);
                using (var stale = LocalizationSdk.CreateTmpPresentation(target, key)) {
                    stale.SetText(word, user); shaped = target.fontSharedMaterial;
                    PresentationPreparation.Reset();
                    prepare = LocalizationSdk.PreparePresentationAsync().AsTask();
                    while (!prepare.IsCompleted) yield return null;
                    Assert.That(prepare.IsCompletedSuccessfully, Is.True, prepare.Exception?.ToString());
                    Assert.Throws<InvalidOperationException>(() => stale.SetText("ABC", user));
                    Assert.That(shaped == null, Is.True); Assert.That(target.text, Is.Empty); Restored();
                }
                using var rebound = LocalizationSdk.CreateTmpPresentation(target, key);
                rebound.SetText(word, user); CheckMesh(word); shaped = target.fontSharedMaterial;
                UnityEngine.Object.DestroyImmediate(label);
                rebound.Dispose(); Assert.That(shaped == null, Is.True);
                Assert.Throws<ObjectDisposedException>(() => rebound.SetText(word, user));
                void CheckMesh(string logical) {
                    target.ForceMeshUpdate(true, true);
                    Assert.That(target.text, Is.EqualTo(logical));
                    Assert.That(target.fontSharedMaterial, Is.Not.SameAs(material));
                    Assert.That(target.font.fallbackFontAssetTable[0], Is.SameAs(arabic));
                    var glyphs = target.textInfo.characterInfo.Take(target.textInfo.characterCount).Where(c => c.isVisible).ToArray();
                    Assert.That(glyphs.Length, Is.GreaterThan(0));
                    var first = logical.IndexOf(word, StringComparison.Ordinal);
                    if (first >= 0) {
                        var run = glyphs.Where(c => c.index >= first && c.index < first + word.Length).OrderBy(c => c.index).ToArray();
                        Assert.That(run.Length, Is.GreaterThan(1));
                        Assert.That(run.First().origin, Is.GreaterThan(run.Last().origin));
                    }
                    if (logical.Contains(thai)) Assert.That(glyphs.Any(c => c.index == logical.IndexOf(thai, StringComparison.Ordinal)), Is.True);
                    Assert.That(copy.fallbackFontAssetTable[0], Is.SameAs(fallback));
                    Assert.That(FontData.registered.ContainsKey(copy) || FontData.registered.ContainsKey(fallback), Is.False);
                }
                void Restored() {
                    Assert.That(target.font, Is.SameAs(copy)); Assert.That(target.fontSharedMaterial, Is.SameAs(material));
                    Assert.That(target.fontFeatures, Is.EqualTo(features)); Assert.That(target.textPreprocessor, Is.SameAs(preprocessor));
                    Assert.That(target.richText, Is.True); Assert.That(target.isRightToLeftText, Is.False);
                }
            } finally {
                UnityEngine.Object.DestroyImmediate(canvas);
                foreach (var face in new[] { copy, sibling, fallback }) {
                    // TMP destroys both on teardown. Detach the authored resources first.
                    face.atlasTextures = Array.Empty<Texture2D>(); face.material = null;
                    UnityEngine.Object.DestroyImmediate(face);
                }
            }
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
                Assert.That(binding.LastFailure, Is.Null); Assert.That(target.text, Is.EqualTo("Shop سلام 123"));
                owner.SetActive(false); Assert.That(target.font, Is.SameAs(original));
                owner.SetActive(true); target.ForceMeshUpdate(true, true); Assert.That(binding.LastFailure, Is.Null);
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
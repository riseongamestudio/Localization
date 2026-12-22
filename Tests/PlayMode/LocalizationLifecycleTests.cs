using Cysharp.Threading.Tasks;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.TestTools;
using Backend = UnityEngine.Localization.Settings.LocalizationSettings;

namespace RiseOn.Localization.Tests {
    [PrebuildSetup("RiseOn.Bootstrap.Testing.BootTestSetup")]
    internal sealed class LocalizationLifecycleTests {
        private const string Hello = "11111111111111111111111111111111";
        private const string Vi = "44444444444444444444444444444444";
        [UnitySetUp] public IEnumerator Setup() {
            LocalizationSdk.ResetStatics(); PlayerPrefs.DeleteKey(LocalizationSdk.PreferenceKey);
            LocalizationSdk.readPreferences = () => new[] { "en" };
            var task = LocalizationSdk.Initialize(CancellationToken.None); yield return Complete(task);
        }
        [TearDown] public void TearDown() { LocalizationSdk.ResetStatics(); PlayerPrefs.DeleteKey(LocalizationSdk.PreferenceKey); }
        [UnityTest] public IEnumerator TextOnlyCatalogWithRetainedAssetCollectionCanBootAndSwitch() {
            LocalizationSdk.ResetStatics();
            var settings = LocalizationSettings.Load(); var saved = settings.assets; var schema = settings.appliedSchema;
            try {
                Assert.That(settings.assetCollection, Is.Not.Empty);
                settings.assets = new List<AssetDefinition>(); settings.appliedSchema = AuthoringSchema.Encode(settings);
                LocalizationSdk.readPreferences = () => new[] { "en" };
                var boot = LocalizationSdk.Initialize(CancellationToken.None); yield return Complete(boot);
                Assert.That(LocalizationSdk.Snapshot.Status, Is.EqualTo(LocalizationStatus.Ready));
                Assert.That(LocalizationSdk.Text(new TextKey(Hello)).Value, Is.EqualTo("Hello"));
                var change = LocalizationSdk.SelectLocaleAsync(LocaleSelection.Explicit(new LocaleKey(Vi))).AsTask(); yield return Complete(change);
                Assert.That(change.Result.Code, Is.EqualTo(LocaleCode.Changed));
                Assert.That(LocalizationSdk.Text(new TextKey(Hello)).Value, Is.EqualTo("Xin chào"));
            } finally { LocalizationSdk.ResetStatics(); settings.assets = saved; settings.appliedSchema = schema; }
        }
        [UnityTest] public IEnumerator ReadyLookupAndLateSubscriberAreSynchronous() {
            var count = 0; using var subscription = LocalizationSdk.Observe(_ => count++);
            Assert.That(count, Is.EqualTo(1)); Assert.That(LocalizationSdk.Text(new TextKey(Hello)).Value, Is.EqualTo("Hello"));
            var before = LocalizationSdk.Snapshot.Version;
            var task = LocalizationSdk.SelectLocaleAsync(LocaleSelection.Explicit(new LocaleKey(Vi))).AsTask(); yield return Complete(task);
            Assert.That(task.Result.Code, Is.EqualTo(LocaleCode.Changed)); Assert.That(count, Is.EqualTo(2));
            Assert.That(LocalizationSdk.Snapshot.Version, Is.EqualTo(before + 1)); Assert.That(LocalizationSdk.Text(new TextKey(Hello)).Value, Is.EqualTo("Xin chào"));
        }
        [UnityTest] public IEnumerator ThaiLocaleCommitsOnlyAfterTextPreparation() {
            var thai = LocalizationSettings.Load().languages.Find(language => language.tag is "th");
            Assert.That(thai, Is.Not.Null, "Prepare the shipping-locale fixture first");
            var task = LocalizationSdk.SelectLocaleAsync(LocaleSelection.Explicit(new LocaleKey(thai.id))).AsTask();
            while (!task.IsCompleted) {
                Assert.That(LocalizationSdk.Snapshot.Locale, Is.Not.EqualTo("th"));
                yield return null;
            }
            Assert.That(task.Result.Code, Is.EqualTo(LocaleCode.Changed));
            Assert.That(TextProcessing.Prepare("th").IsCompleted, Is.True);
            Assert.That(TextProcessing.Present("สวัสดีผู้เล่น", "th", out _, out _), Does.Contain("\u200B"));
        }
        [UnityTest] public IEnumerator LocalizationStepRunsThroughBootstrapperHarness() {
            LocalizationSdk.Reset(false);
            using var harness = new RiseOn.Bootstrap.Testing.BootHarness(null, RiseOn.Bootstrap.AddressablesSdk.Boot, LocalizationSdk.Boot);
            harness.Start();
            var deadline = Time.realtimeSinceStartupAsDouble + 30;
            while (!harness.Completed.IsCompleted && Time.realtimeSinceStartupAsDouble < deadline) { harness.Tick(); yield return null; }
            Assert.That(harness.Snapshot.Errors, Is.Empty);
            Assert.That(harness.Completed.IsCompleted, Is.True);
            Assert.That(LocalizationSdk.Snapshot.Status, Is.EqualTo(LocalizationStatus.Ready));
            Assert.That(LocalizationSdk.Text(new TextKey(Hello)).Value, Is.EqualTo("Hello"));
        }
        [UnityTest] public IEnumerator SwitchBusyKeepsCommittedTextAndFailedPersistenceRestoresIt() {
            LocalizationSdk.savePreference = _ => throw new InvalidOperationException("Injected storage failure");
            var before = LocalizationSdk.Snapshot.Version; var task = LocalizationSdk.SelectLocaleAsync(LocaleSelection.Explicit(new LocaleKey(Vi))).AsTask();
            if (!task.IsCompleted) {
                Assert.That(LocalizationSdk.Text(new TextKey(Hello)).Value, Is.EqualTo("Hello"));
                Assert.That(LocalizationSdk.SelectLocaleAsync(LocaleSelection.Auto).AsTask().Result.Code, Is.EqualTo(LocaleCode.Busy));
            }
            yield return Complete(task);
            Assert.That(task.Result.Code, Is.EqualTo(LocaleCode.StorageFailed)); Assert.That(task.Result.Error.Exception.InnerException.Message, Does.Contain("Injected"));
            Assert.That(LocalizationSdk.Snapshot.Version, Is.EqualTo(before)); Assert.That(LocalizationSdk.Text(new TextKey(Hello)).Value, Is.EqualTo("Hello"));
        }
        [UnityTest] public IEnumerator NativeReadErrorDoesNotBecomeSourceDefault() {
            LocalizationSdk.readPreferences = () => throw new InvalidOperationException("Injected native read error");
            var task = LocalizationSdk.SelectLocaleAsync(LocaleSelection.Auto).AsTask(); yield return Complete(task);
            Assert.That(task.Result.Code, Is.EqualTo(LocaleCode.NativeReadFailed)); Assert.That(task.Result.IsSuccess, Is.False);
        }
        [UnityTest] public IEnumerator ExternalLocaleMutationInvalidatesAtBoundary() {
            var locales = Backend.AvailableLocales.Locales; Backend.SelectedLocale = locales.Find(l => l.Identifier.Code is "vi");
            yield return null;
            var text = LocalizationSdk.Text(new TextKey(Hello)); Assert.That(text.Code, Is.EqualTo(LocaleCode.InvalidState));
            Assert.That(LocalizationSdk.Snapshot.Status, Is.EqualTo(LocalizationStatus.InvalidState));
        }
        [UnityTest] public IEnumerator IndependentAssetLeaseSurvivesOldLocaleRelease() {
            using var lease = LocalizationSdk.Acquire<Sprite>("66666666666666666666666666666666");
            var task = LocalizationSdk.SelectLocaleAsync(LocaleSelection.Explicit(new LocaleKey(Vi))).AsTask(); yield return Complete(task);
            Assert.That(lease.Value, Is.Not.Null); Assert.That(lease.Value.texture, Is.Not.Null);
        }
        [UnityTest] public IEnumerator UnknownAndMissingEntriesNeverEchoOrFallback() {
            Assert.That(LocalizationSdk.Text(new TextKey("unknown")).Code, Is.EqualTo(LocaleCode.UnknownKey));
            var settings = LocalizationSettings.Load(); var definition = settings.keys.Find(k => k.id is Hello);
            var operation = Backend.StringDatabase.GetTableAsync(new Guid(settings.stringCollection), Backend.SelectedLocale); yield return operation;
            var entry = operation.Result.GetEntry(definition.entry); var original = entry.Value;
            try { entry.Value = ""; var result = LocalizationSdk.Text(new TextKey(Hello)); Assert.That(result.IsSuccess, Is.False); Assert.That(result.Code, Is.EqualTo(LocaleCode.MissingTranslation)); }
            finally { entry.Value = original; }
        }
        [UnityTest] public IEnumerator ThrowingObserverDoesNotStarveFollowingObserver() {
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Observer"));
            using var bad = LocalizationSdk.Observe(_ => throw new InvalidOperationException("Injected observer"));
            var calls = 0; using var good = LocalizationSdk.Observe(_ => calls++);
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Observer"));
            var task = LocalizationSdk.SelectLocaleAsync(LocaleSelection.Explicit(new LocaleKey(Vi))).AsTask(); yield return Complete(task);
            Assert.That(calls, Is.EqualTo(2));
        }
        [UnityTest] public IEnumerator SpriteBindingSurvivesRepeatedSwitchDisableAndDestroy() {
            var owner = new GameObject("Image binding", typeof(RectTransform)); owner.SetActive(false);
            var image = owner.AddComponent<UnityEngine.UI.Image>(); var binding = owner.AddComponent<LocalizedImage>(); binding.target = image; binding.key = new AssetKey<Sprite>("66666666666666666666666666666666");
            try {
                owner.SetActive(true);
                for (var i=0;i<8;i++) {
                    var task=LocalizationSdk.SelectLocaleAsync(LocaleSelection.Explicit(new LocaleKey(i%2 is 0 ? Vi : "33333333333333333333333333333333"))).AsTask(); yield return Complete(task);
                    Assert.That(image.sprite?.texture,Is.Not.Null); Assert.That(binding.LastFailure,Is.Null);
                    owner.SetActive(false); Assert.That(image.sprite,Is.Null);
                    owner.SetActive(true); Assert.That(image.sprite?.texture,Is.Not.Null);
                }
            } finally { UnityEngine.Object.DestroyImmediate(owner); }
        }
        [UnityTest] public IEnumerator TmpBindingOwnsDirectionAndRestoresItWhenDisabled() {
            var canvas = new GameObject("TMP binding canvas", typeof(Canvas));
            var owner = new GameObject("TMP binding", typeof(RectTransform)); owner.SetActive(false);
            owner.transform.SetParent(canvas.transform, false);
            var text = owner.AddComponent<TMPro.TextMeshProUGUI>();
            using var original = LocalizationSdk.Acquire<TMPro.TMP_FontAsset>("55555555555555555555555555555555");
            text.font = original.Value; text.isRightToLeftText = true;
            var preset = new Material(original.Value.material); preset.SetFloat("_OutlineWidth", .25f); preset.SetColor("_FaceColor", Color.red); preset.EnableKeyword("OUTLINE_ON"); text.fontSharedMaterial = preset;
            var features = new List<UnityEngine.TextCore.OTL_FeatureTag> { UnityEngine.TextCore.OTL_FeatureTag.kern };
            text.fontFeatures = features;
            var binding = owner.AddComponent<LocalizedTmpText>(); binding.target = text;
            binding.font = new AssetKey<TMPro.TMP_FontAsset>("55555555555555555555555555555555");
            binding.Bind(new TextKey(Hello));
            try {
                for (var index = 0; index < 2; index++) {
                    owner.SetActive(true); text.ForceMeshUpdate(true, true);
                    Assert.That(binding.LastFailure, Is.Null);
                    Assert.That(text.fontSharedMaterial.GetFloat("_OutlineWidth"), Is.EqualTo(.25f));
                    Assert.That(text.fontSharedMaterial.GetColor("_FaceColor"), Is.EqualTo(Color.red));
                    Assert.That(text.fontSharedMaterial.IsKeywordEnabled("OUTLINE_ON"), Is.True);
                    Assert.That(text.text, Is.EqualTo("Hello"));
                    Assert.That(text.isRightToLeftText, Is.False, "The binding must own logical TMP layout");
                    Assert.That(text.fontFeatures, Does.Contain(UnityEngine.TextCore.OTL_FeatureTag.mark));
                    Assert.That(text.fontFeatures, Does.Contain(UnityEngine.TextCore.OTL_FeatureTag.mkmk));
                    Assert.That(features, Has.Count.EqualTo(1), "Never mutate the developer's list");
                    Assert.That(text.textInfo.characterInfo[0].origin, Is.LessThan(text.textInfo.characterInfo[4].origin));
                    owner.SetActive(false);
                    Assert.That(text.text, Is.Empty);
                    Assert.That(text.fontFeatures, Is.EqualTo(features));
                    Assert.That(text.isRightToLeftText, Is.True, "Restore the developer's original TMP state");
                    Assert.That(text.font, Is.SameAs(original.Value)); Assert.That(text.fontSharedMaterial, Is.SameAs(preset));
                    yield return null;
                }
            } finally { UnityEngine.Object.DestroyImmediate(canvas); UnityEngine.Object.DestroyImmediate(preset); }
        }
        [UnityTest] public IEnumerator CjkTextAndFontResolveFromExistingBundle() {
            var task=LocalizationSdk.SelectLocaleAsync(LocaleSelection.Explicit(new LocaleKey("88888888888888888888888888888888"))).AsTask();yield return Complete(task);
            Assert.That(task.Result.Code,Is.EqualTo(LocaleCode.Changed));
            Assert.That(LocalizationSdk.Text(new TextKey(Hello)).Value,Is.EqualTo("你好，世界！"));
            using var font=LocalizationSdk.Acquire<TMPro.TMP_FontAsset>("55555555555555555555555555555555");
            Assert.That(font.Value.sourceFontFile,Is.Not.Null);Assert.That(font.Value.material,Is.Not.Null);
        }
        [UnityTest] public IEnumerator UnsupportedExplicitDoesNotChangeCommittedState() {
            var before=LocalizationSdk.Snapshot.Version;var result=LocalizationSdk.SelectLocaleAsync(LocaleSelection.Explicit(new LocaleKey("unknown"))).AsTask();
            yield return Complete(result);Assert.That(result.Result.Code,Is.EqualTo(LocaleCode.UnsupportedLocale));Assert.That(LocalizationSdk.Snapshot.Version,Is.EqualTo(before));
        }
        [UnityTest] public IEnumerator CorruptPreferenceFailsBootWithoutOverwrite() {
            LocalizationSdk.ResetStatics();PlayerPrefs.SetString(LocalizationSdk.PreferenceKey,"Corrupt value");
            var task=LocalizationSdk.Initialize(CancellationToken.None);while(!task.IsCompleted)yield return null;
            Assert.That(task.IsFaulted,Is.True);Assert.That(LocalizationSdk.Snapshot.LastFailure.Code,Is.EqualTo(LocaleCode.StorageFailed));
            Assert.That(PlayerPrefs.GetString(LocalizationSdk.PreferenceKey),Is.EqualTo("Corrupt value"));
        }
        [UnityTest] public IEnumerator MissingTableFailsBootAndLeavesTextNotReady() {
            var settings = LocalizationSettings.Load(); var collection = settings.stringCollection; var schema = settings.appliedSchema;
            var ignore = LogAssert.ignoreFailingMessages;
            LocalizationSdk.Reset(false);
            try {
                settings.stringCollection = Guid.NewGuid().ToString("N"); settings.appliedSchema = AuthoringSchema.Encode(settings);
                LogAssert.ignoreFailingMessages = true;
                var task = LocalizationSdk.Initialize(CancellationToken.None);
                while (!task.IsCompleted) yield return null;
                Assert.That(task.IsFaulted, Is.True);
                Assert.That(LocalizationSdk.Snapshot.LastFailure.Code, Is.EqualTo(LocaleCode.LoadFailed));
                Assert.That(LocalizationSdk.Snapshot.LastFailure.Error.Exception, Is.Not.Null);
                Assert.That(LocalizationSdk.Text(new TextKey(Hello)).Code, Is.EqualTo(LocaleCode.NotReady));
            } finally { settings.stringCollection = collection; settings.appliedSchema = schema; LogAssert.ignoreFailingMessages = ignore; }
        }
        private static IEnumerator Complete(Task task) { while (!task.IsCompleted) yield return null; if (task.IsFaulted) throw task.Exception; if (task.IsCanceled) throw new OperationCanceledException(); }
    }
}
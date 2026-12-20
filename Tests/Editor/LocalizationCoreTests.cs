using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

namespace RiseOn.Localization.Tests {
    internal sealed class LocalizationCoreTests {
        [TestCase("vi",0,"one")][TestCase("vi",1,"one")][TestCase("vi",2,"other")]
        [TestCase("en",0,"other")][TestCase("en",1,"one")][TestCase("ja",1,"other")]
        [TestCase("pt-BR",0,"one")][TestCase("pt-PT",0,"other")][TestCase("pt-PT",1000000,"many")]
        [TestCase("fr",0,"one")][TestCase("fr",1000000,"many")]
        [TestCase("ru",1,"one")][TestCase("ru",2,"few")][TestCase("ru",5,"many")][TestCase("ru",11,"many")][TestCase("ru",21,"one")][TestCase("ru",22,"few")]
        [TestCase("pl",1,"one")][TestCase("pl",2,"few")][TestCase("pl",5,"many")][TestCase("pl",11,"many")][TestCase("pl",21,"many")][TestCase("pl",22,"few")]
        [TestCase("ar",0,"zero")][TestCase("ar",1,"one")][TestCase("ar",2,"two")][TestCase("ar",3,"few")][TestCase("ar",11,"many")][TestCase("ar",100,"other")]
        [TestCase("he",1,"one")][TestCase("he",2,"two")][TestCase("he",20,"other")][TestCase("th",1,"other")][TestCase("hi",0,"one")]
        public void Cldr49IntegerCorpus(string locale, long value, string category) { Assert.That(CldrProvider.Category(locale, value), Is.EqualTo(category)); }
        [Test] public void PluralRejectsDecimalAndNegative() {
            Assert.Throws<ArgumentOutOfRangeException>(() => CldrProvider.Category("en", -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => CldrProvider.Category("en", 1.5m));
        }
        [Test] public void UnknownPluralRuleNeverUsesEnglish() { Assert.Throws<NotSupportedException>(() => new CldrProvider("zz")); }
        [TestCase("zh-TW","zh-Hant")][TestCase("zh-HK","zh-Hant")][TestCase("zh-CN","zh-Hans")][TestCase("zh-Hant-TW","zh-Hant")][TestCase("pt-BR","en")][TestCase("xx","en")]
        public void NegotiationPreservesScriptAndRegion(string requested, string expected) {
            var settings = MakeSettings("en", "zh-Hant", "zh-Hans", "pt-PT");
            try { Assert.That(LocalePolicy.Resolve(settings, LocaleSelection.Auto, new[] { requested }).Language.tag, Is.EqualTo(expected)); }
            finally { UnityEngine.Object.DestroyImmediate(settings); }
        }
        [Test] public void NegotiationTriesNextPreferenceAndRetainsRetiredSelection() {
            var settings = MakeSettings("en", "vi");
            try {
                Assert.That(LocalePolicy.Resolve(settings, LocaleSelection.Auto, new[] { "fr", "vi-VN" }).Language.tag, Is.EqualTo("vi"));
                var retired = LocalePolicy.Resolve(settings, new LocaleSelection(false, "retired", "de"), Array.Empty<string>());
                Assert.That(retired.Reason, Is.EqualTo(LocaleSelectionReason.SelectionUnavailable));
            } finally { UnityEngine.Object.DestroyImmediate(settings); }
        }
        [TestCase("")][TestCase("en_US")][TestCase("broken-tag-value")]
        public void MalformedNativeTagIsAnError(string tag) { Assert.Throws<FormatException>(() => LocalePolicy.Normalize(tag)); }
        [Test] public void ExplicitSelectionDoesNotEnumerateNativePreferences() {
            var settings = MakeSettings("en", "vi");
            try {
                var result = LocalePolicy.Resolve(settings, LocaleSelection.Explicit(new LocaleKey(settings.languages[1].id)), null);
                Assert.That(result.Language.tag, Is.EqualTo("vi"));
            } finally { UnityEngine.Object.DestroyImmediate(settings); }
        }
        [TestCase("{count:plural:{} item|{} items}","en",true)]
        [TestCase("{count:plural:{} vật|{} vật}","vi",true)]
        [TestCase("{count} 個","ja",true)]
        [TestCase("{count:plural:a|b}","ar",false)]
        [TestCase("{count:plural(en):a|b}","vi",false)]
        [TestCase("{count.GetType}","en",false)]
        [TestCase("{unknown}","en",false)]
        [TestCase("<b>{count}</i>","en",false)]
        public void SmartSchemaAndPluralBranches(string text, string locale, bool valid) {
            var key = new KeyDefinition { smart = true, args = new() { new ArgumentDefinition { name = "count", kind = ArgumentKind.Count, sample = "2" } } };
            if (valid) Assert.DoesNotThrow(() => MessageValidation.Validate(key, text, locale, true));
            else Assert.Throws<FormatException>(() => MessageValidation.Validate(key, text, locale, true));
        }
        [Test] public void ArgumentSchemaRejectsMissingExtraTypeAndRange() {
            var key = new KeyDefinition { args = new() { new ArgumentDefinition { name = "count", kind = ArgumentKind.Count } } };
            Assert.Throws<ArgumentException>(() => MessageValidation.ValidateArguments(key, new Dictionary<string,object>()));
            Assert.Throws<ArgumentException>(() => MessageValidation.ValidateArguments(key, new Dictionary<string,object> { ["count"] = -1L }));
            Assert.Throws<ArgumentException>(() => MessageValidation.ValidateArguments(key, new Dictionary<string,object> { ["count"] = 2m }));
            Assert.Throws<ArgumentException>(() => MessageValidation.ValidateArguments(key, new Dictionary<string,object> { ["other"] = 2L }));
        }
        [Test] public void CompleteLocaleNumberCultureAndPriceStringStayIntact() {
            var formatter = MessageValidation.CreateFormatter();
            Assert.That(formatter.Format(new CldrProvider("de"), "{value:N2}", new object[] { new Dictionary<string,object> { ["value"] = 1234.5m } }), Is.EqualTo("1.234,50"));
            var key = new KeyDefinition { smart = true, args = new() { new ArgumentDefinition { name = "price", kind = ArgumentKind.String, sample = "₫25,000" } } };
            MessageValidation.Validate(key, "Buy {price}", "en", true);
            Assert.That(formatter.Format(new CldrProvider("en"), "Buy {price}", new object[] { MessageValidation.Samples(key) }), Is.EqualTo("Buy ₫25,000"));
        }
        [Test] public void StickyInitialStateDoesNotInitializeBackendAndDisposes() {
            LocalizationSdk.ResetStatics();
            var values = new List<LocalizationSnapshot>();
            using (LocalizationSdk.Observe(values.Add)) Assert.That(values.Single().Status, Is.EqualTo(LocalizationStatus.Uninitialized));
            Assert.That(LocalizationSdk.SupportedLocales, Is.Empty);
            var result = LocalizationSdk.Text(new TextKey("unknown"));
            Assert.That(result.Success, Is.False); Assert.That(result.Error.Code, Is.EqualTo(LocalizationErrorCode.NotReady));
            Assert.Throws<InvalidOperationException>(() => { var value = result.Value; });
        }
        [Test] public void AuthoringInputHasStableBytesAndNoTranslationValues() {
            var settings = MakeSettings("en", "vi");
            try {
                settings.keys.Add(new KeyDefinition { path = "Shop/Buy" });
                var first = AuthoringSchema.Encode(settings); settings.languages.Reverse();
                Assert.That(AuthoringSchema.Encode(settings), Is.EqualTo(first));
                Assert.That(first, Does.Not.Contain("Translated text"));
            } finally { UnityEngine.Object.DestroyImmediate(settings); }
        }
        [Test] public async Task TranslationProtectsSmartAndAdaptsPluralCategories() {
            var parsed = MessageValidation.Parse("<b>{count:plural:{} item|{} items}</b>");
            try {
                var translated = await Editor.LocalizationTranslation.TranslateFormat(parsed,"en","ar",(text,context) => Task.FromResult(text));
                var key = new KeyDefinition { smart = true, args = new() { new ArgumentDefinition { name = "count", kind = ArgumentKind.Count } } };
                MessageValidation.Validate(key, translated, "ar", true);
                Assert.That(translated.Count(c => c is '|'), Is.EqualTo(5));
            } finally { parsed.ReleaseToPool(); }
        }
        [Test] public async Task TranslationRejectsLostMarkers() {
            var parsed = MessageValidation.Parse("Buy {price}");
            try { await ThrowsExactlyAsync<FormatException>(async () => await Editor.LocalizationTranslation.TranslateFormat(parsed,"en","vi",(_,_) => Task.FromResult("Mua"))); }
            finally { parsed.ReleaseToPool(); }
        }
        [TestCase("zh-Hans", "zh-CN")][TestCase("zh-Hant", "zh-TW")][TestCase("zh-TW", "zh-TW")]
        public void GoogleSheetsKeepsChineseScriptTargets(string locale, string expected) {
            Assert.That(Editor.GoogleSheetsTranslation.Language(locale), Is.EqualTo(expected));
        }
        [TestCase("#ERROR!")][TestCase("#VALUE!")][TestCase("#N/A")]
        public async Task TranslationRejectsSheetsCellErrors(string error) {
            var parsed = MessageValidation.Parse("Buy this");
            try { await ThrowsExactlyAsync<FormatException>(async () => await Editor.LocalizationTranslation.TranslateFormat(parsed, "en", "vi", (_, _) => Task.FromResult(error))); }
            finally { parsed.ReleaseToPool(); }
        }
        [Test] public async Task HashPrefixedLabelsRemainValidLocalizationText() {
            MessageValidation.Validate(new KeyDefinition(), "#1 Player", "en", false);
            Assert.That(await Editor.LocalizationTranslation.TranslateMessage("#1 Player", false, "en", "vi", (text, _) => Task.FromResult(text)), Is.EqualTo("#1 Player"));
        }
        [Test] public void AllowEmptyStillRequiresTheDeclaredSmartFlag() {
            var key = new KeyDefinition { allowEmpty = true, smart = true };
            Assert.Throws<FormatException>(() => MessageValidation.Validate(key, "", "en", false));
        }
        [Test] public void DisabledUnknownLanguageDoesNotPreventAuthoring() {
            var settings = MakeSettings("en", "zz");
            try {
                settings.languages[1].enabled = false;
                Assert.That(Editor.LocalizationValidation.DataErrors(settings).Any(error => error.Contains("Unsupported CLDR")), Is.False);
                settings.languages[1].enabled = true;
                Assert.That(Editor.LocalizationValidation.DataErrors(settings).Any(error => error.Contains("Unsupported CLDR")), Is.True);
            } finally { UnityEngine.Object.DestroyImmediate(settings); }
        }
        private static async Task<T> ThrowsExactlyAsync<T>(Func<Task> action) where T : Exception {
            try { await action(); }
            catch (Exception error) {
                Assert.That(error, Is.TypeOf<T>());
                return (T)error;
            }
            Assert.Fail("Expected " + typeof(T).FullName);
            return null;
        }
        private static LocalizationSettings MakeSettings(params string[] tags) {
            var settings = ScriptableObject.CreateInstance<LocalizationSettings>(); settings.languages.Clear();
            foreach (var tag in tags) settings.languages.Add(new LanguageDefinition { tag = tag, symbol = tag.Replace("-", ""), nativeName = tag });
            return settings;
        }
    }
}
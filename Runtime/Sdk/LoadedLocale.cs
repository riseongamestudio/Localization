using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.ResourceManagement.AsyncOperations;
using Backend = UnityEngine.Localization.Settings.LocalizationSettings;

namespace RiseOn.Localization {
    internal sealed class LoadedLocale : IDisposable {
        internal LanguageDefinition language;
        internal Locale locale;
        internal CldrProvider provider;
        internal AsyncOperationHandle<StringTable> texts;
        private AsyncOperationHandle<AssetTable> assetTable;
        internal readonly Dictionary<string, AsyncOperationHandle> assetHandles = new();
        internal readonly Dictionary<string, TMPro.TMP_FontAsset> presentationFonts = new();
        private string stringCollection, assetCollection;
        private LocalizedStringDatabase strings;
        private LocalizedAssetDatabase assets;
        private bool disposed;
        internal bool Valid => !disposed && texts.IsValid() && texts.Status is AsyncOperationStatus.Succeeded && texts.Result != null && (string.IsNullOrEmpty(assetCollection) || assetTable.IsValid()) && assetHandles.Values.All(h => h.IsValid() && h.Status is AsyncOperationStatus.Succeeded && h.Result is UnityEngine.Object value && value != null);
        internal static async Task<LoadedLocale> Load(LocalizationSettings settings, LanguageDefinition language) {
            var result = new LoadedLocale { language = language, stringCollection = settings.stringCollection, assetCollection = settings.assets.Count > 0 ? settings.assetCollection : null, provider = new CldrProvider(language.tag), strings = Backend.StringDatabase, assets = Backend.AssetDatabase };
            try {
                result.locale = Backend.AvailableLocales.GetLocale(language.tag) ?? throw new InvalidOperationException("Locale is missing from Unity AvailableLocales: " + language.tag);
                result.texts = Addressables.ResourceManager.Acquire(Backend.StringDatabase.GetTableAsync(new Guid(settings.stringCollection), result.locale));
                await result.texts.Task; LocalizationSdk.Require(result.texts);
                if (result.texts.Result == null || !string.Equals(result.texts.Result.LocaleIdentifier.Code, language.tag, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("The requested string table is missing or belongs to another locale.");
                foreach (var key in settings.keys) {
                    var entry = result.texts.Result.GetEntry(key.entry);
                    if (entry == null || (!key.allowEmpty && string.IsNullOrEmpty(entry.LocalizedValue))) throw new InvalidOperationException($"MissingTranslation: {key.path}, {language.tag}");
                }
                if (settings.assets.Count > 0) {
                    result.assetTable = Addressables.ResourceManager.Acquire(Backend.AssetDatabase.GetTableAsync(new Guid(settings.assetCollection), result.locale));
                    await result.assetTable.Task; LocalizationSdk.Require(result.assetTable);
                    foreach (var key in settings.assets) {
                        AsyncOperationHandle handle = key.kind switch {
                            LocalizedAssetKind.Sprite => Backend.AssetDatabase.GetLocalizedAssetAsync<Sprite>(new Guid(settings.assetCollection), key.entry, result.locale, FallbackBehavior.DontUseFallback),
                            LocalizedAssetKind.TmpFont => Backend.AssetDatabase.GetLocalizedAssetAsync<TMPro.TMP_FontAsset>(new Guid(settings.assetCollection), key.entry, result.locale, FallbackBehavior.DontUseFallback),
                            _ => Backend.AssetDatabase.GetLocalizedAssetAsync<Font>(new Guid(settings.assetCollection), key.entry, result.locale, FallbackBehavior.DontUseFallback)
                        };
                        Addressables.ResourceManager.Acquire(handle);
                        result.assetHandles.Add(key.id, handle);
                        await handle.Task; LocalizationSdk.Require(handle);
                        if (handle.Result == null) throw new InvalidOperationException($"Missing localized asset: {key.path}, {language.tag}");
                    }
                }
                await FontData.Prepare(language.tag);
                if (PresentationRequirements.Required(settings) != PresentationScripts.None) {
                    foreach (var key in settings.assets) {
                        if (key.kind != LocalizedAssetKind.TmpFont) continue;
                        var address = result.assetTable.Result.GetEntry(key.entry)?.Address;
                        var acquired = result.assetHandles[key.id].Result as TMPro.TMP_FontAsset;
                        result.presentationFonts.Add(key.id, FontData.PresentationFont(address, acquired));
                    }
                }
                await TextProcessing.Prepare(language.tag);
                return result;
            } catch { result.Dispose(); throw; }
        }
        public void Dispose() {
            if (disposed) return;
            disposed = true;
            foreach (var handle in assetHandles.Values) if (handle.IsValid()) Addressables.Release(handle);
            assetHandles.Clear();
            presentationFonts.Clear();
            if (texts.IsValid()) Addressables.Release(texts);
            if (assetTable.IsValid()) Addressables.Release(assetTable);
            if (locale != null && !string.IsNullOrEmpty(stringCollection)) strings.ReleaseTable(new Guid(stringCollection), locale);
            if (locale != null && !string.IsNullOrEmpty(assetCollection)) assets.ReleaseTable(new Guid(assetCollection), locale);
        }
    }
    internal sealed class AssetLease<T> : IDisposable where T : UnityEngine.Object {
        private AsyncOperationHandle handle;
        internal AssetLease(T value, AsyncOperationHandle handle, T presentationValue) { Value = value; this.handle = handle; PresentationValue = presentationValue; }
        internal T PresentationValue { get; }
        internal T Value { get; }
        public void Dispose() { if (handle.IsValid()) { Addressables.Release(handle); handle = default; } }
    }
}
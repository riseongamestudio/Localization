using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using RiseOn.Bootstrap;
using RiseOn.Core;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.ResourceManagement.AsyncOperations;
using Backend = UnityEngine.Localization.Settings.LocalizationSettings;

namespace RiseOn.Localization {
    public static class LocalizationSdk {
        public static LocalizationStep Boot { get; } = new();
        private static LocalizationSnapshot snapshot = new(LocalizationStatus.Uninitialized, 0, LocaleSelection.Auto, null, default, false, null);
        private static IReadOnlyList<SupportedLocale> supported = Array.Empty<SupportedLocale>();
        private static readonly List<Subscription> observers = new();
        private static readonly List<Result<LocaleCode>> failures = new();
        private static LocalizationSettings settings;
        private static LoadedLocale current;
        private static Backend backend;
        private static LocalizedStringDatabase strings;
        private static LocalizedAssetDatabase assets;
        private static bool changing, resumePending;
        private static Locale expectedBackendLocale;
        private static int epoch;
        private static int mainThread = Environment.CurrentManagedThreadId;
        internal const string PreferenceKey = "riseon.localization.selection";
        internal static Func<string[]> readPreferences = LocalePolicy.ReadPreferences;
        internal static Action<string> savePreference = value => { PlayerPrefs.SetString(PreferenceKey, value); PlayerPrefs.Save(); };
        /// <summary>Whether Boot loaded a language and the other members can be called.</summary>
        public static bool IsReady => snapshot.Status is LocalizationStatus.Ready;
        public static UniTask PreparePresentationAsync(CancellationToken token = default) { CheckThread(); return PresentationPreparation.Prepare(token).AsUniTask(); }
        public static TmpTextPresentation CreateTmpPresentation(TMPro.TMP_Text target) { CheckThread(); return new(target); }
        /// <summary>Bind an enabled raw display to its prepared root after Boot or PreparePresentationAsync. Dispose before releasing the owning asset bundle.</summary>
        public static TmpTextPresentation CreateTmpPresentation(TMPro.TMP_Text target, TmpPresentationRoot root) { CheckThread(); return new(target, root); }
        public static LocalizationSnapshot Snapshot { get { CheckThread(); return snapshot; } }
        public static IReadOnlyList<SupportedLocale> SupportedLocales { get { CheckThread(); return supported; } }
        public static string FormatNumber(decimal value, string format = "N0") {
            CheckThread();
            if (!Guard()) throw new InvalidOperationException("Localization Boot is not ready.", snapshot.LastFailure?.Error.Exception);
            return value.ToString(format, current.provider);
        }
        public static string FormatDate(DateTime value, string format = "d") {
            CheckThread();
            if (!Guard()) throw new InvalidOperationException("Localization Boot is not ready.", snapshot.LastFailure?.Error.Exception);
            return value.ToString(format, current.provider);
        }
        public static IDisposable Observe(Action<LocalizationSnapshot> observer) {
            CheckThread();
            if (observer == null) throw new ArgumentNullException(nameof(observer));
            var subscription = new Subscription(observer);
            observers.Add(subscription);
            subscription.Deliver(snapshot);
            return subscription;
        }
        public static LocalizedTextResult Text(TextKey key) { return Resolve(key, new Dictionary<string, object>()); }
        public static LocalizedTextResult Text<TArgs>(TextKey<TArgs> key, TArgs args) where TArgs : struct, ILocalizationArgs {
            CheckThread();
            var values = new Dictionary<string, object>(StringComparer.Ordinal);
            try { args.Write(values); }
            catch (Exception error) { return FailedText(key.Key, LocaleCode.InvalidArguments, error); }
            return Resolve(key.Key, values);
        }
        /// <summary>Waits for Boot, then switches the language; Value is the selection now in force.<br/>
        /// Canceling ends only this wait: a switch that started finishes.</summary>
        public static async UniTask<Result<LocaleSelection, LocaleCode>> SelectLocaleAsync(LocaleSelection selection, CancellationToken token = default) {
            CheckThread(); token.ThrowIfCancellationRequested();
            if (snapshot.Status is not (LocalizationStatus.Ready or LocalizationStatus.InvalidState)) {
                // Boot throws when it is not part of the running startup; that is reported like any boot that did not succeed.
                try { await Boot.WhenReady(token); } catch (InvalidOperationException) { }
            }
            if (!Guard()) return NotAvailable();
            if (changing) return Rejected(LocaleCode.Busy, "Another language switch is running. Await it first.");
            if (!selection.IsAuto && !settings.languages.Any(l => l.enabled && l.id == selection.identity)) return Rejected(LocaleCode.UnsupportedLocale, "Choose a language from SupportedLocales.");
            return await Switch(selection, true).AsUniTask().AttachExternalCancellation(token);

            static Result<LocaleSelection, LocaleCode> NotAvailable() {
                if (snapshot.Status is LocalizationStatus.InvalidState) return Failed(snapshot.LastFailure);
                if (!LocalizationSettings.Exists) return Rejected(LocaleCode.NotConfigured, "Create settings in Project Settings > RiseOn > Localization.");
                if (snapshot.Status is LocalizationStatus.Failed) return Failed(snapshot.LastFailure);
                return Rejected(LocaleCode.NotReady, "Localization Boot did not succeed.");
            }
        }
        private static Result<LocaleSelection, LocaleCode> Failed(Result<LocaleCode> failure) { return Result<LocaleSelection, LocaleCode>.Failure(failure.Code, failure.Error); }
        private static Result<LocaleSelection, LocaleCode> Rejected(LocaleCode code, string message) { return Result<LocaleSelection, LocaleCode>.Failure(code, new ResultError(nameof(SelectLocaleAsync), message)); }
        internal static LocalizedTextResult Resolve(TextKey key, Dictionary<string, object> values) {
            CheckThread();
            if (!Guard()) return FailedText(key, snapshot.Status is LocalizationStatus.InvalidState ? LocaleCode.InvalidState : LocaleCode.NotReady, snapshot.LastFailure?.Error.Exception ?? new InvalidOperationException("Localization Boot is not ready."));
            var definition = settings.keys.FirstOrDefault(k => k.id == key.id);
            if (definition == null) return FailedText(key, LocaleCode.UnknownKey, new KeyNotFoundException("Unknown text identity: " + key));
            try { MessageValidation.ValidateArguments(definition, values); }
            catch (Exception error) { return FailedText(key, LocaleCode.InvalidArguments, error); }
            var entry = current.texts.Result.GetEntry(definition.entry);
            if (entry == null || (!definition.allowEmpty && string.IsNullOrEmpty(entry.LocalizedValue))) return FailedText(key, LocaleCode.MissingTranslation, new KeyNotFoundException(definition.path + " has no translation."));
            try {
                var value = entry.IsSmart ? entry.GetLocalizedString(current.provider, new object[] { values }, null) : entry.LocalizedValue;
                if (!definition.allowEmpty && string.IsNullOrEmpty(value)) return FailedText(key, LocaleCode.MissingTranslation, new InvalidOperationException("Formatting produced an empty translation."));
                return new(value ?? "", key, current.language.tag, snapshot.Version, null);
            } catch (Exception error) { return FailedText(key, LocaleCode.FormatFailed, error); }
        }
        internal static AssetLease<T> Acquire<T>(string identity) where T : UnityEngine.Object {
            CheckThread();
            if (!Guard()) throw new InvalidOperationException("Localization state is unavailable.", snapshot.LastFailure?.Error.Exception);
            if (!current.assetHandles.TryGetValue(identity ?? "", out var handle)) throw new KeyNotFoundException("Unknown asset identity: " + identity);
            if (!handle.IsValid() || handle.Status is not AsyncOperationStatus.Succeeded || handle.Result is not T value) {
                Invalidate(new InvalidOperationException("Localized asset handle is invalid: " + identity));
                throw new InvalidOperationException("Localized asset handle is invalid: " + identity);
            }
            var presentation = current.presentationFonts.TryGetValue(identity, out var font) && font is T mapped ? mapped : value;
            Addressables.ResourceManager.Acquire(handle);
            return new AssetLease<T>(value, handle, presentation);
        }
        internal static IReadOnlyList<Result<LocaleCode>> Failures => failures.AsReadOnly();
        internal static void Report(Result<LocaleCode> error) {
            failures.Add(error);
            snapshot = new(snapshot.Status, snapshot.Version, snapshot.Selection, snapshot.Locale, snapshot.Reason, snapshot.IsSwitching, error);
            UnityEngine.Debug.LogError(error.Error.Exception == null ? error.ToString() : error + "\n" + error.Error.Exception);
        }
        internal static Result<LocaleCode> Error(LocaleCode code, string operation, Exception cause, string key = null, string locale = null) {
            var about = (key == null ? "" : "key=" + key + ", ") + "locale=" + (locale ?? current?.language.tag ?? "none");
            return Result<LocaleCode>.Failure(code, new ResultError(operation, about + ": " + (cause?.Message ?? code.ToString()), exception: cause));
        }
        internal static bool Guard() {
            if (snapshot.Status is not LocalizationStatus.Ready || current == null) return false;
            if (Backend.GetInstanceDontCreateDefault() != backend || backend.GetStringDatabase() != strings || backend.GetAssetDatabase() != assets || !current.Valid || (!changing && (!Backend.SelectedLocaleAsync.IsDone || Backend.SelectedLocaleAsync.Result != current.locale))) {
                Invalidate(new InvalidOperationException("Unity Localization state or an owned handle changed outside LocalizationSdk."));
                return false;
            }
            return true;
        }
        private static LocalizedTextResult FailedText(TextKey key, LocaleCode code, Exception cause) {
            var error = Error(code, "Text", cause, key.ToString());
            failures.Add(error);
            snapshot = new(snapshot.Status, snapshot.Version, snapshot.Selection, snapshot.Locale, snapshot.Reason, snapshot.IsSwitching, error);
            return new(null, key, snapshot.Locale, snapshot.Version, error);
        }
        private static void Invalidate(Exception error) {
            if (snapshot.Status is LocalizationStatus.InvalidState) return;
            Publish(LocalizationStatus.InvalidState, snapshot.Selection, snapshot.Locale, snapshot.Reason, Error(LocaleCode.InvalidState, "ExternalLocaleChange", error));
        }
        private static void LocaleChanged(Locale locale) {
            if (current != null && locale != (expectedBackendLocale != null ? expectedBackendLocale : current.locale)) Invalidate(new InvalidOperationException("SelectedLocale changed outside LocalizationSdk.SelectLocaleAsync."));
        }
        internal static async Task Initialize(CancellationToken token) {
            CheckThread();
            Reset(false);
            var session = epoch;
            Publish(LocalizationStatus.Initializing, LocaleSelection.Auto, null, default, null);
            changing = true;
            try {
                settings = LocalizationSettings.Load();
                if (string.IsNullOrEmpty(settings.appliedSchema) || settings.appliedSchema != AuthoringSchema.Encode(settings)) throw new InvalidOperationException("Localization settings need " + LocalizationApply.Label + ".");
                await PresentationPreparation.Prepare(token);
                backend = Backend.GetInstanceDontCreateDefault() ?? throw new InvalidOperationException("Create Unity Localization Settings.");
                strings = backend.GetStringDatabase(); assets = backend.GetAssetDatabase();
                if (backend.GetAvailableLocales() is IPreloadRequired preload) {
                    var handle = preload.PreloadOperation;
                    Addressables.ResourceManager.Acquire(handle);
                    try { await handle.Task; Require(handle); } finally { Addressables.Release(handle); }
                }
                token.ThrowIfCancellationRequested();
                var selection = ReadSelection(settings);
                string[] preferences;
                try { preferences = selection.IsAuto ? readPreferences() : Array.Empty<string>(); }
                catch (Exception cause) { throw new NativeLocaleException("Could not read the native language authority.", cause); }
                (LanguageDefinition Language, LocaleSelectionReason Reason) resolved;
                try { resolved = LocalePolicy.Resolve(settings, selection, preferences); }
                catch (FormatException cause) when (selection.IsAuto) { throw new NativeLocaleException("The native language authority returned a malformed tag.", cause); }
                var loaded = await LoadedLocale.Load(settings, resolved.Language);
                if (session != epoch) { loaded.Dispose(); throw new OperationCanceledException("Localization Boot was superseded."); }
                current = loaded;
                token.ThrowIfCancellationRequested();
                await SetBackend(current.locale);
                if (session != epoch) throw new OperationCanceledException("Localization Boot was superseded.");
                Backend.SelectedLocaleChanged += LocaleChanged;
                supported = Array.AsReadOnly(settings.languages.Where(l => l.enabled).Select(l => new SupportedLocale(l)).ToArray());
                changing = false;
                Publish(LocalizationStatus.Ready, selection, current.language.tag, resolved.Reason, null);
                var host = new GameObject("RiseOn Localization").AddComponent<LocalizationHost>();
                UnityEngine.Object.DontDestroyOnLoad(host.gameObject);
            } catch (Exception exception) {
                if (session != epoch) throw;
                current?.Dispose(); current = null; changing = false;
                var code = exception is SelectionStorageException ? LocaleCode.StorageFailed : exception is NativeLocaleException ? LocaleCode.NativeReadFailed : LocaleCode.LoadFailed;
                Publish(LocalizationStatus.Failed, snapshot.Selection, null, default, Error(code, "Boot", exception));
                throw;
            }

            static LocaleSelection ReadSelection(LocalizationSettings settings) {
                try {
                    if (!PlayerPrefs.HasKey(PreferenceKey)) return LocaleSelection.Auto;
                    var value = PlayerPrefs.GetString(PreferenceKey);
                    if (value is "Auto") return LocaleSelection.Auto;
                    if (!value.StartsWith("Explicit:", StringComparison.Ordinal)) throw new FormatException("Unknown localization preference schema.");
                    var tag = LocalePolicy.Normalize(value.Substring(9));
                    return new(false, settings.languages.FirstOrDefault(l => string.Equals(l.tag, tag, StringComparison.OrdinalIgnoreCase))?.id, tag);
                } catch (Exception error) { throw new SelectionStorageException("Invalid saved language selection. Reset the preference explicitly.", error); }
            }
        }
        private static async Task SetBackend(Locale locale) {
            expectedBackendLocale = locale;
            try {
                Backend.SelectedLocale = locale;
                var handle = Addressables.ResourceManager.Acquire(Backend.InitializationOperation);
                try { await handle.Task; Require(handle); }
                finally { Addressables.Release(handle); }
                if (Backend.SelectedLocaleAsync.Result != locale) throw new InvalidOperationException("SelectedLocale changed while the requested locale was initializing.");
            } finally { expectedBackendLocale = null; }
        }
        private static async Task<Result<LocaleSelection, LocaleCode>> Switch(LocaleSelection selection, bool persist) {
            var session = epoch;
            changing = true;
            snapshot = new(snapshot.Status, snapshot.Version, snapshot.Selection, snapshot.Locale, snapshot.Reason, true, snapshot.LastFailure);
            LoadedLocale candidate = null;
            var previous = current;
            var oldPreference = PlayerPrefs.HasKey(PreferenceKey) ? PlayerPrefs.GetString(PreferenceKey) : null;
            var persistenceAttempted = false;
            try {
                string[] preferences;
                try { preferences = selection.IsAuto ? readPreferences() : Array.Empty<string>(); }
                catch (Exception error) { throw new NativeLocaleException("Could not read the native language authority.", error); }
                (LanguageDefinition Language, LocaleSelectionReason Reason) resolved;
                try { resolved = LocalePolicy.Resolve(settings, selection, preferences); }
                catch (FormatException cause) when (selection.IsAuto) { throw new NativeLocaleException("The native language authority returned a malformed tag.", cause); }
                var requested = selection.IsAuto ? LocaleSelection.Auto : new LocaleSelection(false, selection.identity, settings.languages.Single(l => l.id == selection.identity).tag);
                if (previous.language.id == resolved.Language.id && snapshot.Selection.IsAuto == requested.IsAuto && snapshot.Selection.identity == requested.identity) return Result<LocaleSelection, LocaleCode>.Success(requested, LocaleCode.Unchanged);
                if (previous.language.id != resolved.Language.id) candidate = await LoadedLocale.Load(settings, resolved.Language);
                if (session != epoch) throw new OperationCanceledException("Localization switch was superseded.");
                if (snapshot.Status is LocalizationStatus.InvalidState) return Failed(snapshot.LastFailure);
                if (candidate != null) await SetBackend(candidate.locale);
                if (session != epoch) throw new OperationCanceledException("Localization switch was superseded.");
                if (snapshot.Status is LocalizationStatus.InvalidState) return Failed(snapshot.LastFailure);
                if (persist) {
                    persistenceAttempted = true;
                    try { savePreference(requested.IsAuto ? "Auto" : "Explicit:" + requested.tag); }
                    catch (Exception error) { throw new SelectionStorageException("Could not save the language selection.", error); }
                }
                if (candidate != null) current = candidate;
#if UNITY_EDITOR || DEBUG_TOOLS
                LocalizedTextBinding.preview = null;
#endif
                Publish(LocalizationStatus.Ready, requested, current.language.tag, resolved.Reason, null);
                if (candidate != null) { candidate = null; previous.Dispose(); }
                return Result<LocaleSelection, LocaleCode>.Success(requested, LocaleCode.Changed);
            } catch (Exception cause) {
                if (session != epoch) return Failed(Error(LocaleCode.InvalidState, "Superseded switch", cause));
                if (snapshot.Status is LocalizationStatus.InvalidState) return Failed(snapshot.LastFailure);
                var code = cause is SelectionStorageException ? LocaleCode.StorageFailed : cause is NativeLocaleException ? LocaleCode.NativeReadFailed : LocaleCode.LoadFailed;
                var error = Error(code, nameof(SelectLocaleAsync), cause);
                try {
                    if (Backend.SelectedLocaleAsync.Result != previous.locale) await SetBackend(previous.locale);
                    if (persistenceAttempted) {
                        if (oldPreference == null) { PlayerPrefs.DeleteKey(PreferenceKey); PlayerPrefs.Save(); }
                        else savePreference(oldPreference);
                    }
                    current = previous;
                    snapshot = new(snapshot.Status, snapshot.Version, snapshot.Selection, snapshot.Locale, snapshot.Reason, false, error);
                    failures.Add(error);
                } catch (Exception restore) {
                    Invalidate(new AggregateException("Language switch and restore failed.", cause, restore));
                    return Failed(snapshot.LastFailure);
                }
                return Failed(error);
            } finally {
                candidate?.Dispose();
                if (session == epoch) {
                    changing = false;
                    snapshot = new(snapshot.Status, snapshot.Version, snapshot.Selection, snapshot.Locale, snapshot.Reason, false, snapshot.LastFailure);
                    if (resumePending) { resumePending = false; Resume(); }
                }
            }
        }
        internal static async void Resume() {
            if (changing) { resumePending = true; return; }
            if (snapshot.Status is not LocalizationStatus.Ready || !snapshot.Selection.IsAuto || !Guard()) return;
            await Switch(LocaleSelection.Auto, false);
        }
        private static void Publish(LocalizationStatus status, LocaleSelection selection, string locale, LocaleSelectionReason reason, Result<LocaleCode> error) {
            snapshot = new(status, snapshot.Version + 1, selection, locale, reason, false, error);
            if (error != null) failures.Add(error);
            var published = snapshot;
            foreach (var subscription in observers.ToArray()) subscription.Deliver(published);
        }
        internal static void CheckThread() { if (Environment.CurrentManagedThreadId != mainThread) throw new InvalidOperationException("LocalizationSdk requires the Unity main thread."); }
        internal static void Require(AsyncOperationHandle handle) {
            if (!handle.IsValid() || handle.Status is not AsyncOperationStatus.Succeeded) throw handle.IsValid() ? handle.OperationException ?? new InvalidOperationException("Localization operation failed.") : new InvalidOperationException("Localization operation handle is invalid.");
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void ResetStatics() { Reset(true); }
        internal static void Reset(bool clearObservers) {
            epoch++;
            mainThread = Environment.CurrentManagedThreadId;
            if (clearObservers) { TmpTextPresentation.Reset(); PresentationPreparation.Reset(); }
            if (backend != null) Backend.SelectedLocaleChanged -= LocaleChanged;
            current?.Dispose(); current = null; supported = Array.Empty<SupportedLocale>(); changing = false; resumePending = false;
            foreach (var host in UnityEngine.Object.FindObjectsByType<LocalizationHost>(FindObjectsInactive.Include, FindObjectsSortMode.None)) UnityEngine.Object.DestroyImmediate(host.gameObject);
            if (clearObservers) { observers.Clear(); failures.Clear(); readPreferences = LocalePolicy.ReadPreferences; savePreference = value => { PlayerPrefs.SetString(PreferenceKey, value); PlayerPrefs.Save(); }; }
#if UNITY_EDITOR || DEBUG_TOOLS
            LocalizedTextBinding.preview = null;
#endif
            settings = null; backend = null; strings = null; assets = null; expectedBackendLocale = null;
            snapshot = new(LocalizationStatus.Uninitialized, clearObservers ? 0 : snapshot.Version, LocaleSelection.Auto, null, default, false, null);
        }
        private sealed class Subscription : IDisposable {
            private Action<LocalizationSnapshot> observer;
            private long delivered = -1;
            internal Subscription(Action<LocalizationSnapshot> observer) { this.observer = observer; }
            internal void Deliver(LocalizationSnapshot value) {
                if (observer == null || delivered >= value.Version) return;
                delivered = value.Version;
                try { observer(value); }
                catch (Exception error) { Report(Error(LocaleCode.InvalidState, "Observer", error)); }
            }
            public void Dispose() { observers.Remove(this); observer = null; }
        }
        private sealed class SelectionStorageException : Exception { internal SelectionStorageException(string message, Exception cause) : base(message, cause) { } }
        private sealed class NativeLocaleException : Exception { internal NativeLocaleException(string message, Exception cause) : base(message, cause) { } }
    }
    internal enum LocalizationStage { Initialize }
    public class LocalizationStep : BootStep {
        public override BootStepSettings CreateDefaults() {
            var result = new BootStepSettings();
            result.Stages.Add(new("Initialize", "Preparing language"));
            return result;
        }
        public override bool CanRetry => true;
        public override void Declare(BootDeclaration declaration) {
            declaration.Stages<LocalizationStage>();
            declaration.Requires(AddressablesSdk.Boot);
        }
        public override async UniTask<BootResult> ExecuteAsync(BootContext context, CancellationToken token) {
            context.Begin(LocalizationStage.Initialize);
            if (!LocalizationSettings.Exists) {
                const string problem = "Localization is not configured. Create settings in Project Settings > RiseOn > Localization.";
                if (!Application.isEditor) UnityEngine.Debug.LogError(problem);
                return BootResult.NotApplicable(problem, postcondition: true);
            }
            try { await LocalizationSdk.Initialize(token); return BootResult.Succeeded(); }
            catch (OperationCanceledException) { return BootResult.Canceled("Localization startup was canceled."); }
            catch (Exception cause) { return BootResult.Failed(new BootFailure("Localization", LocalizationSdk.Snapshot.LastFailure.Code.ToString(), "Initialize", "Language unavailable", cause.Message, new[] { BootAction.Retry }, exception: cause)); }
        }
        public override UniTask<BootResult> RecoverAsync(BootAction action, BootContext context, CancellationToken token) { return ExecuteAsync(context, token); }
    }
    internal sealed class LocalizationHost : MonoBehaviour {
        private void OnApplicationPause(bool paused) { if (!paused) LocalizationSdk.Resume(); }
    }
}
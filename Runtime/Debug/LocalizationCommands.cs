using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using RiseOn.Debug;
using UnityEngine;
using UnityEngine.Localization.Pseudo;
using UnityEngine.UIElements;

namespace RiseOn.Localization.Debug {
    internal static partial class LocalizationCommands {
        [DebugElement("Localization state")]
        private static VisualElement State() {
            var label = new Label(); IDisposable subscription = null;
            label.RegisterCallback<AttachToPanelEvent>(_ => subscription = LocalizationSdk.Observe(state => label.text = $"{state.Status}, version {state.Version}\nRequested: {state.Selection}\nResolved: {state.Locale} ({state.Reason})\nSwitching: {state.IsSwitching}\n{state.LastError}"));
            label.RegisterCallback<DetachFromPanelEvent>(_ => { subscription?.Dispose(); subscription = null; });
            return label;
        }
        [DebugAction("Select localization language")]
        private static async Task<DebugResult> Select([DebugParameter(Choices = nameof(LanguageChoices))] string language) {
            var selection = language is "Auto" ? LocaleSelection.Auto : LocaleSelection.Explicit(new LocaleKey(language));
            var result = await LocalizationSdk.SelectLocaleAsync(selection);
            return result.Outcome is LocaleSelectionOutcome.Changed or LocaleSelectionOutcome.Unchanged ? DebugResult.Success(result.Outcome.ToString()) : DebugResult.Failed(result.Error?.ToString() ?? result.Outcome.ToString());
        }
        private static IReadOnlyList<DebugChoice<string>> LanguageChoices() { return new[] { new DebugChoice<string>("Auto", "Auto") }.Concat(LocalizationSdk.SupportedLocales.Select(l => new DebugChoice<string>(l.NativeName, l.Key.id))).ToArray(); }
        private static PseudoLocale pseudoLocale;
        [DebugAction("Preview pseudo localization")]
        private static void Pseudo() {
            if (pseudoLocale != null) UnityEngine.Object.Destroy(pseudoLocale);
            pseudoLocale = PseudoLocale.CreatePseudoLocale();
            LocalizedTextBinding.preview = value => pseudoLocale.GetPseudoString(value);
            LocalizedTextBinding.RefreshPreview();
        }
        [DebugAction("Reset localization preview")]
        private static void ResetPreview() { if (pseudoLocale != null) UnityEngine.Object.Destroy(pseudoLocale); pseudoLocale = null; LocalizedTextBinding.preview = null; LocalizedTextBinding.RefreshPreview(); }
        [DebugAction("Resolve localization sample")]
        private static DebugResult Resolve([DebugParameter(Choices = nameof(KeyChoices))] string identity) {
            var settings = LocalizationSettings.Load();
            var key = settings.keys.Single(k => k.id == identity);
            var result = LocalizationSdk.Resolve(new TextKey(identity), MessageValidation.Samples(key));
            return result.Success ? DebugResult.Success($"{result.Value}\n{result.Locale}, version {result.Version}") : DebugResult.Failed(result.Error.ToString());
        }
        private static IReadOnlyList<DebugChoice<string>> KeyChoices() { return LocalizationSettings.Load().keys.Select(k => new DebugChoice<string>(k.path, k.id)).ToArray(); }
        [DebugAction("Show localization failures")]
        private static DebugResult Failures() { return DebugResult.Success(string.Join("\n", LocalizationSdk.Failures.Select(f => f.ToString()))); }
        [DebugAction("Reset saved language", Confirmation = "Delete the saved language selection? Retry Localization Boot or restart after a failed Boot.")]
        private static DebugResult ResetSelection() { PlayerPrefs.DeleteKey(LocalizationSdk.PreferenceKey); PlayerPrefs.Save(); return DebugResult.Success("Saved selection removed. Retry Localization Boot or restart."); }
    }
}
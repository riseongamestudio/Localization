using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace RiseOn.Localization {
    internal static class LocalePolicy {
        internal static string Normalize(string tag) {
            if (string.IsNullOrWhiteSpace(tag) || !Regex.IsMatch(tag, "^[A-Za-z]{2,3}(-[A-Za-z0-9]{2,8})*$")) throw new FormatException("Malformed BCP 47 language tag: " + tag);
            var parts = tag.Split('-');
            parts[0] = parts[0].ToLowerInvariant() switch { "iw" => "he", "in" => "id", "ji" => "yi", var value => value };
            for (var i = 1; i < parts.Length; i++) parts[i] = parts[i].Length is 4 ? char.ToUpperInvariant(parts[i][0]) + parts[i].Substring(1).ToLowerInvariant() : parts[i].ToUpperInvariant();
            return string.Join("-", parts);
        }
        internal static (LanguageDefinition Language, LocaleSelectionReason Reason) Resolve(LocalizationSettings settings, LocaleSelection selection, IEnumerable<string> preferences) {
            var enabled = settings.languages.Where(l => l.enabled).ToArray();
            var source = enabled.Single(l => string.Equals(l.tag, settings.source, StringComparison.OrdinalIgnoreCase));
            if (!selection.IsAuto) {
                var found = enabled.FirstOrDefault(l => l.id == selection.identity || string.Equals(l.tag, selection.tag, StringComparison.OrdinalIgnoreCase));
                return found != null ? (found, LocaleSelectionReason.Explicit) : (source, LocaleSelectionReason.SelectionUnavailable);
            }
            foreach (var preference in preferences) {
                var tag = Normalize(preference);
                var exact = enabled.FirstOrDefault(l => string.Equals(l.tag, tag, StringComparison.OrdinalIgnoreCase));
                if (exact != null) return (exact, LocaleSelectionReason.Exact);
                tag = tag switch { "zh-TW" or "zh-HK" or "zh-MO" => "zh-Hant", "zh-CN" or "zh-SG" => "zh-Hans", _ => tag };
                while (true) {
                    var parent = enabled.FirstOrDefault(l => string.Equals(l.tag, tag, StringComparison.OrdinalIgnoreCase));
                    if (parent != null) return (parent, LocaleSelectionReason.Parent);
                    var separator = tag.LastIndexOf('-');
                    if (separator < 0) break;
                    if (tag.StartsWith("zh-Hant", StringComparison.OrdinalIgnoreCase) || tag.StartsWith("zh-Hans", StringComparison.OrdinalIgnoreCase)) {
                        if (tag.Count(c => c is '-') is 1) break;
                    }
                    tag = tag.Substring(0, separator);
                }
            }
            return (source, LocaleSelectionReason.SourceDefault);
        }
        internal static string[] ReadPreferences() {
            if (Application.platform is RuntimePlatform.Android) return AndroidPreferences();
            if (Application.platform is RuntimePlatform.IPhonePlayer) return IOSPreferences();
            var culture = CultureInfo.CurrentUICulture.Name;
            if (string.IsNullOrEmpty(culture)) throw new InvalidOperationException("The system UI culture is unavailable.");
            return new[] { Normalize(culture) };
        }
        private static string[] AndroidPreferences() {
#if UNITY_ANDROID
            if (Application.platform is RuntimePlatform.Android) {
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            using var version = new AndroidJavaClass("android.os.Build$VERSION");
            var sdk = version.GetStatic<int>("SDK_INT");
            if (sdk >= 33) {
                using var manager = activity.Call<AndroidJavaObject>("getSystemService", "locale");
                using var app = manager.Call<AndroidJavaObject>("getApplicationLocales");
                var tags = app.Call<string>("toLanguageTags");
                if (!string.IsNullOrEmpty(tags)) return tags.Split(',').Select(Normalize).ToArray();
            }
            using var resources = new AndroidJavaClass("android.content.res.Resources");
            using var system = resources.CallStatic<AndroidJavaObject>("getSystem");
            using var config = system.Call<AndroidJavaObject>("getConfiguration");
            if (sdk >= 24) {
                using var locales = config.Call<AndroidJavaObject>("getLocales");
                var tags = locales.Call<string>("toLanguageTags");
                if (string.IsNullOrEmpty(tags)) throw new InvalidOperationException("Android returned an empty system locale list.");
                return tags.Split(',').Select(Normalize).ToArray();
            }
            using var locale = config.Get<AndroidJavaObject>("locale");
            return new[] { Normalize(locale.Call<string>("toLanguageTag")) };
            }
#endif
            throw new PlatformNotSupportedException("Android JNI is unavailable in this build.");
        }
        private static string[] IOSPreferences() {
#if UNITY_IOS && !UNITY_EDITOR
            if (Application.platform is RuntimePlatform.IPhonePlayer) {
            var pointer = RiseOnLocalizationPreferences();
            if (pointer == IntPtr.Zero) throw new InvalidOperationException("iOS returned no preferred localizations.");
            return System.Runtime.InteropServices.Marshal.PtrToStringAnsi(pointer).Split(',').Select(Normalize).ToArray();
            }
#endif
            throw new PlatformNotSupportedException("iOS locale reader is unavailable in this build.");
        }
#if UNITY_IOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")]
        private static extern IntPtr RiseOnLocalizationPreferences();
#endif
    }
}
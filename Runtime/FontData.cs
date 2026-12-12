using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Security.Cryptography;
using UnityEngine;
using TMPro;

namespace RiseOn.Localization {
    internal sealed class FontData : ScriptableObject {
        [Serializable] internal sealed class Entry {
            [SerializeField] internal TMP_FontAsset asset;
            [SerializeField] internal Font source;
            [SerializeField] internal Font glyphSource;
            [SerializeField] internal Font upperGlyphSource;
            [SerializeField] internal byte[] bytes;
        }
        [SerializeField] internal List<Entry> entries = new();
        [SerializeField] internal string declaration, fingerprint, graph, thaiSource, thaiDictionary;
        internal static string Declaration => loaded != null ? loaded.declaration : null;
        internal static string Fingerprint => loaded != null ? loaded.fingerprint : null;
        internal static string DictionaryFingerprint => loaded != null ? loaded.thaiDictionary : null;
        internal static string ContentFingerprint(byte[] bytes) {
            using var hash = SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "");
        }
        private static FontData loaded;
        private static int generation;
        internal static void Reset() { generation++; loaded = null; registered.Clear(); }
        internal static readonly Dictionary<TMP_FontAsset, Entry> registered = new();
        internal static async Task Prepare(string locale) {
            if (loaded != null || !LocaleDirection.IsRightToLeft(locale) && LocaleDirection.Language(locale) is not "th") return;
            if (Application.platform is not (RuntimePlatform.WindowsEditor or RuntimePlatform.OSXEditor or RuntimePlatform.LinuxEditor or RuntimePlatform.WindowsPlayer or RuntimePlatform.OSXPlayer or RuntimePlatform.LinuxPlayer or RuntimePlatform.Android or RuntimePlatform.IPhonePlayer))
                throw new PlatformNotSupportedException("OpenType localization shaping is unsupported on " + Application.platform + ". Use a supported desktop, Android, or iOS target.");
            var epoch = generation;
            var request = Resources.LoadAsync<FontData>("LocalizationFontData");
            if (!request.isDone) {
                var completion = new TaskCompletionSource<bool>(); request.completed += _ => completion.TrySetResult(true); await completion.Task;
            }
            if (epoch != generation) throw new OperationCanceledException("Presentation font loading was superseded.");
            loaded = request.asset as FontData ?? throw new InvalidOperationException("Missing OpenType font data. Run " + LocalizationApply.Label + " before building.");
            foreach (var item in loaded.entries) if (item.asset != null) registered[item.asset] = item;
        }
        internal static Entry Get(TMP_FontAsset font) {
            if (registered.TryGetValue(font, out var entry)) return entry;
            throw new InvalidOperationException("Missing shaping data for TMP font " + font.name + ". Run " + LocalizationApply.Label + " to prepare OpenType font data before building.");
        }
    }
}
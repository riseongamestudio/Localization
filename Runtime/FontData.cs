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
        [Serializable] internal sealed class Mapping {
            [SerializeField] internal string address;
            [SerializeField] internal long localId;
            [SerializeField] internal TMP_FontAsset asset;
        }
        [SerializeField] internal List<Mapping> mappings = new();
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
        // Reset is an instance Unity message on ScriptableObject, including CreateInstance in the Editor.
        internal static void ResetCache() { generation++; loaded = null; registered.Clear(); }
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
        // Asset bundles can instantiate another copy of the same TMP root and its fallback graph.
        // Select the entire prepared graph by the table's exact address, never by a font name.
        internal static TMP_FontAsset PresentationFont(string address, TMP_FontAsset acquired, long? requiredLocalId = null) {
            if (loaded == null) throw new InvalidOperationException("Prepare presentation before loading mapped fonts.");
            return loaded.Resolve(address, acquired, requiredLocalId);
        }
        internal TMP_FontAsset Resolve(string address, TMP_FontAsset acquired, long? requiredLocalId = null) {
            if (mappings == null || string.IsNullOrEmpty(address) || acquired == null) throw new InvalidOperationException("Missing localized TMP font or address.");
            TMP_FontAsset root = null;
            foreach (var row in mappings) {
                if (row.address != address) continue;
                if (root != null || row.asset == null || row.localId == 0 || (requiredLocalId.HasValue && row.localId != requiredLocalId.Value) || !registered.ContainsKey(row.asset))
                    throw new InvalidOperationException("Invalid prepared TMP mapping for " + address + ". Run " + LocalizationApply.Label + ".");
                root = row.asset;
            }
            if (root == null || (acquired != root && registered.ContainsKey(acquired)))
                throw new InvalidOperationException("Missing or conflicting prepared TMP mapping for " + address + ". Run " + LocalizationApply.Label + ".");
            return root;
        }
        internal static Entry Get(TMP_FontAsset font) {
            if (registered.TryGetValue(font, out var entry)) return entry;
            throw new InvalidOperationException("Missing shaping data for TMP font " + font.name + ". Run " + LocalizationApply.Label + " to prepare OpenType font data before building.");
        }
    }
}
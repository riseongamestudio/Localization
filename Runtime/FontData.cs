using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Security.Cryptography;
using UnityEngine;
using TMPro;

namespace RiseOn.Localization {
    internal sealed class FontData : ScriptableObject {
        internal const int PayloadFormatVersion = 2;
        [Serializable] internal sealed class Payload {
            [SerializeField] internal string identity;
            [SerializeField] internal byte[] bytes;
        }
        [Serializable] internal sealed class Entry {
            [SerializeField] internal TMP_FontAsset asset;
            [SerializeField] internal Font source;
            [SerializeField] internal Font glyphSource;
            [SerializeField] internal Font upperGlyphSource;
            [SerializeField] internal int payloadIndex = -1;
            // Runtime/test-only view of the selected payload. It is deliberately
            // not serialized; the payload table is the single persisted byte store.
            [NonSerialized] internal byte[] bytes;
        }
        [Serializable] internal sealed class Mapping {
            [SerializeField] internal string address;
            [SerializeField] internal long localId;
            [SerializeField] internal TMP_FontAsset asset;
        }
        [SerializeField] internal List<Mapping> mappings = new();
        [SerializeField] internal List<Entry> entries = new();
        [SerializeField] internal List<Payload> payloads = new();
        [SerializeField] internal int payloadVersion;
        [SerializeField] internal string declaration, fingerprint, graph, thaiSource, thaiDictionary;
        internal static string Declaration => loaded != null ? loaded.declaration : null;
        internal static string Fingerprint => loaded != null ? loaded.fingerprint : null;
        internal static string DictionaryFingerprint => loaded != null ? loaded.thaiDictionary : null;
        internal static string ContentFingerprint(byte[] bytes) {
            using var hash = SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "");
        }
        internal void ValidatePayloadFormat() {
            if (payloadVersion != PayloadFormatVersion || payloads == null)
                throw new InvalidOperationException("OpenType font data uses an unsupported payload format. Run " + LocalizationApply.Label + ".");
        }
        internal void BindPayloads() {
            ValidatePayloadFormat();
            // Validate the complete table before publishing any runtime views.
            // A failed preparation must be retryable and must not leave half-bound entries.
            foreach (var item in entries) {
                if (item == null || item.payloadIndex < -1 || item.payloadIndex >= payloads.Count ||
                    item.payloadIndex >= 0 && payloads[item.payloadIndex]?.bytes == null)
                    throw new InvalidOperationException("OpenType font data has an invalid payload entry. Run " + LocalizationApply.Label + ".");
            }
            foreach (var item in entries) item.bytes = item.payloadIndex == -1 ? null : payloads[item.payloadIndex].bytes;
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
            var candidate = request.asset as FontData ?? throw new InvalidOperationException("Missing OpenType font data. Run " + LocalizationApply.Label + " before building.");
            candidate.BindPayloads();
            foreach (var item in candidate.entries) if (item.asset != null) registered[item.asset] = item;
            loaded = candidate;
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
        // Only a prepared identity-only entry may opt into native continuation.
        // A missing shaping graph must retain the explicit Get failure.
        internal static bool IsNativeOnly(TMP_FontAsset font) => registered.TryGetValue(font, out var entry) && entry.payloadIndex == -1 && entry.bytes == null;
        internal static Entry Get(TMP_FontAsset font) {
            if (registered.TryGetValue(font, out var entry) && entry.bytes != null) return entry;
            throw new InvalidOperationException("Missing shaping data for TMP font " + font.name + ". Run " + LocalizationApply.Label + " to prepare OpenType font data before building.");
        }
    }
}
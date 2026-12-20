using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.ResourceManagement.ResourceProviders;

namespace RiseOn.Localization.LocalOwnership.Editor {
    // Order is an output of the complete stock build, not of player object metadata.
    // List.Sort on equal InternalIds is unstable. Capture after that sort and restore
    // immediately before serialization, after the owner's independent sort has run.
    [Serializable]
    internal sealed class LocalOwnerCatalogOrder {
        public int version = 1;
        public string stamp;
        public Row[] rows;
        [Serializable]
        internal sealed class Row {
            public string signature;
            public bool bundle;
        }
        private static string Signature(ContentCatalogDataEntry entry) {
            if (entry == null || entry.ResourceType == null || entry.Keys == null || entry.Keys.Count == 0 ||
                entry.Keys.Any(k => k is not string key || string.IsNullOrEmpty(key)) || entry.Keys.Distinct().Count() != entry.Keys.Count)
                throw new InvalidOperationException("Require unique string stock catalog keys and a resource type.");
            var text = new StringBuilder();
            void Part(string value) => text.Append(value.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(value);
            Part(entry.ResourceType.AssemblyQualifiedName);
            Part((string)entry.Keys[0]);
            foreach (var key in entry.Keys.Cast<string>().OrderBy(k => k, StringComparer.Ordinal))
                Part(key);
            return text.ToString();
        }
        internal static LocalOwnerCatalogOrder Capture(IList<ContentCatalogDataEntry> sortedStock, string stamp) {
            if (sortedStock == null || sortedStock.Count == 0 || string.IsNullOrEmpty(stamp))
                throw new InvalidOperationException("Missing complete stock catalog or graph stamp.");
            var rows = sortedStock.Select(e => new Row { signature = Signature(e), bundle = e.ResourceType == typeof(IAssetBundleResource) }).ToArray();
            if (rows.Select(r => r.signature).Distinct(StringComparer.Ordinal).Count() != rows.Length)
                throw new InvalidOperationException("Ambiguous stock catalog signature; keep the stock builder.");
            return new LocalOwnerCatalogOrder { stamp = stamp, rows = rows };
        }
        internal List<ContentCatalogDataEntry> Restore(IList<ContentCatalogDataEntry> optimized, string expectedStamp) {
            if (version != 1 || string.IsNullOrEmpty(expectedStamp) || stamp != expectedStamp || rows == null || rows.Length == 0 ||
                rows.Any(r => r == null || string.IsNullOrEmpty(r.signature)) || rows.Select(r => r.signature).Distinct(StringComparer.Ordinal).Count() != rows.Length)
                throw new InvalidOperationException("Stock catalog order is missing, ambiguous or stale. Capture a stock build for this exact graph and target.");
            if (optimized == null)
                throw new ArgumentNullException(nameof(optimized));
            var remaining = new Dictionary<string, ContentCatalogDataEntry>(StringComparer.Ordinal);
            foreach (var entry in optimized)
                if (!remaining.TryAdd(Signature(entry), entry))
                    throw new InvalidOperationException("Ambiguous optimized catalog signature.");
            var ordered = new List<ContentCatalogDataEntry>();
            foreach (var row in rows) {
                if (remaining.TryGetValue(row.signature, out var entry)) {
                    if (row.bundle != (entry.ResourceType == typeof(IAssetBundleResource)))
                        throw new InvalidOperationException("Catalog bundle type changed.");
                    remaining.Remove(row.signature);
                    ordered.Add(entry);
                } else if (!row.bundle)
                    throw new InvalidOperationException("Optimized catalog lost a stock asset location.");
            }
            // Newly named exact subassets have disjoint keys, so cannot perturb any
            // stock key's list or first result. New bundle IDs are internal build keys.
            var stockKeys = new HashSet<object>(ordered.SelectMany(e => e.Keys));
            foreach (var entry in remaining.Values) {
                if (entry.Keys.Any(stockKeys.Contains))
                    throw new InvalidOperationException("Additional catalog entry changes a stock key's multiplicity.");
                if (entry.ResourceType != typeof(IAssetBundleResource) &&
                    (!LocalOwnerRoute.TryMatch(entry.Data as string, entry.InternalId, out _) || entry.Provider != typeof(LocalOwnerProvider).FullName))
                    throw new InvalidOperationException("Additional asset is not an exact named owner route.");
                ordered.Add(entry);
            }
            return ordered;
        }
    }
}
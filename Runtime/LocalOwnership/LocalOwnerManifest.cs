using System;
using System.Collections.Generic;
using System.Linq;

namespace RiseOn.Localization.LocalOwnership {
    // Metadata only. In particular the index must never serialize Unity Object references.
    internal sealed class LocalOwnerManifest {
        internal sealed class Row {
            internal string Guid = null, Resource = null, Address = null;
            internal long LocalId = 0;
            internal string[] Labels = Array.Empty<string>();
            internal string Identity => Guid + ":" + LocalId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        private readonly Dictionary<string, string> identities = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string[]> keys = new(StringComparer.Ordinal);
        internal LocalOwnerManifest(IEnumerable<Row> rows) {
            if (rows == null)
                throw new ArgumentNullException(nameof(rows));
            var grouped = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
            var resources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var unique = rows.ToArray();
            foreach (var row in unique) {
                if (row == null || !System.Guid.TryParseExact(row.Guid, "N", out _) || row.Guid != row.Guid.ToLowerInvariant() || row.LocalId == 0 ||
                    string.IsNullOrEmpty(row.Resource) || !row.Resource.StartsWith("RiseOnLocalization/Owners/", StringComparison.Ordinal) ||
                    row.Resource.Contains("..") || row.Resource.Contains('\\') || row.Resource.Contains(':') ||
                    row.Resource.EndsWith("/", StringComparison.Ordinal) || string.IsNullOrEmpty(row.Address) || row.Labels == null)
                    throw new InvalidOperationException("Invalid persistent local owner declaration.");
                if (!identities.TryAdd(row.Identity, row.Resource) || !resources.Add(row.Resource))
                    throw new InvalidOperationException("Duplicate identity or holder resource path.");
            }
            // Multiple entries may intentionally share an address/label (LoadAssets).
            // Alias conflicts are represented, never silently overwritten.
            foreach (var row in unique) {
                Add(row.Identity, row.Identity);
                Add(row.Guid, row.Identity);
                Add(row.Address, row.Identity);
                foreach (var label in row.Labels) {
                    if (string.IsNullOrEmpty(label))
                        throw new InvalidOperationException("Empty label.");
                    Add(label, row.Identity);
                }
            }
            foreach (var pair in grouped)
                keys.Add(pair.Key, pair.Value.ToArray());
            void Add(string key, string identity) {
                if (!grouped.TryGetValue(key, out var set))
                    grouped.Add(key, set = new SortedSet<string>(StringComparer.Ordinal));
                set.Add(identity);
            }
        }
        internal string ResourceFor(string identity) => identities.TryGetValue(identity, out var resource)
            ? resource : throw new KeyNotFoundException("Unknown exact local asset identity: " + identity);
        // Return copies: the immutable index must not be mutable by a locator/caller.
        internal string[] Locate(string key) => keys.TryGetValue(key, out var result) ? (string[])result.Clone() : Array.Empty<string>();
    }
}
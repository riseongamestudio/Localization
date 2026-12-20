using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace RiseOn.Localization.LocalOwnership {
    // Persisted metadata only. These fields intentionally contain no Unity object references.
    [Serializable]
    internal sealed class LocalOwnerBuildPlan {
        internal const int Version = 1;
        public int version = Version;
        public string sourceStamp;
        public string fingerprint;
        public string[] selectedGuids = Array.Empty<string>();
        public string[] sourceIdentities = Array.Empty<string>();
        public Row[] rows = Array.Empty<Row>();
        [Serializable]
        internal sealed class Row {
            public string guid, resource, runtimeType;
            public long localId;
            public string[] keys = Array.Empty<string>();
            public string Identity => guid + ":" + localId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        internal void Validate(Func<string, Type> resolveType) {
            if (version != Version || string.IsNullOrEmpty(sourceStamp) || rows == null || rows.Length == 0 ||
                selectedGuids == null || selectedGuids.Length == 0 || sourceIdentities == null || sourceIdentities.Length == 0)
                throw new InvalidOperationException("Missing prepared local-owner graph. Run " + LocalizationApply.Label + ".");
            var identities = new HashSet<string>(StringComparer.Ordinal);
            var resources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in rows) {
                if (row == null || !Guid.TryParseExact(row.guid, "N", out _) || row.guid != row.guid.ToLowerInvariant() || row.localId == 0 ||
                    row.resource != "RiseOnLocalization/Owners/" + row.Identity.Replace(':', '_') ||
                    row.keys == null || row.keys.Length == 0 || row.keys.Any(string.IsNullOrEmpty) ||
                    !identities.Add(row.Identity) || !resources.Add(row.resource) || resolveType(row.runtimeType) == null)
                    throw new InvalidOperationException("Invalid prepared local-owner record.");
            }
            if (selectedGuids.Any(g => !Guid.TryParseExact(g, "N", out _)) || selectedGuids.Distinct().Count() != selectedGuids.Length ||
                sourceIdentities.Any(string.IsNullOrEmpty) || sourceIdentities.Distinct().Count() != sourceIdentities.Length || fingerprint != ComputeFingerprint())
                throw new InvalidOperationException("Local-owner graph fingerprint changed. Run " + LocalizationApply.Label + ".");
        }
        internal string ComputeFingerprint() {
            var text = new StringBuilder();
            void Part(string value) {
                value ??= "";
                text.Append(value.Length).Append(':').Append(value);
            }
            Part(version.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Part(sourceStamp);
            foreach (var guid in selectedGuids.OrderBy(x => x, StringComparer.Ordinal))
                Part(guid);
            Part("sources");
            foreach (var identity in sourceIdentities.OrderBy(x => x, StringComparer.Ordinal))
                Part(identity);
            Part("rows");
            foreach (var row in rows.OrderBy(x => x.Identity, StringComparer.Ordinal)) {
                Part(row.Identity);
                Part(row.resource);
                Part(row.runtimeType);
                foreach (var key in row.keys.Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal))
                    Part(key);
                Part("end-row");
            }
            using var hash = SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(text.ToString()))).Replace("-", "");
        }
        internal LocalOwnerManifest Manifest() => new(rows.Select(r => new LocalOwnerManifest.Row {
            Guid = r.guid,
            LocalId = r.localId,
            Resource = r.resource,
            Address = r.keys[0],
            Labels = r.keys.Skip(1).ToArray()
        }));
    }
}
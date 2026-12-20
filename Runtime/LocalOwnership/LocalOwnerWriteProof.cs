using System;
using System.Collections.Generic;
using System.Linq;
namespace RiseOn.Localization.LocalOwnership {
    // Separate pure audit from Unity adapters so omission/corrupt coverage is testable.
    internal static class LocalOwnerWriteProof {
        internal sealed class File {
            internal string Name, Bundle; internal string[] Objects;
        }
        internal static LocalOwnerPackedGate.Bundle[] Capture(string[] bundles, IEnumerable<File> files) {
            if (bundles == null || bundles.Length == 0 || bundles.Any(string.IsNullOrEmpty) || bundles.Distinct(StringComparer.Ordinal).Count() != bundles.Length)
                throw new InvalidOperationException("Invalid actual bundle set.");
            var rows = files?.ToArray() ?? throw new ArgumentNullException(nameof(files));
            if (rows.Length == 0 || rows.Any(f => f == null || string.IsNullOrEmpty(f.Name) || !bundles.Contains(f.Bundle, StringComparer.Ordinal) || f.Objects == null || f.Objects.Any(string.IsNullOrEmpty)) || rows.Select(f => f.Name).Distinct(StringComparer.Ordinal).Count() != rows.Length)
                throw new InvalidOperationException("Incomplete serialized-file coverage.");
            return bundles.Select(b => {
                var mapped = rows.Where(f => f.Bundle == b).ToArray();
                if (mapped.Length == 0)
                    throw new InvalidOperationException("Bundle lacks actual serialized-file results: " + b);
                return new LocalOwnerPackedGate.Bundle { Path = b, WriteResultsVerified = true, ObjectIdentities = mapped.SelectMany(f => f.Objects).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToArray() };
            }).ToArray();
        }
    }
}
using System;
using System.Collections.Generic;
using System.Linq;

namespace RiseOn.Localization.LocalOwnership {
    // The caller must get object IDs from actual SBP write results, not the
    // AssetDatabase source graph or planned AssetBundleBuild definitions.
    internal static class LocalOwnerPackedGate {
        internal sealed class Bundle {
            internal string Path = null;
            internal bool WriteResultsVerified = false;
            internal string[] ObjectIdentities = null;
        }
        internal static void Validate(LocalOwnerBuildPlan plan, IEnumerable<Bundle> written, IEnumerable<string> expectedPaths, IEnumerable<string> emittedLocalIdentities) {
            plan.Validate(n => Type.GetType(n, false));
            var bundles = written?.ToArray() ?? throw new ArgumentNullException(nameof(written));
            var expected = expectedPaths?.ToArray() ?? throw new ArgumentNullException(nameof(expectedPaths));
            var local = emittedLocalIdentities?.ToArray() ?? throw new ArgumentNullException(nameof(emittedLocalIdentities));
            if (expected.Length == 0 || expected.Any(string.IsNullOrEmpty) || expected.Distinct(StringComparer.Ordinal).Count() != expected.Length ||
                bundles.Any(b => b == null || string.IsNullOrEmpty(b.Path) || !b.WriteResultsVerified || b.ObjectIdentities == null || b.ObjectIdentities.Any(string.IsNullOrEmpty)) ||
                bundles.Select(b => b.Path).Distinct(StringComparer.Ordinal).Count() != bundles.Length || !new HashSet<string>(expected, StringComparer.Ordinal).SetEquals(bundles.Select(b => b.Path)))
                throw new InvalidOperationException("Incomplete actual bundle write-result coverage.");
            if (local.Any(string.IsNullOrEmpty) || local.Distinct(StringComparer.Ordinal).Count() != local.Length ||
                !new HashSet<string>(plan.rows.Select(r => r.Identity), StringComparer.Ordinal).SetEquals(local))
                throw new InvalidOperationException("Prepared local-owner catalog differs from the prepared catalog.");
            LocalOwnershipPlan.ValidatePackedDependencies(bundles.SelectMany(b => b.ObjectIdentities), plan.sourceIdentities);
        }
    }
}
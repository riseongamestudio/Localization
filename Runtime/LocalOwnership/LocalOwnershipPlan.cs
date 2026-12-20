using System;
using System.Collections.Generic;
using System.Linq;

namespace RiseOn.Localization.LocalOwnership {
    internal static class LocalOwnershipPlan {
        internal sealed class Entry {
            internal string Identity;
            // Complete imported transitive dependencies, supplied by AssetDatabase/SBP.
            // Includes self; a YAML-only approximation is deliberately not admissible.
            internal string[] Dependencies;
            internal bool ImportedClosureVerified;
        }
        internal sealed class Plan {
            internal string[] LocalOwners, Bundled;
        }
        internal static Plan Create(IEnumerable<Entry> source, IEnumerable<string> fontSourceIdentities) {
            var targets = new HashSet<string>(fontSourceIdentities ?? throw new ArgumentNullException(nameof(fontSourceIdentities)), StringComparer.Ordinal);
            if (targets.Count == 0 || targets.Any(string.IsNullOrEmpty))
                throw new InvalidOperationException("Missing exact font source seed.");
            var entries = source?.ToArray() ?? throw new ArgumentNullException(nameof(source));
            if (entries.Any(e => e == null || string.IsNullOrEmpty(e.Identity) || !e.ImportedClosureVerified || e.Dependencies == null ||
                !e.Dependencies.Contains(e.Identity, StringComparer.Ordinal) || e.Dependencies.Any(string.IsNullOrEmpty)) ||
                entries.Select(e => e.Identity).Distinct(StringComparer.Ordinal).Count() != entries.Length)
                throw new InvalidOperationException("Incomplete or ambiguous imported dependency closure.");
            return new Plan {
                LocalOwners = entries.Where(e => e.Dependencies.Any(targets.Contains)).Select(e => e.Identity).OrderBy(x => x, StringComparer.Ordinal).ToArray(),
                Bundled = entries.Where(e => !e.Dependencies.Any(targets.Contains)).Select(e => e.Identity).OrderBy(x => x, StringComparer.Ordinal).ToArray()
            };
        }
        // Must run against actual post-projection bundle dependency objects. No source
        // groups/schemas are mutated by this planner and no provider remapping is proof.
        internal static void ValidatePackedDependencies(IEnumerable<string> actualPackedIdentities, IEnumerable<string> fontSourceIdentities) {
            var targets = new HashSet<string>(fontSourceIdentities ?? throw new ArgumentNullException(nameof(fontSourceIdentities)), StringComparer.Ordinal);
            if (targets.Count == 0)
                throw new InvalidOperationException("Missing exact font source seed.");
            foreach (var identity in actualPackedIdentities ?? throw new ArgumentNullException(nameof(actualPackedIdentities)))
                if (targets.Contains(identity))
                    throw new InvalidOperationException("Local font source remains serialized in a bundle: " + identity);
        }
    }
}
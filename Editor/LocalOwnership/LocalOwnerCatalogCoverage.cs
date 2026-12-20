using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.ResourceManagement.Util;

namespace RiseOn.Localization.LocalOwnership.Editor {
    // A named owner is reached through stock DynamicResourceLocator synthesis,
    // not through an extra serialized alias. Prove each typed prepared key against
    // the actual compiled base entries and their exact provider routing metadata.
    internal static class LocalOwnerCatalogCoverage {
        internal static string[] Capture(LocalOwnerBuildPlan plan, IEnumerable<ContentCatalogDataEntry> compiled) {
            plan.Validate(name => Type.GetType(name, false));
            var locations = compiled?.ToArray() ?? throw new ArgumentNullException(nameof(compiled));
            var expected = plan.rows.Select(row => row.Identity).ToHashSet(StringComparer.Ordinal);
            var reached = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in plan.rows) {
                var requested = Type.GetType(row.runtimeType, true);
                foreach (var key in row.keys) {
                    var identities = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var location in locations) {
                        if (location == null || location.ResourceType == null || location.Keys == null)
                            throw new InvalidOperationException("Malformed compiled local-owner catalog entry.");
                        if (location.Keys.Contains(key) && requested.IsAssignableFrom(location.ResourceType)) {
                            if (!LocalOwnerRoute.TryResolve(location.Data as string, location.InternalId, requested, out var direct))
                                throw new InvalidOperationException("Invalid compiled typed owner route.");
                            identities.Add(direct);
                        }
                        if (ResourceManagerConfig.ExtractKeyAndSubKey(key, out var mainKey, out var subKey) &&
                            location.Keys.Contains(mainKey) && requested.IsAssignableFrom(location.ResourceType)) {
                            if (!LocalOwnerRoute.TryResolve(location.Data as string, location.InternalId + "[" + subKey + "]", requested, out var named))
                                continue;
                            identities.Add(named);
                        }
                    }
                    // A stock address/label may intentionally return several owners.
                    // Compare its complete typed selection with Apply, not with one row.
                    var expectedForKey = plan.rows.Where(candidate => candidate.keys.Contains(key) &&
                        requested.IsAssignableFrom(Type.GetType(candidate.runtimeType, true)))
                        .Select(candidate => candidate.Identity);
                    if (!identities.SetEquals(expectedForKey))
                        throw new InvalidOperationException("Compiled local-owner typed key is missing or ambiguous: " + key);
                    reached.UnionWith(identities);
                }
            }
            if (!reached.SetEquals(expected))
                throw new InvalidOperationException("Compiled local-owner coverage differs from the prepared catalog.");
            return reached.OrderBy(identity => identity, StringComparer.Ordinal).ToArray();
        }
    }
}
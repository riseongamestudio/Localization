using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.ResourceManagement.Util;

namespace RiseOn.Localization.LocalOwnership.Editor {
    // Editor-only projection of the official catalog. A base typed load must have
    // one provable persistent result, selected through the stock target-specific
    // player metadata when multiple representations have a compatible type.
    internal static class LocalOwnerCatalogAliases {
        internal sealed class PlayerObject {
            internal string Identity;
            internal Type RuntimeType;
        }
        internal static string Identity(ContentCatalogDataEntry location) {
            if (location.Data == null)
                return location.InternalId; // isolated uniqueness-only model calls
            if (LocalOwnerRoute.TryMatch(location.Data as string, location.InternalId, out var identity))
                return identity;
            throw new InvalidOperationException("Invalid exact local owner catalog routing data.");
        }
        internal static List<ContentCatalogDataEntry> Project(IEnumerable<ContentCatalogDataEntry> standard, IEnumerable<LocalOwnerBuildPlan.Row> owners, IReadOnlyList<PlayerObject> playerOrder = null) {
            var rows = owners?.ToArray() ?? throw new ArgumentNullException(nameof(owners));
            if (rows.Length == 0 || rows.Any(r => r == null) || rows.Select(r => r.Identity).Distinct(StringComparer.Ordinal).Count() != rows.Length)
                throw new InvalidOperationException("Require unique persistent catalog owner identities.");
            if (playerOrder != null && (playerOrder.Count == 0 || playerOrder.Any(p => p == null || string.IsNullOrEmpty(p.Identity) || p.RuntimeType == null) || playerOrder.Select(p => p.Identity).Distinct(StringComparer.Ordinal).Count() != playerOrder.Count))
                throw new InvalidOperationException("Require ordered, unique public player object metadata.");
            var original = standard?.ToArray() ?? throw new ArgumentNullException(nameof(standard));
            if (original.Any(e => e == null || e.ResourceType == null || e.Keys == null || e.Keys.Count == 0 || e.Keys.Any(k => k is not string key || string.IsNullOrEmpty(key))))
                throw new InvalidOperationException("Official catalog has unsupported keys or type.");
            var baseKeys = original.SelectMany(e => e.Keys).Cast<string>().Distinct(StringComparer.Ordinal).ToArray();
            string SubKey(LocalOwnerBuildPlan.Row row) {
                if (row == null)
                    return null; // Player metadata also contains prefab components.
                var names = row.keys.SelectMany(key => baseKeys.Where(b => key.StartsWith(b + "[", StringComparison.Ordinal) && key.EndsWith("]", StringComparison.Ordinal))
                    .Select(b => key.Substring(b.Length + 1, key.Length - b.Length - 2))).Distinct(StringComparer.Ordinal).ToArray();
                if (names.Length > 1)
                    throw new InvalidOperationException("Prepared owner has conflicting subobject names. Run " + LocalizationApply.Label + ".");
                return names.SingleOrDefault();
            }
            var result = new List<ContentCatalogDataEntry>();
            foreach (var location in original) {
                if (location == null || location.ResourceType == null || location.Keys == null || location.Keys.Count == 0 || location.Keys.Any(k => k is not string key || string.IsNullOrEmpty(key)))
                    throw new InvalidOperationException("Official catalog has unsupported keys or type.");
                var candidates = rows.Where(r => location.ResourceType.IsAssignableFrom(Type.GetType(r.runtimeType, true))).ToArray();
                LocalOwnerBuildPlan.Row selected;
                if (playerOrder != null) {
                    // SBP copies GetPlayerObjectIdentifiersInAsset into AssetLoadInfo.includedObjects
                    // without reordering. AssetBundleInfo receives that same ordered list. Reproduce
                    // the first compatible load object from those public target-specific identities,
                    // never from AssetDatabase enumeration, atlas names, or numeric localID order.
                    var first = playerOrder.FirstOrDefault(p => location.ResourceType.IsAssignableFrom(p.RuntimeType));
                    selected = first == null ? null : rows.SingleOrDefault(r => r.Identity == first.Identity);
                    if (selected == null || Type.GetType(selected.runtimeType, true) != first.RuntimeType || !location.ResourceType.IsAssignableFrom(first.RuntimeType))
                        throw new InvalidOperationException("The stock typed player load selects an unprepared or mismatched persistent object. Keep the stock builder for this graph.");
                } else {
                    if (candidates.Length != 1)
                        throw new InvalidOperationException("Cannot prove a unique persistent owner for official typed catalog alias " + location.ResourceType.FullName + " (" + string.Join(",", location.Keys) + "). Keep the stock builder for this graph.");
                    selected = candidates[0];
                }
                // The stock builder sorts the entire catalog by InternalId. Keep the
                // original asset load path as the main object's routing/sort anchor;
                // subordinate typed routes follow it. Ownership identity is independent
                // scalar catalog data, never inferred from a path or atlas name.
                var route = selected.Identity;
                object data = null;
                if (playerOrder != null) {
                    var ordinal = Enumerable.Range(0, playerOrder.Count).Single(i => playerOrder[i].Identity == selected.Identity);
                    route = ordinal == 0 ? location.InternalId : location.InternalId + "#riseon-owner-" + ordinal.ToString("D8", System.Globalization.CultureInfo.InvariantCulture) + ":" + selected.Identity;
                    data = LocalOwnerRoute.EncodeSelection(selected.Identity, route, playerOrder.Select(p => new LocalOwnerRoute.Choice { identity = p.Identity, runtimeType = p.RuntimeType.AssemblyQualifiedName, named = SubKey(rows.SingleOrDefault(r => r.Identity == p.Identity)) != null, subKey = SubKey(rows.SingleOrDefault(r => r.Identity == p.Identity)) }).ToArray());
                }
                result.Add(new ContentCatalogDataEntry(location.ResourceType, route, typeof(LocalOwnerProvider).FullName, location.Keys, null, data));
            }
            return result;
        }

        internal static List<ContentCatalogDataEntry> WithNamedAliases(IEnumerable<ContentCatalogDataEntry> projected, IEnumerable<LocalOwnerBuildPlan.Row> owners, IReadOnlyDictionary<string, string> stockInternalIds = null) {
            var rows = owners.ToDictionary(r => r.Identity, StringComparer.Ordinal);
            var result = new List<ContentCatalogDataEntry>();
            var consumed = rows.Keys.ToDictionary(k => k, k => new HashSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);
            foreach (var location in projected) {
                if (!rows.TryGetValue(Identity(location), out var row) || !location.ResourceType.IsAssignableFrom(Type.GetType(row.runtimeType, true)) ||
                    location.Keys.Any(k => k is not string key || !row.keys.Contains(key, StringComparer.Ordinal)))
                    throw new InvalidOperationException("Official typed catalog aliases changed. Run " + LocalizationApply.Label + ".");
                var prior = result.FirstOrDefault(e => e.InternalId == location.InternalId && e.ResourceType == location.ResourceType);
                if (prior != null && Identity(prior) != row.Identity)
                    throw new InvalidOperationException("Conflicting exact owner routing identity.");
                if (prior == null)
                    result.Add(new ContentCatalogDataEntry(location.ResourceType, location.InternalId, typeof(LocalOwnerProvider).FullName, location.Keys, null, location.Data));
                else
                    foreach (var key in location.Keys)
                        if (!prior.Keys.Contains(key))
                            prior.Keys.Add(key);
                consumed[row.Identity].UnionWith(location.Keys.Cast<string>());
            }
            // Stock DynamicResourceLocator synthesizes named locations from these
            // base entries. Serializing additional exact aliases duplicates those rows.
            // Prove every prepared named key is reachable through the stock mechanism;
            // the provider resolves its exact persistent identity from scalar metadata.
            foreach (var row in rows.Values)
                foreach (var key in row.keys.Where(k => !consumed[row.Identity].Contains(k))) {
                    if (!ResourceManagerConfig.ExtractKeyAndSubKey(key, out var mainKey, out var subKey) ||
                        !result.Any(e => e.Keys.Contains(mainKey) && Type.GetType(row.runtimeType, true).IsAssignableFrom(e.ResourceType) &&
                            LocalOwnerRoute.TryResolve(e.Data as string, e.InternalId + "[" + subKey + "]", Type.GetType(row.runtimeType, true), out var identity) && identity == row.Identity))
                        throw new InvalidOperationException("Prepared named owner is not reachable through the stock dynamic locator. Run " + LocalizationApply.Label + ".");
                }
            if (result.GroupBy(e => (e.InternalId, e.ResourceType)).Any(g => g.Select(Identity).Distinct(StringComparer.Ordinal).Count() > 1))
                throw new InvalidOperationException("Local owner routing collides with a different persistent object.");
            return result;
        }
    }
}
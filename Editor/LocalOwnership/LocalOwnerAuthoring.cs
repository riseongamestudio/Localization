using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Content;
using UnityEditor.AddressableAssets.Build.DataBuilders;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEngine;
using UnityEngine.AddressableAssets.ResourceLocators;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace RiseOn.Localization.LocalOwnership.Editor {
    // Staged hook for explicit official Apply only. Build/validation never repairs.
    internal static class LocalOwnerAuthoring {
        private const string IndexPath = "Assets/RiseOn/Localization/Resources/RiseOnLocalization/LocalOwnerIndex.asset";
        internal sealed class Captured {
            internal LocalOwnerBuildPlan Plan;
            internal Dictionary<string, UnityEngine.Object> Objects = new(StringComparer.Ordinal);
        }
        internal static Captured Capture(AddressableAssetSettings settings, IEnumerable<Font> sourceFonts, string declarationStamp) {
            if (settings == null || string.IsNullOrEmpty(declarationStamp))
                throw new ArgumentException("Require official declarations and Addressables settings.");
            var fonts = sourceFonts?.ToArray() ?? throw new ArgumentNullException(nameof(sourceFonts));
            if (settings.groups.Where(g => g != null && g.IncludeInBuild).SelectMany(g => g.entries).Any(e => e.IsFolder))
                throw new InvalidOperationException("Addressable folder roots require folder-key projection support before local ownership.");
            var entries = new List<AddressableAssetEntry>();
            settings.GetAllAssets(entries, false, g => g.IncludeInBuild);
            if (entries.Any(e => e.IsFolder))
                throw new InvalidOperationException("Expand addressable folder entries before local-owner preparation.");
            var objects = entries.Select(e => AssetDatabase.LoadMainAssetAtPath(e.AssetPath)).ToArray();
            var projection = LocalOwnerProjection.Capture(objects, fonts);
            var selected = new HashSet<string>(projection.LocalOwners, StringComparer.Ordinal);
            var result = new Captured();
            var rows = new List<LocalOwnerBuildPlan.Row>();
            foreach (var entry in entries) {
                var main = AssetDatabase.LoadMainAssetAtPath(entry.AssetPath);
                if (!selected.Contains(LocalOwnerProjection.Identity(main)))
                    continue;
                if (entry.IsScene)
                    throw new InvalidOperationException("A scene depends on local fonts; scene Resources ownership is unsupported: " + entry.AssetPath);
                var catalogSchema = entry.parentGroup.GetSchema<BundledAssetGroupSchema>();
                if (catalogSchema == null)
                    throw new InvalidOperationException("Selected entry has no bundled schema: " + entry.AssetPath);
                // Match AddressableAssetEntry.GatherSubObjectEntries: representations,
                // not every serialized child GameObject/component of a prefab.
                var variants = new[] { main }.Concat(AssetDatabase.LoadAllAssetRepresentationsAtPath(entry.AssetPath)).Where(o => o != null).Distinct().ToArray();
                if (variants.Any(o => AssetDatabase.IsSubAsset(o)) && variants.Where(o => AssetDatabase.IsSubAsset(o)).GroupBy(o => o.name, StringComparer.Ordinal).Any(g => g.Count() > 1))
                    throw new InvalidOperationException("Duplicate named subassets require an explicit typed mapping: " + entry.AssetPath);
                var entryRows = new List<LocalOwnerBuildPlan.Row>();
                foreach (var value in variants) {
                    // Components are part of their prefab owner's lifetime, never standalone assets.
                    if (value is Component)
                        continue;
                    var identity = LocalOwnerProjection.Identity(value);
                    var keys = new List<string>();
                    // Base keys and their runtime types come from the official catalog below.
                    // Keep explicit named aliases for the exact persistent representations.
                    if (value != main) {
                        if (catalogSchema.IncludeAddressInCatalog)
                            keys.Add(entry.address + "[" + value.name + "]");
                        if (catalogSchema.IncludeGUIDInCatalog)
                            keys.Add(entry.guid + "[" + value.name + "]");
                    }
                    AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value, out string guid, out long id);
                    entryRows.Add(new LocalOwnerBuildPlan.Row { guid = guid, localId = id, resource = "RiseOnLocalization/Owners/" + identity.Replace(':', '_'), runtimeType = value.GetType().AssemblyQualifiedName, keys = keys.Distinct(StringComparer.Ordinal).ToArray() });
                    result.Objects.Add(identity, value);
                }
                var aliases = LocalOwnerCatalogAliases.Project(StandardCatalog(entry, catalogSchema, new HashSet<Type>()), entryRows, PlayerOrder(entry));
                foreach (var row in entryRows) {
                    row.keys = row.keys.Concat(aliases.Where(a => LocalOwnerCatalogAliases.Identity(a) == row.Identity).SelectMany(a => a.Keys).Cast<string>()).Distinct(StringComparer.Ordinal).ToArray();
                    if (row.keys.Length == 0)
                        throw new InvalidOperationException("Selected representation has no supported catalog keys: " + row.Identity);
                    rows.Add(row);
                }
            }
            result.Plan = new LocalOwnerBuildPlan {
                sourceStamp = SourceStamp(settings, entries, declarationStamp),
                selectedGuids = entries.Where(e => selected.Contains(LocalOwnerProjection.Identity(AssetDatabase.LoadMainAssetAtPath(e.AssetPath)))).Select(e => e.guid).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray(),
                sourceIdentities = fonts.Select(LocalOwnerProjection.Identity).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray(),
                rows = rows.OrderBy(r => r.Identity, StringComparer.Ordinal).ToArray()
            };
            result.Plan.fingerprint = result.Plan.ComputeFingerprint();
            result.Plan.Validate(n => Type.GetType(n, false));
            return result;
        }
        private static string SourceStamp(AddressableAssetSettings settings, IEnumerable<AddressableAssetEntry> entries, string declarationStamp) {
            // Hash full imported dependency states, addresses, labels, and original group/schema
            // serialization. Graph edits or source/material reimports invalidate the official receipt.
            var lines = new List<string> { declarationStamp, SettingsStamp(settings), "stock-player-identifiers-v4|" + EditorUserBuildSettings.activeBuildTarget };
            foreach (var group in settings.groups.Where(g => g != null).OrderBy(g => g.Guid, StringComparer.Ordinal)) {
                lines.Add(EditorJsonUtility.ToJson(group));
                foreach (var schema in group.Schemas.OrderBy(s => s.GetType().FullName, StringComparer.Ordinal))
                    lines.Add(EditorJsonUtility.ToJson(schema));
            }
            foreach (var entry in entries.OrderBy(e => e.guid, StringComparer.Ordinal)) {
                lines.Add(entry.guid + "|" + entry.address + "|" + string.Join(",", entry.labels.OrderBy(x => x, StringComparer.Ordinal)) + "|" + AssetDatabase.GetAssetDependencyHash(entry.AssetPath));
                foreach (var item in PlayerOrder(entry))
                    lines.Add(item.Identity + "|" + item.RuntimeType.AssemblyQualifiedName);
            }
            using var sha = System.Security.Cryptography.SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(string.Join("\n", lines)))).Replace("-", "");
        }
        private static string SettingsStamp(AddressableAssetSettings settings) {
            var json = JObject.Parse(EditorJsonUtility.ToJson(settings));
            var identities = settings.groups.Where(g => g != null).Select(g => AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(g))).ToHashSet(StringComparer.Ordinal);
            // Recognize this reference set through public asset identities, not
            // Unity's private serialized field names. UI group ordering changes
            // on reload; membership and every serialized group/schema stay hashed.
            // Missing group references can remain serialized after a game's own
            // group cleanup. Retain and hash those exact GUIDs too; never remove
            // or repair them here. The public live group set must be a subset.
            var candidates = json.Descendants().OfType<JArray>().Where(array => array.Count >= identities.Count && array.All(value => value is JObject reference && Guid.TryParseExact(reference.Value<string>("guid"), "N", out _)) && array.Select(value => value.Value<string>("guid")).Distinct(StringComparer.Ordinal).Count() == array.Count && identities.IsSubsetOf(array.Select(value => value.Value<string>("guid")))).ToArray();
            if (candidates.Length != 1)
                throw new InvalidOperationException("Require one unambiguous serialized public Addressables group-reference set.");
            var ordered = candidates[0].OrderBy(value => value.Value<string>("guid"), StringComparer.Ordinal).Select(value => value.DeepClone()).ToArray();
            candidates[0].Replace(new JArray(ordered));
            // A custom shared group is selected by an index into the UI list.
            // Preserve its actual meaning even while canonicalizing that list.
            return json.ToString(Formatting.None) + "\nresolved-default:" + settings.DefaultGroup?.Guid + "\nresolved-shared:" + settings.GetSharedBundleGroup()?.Guid;
        }
        internal static LocalOwnerBuildPlan Prepare(AddressableAssetSettings settings, IEnumerable<Font> fonts, string declarationStamp) {
            var stale = ReadPrepared();
            var captured = Capture(settings, fonts, declarationStamp);
            Directory.CreateDirectory(Path.GetDirectoryName(IndexPath));
            Directory.CreateDirectory("Assets/RiseOn/Localization/Resources/RiseOnLocalization/Owners");
            AssetDatabase.Refresh();
            AssetDatabase.StartAssetEditing();
            try {
                // Retain the old index until all stale removals succeed. A failed delete
                // must leave recovery authority intact, before adding any new holders.
                if (stale != null)
                    foreach (var row in stale.rows.Where(old => !captured.Objects.ContainsKey(old.Identity)))
                        DeletePreparedAsset("Assets/RiseOn/Localization/Resources/" + row.resource + ".asset");
                // Do not touch source assets, group entries/schemas, or font/fallback graphs.
                foreach (var row in captured.Plan.rows)
                    LocalOwnerProjection.WriteHolder("Assets/RiseOn/Localization/Resources/" + row.resource + ".asset", captured.Objects[row.Identity]);
                Directory.CreateDirectory(Path.GetDirectoryName(IndexPath));
                var index = AssetDatabase.LoadAssetAtPath<LocalOwnerIndex>(IndexPath);
                if (index == null && AssetDatabase.LoadMainAssetAtPath(IndexPath) != null)
                    throw new InvalidOperationException("Local-owner index path is owned by another asset.");
                if (index == null) {
                    index = ScriptableObject.CreateInstance<LocalOwnerIndex>();
                    AssetDatabase.CreateAsset(index, IndexPath);
                }
                index.preparedJson = JsonUtility.ToJson(captured.Plan);
                EditorUtility.SetDirty(index);
                AssetDatabase.SaveAssetIfDirty(index);
            } finally { AssetDatabase.StopAssetEditing(); }
            AssetDatabase.SaveAssets();
            return captured.Plan;
        }
        // Fail closed before any builder/stamp mutation. The exact prepared index
        // is the removal authority, including after an interrupted Apply.
        internal static void EnsurePreparedState(string appliedStamp) {
            var previous = ReadPrepared();
            if (previous == null && !string.IsNullOrEmpty(appliedStamp))
                throw new InvalidOperationException("The applied local-owner index is missing. Restore its exact prepared metadata before running " + LocalizationApply.Label + " or removal.");
        }
        internal static LocalOwnerBuildPlan ReadPrepared(string indexPath = IndexPath, string resourceRoot = "Assets/RiseOn/Localization/Resources") {
            var existing = AssetDatabase.LoadMainAssetAtPath(indexPath);
            if ((existing == null && (File.Exists(indexPath) || File.Exists(indexPath + ".meta") || Directory.Exists(indexPath))) || (existing != null && !File.Exists(indexPath)))
                throw new InvalidOperationException("Local-owner index bytes exist but cannot be imported. Restore the exact index and metadata before running " + LocalizationApply.Label + " or removal.");
            LocalOwnerBuildPlan previous = null;
            if (existing != null) {
                if (existing is not LocalOwnerIndex index)
                    throw new InvalidOperationException("Local-owner index path belongs to another asset.");
                previous = index.Read();
            }
            var owners = resourceRoot + "/RiseOnLocalization/Owners";
            if (!Directory.Exists(owners) && File.Exists(owners + ".meta"))
                throw new InvalidOperationException("Orphan local-owner directory metadata requires exact recovery: " + owners + ".meta");
            var expected = (previous?.rows ?? Array.Empty<LocalOwnerBuildPlan.Row>())
                .Select(row => resourceRoot + "/" + row.resource + ".asset").ToHashSet(StringComparer.Ordinal);
            if (Directory.Exists(owners))
                foreach (var path in Directory.EnumerateFiles(owners, "*", SearchOption.AllDirectories).Select(p => p.Replace('\\', '/'))) {
                    if (path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) {
                        var target = path.Substring(0, path.Length - 5);
                        if (!File.Exists(target) && !Directory.Exists(target))
                            throw new InvalidOperationException("Orphan local-owner metadata requires exact recovery: " + path);
                        continue;
                    }
                    if (!expected.Contains(path))
                        throw new InvalidOperationException("Local-owner holders exist without their exact prepared index metadata. Restore the exact index before running " + LocalizationApply.Label + " or removal: " + path);
                }
            ValidateGeneratedHolders(previous, resourceRoot);
            return previous;
        }
        private static void ValidateGeneratedHolders(LocalOwnerBuildPlan previous, string resourceRoot = "Assets/RiseOn/Localization/Resources") {
            if (previous == null)
                return;
            foreach (var row in previous.rows) {
                var path = resourceRoot + "/" + row.resource + ".asset";
                var asset = AssetDatabase.LoadMainAssetAtPath(path);
                if (asset != null && !File.Exists(path))
                    throw new InvalidOperationException("Indexed local-owner asset is missing its persistent bytes: " + path);
                if (asset == null) {
                    if (File.Exists(path) || File.Exists(path + ".meta") || Directory.Exists(path))
                        throw new InvalidOperationException("Indexed local-owner bytes cannot be imported; ownership cannot be proved: " + path);
                    continue;
                }
                if (asset is not LocalOwnerHolder holder || holder.guid != row.guid || holder.localId != row.localId || (holder.asset != null && LocalOwnerProjection.Identity(holder.asset) != row.Identity))
                    throw new InvalidOperationException("Generated local-owner path has a conflicting identity: " + path);
            }
        }
        private static void DeletePreparedAsset(string path) {
            if (!File.Exists(path)) {
                if (File.Exists(path + ".meta"))
                    throw new InvalidOperationException("Orphan generated metadata requires exact recovery: " + path);
                return; // A truly absent indexed holder is recoverable after interruption.
            }
            if (!AssetDatabase.DeleteAsset(path) || File.Exists(path) || File.Exists(path + ".meta"))
                throw new InvalidOperationException("Could not remove the exact generated asset; retain the prepared index and retry " + LocalizationApply.Label + ": " + path);
        }
        internal static void RemovePrepared(string indexPath = IndexPath, string resourceRoot = "Assets/RiseOn/Localization/Resources") {
            var previous = ReadPrepared(indexPath, resourceRoot);
            if (previous == null)
                return;
            foreach (var row in previous.rows)
                DeletePreparedAsset(resourceRoot + "/" + row.resource + ".asset");
            DeletePreparedAsset(indexPath);
        }
        internal static LocalOwnerBuildPlan Validate(AddressableAssetSettings settings, IEnumerable<Font> fonts, string declarationStamp) {
            var index = AssetDatabase.LoadAssetAtPath<LocalOwnerIndex>(IndexPath);
            if (index == null)
                throw new InvalidOperationException("Missing local-owner preparation. Run " + LocalizationApply.Label + ".");
            var stored = ReadPrepared();
            var current = Capture(settings, fonts, declarationStamp).Plan;
            if (stored.fingerprint != current.fingerprint)
                throw new InvalidOperationException("Local-owner imported graph changed. Run " + LocalizationApply.Label + ".");
            foreach (var row in stored.rows) {
                var holder = AssetDatabase.LoadAssetAtPath<LocalOwnerHolder>("Assets/RiseOn/Localization/Resources/" + row.resource + ".asset");
                if (holder == null || holder.asset == null || LocalOwnerProjection.Identity(holder.asset) != row.Identity || holder.guid != row.guid || holder.localId != row.localId)
                    throw new InvalidOperationException("Missing or changed exact local owner: " + row.Identity);
            }
            return stored;
        }
        // Public Addressables packing API; inputs are a projection, original group/schema
        // assets stay byte-for-byte untouched. A custom ISchemaBuilder must use these defs.
        internal static List<AddressableAssetEntry> CompileBundleInputs(AddressableAssetGroup group, BundledAssetGroupSchema schema, LocalOwnerBuildPlan plan, List<AssetBundleBuild> output) {
            plan.Validate(n => Type.GetType(n, false));
            var selected = new HashSet<string>(plan.selectedGuids, StringComparer.Ordinal);
            return BuildScriptSchemaDriven.PrepGroupBundlePacking(group, output, schema, e => !selected.Contains(AssetDatabase.AssetPathToGUID(e.AssetPath)));
        }
        // Ask the same public generator used by GenerateLocationListsTask for its exact
        // resource types and key lists; never infer types from a font/atlas name.
        private static LocalOwnerCatalogAliases.PlayerObject[] PlayerOrder(AddressableAssetEntry entry) {
            // This is the exact public source of AssetLoadInfo.includedObjects in stock SBP.
            // Keep its order and active target. Main object and representations may differ
            // from AssetDatabase.LoadAllAssetsAtPath / LoadAssetAtPath<T> selection.
            return ContentBuildInterface.GetPlayerObjectIdentifiersInAsset(new GUID(entry.guid), EditorUserBuildSettings.activeBuildTarget)
                .Select(id => new LocalOwnerCatalogAliases.PlayerObject {
                    Identity = id.guid.ToString() + ":" + id.localIdentifierInFile.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    RuntimeType = ContentBuildInterface.GetTypeForObject(id)
                }).ToArray();
        }
        private static List<ContentCatalogDataEntry> StandardCatalog(AddressableAssetEntry entry, BundledAssetGroupSchema schema, HashSet<Type> providerTypes) {
            if (schema.BundledAssetProviderType.Value != typeof(UnityEngine.ResourceManagement.ResourceProviders.BundledAssetProvider))
                throw new InvalidOperationException("Custom bundled asset providers need an explicit typed owner-selection audit: " + entry.AssetPath);
            var catalog = new List<ContentCatalogDataEntry>();
            entry.CreateCatalogEntries(catalog, true, typeof(UnityEngine.ResourceManagement.ResourceProviders.BundledAssetProvider).FullName,
                Array.Empty<object>(), null, null, providerTypes, schema.IncludeAddressInCatalog, schema.IncludeGUIDInCatalog, schema.IncludeLabelsInCatalog, null,
                schema.IncludeFolderKeysInCatalog, schema.IncludeAddressesForFolderChildren);
            return catalog;
        }
        internal static List<ContentCatalogDataEntry> CompileOwnerCatalog(LocalOwnerBuildPlan plan, HashSet<Type> providerTypes, AddressableAssetSettings settings) {
            plan.Validate(n => Type.GetType(n, false));
            providerTypes.Add(typeof(LocalOwnerProvider));
            if (settings == null)
                throw new ArgumentNullException(nameof(settings));
            var entries = new List<AddressableAssetEntry>();
            settings.GetAllAssets(entries, false, g => g.IncludeInBuild);
            var selected = new HashSet<string>(plan.selectedGuids, StringComparer.Ordinal);
            var projected = new List<ContentCatalogDataEntry>();
            var stockIds = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var entry in entries.Where(e => selected.Contains(e.guid))) {
                var schema = entry.parentGroup.GetSchema<BundledAssetGroupSchema>();
                if (schema == null)
                    throw new InvalidOperationException("Selected entry has no bundled schema: " + entry.AssetPath);
                var stock = StandardCatalog(entry, schema, providerTypes);
                var ids = stock.Select(location => location.InternalId).Distinct(StringComparer.Ordinal).ToArray();
                if (ids.Length != 1)
                    throw new InvalidOperationException("One selected asset must have one original stock load path.");
                stockIds.Add(entry.guid, ids[0]);
                projected.AddRange(LocalOwnerCatalogAliases.Project(stock, plan.rows.Where(r => r.guid == entry.guid), PlayerOrder(entry)));
            }
            if (!selected.SetEquals(entries.Where(e => selected.Contains(e.guid)).Select(e => e.guid)))
                throw new InvalidOperationException("Prepared catalog entry disappeared. Run " + LocalizationApply.Label + ".");
            return LocalOwnerCatalogAliases.WithNamedAliases(projected, plan.rows, stockIds);
        }
    }
}
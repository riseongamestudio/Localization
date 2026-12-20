using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Localization.LocalOwnership.Editor {
    // Narrow authoring primitive. It computes a projection without modifying
    // Addressables entry/group/schema ownership or any font fallback/weight graph.
    internal static class LocalOwnerProjection {
        internal static string Identity(UnityEngine.Object asset) {
            if (asset == null || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string guid, out long localId) || localId == 0)
                throw new InvalidOperationException("Require an existing persistent asset identity.");
            return guid + ":" + localId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        internal static LocalOwnershipPlan.Plan Capture(IEnumerable<UnityEngine.Object> explicitEntries, IEnumerable<Font> sourceFonts) {
            var fonts = sourceFonts?.ToArray() ?? throw new ArgumentNullException(nameof(sourceFonts));
            if (fonts.Length == 0 || fonts.Any(font => font == null))
                throw new InvalidOperationException("Missing exact source fonts.");
            var entries = explicitEntries?.ToArray() ?? throw new ArgumentNullException(nameof(explicitEntries));
            var graph = new List<LocalOwnershipPlan.Entry>();
            foreach (var asset in entries) {
                var identity = Identity(asset);
                var path = AssetDatabase.GetAssetPath(asset);
                var dependencies = new HashSet<string>(StringComparer.Ordinal) { identity };
                foreach (var dependencyPath in AssetDatabase.GetDependencies(path, true)) {
                    // Include all persistent subassets. Over-selection is safe;
                    // missing an importer-generated source copy is not.
                    foreach (var dependency in AssetDatabase.LoadAllAssetsAtPath(dependencyPath)) {
                        if (dependency != null && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(dependency, out string guid, out long id) && id != 0)
                            dependencies.Add(guid + ":" + id.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    }
                }
                graph.Add(new LocalOwnershipPlan.Entry { Identity = identity, Dependencies = dependencies.ToArray(), ImportedClosureVerified = true });
            }
            return LocalOwnershipPlan.Create(graph, fonts.Select(Identity));
        }
        // Apply must call this only after reviewing the exact projection, then save
        // its manifest/fingerprint together. Never run as an implicit build repair.
        internal static void WriteHolder(string path, UnityEngine.Object asset) {
            const string prefix = "Assets/RiseOn/Localization/Resources/RiseOnLocalization/Owners/";
            var identity = Identity(asset);
            var expected = prefix + identity.Replace(':', '_') + ".asset";
            if (!string.Equals(path, expected, StringComparison.Ordinal))
                throw new InvalidOperationException("Holder path must be derived from exact persistent identity.");
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            var holder = AssetDatabase.LoadAssetAtPath<LocalOwnerHolder>(path);
            if (holder == null && AssetDatabase.LoadMainAssetAtPath(path) != null)
                throw new InvalidOperationException("Generated holder path is owned by another asset.");
            if (holder == null) {
                holder = ScriptableObject.CreateInstance<LocalOwnerHolder>();
                AssetDatabase.CreateAsset(holder, path);
            }
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string guid, out long localId);
            if (holder.asset != null && (holder.asset != asset || holder.guid != guid || holder.localId != localId))
                throw new InvalidOperationException("Existing holder has a conflicting persistent identity.");
            holder.guid = guid;
            holder.localId = localId;
            holder.asset = asset;
            EditorUtility.SetDirty(holder);
            AssetDatabase.SaveAssetIfDirty(holder);
        }
    }
}
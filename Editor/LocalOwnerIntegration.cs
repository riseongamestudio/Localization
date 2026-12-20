using System;
using System.IO;
using System.Linq;
using RiseOn.Localization.LocalOwnership;
using RiseOn.Localization.LocalOwnership.Editor;
using UnityEditor;
using UnityEditor.AddressableAssets.Build;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;

namespace RiseOn.Localization.Editor {
    // Explicit Apply owns all mutations. Validation and content building never repair.
    internal static class LocalOwnerIntegration {
        internal const string BuilderPath = "Assets/RiseOn/Localization/Editor/BuildScriptLocalOwners.asset";
        internal const string IndexPath = "Assets/RiseOn/Localization/Resources/RiseOnLocalization/LocalOwnerIndex.asset";
        internal const string ProofPath = "Library/RiseOn.Localization/LocalOwnerBuildProof.json";
        internal static void ConfigureBeforeApply(LocalizationSettings settings) {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Leave Play Mode before preparing local fonts.");
            var addressables = LocalizationAuthoring.Addressables;
            LocalOwnerAuthoring.EnsurePreparedState(settings.appliedLocalOwners);
            if (!settings.localFontOwnership) {
                var previousIndex = -1;
                if (addressables != null && addressables.ActivePlayerDataBuilder is BuildScriptLocalOwners) {
                    var previous = string.IsNullOrEmpty(settings.previousLocalOwnerBuilder) ? null : AssetDatabase.LoadAssetAtPath<ScriptableObject>(AssetDatabase.GUIDToAssetPath(settings.previousLocalOwnerBuilder));
                    previousIndex = previous == null ? -1 : addressables.DataBuilders.IndexOf(previous);
                    if (previousIndex < 0 || previous is not IDataBuilder || previous is BuildScriptLocalOwners)
                        throw new InvalidOperationException("Restore the original Addressables builder before disabling prepared local owners.");
                }
                LocalOwnerAuthoring.RemovePrepared();
                if (previousIndex >= 0) {
                    addressables.ActivePlayerDataBuilderIndex = previousIndex;
                    EditorUtility.SetDirty(addressables);
                }
                settings.appliedLocalOwners = null;
                settings.previousLocalOwnerBuilder = null;
                if (File.Exists(ProofPath))
                    File.Delete(ProofPath);
                return;
            }
            if (addressables == null)
                throw new InvalidOperationException("Create Addressables settings before opting in to local font ownership.");
            var builder = ReadBuilder();
            if (addressables.ActivePlayerDataBuilder is not BuildScriptLocalOwners) {
                var previous = addressables.ActivePlayerDataBuilder as UnityEngine.Object;
                if (previous == null)
                    throw new InvalidOperationException("Select a valid original Addressables builder before opting in.");
                Undo.RecordObject(settings, "Remember original Addressables builder");
                settings.previousLocalOwnerBuilder = LocalizationAuthoring.GuidOf(previous);
                EditorUtility.SetDirty(settings);
                AssetDatabase.SaveAssetIfDirty(settings);
            }

            if (builder == null) {
                Directory.CreateDirectory(Path.GetDirectoryName(BuilderPath));
                AssetDatabase.Refresh();
                builder = ScriptableObject.CreateInstance<BuildScriptLocalOwners>();
                AssetDatabase.CreateAsset(builder, BuilderPath);
            }
            if (!addressables.DataBuilders.Contains(builder))
                addressables.AddDataBuilder(builder);
            addressables.ActivePlayerDataBuilderIndex = addressables.DataBuilders.IndexOf(builder);
            builder.preparedSettings = addressables;
            // These public getters initialize serialized default references lazily.
            // Settle them during explicit Apply, before fingerprinting, not during Build.
            _ = addressables.RemoteCatalogBuildPath.GetValue(addressables);
            _ = addressables.RemoteCatalogLoadPath.GetValue(addressables);
            EditorUtility.SetDirty(addressables);
            EditorUtility.SetDirty(builder);
            AssetDatabase.SaveAssetIfDirty(addressables);
            AssetDatabase.SaveAssetIfDirty(builder);
        }
        internal static BuildScriptLocalOwners ReadBuilder(string path = BuilderPath) {
            var existing = AssetDatabase.LoadMainAssetAtPath(path);
            var persistent = File.Exists(path) || File.Exists(path + ".meta") || Directory.Exists(path);
            if ((existing != null && existing is not BuildScriptLocalOwners) || (existing == null && persistent) || (existing != null && !File.Exists(path)))
                throw new InvalidOperationException("The local-owner builder bytes cannot be proved owned. Restore the exact asset and metadata before running " + LocalizationApply.Label + ".");
            return existing as BuildScriptLocalOwners;
        }
        internal static void PrepareAfterApply(LocalizationSettings settings) {
            if (!settings.localFontOwnership)
                return;
            var builder = AssetDatabase.LoadAssetAtPath<BuildScriptLocalOwners>(BuilderPath);
            if (builder == null || LocalizationAuthoring.Addressables.ActivePlayerDataBuilder != builder)
                throw new InvalidOperationException("Configure the selected local-owner builder with " + LocalizationApply.Label + " first.");
            LocalizationFontData.Discover(out _, out var reachable);
            builder.exactSourceFonts = reachable.Select(LocalizationFontData.Source).Where(f => f != null).Distinct().ToArray();
            builder.finalDeclarationStamp = DeclarationStamp(settings);
            EditorUtility.SetDirty(builder);
            AssetDatabase.SaveAssetIfDirty(builder);
            settings.appliedLocalOwners = LocalOwnerAuthoring.Prepare(builder.preparedSettings, builder.exactSourceFonts, builder.finalDeclarationStamp).fingerprint;
        }
        // A full stock catalog witness and the optimized catalog are distinct builds.
        // The selected persistent asset is never used as mutable schema-cache state.
        internal static AddressablesPlayerBuildResult BuildContent(LocalizationSettings settings) {
            Validate(settings, false);
            var addressables = LocalizationAuthoring.Addressables;
            if (!settings.localFontOwnership) {
                AddressableAssetSettings.BuildPlayerContent(out AddressablesPlayerBuildResult ordinary);
                return ordinary;
            }
            var selected = addressables.ActivePlayerDataBuilder as BuildScriptLocalOwners;
            var library = UnityEngine.AddressableAssets.Addressables.LibraryPath;
            var reports = UnityEngine.AddressableAssets.Addressables.BuildReportPath;
            try {
                // BuildScriptBase prepends project root: this override must stay relative.
                UnityEngine.AddressableAssets.Addressables.LibraryPath = "Library/RiseOn.Localization/OwnerWitness/";
                UnityEngine.AddressableAssets.Addressables.BuildReportPath = "Library/RiseOn.Localization/OwnerWitness/BuildReports/";
                if (File.Exists(BuildScriptLocalOwners.StockOrderPath))
                    File.Delete(BuildScriptLocalOwners.StockOrderPath);
                BuildFresh(selected, addressables, true);
            } finally {
                UnityEngine.AddressableAssets.Addressables.LibraryPath = library;
                UnityEngine.AddressableAssets.Addressables.BuildReportPath = reports;
            }
            // Reacquire settings after the pipeline's unused-asset cleanup, validate
            // the same explicit Apply, and never substitute a silent preparation.
            settings = LocalizationAuthoring.Find();
            Validate(settings, false);
            addressables = LocalizationAuthoring.Addressables;
            selected = addressables.ActivePlayerDataBuilder as BuildScriptLocalOwners;
            return BuildFresh(selected, addressables, false);
        }
        private static AddressablesPlayerBuildResult BuildFresh(BuildScriptLocalOwners selected, AddressableAssetSettings settings, bool capture) {
            var clone = UnityEngine.Object.Instantiate(selected);
            clone.captureStockCatalogOrder = capture;
            try {
                var result = clone.BuildData<AddressablesPlayerBuildResult>(new AddressablesDataBuilderInput(settings));
                if (result == null || !string.IsNullOrEmpty(result.Error))
                    throw new InvalidOperationException((capture ? "Stock catalog witness" : "Prepared local-owner content") + " failed: " + result?.Error);
                return result;
            } finally { UnityEngine.Object.DestroyImmediate(clone); }
        }
        private static string DeclarationStamp(LocalizationSettings settings) => LocalizationAuthoring.Hash(AuthoringSchema.Encode(settings) + settings.appliedContent + settings.appliedIntegration + settings.appliedPresentation);
        internal static string ContentStamp(LocalizationSettings settings) => settings.localFontOwnership ? "\nlocal-owners:" + settings.appliedLocalOwners : "";
        internal static bool IsPending(LocalizationSettings settings) => Errors(settings).Length != 0;
        internal static string[] Errors(LocalizationSettings settings) {
            try {
                Validate(settings, false);
                return Array.Empty<string>();
            } catch (InvalidOperationException error) { return new[] { error.Message }; }
        }
        internal static void Validate(LocalizationSettings settings, bool requirePackedProof) {
            if (settings == null)
                throw new InvalidOperationException("Load the live Localization settings before validating local font ownership.");
            var addressables = LocalizationAuthoring.Addressables;
            if (!settings.localFontOwnership) {
                LocalOwnerAuthoring.EnsurePreparedState(settings.appliedLocalOwners);
                if (!string.IsNullOrEmpty(settings.appliedLocalOwners) || AssetDatabase.LoadMainAssetAtPath(IndexPath) != null || addressables?.ActivePlayerDataBuilder is BuildScriptLocalOwners)
                    throw new InvalidOperationException("Local font ownership changed; run " + LocalizationApply.Label + " to restore the original builder and remove generated holders.");
                return;
            }
            var builder = addressables?.ActivePlayerDataBuilder as BuildScriptLocalOwners;
            if (builder == null || builder.captureStockCatalogOrder || AssetDatabase.GetAssetPath(builder) != BuilderPath || builder.preparedSettings != addressables || builder.finalDeclarationStamp != DeclarationStamp(settings) || builder.exactSourceFonts == null || builder.exactSourceFonts.Length == 0)
                throw new InvalidOperationException("Local font ownership declarations or selected builder changed; run " + LocalizationApply.Label + ".");
            var plan = LocalOwnerAuthoring.Validate(addressables, builder.exactSourceFonts, builder.finalDeclarationStamp);
            if (settings.appliedLocalOwners != plan.fingerprint)
                throw new InvalidOperationException("Local font owner preparation is stale; run " + LocalizationApply.Label + ".");
            if (requirePackedProof) {
                var proof = File.Exists(ProofPath) ? JsonUtility.FromJson<PackedProof>(File.ReadAllText(ProofPath)) : null;
                if (proof == null || proof.planFingerprint != plan.fingerprint || proof.bundles == null || proof.bundles.Length == 0 || proof.bundles.Any(b => string.IsNullOrEmpty(b.outputPath) || !File.Exists(b.outputPath)))
                    throw new InvalidOperationException("Build Localization Content: no complete matching packed local-owner proof exists.");
            }
        }
        [Serializable]
        private sealed class PackedProof {
            public string planFingerprint; public Bundle[] bundles;
        }
        [Serializable]
        private sealed class Bundle {
            public string outputPath;
        }
    }
}
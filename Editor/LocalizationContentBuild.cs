using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.AddressableAssets.Build;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.Build;
using UnityEngine;

namespace RiseOn.Localization.Editor {
    [InitializeOnLoad]
    internal static class LocalizationContentBuild {
        private const string ReceiptPath = "Library/RiseOn/LocalizationContent.json";
        [Serializable] private sealed class Receipt { public string fingerprint, target, profile, output; public string[] files; }
        private static AddressableAssetSettings observed;
        static LocalizationContentBuild() { Attach(); EditorApplication.projectChanged += Attach; BuildScript.buildCompleted += BuildCompleted; }
        private static void BuildCompleted(AddressableAssetBuildResult result) {
            if (result is AddressablesPlayerBuildResult) Completed(LocalizationAuthoring.Addressables, LocalizationAuthoring.Addressables?.ActivePlayerDataBuilder, result);
        }
        private static void Attach() {
            var settings = LocalizationAuthoring.Addressables;
            if (observed == settings) return;
            if (observed != null) observed.OnDataBuilderComplete -= Completed;
            observed = settings;
            if (observed != null) observed.OnDataBuilderComplete += Completed;
        }
        private static void Completed(AddressableAssetSettings addressables, IDataBuilder builder, IDataBuilderResult result) {
            if (result is not AddressablesPlayerBuildResult player) return;
            if (File.Exists(ReceiptPath)) File.Delete(ReceiptPath);
            var settings = LocalizationAuthoring.Find();
            if (settings == null || !string.IsNullOrEmpty(player.Error)) return;
            var groups = settings.entries.Select(e => e.group).ToHashSet();
            var files = player.AssetBundleBuildResults.Where(b => b.SourceAssetGroup != null && groups.Contains(b.SourceAssetGroup.Guid)).Select(b => b.FilePath).Distinct().ToArray();
            if (files.Length is 0) return;
            var receipt = new Receipt { fingerprint = Fingerprint(settings), target = EditorUserBuildSettings.activeBuildTarget.ToString(), profile = addressables.activeProfileId, output = player.OutputPath, files = files };
            Directory.CreateDirectory(Path.GetDirectoryName(ReceiptPath)); File.WriteAllText(ReceiptPath, JsonUtility.ToJson(receipt));
        }
        internal static void Build() {
            var settings = LocalizationAuthoring.Find();
            LocalizationPrefabPaths.Invalidate();
            LocalOwnerIntegration.Validate(settings, false);
            var errors = LocalizationValidation.Issues(settings).Where(i => i.Blocking).ToArray();
            if (errors.Length > 0) throw new BuildFailedException("Localization: fix Project Settings > RiseOn > Localization before building content:\n- " + string.Join("\n- ", errors.Select(e => e.Message)));
            Attach();
            var result = LocalOwnerIntegration.BuildContent(settings);
            if (!string.IsNullOrEmpty(result.Error)) throw new BuildFailedException(result.Error);
            Completed(LocalizationAuthoring.Addressables, LocalizationAuthoring.Addressables.ActivePlayerDataBuilder, result);
            // Unity's content pipeline unloads unused assets; a managed local is not an asset lifetime owner.
            Validate(LocalizationAuthoring.Find(), EditorUserBuildSettings.activeBuildTarget);
        }
        internal static void Validate(LocalizationSettings settings, BuildTarget target) {
            if (settings == null || LocalizationAuthoring.Addressables == null) throw new BuildFailedException("Localization: press Configure Localization in Project Settings > RiseOn > Localization first; its settings or the Addressables settings are missing.");
            LocalOwnerIntegration.Validate(settings, true);
            if (!File.Exists(ReceiptPath)) throw new BuildFailedException("Localization: the texts were never built. Press Build Localization Content in Project Settings > RiseOn > Localization, then build.");
            var receipt = JsonUtility.FromJson<Receipt>(File.ReadAllText(ReceiptPath));
            if (receipt == null || receipt.target != target.ToString() || receipt.profile != LocalizationAuthoring.Addressables.activeProfileId || receipt.fingerprint != Fingerprint(settings) || !File.Exists(receipt.output) || receipt.files == null || receipt.files.Length is 0 || receipt.files.Any(f => !File.Exists(f))) throw new BuildFailedException("Localization: the built texts are out of date, missing, or made for another platform or Addressables profile. Press Build Localization Content in Project Settings > RiseOn > Localization, then build.");
        }
        private static string Fingerprint(LocalizationSettings settings) { return LocalizationAuthoring.Hash(AuthoringSchema.Encode(settings) + LocalizationAuthoring.ContentHash(settings) + LocalizationAuthoring.AssetHash(settings) + LocalizationAuthoring.IntegrationHash(settings) + LocalOwnerIntegration.ContentStamp(settings)); }
        internal static string[] ValidationInputs() { if (!File.Exists(ReceiptPath)) return new[] { ReceiptPath }; var receipt = JsonUtility.FromJson<Receipt>(File.ReadAllText(ReceiptPath)); return new[] { ReceiptPath, receipt?.output }.Concat(receipt?.files ?? Array.Empty<string>()).Where(path => !string.IsNullOrEmpty(path)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(); }
    }
    internal sealed class LocalizationContentPlayerValidation : BuildPlayerProcessor {
        public override int callbackOrder => 2;
        public override void PrepareForBuild(BuildPlayerContext context) { LocalizationContentBuild.Validate(LocalizationAuthoring.Find(), EditorUserBuildSettings.activeBuildTarget); }
    }
}
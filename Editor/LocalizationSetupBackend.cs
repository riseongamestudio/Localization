using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using RiseOn.Core.Editor;
using RiseOn.Localization.LocalOwnership.Editor;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace RiseOn.Localization.Editor {
    internal sealed class LocalizationSetupBackend : ILocalizationSetupBackend {
        const string Snapshot = "UserSettings/RiseOnLocalizationSchema.json";
        const string FontDataPath = "Assets/RiseOn/Localization/Resources/LocalizationFontData.asset";
        const string ContentReceipt = "Library/RiseOn/LocalizationContent.json";
        public string Revision => RiseOn.Core.Editor.Revision.Current();

        public string State {
            get {
                var settings = LocalizationAuthoring.Find();
                if (!settings)
                    return "absent:" + Stamp(LocalizationAuthoring.SettingsPath);
                var addressables = LocalizationAuthoring.Addressables;
                return LocalizationAuthoring.Hash(string.Join("\n", EditorJsonUtility.ToJson(settings),
                    Stamp(AssetDatabase.GetAssetPath(settings)), EditorUserBuildSettings.activeBuildTarget.ToString(),
                    addressables ? addressables.activeProfileId : "", addressables ? EditorJsonUtility.ToJson(addressables) : "",
                    LocalizationAuthoring.ContentHash(settings), LocalizationAuthoring.AssetHash(settings), LocalizationAuthoring.IntegrationHash(settings),
                    Stamp(settings.output), Stamp(LocalizationCodeGeneration.Output(settings)), Stamp(Snapshot), Stamp(ContentReceipt),
                    Stamp(LocalOwnerIntegration.ProofPath), Stamp(LocalOwnerIntegration.IndexPath), Stamp(FontDataPath)));
            }
        }

        public List<FileChange> Preview(string id) {
            var settings = LocalizationAuthoring.Find();
            var changes = new List<FileChange>();
            if (id == LocalizationSetupAction.Create) {
                if (settings)
                    return changes;
                var path = LocalizationAuthoring.SettingsPath;
                if (File.Exists(path) || Directory.Exists(path) || File.Exists(path + ".meta") || AssetDatabase.LoadMainAssetAtPath(path))
                    throw new InvalidOperationException("The Localization settings destination is occupied.");
                Include(changes, path);
                return changes;
            }
            if (!settings)
                throw new InvalidOperationException("Create Localization settings first.");
            if (id is LocalizationSetupAction.Validate or LocalizationSetupAction.BuildContent) {
                if (LocalizationValidation.Issues(settings, true).Any(x => x.Blocking) || LocalizationValidation.BindingErrors().Any())
                    throw new InvalidOperationException("Resolve the blocking Localization issues before validating or building content.");
                if (id == LocalizationSetupAction.Validate)
                    return changes;
                try {
                    LocalizationContentBuild.Validate(settings, EditorUserBuildSettings.activeBuildTarget);
                } catch (BuildFailedException) {
                    Include(changes, ContentReceipt);
                    if (settings.localFontOwnership)
                        Include(changes, LocalOwnerIntegration.ProofPath);
                }
                return changes;
            }

            ValidateApply(settings);
            var code = LocalizationCodeGeneration.Output(settings);
            if (!LocalizationAuthoring.IsPending(settings) && File.Exists(code) &&
                settings.appliedCode == LocalizationAuthoring.Hash(File.ReadAllText(code)) &&
                settings.appliedContent == LocalizationAuthoring.ContentHash(settings) &&
                settings.appliedIntegration == LocalizationAuthoring.IntegrationHash(settings) &&
                !LocalizationPresentationBuild.Errors(settings).Any() && !LocalOwnerIntegration.Errors(settings).Any())
                return changes;
            Include(changes, AssetDatabase.GetAssetPath(settings));
            Include(changes, settings.output);
            Include(changes, code);
            Include(changes, Snapshot);
            foreach (var collection in LocalizationAuthoring.Collections(settings)) {
                if (collection.SharedData)
                    Include(changes, AssetDatabase.GetAssetPath(collection.SharedData));
            }
            IncludeOwners(changes, settings);
            IncludePresentation(changes, settings);
            return changes.OrderBy(x => x.path, StringComparer.Ordinal).ToList();
        }

        static void IncludeOwners(List<FileChange> changes, LocalizationSettings settings) {
            const string root = "Assets/RiseOn/Localization/Resources/";
            LocalOwnerAuthoring.EnsurePreparedState(settings.appliedLocalOwners);
            var previous = LocalOwnerAuthoring.ReadPrepared();
            var next = new HashSet<string>(StringComparer.Ordinal);
            var addressables = LocalizationAuthoring.Addressables;
            if (settings.localFontOwnership) {
                LocalOwnerIntegration.ReadBuilder();
                Include(changes, AssetDatabase.GetAssetPath(addressables));
                Include(changes, LocalOwnerIntegration.IndexPath);
                Include(changes, LocalOwnerIntegration.BuilderPath);
                LocalizationFontData.Discover(out _, out var reachable);
                var sources = reachable.Select(LocalizationFontData.Source).Where(f => f).Distinct();
                var plan = LocalOwnerAuthoring.Capture(addressables, sources, AuthoringSchema.Encode(settings)).Plan;
                foreach (var row in plan.rows) {
                    var path = root + row.resource + ".asset";
                    next.Add(path);
                    Include(changes, path);
                }
                if (plan.rows.Length == 0 && !File.Exists(root + "RiseOnLocalization/Owners.meta"))
                    Include(changes, root + "RiseOnLocalization/Owners.meta");
            } else {
                if (addressables && addressables.ActivePlayerDataBuilder is BuildScriptLocalOwners)
                    Include(changes, AssetDatabase.GetAssetPath(addressables));
                Remove(changes, LocalOwnerIntegration.IndexPath);
                Remove(changes, LocalOwnerIntegration.ProofPath);
            }
            if (previous == null) return;
            foreach (var row in previous.rows) {
                var path = root + row.resource + ".asset";
                if (!next.Contains(path)) Remove(changes, path);
            }
        }

        static void IncludePresentation(List<FileChange> changes, LocalizationSettings settings) {
            var data = AssetDatabase.LoadAssetAtPath<FontData>(FontDataPath);
            if ((File.Exists(FontDataPath) || File.Exists(FontDataPath + ".meta")) &&
                (!data || string.IsNullOrEmpty(settings.appliedPresentation) || data.fingerprint != settings.appliedPresentation))
                throw new InvalidOperationException("Cannot verify the prepared presentation data.");
            var dictionary = LocalizationShapingBuild.DictionaryPath;
            if (File.Exists(dictionary) && (!data || data.thaiDictionary != FontData.ContentFingerprint(File.ReadAllBytes(dictionary))))
                throw new InvalidOperationException("Review the modified Thai dictionary before replacing it.");
            var scripts = PresentationRequirements.Required(settings);
            if ((scripts & PresentationScripts.Thai) != 0) Include(changes, dictionary);
            else Remove(changes, dictionary);
            if (scripts == PresentationScripts.None) {
                Remove(changes, FontDataPath);
                return;
            }
            Include(changes, FontDataPath);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var font in LocalizationFontData.Discover(out _)) {
                var bytes = LocalizationFontData.SourceBytes(font);
                var path = LocalizationFontData.GlyphPath(bytes);
                if (!seen.Add(path)) continue;
                using var shaper = new HarfBuzz(bytes);
                CheckBank(changes, path, shaper.GlyphFont());
                if (shaper.GlyphCount > HarfBuzz.GlyphBankSize + 1)
                    CheckBank(changes, Path.ChangeExtension(path, null) + "-upper.ttf", shaper.GlyphFont(HarfBuzz.GlyphBankSize + 1));
            }
        }

        static void CheckBank(List<FileChange> changes, string path, byte[] expected) {
            if (!File.Exists(path)) Include(changes, path);
            else if (!File.ReadAllBytes(path).SequenceEqual(expected))
                throw new InvalidOperationException("Review the modified shaping font before replacing it: " + path);
        }

        static void Remove(List<FileChange> changes, string path) {
            if (!File.Exists(path)) return;
            RequireClean(path);
            changes.Add(new FileChange(path, Hash(path), "", "delete"));
            if (path.StartsWith("Assets/", StringComparison.Ordinal) && File.Exists(path + ".meta"))
                changes.Add(new FileChange(path + ".meta", Hash(path + ".meta"), "", "delete"));
        }

        static void RequireClean(string path) {
            if (!path.StartsWith("Assets/", StringComparison.Ordinal)) return;
            if (!File.Exists(path) && File.Exists(path + ".meta"))
                throw new InvalidOperationException("Resolve orphan metadata before applying: " + path);
            if (File.Exists(path) && !path.EndsWith(".meta", StringComparison.Ordinal) &&
                AssetDatabase.LoadAllAssetsAtPath(path).Any(asset => asset && EditorUtility.IsDirty(asset)))
                throw new InvalidOperationException("Save pending edits before applying: " + path);
        }

        static void ValidateApply(LocalizationSettings settings) {
            var path = settings.output;
            if (string.IsNullOrWhiteSpace(path) || !path.StartsWith("Assets/", StringComparison.Ordinal) ||
                !path.EndsWith(".RiseOnLocalizationGenerator.additionalfile", StringComparison.Ordinal) ||
                path.Contains("..") || path.Contains("\\") || path.Contains(":") || path.Contains("//"))
                throw new InvalidOperationException("Choose a project-owned Localization generator input.");
            if (LocalizationValidation.DataErrors(settings).Any() || LocalizationValidation.IntegrationErrors(settings, false).Any() ||
                LocalizationValidation.BindingErrors(true).Any())
                throw new InvalidOperationException("Resolve the authoring, binding or Addressables issues before applying.");
            var code = LocalizationCodeGeneration.Output(settings);
            if (File.Exists(code) && settings.appliedCode != LocalizationAuthoring.Hash(File.ReadAllText(code)))
                throw new InvalidOperationException("Review the modified generated source before overwriting it.");
            if (File.Exists(path) && File.ReadAllText(path) != settings.appliedSchema)
                throw new InvalidOperationException("Review changes to the generated input before overwriting it.");
            foreach (var row in (settings.appliedSchema ?? "").Split('\n').Select(line => line.Split('|'))) {
                if (row[0] is not ("A" or "T"))
                    continue;
                if (row.Length < 3 || (row[0] == "T" ? !settings.keys.Any(key => key.id == row[1]) : !settings.assets.Any(key => key.id == row[1])))
                    throw new InvalidOperationException("Review removed table entries in the authoring workflow.");
            }
            LocalizationRename.Validate(settings);
        }

        public void Apply(string id) {
            IssueService.RequireMutation();
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Leave Play mode before changing Localization.");
            if (id == LocalizationSetupAction.Create) {
                LocalizationAuthoring.CreateSettings();
                AssetDatabase.SaveAssetIfDirty(LocalizationAuthoring.Find());
                return;
            }
            var settings = LocalizationAuthoring.Find();
            if (id == LocalizationSetupAction.ApplyCatalog) {
                ValidateApply(settings);
                LocalizationAuthoring.Apply(settings);
            } else if (id == LocalizationSetupAction.BuildContent) {
                LocalizationContentBuild.Build();
                LocalizationContentBuild.Validate(LocalizationAuthoring.Find(), EditorUserBuildSettings.activeBuildTarget);
            } else
                throw new InvalidOperationException("Read-only action.");
        }

        public List<FileChange> Readback(List<FileChange> changes) => changes.Select(change => {
            if (change.operation == "delete") {
                if (File.Exists(change.path)) throw new IOException("Localization output was not removed.");
                return change;
            }
            if (!File.Exists(change.path))
                throw new IOException("Missing Localization output.");
            return new FileChange(change.path, change.beforeHash, Hash(change.path), change.operation);
        }).ToList();

        static void Include(List<FileChange> changes, string path) {
            if (string.IsNullOrEmpty(path) || Directory.Exists(path))
                throw new InvalidOperationException("Invalid Localization destination.");
            if (changes.Any(change => change.path == path))
                return;
            RequireClean(path);
            changes.Add(new FileChange(path, Hash(path), "", File.Exists(path) ? "update" : "create"));
            if (path.EndsWith(".meta", StringComparison.Ordinal)) return;
            while (path.StartsWith("Assets/", StringComparison.Ordinal)) {
                var meta = path + ".meta";
                if (!File.Exists(meta) && changes.All(change => change.path != meta))
                    changes.Add(new FileChange(meta, "", "", "create"));
                path = path.Substring(0, path.LastIndexOf('/'));
            }
        }
        static string Stamp(string path) => path + ":" + Hash(path) + ":" + Hash(path + ".meta");
        static string Hash(string path) {
            if (!File.Exists(path))
                return "";
            using var sha = SHA256.Create();
            using var stream = File.OpenRead(path);
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }
    }
}
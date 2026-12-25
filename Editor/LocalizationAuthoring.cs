using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using RiseOn.Core.Editor;
using TMPro;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Metadata;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using Backend = UnityEngine.Localization.Settings.LocalizationSettings;
using Object = UnityEngine.Object;

namespace RiseOn.Localization.Editor {
    internal static class LocalizationAuthoring {
        internal const string Root = "Assets/RiseOn/Localization";
        internal const string SettingsPath = Root + "/Resources/RiseOnLocalizationSettings.asset";
        internal static LocalizationSettings Find() {
            var canonical = AssetDatabase.LoadAssetAtPath<LocalizationSettings>(SettingsPath);
            return canonical != null ? canonical : SettingsAssets().FirstOrDefault();
        }
        internal static IEnumerable<LocalizationSettings> SettingsAssets() {
            return AssetDatabase.FindAssets("t:LocalizationSettings").Select(AssetDatabase.GUIDToAssetPath).Where(path => path.StartsWith("Assets/", StringComparison.Ordinal)).OrderBy(path => path is SettingsPath ? 0 : 1).ThenBy(path => path, StringComparer.Ordinal).Select(AssetDatabase.LoadAssetAtPath<LocalizationSettings>).Where(asset => asset != null);
        }
        internal static void MoveSettings(LocalizationSettings settings) {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)); AssetDatabase.Refresh();
            var error = AssetDatabase.MoveAsset(AssetDatabase.GetAssetPath(settings), SettingsPath);
            if (!string.IsNullOrEmpty(error)) throw new InvalidOperationException(error);
            LocalizationValidation.Invalidate();
        }
        // Reading missing settings makes Addressables log an error.
        internal static AddressableAssetSettings Addressables => AddressableAssetSettingsDefaultObject.SettingsExists ? AddressableAssetSettingsDefaultObject.GetSettings(false) : null;
        internal static StringTableCollection Texts(LocalizationSettings settings) { return Guid.TryParse(settings.stringCollection, out var guid) ? LocalizationEditorSettings.GetStringTableCollection(guid) : null; }
        internal static AssetTableCollection Assets(LocalizationSettings settings) { return Guid.TryParse(settings.assetCollection, out var guid) ? LocalizationEditorSettings.GetAssetTableCollection(guid) : null; }
        internal static void CreateSettings() {
            if (Find() != null) return;
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath));
            AssetDatabase.Refresh();
            var settings = ScriptableObject.CreateInstance<LocalizationSettings>();
            AssetDatabase.CreateAsset(settings, SettingsPath); Undo.RegisterCreatedObjectUndo(settings, "Create Localization settings");
        }
        internal static void CreateAddressables() { AddressableAssetSettingsDefaultObject.GetSettings(true); }
        internal static void CreateBackend() {
            if (LocalizationEditorSettings.ActiveLocalizationSettings != null) return;
            Directory.CreateDirectory(Root); AssetDatabase.Refresh();
            var backend = ScriptableObject.CreateInstance<Backend>();
            AssetDatabase.CreateAsset(backend, Root + "/UnityLocalizationSettings.asset");
            Undo.RegisterCreatedObjectUndo(backend, "Create Unity Localization Settings");
            LocalizationEditorSettings.ActiveLocalizationSettings = backend;
            Backend.Instance = backend;
            RecordReferences(Find());
        }
        private static void RecordReferences(LocalizationSettings settings) {
            if (settings == null) return;
            Undo.RecordObject(settings, "Record localization references");
            settings.backendGuid = GuidOf(LocalizationEditorSettings.ActiveLocalizationSettings);
            settings.addressablesGuid = GuidOf(Addressables);
            EditorUtility.SetDirty(settings); DeferredSave.Request(settings);
        }
        internal static void ConfigureBackend(LocalizationSettings settings) {
            var backend = LocalizationEditorSettings.ActiveLocalizationSettings ?? throw new InvalidOperationException("Create Unity Localization Settings first.");
            Undo.RecordObject(backend, "Configure Localization: asynchronous initialization, explicit source selector, strict formatting");
            Backend.Instance = backend;
            Backend.InitializeSynchronously = false;
            // Preload flags on game tables remain Unity's property; only own flags are cleared.
            var selectors = backend.GetStartupLocaleSelectors();
            selectors.RemoveAll(s => s is PlayerPrefLocaleSelector || s is SystemLocaleSelector);
            selectors.RemoveAll(s => s is SpecificLocaleSelector);
            selectors.Insert(0, new SpecificLocaleSelector { LocaleId = settings.source });
            var formatter = backend.GetStringDatabase().SmartFormatter;
            formatter.Settings.FormatErrorAction = UnityEngine.Localization.SmartFormat.Core.Settings.ErrorAction.ThrowError;
            formatter.Settings.ParseErrorAction = UnityEngine.Localization.SmartFormat.Core.Settings.ErrorAction.ThrowError;
            foreach (var collection in Collections(settings)) foreach (var table in collection.Tables) LocalizationEditorSettings.SetPreloadTableFlag(table.asset, false, true);
            EditorUtility.SetDirty(backend); DeferredSave.Request(backend);
            RecordReferences(settings);
        }
        internal static void ApplyLanguages(LocalizationSettings settings) {
            if (Addressables == null || LocalizationEditorSettings.ActiveLocalizationSettings == null) throw new InvalidOperationException("Create the Unity settings first.");
            RequireUserGroups();
            foreach (var language in settings.languages.Where(l => l.enabled)) {
                language.tag = LocalePolicy.Normalize(language.tag);
                var locale = LocalizationEditorSettings.GetLocale(language.tag);
                var created = locale == null;
                if (created) {
                    locale = Locale.CreateLocale(language.tag);
                    Directory.CreateDirectory(Root + "/Locales"); AssetDatabase.Refresh();
                    AssetDatabase.CreateAsset(locale, Root + "/Locales/" + language.tag + ".asset");
                    Undo.RegisterCreatedObjectUndo(locale, "Create locale"); LocalizationEditorSettings.AddLocale(locale, true);
                }
                if (Addressables.FindAssetEntry(GuidOf(locale)) == null) LocalizationEditorSettings.AddLocale(locale, true);
                Remember(settings, locale, created, false);
                foreach (var collection in Collections(settings)) if (collection.GetTable(language.tag) == null) { collection.AddNewTable(language.tag); RegisterCollection(settings, collection); }
            }
            EditorUtility.SetDirty(settings); AssetDatabase.SaveAssets();
        }
        internal static void CreateTables(LocalizationSettings settings) {
            ApplyLanguages(settings);
            var locales = settings.languages.Where(l => l.enabled).Select(l => LocalizationEditorSettings.GetLocale(l.tag)).ToArray();
            if (Texts(settings) == null) {
                var collection = LocalizationEditorSettings.CreateStringTableCollection("GameText", Root + "/Tables", locales);
                Undo.RecordObject(settings, "Create GameText"); settings.stringCollection = collection.SharedData.TableCollectionNameGuid.ToString("N");
                RegisterCollection(settings, collection);
            }
            if (settings.assets.Count > 0 && Assets(settings) == null) {
                var collection = LocalizationEditorSettings.CreateAssetTableCollection("GameAssets", Root + "/Tables", locales);
                Undo.RecordObject(settings, "Create GameAssets"); settings.assetCollection = collection.SharedData.TableCollectionNameGuid.ToString("N");
                RegisterCollection(settings, collection);
            }
            EditorUtility.SetDirty(settings); AssetDatabase.SaveAssets();
        }
        internal static void AddText(LocalizationSettings settings) {
            if (Texts(settings) == null) throw new InvalidOperationException("Create GameText first.");
            Undo.RecordObject(settings, "Add text key");
            var key = new KeyDefinition { path = Unique("NewKey", settings.keys.Select(k => k.path)) };
            settings.keys.Add(key); CreateEntry(settings, key);
            EditorUtility.SetDirty(settings); DeferredSave.Request(settings);
        }
        internal static void CreateEntry(LocalizationSettings settings, KeyDefinition key) {
            var collection = Texts(settings);
            Undo.RecordObject(collection.SharedData, "Create text entry");
            var entry = collection.SharedData.AddKey(key.path); key.entry = entry.Id;
            entry.Metadata.AddMetadata(new LocalizationKeyMetadata { identity = key.id, context = key.context, schema = JsonUtility.ToJson(key) });
            foreach (var language in settings.languages.Where(l => l.enabled)) {
                var table = (StringTable)collection.GetTable(language.tag);
                Undo.RecordObject(table, "Create text entry"); table.AddEntry(key.entry, "").IsSmart = key.smart;
                EditorUtility.SetDirty(table); DeferredSave.Request(table);
            }
            EditorUtility.SetDirty(collection.SharedData); DeferredSave.Request(collection.SharedData);
        }
        internal static void AddAsset(LocalizationSettings settings, LocalizedAssetKind kind) {
            if (Addressables == null || LocalizationEditorSettings.ActiveLocalizationSettings == null) throw new InvalidOperationException("Create the Unity settings before adding localized assets.");
            RequireUserGroups();
            Undo.RecordObject(settings, "Add asset key");
            var key = new AssetDefinition { path = Unique("NewAsset", settings.assets.Select(k => k.path)), kind = kind };
            settings.assets.Add(key);
            if (Assets(settings) == null) CreateTables(settings);
            var collection = Assets(settings); Undo.RecordObject(collection.SharedData, "Create asset entry");
            var entry = collection.SharedData.AddKey(key.path); key.entry = entry.Id;
            entry.Metadata.AddMetadata(new LocalizationKeyMetadata { identity = key.id, schema = JsonUtility.ToJson(key) });
            EditorUtility.SetDirty(collection.SharedData); EditorUtility.SetDirty(settings); DeferredSave.Request(collection.SharedData); DeferredSave.Request(settings);
        }
        internal static void SetText(LocalizationSettings settings, KeyDefinition key, string tag, string value) {
            var table = (StringTable)Texts(settings).GetTable(tag) ?? throw new InvalidOperationException(LocalizationApply.Languages + " first.");
            Undo.RecordObject(table, "Edit translation");
            table.AddEntry(key.entry, value).IsSmart = key.smart;
            EditorUtility.SetDirty(table); DeferredSave.Request(table); LocalizationValidation.Invalidate();
        }
        internal static void SetAsset(LocalizationSettings settings, AssetDefinition key, string tag, Object asset) {
            if (asset != null && !AssetType(key.kind).IsInstanceOfType(asset)) throw new ArgumentException("The asset type does not match the key.");
            RequireUserGroups();
            var collection = Assets(settings); var table = (AssetTable)collection.GetTable(tag);
            Undo.RecordObject(settings, "Update localized asset ownership");
            var before = MappedAsset(table, key.entry, AssetType(key.kind));
            if (before != null && before != asset) {
                // Unity's replacement helper may unregister the previous entry; its other consumers are outside this pack.
                Undo.RecordObject(table, "Change localized asset mapping");
                var previous = table.GetEntry(key.entry);
                if (previous != null) previous.Address = "";
                EditorUtility.SetDirty(table);
            }
            if (asset == null) {
                Undo.RecordObject(table, "Clear localized asset mapping");
                table.RemoveEntry(key.entry); EditorUtility.SetDirty(table); DeferredSave.Request(table);
                LocalizationValidation.Invalidate(); return;
            }
            var entry = Addressables.FindAssetEntry(GuidOf(asset));
            var created = entry == null;
            if (created) Addressables.CreateOrMoveEntry(GuidOf(asset), Group(settings), false, true);
            collection.AddAssetToTable(table, key.entry, asset, true);
            // The table writes Data.Localized directly. The Address setter also clears the cached GUID and sub-asset.
            var mapped = table.GetEntry(key.entry);
            mapped.Address = mapped.Address;
            Remember(settings, asset, created, false);
            foreach (var saved in settings.entries.Where(e => e.guid == GuidOf(asset))) {
                var actual = Addressables.FindAssetEntry(saved.guid);
                if (actual != null) saved.labels = actual.labels.OrderBy(l => l, StringComparer.Ordinal).ToList();
            }
            EditorUtility.SetDirty(settings); DeferredSave.Request(settings); LocalizationValidation.Invalidate();
        }
        internal static bool RespectsUserGroups() {
            return LocalizationUserGroups.Respects(UnityEditor.Localization.Addressables.AddressableGroupRules.Instance);
        }
        private static void RequireUserGroups() {
            if (!RespectsUserGroups()) throw new InvalidOperationException("Localization Group Rules must preserve existing groups before changing pack content. Run RiseOn/Tools/Preserve Existing Addressables Groups to configure a copy of the active rules.");
        }
        internal static Type AssetType(LocalizedAssetKind kind) { return kind switch { LocalizedAssetKind.Sprite => typeof(Sprite), LocalizedAssetKind.TmpFont => typeof(TMPro.TMP_FontAsset), _ => typeof(Font) }; }
        internal static Object MappedAsset(AssetTable table, long entryId, Type type) {
            var value = table?.GetEntry(entryId)?.Address;
            if (string.IsNullOrEmpty(value)) return null;
            var separator = value.IndexOf('[');
            var guid = separator < 0 ? value : value.Substring(0, separator);
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (separator < 0) return AssetDatabase.LoadAssetAtPath(path, type);
            var name = value.Substring(separator + 1).TrimEnd(']');
            return AssetDatabase.LoadAllAssetsAtPath(path).FirstOrDefault(a => type.IsInstanceOfType(a) && a.name == name);
        }
        internal static void UseTableChanges(LocalizationSettings settings) {
            var collection = Texts(settings) ?? throw new InvalidOperationException("Restore the missing table collection from source control.");
            var errors = LocalizationValidation.MetadataErrors(settings).ToList();
            foreach (var key in settings.keys) {
                var entry = collection.SharedData.GetEntry(key.entry);
                if (entry?.Metadata.GetMetadata<LocalizationKeyMetadata>()?.identity != key.id) errors.Add(key.path + ": restore missing identity/schema metadata from source control.");
                var flags = settings.languages.Where(language => language.enabled).Select(language => (collection.GetTable(language.tag) as StringTable)?.GetEntry(key.entry)?.IsSmart).Distinct().ToArray();
                if (flags.Length is not 1 || flags[0] == null) errors.Add(key.path + ": restore missing entries and use the same Smart flag in every enabled locale before accepting table changes.");
            }
            var assets = Assets(settings);
            if (assets != null) foreach (var key in settings.assets) if (assets.SharedData.GetEntry(key.entry)?.Metadata.GetMetadata<LocalizationKeyMetadata>()?.identity != key.id) errors.Add(key.path + ": restore asset identity metadata.");
            if (errors.Count > 0) throw new InvalidOperationException(string.Join("\n", errors));
            Undo.RecordObject(settings, "Use table changes");
            foreach (var key in settings.keys) {
                var entry = collection.SharedData.GetEntry(key.entry);
                key.path = entry.Key; key.context = entry.Metadata.GetMetadata<LocalizationKeyMetadata>().context;
                key.smart = ((StringTable)collection.GetTable(settings.languages.First(language => language.enabled).tag)).GetEntry(key.entry).IsSmart;
            }
            if (assets != null) foreach (var key in settings.assets) {
                var entry = assets.SharedData.GetEntry(key.entry);
                key.path = entry.Key;
            }
            EditorUtility.SetDirty(settings); DeferredSave.Request(settings);
            // Acceptance is explicit: Apply still validates schema, code renames, and content.
            LocalizationValidation.Invalidate();
        }
        internal static void WriteSnapshot(LocalizationSettings settings) {
            Directory.CreateDirectory("UserSettings");
            File.WriteAllText("UserSettings/RiseOnLocalizationSchema.json", EditorJsonUtility.ToJson(settings), new UTF8Encoding(false));
        }
        internal static void Apply(LocalizationSettings settings) {
            foreach (var font in settings.presentationFonts) font.identity = font.asset != null ? GuidOf(font.asset) : null;
            var errors = LocalizationValidation.DataErrors(settings).Concat(LocalizationValidation.IntegrationErrors(settings, false)).Concat(LocalizationValidation.BindingErrors(true)).ToArray();
            if (errors.Length > 0) throw new InvalidOperationException(string.Join("\n", errors));
            LocalizationRename.Validate(settings);
            LocalOwnerIntegration.ConfigureBeforeApply(settings);
            var input = AuthoringSchema.Encode(settings);
            if (!settings.output.StartsWith("Assets/", StringComparison.Ordinal) || !settings.output.EndsWith(".RiseOnLocalizationGenerator.additionalfile", StringComparison.Ordinal) || settings.output.Contains("..")) throw new InvalidOperationException("Choose an additionalfile under Assets with the generator suffix.");
            LocalizationShapingBuild.Prepare();
            if (LocalizationShapingBuild.Required()) LocalizationFontData.Prepare();
            Undo.RecordObject(settings, LocalizationApply.Label);
            var previousRows = (settings.appliedSchema ?? "").Split('\n').Where(l => l.Length > 0).Select(l => l.Split('|')).ToArray();
            foreach (var removed in previousRows.Where(r => r[0] is "T" or "A")) {
                var exists = removed[0] is "T" ? settings.keys.Any(k => k.id == removed[1]) : settings.assets.Any(k => k.id == removed[1]);
                if (exists) continue;
                var collection = removed[0] is "T" ? (LocalizationTableCollection)Texts(settings) : Assets(settings);
                Undo.RecordObject(collection.SharedData, "Delete unused localization entry");
                foreach (var table in collection.Tables) Undo.RecordObject(table.asset, "Delete unused localization entry");
                collection.RemoveEntry(long.Parse(removed[2], System.Globalization.CultureInfo.InvariantCulture));
                EditorUtility.SetDirty(collection.SharedData);
                foreach (var table in collection.Tables) EditorUtility.SetDirty(table.asset);
            }
            foreach (var key in settings.keys) {
                var shared = Texts(settings).SharedData;
                Undo.RecordObject(shared, LocalizationApply.TextSchema); shared.RenameKey(key.entry, key.path);
                var metadata = shared.GetEntry(key.entry).Metadata.GetMetadata<LocalizationKeyMetadata>();
                metadata.context = key.context; metadata.schema = JsonUtility.ToJson(key);
                EditorUtility.SetDirty(shared);
            }
            foreach (var key in settings.assets) {
                var shared = Assets(settings).SharedData;
                Undo.RecordObject(shared, LocalizationApply.AssetSchema); shared.RenameKey(key.entry, key.path);
                var metadata = shared.GetEntry(key.entry).Metadata.GetMetadata<LocalizationKeyMetadata>();
                metadata.schema = JsonUtility.ToJson(key); EditorUtility.SetDirty(shared);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(settings.output));
            File.WriteAllText(settings.output, input, new UTF8Encoding(false));
            LocalizationCodeGeneration.Write(settings, input);
            AssetDatabase.ImportAsset(LocalizationCodeGeneration.Output(settings));
            foreach (var collection in Collections(settings)) {
                if (collection.SharedData) AssetDatabase.SaveAssetIfDirty(collection.SharedData);
                foreach (var table in collection.Tables) AssetDatabase.SaveAssetIfDirty(table.asset);
            }
            AssetDatabase.ImportAsset(settings.output);
            settings.appliedSchema = input;
            settings.appliedContent = ContentHash(settings);
            settings.appliedIntegration = IntegrationHash(settings);
            settings.appliedCode = CodeHash(settings);
            LocalOwnerIntegration.PrepareAfterApply(settings);
            WriteSnapshot(settings);
            EditorUtility.SetDirty(settings); AssetDatabase.SaveAssetIfDirty(settings);
            UnityEditor.Compilation.CompilationPipeline.RequestScriptCompilation(); LocalizationValidation.Invalidate();
        }
        internal static bool IsPending(LocalizationSettings settings) {
            return LocalOwnerIntegration.IsPending(settings) || settings.presentationFonts.Any(root => root.asset == null || root.identity != GuidOf(root.asset)) || settings.appliedSchema != AuthoringSchema.Encode(settings) || !GeneratedText.Matches(settings.output, settings.appliedSchema);
        }
        internal static bool Changed(LocalizationSettings settings, string entrySnapshot) {
            if (entrySnapshot == null) return true;
            var previous = ScriptableObject.CreateInstance<LocalizationSettings>();
            try {
                EditorJsonUtility.FromJsonOverwrite(entrySnapshot, previous);
                return previous.localFontOwnership != settings.localFontOwnership || previous.output != settings.output || !previous.presentationFonts.Select(root => root.asset).SequenceEqual(settings.presentationFonts.Select(root => root.asset)) || AuthoringSchema.Encode(previous) != AuthoringSchema.Encode(settings);
            } finally { Object.DestroyImmediate(previous); }
        }
        internal static void Discard(LocalizationSettings settings, string entrySnapshot) {
            if (!string.IsNullOrEmpty(settings.appliedSchema) && File.Exists("UserSettings/RiseOnLocalizationSchema.json")) { Revert(settings); return; }
            if (entrySnapshot == null) throw new InvalidOperationException("No declaration snapshot exists. Keep the edits and use " + LocalizationApply.Label + " from the page.");
            RestoreDeclarations(settings, entrySnapshot);
        }
        private static void RestoreDeclarations(LocalizationSettings settings, string snapshot) {
            var previous = ScriptableObject.CreateInstance<LocalizationSettings>();
            try {
                EditorJsonUtility.FromJsonOverwrite(snapshot, previous);
                if ((previous.appliedSchema ?? "") != (settings.appliedSchema ?? "")) throw new InvalidOperationException("The local snapshot does not match the generated revision.");
                Undo.RecordObject(settings, "Revert localization schema");
                settings.keys = previous.keys; settings.assets = previous.assets; settings.languages = previous.languages;
                settings.source = previous.source; settings.generatedNamespace = previous.generatedNamespace; settings.output = previous.output;
                settings.presentationScripts = previous.presentationScripts; settings.presentationFonts = previous.presentationFonts;
                settings.localFontOwnership = previous.localFontOwnership;
                EditorUtility.SetDirty(settings); DeferredSave.Request(settings); LocalizationValidation.Invalidate();
            } finally { Object.DestroyImmediate(previous); }
        }
        internal static void Revert(LocalizationSettings settings) {
            const string path = "UserSettings/RiseOnLocalizationSchema.json";
            if (!File.Exists(path)) throw new InvalidOperationException("No local schema snapshot exists. Use " + LocalizationApply.Label + " first.");
            RestoreDeclarations(settings, File.ReadAllText(path));
        }
        internal static void RepairEntries(LocalizationSettings settings) {
            var group = Group(settings);
            Undo.RecordObject(group, "Repair Localization Entries");
            var schema = group.GetSchema<BundledAssetGroupSchema>();
            Undo.RecordObject(schema, "Repair local group schema");
            schema.IncludeInBuild = true;
            schema.BuildPath.SetVariableByName(Addressables, AddressableAssetSettings.kLocalBuildPath);
            schema.LoadPath.SetVariableByName(Addressables, AddressableAssetSettings.kLocalLoadPath);
            EditorUtility.SetDirty(schema);
            foreach (var saved in settings.entries.Where(e => e.created)) {
                var expectedGroup = Addressables.groups.FirstOrDefault(g => g != null && g.Guid == saved.group) ?? group;
                Undo.RecordObject(expectedGroup, "Repair Localization Entries");
                var previousGroup = Addressables.FindAssetEntry(saved.guid)?.parentGroup;
                if (previousGroup != null && previousGroup != expectedGroup) Undo.RecordObject(previousGroup, "Restore Localization entry group");
                var entry = Addressables.CreateOrMoveEntry(saved.guid, expectedGroup, false, true);
                entry.address = saved.address;
                foreach (var label in entry.labels.Except(saved.labels).ToArray()) entry.SetLabel(label, false);
                foreach (var label in saved.labels) entry.SetLabel(label, true, true);
                saved.group = expectedGroup.Guid;
            }
            EditorUtility.SetDirty(settings); AssetDatabase.SaveAssets(); LocalizationValidation.Invalidate();
        }
        internal static AddressableAssetGroup Group(LocalizationSettings settings) {
            var group = Addressables.groups.FirstOrDefault(g => g != null && g.Guid == settings.groupGuid);
            if (group != null) return group;
            group = Addressables.CreateGroup("RiseOn Localization", false, false, false, null, typeof(BundledAssetGroupSchema), typeof(ContentUpdateGroupSchema));
            var schema = group.GetSchema<BundledAssetGroupSchema>();
            schema.BuildPath.SetVariableByName(Addressables, AddressableAssetSettings.kLocalBuildPath);
            schema.LoadPath.SetVariableByName(Addressables, AddressableAssetSettings.kLocalLoadPath);
            Undo.RecordObject(settings, "Create Localization group"); settings.groupGuid = group.Guid;
            EditorUtility.SetDirty(settings); return group;
        }
        private static void RegisterCollection(LocalizationSettings settings, LocalizationTableCollection collection) {
            Remember(settings, collection.SharedData, true, true);
            foreach (var table in collection.Tables) { Remember(settings, table.asset, true, true); LocalizationEditorSettings.SetPreloadTableFlag(table.asset, false, true); }
        }
        private static void Remember(LocalizationSettings settings, Object asset, bool created, bool move) {
            var guid = GuidOf(asset); var entry = Addressables.FindAssetEntry(guid);
            if (entry == null) throw new InvalidOperationException("Unity did not register " + AssetDatabase.GetAssetPath(asset));
            var previous = settings.entries.FirstOrDefault(e => e.guid == guid);
            if (previous != null) {
                foreach (var label in entry.labels) if (!previous.labels.Contains(label)) previous.labels.Add(label);
                return;
            }
            if (move || created) entry = Addressables.CreateOrMoveEntry(guid, Group(settings), false, true);
            Undo.RecordObject(settings, "Register localization entry");
            settings.entries.Add(new OwnedEntry { guid = guid, group = entry.parentGroup.Guid, address = entry.address, labels = entry.labels.OrderBy(l => l, StringComparer.Ordinal).ToList(), created = created });
            EditorUtility.SetDirty(settings);
        }
        internal static IEnumerable<LocalizationTableCollection> Collections(LocalizationSettings settings) {
            if (Texts(settings) is { } texts) yield return texts;
            if (Assets(settings) is { } assets) yield return assets;
        }
        internal static string ContentHash(LocalizationSettings settings) {
            var values = new List<string>();
            foreach (var collection in Collections(settings)) {
                values.Add(EditorJsonUtility.ToJson(collection.SharedData));
                foreach (var table in collection.Tables.OrderBy(t => t.asset.LocaleIdentifier.Code, StringComparer.Ordinal)) values.Add(EditorJsonUtility.ToJson(table.asset));
            }
            return Hash(string.Join("\n", values));
        }
        /// <summary>State of the assets the tables point to. Editing one needs new content, not a new Apply.</summary>
        internal static string AssetHash(LocalizationSettings settings) {
            var values = new List<string>();
            if (Assets(settings) is { } assetCollection) foreach (var table in assetCollection.AssetTables.OrderBy(t => t.LocaleIdentifier.Code, StringComparer.Ordinal)) foreach (var entry in table.Values.OrderBy(e => e.KeyId)) {
                var value = entry.Guid;
                if (string.IsNullOrEmpty(value)) continue;
                var separator = value.IndexOf('['); var guid = separator < 0 ? value : value.Substring(0, separator);
                values.Add(guid + AssetStamp(AssetDatabase.GUIDToAssetPath(guid)));
            }
            return Hash(string.Join("\n", values));
        }
        /// <summary>State of one asset, as its author left it. TextMesh Pro fills a dynamic font in Play mode and empties it on every Player build,
        /// so the glyphs and atlas of such a font say nothing about an edit.</summary>
        internal static string AssetStamp(string path) {
            var font = AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(TMP_FontAsset) ? AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path) : null;
            if (!font || font.atlasPopulationMode is AtlasPopulationMode.Static) return AssetDatabase.GetAssetDependencyHash(path).ToString();
            var source = AssetDatabase.GetAssetPath(font.sourceFontFile);
            return string.Join("|", font.atlasPopulationMode, font.atlasRenderMode, font.atlasWidth, font.atlasHeight, font.atlasPadding, font.isMultiAtlasTexturesEnabled,
                source, AssetDatabase.GetAssetDependencyHash(source), JsonUtility.ToJson(font.faceInfo), JsonUtility.ToJson(font.creationSettings),
                font.boldStyle, font.boldSpacing, font.normalStyle, font.normalSpacingOffset, font.italicStyle, font.tabSize,
                font.material ? EditorJsonUtility.ToJson(font.material) : "",
                string.Join(",", font.fallbackFontAssetTable?.Select(GuidOf) ?? Array.Empty<string>()),
                string.Join(",", font.fontWeightTable?.Select(pair => GuidOf(pair.regularTypeface) + ":" + GuidOf(pair.italicTypeface)) ?? Array.Empty<string>()));
        }
        internal static string IntegrationHash(LocalizationSettings settings) {
            return Hash(string.Join("\n", settings.entries.OrderBy(e => e.guid, StringComparer.Ordinal).Select(e => {
                var actual = Addressables?.FindAssetEntry(e.guid);
                var schema = actual?.parentGroup.GetSchema<BundledAssetGroupSchema>();
                return e.guid + "|" + actual?.parentGroup.Guid + "|" + actual?.address + "|" + (actual == null ? "" : string.Join(",", actual.labels.OrderBy(l => l, StringComparer.Ordinal))) + "|" + (schema == null ? "missing" : EditorJsonUtility.ToJson(schema) + "|" + schema.BuildPath.GetValue(Addressables) + "|" + schema.LoadPath.GetValue(Addressables));
            })));
        }
        internal static string GuidOf(Object value) { return value == null ? null : AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(value)); }
        // Hashes the CRLF text Emit.cs writes, whatever line endings Git gave the file.
        internal static string CodeHash(LocalizationSettings settings) => Hash(GeneratedText.Read(LocalizationCodeGeneration.Output(settings)).Replace("\n", "\r\n"));
        internal static string Hash(string text) { using var hash = SHA256.Create(); return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", ""); }
        private static string Unique(string stem, IEnumerable<string> names) {
            var set = new HashSet<string>(names); var index = 1;
            while (set.Contains(stem + index)) index++;
            return stem + index;
        }
    }
}
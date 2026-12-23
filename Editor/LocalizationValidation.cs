using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using RiseOn.Core.Editor;
using UnityEditor;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Components;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using Backend = UnityEngine.Localization.Settings.LocalizationSettings;

namespace RiseOn.Localization.Editor {
    [InitializeOnLoad]
    internal static class LocalizationValidation {
        private static List<SettingsIssue> cached;
        internal static long Revision { get; private set; }
        static LocalizationValidation() {
            EditorApplication.projectChanged += Invalidate;
            Undo.undoRedoPerformed += Invalidate;
            UnityEditor.AddressableAssets.Settings.AddressableAssetSettings.OnModificationGlobal += (_, _, _) => Invalidate();
            // The full validation reads every table and font, too slow for each Play. Boot reports a stale catalog itself.
            PlayCheck.Register("Localization", "Project/RiseOn/Localization", () => LocalizationAuthoring.Find() == null ? new[] { "Create Localization settings." } : Array.Empty<string>());
        }
        internal static void Invalidate() { cached = null; unchecked { ++Revision; } }
        internal static IReadOnlyList<SettingsIssue> Issues(LocalizationSettings settings, bool fresh = false) {
            if (!fresh && cached != null) return cached;
            var issues = new List<SettingsIssue>();
            if (settings == null) {
                issues.Add(new SettingsIssue(BuildTarget.NoTarget, true, "Create Localization settings. Setup creates only this pack's catalog and local group after explicit actions.", "Create settings", LocalizationAuthoring.CreateSettings).WithIdentity("settings-missing", "catalog", "Create Localization catalog settings."));
                return fresh ? issues : cached = issues;
            }
            if (LocalizationAuthoring.SettingsAssets().Count() is not 1) issues.Add(new SettingsIssue(BuildTarget.NoTarget, true, "Multiple Localization catalog settings exist. Keep one runtime catalog before building.", "Select catalog", () => Selection.activeObject = settings).WithIdentity("settings-multiple", "catalog", "Keep one Localization runtime catalog."));
            if (AssetDatabase.GetAssetPath(settings) is not LocalizationAuthoring.SettingsPath) issues.Add(new SettingsIssue(BuildTarget.NoTarget, true, "The catalog settings must use the canonical Resources path so Localization Boot loads this asset.", "Move settings", () => LocalizationAuthoring.MoveSettings(settings)).WithIdentity("settings-path", "catalog", "Move the catalog to the canonical Resources location."));
            try { LocalizationNativeBuild.Validate(settings); }
            catch (BuildFailedException cause) { issues.Add(new SettingsIssue(BuildTarget.NoTarget, true, cause.Message, "Configure Native Languages", () => LocalizationNativeBuild.Configure(settings)).WithIdentity("native-languages", "catalog", "Review and configure native language declarations.")); }
            if (LocalizationAuthoring.Addressables == null) issues.Add(new SettingsIssue(BuildTarget.NoTarget, true, "Unity Addressables settings are missing. Creating them uses Unity's default local profile; existing game settings are retained.", "Create Addressables Settings", LocalizationAuthoring.CreateAddressables).WithIdentity("addressables-missing", "catalog", "Create Unity Addressables settings."));
            if (LocalizationEditorSettings.ActiveLocalizationSettings == null) issues.Add(new SettingsIssue(BuildTarget.NoTarget, true, "Unity Localization Settings are missing.", "Create Localization Settings", LocalizationAuthoring.CreateBackend).WithIdentity("backend-missing", "catalog", "Create Unity Localization settings."));
            foreach (var error in IntegrationErrors(settings)) {
                if (error.Contains("Localization Group Rules")) issues.Add(new SettingsIssue(BuildTarget.NoTarget, true, error, "Preserve Existing Groups", LocalizationUserGroups.PreserveExistingGroups).WithPrivateIdentity("integration-groups", "Review existing Localization group ownership."));
                else if (error.Contains("Repair Localization Entries")) issues.Add(new SettingsIssue(BuildTarget.NoTarget, true, error, "Repair Localization Entries", () => LocalizationAuthoring.RepairEntries(settings)).WithPrivateIdentity("integration-entries", "Review and repair Localization entries."));
                else if (error.Contains("Configure Localization")) issues.Add(new SettingsIssue(BuildTarget.NoTarget, true, error, "Configure Localization", () => LocalizationAuthoring.ConfigureBackend(settings)).WithPrivateIdentity("integration-backend", "Review Localization backend configuration."));
                else issues.Add(new SettingsIssue(BuildTarget.NoTarget, true, error, "Open Addressables Settings", () => EditorApplication.ExecuteMenuItem("Window/Asset Management/Addressables/Groups")).WithPrivateIdentity("integration-settings", "Review Addressables integration settings."));
            }
            if (LocalizationAuthoring.Texts(settings) == null) issues.Add(new SettingsIssue(BuildTarget.NoTarget, true, "GameText is missing. Restore deleted tables from source control. Create Tables is for a new catalog.", "Create Tables", () => LocalizationAuthoring.CreateTables(settings)).WithIdentity("texts-missing", "catalog", "Restore or create the text table collection."));
            foreach (var error in DataErrors(settings)) {
                if (error.Contains("schema metadata")) issues.Add(new SettingsIssue(BuildTarget.NoTarget, true, error, "Select Shared Table Data", () => Selection.activeObject = LocalizationAuthoring.Collections(settings).Select(collection => collection.SharedData).FirstOrDefault(shared => error.Contains(AssetDatabase.GetAssetPath(shared)))).WithPrivateIdentity("data-metadata", "Restore shared table schema metadata."));
                else if (error.Contains(LocalizationApply.Languages)) issues.Add(new SettingsIssue(BuildTarget.NoTarget, true, error, LocalizationApply.Languages, () => LocalizationAuthoring.ApplyLanguages(settings)).WithPrivateIdentity("data-languages", "Run " + LocalizationApply.Languages + " to update the declared language list."));
                else if (error.Contains("missing glyph") && error.Contains("legacy font")) issues.Add(new SettingsIssue(BuildTarget.NoTarget, true, error, fieldAsset: settings, fieldPath: "assets").WithPrivateIdentity("data-legacy-glyph", "Review legacy font coverage."));
                else if (error.Contains("missing glyph")) issues.Add(new SettingsIssue(BuildTarget.NoTarget, true, error, "Open Font Asset Creator", () => EditorApplication.ExecuteMenuItem("Window/TextMeshPro/Font Asset Creator")).WithPrivateIdentity("data-glyph", "Review font glyph coverage."));
                else issues.Add(new SettingsIssue(BuildTarget.NoTarget, true, error, fieldAsset: settings, fieldPath: "keys").WithPrivateIdentity("data-catalog", "Review catalog declarations, translations and asset mappings."));
            }
            if (!string.IsNullOrEmpty(settings.appliedContent) && settings.appliedContent != LocalizationAuthoring.ContentHash(settings)) issues.Add(new SettingsIssue(BuildTarget.NoTarget, true, "Unity table/content values changed since " + LocalizationApply.Label + ", including edits or CSV/XLIFF imports. Use table changes reads the current keys by identity, then Preview renames and " + LocalizationApply.Label + ". Values are never restored from a second catalog.", "Use table changes", () => LocalizationAuthoring.UseTableChanges(settings)).WithIdentity("content-changed", "catalog", "Review table changes and apply the catalog."));
            foreach (var error in LocalOwnerIntegration.Errors(settings)) issues.Add(LocalOwnershipIssue(settings, error));
            if (settings.appliedSchema != AuthoringSchema.Encode(settings) || !File.Exists(settings.output) || File.ReadAllText(settings.output) != settings.appliedSchema) issues.Add(new SettingsIssue(BuildTarget.NoTarget, true, "Generated declarations are stale or edited. Preview renames before " + LocalizationApply.Label + ".", LocalizationApply.Label, () => LocalizationAuthoring.Apply(settings)).WithIdentity("schema-stale", "catalog", "Review and regenerate catalog declarations."));
            if (!File.Exists(LocalizationCodeGeneration.Output(settings)) || settings.appliedCode != LocalizationAuthoring.Hash(File.ReadAllText(LocalizationCodeGeneration.Output(settings)))) issues.Add(new SettingsIssue(BuildTarget.NoTarget, true, "Generated C# is missing or modified. " + LocalizationApply.Label + " explicitly to regenerate it after reviewing the schema.", LocalizationApply.Label, () => LocalizationAuthoring.Apply(settings)).WithIdentity("code-stale", "catalog", "Review and regenerate catalog C# declarations."));
            return fresh ? issues : cached = issues;
        }
        // Keep private asset paths in the local UI while allowing read-only AI collection.
        internal static SettingsIssue LocalOwnershipIssue(LocalizationSettings settings, string error) =>
            new SettingsIssue(BuildTarget.NoTarget, true, error, LocalizationApply.Label, () => LocalizationAuthoring.Apply(settings))
                .WithPrivateIdentity("local-font-ownership", "Review prepared local font ownership and apply the catalog explicitly.");
        internal static IEnumerable<string> DataErrors(LocalizationSettings settings) {
            var errors = new List<string>();
            if (settings == null) { errors.Add("Create Localization settings."); return errors; }
            errors.AddRange(MetadataErrors(settings));
            if ((settings.presentationScripts & ~(PresentationScripts.Arabic | PresentationScripts.Hebrew | PresentationScripts.Thai)) != 0) errors.Add("Choose supported presentation scripts only.");
            errors.AddRange(LocalizationPresentationBuild.DeclarationErrors(settings));
            var identities = settings.keys.Select(k => k.id).Concat(settings.assets.Select(k => k.id)).Concat(settings.languages.Select(l => l.id)).ToArray();
            if (identities.Any(id => !Guid.TryParseExact(id, "N", out _)) || identities.Distinct().Count() != identities.Length) errors.Add("Identity GUIDs must be valid and unique.");
            if (!settings.generatedNamespace.Split('.').All(Identifier)) errors.Add("Generated namespace contains an invalid C# identifier.");
            ValidateSymbols(settings.keys.Select(k => k.path), "TextKeys", errors); ValidateSymbols(settings.assets.Select(k => k.path), "AssetKeys", errors);
            ValidateSymbols(settings.languages.Select(l => l.symbol), "Languages", errors);
            if (settings.languages.Any(l => !Identifier(l.symbol))) errors.Add("Language code names must be single C# identifiers.");
            var types = new HashSet<string>(StringComparer.Ordinal) { "TextKeys", "Languages", "AssetKeys" };
            foreach (var key in settings.keys.Where(k => k.args.Count > 0)) if (!types.Add(key.path.Replace("/", "") + "Args")) errors.Add(key.path + ": generated args type collides.");
            var tags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var language in settings.languages) {
                try { LocalePolicy.Normalize(language.tag); CultureInfo.GetCultureInfo(language.tag); }
                catch (Exception error) { errors.Add(language.tag + ": " + error.Message); }
                if (!tags.Add(language.tag)) errors.Add("Duplicate language tag: " + language.tag);
                if (!language.enabled) continue;
                try { _ = new CldrProvider(language.tag); }
                catch (Exception cause) { errors.Add(language.tag + ": " + cause.Message); }
                if (LocalizationEditorSettings.GetLocale(language.tag) == null) errors.Add(language.tag + ": " + LocalizationApply.Languages + " to add the locale to Unity AvailableLocales.");
            }
            if (!settings.languages.Any(l => l.enabled && string.Equals(l.tag, settings.source, StringComparison.OrdinalIgnoreCase))) errors.Add("The source language must be enabled.");
            var texts = LocalizationAuthoring.Texts(settings);
            if (texts != null) {
                var ids = new HashSet<long>();
                foreach (var key in settings.keys) {
                    var shared = texts.SharedData.GetEntry(key.entry);
                    if (!ids.Add(key.entry) || shared == null || shared.Metadata.GetMetadata<LocalizationKeyMetadata>()?.identity != key.id) { errors.Add(key.path + ": text identity / numeric entry mapping is missing or duplicated. Restore metadata from source control."); continue; }
                    if (key.args.Any(a => !Identifier(a.name) || a.name is "Write" || a.name == key.path.Replace("/", "") + "Args" || !Guid.TryParseExact(a.id, "N", out _)) || key.args.Select(a => a.name).Distinct().Count() != key.args.Count || key.args.Select(a => a.id).Distinct().Count() != key.args.Count) errors.Add(key.path + ": argument names and identities must be unique, valid, and not conflict with generated members.");
                    foreach (var language in settings.languages.Where(l => l.enabled)) {
                        var table = texts.GetTable(language.tag) as StringTable; var entry = table?.GetEntry(key.entry);
                        if (entry == null) { errors.Add($"{key.path} / {language.tag}: missing translation entry."); continue; }
                        try { MessageValidation.Validate(key, entry.LocalizedValue, language.tag, entry.IsSmart); }
                        catch (Exception error) { errors.Add($"{key.path} / {language.tag}: {error.Message}"); }
                    }
                }
                var appliedIds = AppliedEntryIds(settings, "T");
                if (texts.SharedData.Entries.Any(e => !ids.Contains(e.Id) && !appliedIds.Contains(e.Id))) errors.Add("GameText has undeclared entries. Declare keys through Localization settings or restore the schema metadata; " + LocalizationApply.Label + " cannot infer identity from a name.");
            }
            var assets = LocalizationAuthoring.Assets(settings);
            if (settings.assets.Count > 0 && assets == null) errors.Add("Create GameAssets to map font/sprite keys.");
            if (assets != null) {
                var ids = new HashSet<long>();
                foreach (var key in settings.assets) {
                    var applied = (settings.appliedSchema ?? "").Split('\n').Select(row => row.Split('|')).FirstOrDefault(row => row.Length > 4 && row[0] is "A" && row[1] == key.id);
                    if (applied != null && applied[4] != ((int)key.kind).ToString(CultureInfo.InvariantCulture)) errors.Add(key.path + ": asset type is immutable; create a new key identity and migrate its consumers.");
                    var shared = assets.SharedData.GetEntry(key.entry);
                    if (!ids.Add(key.entry) || shared?.Metadata.GetMetadata<LocalizationKeyMetadata>()?.identity != key.id) errors.Add(key.path + ": asset identity / numeric entry mapping is missing or duplicated.");
                    foreach (var language in settings.languages.Where(l => l.enabled)) {
                        var asset = LocalizationAuthoring.MappedAsset(assets.GetTable(language.tag) as AssetTable, key.entry, LocalizationAuthoring.AssetType(key.kind));
                        if (asset == null) { errors.Add($"{key.path} / {language.tag}: choose a {key.kind} asset."); continue; }
                        var entry = LocalizationAuthoring.Addressables?.FindAssetEntry(LocalizationAuthoring.GuidOf(asset));
                        if (entry == null || !Local(entry.parentGroup.GetSchema<BundledAssetGroupSchema>())) errors.Add($"{key.path} / {language.tag}: Choose Local Asset; remote or excluded mappings are not supported.");
                        if (asset is TMPro.TMP_FontAsset or Font && texts?.GetTable(language.tag) is StringTable table) FontErrors(settings, table, language.tag, asset, errors);
                    }
                }
                var appliedIds = AppliedEntryIds(settings, "A");
                if (assets.SharedData.Entries.Any(e => !ids.Contains(e.Id) && !appliedIds.Contains(e.Id))) errors.Add("GameAssets has undeclared entries.");
            }
            return errors;
        }
        internal static IEnumerable<string> MetadataErrors(LocalizationSettings settings) {
            var errors = new List<string>();
            var rows = (settings.appliedSchema ?? "").Split('\n').Where(row => row.Length > 0).Select(row => row.Split('|')).ToArray();
            var snapshot = ScriptableObject.CreateInstance<LocalizationSettings>();
            try {
                foreach (var row in rows.Where(row => row[0] is "T" or "A")) {
                    var collection = row[0] is "T" ? (UnityEditor.Localization.LocalizationTableCollection)LocalizationAuthoring.Texts(settings) : LocalizationAuthoring.Assets(settings);
                    var metadata = collection?.SharedData.GetEntry(long.Parse(row[2], CultureInfo.InvariantCulture))?.Metadata.GetMetadata<LocalizationKeyMetadata>();
                    try {
                        if (metadata?.identity != row[1] || string.IsNullOrWhiteSpace(metadata.schema)) throw new FormatException("missing identity or schema metadata");
                        snapshot.keys.Clear(); snapshot.assets.Clear();
                        if (row[0] is "T") snapshot.keys.Add(JsonUtility.FromJson<KeyDefinition>(metadata.schema));
                        else snapshot.assets.Add(JsonUtility.FromJson<AssetDefinition>(metadata.schema));
                        var actual = AuthoringSchema.Encode(snapshot).Split('\n').Where(line => line.StartsWith("T|", StringComparison.Ordinal) || line.StartsWith("R|", StringComparison.Ordinal) || line.StartsWith("A|", StringComparison.Ordinal));
                        var expected = rows.Where(other => other.Length > 1 && other[1] == row[1] && other[0] is "T" or "R" or "A").Select(other => string.Join("|", other));
                        if (!actual.SequenceEqual(expected)) throw new FormatException("schema metadata differs from the applied snapshot");
                    } catch (Exception cause) { errors.Add(AssetDatabase.GetAssetPath(collection?.SharedData) + " / " + row[3] + ": " + cause.Message + ". Restore shared table schema metadata from source control before Use table changes or " + LocalizationApply.Label + "."); }
                }
            } finally { UnityEngine.Object.DestroyImmediate(snapshot); }
            return errors;
        }
        internal static IEnumerable<string> IntegrationErrors(LocalizationSettings settings, bool checkFingerprint = true) {
            var errors = new List<string>();
            if (checkFingerprint) errors.AddRange(LocalizationPresentationBuild.Errors(settings));
            var backend = LocalizationEditorSettings.ActiveLocalizationSettings;
            var addressables = LocalizationAuthoring.Addressables;
            if (backend == null || addressables == null) return errors;
            if (!LocalizationAuthoring.RespectsUserGroups()) errors.Add("Localization Group Rules must preserve existing groups for locales, tables, assets and resource tables. Select Preserve Existing Groups to configure a copy of the active rules.");
            if (settings.backendGuid != LocalizationAuthoring.GuidOf(backend) || settings.addressablesGuid != LocalizationAuthoring.GuidOf(addressables)) errors.Add("Unity settings references differ from Setup. Review and Configure Localization to accept the original settings references.");
            if (Backend.InitializeSynchronously || backend.GetStartupLocaleSelectors().Any(s => s is PlayerPrefLocaleSelector or SystemLocaleSelector) || backend.GetStartupLocaleSelectors().FirstOrDefault() is not SpecificLocaleSelector source || !string.Equals(source.LocaleId.Code, settings.source, StringComparison.OrdinalIgnoreCase)) errors.Add("Configure Localization diff: asynchronous initialization; remove PlayerPrefs/System startup selectors; select the source only during backend initialization. LocalizationSdk negotiates the saved selection.");
            var smart = backend.GetStringDatabase().SmartFormatter.Settings;
            if (smart.FormatErrorAction is not UnityEngine.Localization.SmartFormat.Core.Settings.ErrorAction.ThrowError || smart.ParseErrorAction is not UnityEngine.Localization.SmartFormat.Core.Settings.ErrorAction.ThrowError) errors.Add("Configure Localization diff: Smart parse/format errors must throw, so errors cannot become success text.");
            var ownGroup = addressables.groups.FirstOrDefault(g => g != null && g.Guid == settings.groupGuid);
            if (ownGroup == null || !Local(ownGroup.GetSchema<BundledAssetGroupSchema>())) errors.Add("Repair Localization Entries: the owned group is missing, remote, or excluded from build.");
            foreach (var saved in settings.entries) {
                var entry = addressables.FindAssetEntry(saved.guid);
                if (entry == null || entry.parentGroup.Guid != saved.group || entry.address != saved.address || !saved.labels.All(l => entry.labels.Contains(l)) || saved.created && entry.labels.Count != saved.labels.Count) errors.Add($"{AssetDatabase.GUIDToAssetPath(saved.guid)}: entry drift; expected group={saved.group}, address={saved.address}, labels={string.Join(",", saved.labels)}; actual={entry?.parentGroup.Name}/{entry?.address}/{(entry == null ? "missing" : string.Join(",", entry.labels))}. {(saved.created ? "Repair Localization Entries" : "Open Addressables Settings and restore the game-owned entry")}.");
            }
            foreach (var collection in LocalizationAuthoring.Collections(settings)) foreach (var table in collection.Tables) {
                if (addressables.FindAssetEntry(LocalizationAuthoring.GuidOf(table.asset)) == null) continue;
                if (LocalizationEditorSettings.GetPreloadTableFlag(table.asset)) errors.Add(AssetDatabase.GetAssetPath(table.asset) + ": own table preload must be disabled; Boot explicitly preloads the candidate locale. Configure Localization to clear only this flag.");
            }
            if (checkFingerprint && !string.IsNullOrEmpty(settings.appliedIntegration) && settings.appliedIntegration != LocalizationAuthoring.IntegrationHash(settings) && errors.Count is 0) errors.Add("Addressables group schema changed since " + LocalizationApply.Label + ". Review the local group diff and " + LocalizationApply.Label + " explicitly after validating its build paths.");
            return errors;
        }
        private static bool Local(BundledAssetGroupSchema schema) {
            if (schema == null || !schema.IncludeInBuild) return false;
            var value = schema.LoadPath.GetValue(LocalizationAuthoring.Addressables);
            return !value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !value.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        }
        private static HashSet<long> AppliedEntryIds(LocalizationSettings settings, string kind) {
            return (settings.appliedSchema ?? "").Split('\n').Select(l => l.Split('|')).Where(r => r.Length > 2 && r[0] == kind).Select(r => long.Parse(r[2], CultureInfo.InvariantCulture)).ToHashSet();
        }
        private static bool Identifier(string name) { return name != null && Regex.IsMatch(name, "^[A-Za-z_][A-Za-z0-9_]*$") && !keywords.Contains(name); }
        private static readonly HashSet<string> keywords = new("abstract as base bool break byte case catch char checked class const continue decimal default delegate do double else enum event explicit extern false finally fixed float for foreach goto if implicit in int interface internal is lock long namespace new null object operator out override params private protected public readonly ref return sbyte sealed short sizeof stackalloc static string struct switch this throw true try typeof uint ulong unchecked unsafe ushort using virtual void volatile while record init with".Split(' '));
        private static void ValidateSymbols(IEnumerable<string> paths, string root, ICollection<string> errors) {
            var list = paths.ToArray(); var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var path in list) {
                var parts = (path ?? "").Split('/');
                if (parts.Any(p => !Identifier(p)) || !seen.Add(path) || parts[0] == root || parts.Skip(1).Where((p, i) => p == parts[i]).Any()) errors.Add(root + ": invalid, duplicate, or containing-type symbol: " + path);
                if (list.Any(other => other != path && other?.StartsWith(path + "/", StringComparison.Ordinal) is true)) errors.Add(root + ": class/leaf collision at " + path);
            }
        }
        private static void FontErrors(LocalizationSettings settings, StringTable table, string locale, UnityEngine.Object font, ICollection<string> errors) {
            if (font is TMPro.TMP_FontAsset markFont) foreach (var error in MarkErrors(markFont, locale)) errors.Add(error);
            var corpus = new System.Text.StringBuilder("0123456789.,-…\u00A0 ");
            foreach (var key in settings.keys) {
                var entry = table.GetEntry(key.entry); if (entry == null) continue;
                if (entry.IsSmart) {
                    try {
                        var format = MessageValidation.Parse(entry.LocalizedValue);
                        try { AppendLiterals(format, corpus); } finally { format.ReleaseToPool(); }
                    } catch (Exception cause) {
                        errors.Add($"{key.path} / {locale}: font corpus parse failed: {cause.Message}");
                        continue;
                    }
                    foreach (var count in new long[] { 0, 1, 2, 3, 5, 11, 21, 22, 100, 1000000 }) {
                        try { corpus.Append(MessageValidation.CreateFormatter().Format(new CldrProvider(locale), entry.LocalizedValue, new object[] { MessageValidation.Samples(key, count) })); }
                        catch (Exception error) { errors.Add(key.path + ": font corpus could not format: " + error.Message); break; }
                    }
                } else corpus.Append(entry.LocalizedValue);
            }
            var literal = Regex.Replace(corpus.ToString(), "<[^>]+>", "");
            var scalars = new HashSet<uint>();
            for (var index = 0; index < literal.Length;) {
                var scalar = (uint)char.ConvertToUtf32(literal, index);
                if (!char.IsWhiteSpace(literal, index) && !char.IsControl(literal, index)) scalars.Add(scalar);
                index += scalar > 0xFFFF ? 2 : 1;
            }
            var coverage = new LocalizationGlyphCoverage(scalars);
            foreach (var scalar in scalars) {
                if (font is TMPro.TMP_FontAsset tmp && Contains(tmp, scalar)) continue;
                if (font is Font legacy && coverage.Contains(legacy, scalar)) continue;
                errors.Add($"{font.name} / {locale}: missing glyph U+{scalar:X4}. " + (font is Font ? "Choose a legacy font that contains this character." : "Open TMP Font Asset Creator; " + LocalizationApply.Label + " never bakes an atlas."));
            }
            bool Contains(TMPro.TMP_FontAsset root, uint scalar) {
                var visited = new HashSet<TMPro.TMP_FontAsset>(); var pending = new Stack<TMPro.TMP_FontAsset>(); pending.Push(root);
                if (TMPro.TMP_Settings.fallbackFontAssets != null) foreach (var fallback in TMPro.TMP_Settings.fallbackFontAssets) pending.Push(fallback);
                while (pending.Count > 0) {
                    var current = pending.Pop(); if (current == null || !visited.Add(current)) continue;
                    if (current.HasCharacter((int)scalar)) return true;
                    if (current.atlasPopulationMode is not TMPro.AtlasPopulationMode.Static && current.sourceFontFile != null && coverage.Contains(current.sourceFontFile, scalar)) return true;
                    if (current.fallbackFontAssetTable != null) foreach (var fallback in current.fallbackFontAssetTable) pending.Push(fallback);
                }
                return false;
            }
            static void AppendLiterals(UnityEngine.Localization.SmartFormat.Core.Parsing.Format format, System.Text.StringBuilder result) {
                foreach (var item in format.Items) {
                    if (item is UnityEngine.Localization.SmartFormat.Core.Parsing.LiteralText literal) result.Append(literal.ToString());
                    else if (item is UnityEngine.Localization.SmartFormat.Core.Parsing.Placeholder p && p.Format != null) AppendLiterals(p.Format, result);
                }
            }
        }
        internal static IEnumerable<string> MarkErrors(TMPro.TMP_FontAsset font, string locale) {
            var language = LocaleDirection.Language(locale);
            if (!LocaleDirection.IsRightToLeft(locale) && language is not "th") yield break;
            var visited = new HashSet<TMPro.TMP_FontAsset>();
            var pending = new Stack<TMPro.TMP_FontAsset>(); pending.Push(font);
            while (pending.Count > 0) {
                var current = pending.Pop();
                if (current == null || !visited.Add(current)) continue;
                if (current.fallbackFontAssetTable != null) foreach (var fallback in current.fallbackFontAssetTable) pending.Push(fallback);
                // A symbol/emoji fallback can include combining marks without supplying
                // this script's letters. Its unused GPOS tables do not govern the text.
                var letter = language is "th" ? '\u0E17' : language is "he" ? '\u05D0' : '\u0628';
                // Font.HasCharacter can consult OS fallback fonts. Inspect this face's cmap.
                var hasLetter = current.sourceFontFile != null ? LocalizationFontData.Contains(current.sourceFontFile, letter) : current.HasCharacter(letter);
                if (!hasLetter) continue;
                var mark = language is "th" ? '\u0E48' : language is "he" ? '\u05B0' : '\u064E';
                var hasMark = current.sourceFontFile != null ? LocalizationFontData.Contains(current.sourceFontFile, mark) : current.HasCharacter(mark);
                if (!hasMark) {
                    yield return current.name + " / " + locale + ": the font supplies script letters but lacks their combining marks; use a font covering the complete script.";
                    continue;
                }
                if (current.atlasPopulationMode is not TMPro.AtlasPopulationMode.Static) {
                    if (!current.getFontFeatures || !TMPro.TMP_Settings.getFontFeaturesAtRuntime) {
                        yield return current.name + " / " + locale + ": enable Get Font Features on the dynamic TMP font and TMP Settings; mark/mkmk positioning is required.";
                        continue;
                    }
                    if (current.sourceFontFile == null) {
                        yield return current.name + " / " + locale + ": cannot inspect the dynamic font's OpenType mark tables.";
                        continue;
                    }
                    if (HasMarkFeatures(current.sourceFontFile, language)) continue;
                } else if (current.fontFeatureTable.MarkToBaseAdjustmentRecords?.Count > 0 && current.fontFeatureTable.MarkToMarkAdjustmentRecords?.Count > 0) continue;
                yield return current.name + " / " + locale + ": missing OpenType mark/mkmk tables. Choose a font with mark positioning; bake static TMP atlases with font features included.";
            }
            static bool HasMarkFeatures(Font source, string language) {
                // Inspect a transient atlas, never populate or mutate the author's asset during Check.
                var probe = TMPro.TMP_FontAsset.CreateFontAsset(source, 90, 9, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 1024, 1024, TMPro.AtlasPopulationMode.Dynamic, true);
                try {
                    var corpus = language is "th" ? "\u0E17\u0E35\u0E48\u0E2D\u0E49\u0E19\u0E4D\u0E32" : language is "he" ? "\u05D0\u05B0\u05B1\u05B2\u05B3\u05B4\u0301\u059D\u0327" : "\uFE8F\uFE91\uFE92\uFEB4\uFEE0\u064E\u064F\u0650\u0651\u0652";
                    probe.TryAddCharacters(corpus, true);
                    return probe.fontFeatureTable.MarkToBaseAdjustmentRecords.Count > 0 && probe.fontFeatureTable.MarkToMarkAdjustmentRecords.Count > 0;
                } finally {
                    foreach (var texture in probe.atlasTextures) if (texture != null) UnityEngine.Object.DestroyImmediate(texture);
                    if (probe.material != null) UnityEngine.Object.DestroyImmediate(probe.material);
                    UnityEngine.Object.DestroyImmediate(probe);
                }
            }
        }
        internal static IEnumerable<string> BindingErrors(bool shapingOnly = false) {
            var errors = new List<string>();
            var settings = LocalizationAuthoring.Find();
            if (settings == null) return new[] { "Create Localization settings before validating bindings." };
            foreach (var path in AssetDatabase.FindAssets("t:Prefab").Select(AssetDatabase.GUIDToAssetPath)) {
                if (!path.StartsWith("Assets/", StringComparison.Ordinal)) continue;
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path); if (prefab == null) continue;
                CheckRoots(new[] { prefab }, path, settings, errors, shapingOnly);
            }
            foreach (var path in EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).Distinct()) {
                if (!File.Exists(path)) { errors.Add(path + ": enabled build scene is missing."); continue; }
                var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene(path);
                try { CheckRoots(scene.GetRootGameObjects(), path, settings, errors, shapingOnly); }
                finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene); }
            }
            if (!shapingOnly) foreach (var path in AssetDatabase.FindAssets("t:ScriptableObject").Select(AssetDatabase.GUIDToAssetPath).Where(p => p.StartsWith("Assets/", StringComparison.Ordinal) && !p.StartsWith(LocalizationAuthoring.Root + "/", StringComparison.Ordinal))) {
                foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path).OfType<ScriptableObject>()) CheckSerialized(asset, path, settings, errors);
            }
            return errors;

            static void CheckRoots(GameObject[] roots, string path, LocalizationSettings settings, ICollection<string> errors, bool shapingOnly) {
                if (shapingOnly) {
                    if (PresentationRequirements.Required(settings) == PresentationScripts.None) return;
                    foreach (var binding in roots.SelectMany(r => r.GetComponentsInChildren<LocalizedTmpText>(true))) {
                        if (binding.target == null) continue;
                        var message = ShapedTmp.LayoutError(binding.target);
                        if (message != null) errors.Add(path + "/" + binding.name + ": " + message);
                    }
                    return;
                }
                var textTargets = new HashSet<UnityEngine.Object>(); var imageTargets = new HashSet<UnityEngine.Object>();
                var rawText = roots.SelectMany(root => root.GetComponentsInChildren<LocalizeStringEvent>(true)).ToArray();
                var rawSprites = roots.SelectMany(root => root.GetComponentsInChildren<LocalizeSpriteEvent>(true)).ToArray();
                foreach (var writer in rawText) {
                    var reference = writer.StringReference.TableReference;
                    if (reference.ReferenceType is TableReference.Type.Guid && reference.TableCollectionNameGuid.ToString("N") == settings.stringCollection || reference.ReferenceType is TableReference.Type.Name && reference.TableCollectionName == LocalizationAuthoring.Texts(settings)?.TableCollectionName) errors.Add(path + "/" + writer.name + ": raw LocalizeStringEvent reads the pack catalog outside Localization Boot.");
                }
                foreach (var root in roots) {
                    foreach (var component in root.GetComponentsInChildren<MonoBehaviour>(true)) if (component != null && component is not LocalizedTextBinding && component is not LocalizedImage) CheckSerialized(component, path, settings, errors);
                    foreach (var binding in root.GetComponentsInChildren<LocalizedTextBinding>(true)) {
                        UnityEngine.Object target = binding is LocalizedTmpText tmp ? tmp.target : binding is LocalizedLegacyText legacy ? legacy.target : null;
                        if (target == null) errors.Add(path + "/" + binding.name + ": localized text target is missing.");
                        else if (!textTargets.Add(target)) errors.Add(path + "/" + binding.name + ": two RiseOn bindings write the same text target.");
                        if (binding.GetComponent<LocalizeStringEvent>() != null || target is Component component && component.GetComponent<LocalizeStringEvent>() != null) errors.Add(path + "/" + binding.name + ": remove the raw LocalizeStringEvent writer from the RiseOn localized target.");
                        if (rawText.Any(writer => Enumerable.Range(0, writer.OnUpdateString.GetPersistentEventCount()).Any(i => writer.OnUpdateString.GetPersistentTarget(i) == target))) errors.Add(path + "/" + binding.name + ": a Unity localization event also writes the RiseOn text target.");
                        var definition = settings.keys.FirstOrDefault(k => k.id == binding.key.id);
                        if (definition == null) errors.Add(path + "/" + binding.name + ": unknown text GUID " + binding.key);
                        else {
                            var values = new Dictionary<string, object>();
                            try {
                                foreach (var argument in binding.arguments) values.Add(argument.name, argument.kind switch { ArgumentKind.String => (object)argument.text, ArgumentKind.Integer or ArgumentKind.Count => argument.integer, _ => decimal.Parse(argument.number, CultureInfo.InvariantCulture) });
                                MessageValidation.ValidateArguments(definition, values);
                            } catch (Exception cause) { errors.Add(path + "/" + binding.name + ": " + cause.Message); }
                        }
                        if (binding is LocalizedTmpText shapedBinding && shapedBinding.target != null && PresentationRequirements.Required(settings) != PresentationScripts.None) {
                            var layoutError = ShapedTmp.LayoutError(shapedBinding.target);
                            if (layoutError != null) errors.Add(path + "/" + binding.name + ": " + layoutError);
                        }
                        if (binding is LocalizedTmpText tmpBinding && tmpBinding.target != null && string.IsNullOrEmpty(tmpBinding.font.id)) {
                            if (tmpBinding.target.font == null) errors.Add(path + "/" + binding.name + ": TMP font is missing.");
                            else foreach (var language in settings.languages.Where(l => l.enabled)) if (LocalizationAuthoring.Texts(settings)?.GetTable(language.tag) is StringTable table) FontErrors(settings, table, language.tag, tmpBinding.target.font, errors);
                        }
                        if (binding is LocalizedLegacyText legacyBinding && legacyBinding.target != null && string.IsNullOrEmpty(legacyBinding.font.id)) {
                            if (legacyBinding.target.font == null) errors.Add(path + "/" + binding.name + ": legacy font is missing.");
                            else foreach (var language in settings.languages.Where(l => l.enabled)) if (LocalizationAuthoring.Texts(settings)?.GetTable(language.tag) is StringTable table) FontErrors(settings, table, language.tag, legacyBinding.target.font, errors);
                        }
                        CheckSerialized(binding, path, settings, errors);
                        if (binding.GetComponents<Component>().Any(c => c != null && c.GetType().Namespace?.StartsWith("UnityEngine.Localization.PropertyVariants", StringComparison.Ordinal) is true)) errors.Add(path + "/" + binding.name + ": raw Localization property variants bypass Boot and compete with the RiseOn binding.");
                    }
                    foreach (var binding in root.GetComponentsInChildren<LocalizedImage>(true)) {
                        if (binding.target == null) errors.Add(path + "/" + binding.name + ": Image target is missing.");
                        else if (!imageTargets.Add(binding.target)) errors.Add(path + "/" + binding.name + ": two bindings write the same sprite target.");
                        if (rawSprites.Any(writer => writer.gameObject == binding.gameObject || binding.target != null && writer.gameObject == binding.target.gameObject || Enumerable.Range(0, writer.OnUpdateAsset.GetPersistentEventCount()).Any(i => writer.OnUpdateAsset.GetPersistentTarget(i) == binding.target))) errors.Add(path + "/" + binding.name + ": remove the raw LocalizeSpriteEvent writer from the RiseOn sprite target.");
                        CheckSerialized(binding, path, settings, errors);
                    }
                }
            }
            static void CheckSerialized(UnityEngine.Object asset, string path, LocalizationSettings settings, ICollection<string> errors) {
                using var serialized = new SerializedObject(asset);
                foreach (var property in LocalizationReferences.Walk(serialized)) {
                    if (property.propertyType is SerializedPropertyType.ManagedReference && property.managedReferenceFullTypename is "RiseOn.Localization.Notification RiseOn.Localization.Notification.LocalizedNotificationContent") {
                        foreach (var field in new[] { "title", "body" }) {
                            try {
                                var identity = property.FindPropertyRelative(field).FindPropertyRelative("id").stringValue;
                                var key = settings.keys.FirstOrDefault(key => key.id == identity) ?? throw new InvalidOperationException("Choose a text key.");
                                var arguments = property.FindPropertyRelative(field + "Arguments");
                                var values = new Dictionary<string, object>(StringComparer.Ordinal);
                                for (var index = 0; index < arguments.arraySize; index++) {
                                    var argument = arguments.GetArrayElementAtIndex(index);
                                    var kind = (ArgumentKind)argument.FindPropertyRelative("kind").enumValueIndex;
                                    values.Add(argument.FindPropertyRelative("name").stringValue, kind switch {
                                        ArgumentKind.String => (object)argument.FindPropertyRelative("text").stringValue,
                                        ArgumentKind.Integer or ArgumentKind.Count => argument.FindPropertyRelative("integer").longValue,
                                        _ => decimal.Parse(argument.FindPropertyRelative("number").stringValue, CultureInfo.InvariantCulture)
                                    });
                                }
                                MessageValidation.ValidateArguments(key, values);
                                foreach (var language in settings.languages.Where(language => language.enabled)) {
                                    try {
                                        var entry = (LocalizationAuthoring.Texts(settings)?.GetTable(language.tag) as StringTable)?.GetEntry(key.entry) ?? throw new InvalidOperationException("Missing translation.");
                                        MessageValidation.Validate(key, entry.LocalizedValue, language.tag, entry.IsSmart);
                                        MessageValidation.ValidateTags(entry.LocalizedValue, true);
                                        var value = entry.IsSmart ? MessageValidation.CreateFormatter().Format(new CldrProvider(language.tag), entry.LocalizedValue, new object[] { values }) : entry.LocalizedValue;
                                        if (string.IsNullOrWhiteSpace(value) || Regex.IsMatch(value, "<[^>]+>")) throw new InvalidOperationException("Notification text must be nonempty and plain.");
                                    } catch (Exception cause) { errors.Add(path + ": " + property.propertyPath + "." + field + " / " + language.tag + ": " + cause.Message); }
                                }
                            } catch (Exception cause) { errors.Add(path + ": " + property.propertyPath + "." + field + ": " + cause.Message); }
                        }
                    }
                    var type = LocalizationReferences.KeyType(property);
                    if (type == null) continue;
                    var id = property.FindPropertyRelative("id")?.stringValue;
                    if (string.IsNullOrEmpty(id)) continue;
                    var exists = type == typeof(TextKey) ? settings.keys.Any(k => k.id == id) : type == typeof(LocaleKey) ? settings.languages.Any(l => l.enabled && l.id == id) : settings.assets.Any(k => k.id == id);
                    if (!exists) errors.Add(path + ": " + property.propertyPath + " references an unknown localization identity " + id);
                    if (type.IsGenericType) {
                        var assetType = type.GetGenericArguments()[0];
                        var expected = assetType == typeof(TMPro.TMP_FontAsset) ? LocalizedAssetKind.TmpFont : assetType == typeof(Font) ? LocalizedAssetKind.LegacyFont : assetType == typeof(Sprite) ? LocalizedAssetKind.Sprite : (LocalizedAssetKind?)null;
                        if (!expected.HasValue || settings.assets.Any(key => key.id == id && key.kind != expected.Value)) errors.Add(path + ": " + property.propertyPath + " has the wrong asset key type for " + id);
                    }
                }
            }
        }
    }
    internal sealed class LocalizationAssetChanges : AssetPostprocessor {
        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] oldPaths) { LocalizationPrefabPaths.Invalidate(); LocalizationValidation.Invalidate(); }
    }
    internal sealed class LocalizationBuildValidation : IPreprocessBuildWithReport {
        public int callbackOrder => 1000;
        public void OnPreprocessBuild(BuildReport report) {
            var settings = LocalizationAuthoring.Find();
            var errors = LocalizationValidation.Issues(settings).Where(i => i.Blocking).Select(i => i.Message).Concat(LocalizationValidation.BindingErrors()).ToList();
            if (errors.Count > 0) throw new BuildFailedException("Localization: fix Project Settings > RiseOn > Localization before building:\n- " + string.Join("\n- ", errors));
            if (report.summary.platform is BuildTarget.Android or BuildTarget.iOS) LocalizationNativeBuild.Validate(settings);
        }
    }
}
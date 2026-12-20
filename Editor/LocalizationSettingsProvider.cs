using System;
using System.Globalization;
using System.IO;
using System.Linq;
using RiseOn.Core.Editor;
using RiseOn.Core.Editor.SearchWindow;
using Sirenix.Utilities.Editor;
using Sirenix.OdinInspector;
using UnityEditor;
using UnityEngine;
using UnityEngine.Localization.Tables;

namespace RiseOn.Localization.Editor {
    internal sealed class LocalizationSettingsProvider : SettingsProvider {
        internal const string Page = "Project/RiseOn/Localization";
        private string selectedText, search = "", report, translationLocale;
        private Vector2 scroll;
        private string previewKey, previewLocale, previewOutput;
        private bool previewPseudo;
        private readonly System.Collections.Generic.Dictionary<string, string> previewArguments = new(StringComparer.Ordinal);
        private bool reportIsError, drawn;
        private static bool reloading;
        private string entrySnapshot;
        private bool pageActive, validationQueued;
        private long validatedRevision = -1;
        private LocalizationSettings pageSettings;
        private SettingsIssue[] cachedIssues = Array.Empty<SettingsIssue>();
        private readonly System.Collections.Generic.List<FileSystemWatcher> contentWatchers = new();
        private int contentInputsChanged;
        private SectionRows languageRows = new();
        private SectionRows textRows = new();
        private SectionRows assetRows = new();
        private System.Runtime.CompilerServices.ConditionalWeakTable<KeyDefinition, SectionRows> argumentLists = new();
        private int listEpoch;
        [InitializeOnLoadMethod] private static void WatchReload() { AssemblyReloadEvents.beforeAssemblyReload += () => reloading = true; }
        private LocalizationRename.Preview preview;
        internal LocalizationSettingsProvider() : base(Page, SettingsScope.Project) { label = "Localization"; }
        [SettingsProvider] private static SettingsProvider Create() { return new LocalizationSettingsProvider(); }
        [MenuItem("RiseOn/Localization", priority = 1000)] private static void Open() { SettingsService.OpenProjectSettings(Page); }
        public override void OnActivate(string context, UnityEngine.UIElements.VisualElement root) {
            listEpoch++; previewOutput = null; drawn = false; pageActive = true; pageSettings = null; cachedIssues = Array.Empty<SettingsIssue>(); validatedRevision = -1;
            var settings = LocalizationAuthoring.Find(); entrySnapshot = settings == null ? null : EditorJsonUtility.ToJson(settings);
            LocalizationValidation.Invalidate();
            Undo.undoRedoPerformed += UndoRedo; QueueValidation();
        }
        public override void OnDeactivate() {
            listEpoch++; pageActive = false; validationQueued = false; EditorApplication.delayCall -= RefreshValidation; ReleaseContentWatchers(); Undo.undoRedoPerformed -= UndoRedo;
            var settings = LocalizationAuthoring.Find();
            if (!drawn || reloading || settings == null || !LocalizationAuthoring.Changed(settings, entrySnapshot) || !LocalizationAuthoring.IsPending(settings)) return;
            try {
                if (EditorUtility.DisplayDialog("Unapplied catalog declarations", LocalizationApply.Label + " and generate keys? This updates table names and schema metadata and deletes removed entries from all translations. Discard restores declarations only; translation values and refactored scripts stay as edited.", LocalizationApply.Label, "Discard declaration edits")) LocalizationAuthoring.Apply(settings);
                else LocalizationAuthoring.Discard(settings, entrySnapshot);
            } catch (Exception error) { UnityEngine.Debug.LogError("Localization declarations remain unapplied: " + error.Message); }
            finally { drawn = false; }
        }
        public override void OnGUI(string searchContext) {
            using var page = SettingsPage.Begin();
            if (System.Threading.Interlocked.Exchange(ref contentInputsChanged, 0) != 0) LocalizationValidation.Invalidate();
            if (validatedRevision != LocalizationValidation.Revision) QueueValidation();
            scroll = EditorGUILayout.BeginScrollView(scroll);
            try {
                var settings = pageSettings ?? LocalizationAuthoring.Find();
                drawn = true;
                if (entrySnapshot == null && settings != null) entrySnapshot = EditorJsonUtility.ToJson(settings);
                SettingsIssue.Draw(cachedIssues);
                if (report != null) EditorGUILayout.HelpBox(report, reportIsError ? MessageType.Error : MessageType.Info);
                if (!string.IsNullOrEmpty(LocalizationTranslation.Report)) EditorGUILayout.HelpBox(LocalizationTranslation.Report, LocalizationTranslation.HasFailures ? MessageType.Error : MessageType.Info);
                if (settings == null) return;
                DrawButton("Open Bootstrap", () => { SettingsService.OpenProjectSettings("Project/RiseOn/Bootstrap"); GUIUtility.ExitGUI(); });
                using (var section = new Section("Catalog", "Changes take effect only after " + LocalizationApply.Label + ". Refactor writes reviewed scripts; Revert only restores the declaration schema, never scripts or translation values.")) {
                    DrawButton(LocalizationApply.Label, () => { if (EditorUtility.DisplayDialog(LocalizationApply.Label, "Update table names/schema metadata, delete removed entries from all translations, and generate typed keys? This does not refactor scripts or restore translation values.", LocalizationApply.Label, "Cancel")) LocalizationAuthoring.Apply(settings); });
                    DrawButton("Preview renames", () => { preview = LocalizationRename.Create(settings); report = "Reviewed files:\n" + string.Join("\n", preview.Paths); });
                    if (preview != null) DrawButton("Refactor", () => { var paths = LocalizationRename.Refactor(settings, preview); report = "Scripts changed; use " + LocalizationApply.Label + " next. Script files use source control, not asset Undo:\n" + string.Join("\n", paths); preview = null; });
                    if (File.Exists("UserSettings/RiseOnLocalizationSchema.json")) DrawButton("Revert declaration edits", () => { if (!EditorUtility.DisplayDialog("Revert declaration edits", "Restore the applied declaration schema? Translation values and refactored scripts stay as edited.", "Revert declaration edits", "Cancel")) return; LocalizationAuthoring.Revert(settings); report = "Declaration schema restored. Refactored scripts and Unity table values were not undone."; });
                }
                using (var section = Section.Foldout("RiseOn.Localization.Setup", "Setup", "Each action changes only the fields named below.", open: false)) {
                    if (section.Open) {
                        EditorGUILayout.HelpBox("Configure: asynchronous Unity initialization, source selector, strict Smart errors, no own preload flags. Create Tables: GameText, and GameAssets only when needed, in a local RiseOn Localization group. Game groups, default group, profiles, databases, and Play Mode Script stay under Unity/game ownership.", MessageType.Info);
                        DrawButton("Configure Localization", () => LocalizationAuthoring.ConfigureBackend(settings));
                        DrawButton(LocalizationApply.Languages, () => LocalizationAuthoring.ApplyLanguages(settings));
                        DrawButton("Create Tables", () => LocalizationAuthoring.CreateTables(settings));
                        DrawButton("Repair Localization Entries", () => LocalizationAuthoring.RepairEntries(settings));
                        DrawButton("Open Addressables Settings", () => EditorApplication.ExecuteMenuItem("Window/Asset Management/Addressables/Groups"));
                        DrawButton("Build Localization Content", LocalizationContentBuild.Build);
                        DrawButton("Configure Native Languages", () => LocalizationNativeBuild.Configure(settings));
                        DrawButton("Reset saved language on this machine", () => {
                            if (!EditorUtility.DisplayDialog("Reset language selection", "Delete this machine's saved language selection? The next Localization Boot will use Auto.", "Reset", "Cancel")) return;
                            PlayerPrefs.DeleteKey(LocalizationSdk.PreferenceKey); PlayerPrefs.Save(); report = "Saved language selection removed. Restart or Retry Localization Boot.";
                        });
                        var addressables = LocalizationAuthoring.Addressables;
                        if (addressables != null) EditorGUILayout.LabelField("Play mode", addressables.ActivePlayModeDataBuilder?.Name ?? "Missing", Section.CutLabel);
                    }
                }
                DrawLanguages(settings); DrawTexts(settings); DrawAssets(settings);
                using (var section = Section.Foldout("RiseOn.Localization.LocalFontOwnership", "Local font ownership (experimental)", open: false)) {
                    if (section.Open) {
                        EditorGUILayout.HelpBox("Opt-in full local Addressables build. Exact font-dependent prefab owners move to base Resources; all locales and source groups remain. Measure total Player size and startup memory before shipping. Choose " + LocalizationApply.Label + " after changes. Remote catalogs, content updates, folder roots and font-dependent scenes are unsupported.", MessageType.Info);
                        using var ownership = new SerializedObject(settings);
                        EditorGUILayout.PropertyField(ownership.FindProperty("localFontOwnership"), new GUIContent("Use prepared local font owners"));
                        if (ownership.ApplyModifiedProperties()) LocalizationValidation.Invalidate();
                    }
                }
                using (var section = Section.Foldout("RiseOn.Localization.Presentation", "Additional user-content presentation", open: false)) {
                    if (section.Open) {
                        EditorGUILayout.HelpBox("Declare scripts and font roots for native language names or player names that can appear independently of the selected UI language. " + LocalizationApply.Label + " after changes. This does not add selectable languages.", MessageType.Info);
                        using var serialized = new SerializedObject(settings);
                        EditorGUILayout.PropertyField(serialized.FindProperty("presentationScripts"));
                        EditorGUILayout.PropertyField(serialized.FindProperty("presentationFonts"), true);
                        if (serialized.ApplyModifiedProperties()) LocalizationValidation.Invalidate();
                    }
                }
                using (var section = Section.Foldout("RiseOn.Localization.Exchange", "Import / Export", open: false)) {
                    if (section.Open) {
                        EditorGUILayout.HelpBox("Unity Localization Tables: collection menu > Export > CSV / CSV (With Comments) or XLIFF. Import > CSV / CSV (Merge) or XLIFF into collection. Read Unity's Replace/Merge scope. After import: Use table changes, Preview renames, " + LocalizationApply.Label + ". Asset mappings have no CSV/XLIFF exchange in this page.", MessageType.Info);
                        DrawButton("Open Localization Tables", () => EditorApplication.ExecuteMenuItem("Window/Asset Management/Localization Tables"));
                        DrawButton("Use table changes", () => LocalizationAuthoring.UseTableChanges(settings));
                        DrawButton("Export character set", () => {
                            var collection = LocalizationAuthoring.Texts(settings) ?? throw new InvalidOperationException("Create tables first.");
                            var chars = collection.GenerateCharacterSet(settings.languages.Where(l => l.enabled).Select(l => new UnityEngine.Localization.LocaleIdentifier(l.tag)).ToArray());
                            chars += "0123456789.,-…\u00A0" + string.Concat(settings.keys.SelectMany(k => k.args).Select(a => a.sample));
                            var path = EditorUtility.SaveFilePanel("Export character set", "", "LocalizationCharacters.txt", "txt");
                            if (!string.IsNullOrEmpty(path)) File.WriteAllText(path, new string(chars.Distinct().OrderBy(c => c).ToArray()), new System.Text.UTF8Encoding(false));
                        });
                        DrawButton("Open TMP Font Asset Creator", () => EditorApplication.ExecuteMenuItem("Window/TextMeshPro/Font Asset Creator"));
                    }
                }
                DrawTranslation(settings);
                using (var section = Section.Foldout("RiseOn.Localization.Preview", "Validation / Preview", "Preview reads current table values with temporary scalar samples. It never changes the runtime language, saved selection, or tables.", open: false)) {
                    if (section.Open) {
                        ChoiceFieldUtility.Value(new GUIContent("Key"), settings.keys.Select(key => (key.path, key.id)).ToArray(), previewKey, value => { previewKey = value; previewArguments.Clear(); previewOutput = null; });
                        ChoiceFieldUtility.Value(new GUIContent("Language"), settings.languages.Where(language => language.enabled).Select(language => (language.nativeName, language.tag)).ToArray(), previewLocale, value => { previewLocale = value; previewOutput = null; });
                        var key = settings.keys.FirstOrDefault(key => key.id == previewKey);
                        if (key != null) foreach (var argument in key.args) {
                            if (!previewArguments.TryGetValue(argument.name, out var sample)) sample = argument.sample;
                            var value = EditorGUILayout.TextField(argument.name + " (" + argument.kind + ")", sample);
                            if (value != sample) previewOutput = null;
                            previewArguments[argument.name] = value;
                        }
                        var pseudo = EditorGUILayout.Toggle("Pseudo (Unity preset)", previewPseudo);
                        if (pseudo != previewPseudo) previewOutput = null;
                        previewPseudo = pseudo;
                        DrawButton("Preview", () => {
                            previewOutput = null;
                            if (key == null) throw new InvalidOperationException("Choose a preview key.");
                            var values = key.args.ToDictionary(argument => argument.name, argument => argument.kind switch {
                                ArgumentKind.String => (object)previewArguments[argument.name],
                                ArgumentKind.Integer or ArgumentKind.Count => long.Parse(previewArguments[argument.name], CultureInfo.InvariantCulture),
                                _ => decimal.Parse(previewArguments[argument.name], CultureInfo.InvariantCulture)
                            }, StringComparer.Ordinal);
                            previewOutput = LocalizationPreview.Resolve(settings, key.id, previewLocale, values, previewPseudo);
                            report = key.path + " / " + previewLocale + " — Editor preview of current authoring values.";
                        });
                        DrawButton("Reset preview", () => { previewOutput = null; previewArguments.Clear(); previewPseudo = false; });
                        if (previewOutput != null) EditorGUILayout.SelectableLabel(previewOutput, EditorStyles.textArea, GUILayout.MinHeight(EditorGUIUtility.singleLineHeight * 3));
                        DrawButton("Validate catalog and bindings", () => { LocalizationValidation.Invalidate(); report = string.Join("\n", LocalizationValidation.Issues(settings).Select(issue => issue.Message).Concat(LocalizationValidation.BindingErrors())); if (report.Length is 0) report = "Validation passed. Device QA remains separate."; });
                    }
                }
                using (var section = Section.Foldout("RiseOn.Localization.Generated", "Generated API", open: false)) {
                    if (section.Open) {
                        Edit(settings, () => { var ns = EditorGUILayout.TextField("Namespace", settings.generatedNamespace); var output = EditorGUILayout.TextField("Input file", settings.output); return () => { settings.generatedNamespace = ns; settings.output = output; }; });
                        EditorGUILayout.HelpBox(LocalizationApply.Label + " writes TextKeys, Languages, AssetKeys and typed args beside the declaration input. Choose a folder in the game assembly that uses these keys. Opening settings and building never regenerate this output.", MessageType.Info);
                        DrawButton("Find selected key usages", () => { report = string.Join("\n", LocalizationReferences.Find(selectedText ?? throw new InvalidOperationException("Select a key."))); });
                        DrawButton("Find hardcoded text candidates", () => { report = string.Join("\n", AssetDatabase.FindAssets("t:Prefab").Select(AssetDatabase.GUIDToAssetPath).Where(p => p.StartsWith("Assets/", StringComparison.Ordinal)).Where(p => { var asset = AssetDatabase.LoadAssetAtPath<GameObject>(p); return asset != null && (asset.GetComponentsInChildren<TMPro.TMP_Text>(true).Any(t => !string.IsNullOrWhiteSpace(t.text) && t.GetComponent<LocalizedTmpText>() == null) || asset.GetComponentsInChildren<UnityEngine.UI.Text>(true).Any(t => !string.IsNullOrWhiteSpace(t.text) && t.GetComponent<LocalizedLegacyText>() == null)); })); });
                    }
                }
            } finally { EditorGUILayout.EndScrollView(); }
        }
        private void DrawLanguages(LocalizationSettings settings) {
            var sourceEpoch = listEpoch;
            using (new Section("Language selection"))
                ChoiceFieldUtility.Value(new GUIContent("Source"), settings.languages.Select(l => (l.tag, l.tag)).ToArray(), settings.source, tag => { if (sourceEpoch == listEpoch) Change(() => { if (!settings.languages.Any(l => l.tag == tag) || settings.source == tag) return; Undo.RecordObject(settings, "Select source locale"); settings.source = tag; Save(settings); }); });
            using var section = Section.Foldout("RiseOn.Localization.Languages", "Languages", "Source defaults to English; Auto reads native preferences. Add only languages the game ships.", buttons: 1, padded: false, showArrow: settings.languages.Count > 0, onFold: (open, recursive) => { if (recursive) foreach (var language in settings.languages) SessionState.SetBool("RiseOn.Localization.Language." + language.id, open); });
            if (section.Button(0, SdfIconType.Plus, "Add a language")) {
                var choices = CultureInfo.GetCultures(CultureTypes.NeutralCultures | CultureTypes.SpecificCultures).Where(c => !string.IsNullOrEmpty(c.Name) && !settings.languages.Any(l => string.Equals(l.tag, c.Name, StringComparison.OrdinalIgnoreCase))).Select(c => (c.EnglishName + " (" + c.Name + ")", c.Name)).ToArray();
                var epoch = listEpoch; var invoked = false;
                ChoiceSearchWindow.Open(section.ButtonRect(0), "Add language", choices.Select(choice => new SearchChoice<string>(choice.Item1, choice.Item2)), tag => {
                    if (epoch != listEpoch || invoked || !GUI.enabled || settings.languages.Any(l => string.Equals(l.tag, tag, StringComparison.OrdinalIgnoreCase))) return;
                    invoked = true;
                    // Validate before recording or changing the declaration; picker callbacks can outlive their rows.
                    Change(() => {
                        if (string.IsNullOrWhiteSpace(tag)) throw new ArgumentException("Choose a valid language tag.");
                        var culture = CultureInfo.GetCultureInfo(tag);
                        if (string.IsNullOrEmpty(culture.Name)) throw new ArgumentException("Choose a named language culture.");
                        Undo.RecordObject(settings, "Add language");
                        var symbol = tag switch { "vi" => "Vietnamese", "zh-Hans" => "ChineseSimplified", "zh-Hant" => "ChineseTraditional", _ => new string(culture.EnglishName.Where(char.IsLetterOrDigit).ToArray()) };
                        var added = new LanguageDefinition { tag = tag, symbol = symbol, nativeName = culture.NativeName }; settings.languages.Add(added);
                        SessionState.SetBool("RiseOn.Localization.Languages", true); SessionState.SetBool("RiseOn.Localization.Language." + added.id, true);
                        Save(settings);
                    });
                });
            }
            if (!section.Open) return;
            var visibleLanguages = settings.languages.ToArray();
            languageRows.Draw(visibleLanguages.Length, index => {
                var language = visibleLanguages[index];
                using var item = Section.NamedFoldout("RiseOn.Localization.Language." + language.id, language.nativeName, out var renamed, "Native name", open: false, suffix: language.tag);
                if (renamed != null) Change(() => { Undo.RecordObject(settings, "Rename language"); language.nativeName = renamed; Save(settings); });
                ItemMenu(item.Bar, null, () => RemoveLanguage(settings, language));
                if (!item.Open) return;
                Edit(settings, () => { var enabled = EditorGUILayout.Toggle("Enabled", language.enabled); var symbol = EditorGUILayout.TextField("Code name", language.symbol); return () => { language.enabled = enabled; language.symbol = symbol; }; });
            }, "Add a language to the pack.", (from, to) => Change(() => Move(settings, settings.languages, visibleLanguages[from], visibleLanguages[to])),
                index => Change(() => RemoveLanguage(settings, visibleLanguages[index])), "Remove language declaration", marksFirstRow: true);
        }
        private void DrawTexts(LocalizationSettings settings) {
            using var section = Section.Foldout("RiseOn.Localization.TextKeys", "Text Keys", "Translations are edited in Unity String Tables.", open: false, buttons: 1, padded: false, showArrow: settings.keys.Count > 0, onFold: (open, recursive) => {
                if (recursive) foreach (var key in settings.keys) FoldText(key, open);
            });
            if (section.Button(0, SdfIconType.Plus, "Add a text key")) Change(() => {
                LocalizationAuthoring.AddText(settings); var key = settings.keys.Last(); selectedText = key.id;
                search = ""; SessionState.SetBool("RiseOn.Localization.TextKeys", true); FoldText(key, true);
            });
            if (!section.Open) return;
            if (LocalizationAuthoring.Texts(settings) == null) { EditorGUILayout.LabelField("Create GameText to add a key."); return; }
            search = EditorGUILayout.TextField("Search", search);
            var visible = settings.keys.Where(k => k != null && (k.path ?? "").IndexOf(search ?? "", StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            textRows.Draw(visible.Length, index => {
                var key = visible[index];
                using var item = Section.NamedFoldout("RiseOn.Localization.Text." + key.id, key.path, out var renamed, "Key path", open: false, listItem: true,
                    onFold: (open, recursive) => { selectedText = key.id; if (recursive) FoldText(key, open); });
                if (renamed != null) Change(() => { Undo.RecordObject(settings, "Rename localization text"); key.path = renamed; selectedText = key.id; Save(settings); });
                ItemMenu(item.Bar, () => DuplicateText(settings, key), () => DeleteText(settings, key));
                if (item.Open) DrawText(settings, key);
            }, "No text keys match the search.",
                (from, to) => Change(() => Move(settings, settings.keys, visible[from], visible[to])),
                index => Change(() => DeleteText(settings, visible[index])), "Remove text key declaration", marksFirstRow: true);
        }
        private static void FoldText(KeyDefinition key, bool open) {
            SessionState.SetBool("RiseOn.Localization.Text." + key.id, open);
            SessionState.SetBool("RiseOn.Localization.Arguments." + key.id, open);
            foreach (var argument in key.args) SessionState.SetBool("RiseOn.Localization.Argument." + argument.id, open);
        }
        private void DrawText(LocalizationSettings settings, KeyDefinition key) {
            if (!Edit(settings, () => {
                var context = EditorGUILayout.TextField("Context", key.context);
                var allowEmpty = EditorGUILayout.Toggle("Allow empty", key.allowEmpty);
                var plain = EditorGUILayout.Toggle("Plain output", key.plain);
                var smart = EditorGUILayout.Toggle("Smart", key.smart);
                return () => {
                    var smartChanged = smart != key.smart;
                    key.context = context; key.allowEmpty = allowEmpty; key.plain = plain; key.smart = smart;
                    if (!smartChanged) return;
                    var collection = LocalizationAuthoring.Texts(settings) ?? throw new InvalidOperationException("Create GameText first.");
                    foreach (var language in settings.languages.Where(l => l.enabled)) {
                        var table = collection.GetTable(language.tag) as StringTable ?? throw new InvalidOperationException(LocalizationApply.Languages + " first.");
                        LocalizationAuthoring.SetText(settings, key, language.tag, table.GetEntry(key.entry)?.LocalizedValue ?? "");
                    }
                };
            })) return;
            var argumentRows = argumentLists.GetValue(key, _ => new SectionRows());
            using (var arguments = Section.Foldout("RiseOn.Localization.Arguments." + key.id, "Arguments", buttons: 1, padded: false, showArrow: key.args.Count > 0)) {
                if (arguments.Button(0, SdfIconType.Plus, "Add an argument")) Change(() => { Undo.RecordObject(settings, "Add argument"); var added = new ArgumentDefinition { name = Unique("value", key.args.Select(a => a.name)) }; key.args.Add(added); SessionState.SetBool("RiseOn.Localization.Arguments." + key.id, true); SessionState.SetBool("RiseOn.Localization.Argument." + added.id, true); EditorUtility.SetDirty(settings); DeferredSave.Request(settings); });
                if (arguments.Open) {
                    var visibleArguments = key.args.ToArray();
                    argumentRows.Draw(visibleArguments.Length, index => {
                        var argument = visibleArguments[index];
                        using var item = Section.NamedFoldout("RiseOn.Localization.Argument." + argument.id, argument.name, out var renamed, "Argument name", open: false, listItem: true);
                        if (renamed != null) Change(() => { Undo.RecordObject(settings, "Rename localization argument"); argument.name = renamed; Save(settings); });
                        ItemMenu(item.Bar, () => DuplicateArgument(settings, key, argument), () => RemoveArgument(settings, key, argument));
                        if (!item.Open) return;
                        Edit(settings, () => { var sample = EditorGUILayout.TextField("Sample", argument.sample); return () => argument.sample = sample; });
                        var epoch = listEpoch;
                        ChoiceFieldUtility.Enum(new GUIContent("Type"), argument.kind, (ArgumentKind value) => {
                            if (epoch != listEpoch || !Enum.IsDefined(typeof(ArgumentKind), value)) return;
                            Change(() => { if (!settings.keys.Contains(key) || !key.args.Contains(argument) || argument.kind == value) return; Undo.RecordObject(settings, "Change argument type"); argument.kind = value; Save(settings); });
                        });
                    }, "Add an argument for a Smart string.", (from, to) => Change(() => { if (settings.keys.Contains(key)) Move(settings, key.args, visibleArguments[from], visibleArguments[to]); }),
                     index => Change(() => RemoveArgument(settings, key, visibleArguments[index])), "Remove argument", marksFirstRow: true);
                }
            }
            var texts = LocalizationAuthoring.Texts(settings);
            foreach (var language in settings.languages.Where(l => l.enabled)) {
                var table = texts?.GetTable(language.tag) as StringTable;
                if (table == null) continue;
                EditorGUILayout.LabelField(language.nativeName + " (" + language.tag + ")", Section.CutLabel);
                var old = table.GetEntry(key.entry)?.LocalizedValue ?? "";
                var value = EditorGUILayout.TextArea(old, GUILayout.MinHeight(EditorGUIUtility.singleLineHeight * 2));
                if (GUI.enabled && old != value) Change(() => LocalizationAuthoring.SetText(settings, key, language.tag, value));
            }

        }
        private void DeleteText(LocalizationSettings settings, KeyDefinition key) {
            if (!GUI.enabled || !settings.keys.Contains(key)) return;
            var usages = LocalizationReferences.Find(key.id).ToArray();
            if (usages.Length > 0) throw new InvalidOperationException("Key is used:\n" + string.Join("\n", usages));
            Undo.RecordObject(settings, "Delete text key declaration"); settings.keys.Remove(key); Save(settings);
            if (selectedText == key.id) selectedText = null;
            report = "Deletion staged. " + LocalizationApply.Label + " checks semantic code usages before removing the table entry.";
        }
        // Resolve the shared table set once per authoring change, never once per item or scroll event.
        private LocalizationSettings tableOwner;
        private long tableRevision = -1;
        private readonly System.Collections.Generic.List<(string tag, AssetTable table)> assetTables = new();
        private void RefreshAssetTables(LocalizationSettings settings) {
            if (tableOwner == settings && tableRevision == LocalizationValidation.Revision) return;
            assetTables.Clear();
            var collection = LocalizationAuthoring.Assets(settings);
            if (collection != null) {
                foreach (var language in settings.languages)
                    if (language.enabled && collection.GetTable(language.tag) is AssetTable table)
                        assetTables.Add((language.tag, table));
            }
            tableOwner = settings;
            tableRevision = LocalizationValidation.Revision;
        }
        private void DrawAssets(LocalizationSettings settings) {
            using var section = Section.Foldout("RiseOn.Localization.Assets", "Assets / Fonts", open: true, buttons: 1, padded: false, showArrow: settings.assets.Count > 0,
                onFold: (open, recursive) => { if (recursive) foreach (var key in settings.assets) SessionState.SetBool("RiseOn.Localization.Asset." + key.id, open); });
            if (section.Button(0, SdfIconType.Plus, "Add a sprite or font key")) {
                var epoch = listEpoch; var invoked = false;
                ChoiceSearchWindow.Open(section.ButtonRect(0), "Asset type", new[] { new SearchChoice<LocalizedAssetKind>("Sprite", LocalizedAssetKind.Sprite), new SearchChoice<LocalizedAssetKind>("TMP font", LocalizedAssetKind.TmpFont), new SearchChoice<LocalizedAssetKind>("Legacy font", LocalizedAssetKind.LegacyFont) }, kind => {
                    if (epoch != listEpoch || invoked || !GUI.enabled || !Enum.IsDefined(typeof(LocalizedAssetKind), kind)) return;
                    invoked = true;
                    Change(() => { LocalizationAuthoring.AddAsset(settings, kind); OpenAsset(settings.assets.Last()); });
                }, search: false);
            }
            HeaderDrop(section, settings);
            if (!section.Open) return;
            var visible = settings.assets.ToArray();
            if (visible.Length > 0) RefreshAssetTables(settings);
            assetRows.Draw(visible.Length, index => {
                var key = visible[index];
                using var item = Section.NamedFoldout("RiseOn.Localization.Asset." + key.id, key.path, out var renamed, "Key path", open: false, listItem: true, showArrow: assetTables.Count > 0);
                if (renamed != null) Change(() => { Undo.RecordObject(settings, "Rename localization asset"); key.path = renamed; Save(settings); });
                ItemMenu(item.Bar, () => DuplicateAsset(settings, key), () => DeleteAsset(settings, key));
                if (!item.Open) return;
                foreach (var (tag, table) in assetTables) {
                    var type = LocalizationAuthoring.AssetType(key.kind); var old = LocalizationAuthoring.MappedAsset(table, key.entry, type);
                    var asset = EditorGUILayout.ObjectField(tag, old, type, false);
                    if (GUI.enabled && asset != old) Change(() => LocalizationAuthoring.SetAsset(settings, key, tag, asset));
                }
            }, "Add or drop a sprite/font asset.",
                (from, to) => Change(() => Move(settings, settings.assets, visible[from], visible[to])),
                index => Change(() => DeleteAsset(settings, visible[index])), "Remove asset key declaration", marksFirstRow: true,
                takes: TakesAsset, drop: (at, objects) => Change(() => DropAssets(settings, at, objects)));
        }
        private void DeleteAsset(LocalizationSettings settings, AssetDefinition key) {
            if (!GUI.enabled || !settings.assets.Contains(key)) return;
            var usages = LocalizationReferences.Find(key.id).ToArray();
            if (usages.Length > 0) throw new InvalidOperationException("Asset key is used:\n" + string.Join("\n", usages));
            Undo.RecordObject(settings, "Delete asset key declaration"); settings.assets.Remove(key); Save(settings);
            report = "Deletion staged. " + LocalizationApply.Label + " checks callers; game assets and their Addressables entries are retained.";
        }
        private static void Save(LocalizationSettings settings) { EditorUtility.SetDirty(settings); DeferredSave.Request(settings); LocalizationValidation.Invalidate(); }
        private void RemoveLanguage(LocalizationSettings settings, LanguageDefinition language) {
            if (!GUI.enabled || !settings.languages.Contains(language)) return;
            if (language.tag == settings.source) throw new InvalidOperationException("The source language cannot be removed. Choose another source first.");
            var usages = LocalizationReferences.Find(language.id).ToArray();
            if (usages.Length > 0) throw new InvalidOperationException("Language is used:\n" + string.Join("\n", usages));
            Undo.RecordObject(settings, "Remove language declaration"); settings.languages.Remove(language); Save(settings);
        }
        private static string Unique(string name, System.Collections.Generic.IEnumerable<string> names) {
            var used = names.ToHashSet(StringComparer.Ordinal); var result = name; var suffix = 1;
            while (used.Contains(result)) result = name + suffix++;
            return result;
        }
        private static void Move<T>(LocalizationSettings settings, System.Collections.Generic.List<T> items, T item, T target) {
            if (!GUI.enabled || !items.Contains(item) || !items.Contains(target) || Equals(item, target)) return;
            Undo.RecordObject(settings, "Reorder localization declarations"); var to = items.IndexOf(target); items.Remove(item); items.Insert(to, item); Save(settings);
        }
        private void DuplicateText(LocalizationSettings settings, KeyDefinition source) {
            if (!GUI.enabled || !settings.keys.Contains(source)) return;
            var key = new KeyDefinition { path = Unique(source.path + "Copy", settings.keys.Select(k => k.path)), context = source.context, smart = source.smart, allowEmpty = source.allowEmpty, plain = source.plain,
                args = source.args.Select(a => new ArgumentDefinition { name = a.name, kind = a.kind, sample = a.sample }).ToList() };
            Undo.RecordObject(settings, "Duplicate text key"); settings.keys.Insert(settings.keys.IndexOf(source) + 1, key); LocalizationAuthoring.CreateEntry(settings, key);
            foreach (var language in settings.languages.Where(l => l.enabled)) {
                var table = LocalizationAuthoring.Texts(settings).GetTable(language.tag) as StringTable;
                if (table != null) LocalizationAuthoring.SetText(settings, key, language.tag, table.GetEntry(source.entry)?.LocalizedValue ?? "");
            }
            selectedText = key.id; search = ""; FoldText(key, true); Save(settings);
        }
        private void DuplicateArgument(LocalizationSettings settings, KeyDefinition key, ArgumentDefinition source) {
            if (!GUI.enabled || !settings.keys.Contains(key) || !key.args.Contains(source)) return;
            Undo.RecordObject(settings, "Duplicate argument");
            var argument = new ArgumentDefinition { name = Unique(source.name + "Copy", key.args.Select(a => a.name)), kind = source.kind, sample = source.sample };
            key.args.Insert(key.args.IndexOf(source) + 1, argument); SessionState.SetBool("RiseOn.Localization.Argument." + argument.id, true); Save(settings);
        }
        private void RemoveArgument(LocalizationSettings settings, KeyDefinition key, ArgumentDefinition argument) {
            if (!GUI.enabled || !settings.keys.Contains(key) || !key.args.Contains(argument)) return;
            Undo.RecordObject(settings, "Remove argument"); key.args.Remove(argument); Save(settings);
        }
        private void DuplicateAsset(LocalizationSettings settings, AssetDefinition source) {
            if (!GUI.enabled || !settings.assets.Contains(source)) return;
            LocalizationAuthoring.AddAsset(settings, source.kind); var key = settings.assets.Last();
            key.path = Unique(source.path + "Copy", settings.assets.Where(k => k != key).Select(k => k.path));
            settings.assets.Remove(key); settings.assets.Insert(settings.assets.IndexOf(source) + 1, key);
            foreach (var language in settings.languages.Where(l => l.enabled)) {
                var table = LocalizationAuthoring.Assets(settings).GetTable(language.tag) as AssetTable;
                if (table == null) continue;
                var asset = LocalizationAuthoring.MappedAsset(table, source.entry, LocalizationAuthoring.AssetType(source.kind));
                if (asset != null) LocalizationAuthoring.SetAsset(settings, key, language.tag, asset);
            }
            OpenAsset(key); Save(settings);
        }
        private static void OpenAsset(AssetDefinition key) { SessionState.SetBool("RiseOn.Localization.Assets", true); SessionState.SetBool("RiseOn.Localization.Asset." + key.id, true); }
        private static bool TakesAsset(UnityEngine.Object asset) => asset != null && EditorUtility.IsPersistent(asset) && asset is Sprite or TMPro.TMP_FontAsset or Font;
        private static void DropAssets(LocalizationSettings settings, int at, System.Collections.Generic.IReadOnlyList<UnityEngine.Object> objects) {
            if (!GUI.enabled || objects == null || at < 0 || at > settings.assets.Count) return;
            foreach (var asset in objects.Where(TakesAsset)) {
                var kind = asset is Sprite ? LocalizedAssetKind.Sprite : asset is TMPro.TMP_FontAsset ? LocalizedAssetKind.TmpFont : LocalizedAssetKind.LegacyFont;
                LocalizationAuthoring.AddAsset(settings, kind); var key = settings.assets.Last();
                settings.assets.Remove(key); settings.assets.Insert(at++, key);
                LocalizationAuthoring.SetAsset(settings, key, settings.source, asset); OpenAsset(key);
            }
            Save(settings);
        }
        private void HeaderDrop(Section section, LocalizationSettings settings) {
            var current = Event.current;
            if (!GUI.enabled || !section.Bar.Contains(current.mousePosition) || current.type is not (EventType.DragUpdated or EventType.DragPerform)) return;
            var objects = DragAndDrop.objectReferences.Where(TakesAsset).ToArray(); if (objects.Length == 0) return;
            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            if (current.type == EventType.DragPerform) { DragAndDrop.AcceptDrag(); Change(() => DropAssets(settings, settings.assets.Count, objects)); }
            current.Use();
        }
        private void ItemMenu(Rect header, Action duplicate, Action remove) {
            if (!GUI.enabled || Event.current.type != EventType.ContextClick || !header.Contains(Event.current.mousePosition)) return;
            var epoch = listEpoch; var invoked = false; var menu = new GenericMenu();
            void Invoke(Action action) { if (epoch != listEpoch || invoked || !GUI.enabled) return; invoked = true; Change(action); }
            if (duplicate != null) menu.AddItem(new GUIContent("Duplicate"), false, () => Invoke(duplicate));
            menu.AddItem(new GUIContent("Delete"), false, () => Invoke(remove));
            menu.ShowAsContext(); Event.current.Use();
        }
        private void DrawTranslation(LocalizationSettings settings) {
            using var section = Section.Foldout("RiseOn.Localization.Translation", "Auto Translation", open: false);
            if (!section.Open) return;
            ChoiceFieldUtility.Enum(new GUIContent("Service"), LocalizationTranslation.Service, (TranslationService service) => LocalizationTranslation.Service = service);
            EditorGUILayout.HelpBox(LocalizationTranslation.Service switch {
                TranslationService.Microsoft => "Microsoft F0 is the default. Check your resource's plan and region. Standard API receives key/comment in a separate HTML context block; context quality is not guaranteed.",
                TranslationService.DeepL => "DeepL API Free endpoint. Verify your account's plan and supported language pair; no paid endpoint or retry is selected automatically.",
                TranslationService.Google => "Google Basic v2 NMT requires billing. Free credits are not a hard spending cap; set account quotas before sending.",
                TranslationService.GoogleFree => "Google (free, sign in) creates a temporary spreadsheet in your Drive, evaluates GOOGLETRANSLATE, reads the result, then deletes the file. Scope is drive.file; no other Drive files are read. Sheets quota errors are reported and are not retried indefinitely.",
                _ => "Choose a Gemini text model with a verified free tier in your account. Free-tier content may be used to improve Google's products. Source/context are sent to Google. No paid/preview model is chosen for you."
            }, MessageType.Info);
            if (LocalizationTranslation.Service is TranslationService.GoogleFree) {
                EditorGUILayout.LabelField(GoogleSheetsTranslation.HasSession ? "Google account: signed in" : "Google account: not configured");
                using (new EditorGUI.DisabledScope(LocalizationTranslation.Busy)) {
                    if (!GoogleSheetsTranslation.HasSession && GUILayout.Button("Sign in to Google")) SignInGoogle();
                    if (GoogleSheetsTranslation.HasSession && GUILayout.Button("Sign out of Google")) GoogleSheetsTranslation.SignOut();
                }
            } else {
                var key = EditorGUILayout.PasswordField("Machine API key", LocalizationTranslation.Key); if (key != LocalizationTranslation.Key) LocalizationTranslation.Key = key;
                if (GUILayout.Button("Clear Key")) LocalizationTranslation.Key = "";
            }
            if (LocalizationTranslation.Service is TranslationService.Microsoft) LocalizationTranslation.Region = EditorGUILayout.TextField("Region", LocalizationTranslation.Region);
            if (LocalizationTranslation.Service is TranslationService.Gemini) LocalizationTranslation.Model = EditorGUILayout.TextField("Model", LocalizationTranslation.Model);
            ChoiceFieldUtility.Value(new GUIContent("Keys"), new[] { ("All text keys", (string)null) }.Concat(settings.keys.Select(k => (k.path, k.id))).ToArray(), selectedText, id => selectedText = id);
            ChoiceFieldUtility.Value(new GUIContent("Target"), new[] { ("All enabled targets", (string)null) }.Concat(settings.languages.Where(l => l.enabled && l.tag != settings.source).Select(l => (l.nativeName, l.tag))).ToArray(), translationLocale, tag => translationLocale = tag);
            EditorGUILayout.HelpBox("Sends source text, key/context and argument samples for the selected key (or every key when none is selected). Only empty non-AllowEmpty cells are filled with Undo after structure validation. API keys are machine EditorPrefs, not encrypted vault storage; " + LocalizationApply.Label + " and builds never send requests.", MessageType.Info);
            using (new EditorGUI.DisabledScope(LocalizationTranslation.Busy || (LocalizationTranslation.Service is TranslationService.GoogleFree ? !GoogleSheetsTranslation.HasSession : string.IsNullOrEmpty(LocalizationTranslation.Key)))) {
                if (GUILayout.Button("Translate Empty Cells")) {
                    var selected = settings.keys.Where(k => selectedText == null || k.id == selectedText).ToArray();
                    var characters = selected.Sum(k => (LocalizationAuthoring.Texts(settings)?.GetTable(settings.source) as StringTable)?.GetEntry(k.entry)?.LocalizedValue?.Length ?? 0);
                    if (EditorUtility.DisplayDialog("Send localization content", $"Send up to {selected.Length} keys, {characters} source characters per target, plus context, to {LocalizationTranslation.Service}? Only the chosen target scope is included. Check account quota/plan first.", "Translate", "Cancel")) Translate(settings);
                }
            }
            if (LocalizationTranslation.Busy && GUILayout.Button("Cancel translation")) LocalizationTranslation.cancellation.Cancel();
        }
        private async void Translate(LocalizationSettings settings) { try { await LocalizationTranslation.Translate(settings, selectedText, translationLocale); } catch (Exception error) { report = error.Message; reportIsError = true; } RepaintUtility.Request(); }
        private async void SignInGoogle() { try { await GoogleSheetsTranslation.SignIn(new System.Threading.CancellationToken()); report = "Google sign-in complete. The refresh token is stored in machine EditorPrefs only."; reportIsError = false; } catch (Exception error) { report = error.Message; reportIsError = true; } RepaintUtility.Request(); }
        private void DrawButton(string label, Action action) { if (GUILayout.Button(label)) Run(action); }
        private void Run(Action action) {
            if (!GUI.enabled) return;
            try { reportIsError = false; action(); LocalizationValidation.Invalidate(); }
            catch (Exception error) when (error is not ExitGUIException) { report = error.Message; reportIsError = true; }
        }
        private void Change(Action action) {
            if (!GUI.enabled) return;
            Undo.IncrementCurrentGroup(); var group = Undo.GetCurrentGroup();
            try { reportIsError = false; action(); LocalizationValidation.Invalidate(); }
            catch (Exception error) when (error is not ExitGUIException) { Undo.RevertAllDownToGroup(group); LocalizationValidation.Invalidate(); report = error.Message; reportIsError = true; }
            finally { Undo.CollapseUndoOperations(group); }
        }
        private void UndoRedo() {
            // SectionRows retains drag indices and a deferred operation until repaint. Undo may
            // replace/reorder declarations before that repaint, so discard those row instances.
            listEpoch++; languageRows = new(); textRows = new(); assetRows = new(); argumentLists = new();
            QueueValidation();
        }
        private void QueueValidation() { if (!pageActive || validationQueued) return; cachedIssues = Array.Empty<SettingsIssue>(); validationQueued = true; EditorApplication.delayCall += RefreshValidation; }
        private void RefreshValidation() {
            EditorApplication.delayCall -= RefreshValidation; validationQueued = false; if (!pageActive) return; var revision = LocalizationValidation.Revision;
            try { pageSettings = LocalizationAuthoring.Find(); if (entrySnapshot == null && pageSettings != null) entrySnapshot = EditorJsonUtility.ToJson(pageSettings); WatchContentInputs(LocalizationContentBuild.ValidationInputs()); var issues = LocalizationValidation.Issues(pageSettings).ToList(); if (pageSettings != null && !string.IsNullOrEmpty(pageSettings.appliedSchema)) try { LocalizationContentBuild.Validate(pageSettings, EditorUserBuildSettings.activeBuildTarget); } catch (UnityEditor.Build.BuildFailedException error) { issues.Add(new SettingsIssue(BuildTarget.NoTarget, true, error.Message, "Build Localization Content", () => Run(LocalizationContentBuild.Build))); } cachedIssues = issues.ToArray(); }
            catch (Exception error) { cachedIssues = new[] { new SettingsIssue(BuildTarget.NoTarget, true, "Catalog validation failed: " + error.Message) }; }
            validatedRevision = revision; if (revision != LocalizationValidation.Revision) QueueValidation(); RepaintUtility.Request();
        }
        private void ReleaseContentWatchers() { foreach (var watcher in contentWatchers) watcher.Dispose(); contentWatchers.Clear(); }
        private void WatchContentInputs(string[] inputs) { ReleaseContentWatchers(); var paths = inputs.Where(File.Exists).Select(Path.GetFullPath).ToHashSet(StringComparer.OrdinalIgnoreCase); foreach (var directory in paths.Select(Path.GetDirectoryName).Where(path => path != null).Distinct(StringComparer.OrdinalIgnoreCase)) { var watcher = new FileSystemWatcher(directory) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size }; FileSystemEventHandler changed = (_, e) => { if (paths.Contains(e.FullPath)) System.Threading.Interlocked.Exchange(ref contentInputsChanged, 1); }; watcher.Changed += changed; watcher.Created += changed; watcher.Deleted += changed; watcher.Renamed += (_, e) => { if (paths.Contains(e.FullPath) || paths.Contains(e.OldFullPath)) System.Threading.Interlocked.Exchange(ref contentInputsChanged, 1); }; watcher.Error += (_, _) => System.Threading.Interlocked.Exchange(ref contentInputsChanged, 1); watcher.EnableRaisingEvents = true; contentWatchers.Add(watcher); } }
        private bool Edit(LocalizationSettings settings, Func<Action> draw) {
            // Draw into locals. Record the complete settings only when a field actually commits a change,
            // including while SectionRows draws the dragged item again for its overlay.
            EditorGUI.BeginChangeCheck(); var apply = draw();
            if (!EditorGUI.EndChangeCheck() || !GUI.enabled) return true;
            Change(() => { Undo.RecordObject(settings, "Edit localization declaration"); apply(); Save(settings); });
            return !reportIsError;
        }
    }
    [CustomEditor(typeof(LocalizationSettings))]
    internal sealed class LocalizationSettingsInspector : UnityEditor.Editor {
        public override void OnInspectorGUI() { if (GUILayout.Button("Open Localization Settings")) SettingsService.OpenProjectSettings(LocalizationSettingsProvider.Page); }
    }
}
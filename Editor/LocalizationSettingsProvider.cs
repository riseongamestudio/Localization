using System;
using System.Globalization;
using System.IO;
using System.Linq;
using RiseOn.Utils.Editor;
using RiseOn.Utils.Editor.SearchWindow;
using Sirenix.Utilities.Editor;
using Sirenix.OdinInspector;
using UnityEditor;
using UnityEngine;
using UnityEngine.Localization.Tables;

namespace RiseOn.Localization.Editor {
    internal sealed class LocalizationSettingsProvider : SettingsProvider {
        internal const string Page = "Project/RiseOn/Localization";
        private string selectedText, selectedAsset, search = "", report, translationLocale;
        private Vector2 scroll;
        private string previewKey, previewLocale, previewOutput;
        private bool previewPseudo;
        private readonly System.Collections.Generic.Dictionary<string, string> previewArguments = new(StringComparer.Ordinal);
        private bool reportIsError, drawn;
        private static bool reloading;
        private string entrySnapshot;
        [InitializeOnLoadMethod] private static void WatchReload() { AssemblyReloadEvents.beforeAssemblyReload += () => reloading = true; }
        private LocalizationRename.Preview preview;
        internal LocalizationSettingsProvider() : base(Page, SettingsScope.Project) { label = "Localization"; }
        [SettingsProvider] private static SettingsProvider Create() { return new LocalizationSettingsProvider(); }
        [MenuItem("RiseOn/Localization/Settings")] private static void Open() { SettingsService.OpenProjectSettings(Page); }
        public override void OnActivate(string context, UnityEngine.UIElements.VisualElement root) {
            previewOutput = null; drawn = false;
            var settings = LocalizationAuthoring.Find(); entrySnapshot = settings == null ? null : EditorJsonUtility.ToJson(settings);
            LocalizationValidation.Invalidate();
        }
        public override void OnDeactivate() {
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
            scroll = EditorGUILayout.BeginScrollView(scroll);
            var settings = LocalizationAuthoring.Find();
            drawn = true;
            if (entrySnapshot == null && settings != null) entrySnapshot = EditorJsonUtility.ToJson(settings);
            SettingsIssue.Draw(LocalizationValidation.Issues(settings));
            if (settings != null && !string.IsNullOrEmpty(settings.appliedSchema)) {
                try { LocalizationContentBuild.Validate(settings, EditorUserBuildSettings.activeBuildTarget); }
                catch (UnityEditor.Build.BuildFailedException cause) { SettingsIssue.Draw(new[] { new SettingsIssue(BuildTarget.NoTarget, true, cause.Message, "Build Localization Content", LocalizationContentBuild.Build) }); }
            }
            if (report != null) EditorGUILayout.HelpBox(report, reportIsError ? MessageType.Error : MessageType.Info);
            if (!string.IsNullOrEmpty(LocalizationTranslation.Report)) EditorGUILayout.HelpBox(LocalizationTranslation.Report, LocalizationTranslation.HasFailures ? MessageType.Error : MessageType.Info);
            if (settings == null) { EditorGUILayout.EndScrollView(); return; }
            using (var section = new Section(LocalizationApply.Label, "Changes take effect only after " + LocalizationApply.Label + ". Refactor writes reviewed scripts; Revert only restores the declaration schema, never scripts or translation values.")) {
                DrawButton(LocalizationApply.Label, () => { if (EditorUtility.DisplayDialog(LocalizationApply.Label, "Update table names/schema metadata, delete removed entries from all translations, and generate typed keys? This does not refactor scripts or restore translation values.", LocalizationApply.Label, "Cancel")) LocalizationAuthoring.Apply(settings); });
                DrawButton("Preview renames", () => { preview = LocalizationRename.Create(settings); report = "Reviewed files:\n" + string.Join("\n", preview.Paths); });
                if (preview != null) DrawButton("Refactor", () => { var paths = LocalizationRename.Refactor(settings, preview); report = "Scripts changed; use " + LocalizationApply.Label + " next. Script files use source control, not asset Undo:\n" + string.Join("\n", paths); preview = null; });
                if (File.Exists("UserSettings/RiseOnLocalizationSchema.json")) DrawButton("Revert declaration edits", () => { if (!EditorUtility.DisplayDialog("Revert declaration edits", "Restore the applied declaration schema? Translation values and refactored scripts stay as edited.", "Revert declaration edits", "Cancel")) return; LocalizationAuthoring.Revert(settings); report = "Declaration schema restored. Refactored scripts and Unity table values were not undone."; });
            }
            using (var section = Section.Foldout("RiseOn.Localization.Setup", "Setup", "Each action changes only the fields named below.", open: true)) {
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
                    DrawButton("Open Bootstrapper", () => SettingsService.OpenProjectSettings("Project/RiseOn/Bootstrapper"));
                    var addressables = LocalizationAuthoring.Addressables;
                    if (addressables != null) EditorGUILayout.LabelField("Play mode", addressables.ActivePlayModeDataBuilder?.Name ?? "Missing", Section.CutLabel);
                }
            }
            DrawLanguages(settings); DrawTexts(settings); DrawAssets(settings);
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
            using (var section = Section.Foldout("RiseOn.Localization.Preview", "Validation / Preview", "Preview reads current table values with temporary scalar samples. It never changes the runtime language, saved selection, or tables.", open: true)) {
                if (section.Open) {
                    ChoiceFieldUtils.Value(new GUIContent("Key"), settings.keys.Select(key => (key.path, key.id)).ToArray(), previewKey, value => { previewKey = value; previewArguments.Clear(); previewOutput = null; });
                    ChoiceFieldUtils.Value(new GUIContent("Language"), settings.languages.Where(language => language.enabled).Select(language => (language.nativeName, language.tag)).ToArray(), previewLocale, value => { previewLocale = value; previewOutput = null; });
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
                    Edit(settings, () => { settings.generatedNamespace = EditorGUILayout.TextField("Namespace", settings.generatedNamespace); settings.output = EditorGUILayout.TextField("Input file", settings.output); });
                    EditorGUILayout.HelpBox(LocalizationApply.Label + " writes TextKeys, Languages, AssetKeys and typed args beside the declaration input. Choose a folder in the game assembly that uses these keys. Opening settings and building never regenerate this output.", MessageType.Info);
                    DrawButton("Find selected key usages", () => { report = string.Join("\n", LocalizationReferences.Find(selectedText ?? throw new InvalidOperationException("Select a key."))); });
                    DrawButton("Find hardcoded text candidates", () => { report = string.Join("\n", AssetDatabase.FindAssets("t:Prefab").Select(AssetDatabase.GUIDToAssetPath).Where(p => p.StartsWith("Assets/", StringComparison.Ordinal)).Where(p => { var asset = AssetDatabase.LoadAssetAtPath<GameObject>(p); return asset != null && (asset.GetComponentsInChildren<TMPro.TMP_Text>(true).Any(t => !string.IsNullOrWhiteSpace(t.text) && t.GetComponent<LocalizedTmpText>() == null) || asset.GetComponentsInChildren<UnityEngine.UI.Text>(true).Any(t => !string.IsNullOrWhiteSpace(t.text) && t.GetComponent<LocalizedLegacyText>() == null)); })); });
                }
            }
            EditorGUILayout.EndScrollView();
        }
        private void DrawLanguages(LocalizationSettings settings) {
            using var section = new Section("Languages", "Source defaults to English; Auto reads native preferences. Add only languages the game ships.", buttons: 1);
            var choices = CultureInfo.GetCultures(CultureTypes.NeutralCultures | CultureTypes.SpecificCultures).Where(c => !string.IsNullOrEmpty(c.Name) && !settings.languages.Any(l => string.Equals(l.tag, c.Name, StringComparison.OrdinalIgnoreCase))).Select(c => (c.EnglishName + " (" + c.Name + ")", c.Name)).ToArray();
            if (section.Button(0, SdfIconType.Plus, "Add a language")) ChoiceSearchWindow.Open(section.ButtonRect(0), "Add language", choices.Select(choice => new SearchChoice<string>(choice.Item1, choice.Item2)), tag => {
                Undo.RecordObject(settings, "Add language"); var culture = CultureInfo.GetCultureInfo(tag);
                var symbol = tag switch { "vi" => "Vietnamese", "zh-Hans" => "ChineseSimplified", "zh-Hant" => "ChineseTraditional", _ => new string(culture.EnglishName.Where(char.IsLetterOrDigit).ToArray()) };
                settings.languages.Add(new LanguageDefinition { tag = tag, symbol = symbol, nativeName = culture.NativeName });
                EditorUtility.SetDirty(settings); DeferredSave.Request(settings); LocalizationValidation.Invalidate();
            });
            foreach (var language in settings.languages.ToArray()) {
                EditorGUILayout.LabelField(language.tag + " — " + language.nativeName, EditorStyles.boldLabel);
                Edit(settings, () => {
                    language.enabled = EditorGUILayout.Toggle("Enabled", language.enabled);
                    language.symbol = EditorGUILayout.TextField("Code name", language.symbol);
                    language.nativeName = EditorGUILayout.TextField("Native name", language.nativeName);
                });
                if (language.tag != settings.source) DrawButton("Remove " + language.tag, () => {
                    var usages = LocalizationReferences.Find(language.id).ToArray();
                    if (usages.Length > 0) throw new InvalidOperationException("Language is used:\n" + string.Join("\n", usages));
                    Undo.RecordObject(settings, "Remove language declaration"); settings.languages.Remove(language); EditorUtility.SetDirty(settings); DeferredSave.Request(settings);
                    report = "Language removed from the pack declaration. Unity Locale assets and game AvailableLocales are retained. " + LocalizationApply.Label + " checks generated language callers.";
                });
            }
            ChoiceFieldUtils.Value(new GUIContent("Source"), settings.languages.Select(l => (l.tag, l.tag)).ToArray(), settings.source, tag => { Undo.RecordObject(settings, "Select source locale"); settings.source = tag; EditorUtility.SetDirty(settings); DeferredSave.Request(settings); LocalizationValidation.Invalidate(); });
        }
        private void DrawTexts(LocalizationSettings settings) {
            using var section = new Section("Text Keys", "Translations are edited directly in Unity String Tables; no second translation database is stored here.", buttons: 2);
            if (section.Button(0, SdfIconType.Plus, "Add a text key")) Run(() => { LocalizationAuthoring.AddText(settings); selectedText = settings.keys.Last().id; });
            if (section.Button(1, SdfIconType.X, "Delete the selected text key declaration")) Run(() => DeleteText(settings));
            if (LocalizationAuthoring.Texts(settings) == null) { EditorGUILayout.LabelField("Create GameText to add a key."); return; }
            search = EditorGUILayout.TextField("Search", search);
            foreach (var key in settings.keys.Where(k => k.path.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0).ToArray()) if (GUILayout.Button(key.path, selectedText == key.id ? EditorStyles.miniButtonMid : EditorStyles.miniButton)) selectedText = key.id;
            var selected = settings.keys.FirstOrDefault(k => k.id == selectedText);
            if (selected == null) { EditorGUILayout.HelpBox("Select a key to edit its text, context and arguments.", MessageType.Info); return; }
            Edit(settings, () => {
                selected.path = EditorGUILayout.TextField("Key path", selected.path);
                selected.context = EditorGUILayout.TextField("Context", selected.context);
                selected.allowEmpty = EditorGUILayout.Toggle("Allow empty", selected.allowEmpty);
                selected.plain = EditorGUILayout.Toggle("Plain output", selected.plain);
                var smart = EditorGUILayout.Toggle("Smart", selected.smart);
                if (smart != selected.smart) {
                    selected.smart = smart;
                    foreach (var language in settings.languages.Where(l => l.enabled)) {
                        var table = (StringTable)LocalizationAuthoring.Texts(settings).GetTable(language.tag);
                        if (table != null) LocalizationAuthoring.SetText(settings, selected, language.tag, table.GetEntry(selected.entry)?.LocalizedValue ?? "");
                    }
                }
            });
            foreach (var argument in selected.args.ToArray()) {
                Edit(settings, () => { argument.name = EditorGUILayout.TextField("Argument", argument.name); argument.sample = EditorGUILayout.TextField("Sample", argument.sample); });
                ChoiceFieldUtils.Enum(new GUIContent("Type"), argument.kind, (ArgumentKind value) => { Undo.RecordObject(settings, "Change argument type"); argument.kind = value; EditorUtility.SetDirty(settings); DeferredSave.Request(settings); LocalizationValidation.Invalidate(); });
                DrawButton("Remove argument " + argument.name, () => { Undo.RecordObject(settings, "Remove argument"); selected.args.Remove(argument); EditorUtility.SetDirty(settings); DeferredSave.Request(settings); });
            }
            DrawButton("Add argument", () => { Undo.RecordObject(settings, "Add argument"); selected.args.Add(new ArgumentDefinition { name = "value" + selected.args.Count }); EditorUtility.SetDirty(settings); DeferredSave.Request(settings); });
            foreach (var language in settings.languages.Where(l => l.enabled)) {
                var table = LocalizationAuthoring.Texts(settings).GetTable(language.tag) as StringTable;
                if (table == null) continue;
                EditorGUILayout.LabelField(language.nativeName + " (" + language.tag + ")", Section.CutLabel);
                var old = table.GetEntry(selected.entry)?.LocalizedValue ?? "";
                var value = EditorGUILayout.TextArea(old, GUILayout.MinHeight(EditorGUIUtility.singleLineHeight * 2));
                if (old != value) LocalizationAuthoring.SetText(settings, selected, language.tag, value);
            }

        }
        private void DeleteText(LocalizationSettings settings) {
            var selected = settings.keys.FirstOrDefault(key => key.id == selectedText);
            if (selected == null) throw new InvalidOperationException("Select a text key first.");
            var usages = LocalizationReferences.Find(selected.id).ToArray();
            if (usages.Length > 0) throw new InvalidOperationException("Key is used:\n" + string.Join("\n", usages));
            Undo.RecordObject(settings, "Delete text key declaration"); settings.keys.Remove(selected); EditorUtility.SetDirty(settings); DeferredSave.Request(settings);
            selectedText = null; report = "Deletion staged. " + LocalizationApply.Label + " checks semantic code usages before removing the table entry.";
        }
        private void DrawAssets(LocalizationSettings settings) {
            using var section = Section.Foldout("RiseOn.Localization.Assets", "Assets / Fonts", open: true, buttons: 2);
            if (section.Button(0, SdfIconType.Plus, "Add a sprite or font key")) ChoiceSearchWindow.Open(section.ButtonRect(0), "Asset type", new[] { new SearchChoice<LocalizedAssetKind>("Sprite", LocalizedAssetKind.Sprite), new SearchChoice<LocalizedAssetKind>("TMP font", LocalizedAssetKind.TmpFont), new SearchChoice<LocalizedAssetKind>("Legacy font", LocalizedAssetKind.LegacyFont) }, kind => Run(() => { LocalizationAuthoring.AddAsset(settings, kind); selectedAsset = settings.assets.Last().id; }), search: false);
            if (section.Button(1, SdfIconType.X, "Delete the selected asset key declaration")) Run(() => DeleteAsset(settings));
            if (!section.Open) return;
            foreach (var key in settings.assets) if (GUILayout.Button(key.path)) selectedAsset = key.id;
            var selected = settings.assets.FirstOrDefault(k => k.id == selectedAsset);
            if (selected == null) { EditorGUILayout.LabelField("Add or select a sprite/font key.", Section.CutLabel); return; }
            Edit(settings, () => selected.path = EditorGUILayout.TextField("Key path", selected.path));
            var collection = LocalizationAuthoring.Assets(settings);
            foreach (var language in settings.languages.Where(l => l.enabled)) {
                var table = collection?.GetTable(language.tag) as AssetTable;
                if (table == null) continue;
                var type = LocalizationAuthoring.AssetType(selected.kind); var old = LocalizationAuthoring.MappedAsset(table, selected.entry, type);
                var asset = EditorGUILayout.ObjectField(language.tag, old, type, false);
                if (asset != old) Run(() => LocalizationAuthoring.SetAsset(settings, selected, language.tag, asset));
            }

        }
        private void DeleteAsset(LocalizationSettings settings) {
            var selected = settings.assets.FirstOrDefault(key => key.id == selectedAsset);
            if (selected == null) throw new InvalidOperationException("Select an asset key first.");
            var usages = LocalizationReferences.Find(selected.id).ToArray();
            if (usages.Length > 0) throw new InvalidOperationException("Asset key is used:\n" + string.Join("\n", usages));
            Undo.RecordObject(settings, "Delete asset key declaration"); settings.assets.Remove(selected); EditorUtility.SetDirty(settings); DeferredSave.Request(settings);
            selectedAsset = null; report = "Deletion staged. " + LocalizationApply.Label + " checks callers; game assets and their Addressables entries are retained.";
        }
        private void DrawTranslation(LocalizationSettings settings) {
            using var section = Section.Foldout("RiseOn.Localization.Translation", "Auto Translation", open: false);
            if (!section.Open) return;
            ChoiceFieldUtils.Enum(new GUIContent("Service"), LocalizationTranslation.Service, (TranslationService service) => LocalizationTranslation.Service = service);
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
            ChoiceFieldUtils.Value(new GUIContent("Target"), new[] { ("All enabled targets", (string)null) }.Concat(settings.languages.Where(l => l.enabled && l.tag != settings.source).Select(l => (l.nativeName, l.tag))).ToArray(), translationLocale, tag => translationLocale = tag);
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
        private async void Translate(LocalizationSettings settings) { try { await LocalizationTranslation.Translate(settings, selectedText, translationLocale); } catch (Exception error) { report = error.Message; reportIsError = true; } RepaintUtils.Request(); }
        private async void SignInGoogle() { try { await GoogleSheetsTranslation.SignIn(new System.Threading.CancellationToken()); report = "Google sign-in complete. The refresh token is stored in machine EditorPrefs only."; reportIsError = false; } catch (Exception error) { report = error.Message; reportIsError = true; } RepaintUtils.Request(); }
        private void DrawButton(string label, Action action) { if (GUILayout.Button(label)) Run(action); }
        private void Run(Action action) { try { reportIsError = false; action(); LocalizationValidation.Invalidate(); } catch (Exception error) { report = error.Message; reportIsError = true; } }
        private static void Edit(LocalizationSettings settings, Action draw) {
            EditorGUI.BeginChangeCheck(); Undo.RecordObject(settings, "Edit localization declaration"); draw();
            if (!EditorGUI.EndChangeCheck()) return;
            EditorUtility.SetDirty(settings); DeferredSave.Request(settings); LocalizationValidation.Invalidate();
        }
    }
    [CustomEditor(typeof(LocalizationSettings))]
    internal sealed class LocalizationSettingsInspector : UnityEditor.Editor {
        public override void OnInspectorGUI() { if (GUILayout.Button("Open Localization Settings")) SettingsService.OpenProjectSettings(LocalizationSettingsProvider.Page); }
    }
}
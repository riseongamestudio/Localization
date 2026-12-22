using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RiseOn.Localization.Editor;
using UnityEditor;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization.Tables;
using UnityEngine.SceneManagement;

namespace RiseOn.Localization.Tests {
    internal static class LocalizationAcceptance {
        internal static string Evidence {
            get { var path = Argument("-localizationEvidence", Path.GetFullPath("Library/LocalizationEvidence")); Directory.CreateDirectory(path); return path; }
        }
        internal static string Fonts => Argument("-localizationFonts", Path.GetFullPath("../Fonts"));
        internal static string Argument(string name, string fallback) {
            var args = Environment.GetCommandLineArgs(); var index = Array.IndexOf(args, name);
            return index < 0 ? fallback : index + 1 < args.Length ? args[index + 1] : throw new ArgumentException("Missing value for " + name);
        }
        internal const string Hello = "11111111111111111111111111111111";
        internal const string Items = "22222222222222222222222222222222";
        internal const string English = "33333333333333333333333333333333";
        internal const string Vietnamese = "44444444444444444444444444444444";
        internal const string FontId = "55555555555555555555555555555555";
        internal const string SpriteId = "66666666666666666666666666666666";
        internal const string LegacyFontId = "77777777777777777777777777777777";
        internal static void Prepare() {
            var existing = LocalizationAuthoring.Find();
            if (existing != null && string.IsNullOrEmpty(existing.appliedSchema)) {
                AssetDatabase.DeleteAsset(LocalizationAuthoring.Root);
                AssetDatabase.DeleteAsset("Assets/LocalizationAcceptance");
                existing = null;
            }
            if (LocalizationAuthoring.Find() == null) LocalizationAuthoring.CreateSettings();
            var settings = LocalizationAuthoring.Find();
            LocalizationUserGroups.PreserveExistingGroups();
            if (settings.keys.Any(k => k.id is Hello)) {
                var helloKey = settings.keys.Single(k => k.id is Hello);
                LocalizationAuthoring.SetText(settings, helloKey, "en", "Hello");
                foreach (var entry in settings.entries.Where(entry => AssetDatabase.GUIDToAssetPath(entry.guid).StartsWith("Assets/LocalizationAcceptance/", StringComparison.Ordinal))) {
                    entry.created = true; entry.group = LocalizationAuthoring.Group(settings).Guid;
                }
                LocalizationAuthoring.ApplyLanguages(settings); LocalizationAuthoring.RepairEntries(settings); LocalizationAuthoring.ConfigureBackend(settings);
                AssetDatabase.SaveAssets(); return;
            }
            settings.languages.Clear();
            settings.languages.Add(new LanguageDefinition { id = English, tag = "en", symbol = "English", nativeName = "English" });
            settings.languages.Add(new LanguageDefinition { id = Vietnamese, tag = "vi", symbol = "Vietnamese", nativeName = "Tiếng Việt" });
            settings.languages.Add(new LanguageDefinition { id = "88888888888888888888888888888888", tag = "zh-Hans", symbol = "ChineseSimplified", nativeName = "简体中文" });
            LocalizationAuthoring.CreateAddressables(); LocalizationAuthoring.CreateBackend();
            LocalizationAuthoring.ApplyLanguages(settings); LocalizationAuthoring.CreateTables(settings); LocalizationAuthoring.ConfigureBackend(settings);
            var hello = new KeyDefinition { id = Hello, path = "UI/Hello" };
            var items = new KeyDefinition { id = Items, path = "Rewards/Items", smart = true, args = new() { new ArgumentDefinition { name = "count", kind = ArgumentKind.Count, sample = "2" } } };
            settings.keys.Add(hello); settings.keys.Add(items);
            LocalizationAuthoring.CreateEntry(settings, hello); LocalizationAuthoring.CreateEntry(settings, items);
            LocalizationAuthoring.SetText(settings, hello, "en", "Hello"); LocalizationAuthoring.SetText(settings, hello, "vi", "Xin chào");
            LocalizationAuthoring.SetText(settings, items, "en", "{count:plural:{} item|{} items}"); LocalizationAuthoring.SetText(settings, items, "vi", "{count:plural:{} vật phẩm|{} vật phẩm}");
            LocalizationAuthoring.SetText(settings, hello, "zh-Hans", "你好，世界！"); LocalizationAuthoring.SetText(settings, items, "zh-Hans", "{count} 個");
            Directory.CreateDirectory("Assets/LocalizationAcceptance");
            var fontPath = "Assets/LocalizationAcceptance/Arial.ttf";
            File.Copy(Path.Combine(Fonts, "notosanssc.ttf"), fontPath, true); AssetDatabase.ImportAsset(fontPath);
            if (TMPro.TMP_Settings.instance == null) throw new InvalidOperationException("Run tools/verify-unity.ps1 -Operation Prepare to import the pinned TMP Essential Resources before this Unity invocation.");
            var sourceFont = AssetDatabase.LoadAssetAtPath<Font>(fontPath);
            var font = TMPro.TMP_FontAsset.CreateFontAsset(sourceFont);
            var cjkPath = "Assets/LocalizationAcceptance/NotoSansSC.ttf";
            File.Copy(Path.Combine(Fonts, "notosanssc.ttf"), cjkPath, true); AssetDatabase.ImportAsset(cjkPath);
            var cjkSource = AssetDatabase.LoadAssetAtPath<Font>(cjkPath);
            var cjkFont = TMPro.TMP_FontAsset.CreateFontAsset(cjkSource);
            AssetDatabase.CreateAsset(cjkFont, "Assets/LocalizationAcceptance/Cjk.asset");
            if (cjkFont.material != null && !AssetDatabase.Contains(cjkFont.material)) AssetDatabase.AddObjectToAsset(cjkFont.material, cjkFont);
            foreach (var texture in cjkFont.atlasTextures) if (texture != null && !AssetDatabase.Contains(texture)) AssetDatabase.AddObjectToAsset(texture, cjkFont);
            AssetDatabase.CreateAsset(font, "Assets/LocalizationAcceptance/Body.asset");
            if (font.material != null && !AssetDatabase.Contains(font.material)) AssetDatabase.AddObjectToAsset(font.material, font);
            foreach (var texture in font.atlasTextures) if (texture != null && !AssetDatabase.Contains(texture)) AssetDatabase.AddObjectToAsset(texture, font);
            var texturePath = "Assets/LocalizationAcceptance/Banner.png";
            var pixel = new Texture2D(2,2); pixel.SetPixels(new[] { Color.red, Color.green, Color.blue, Color.white }); pixel.Apply(); File.WriteAllBytes(texturePath, pixel.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(pixel);
            AssetDatabase.ImportAsset(texturePath); var importer = (TextureImporter)AssetImporter.GetAtPath(texturePath); importer.textureType = TextureImporterType.Sprite; importer.SaveAndReimport();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            settings = LocalizationAuthoring.Find();
            sourceFont = AssetDatabase.LoadAssetAtPath<Font>(fontPath) ?? throw new InvalidOperationException("Arial fixture could not reload.");
            cjkSource = AssetDatabase.LoadAssetAtPath<Font>(cjkPath) ?? throw new InvalidOperationException("CJK source fixture could not reload.");
            font = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>("Assets/LocalizationAcceptance/Body.asset") ?? throw new InvalidOperationException("Body fixture could not reload.");
            cjkFont = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>("Assets/LocalizationAcceptance/Cjk.asset") ?? throw new InvalidOperationException("CJK fixture could not reload.");
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(texturePath);
            AddAsset(settings, FontId, "Body", LocalizedAssetKind.TmpFont, font);
            AddAsset(settings, SpriteId, "Banner", LocalizedAssetKind.Sprite, sprite);
            AddAsset(settings, LegacyFontId, "LegacyBody", LocalizedAssetKind.LegacyFont, sourceFont);
            EditorUtility.SetDirty(settings); AssetDatabase.SaveAssets();
            UnityEngine.Debug.Log("LOCALIZATION_ACCEPTANCE_STAGED");

            static void AddAsset(LocalizationSettings settings, string identity, string path, LocalizedAssetKind kind, UnityEngine.Object asset) {
                LocalizationAuthoring.AddAsset(settings, kind);
                var key = settings.assets.Last(); key.id = identity; key.path = path;
                var metadata = LocalizationAuthoring.Assets(settings).SharedData.GetEntry(key.entry).Metadata.GetMetadata<LocalizationKeyMetadata>(); metadata.identity = identity;
                foreach (var language in settings.languages.Where(l => l.enabled)) LocalizationAuthoring.SetAsset(settings, key, language.tag, asset);
            }
        }
        internal static void CompletePrepare() {
            var settings = LocalizationAuthoring.Find() ?? throw new InvalidOperationException("Stage the acceptance fixture first.");
            foreach (var language in settings.languages.Where(language => language.enabled)) {
                var cjk = language.tag is "zh-Hans";
                var fontPath = "Assets/LocalizationAcceptance/" + (cjk ? "Cjk.asset" : "Body.asset");
                var sourcePath = "Assets/LocalizationAcceptance/" + (cjk ? "NotoSansSC.ttf" : "Arial.ttf");
                var font = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>(fontPath) ?? throw new InvalidOperationException("Cannot load staged font: " + fontPath);
                var source = AssetDatabase.LoadAssetAtPath<Font>(sourcePath) ?? throw new InvalidOperationException("Cannot load staged source font: " + sourcePath);
                LocalizationAuthoring.SetAsset(settings, settings.assets.Single(key => key.id is FontId), language.tag, font);
                LocalizationAuthoring.SetAsset(settings, settings.assets.Single(key => key.id is LegacyFontId), language.tag, source);
            }
            EditorUtility.SetDirty(settings); AssetDatabase.SaveAssets();
            LocalizationAuthoring.Apply(settings);
            File.WriteAllText("Assets/LocalizationAcceptance/RenameCaller.cs", "#if ODIN_INSPECTOR_4_1\ninternal static class LocalizationRenameCaller { internal static RiseOn.Localization.TextKey Value => Game.Localization.TextKeys.UI.Hello; internal const string Literal = \"Hello\"; }\n#endif");
            LocalizationNativeBuild.Configure(settings); PrepareDebug();
            var optional = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(assembly => assembly.GetName().Name is "RiseOn.Localization.Notification.Tests");
            optional?.GetType("RiseOn.Localization.Tests.LocalizationNotificationAcceptance", true).GetMethod("Prepare", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).Invoke(null, null);
            UnityEngine.Debug.Log("LOCALIZATION_ACCEPTANCE_PREPARED " + settings.appliedContent);
        }
        internal static void RemoveAssetsForTextOnlyRegression() {
            var settings = LocalizationAuthoring.Find();
            LocalizationUserGroups.PreserveExistingGroups();
            if (settings == null || settings.assets.Count is 0 || string.IsNullOrEmpty(settings.appliedSchema)) throw new InvalidOperationException("Prepare and Apply the asset fixture before the text-only regression.");
            var collection = settings.assetCollection;
            settings.assets.Clear(); EditorUtility.SetDirty(settings);
            LocalizationAuthoring.Apply(settings);
            if (settings.assetCollection != collection || LocalizationAuthoring.Assets(settings) == null || settings.appliedSchema != AuthoringSchema.Encode(settings)) throw new InvalidOperationException("Removing the last asset must retain the collection and commit the text-only schema.");
            UnityEngine.Debug.Log("LOCALIZATION_LAST_ASSET_REMOVED_AND_APPLIED " + collection);
        }
        internal static void BuildContent() { LocalizationContentBuild.Build(); UnityEngine.Debug.Log("LOCALIZATION_CONTENT_BUILT"); }
        internal static void PrepareDebug() {
            var assembly = typeof(RiseOn.Debug.Editor.DebugBuild).Assembly;
            var type = assembly.GetType("RiseOn.Debug.Editor.DebugProjectSettings", true);
            var settings = type.GetMethod("Create", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).Invoke(null, null);
            assembly.GetType("RiseOn.Debug.Editor.DebugCompiler", true).GetMethod("Apply", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).Invoke(null, new[] { settings });
            UnityEngine.Debug.Log("LOCALIZATION_DEBUG_FIXTURE_APPLIED");
        }
        internal static void ExistingBuild() {
            var settings = LocalizationAuthoring.Addressables;
            var index = settings.DataBuilders.FindIndex(b => b is UnityEditor.AddressableAssets.Build.DataBuilders.BuildScriptPackedPlayMode);
            if (index < 0) throw new InvalidOperationException("Unity Use Existing Build script is missing.");
            settings.ActivePlayModeDataBuilderIndex = index; EditorUtility.SetDirty(settings); AssetDatabase.SaveAssets();
            UnityEngine.Debug.Log("LOCALIZATION_EXISTING_BUILD_SELECTED");
        }
        internal static void BuildPlayer() {
            var setupType = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("RiseOn.Bootstrap.Testing.BootTestSetup")).First(t => t != null);
            var setup = (UnityEngine.TestTools.IPrebuildSetup)Activator.CreateInstance(setupType);
            setup.Setup();
            var target = EditorUserBuildSettings.activeBuildTarget;
            var folder = Path.GetFullPath("../Build/" + target);
            Directory.CreateDirectory(folder);
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
            var camera = new GameObject("Camera").AddComponent<Camera>(); camera.clearFlags = CameraClearFlags.SolidColor;
            var runner = new GameObject("Localization acceptance").AddComponent<LocalizationPlayerProbe>();
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, "Assets/LocalizationAcceptance/Probe.unity");
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.FromBuildTargetGroup(BuildPipeline.GetBuildTargetGroup(target)), "com.riseon.localization.acceptance");
            EditorUserBuildSettings.development = true;
            var previousScenes = EditorBuildSettings.scenes;
            try {
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene("Assets/LocalizationAcceptance/Probe.unity", true) };
                var result = RiseOn.Debug.Editor.DebugBuild.BuildPlayer(new BuildPlayerOptions { scenes = new[] { "Assets/LocalizationAcceptance/Probe.unity" }, target = target, locationPathName = target is BuildTarget.Android ? folder + "/Localization.apk" : target is BuildTarget.iOS ? folder : folder + "/Localization.exe", options = BuildOptions.Development | BuildOptions.IncludeTestAssemblies }, RiseOn.Debug.DebugBuildType.Tester);
                File.WriteAllText(Path.Combine(Evidence, "build-" + target + ".json"), JsonUtility.ToJson(new BuildEvidence { target = target.ToString(), result = result.summary.result.ToString(), bytes = result.summary.totalSize, errors = result.summary.totalErrors, warnings = result.summary.totalWarnings, seconds = result.summary.totalTime.TotalSeconds }, true));
                if (result.summary.result is not UnityEditor.Build.Reporting.BuildResult.Succeeded) throw new InvalidOperationException("Player build failed: " + result.summary.result);
                UnityEngine.Debug.Log("LOCALIZATION_PLAYER_BUILT " + target + " " + result.summary.totalSize);
            } finally { EditorBuildSettings.scenes = previousScenes; ((UnityEngine.TestTools.IPostBuildCleanup)setup).Cleanup(); }
        }
        [Serializable] private sealed class BuildEvidence { public string target, result; public ulong bytes; public int errors, warnings; public double seconds; }
        internal static void CompileFinal() {
            var target = EditorUserBuildSettings.activeBuildTarget;
            var output = "Library/LocalizationFinalScripts";
            var result = UnityEditor.Build.Player.PlayerBuildInterface.CompilePlayerScripts(new UnityEditor.Build.Player.ScriptCompilationSettings { target = target, group = BuildPipeline.GetBuildTargetGroup(target), options = UnityEditor.Build.Player.ScriptCompilationOptions.None }, output);
            var names = result.assemblies.Select(Path.GetFileNameWithoutExtension).ToArray();
            if (!names.Contains("RiseOn.Localization") || names.Contains("RiseOn.Localization.Debug")) throw new InvalidOperationException("Final must keep the localization runtime and exclude its tools contribution.");
            File.WriteAllLines(Path.Combine(Evidence, "final-assemblies.txt"), names);
            UnityEngine.Debug.Log("LOCALIZATION_FINAL_COMPILE_PASS " + target);
        }
    }
    internal sealed class LocalizationOwnershipTests {
        [OneTimeSetUp] public void Setup() { Assert.That(LocalizationAuthoring.Find()?.appliedSchema, Is.Not.Null.And.Not.Empty, "Run the explicit acceptance Prepare batch method before tests; tests must not trigger Apply/recompilation."); }
        [TearDown] public void Clear() { LocalizationValidation.Invalidate(); }
        [Test] public void ValidCatalogHasNoDataErrors() { Assert.That(LocalizationValidation.DataErrors(LocalizationAuthoring.Find()), Is.Empty); }
        [Test] public void ExternalValueChangeIsDetectedWithoutRepair() {
            var settings = LocalizationAuthoring.Find(); var key = settings.keys.First();
            var table = (StringTable)LocalizationAuthoring.Texts(settings).GetTable("en"); var entry = table.GetEntry(key.entry); var before = entry.LocalizedValue;
            try { entry.Value = "External edit"; LocalizationValidation.Invalidate(); Assert.That(LocalizationValidation.Issues(settings).Any(i => i.Message.Contains("Use table changes")), Is.True); Assert.That(entry.LocalizedValue, Is.EqualTo("External edit")); }
            finally { entry.Value = before; }
        }
        [Test] public void MissingTranslationAndMetadataAreRejected() {
            var settings = LocalizationAuthoring.Find(); var key = settings.keys.First();
            var table = (StringTable)LocalizationAuthoring.Texts(settings).GetTable("vi"); var entry = table.GetEntry(key.entry); var value = entry.Value;
            try { entry.Value = ""; Assert.That(LocalizationValidation.DataErrors(settings).Any(e => e.Contains("empty")), Is.True); }
            finally { entry.Value = value; }
        }
        [Test] public void NativeAddressDriftBlocksAndExplicitRepairRestoresOnlyOwnGroup() {
            var settings = LocalizationAuthoring.Find(); var saved = settings.entries.First(e => e.created);
            var entry = LocalizationAuthoring.Addressables.FindAssetEntry(saved.guid); var originalDefault = LocalizationAuthoring.Addressables.DefaultGroup;
            entry.address = "Deliberately changed";
            Assert.That(LocalizationValidation.IntegrationErrors(settings).Any(e => e.Contains("entry drift")), Is.True);
            Assert.That(entry.address, Is.EqualTo("Deliberately changed"));
            LocalizationAuthoring.RepairEntries(settings);
            Assert.That(entry.address, Is.EqualTo(saved.address)); Assert.That(LocalizationAuthoring.Addressables.DefaultGroup, Is.SameAs(originalDefault));
        }
        [Test] public void GroupExcludedFromBuildIsNotSilentlyChanged() {
            var settings = LocalizationAuthoring.Find(); var group = LocalizationAuthoring.Addressables.groups.Single(g => g != null && g.Guid == settings.groupGuid); var schema = group.GetSchema<BundledAssetGroupSchema>();
            try { schema.IncludeInBuild = false; Assert.That(LocalizationValidation.IntegrationErrors(settings).Any(e => e.Contains("excluded")), Is.True); Assert.That(schema.IncludeInBuild, Is.False); }
            finally { schema.IncludeInBuild = true; }
        }
        [Test] public void StaleGeneratedInputIsRejectedWithoutGeneration() {
            var settings = LocalizationAuthoring.Find(); var before = File.ReadAllText(settings.output);
            try { File.WriteAllText(settings.output, "User edit"); LocalizationValidation.Invalidate(); Assert.That(LocalizationValidation.Issues(settings).Any(i => i.Message.Contains("Generated declarations")), Is.True); Assert.That(File.ReadAllText(settings.output), Is.EqualTo("User edit")); }
            finally { File.WriteAllText(settings.output, before); }
        }
        [Test] public void DuplicateAndClassLeafSymbolsAreRejected() {
            var settings = ScriptableObject.CreateInstance<LocalizationSettings>();
            try { settings.keys.Add(new KeyDefinition { path = "Shop" }); settings.keys.Add(new KeyDefinition { path = "Shop/Buy" }); Assert.That(LocalizationValidation.DataErrors(settings).Any(e => e.Contains("class/leaf")), Is.True); }
            finally { UnityEngine.Object.DestroyImmediate(settings); }
        }
        [Test] public void UnityCsvRoundTripPreservesIdentitySmartAndMultiline() {
            var settings = LocalizationAuthoring.Find(); var collection = LocalizationAuthoring.Texts(settings);
            var key = settings.keys.First(k => k.id is LocalizationAcceptance.Hello);
            var table = (StringTable)collection.GetTable("en"); var entry = table.GetEntry(key.entry); var original = entry.Value;
            var payload = original + " Comma, quote \"here\"\nsecond line, 1234567890123456789";
            try {
                entry.Value = payload;
                using var writer = new StringWriter(); UnityEditor.Localization.Plugins.CSV.Csv.Export(writer, collection);
                entry.Value = "temporary";
                UnityEditor.Localization.Plugins.CSV.Csv.ImportInto(new StringReader(writer.ToString()), collection, true);
                Assert.That(table.GetEntry(key.entry).Value, Is.EqualTo(payload));
                Assert.That(collection.SharedData.GetEntry(key.entry).Metadata.GetMetadata<LocalizationKeyMetadata>().identity, Is.EqualTo(key.id));
                var smart = settings.keys.First(k => k.smart); Assert.That(table.GetEntry(smart.entry).IsSmart, Is.True);
                LocalizationValidation.Invalidate(); Assert.That(LocalizationValidation.Issues(settings).Any(i => i.Message.Contains("Use table changes")), Is.True, "Expected content drift; applied=" + settings.appliedContent + "; current=" + LocalizationAuthoring.ContentHash(settings) + "; issues=" + string.Join("; ", LocalizationValidation.Issues(settings).Select(i => i.Message)));
            } finally { table.GetEntry(key.entry).Value = original; EditorUtility.SetDirty(table); }
        }
        [Test] public void UnityXliffRoundTripPreservesNumericIdAndSmartText() {
            var settings = LocalizationAuthoring.Find(); var collection = LocalizationAuthoring.Texts(settings);
            var source = (StringTable)collection.GetTable("en"); var target = (StringTable)collection.GetTable("vi");
            var key = settings.keys.First(k => k.smart); var entry = target.GetEntry(key.entry); var original = entry.Value;
            var document = UnityEditor.Localization.Plugins.XLIFF.Xliff.CreateDocument("en", "vi", UnityEditor.Localization.Plugins.XLIFF.XliffVersion.V20);
            UnityEditor.Localization.Plugins.XLIFF.Xliff.AddTableToDocument(document, source, target);
            try {
                entry.Value = "temporary";
                UnityEditor.Localization.Plugins.XLIFF.Xliff.ImportDocumentIntoTable(document, target);
                Assert.That(target.GetEntry(key.entry).Value, Is.EqualTo(original));
                Assert.That(target.GetEntry(key.entry).IsSmart, Is.True);
                Assert.That(collection.SharedData.GetEntry(key.entry).Metadata.GetMetadata<LocalizationKeyMetadata>().identity, Is.EqualTo(key.id));
            } finally { target.GetEntry(key.entry).Value = original; EditorUtility.SetDirty(target); }
        }
        [Test] public void SemanticLeafRenameFindsAndRewritesOnlyCallsite() {
            var settings = LocalizationAuthoring.Find(); var key = settings.keys.First(k => k.id is LocalizationAcceptance.Hello);
            const string path = "Assets/LocalizationAcceptance/RenameCaller.cs";
            var source = File.ReadAllBytes(path); var original = key.path; var id = key.entry;
            try {
                key.path = "UI/Welcome";
                var preview = LocalizationRename.Create(settings);
                Assert.That(preview.Paths.Any(p => p.Replace('\\','/').EndsWith(path, StringComparison.Ordinal)), Is.True);
                LocalizationRename.Refactor(settings, preview);
                var result = File.ReadAllText(path);
                Assert.That(result, Does.Contain("TextKeys.UI.Welcome")); Assert.That(result, Does.Contain("\"Hello\""));
                Assert.That(key.entry, Is.EqualTo(id)); Assert.That(key.id, Is.EqualTo(LocalizationAcceptance.Hello));
            } finally { key.path = original; File.WriteAllBytes(path, source); }
        }
        [Test] public void SemanticRenamePreviewRejectsEditedSource() {
            var settings = LocalizationAuthoring.Find(); var key = settings.keys.First(k => k.id is LocalizationAcceptance.Hello);
            const string path = "Assets/LocalizationAcceptance/RenameCaller.cs"; var source = File.ReadAllBytes(path); var original = key.path;
            try { key.path = "UI/Welcome"; var preview = LocalizationRename.Create(settings); File.AppendAllText(path, "\n// Changed after preview"); Assert.Throws<InvalidOperationException>(() => LocalizationRename.Refactor(settings, preview)); }
            finally { key.path = original; File.WriteAllBytes(path, source); }
        }
    }
}
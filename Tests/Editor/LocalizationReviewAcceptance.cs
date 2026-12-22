using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using RiseOn.Localization.Editor;

namespace RiseOn.Localization.Tests {
    internal static class LocalizationReviewAcceptance {
        private static TMP_FontAsset[] Fonts() {
            const string folder = "Assets/LocalizationReview";
            Directory.CreateDirectory(folder);
            var families = LocalizationReviewPlayer.Families;
            foreach (var family in families.Concat(new[] { "symbols" }).Distinct()) {
                var path = folder + "/" + family + ".asset";
                if (AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path) != null) continue;
                var sourcePath = folder + "/" + family + ".ttf";
                File.Copy(Path.Combine(LocalizationAcceptance.Fonts, family + ".ttf"), sourcePath, true);
                AssetDatabase.ImportAsset(sourcePath, ImportAssetOptions.ForceSynchronousImport);
                var source = AssetDatabase.LoadAssetAtPath<Font>(sourcePath) ?? throw new InvalidOperationException("Cannot import font " + sourcePath);
                var font = TMP_FontAsset.CreateFontAsset(source, 90, 9, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true);
                font.name = family; font.isMultiAtlasTexturesEnabled = true;
                AssetDatabase.CreateAsset(font, path);
                if (font.material != null) AssetDatabase.AddObjectToAsset(font.material, font);
                foreach (var texture in font.atlasTextures) if (texture != null) AssetDatabase.AddObjectToAsset(texture, font);
            }
            var symbols = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(folder + "/symbols.asset");
            foreach (var family in families.Distinct()) {
                var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(folder + "/" + family + ".asset");
                font.fallbackFontAssetTable ??= new System.Collections.Generic.List<TMP_FontAsset>();
                if (!font.fallbackFontAssetTable.Contains(symbols)) { font.fallbackFontAssetTable.Add(symbols); EditorUtility.SetDirty(font); }
            }
            AssetDatabase.SaveAssets();
            LocalizationShapingBuild.Prepare();
            LocalizationFontData.Prepare();
            return families.Select(family => AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(folder + "/" + family + ".asset")).ToArray();
        }
        internal static async Task Capture() {
            await TextProcessing.Prepare("th");
            if (!LocalizationReviewPlayer.Run(Fonts(), LocalizationAcceptance.Evidence)) throw new InvalidOperationException("Corpus render failed; inspect its JSON.");
        }
        internal static void UnicodeConformance() {
            try {
                var count = 0; var failures = 0; var examples = new System.Collections.Generic.List<string>();
                // BidiCharacterTest.txt of the Unicode Character Database.
                var path = LocalizationAcceptance.Argument("-bidiCharacterTest", "BidiCharacterTest.txt");
                foreach (var line in File.ReadLines(path)) {
                    if (string.IsNullOrWhiteSpace(line) || line.StartsWith("#", StringComparison.Ordinal)) continue;
                    var fields = line.Split(';');
                    var scalars = fields[0].Split(' ').Select(value => Convert.ToInt32(value, 16)).ToArray();
                    var levels = TmpBidi.Levels(scalars, sbyte.Parse(fields[1]));
                    var expected = fields[3].Split(' '); var paragraph = sbyte.Parse(fields[2]);
                    var order = TmpBidi.Order(scalars, levels, 0, scalars.Length, paragraph).Where(index => expected[index] is not "x").ToArray();
                    var wanted = fields[4].Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
                    var valid = levels.Select((level, index) => expected[index] is "x" || level == int.Parse(expected[index])).All(value => value) && order.SequenceEqual(wanted);
                    count++;
                    if (!valid) { failures++; if (examples.Count < 5) examples.Add(line); }
                }
                File.WriteAllText(Path.Combine(LocalizationAcceptance.Evidence, "bidi-conformance.json"), JsonUtility.ToJson(new UnicodeRow { count = count, failures = failures, examples = examples.ToArray() }, true));
                if (failures > 0) throw new InvalidOperationException("Unicode 17 BidiCharacterTest failures: " + failures + "/" + count);
            } catch (Exception error) {
                File.WriteAllText(Path.Combine(LocalizationAcceptance.Evidence, "bidi-conformance-error.txt"), error.ToString());
                EditorApplication.Exit(1);
            } finally { if (!EditorApplication.isCompiling) EditorApplication.Exit(0); }
        }
        [Serializable] private sealed class UnicodeRow { public int count, failures; public string[] examples; }
        internal static void PrepareShippingLocales() {
            var fonts = Fonts(); var settings = LocalizationAuthoring.Find() ?? throw new InvalidOperationException("Prepare the base acceptance fixture first.");
            foreach (var tag in new[] { "ar", "th" }) {
                if (!settings.languages.Any(language => language.tag == tag)) settings.languages.Add(new LanguageDefinition { tag = tag, symbol = tag is "ar" ? "Arabic" : "Thai", nativeName = tag });
            }
            LocalizationAuthoring.ApplyLanguages(settings);
            foreach (var tag in new[] { "ar", "th" }) {
                foreach (var key in settings.keys) {
                    var text = tag is "ar" ? "مرحبا" : "สวัสดี";
                    if (key.smart) text = tag is "ar" ? "{count:plural:{}|{}|{}|{}|{}|{}}" : "{count}";
                    LocalizationAuthoring.SetText(settings, key, tag, text);
                }
                var sample = tag is "ar" ? 0 : 3;
                foreach (var key in settings.assets) {
                    UnityEngine.Object asset = key.kind switch {
                        LocalizedAssetKind.TmpFont => fonts[sample],
                        LocalizedAssetKind.LegacyFont => AssetDatabase.LoadAssetAtPath<Font>("Assets/LocalizationReview/" + LocalizationReviewPlayer.Families[sample] + ".ttf"),
                        _ => LocalizationAuthoring.MappedAsset(LocalizationAuthoring.Assets(settings).GetTable("en") as UnityEngine.Localization.Tables.AssetTable, key.entry, LocalizationAuthoring.AssetType(key.kind))
                    };
                    LocalizationAuthoring.SetAsset(settings, key, tag, asset);
                }
            }
            EditorUtility.SetDirty(settings); AssetDatabase.SaveAssets();
            var errors = LocalizationValidation.DataErrors(settings).ToArray();
            if (errors.Length > 0) throw new InvalidOperationException(string.Join("\r\n", errors));
            LocalizationAuthoring.Apply(settings); LocalizationNativeBuild.Configure(settings);
            File.WriteAllText(Path.Combine(LocalizationAcceptance.Evidence, "shipping-locales.json"), "{\"enabled\":[\"ar\",\"th\"],\"dataErrors\":[],\"apply\":true}");
        }
        internal static void Build() {
            var fonts = Fonts(); var target = EditorUserBuildSettings.activeBuildTarget;
            var named = NamedBuildTarget.FromBuildTargetGroup(BuildPipeline.GetBuildTargetGroup(target));
            PlayerSettings.SetScriptingBackend(named, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetManagedStrippingLevel(named, ManagedStrippingLevel.High); PlayerSettings.stripEngineCode = true;
            PlayerSettings.SetApplicationIdentifier(named, "com.riseon.localization.corpus");
            PlayerSettings.runInBackground = true;
            if (target is BuildTarget.Android) PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            LocalizationAuthoring.Apply(LocalizationAuthoring.Find()); LocalizationNativeBuild.Configure(LocalizationAuthoring.Find());
            LocalizationContentBuild.Build();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var runner = new GameObject("Localization corpus").AddComponent<LocalizationReviewPlayer>(); runner.fonts = fonts;
            const string scenePath = "Assets/LocalizationReview/Corpus.unity"; EditorSceneManager.SaveScene(scene, scenePath);
            var output = Path.Combine(LocalizationAcceptance.Evidence, "Build", target.ToString()); Directory.CreateDirectory(output);
            var previousScenes = EditorBuildSettings.scenes;
            // A standalone corpus owns its preparation; an unrelated Auto boot
            // must not still be loading bundles when the corpus quits.
            var setupType = AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetType("RiseOn.Bootstrap.Testing.BootTestSetup")).First(type => type != null);
            var setup = (UnityEngine.TestTools.IPrebuildSetup)Activator.CreateInstance(setupType);
            setup.Setup();
            try {
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(scenePath, true) };
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { target = target, scenes = new[] { scenePath }, locationPathName = Path.Combine(output, target is BuildTarget.Android ? "LocalizationCorpus.apk" : "LocalizationCorpus.exe"), options = BuildOptions.IncludeTestAssemblies });
                File.WriteAllText(Path.Combine(LocalizationAcceptance.Evidence, "build-" + target + ".json"), JsonUtility.ToJson(new BuildRow { target = target.ToString(), result = report.summary.result.ToString(), errors = report.summary.totalErrors, seconds = report.summary.totalTime.TotalSeconds }, true));
                if (report.summary.result is not BuildResult.Succeeded) throw new InvalidOperationException("Corpus Player build failed.");
            } finally { EditorBuildSettings.scenes = previousScenes; ((UnityEngine.TestTools.IPostBuildCleanup)setup).Cleanup(); }
        }
        [Serializable] private sealed class BuildRow { public string target, result; public int errors; public double seconds; }
        internal static async void GoogleLive() {
            var result = new LiveRow(); GoogleSheetsTranslation.Session session = null;
            try {
                var client = new GoogleSheetsTranslation.Client {
                    authTimeout = TimeSpan.FromMinutes(30), loadRefresh = () => "", saveRefresh = _ => { },
                    open = url => File.WriteAllText(Path.Combine(LocalizationAcceptance.Evidence, "auth-url.txt"), url, new System.Text.UTF8Encoding(false))
                };
                session = await GoogleSheetsTranslation.Session.Create(CancellationToken.None, client);
                var sources = new[] { "Hello player", "Buy <b>{price}</b>", "Level {level} is ready" };
                var targets = new[] { "ar", "th", "ja", "vi" };
                var jobs = targets.SelectMany(target => sources.Select(source => LocalizationTranslation.TranslateMessage(source, true, "en", target, (text, _) => session.Translate(text, "en", target, CancellationToken.None)))).ToArray();
                var translations = await Task.WhenAll(jobs);
                for (var index = 0; index < translations.Length; index++) {
                    if (string.IsNullOrWhiteSpace(translations[index])) throw new InvalidOperationException("Empty live translation.");
                    if (index % 3 is 1 && !translations[index].Contains("<b>{price}</b>")) throw new InvalidOperationException("Live translation changed protected markup/argument.");
                    if (index % 3 is 2 && !translations[index].Contains("{level}")) throw new InvalidOperationException("Live translation changed protected argument.");
                }
                result.translations = translations; result.count = translations.Length;
                await session.Dispose(); result.deleted = await session.VerifyDeleted(CancellationToken.None); session = null;
                if (!result.deleted) throw new InvalidOperationException("Temporary spreadsheet still exists.");
            } catch (Exception error) { result.error = error.GetType().Name + ": " + error.Message; }
            finally {
                if (session != null) { result.deleted = false; try { await session.Dispose(); result.deleted = await session.VerifyDeleted(CancellationToken.None); if (!result.deleted) throw new InvalidOperationException("Temporary spreadsheet still exists."); } catch (Exception error) { result.cleanupError = error.Message; } }
                File.WriteAllText(Path.Combine(LocalizationAcceptance.Evidence, "google-live.json"), JsonUtility.ToJson(result, true), new System.Text.UTF8Encoding(false));
                EditorApplication.Exit(result.error == null && result.cleanupError == null && result.deleted && result.count is 12 ? 0 : 1);
            }
        }
        [Serializable] private sealed class LiveRow { public string error, cleanupError; public int count; public bool deleted; public string[] translations; }
    }
}
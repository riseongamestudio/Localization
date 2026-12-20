using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Localization.Tests {
    // Tool-owned explicit fixture. Never prepares or changes an arbitrary consumer project.
    internal static class LocNativeRegressionFixture {
        private const string Marker = "Library/LocalizationNativeRegressionProfile.json";
        private const string HostMarker = "ProjectSettings/LocalizationNativeRegressionHost.txt";
        private const string Folder = "Assets/LocalizationRegression";
        private const PresentationScripts Scripts = PresentationScripts.Arabic | PresentationScripts.Hebrew | PresentationScripts.Thai;
        private static readonly string[] Stock = { "en", "vi", "zh-Hans" };
        private static readonly string[] Full = { "en", "vi", "zh-Hans", "zh-Hant", "ja", "ko", "ar", "th", "fr", "de", "es", "pt-BR", "ru", "tr", "id" };
        [Serializable]
        private sealed class Profile {
            public string name; public string[] locales; public int scripts; public string rootGuid, latinSourceGuid, schema, presentation;
        }
        private static string Argument(string name) {
            var args = Environment.GetCommandLineArgs();
            var index = Array.IndexOf(args, name);
            if (index < 0 || index + 1 >= args.Length)
                throw new InvalidOperationException("Missing declared regression argument " + name);
            return args[index + 1];
        }
        private static string ProfileName() {
            var expected = Path.GetFullPath(Argument("-localizationRegressionWorkspace"));
            if (!File.Exists(HostMarker) || Path.GetFullPath(".") != expected || File.ReadAllText(HostMarker).Trim() != expected)
                throw new InvalidOperationException("Regression preparation requires its own tool-created isolated project, not user settings.");
            var name = Argument("-localizationRegressionProfile");
            if (name is not "stock" and not "full15")
                throw new InvalidOperationException("Choose stock or full15 explicitly.");
            return name;
        }
        internal static void Prepare() {
            var profile = ProfileName();
            if (Editor.LocalizationAuthoring.Find() != null || Directory.Exists(Editor.LocalizationAuthoring.Root) || File.Exists(Marker))
                throw new InvalidOperationException("Fresh profile required; existing settings are never replaced.");
            Editor.LocalizationUserGroups.PreserveExistingGroups();
            LocalizationAcceptance.Prepare();
            var settings = Editor.LocalizationAuthoring.Find();
            Assert.That(settings.languages.Where(x => x.enabled).Select(x => x.tag), Is.EquivalentTo(Stock), "Unchanged stock Prepare must first declare exactly its original three locales.");
            LocalizationAcceptance.CompletePrepare();
            if (profile is "full15") {
                var names = new[] { "English", "Tiếng Việt", "简体中文", "繁體中文", "日本語", "한국어", "العربية", "ไทย", "Français", "Deutsch", "Español", "Português (Brasil)", "Русский", "Türkçe", "Bahasa Indonesia" };
                for (var index = 0; index < Full.Length; index++) {
                    var tag = Full[index];
                    if (settings.languages.Any(x => x.tag == tag))
                        continue;
                    settings.languages.Add(new LanguageDefinition { tag = tag, symbol = "Regression" + index, nativeName = names[index], enabled = true });
                }
                Editor.LocalizationAuthoring.ApplyLanguages(settings);
                Editor.LocalizationAuthoring.ConfigureBackend(settings);
                foreach (var language in settings.languages.Where(x => x.enabled)) {
                    foreach (var key in settings.keys)
                        Editor.LocalizationAuthoring.SetText(settings, key, language.tag, key.id == LocalizationAcceptance.Hello ? "Hello" : "{count} items");
                    foreach (var key in settings.assets) {
                        UnityEngine.Object asset = key.kind == LocalizedAssetKind.TmpFont ? AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/LocalizationAcceptance/Body.asset") : key.kind == LocalizedAssetKind.LegacyFont ? AssetDatabase.LoadAssetAtPath<Font>("Assets/LocalizationAcceptance/Arial.ttf") : AssetDatabase.LoadAssetAtPath<Sprite>("Assets/LocalizationAcceptance/Banner.png");
                        Editor.LocalizationAuthoring.SetAsset(settings, key, language.tag, asset);
                    }
                }
            }
            AuthorPresentation(profile, settings);
        }
        internal static void ResumeOwnedPreparation() {
            var profile = ProfileName();
            var settings = Editor.LocalizationAuthoring.Find();
            Assert.That(settings, Is.Not.Null);
            Assert.That(settings.keys.Any(x => x.id == LocalizationAcceptance.Hello), Is.True);
            Assert.That(settings.languages.Where(x => x.enabled).Select(x => x.tag), Is.EquivalentTo(profile == "stock" ? Stock : Full));
            settings.presentationFonts.Clear();
            settings.presentationScripts = PresentationScripts.None;
            if (AssetDatabase.IsValidFolder(Folder))
                AssetDatabase.DeleteAsset(Folder);
            AuthorPresentation(profile, settings);
        }
        private static void AuthorPresentation(string profile, LocalizationSettings settings) {
            Directory.CreateDirectory(Folder + "/Resources");
            AssetDatabase.Refresh();
            File.Copy(Path.Combine(LocalizationAcceptance.Fonts, "latin.ttf"), Folder + "/latin.ttf", false);
            AssetDatabase.ImportAsset(Folder + "/latin.ttf", ImportAssetOptions.ForceSynchronousImport);
            var fonts = new[] { "notosans", "notosansarabic", "notosanshebrew", "notosansthai", "notosanssc", "notosansjp", "notosanskr" }.Select(CreateFont).ToArray();
            fonts[0].fallbackFontAssetTable = fonts.Skip(1).ToList();
            EditorUtility.SetDirty(fonts[0]);
            settings.presentationFonts.Clear();
            settings.presentationFonts.Add(new PresentationFont { asset = fonts[0], identity = Editor.LocalizationAuthoring.GuidOf(fonts[0]) });
            settings.presentationScripts = Scripts;
            var samples = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 <>/=\"#[]()!?._-\\\n\r\tسلامبَאבְสวัสดี ท่านภาษาไทยTiếng ViệtРусскийFrançaisTürkçeEspañolPortuguês简体中文繁體日本語한국어→∞";
            foreach (var font in fonts) {
                font.TryAddCharacters(samples);
                EditorUtility.SetDirty(font);
            }
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            Editor.LocalizationAuthoring.Apply(settings);
            AssetDatabase.SaveAssets();
            WriteProfile(profile);
            RequirePrepared();
            Assert.That(Editor.LocalizationPresentationBuild.DeclarationErrors(settings), Is.Empty);
            Assert.That(Editor.LocalizationPresentationBuild.Errors(settings), Is.Empty);
        }
        private static TMP_FontAsset CreateFont(string family) {
            var sourcePath = Folder + "/" + family + ".ttf";
            File.Copy(Path.Combine(LocalizationAcceptance.Fonts, family + ".ttf"), sourcePath, false);
            AssetDatabase.ImportAsset(sourcePath, ImportAssetOptions.ForceSynchronousImport);
            var source = AssetDatabase.LoadAssetAtPath<Font>(sourcePath);
            Assert.That(source, Is.Not.Null, family);
            var font = TMP_FontAsset.CreateFontAsset(source, 90, 9, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true);
            font.name = "Regression " + family;
            font.isMultiAtlasTexturesEnabled = true;
            AssetDatabase.CreateAsset(font, Folder + "/Resources/" + family + ".asset");
            AssetDatabase.AddObjectToAsset(font.material, font);
            foreach (var texture in font.atlasTextures)
                AssetDatabase.AddObjectToAsset(texture, font);
            return font;
        }
        private static void WriteProfile(string profile) {
            var settings = Editor.LocalizationAuthoring.Find();
            File.WriteAllText(Marker, JsonUtility.ToJson(new Profile { name = profile, locales = settings.languages.Where(x => x.enabled).Select(x => x.tag).OrderBy(x => x, StringComparer.Ordinal).ToArray(), scripts = (int)settings.presentationScripts, rootGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(settings.presentationFonts[0].asset)), latinSourceGuid = AssetDatabase.AssetPathToGUID(Folder + "/latin.ttf"), schema = settings.appliedSchema, presentation = settings.appliedPresentation }, true));
        }
        internal static void Refresh() {
            var profile = ProfileName();
            RequireDeclared();
            AssetDatabase.SaveAssets();
            Editor.LocalizationAuthoring.Apply(Editor.LocalizationAuthoring.Find());
            AssetDatabase.SaveAssets();
            WriteProfile(profile);
            RequirePrepared();
            Assert.That(Editor.LocalizationPresentationBuild.DeclarationErrors(Editor.LocalizationAuthoring.Find()), Is.Empty);
            Assert.That(Editor.LocalizationPresentationBuild.Errors(Editor.LocalizationAuthoring.Find()), Is.Empty);
        }
        private static Profile RequireDeclared() {
            if (!File.Exists(Marker))
                throw new InvalidOperationException("Run the isolated stock/full15 native regression driver before selecting these tests; no fixture/settings are inferred from a consumer project.");
            var profile = JsonUtility.FromJson<Profile>(File.ReadAllText(Marker));
            Assert.That(profile.name, Is.EqualTo("stock").Or.EqualTo("full15"));
            var settings = Editor.LocalizationAuthoring.Find();
            Assert.That(settings, Is.Not.Null);
            Assert.That(settings.languages.Where(x => x.enabled).Select(x => x.tag), Is.EquivalentTo(profile.name == "stock" ? Stock : Full));
            Assert.That(settings.languages.Count(x => x.enabled), Is.EqualTo(profile.locales.Length));
            Assert.That(settings.presentationScripts, Is.EqualTo(Scripts));
            Assert.That(profile.scripts, Is.EqualTo((int)Scripts));
            Assert.That(settings.presentationFonts.Count, Is.EqualTo(1));
            Assert.That(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(settings.presentationFonts[0].asset)), Is.EqualTo(profile.rootGuid));
            return profile;
        }
        internal static void RequirePrepared() {
            RequireDeclared();
            var settings = Editor.LocalizationAuthoring.Find();
            var data = AssetDatabase.LoadAssetAtPath<FontData>("Assets/RiseOn/Localization/Resources/LocalizationFontData.asset");
            Assert.That(data, Is.Not.Null);
            Assert.That(data.payloadVersion, Is.EqualTo(FontData.PayloadFormatVersion));
            Assert.That(data.declaration, Is.EqualTo(PresentationRequirements.Encode(settings)));
            Assert.That(data.fingerprint, Is.EqualTo(settings.appliedPresentation));
        }
        internal static Font LatinSource() {
            var profile = RequireDeclared();
            var source = AssetDatabase.LoadAssetAtPath<Font>(AssetDatabase.GUIDToAssetPath(profile.latinSourceGuid));
            Assert.That(source, Is.Not.Null, "The declared Latin-only missing-glyph control source must be imported by the fixture driver.");
            return source;
        }
    }
}
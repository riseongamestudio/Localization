using System;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Localization.Tests {
    internal static class LocalizationPresentationAcceptance {
        internal const string Hello = "9b0d3076849b4b8fada18cefdd560175";
        internal static bool Prepare(string resultPath) {
            var existing = Editor.LocalizationAuthoring.Find();
            if (existing != null && string.IsNullOrEmpty(existing.appliedSchema)) {
                AssetDatabase.DeleteAsset(Editor.LocalizationAuthoring.Root);
                AssetDatabase.DeleteAsset("Assets/PresentationProof");
            } else if (existing != null) throw new InvalidOperationException("Presentation acceptance requires its own fresh project.");
            Editor.LocalizationAuthoring.CreateSettings();
            var settings = Editor.LocalizationAuthoring.Find();
            settings.source = "en";
            settings.languages.Clear(); settings.languages.Add(new LanguageDefinition { tag = "en", symbol = "English", nativeName = "English" });
            settings.presentationScripts = PresentationScripts.Arabic | PresentationScripts.Hebrew | PresentationScripts.Thai;
            Directory.CreateDirectory("Assets/PresentationProof/Resources");
            var fonts = new[] { "notosansthai", "notosansarabic", "notosanshebrew" }.Select(CreateFont).ToArray();
            fonts[0].fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset> { fonts[1], fonts[2] };
            EditorUtility.SetDirty(fonts[0]); AssetDatabase.SaveAssets();
            settings.presentationFonts.Add(new PresentationFont { asset = fonts[0], identity = Editor.LocalizationAuthoring.GuidOf(fonts[0]) });
            Editor.LocalizationAuthoring.CreateAddressables(); Editor.LocalizationAuthoring.CreateBackend();
            Editor.LocalizationAuthoring.ApplyLanguages(settings); Editor.LocalizationAuthoring.CreateTables(settings); Editor.LocalizationAuthoring.ConfigureBackend(settings);
            var key = new KeyDefinition { id = Hello, path = "Presentation/Hello" };
            settings.keys.Add(key); Editor.LocalizationAuthoring.CreateEntry(settings, key);
            Editor.LocalizationAuthoring.SetText(settings, key, "en", "Shop سلام 123");
            Editor.LocalizationAuthoring.Apply(settings);
            PlayerSettings.companyName = "RiseOn"; PlayerSettings.productName = "Localization Presentation Acceptance";
            AssetDatabase.SaveAssets();
            UnityEngine.Debug.Log("LOCALIZATION_PRESENTATION_FIXTURE_PREPARED");
            File.WriteAllText(resultPath, "{\"ok\":true}"); return true;

            static TMP_FontAsset CreateFont(string family) {
                var sourcePath = "Assets/PresentationProof/" + family + ".ttf";
                File.Copy(Path.Combine(LocalizationAcceptance.Fonts, family + ".ttf"), sourcePath);
                AssetDatabase.ImportAsset(sourcePath, ImportAssetOptions.ForceSynchronousImport);
                var source = AssetDatabase.LoadAssetAtPath<Font>(sourcePath);
                var font = TMP_FontAsset.CreateFontAsset(source, 90, 9, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true);
                font.name = family; font.isMultiAtlasTexturesEnabled = true;
                AssetDatabase.CreateAsset(font, "Assets/PresentationProof/Resources/" + family + ".asset");
                AssetDatabase.AddObjectToAsset(font.material, font);
                foreach (var texture in font.atlasTextures) AssetDatabase.AddObjectToAsset(texture, font);
                return font;
            }
        }
        internal static bool RefreshPreparation(string resultPath) {
            var settings = Editor.LocalizationAuthoring.Find();
            var font = settings.presentationFonts[0].asset;
            TMP_Settings.fallbackFontAssets.Clear(); TMP_Settings.fallbackFontAssets.AddRange(font.fallbackFontAssetTable);
            EditorUtility.SetDirty(TMP_Settings.instance); AssetDatabase.SaveAssets();
            Editor.LocalizationAuthoring.Apply(settings);
            File.WriteAllText(resultPath, "{\"ok\":true}"); return true;
        }
        internal static bool PrepareRuntime(string resultPath) { LocalizationAcceptance.PrepareDebug(); File.WriteAllText(resultPath, "{\"ok\":true}"); return true; }
        internal static bool BuildContent(string resultPath) { var settings = Editor.LocalizationAuthoring.Find(); Editor.LocalizationAuthoring.Apply(settings); Editor.LocalizationNativeBuild.Configure(settings); Editor.LocalizationContentBuild.Build(); UnityEngine.Debug.Log("LOCALIZATION_PRESENTATION_CONTENT_BUILT"); File.WriteAllText(resultPath, "{\"ok\":true}"); return true; }
    }
}
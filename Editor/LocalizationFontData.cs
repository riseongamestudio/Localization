using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Localization.Editor {
    /// <summary>Captures persistent root identities for raw labels in prefabs and asset bundles.</summary>
    public static class TmpPresentationRootAuthoring {
        /// <summary>Capture the original declared label font before presentation, then save the returned value with that label.</summary>
        public static TmpPresentationRoot Capture(TMP_FontAsset asset) {
            var settings = LocalizationAuthoring.Find();
            if (asset == null || settings == null || settings.presentationFonts.Count(item => item?.asset == asset) != 1 ||
                !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string guid, out long localId) || localId == 0)
                throw new InvalidOperationException("Declare this persistent TMP asset exactly once as a presentation root.");
            return new TmpPresentationRoot { asset = asset, guid = guid, localId = localId };
        }
    }
    internal static class LocalizationFontData {
        internal static bool Contains(Font source, uint scalar) {
            if (!source.dynamic) return source.characterInfo.Any(c => c.index == scalar);
            if (UnityEngine.TextCore.LowLevel.FontEngine.LoadFontFace(source, 90) is not UnityEngine.TextCore.LowLevel.FontEngineError.Success)
                return false;
            return UnityEngine.TextCore.LowLevel.FontEngine.TryGetGlyphIndex(scalar, out var glyph) && glyph > 0;
        }
        internal static void Prepare() {
            var settings = LocalizationAuthoring.Find();
            if (!TryMappings(settings, out var mappings, out var error)) throw new InvalidOperationException(error);
            const string dataPath = "Assets/RiseOn/Localization/Resources/LocalizationFontData.asset";
            var data = AssetDatabase.LoadAssetAtPath<FontData>(dataPath);
            if (data == null) {
                Directory.CreateDirectory(Path.GetDirectoryName(dataPath));
                data = ScriptableObject.CreateInstance<FontData>(); AssetDatabase.CreateAsset(data, dataPath);
            }
            data.entries.Clear(); FontData.registered.Clear();
            data.mappings = mappings;
            var needed = Discover(out data.graph);
            foreach (var font in needed) {
                var source = font.sourceFontFile != null ? font.sourceFontFile : AssetDatabase.LoadAssetAtPath<Font>(AssetDatabase.GUIDToAssetPath(font.creationSettings.sourceFontFileGUID));
                if (source == null) throw new InvalidOperationException("Cannot prepare a shaping fallback without its source font: " + font.name);
                var sourcePath = AssetDatabase.GetAssetPath(source);
                var package = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(sourcePath);
                var physicalPath = package == null ? sourcePath : Path.Combine(package.resolvedPath, sourcePath.Substring(package.assetPath.Length + 1));
                if (!File.Exists(physicalPath)) throw new InvalidOperationException("Cannot read shaping font " + sourcePath);
                var bytes = File.ReadAllBytes(physicalPath);
                var glyphPath = "Assets/RiseOn/Localization/ShapingFonts/" + AssetDatabase.AssetPathToGUID(sourcePath) + ".ttf";
                Directory.CreateDirectory(Path.GetDirectoryName(glyphPath));
                string upperPath = null;
                using (var shaper = new HarfBuzz(bytes)) {
                    var generated = shaper.GlyphFont();
                    if (!File.Exists(glyphPath) || !File.ReadAllBytes(glyphPath).SequenceEqual(generated)) { File.WriteAllBytes(glyphPath, generated); AssetDatabase.ImportAsset(glyphPath, ImportAssetOptions.ForceSynchronousImport); }
                    if (shaper.GlyphCount > HarfBuzz.GlyphBankSize + 1) {
                        upperPath = Path.ChangeExtension(glyphPath, null) + "-upper.ttf";
                        var upper = shaper.GlyphFont(HarfBuzz.GlyphBankSize + 1);
                        if (!File.Exists(upperPath) || !File.ReadAllBytes(upperPath).SequenceEqual(upper)) { File.WriteAllBytes(upperPath, upper); AssetDatabase.ImportAsset(upperPath, ImportAssetOptions.ForceSynchronousImport); }
                    }
                }
                var glyphSource = AssetDatabase.LoadAssetAtPath<Font>(glyphPath) ?? throw new InvalidOperationException("Cannot import shaping font " + glyphPath);
                var entry = new FontData.Entry { asset = font, source = source, glyphSource = glyphSource, upperGlyphSource = upperPath != null ? AssetDatabase.LoadAssetAtPath<Font>(upperPath) : null, bytes = bytes };
                data.entries.Add(entry); FontData.registered[font] = entry;
            }
            if (settings != null) {
                var thai = (PresentationRequirements.Required(settings) & PresentationScripts.Thai) != 0;
                data.thaiSource = thai ? FontData.ContentFingerprint(AssetDatabase.LoadAssetAtPath<TextAsset>(LocalizationShapingBuild.DictionarySource).bytes) : null;
                data.thaiDictionary = thai ? FontData.ContentFingerprint(AssetDatabase.LoadAssetAtPath<TextAsset>(LocalizationShapingBuild.DictionaryPath).bytes) : null;
                if (thai && data.thaiSource != data.thaiDictionary) throw new InvalidOperationException("Prepared Thai dictionary differs from its authoritative source.");
                data.declaration = PresentationRequirements.Encode(settings);
                data.fingerprint = LocalizationPresentationBuild.Fingerprint(data);
                settings.appliedPresentation = data.fingerprint;
                EditorUtility.SetDirty(settings);
            }
            EditorUtility.SetDirty(data); AssetDatabase.SaveAssetIfDirty(data);

        }
        internal static bool TryMappings(LocalizationSettings settings, out List<FontData.Mapping> mappings, out string error) {
            mappings = new();
            error = null;
            if (settings == null) return true;
            var byAddress = new Dictionary<string, FontData.Mapping>(StringComparer.Ordinal);
            foreach (var declared in settings.presentationFonts) {
                var asset = declared?.asset;
                if (asset == null || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string guid, out long localId) || localId == 0) {
                    error = "Missing persistent TMP presentation root."; return false;
                }
                var key = new TmpPresentationRoot { asset = asset, guid = guid, localId = localId };
                if (byAddress.ContainsKey(key.Address)) { error = "Duplicate TMP presentation root " + key.Address + "."; return false; }
                byAddress.Add(key.Address, new FontData.Mapping { address = key.Address, localId = localId, asset = asset });
            }
            var collection = settings.assets.Any(key => key.kind == LocalizedAssetKind.TmpFont) ? LocalizationAuthoring.Assets(settings) : null;
            foreach (var language in settings.languages.Where(item => item.enabled)) {
                var table = collection?.GetTable(language.tag) as UnityEngine.Localization.Tables.AssetTable;
                foreach (var key in settings.assets.Where(item => item.kind == LocalizedAssetKind.TmpFont)) {
                    var entry = table?.GetEntry(key.entry);
                    var font = LocalizationAuthoring.MappedAsset(table, key.entry, typeof(TMP_FontAsset)) as TMP_FontAsset;
                    if (font == null || string.IsNullOrEmpty(entry?.Address) ||
                        !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(font, out string guid, out long localId) || localId == 0 ||
                        guid != entry.Guid || (entry.IsSubAsset && AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(font))
                            .OfType<TMP_FontAsset>().Count(asset => asset.name == entry.SubAssetName) != 1)) {
                        error = "Missing or ambiguous TMP mapping for " + key.path + " / " + language.tag + ".";
                        return false;
                    }
                    if (byAddress.TryGetValue(entry.Address, out var saved) && (saved.asset != font || saved.localId != localId)) {
                        error = "Conflicting TMP mapping for " + entry.Address + ".";
                        return false;
                    }
                    byAddress[entry.Address] = new FontData.Mapping { address = entry.Address, localId = localId, asset = font };
                }
            }
            mappings = byAddress.Values.OrderBy(item => item.address, StringComparer.Ordinal).ToList();
            return true;
        }
        internal static TMP_FontAsset[] Discover(out string graph) {
            var pending = new Stack<TMP_FontAsset>();
            var settings = LocalizationAuthoring.Find();
            if (settings != null) foreach (var root in settings.presentationFonts) if (root.asset != null) pending.Push(root.asset);
            var assets = settings != null ? LocalizationAuthoring.Assets(settings) : null;
            if (assets != null) foreach (var language in settings.languages.Where(language => language.enabled))
                foreach (var key in settings.assets.Where(key => key.kind is LocalizedAssetKind.TmpFont))
                    if (LocalizationAuthoring.MappedAsset(assets.GetTable(language.tag) as UnityEngine.Localization.Tables.AssetTable, key.entry, typeof(TMP_FontAsset)) is TMP_FontAsset mapped) pending.Push(mapped);
            foreach (var path in AssetDatabase.FindAssets("t:Prefab").Select(AssetDatabase.GUIDToAssetPath).OrderBy(path => path, StringComparer.Ordinal)) {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab != null) AddBindings(pending, new[] { prefab });
            }
            var openPaths = new HashSet<string>(StringComparer.Ordinal);
            for (var index = 0; index < UnityEngine.SceneManagement.SceneManager.sceneCount; index++) {
                var scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(index);
                if (!scene.isLoaded) continue;
                openPaths.Add(scene.path); AddBindings(pending, scene.GetRootGameObjects());
            }
            var stage = UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null) AddBindings(pending, new[] { stage.prefabContentsRoot });
            foreach (var path in EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).Distinct().Where(path => !openPaths.Contains(path))) {
                var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene(path);
                try { AddBindings(pending, scene.GetRootGameObjects()); }
                finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene); }
            }
            var roots = string.Join(",", pending.Select(LocalizationAuthoring.GuidOf));
            var global = pending.Count > 0 && TMP_Settings.fallbackFontAssets != null ? TMP_Settings.fallbackFontAssets.ToArray() : Array.Empty<TMP_FontAsset>();
            foreach (var fallback in global) pending.Push(fallback);
            var needed = new HashSet<TMP_FontAsset>();
            while (pending.Count > 0) {
                var current = pending.Pop(); if (current == null || !needed.Add(current)) continue;
                if (current.fallbackFontAssetTable != null) foreach (var fallback in current.fallbackFontAssetTable) pending.Push(fallback);
                foreach (var pair in current.fontWeightTable) { if (pair.regularTypeface != null) pending.Push(pair.regularTypeface); if (pair.italicTypeface != null) pending.Push(pair.italicTypeface); }
            }
            var edges = needed.OrderBy(LocalizationAuthoring.GuidOf, StringComparer.Ordinal).Select(font => LocalizationAuthoring.GuidOf(font) + ":" +
                string.Join(",", (font.fallbackFontAssetTable ?? new List<TMP_FontAsset>()).Select(LocalizationAuthoring.GuidOf)) + ":" +
                string.Join(",", font.fontWeightTable.Select(pair => LocalizationAuthoring.GuidOf(pair.regularTypeface) + "/" + LocalizationAuthoring.GuidOf(pair.italicTypeface))));
            graph = LocalizationAuthoring.Hash("roots:" + roots + "\nglobal:" + string.Join(",", global.Select(LocalizationAuthoring.GuidOf)) + "\n" + string.Join("\n", edges));
            return needed.ToArray();

            static void AddBindings(Stack<TMP_FontAsset> fonts, GameObject[] roots) {
                foreach (var binding in roots.SelectMany(root => root.GetComponentsInChildren<LocalizedTmpText>(true)))
                    if (binding.target != null && binding.target.font != null) fonts.Push(binding.target.font);
            }
        }
    }
}
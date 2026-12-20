using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Localization.Tables;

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
        internal static Font Source(TMP_FontAsset font) {
            if (font == null) return null;
            return font.sourceFontFile != null ? font.sourceFontFile : AssetDatabase.LoadAssetAtPath<Font>(AssetDatabase.GUIDToAssetPath(font.creationSettings.sourceFontFileGUID));
        }
        internal static byte[] SourceBytes(TMP_FontAsset font) {
            var source = Source(font);
            if (source == null) throw new InvalidOperationException("Cannot prepare a shaping fallback without its source font: " + font.name);
            var sourcePath = AssetDatabase.GetAssetPath(source);
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(sourcePath);
            var physicalPath = package == null ? sourcePath : Path.Combine(package.resolvedPath, sourcePath.Substring(package.assetPath.Length + 1));
            if (!File.Exists(physicalPath)) throw new InvalidOperationException("Cannot read shaping font " + sourcePath);
            return File.ReadAllBytes(physicalPath);
        }
        internal static string GlyphPath(byte[] bytes) =>
            "Assets/RiseOn/Localization/ShapingFonts/" + FontData.ContentFingerprint(bytes).ToLowerInvariant() + ".ttf";
        internal static void Prepare() {
            LocalizationPrefabPaths.Invalidate();
            var settings = LocalizationAuthoring.Find();
            if (!TryMappings(settings, out var mappings, out var error)) throw new InvalidOperationException(error);
            const string dataPath = "Assets/RiseOn/Localization/Resources/LocalizationFontData.asset";
            var data = AssetDatabase.LoadAssetAtPath<FontData>(dataPath);
            if (data == null) {
                Directory.CreateDirectory(Path.GetDirectoryName(dataPath));
                data = ScriptableObject.CreateInstance<FontData>(); AssetDatabase.CreateAsset(data, dataPath);
            }
            data.entries.Clear(); FontData.registered.Clear();
            data.payloads.Clear(); data.payloadVersion = FontData.PayloadFormatVersion;
            data.mappings = mappings;
            var needed = Discover(out data.graph, out var reachable);
            var prepared = new List<(TMP_FontAsset asset, FontData.Entry entry, string payloadIdentity)>();
            var payloadBytes = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (var font in needed) {
                var source = Source(font);
                var bytes = SourceBytes(font);
                var payloadIdentity = "sha256:" + FontData.ContentFingerprint(bytes);
                payloadBytes[payloadIdentity] = bytes;
                // Source assets with identical font bytes share both payload and glyph banks.
                // The content identity is stable across copied importer GUIDs.
                var glyphPath = GlyphPath(bytes);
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
                var entry = new FontData.Entry { asset = font, source = source, glyphSource = glyphSource, upperGlyphSource = upperPath != null ? AssetDatabase.LoadAssetAtPath<Font>(upperPath) : null };
                prepared.Add((font, entry, payloadIdentity));
            }
            foreach (var payload in prepared.Select(item => item.payloadIdentity).Distinct(StringComparer.Ordinal).OrderBy(value => value, StringComparer.Ordinal)) {
                data.payloads.Add(new FontData.Payload { identity = payload, bytes = payloadBytes[payload] });
            }
            var payloadIndex = data.payloads.Select((payload, index) => (payload.identity, index)).ToDictionary(item => item.identity, item => item.index, StringComparer.Ordinal);
            foreach (var item in prepared) {
                item.entry.payloadIndex = payloadIndex[item.payloadIdentity];
                item.entry.bytes = data.payloads[item.entry.payloadIndex].bytes;
                data.entries.Add(item.entry); FontData.registered[item.asset] = item.entry;
            }
            foreach (var native in reachable) if (!FontData.registered.ContainsKey(native)) {
                var identityOnly = new FontData.Entry { asset = native, payloadIndex = -1 };
                data.entries.Add(identityOnly); FontData.registered[native] = identityOnly;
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
        internal static TMP_FontAsset[] Discover(out string graph) => Discover(out graph, out _);
        internal static TMP_FontAsset[] Discover(out string graph, out TMP_FontAsset[] reachable) {
            var pending = new Stack<TMP_FontAsset>();
            var roots = new List<TMP_FontAsset>();
            var settings = LocalizationAuthoring.Find();
            if (settings != null) foreach (var root in settings.presentationFonts) if (root.asset != null) { pending.Push(root.asset); roots.Add(root.asset); }
            var assets = settings != null ? LocalizationAuthoring.Assets(settings) : null;
            if (assets != null) foreach (var language in settings.languages.Where(language => language.enabled))
                foreach (var key in settings.assets.Where(key => key.kind is LocalizedAssetKind.TmpFont))
                    if (LocalizationAuthoring.MappedAsset(assets.GetTable(language.tag) as UnityEngine.Localization.Tables.AssetTable, key.entry, typeof(TMP_FontAsset)) is TMP_FontAsset mapped) { pending.Push(mapped); roots.Add(mapped); }
            foreach (var path in LocalizationPrefabPaths.All) {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab != null) AddBindings(pending, roots, new[] { prefab });
            }
            var openPaths = new HashSet<string>(StringComparer.Ordinal);
            for (var index = 0; index < UnityEngine.SceneManagement.SceneManager.sceneCount; index++) {
                var scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(index);
                if (!scene.isLoaded) continue;
                openPaths.Add(scene.path); AddBindings(pending, roots, scene.GetRootGameObjects());
            }
            var stage = UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null) AddBindings(pending, roots, new[] { stage.prefabContentsRoot });
            foreach (var path in EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).Distinct().Where(path => !openPaths.Contains(path))) {
                var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene(path);
                try { AddBindings(pending, roots, scene.GetRootGameObjects()); }
                finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene); }
            }
            var rootStamp = string.Join(",", roots.Select(LocalizationAuthoring.GuidOf));
            var global = pending.Count > 0 && TMP_Settings.fallbackFontAssets != null ? TMP_Settings.fallbackFontAssets.ToArray() : Array.Empty<TMP_FontAsset>();
            foreach (var fallback in global) pending.Push(fallback);
            var needed = new HashSet<TMP_FontAsset>();
            while (pending.Count > 0) {
                var current = pending.Pop(); if (current == null || !needed.Add(current)) continue;
                if (current.fallbackFontAssetTable != null) foreach (var fallback in current.fallbackFontAssetTable) pending.Push(fallback);
                foreach (var pair in current.fontWeightTable) { if (pair.regularTypeface != null) pending.Push(pair.regularTypeface); if (pair.italicTypeface != null) pending.Push(pair.italicTypeface); }
            }
            reachable = needed.OrderBy(LocalizationAuthoring.GuidOf, StringComparer.Ordinal).ToArray();
            var edges = needed.OrderBy(LocalizationAuthoring.GuidOf, StringComparer.Ordinal).Select(font => LocalizationAuthoring.GuidOf(font) + ":" +
                string.Join(",", (font.fallbackFontAssetTable ?? new List<TMP_FontAsset>()).Select(LocalizationAuthoring.GuidOf)) + ":" +
                string.Join(",", font.fontWeightTable.Select(pair => LocalizationAuthoring.GuidOf(pair.regularTypeface) + "/" + LocalizationAuthoring.GuidOf(pair.italicTypeface))));
            graph = LocalizationAuthoring.Hash("selector:native-mirror-crossface-marks-v4\nroots:" + rootStamp + "\nglobal:" + string.Join(",", global.Select(LocalizationAuthoring.GuidOf)) + "\n" + string.Join("\n", edges));
            var required = RequiredScalars(settings);
            if (required.Count == 0) return Array.Empty<TMP_FontAsset>();
            var selected = new HashSet<TMP_FontAsset>();
            var coverage = new LocalizationGlyphCoverage(required);
            // User text is not limited to the localized corpus or representative
            // seed characters. Keep every reachable variant that can shape any
            // codepoint in a declared script; identical font files still share bytes.
            var declaredScripts = PresentationRequirements.Required(settings);
            foreach (var font in needed) if (CoversDeclaredScript(Source(font), declaredScripts)) selected.Add(font);
            var selectionRoots = new List<TMP_FontAsset>(roots);
            foreach (var root in needed) foreach (var pair in root.fontWeightTable) {
                if (pair.regularTypeface != null) selectionRoots.Add(pair.regularTypeface);
                if (pair.italicTypeface != null) selectionRoots.Add(pair.italicTypeface);
            }
            foreach (var scalar in required) {
                var resolvedAny = false;
                foreach (var root in selectionRoots) {
                    var resolved = Resolve(root, scalar, global);
                    if (resolved == null) continue;
                    resolvedAny = true; selected.Add(resolved);
                }
                if (!resolvedAny) throw new InvalidOperationException("No prepared TMP fallback resolves U+" + scalar.ToString("X4") + ".");
            }
            // Native punctuation and cross-face inherited marks use TMP's glyphs,
            // fallback materials and mark/mkmk features. Same-face inherited marks
            // use a provider already selected by actual declared-script coverage.
            return selected.OrderBy(LocalizationAuthoring.GuidOf, StringComparer.Ordinal).ToArray();

            static bool CoversDeclaredScript(Font source, PresentationScripts scripts) {
                if (source == null) return false;
                if (!source.dynamic) return source.characterInfo.Any(info => (PresentationRequirements.Script((uint)info.index) & scripts) != 0);
                if (UnityEngine.TextCore.LowLevel.FontEngine.LoadFontFace(source, 90) != UnityEngine.TextCore.LowLevel.FontEngineError.Success)
                    throw new InvalidOperationException("Cannot inspect declared shaping coverage for " + source.name);
                foreach (var range in new[] { (0x0590u,0x05FFu),(0xFB1Du,0xFB4Fu),(0x0600u,0x06FFu),(0x0750u,0x077Fu),(0x0870u,0x08FFu),(0xFB50u,0xFDFFu),(0xFE70u,0xFEFFu),(0x0E00u,0x0E7Fu) }) {
                    if ((PresentationRequirements.Script(range.Item1) & scripts) == 0) continue;
                    for (var scalar = range.Item1; scalar <= range.Item2; ++scalar)
                        if (UnityEngine.TextCore.LowLevel.FontEngine.TryGetGlyphIndex(scalar, out var glyph) && glyph > 0) return true;
                }
                return false;
            }

            static void AddBindings(Stack<TMP_FontAsset> fonts, List<TMP_FontAsset> roots, GameObject[] objects) {
                foreach (var binding in objects.SelectMany(root => root.GetComponentsInChildren<LocalizedTmpText>(true)))
                    if (binding.target != null && binding.target.font != null) { fonts.Push(binding.target.font); roots.Add(binding.target.font); }
            }
            bool HasGlyph(TMP_FontAsset font, uint scalar) {
                if (font == null) return false;
                if (font.HasCharacter((int)scalar)) return true;
                var source = Source(font);
                return source != null && coverage.Contains(source, scalar);
            }
            TMP_FontAsset Resolve(TMP_FontAsset root, uint scalar, TMP_FontAsset[] global) {
                var pending = new Stack<TMP_FontAsset>();
                for (var index = global.Length - 1; index >= 0; index--) pending.Push(global[index]);
                pending.Push(root);
                var seen = new HashSet<TMP_FontAsset>();
                while (pending.Count > 0) {
                    var current = pending.Pop(); if (current == null || !seen.Add(current)) continue;
                    if (HasGlyph(current, scalar)) return current;
                    if (current.fallbackFontAssetTable != null) for (var index = current.fallbackFontAssetTable.Count - 1; index >= 0; index--) pending.Push(current.fallbackFontAssetTable[index]);
                    foreach (var pair in current.fontWeightTable) { if (pair.regularTypeface != null) pending.Push(pair.regularTypeface); if (pair.italicTypeface != null) pending.Push(pair.italicTypeface); }
                }
                return null;
            }
            static HashSet<uint> RequiredScalars(LocalizationSettings settings) {
                var shaped = new HashSet<uint>();
                if (settings == null) return shaped;
                var required = PresentationRequirements.Required(settings);
                if (required == PresentationScripts.None) return shaped;
                foreach (var pair in new[] { (PresentationScripts.Arabic, "بَ"), (PresentationScripts.Hebrew, "אְ"), (PresentationScripts.Thai, "ท่") })
                    if ((required & pair.Item1) != 0) AddText(pair.Item2);
                var texts = LocalizationAuthoring.Texts(settings);
                if (texts != null) foreach (var language in settings.languages.Where(row => row.enabled))
                    if (texts.GetTable(language.tag) is StringTable table) foreach (var entry in table.Values) AddText(entry.LocalizedValue ?? "");
                return shaped;
                void AddText(string text) {
                    for (var index = 0; index < text.Length;) {
                        var scalar = (uint)char.ConvertToUtf32(text, index);
                        if ((PresentationRequirements.Script(scalar) & required) != 0) shaped.Add(scalar);
                        index += scalar > 0xFFFF ? 2 : 1;
                    }
                }
            }
        }
    }
}
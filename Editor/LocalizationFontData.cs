using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Localization.Editor {
    internal static class LocalizationFontData {
        internal static bool Contains(Font source, uint scalar) {
            if (!source.dynamic) return source.characterInfo.Any(c => c.index == scalar);
            if (UnityEngine.TextCore.LowLevel.FontEngine.LoadFontFace(source, 90) is not UnityEngine.TextCore.LowLevel.FontEngineError.Success)
                return false;
            return UnityEngine.TextCore.LowLevel.FontEngine.TryGetGlyphIndex(scalar, out var glyph) && glyph > 0;
        }
        internal static void Prepare() {
            const string path = "Assets/RiseOn/Localization/Resources/LocalizationFontData.asset";
            var data = AssetDatabase.LoadAssetAtPath<FontData>(path);
            if (data == null) {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                data = ScriptableObject.CreateInstance<FontData>(); AssetDatabase.CreateAsset(data, path);
            }
            data.entries.Clear(); FontData.registered.Clear();
            var sources = AssetDatabase.FindAssets("t:TMP_FontAsset").Select(guid => AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(font => font != null).ToDictionary(font => font, font => font.sourceFontFile != null ? font.sourceFontFile : AssetDatabase.LoadAssetAtPath<Font>(AssetDatabase.GUIDToAssetPath(font.creationSettings.sourceFontFileGUID)));
            // Every project primary can own a mixed-script run. Include all roots,
            // global fallbacks and weight/style descendants, even package-owned faces.
            var pending = new Stack<TMP_FontAsset>(sources.Keys);
            if (pending.Count > 0 && TMP_Settings.fallbackFontAssets != null) foreach (var fallback in TMP_Settings.fallbackFontAssets) pending.Push(fallback);
            var needed = new HashSet<TMP_FontAsset>();
            while (pending.Count > 0) {
                var current = pending.Pop(); if (current == null || !needed.Add(current)) continue;
                if (current.fallbackFontAssetTable != null) foreach (var fallback in current.fallbackFontAssetTable) pending.Push(fallback);
                foreach (var pair in current.fontWeightTable) { if (pair.regularTypeface != null) pending.Push(pair.regularTypeface); if (pair.italicTypeface != null) pending.Push(pair.italicTypeface); }
            }
            foreach (var font in needed) {
                var source = sources.TryGetValue(font, out var candidate) ? candidate : font.sourceFontFile != null ? font.sourceFontFile : AssetDatabase.LoadAssetAtPath<Font>(AssetDatabase.GUIDToAssetPath(font.creationSettings.sourceFontFileGUID));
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
            EditorUtility.SetDirty(data); AssetDatabase.SaveAssetIfDirty(data);

        }
    }
}
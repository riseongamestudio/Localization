using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;

namespace RiseOn.Localization.Editor {
    internal static class LocalizationPresentationBuild {
        internal static string MappingStamp(IEnumerable<FontData.Mapping> mappings) => mappings == null ? "\nmissing-mappings" : string.Concat(mappings.Select(row =>
            "\nfont:" + row.address + ":" + row.localId.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + LocalizationAuthoring.GuidOf(row.asset)));
        internal static string Fingerprint(FontData data) => LocalizationAuthoring.Hash("payload-format:" + data.payloadVersion + "\n" + data.graph + MappingStamp(data.mappings) + "\n" + data.thaiSource + "\n" + data.thaiDictionary + "\n" + string.Join("\n", (data.payloads ?? new List<FontData.Payload>()).Select((row, index) => index.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + row.identity + ":" + LocalizationAuthoring.Hash(Convert.ToBase64String(row.bytes ?? Array.Empty<byte>())))) + "\n" + string.Join("\n", data.entries.OrderBy(row => AssetDatabase.GetAssetPath(row.asset), StringComparer.Ordinal).Select(row =>
            AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(row.asset)) + ":" + AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(row.asset)) + ":" +
            AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(row.source)) + ":" + AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(row.glyphSource)) + ":" +
            AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(row.upperGlyphSource)) + ":payload=" + row.payloadIndex)));
        internal static IEnumerable<string> DeclarationErrors(LocalizationSettings settings) {
            if (settings.presentationScripts != PresentationScripts.None && settings.presentationFonts.Count == 0) yield return "Declare at least one font root for additional user-content scripts.";
            foreach (var pair in new[] { (PresentationScripts.Arabic, "بَ"), (PresentationScripts.Hebrew, "אְ"), (PresentationScripts.Thai, "ท่") }) {
                if ((settings.presentationScripts & pair.Item1) == 0) continue;
                foreach (var character in pair.Item2) if (!settings.presentationFonts.Any(root => root.asset != null && Contains(root.asset, character))) yield return "Declared user-content font roots lack " + pair.Item1 + " glyph U+" + ((uint)character).ToString("X4") + ".";
            }
            foreach (var root in settings.presentationFonts) {
                if (root.asset == null) { yield return "Assign every additional presentation font root."; continue; }
                foreach (var pair in new[] { (PresentationScripts.Arabic, "ar"), (PresentationScripts.Hebrew, "he"), (PresentationScripts.Thai, "th") })
                    if ((settings.presentationScripts & pair.Item1) != 0) foreach (var error in LocalizationValidation.MarkErrors(root.asset, pair.Item2)) yield return error;
                foreach (var language in settings.languages.Where(row => row.enabled)) {
                    var name = language.nativeName ?? "";
                    for (var index = 0; index < name.Length;) {
                        var scalar = (uint)char.ConvertToUtf32(name, index);
                        if (!char.IsWhiteSpace(name, index) && !char.IsControl(name, index) && !Contains(root.asset, scalar)) yield return root.asset.name + " / " + language.tag + ": native language name missing glyph U+" + scalar.ToString("X4") + ".";
                        index += scalar > 0xFFFF ? 2 : 1;
                    }
                }
            }
            static bool Contains(TMP_FontAsset root, uint scalar) {
                var seen = new HashSet<TMP_FontAsset>(); var pending = new Stack<TMP_FontAsset>(); pending.Push(root);
                if (TMP_Settings.fallbackFontAssets != null) foreach (var fallback in TMP_Settings.fallbackFontAssets) pending.Push(fallback);
                while (pending.Count > 0) {
                    var current = pending.Pop(); if (current == null || !seen.Add(current)) continue;
                    if (current.HasCharacter((int)scalar) || current.atlasPopulationMode is not AtlasPopulationMode.Static && current.sourceFontFile != null && LocalizationFontData.Contains(current.sourceFontFile, scalar)) return true;
                    if (current.fallbackFontAssetTable != null) foreach (var fallback in current.fallbackFontAssetTable) pending.Push(fallback);
                }
                return false;
            }
        }
        internal static IEnumerable<string> Errors(LocalizationSettings settings) {
            foreach (var root in settings.presentationFonts) {
                if (root.asset == null) { yield return "Assign every additional presentation font root."; continue; }
                if (root.identity != LocalizationAuthoring.GuidOf(root.asset)) yield return "Presentation font roots changed; " + LocalizationApply.Label + ".";
            }
            if (PresentationRequirements.Required(settings) == PresentationScripts.None) yield break;
            var data = AssetDatabase.LoadAssetAtPath<FontData>("Assets/RiseOn/Localization/Resources/LocalizationFontData.asset");
            if (!LocalizationFontData.TryMappings(settings, out var mappings, out var error)) yield return error;
            else if (data != null && (data.mappings == null || !data.mappings.Select(row => (row.address, row.localId, row.asset))
                .SequenceEqual(mappings.Select(row => (row.address, row.localId, row.asset)))))
                yield return "Localized TMP font mappings changed. " + LocalizationApply.Label + ".";
            var discovered = LocalizationFontData.Discover(out var graph, out var reachable);
            if (data != null && !new HashSet<TMP_FontAsset>(reachable).SetEquals(data.entries.Select(row => row.asset)))
                yield return "Native presentation graph identities changed; " + LocalizationApply.Label + ".";
            if (data != null && (data.graph != graph || !new HashSet<TMP_FontAsset>(discovered).SetEquals(data.entries.Where(row => row.payloadIndex >= 0).Select(row => row.asset))))
                yield return "Presentation preparation roots or fallback/weight graph changed; " + LocalizationApply.Label + ".";
            if (data == null || data.payloadVersion != FontData.PayloadFormatVersion || data.declaration != PresentationRequirements.Encode(settings) || data.fingerprint != settings.appliedPresentation || data.fingerprint != Fingerprint(data))
                yield return "Presentation font data or its source graph changed; " + LocalizationApply.Label + ".";
            if ((PresentationRequirements.Required(settings) & PresentationScripts.Thai) != 0) {
                var source = AssetDatabase.LoadAssetAtPath<UnityEngine.TextAsset>(LocalizationShapingBuild.DictionarySource);
                var output = AssetDatabase.LoadAssetAtPath<UnityEngine.TextAsset>(LocalizationShapingBuild.DictionaryPath);
                if (source == null || output == null || data == null || data.thaiSource != FontData.ContentFingerprint(source.bytes) || data.thaiDictionary != FontData.ContentFingerprint(output.bytes) || data.thaiSource != data.thaiDictionary)
                    yield return "Thai presentation dictionary source or generated bytes changed; " + LocalizationApply.Label + ".";
            }
        }
    }
}
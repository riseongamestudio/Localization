using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.TextCore.LowLevel;

namespace RiseOn.Localization {
    // TMP supplies semantic runs and layout; HarfBuzz supplies glyph IDs, clusters and positioning.
    internal sealed class ShapedTmp : IDisposable {
        private readonly TMP_Text target;
        private readonly TMP_FontAsset original;
        private readonly Material material;
        private TMP_FontAsset atlas;
        private readonly List<Texture2D> textures = new();
        private readonly Dictionary<TMP_FontAsset, Face> faces = new();
        private readonly Dictionary<int, Item> items = new();
        private readonly Dictionary<(uint, float, float, float, int), uint> aliases = new();
        private string source;
        private bool gathering, rtl;
        private int nextCharacter;
        private sealed class Face {
            internal HarfBuzz shaper;
            internal TMP_FontAsset asset;
            internal TMP_FontAsset upperAsset;
            internal int atlasIndex;
            internal readonly Dictionary<uint, (Glyph glyph, TMP_FontAsset asset)> glyphs = new();
        }
        private sealed class Item { internal int sourceIndex, owner; internal uint glyph; }
        internal ShapedTmp(TMP_Text target) {
            this.target = target; original = target.font; material = target.fontSharedMaterial;
            target.OnPreRenderText += Reorder;
        }
        internal int SourceIndex(TMP_CharacterInfo character) { return character.index; }
        internal void SetText(string logical, bool rightToLeft) {
            source = logical; rtl = rightToLeft;
            gathering = true; target.font = original; target.fontSharedMaterial = material;
            try {
                TmpBidi.SetText(target, logical, false); target.ForceMeshUpdate(true, true);
                var parsed = target.textInfo.characterInfo.Take(target.textInfo.characterCount).ToArray();
                if (parsed.Length is 0 || parsed.All(c => char.IsWhiteSpace(logical, c.index))) { items.Clear(); return; }
                var scalars = parsed.Select(c => char.ConvertToUtf32(logical, c.index)).ToArray();
                var levels = TmpBidi.Levels(scalars, rtl ? (sbyte)1 : (sbyte)0);
                var graphemes = StringInfo.ParseCombiningCharacters(logical);
                var output = new StringBuilder(); var copied = 0; items.Clear();
                for (var first = 0; first < parsed.Length;) {
                    var end = first + 1;
                    var character = parsed[first];
                    if (char.IsControl(logical, character.index) || char.IsWhiteSpace(logical, character.index) || logical[character.index] is '\u200B') {
                        output.Append(logical, copied, character.index - copied);
                        items.Add(output.Length, new Item { sourceIndex = character.index, owner = character.index, glyph = character.textElement.glyphIndex });
                        output.Append(char.ConvertFromUtf32(scalars[first]));
                        copied = character.index + (scalars[first] > 0xFFFF ? 2 : 1); first++; continue;
                    }
                    while (end < parsed.Length && parsed[end].fontAsset == character.fontAsset && parsed[end].pointSize == character.pointSize && parsed[end].style == character.style && levels[end] == levels[first] &&
                        parsed[end].index == parsed[end - 1].index + (scalars[end - 1] > 0xFFFF ? 2 : 1) && !char.IsControl(logical, parsed[end].index) && !char.IsWhiteSpace(logical, parsed[end].index) && logical[parsed[end].index] is not '\u200B') end++;
                    var limit = parsed[end - 1].index + (scalars[end - 1] > 0xFFFF ? 2 : 1);
                    output.Append(logical, copied, character.index - copied);
                    var face = GetFace(this, character.fontAsset);
                    var glyphs = face.shaper.Shape(logical.Substring(character.index, limit - character.index), (levels[first] & 1) is 1);
                    var groups = glyphs.GroupBy(g => Owner(graphemes, character.index + g.cluster)).OrderBy(g => g.Key);
                    foreach (var group in groups) {
                        var advance = group.Sum(g => g.advance);
                        var pen = group.Where(g => g.advance > 0).Select(g => g.pen).DefaultIfEmpty(group.Min(g => g.pen)).Min();
                        var ordered = group.OrderByDescending(g => g.advance > 0).ToArray();
                        var clusterPen = 0f;
                        for (var index = 0; index < ordered.Length; index++) {
                            var shaped = ordered[index];
                            var glyph = GetGlyph(this, face, shaped.id);
                            var scale = atlas.faceInfo.pointSize / face.shaper.UnitsPerEm;
                            var spacing = target.characterSpacing * .01f * atlas.faceInfo.pointSize;
                            var metrics = glyph.metrics;
                            metrics.horizontalBearingX += (shaped.pen + shaped.x - pen) * scale - clusterPen;
                            metrics.horizontalBearingY += shaped.y * scale;
                            metrics.horizontalAdvance = index is 0 ? advance * scale : -spacing;
                            var key = (shaped.id, metrics.horizontalBearingX, metrics.horizontalBearingY, metrics.horizontalAdvance, face.atlasIndex);
                            if (!aliases.TryGetValue(key, out var scalar)) {
                                scalar = (uint)(0xF0000 + nextCharacter++);
                                if (scalar >= 0xFFFFD) throw new InvalidOperationException("The TMP shaping cache is full; release the binding before replacing its font.");
                                var alias = new Glyph((uint)(0x110000 + nextCharacter), metrics, glyph.glyphRect, 1, face.atlasIndex);
                                atlas.glyphTable.Add(alias); atlas.glyphLookupTable.Add(alias.index, alias);
                                var value = new TMP_Character(scalar, atlas, alias); atlas.characterTable.Add(value); atlas.characterLookupTable.Add(scalar, value);
                                aliases.Add(key, scalar);
                            }
                            items.Add(output.Length, new Item { sourceIndex = character.index + shaped.cluster, owner = group.Key, glyph = shaped.id });
                            output.Append(char.ConvertFromUtf32((int)scalar)); clusterPen += metrics.horizontalAdvance + spacing;
                        }
                    }
                    copied = limit; first = end;
                }
                output.Append(logical, copied, logical.Length - copied);
                target.font = atlas; target.fontSharedMaterial = atlas.material;
                // GPOS has already been applied by HarfBuzz; synthetic glyphs carry its offsets.
                target.text = output.ToString(); target.isRightToLeftText = false;
            } finally { gathering = false; }
            target.ForceMeshUpdate(true, true);
            static int Owner(int[] starts, int offset) { var index = Array.BinarySearch(starts, offset); return starts[index < 0 ? ~index - 1 : index]; }
            static Face GetFace(ShapedTmp context, TMP_FontAsset font) {
                if (context.faces.TryGetValue(font, out var result)) return result;
                var data = FontData.Get(font);
                if (context.atlas == null) {
                    context.atlas = TMP_FontAsset.CreateFontAsset(data.source, 90, 9, GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true);
                    context.atlas.name = context.original.name + " (localized shaping)";
                    // TMP requests ellipsis/underline even on a static font. Keep their
                    // allocator on its own texture; it must never write a face's atlas.
                    context.atlas.TryAddCharacters(" \u00A0\u2026_", false);
                    context.atlas.atlasPopulationMode = AtlasPopulationMode.Static;
                    context.textures.AddRange(context.atlas.atlasTextures);
                }
                if (data.glyphSource == null) throw new InvalidOperationException("The shaping font has no glyph-addressable source. Run " + LocalizationApply.Label + ".");
                result = new Face { shaper = new HarfBuzz(data.bytes),
                    asset = TMP_FontAsset.CreateFontAsset(data.glyphSource, 90, 9, GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true) };
                if (data.upperGlyphSource != null) result.upperAsset = TMP_FontAsset.CreateFontAsset(data.upperGlyphSource, 90, 9, GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true);
                context.faces.Add(font, result); return result;
            }
            static Glyph GetGlyph(ShapedTmp context, Face face, uint id) {
                if (face.glyphs.TryGetValue(id, out var cached)) { face.atlasIndex = context.textures.IndexOf(cached.asset.atlasTextures[cached.glyph.atlasIndex]); return cached.glyph; }
                if (id is 0) throw new InvalidOperationException("The shaping font is missing a requested glyph.");
                var source = id <= HarfBuzz.GlyphBankSize ? face.asset : face.upperAsset;
                if (source == null) throw new InvalidOperationException("Missing upper glyph font bank; run " + LocalizationApply.Label + ".");
                var local = (id - 1) % HarfBuzz.GlyphBankSize;
                var code = local < 0xD700 ? 0x100 + local : 0xE000 + local - 0xD700;
                // Both TMP bulk-import overloads narrow supplementary scalars. The
                // glyph-addressable font deliberately exposes BMP-only cmap banks.
                source.TryAddCharacters(new[] { code }, false);
                if (!source.characterLookupTable.TryGetValue(code, out var character))
                    throw new InvalidOperationException("Cannot populate the localized TMP glyph atlas: glyph=" + id + ", alias=" + code + ", source=" + source.name);
                var result = character.glyph;
                var texture = source.atlasTextures[result.atlasIndex];
                var textureIndex = context.textures.IndexOf(texture);
                if (textureIndex < 0) { textureIndex = context.textures.Count; context.textures.Add(texture); context.atlas.atlasTextures = context.textures.ToArray(); if (textureIndex is 0) context.atlas.material.mainTexture = texture; }
                face.atlasIndex = textureIndex; face.glyphs.Add(id, (result, source)); return result;
            }
        }
        private void Reorder(TMP_TextInfo info) {
            if (gathering || items.Count is 0) return;
            var scalars = new int[info.characterCount]; var owners = new int[info.characterCount];
            for (var index = 0; index < info.characterCount; index++) {
                var position = info.characterInfo[index].index;
                if (items.TryGetValue(position, out var item)) { scalars[index] = char.ConvertToUtf32(source, item.sourceIndex); owners[index] = item.owner; }
                else { scalars[index] = info.characterInfo[index].character; owners[index] = -index - 1; }
            }
            if (rtl) TmpBidi.ApplyClusters(info, scalars, owners);
            for (var index = 0; index < info.characterCount; index++) {
                var character = info.characterInfo[index];
                if (!items.TryGetValue(character.index, out var item)) continue;
                character.index = item.sourceIndex;
                var scalar = char.ConvertToUtf32(source, item.sourceIndex);
                character.character = source[item.sourceIndex];
                if (character.textElement != null) {
                    var glyph = character.textElement.glyph;
                    character.textElement = new TMP_Character((uint)scalar, atlas, new Glyph(item.glyph, glyph.metrics, glyph.glyphRect, glyph.scale, glyph.atlasIndex));
                }
                info.characterInfo[index] = character;
            }
        }
        public void Dispose() {
            target.OnPreRenderText -= Reorder; target.font = original; target.fontSharedMaterial = material;
            foreach (var face in faces.Values) {
                face.shaper.Dispose(); UnityEngine.Object.DestroyImmediate(face.asset.material); UnityEngine.Object.DestroyImmediate(face.asset);
                if (face.upperAsset != null) { UnityEngine.Object.DestroyImmediate(face.upperAsset.material); UnityEngine.Object.DestroyImmediate(face.upperAsset); }
            } faces.Clear(); items.Clear();
            if (atlas != null) { UnityEngine.Object.DestroyImmediate(atlas.material); UnityEngine.Object.DestroyImmediate(atlas); atlas = null; }
            foreach (var texture in textures) UnityEngine.Object.DestroyImmediate(texture); textures.Clear();
        }
    }
}
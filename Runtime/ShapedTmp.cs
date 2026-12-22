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
    internal sealed class ShapedTmp : IDisposable, ITextPreprocessor {
        private readonly TMP_Text target;
        private readonly TMP_FontAsset original;
        private readonly Material material;
        private TMP_FontAsset atlas;
        private Material atlasMaterial;
        private readonly List<Texture2D> textures = new();
        private readonly HashSet<Texture2D> borrowedTextures = new();
        private readonly Dictionary<TMP_FontAsset, Face> faces = new();
        private readonly Dictionary<int, Item> items = new();
        private readonly Dictionary<(uint, float, float, float, int), uint> aliases = new();
        private string source, presentation;
        private readonly ITextPreprocessor preprocessor;
        private bool gathering;
        private sbyte paragraphLevel;
        private int nextCharacter;
        private sealed class Face {
            internal HarfBuzz shaper;
            internal TMP_FontAsset asset;
            internal TMP_FontAsset upperAsset;
            internal int atlasIndex;
            internal readonly Dictionary<uint, (Glyph glyph, TMP_FontAsset asset)> glyphs = new();
        }
        private sealed class Item { internal int sourceIndex, sourceLength, owner; internal uint scalar; internal uint glyph; internal Color32 color; internal bool inheritColor, inheritAlpha, colorTag, native; }
        internal ShapedTmp(TMP_Text target) {
            this.target = target; original = target.font; material = target.fontSharedMaterial; preprocessor = target.textPreprocessor;
            target.OnPreRenderText += Reorder;
        }
        internal int SourceIndex(TMP_CharacterInfo character) { return character.index; }
        internal void SetText(string logical, bool rightToLeft) { SetText(logical, new TextPresentationOptions(rightToLeft ? TextPresentationDirection.RightToLeft : TextPresentationDirection.LeftToRight, target.richText)); }
        internal void SetText(string logical, TextPresentationOptions options) {
            var originalSource = logical;
            int[] sourceMap = null;
            if (TextProcessing.ContainsThai(logical)) {
                logical = TextProcessing.ThaiBreaks(logical, options.RichText);
                sourceMap = new int[logical.Length + 1];
                var cursor = 0;
                for (var index = 0; index < logical.Length; index++) {
                    sourceMap[index] = cursor;
                    if (cursor < originalSource.Length && logical[index] == originalSource[cursor]) cursor++;
                    else if (logical[index] is not '\u200B') throw new InvalidOperationException("Thai presentation changed a source scalar.");
                }
                sourceMap[logical.Length] = cursor;
                if (cursor != originalSource.Length) throw new InvalidOperationException("Thai presentation lost source text.");
            }
            var hasShapedSource = logical.Any(character => NeedsShaping(character));
            if (hasShapedSource && LayoutError(target) is string invalidLayout) throw new InvalidOperationException(invalidLayout);
            source = originalSource; paragraphLevel = options.Direction switch { TextPresentationDirection.RightToLeft => 1, TextPresentationDirection.FirstStrong => 2, _ => 0 }; items.Clear();
            gathering = true; target.textPreprocessor = preprocessor; target.font = original; target.fontSharedMaterial = material;
            try {
                TmpBidi.SetText(target, logical, false);
                var parsed = PresentationRequirements.ParsedCharacters(target, logical);
                if (hasShapedSource && parsed.Length is 0) throw new InvalidOperationException("Enable the TMP target before presenting shaped localization; its parser has not initialized.");
                var scalars = parsed.Select(c => (int)(c.textElement?.unicode ?? c.character)).ToArray();
                var levels = TmpBidi.Levels(scalars, paragraphLevel);
                // Messages without shaped scripts whose characters keep their order retain the exact native TMP path, also in an RTL paragraph.
                // Explicit RTL/isolate-only text still needs UBA and native mirroring.
                if (!parsed.Any(c => NeedsShaping(c.textElement?.unicode ?? c.character)) && !TmpBidi.Reorders(scalars, levels)) return;
                if (options.RichText) MessageValidation.ValidateShapedTags(logical, parsed);
                var layoutError = LayoutError(target);
                if (layoutError != null) throw new InvalidOperationException(layoutError);
                if (preprocessor != null) throw new InvalidOperationException("Shaped localization cannot preserve an additional TMP text preprocessor. Remove it from the localized target.");
                var decorations = options.RichText ? Decorations(logical, parsed) : Enumerable.Repeat((true, true, false), parsed.Length).ToArray();
                var scripts = scalars.Select(scalar => PresentationRequirements.Script((uint)scalar)).ToArray();
                for (var index = 1; index < scripts.Length; index++) {
                    var category = CharUnicodeInfo.GetUnicodeCategory(char.ConvertFromUtf32(scalars[index]), 0);
                    if (scripts[index] == PresentationScripts.None && scalars[index] is not (0x302E or 0x302F) && (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark) && levels[index] == levels[index - 1] && (parsed[index].fontAsset == parsed[index - 1].fontAsset || !FontData.IsNativeOnly(parsed[index].fontAsset)))
                        scripts[index] = scripts[index - 1];
                    // A mark resolved by another TMP face has no same-face shaping
                    // context with the base. Keep its native glyph/material and TMP's
                    // enabled mark/mkmk positioning; all marks keep the base grapheme
                    // owner below. Do not fabricate a separate HarfBuzz mark-only run.
                }
                var semanticText = new StringBuilder(); var offsets = new int[scalars.Length];
                for (var index = 0; index < scalars.Length; index++) { offsets[index] = semanticText.Length; semanticText.Append(char.ConvertFromUtf32(scalars[index])); }
                var graphemes = StringInfo.ParseCombiningCharacters(semanticText.ToString());
                var owners = offsets.Select(offset => Owner(graphemes, offset)).ToArray();
                if (atlas != null) {
                    foreach (var entry in original.characterTable) if (!atlas.characterLookupTable.ContainsKey(entry.unicode)) {
                        var originalTexture = original.atlasTextures[entry.glyph.atlasIndex];
                        var page = textures.IndexOf(originalTexture);
                        if (page < 0) { page = textures.Count; textures.Add(originalTexture); borrowedTextures.Add(originalTexture); atlas.atlasTextures = textures.ToArray(); }
                        var nativeGlyph = new Glyph(entry.glyphIndex, entry.glyph.metrics, entry.glyph.glyphRect, entry.glyph.scale, page);
                        if (!atlas.glyphLookupTable.ContainsKey(nativeGlyph.index)) { atlas.glyphTable.Add(nativeGlyph); atlas.glyphLookupTable.Add(nativeGlyph.index, nativeGlyph); }
                        var nativeCharacter = new TMP_Character(entry.unicode, atlas, nativeGlyph);
                        atlas.characterTable.Add(nativeCharacter); atlas.characterLookupTable.Add(entry.unicode, nativeCharacter);
                    }
                }
                var output = new StringBuilder(); var copied = 0; var literal = false; items.Clear();
                for (var first = 0; first < parsed.Length;) {
                    var end = first + 1;
                    var character = parsed[first];
                    if (scripts[first] == PresentationScripts.None || character.elementType is TMP_TextElementType.Sprite || IsControl(scalars[first]) || IsWhitespace(scalars[first]) || scalars[first] is 0x200B) {
                        output.Append(logical, copied, character.index - copied);
                        // Mirror using TMP's ordinary character/fallback/material lookup. A
                        // bracket does not need the CJK font's complete OpenType glyph bank.
                        // Only parser-consumed gaps can toggle noparse; visible literal tags
                        // must never alter the parser state of the generated presentation.
                        if (options.RichText) UpdateLiteral(logical, copied, character.index, ref literal);
                        var mirrored = character.elementType == TMP_TextElementType.Character && (levels[first] & 1) != 0
                            ? Topten.RichTextKit.BidiCharacters.Mirror(scalars[first]) : scalars[first];
                        var escape = options.RichText && !literal && mirrored == '<' && mirrored != scalars[first];
                        if (escape) output.Append("<noparse>");
                        items.Add(output.Length, Decorate(new Item { sourceIndex = character.index, sourceLength = character.stringLength, scalar = (uint)scalars[first], owner = owners[first], native = true }, character, decorations[first]));
                        if (mirrored == scalars[first]) output.Append(logical, character.index, character.stringLength);
                        else output.Append(char.ConvertFromUtf32(mirrored));
                        if (escape) output.Append("</noparse>");
                        copied = character.index + character.stringLength; first++; continue;
                    }
                    while (end < parsed.Length && scripts[end] == scripts[first] && parsed[end].fontAsset == character.fontAsset && parsed[end].pointSize == character.pointSize && parsed[end].style == character.style && levels[end] == levels[first] &&
                        scripts[end] != PresentationScripts.None && parsed[end].elementType is TMP_TextElementType.Character && !IsControl(scalars[end]) && !IsWhitespace(scalars[end]) && scalars[end] is not 0x200B) end++;
                    var limit = parsed[end - 1].index + parsed[end - 1].stringLength;
                    output.Append(logical, copied, character.index - copied);
                    if (options.RichText) UpdateLiteral(logical, copied, character.index, ref literal);
                    var face = GetFace(this, character.fontAsset);
                    var semantic = new StringBuilder(); var spans = new List<int>();
                    for (var index = first; index < end; index++) {
                        var scalar = char.ConvertFromUtf32(scalars[index]);
                        foreach (var unit in scalar) spans.Add(index);
                        semantic.Append(scalar);
                    }
                    var glyphs = face.shaper.Shape(semantic.ToString(), (levels[first] & 1) is 1);
                    var boundaries = glyphs.Select(g => g.cluster).Distinct().OrderBy(c => c).Concat(new[] { semantic.Length }).ToArray();
                    var decorated = first;
                    var groups = glyphs.GroupBy(g => owners[spans[g.cluster]]).OrderBy(g => g.Key);
                    foreach (var group in groups) {
                        var advance = group.Sum(g => g.advance);
                        var pen = group.Where(g => g.advance > 0).Select(g => g.pen).DefaultIfEmpty(group.Min(g => g.pen)).Min();
                        var ordered = group.OrderByDescending(g => g.advance > 0).ToArray();
                        var clusterPen = 0f;
                        for (var index = 0; index < ordered.Length; index++) {
                            var shaped = ordered[index];
                            var sourceCharacter = spans[shaped.cluster];
                            // Replay source tags independently of semantic shaping runs. A
                            // ligature uses its first source character's decoration.
                            while (decorated <= sourceCharacter) {
                                if (decorated > first) {
                                    var gap = parsed[decorated - 1].index + parsed[decorated - 1].stringLength;
                                    output.Append(logical, gap, parsed[decorated].index - gap);
                                    if (options.RichText) UpdateLiteral(logical, gap, parsed[decorated].index, ref literal);
                                }
                                decorated++;
                            }
                            var nextCluster = boundaries.First(c => c > shaped.cluster);
                            var lastSourceCharacter = parsed[spans[nextCluster - 1]];
                            var sourceLength = lastSourceCharacter.index + lastSourceCharacter.stringLength - parsed[spans[shaped.cluster]].index;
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
                            items.Add(output.Length, Decorate(new Item { sourceIndex = parsed[spans[shaped.cluster]].index, sourceLength = sourceLength, scalar = (uint)scalars[spans[shaped.cluster]], owner = group.Key, glyph = shaped.id }, parsed[sourceCharacter], decorations[sourceCharacter]));
                            output.Append(char.ConvertFromUtf32((int)scalar)); clusterPen += metrics.horizontalAdvance + spacing;
                        }
                    }
                    while (decorated < end) {
                        var gap = parsed[decorated - 1].index + parsed[decorated - 1].stringLength;
                        output.Append(logical, gap, parsed[decorated].index - gap);
                        if (options.RichText) UpdateLiteral(logical, gap, parsed[decorated].index, ref literal);
                        decorated++;
                    }
                    copied = limit; first = end;
                }
                output.Append(logical, copied, logical.Length - copied);
                target.font = atlas != null ? atlas : original; target.fontSharedMaterial = atlas != null ? atlas.material : material;
                // GPOS has already been applied by HarfBuzz; synthetic glyphs carry its offsets.
                presentation = output.ToString(); target.textPreprocessor = this;
                if (sourceMap != null) foreach (var item in items.Values) { var start = item.sourceIndex; item.sourceIndex = sourceMap[start]; item.sourceLength = sourceMap[start + item.sourceLength] - item.sourceIndex; }
                target.text = source; target.isRightToLeftText = false;
            } finally { gathering = false; }
            target.ForceMeshUpdate(true, true);
            static Item Decorate(Item item, TMP_CharacterInfo character, (bool color, bool alpha, bool tag) decoration) {
                // Keep tag values and inheritance, never resolved component/vertex appearance.
                item.color = character.color; item.inheritColor = decoration.color;
                item.inheritAlpha = decoration.alpha; item.colorTag = decoration.tag;
                return item;
            }
            static (bool color, bool alpha, bool tag)[] Decorations(string logical, TMP_CharacterInfo[] parsed) {
                var result = new (bool, bool, bool)[parsed.Length];
                var stack = new Stack<(bool color, bool alpha)>(); stack.Push((true, true));
                var inherited = (color: true, alpha: true); var copied = 0;
                for (var index = 0; index < parsed.Length; index++) {
                    // Only parser-consumed gaps contain tags. Literal noparse text is
                    // part of the character spans and cannot change this state.
                    for (var start = copied; start < parsed[index].index; start++) {
                        if (logical[start] is not '<') continue;
                        var end = logical.IndexOf('>', start + 1);
                        if (end < 0 || end >= parsed[index].index) break;
                        var tag = logical.Substring(start + 1, end - start - 1).ToLowerInvariant();
                        if (tag.StartsWith("color=", StringComparison.Ordinal) || tag.StartsWith("#", StringComparison.Ordinal)) {
                            inherited = (false, false); stack.Push(inherited);
                        } else if (tag is "/color") { if (stack.Count > 1) stack.Pop(); inherited = stack.Peek(); }
                        else if (tag.StartsWith("alpha=", StringComparison.Ordinal)) inherited.alpha = false;
                        start = end;
                    }
                    result[index] = (inherited.color, inherited.alpha, stack.Count > 1);
                    copied = parsed[index].index + parsed[index].stringLength;
                }
                return result;
            }
            static void UpdateLiteral(string text, int start, int end, ref bool literal) {
                for (var index = start; index < end; index++) {
                    if (text[index] != '<') continue;
                    var close = text.IndexOf('>', index + 1);
                    if (close < 0 || close >= end) break;
                    var tag = text.Substring(index + 1, close - index - 1);
                    if (string.Equals(tag, "noparse", StringComparison.OrdinalIgnoreCase)) literal = true;
                    else if (string.Equals(tag, "/noparse", StringComparison.OrdinalIgnoreCase)) literal = false;
                    index = close;
                }
            }
            static bool IsControl(int scalar) => CharUnicodeInfo.GetUnicodeCategory(char.ConvertFromUtf32(scalar), 0) is UnicodeCategory.Control;
            static bool IsWhitespace(int scalar) => char.IsWhiteSpace(char.ConvertFromUtf32(scalar), 0);
            static int Owner(int[] starts, int offset) { var index = Array.BinarySearch(starts, offset); return starts[index < 0 ? ~index - 1 : index]; }
            static Face GetFace(ShapedTmp context, TMP_FontAsset font) {
                if (context.faces.TryGetValue(font, out var result)) return result;
                var data = FontData.Get(font);
                if (context.atlas == null) {
                    // A clone keeps TMP's native metrics, character/feature tables and
                    // fallback/style graph. Only shaped glyph entries are appended.
                    context.atlas = UnityEngine.Object.Instantiate(context.original);
                    context.atlas.name = context.original.name + " (localized shaping)";
                    context.atlasMaterial = TmpMaterials.Derive(context.material, context.original.material);
                    context.atlas.material = context.atlasMaterial;
                    context.atlas.atlasPopulationMode = AtlasPopulationMode.Static;
                    context.atlas.ReadFontAssetDefinition();
                    context.textures.AddRange(context.atlas.atlasTextures);
                    foreach (var texture in context.atlas.atlasTextures) context.borrowedTextures.Add(texture);
                }
                if (data.glyphSource == null) throw new InvalidOperationException("The shaping font has no glyph-addressable source. Run " + LocalizationApply.Label + ".");
                result = new Face { shaper = new HarfBuzz(data.bytes),
                    asset = TMP_FontAsset.CreateFontAsset(data.glyphSource, Mathf.RoundToInt(context.original.faceInfo.pointSize), context.original.atlasPadding, context.original.atlasRenderMode, context.original.atlasWidth, context.original.atlasHeight, AtlasPopulationMode.Dynamic, true) };
                if (data.upperGlyphSource != null) result.upperAsset = TMP_FontAsset.CreateFontAsset(data.upperGlyphSource, Mathf.RoundToInt(context.original.faceInfo.pointSize), context.original.atlasPadding, context.original.atlasRenderMode, context.original.atlasWidth, context.original.atlasHeight, AtlasPopulationMode.Dynamic, true);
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
        internal static string LayoutError(TMP_Text text) {
            if (text.maxVisibleCharacters < 99999 || text.maxVisibleWords < 99999 || text.firstVisibleCharacter is not 0)
                return "Shaped localization cannot preserve TMP character/word reveal limits across ligatures. Use separate complete labels instead of a typewriter reveal.";
            if ((text.fontStyle & (FontStyles.Underline | FontStyles.Strikethrough)) is not 0)
                return "Shaped localization cannot preserve TMP underline/strikethrough decoration meshes. Remove these component styles.";
            if (text.overflowMode is TextOverflowModes.Linked) return "Shaped localization cannot preserve linked TMP overflow. Use independent localized labels.";
            if (text.textPreprocessor != null && text.textPreprocessor is not ShapedTmp) return "Remove the additional TMP text preprocessor from a shaped localized target.";
            return null;
        }
        public string PreprocessText(string text) => text == source ? presentation : throw new InvalidOperationException("Set localized text through its binding, which owns the shaping source mapping.");
        internal static bool NeedsShaping(uint scalar) => PresentationRequirements.Script(scalar) != PresentationScripts.None;
        private void Reorder(TMP_TextInfo info) {
            if (gathering || items.Count is 0) return;
            var scalars = new int[info.characterCount]; var owners = new int[info.characterCount];
            for (var index = 0; index < info.characterCount; index++) {
                var position = info.characterInfo[index].index;
                if (items.TryGetValue(position, out var item)) { scalars[index] = (int)item.scalar; owners[index] = item.owner; }
                else { scalars[index] = info.characterInfo[index].character; owners[index] = -index - 1; }
            }
            TmpBidi.ApplyClusters(info, scalars, owners, paragraphLevel);
            for (var index = 0; index < info.characterCount; index++) {
                var character = info.characterInfo[index];
                if (!items.TryGetValue(character.index, out var item)) continue;
                var component = (Color32)target.color;
                var color = item.inheritColor ? component : item.color;
                color.a = item.inheritAlpha ? component.a : item.color.a;
                character.color = color;
                if (character.isVisible) {
                    // Match TMP SaveGlyphVertexInfo: component alpha caps tag alpha;
                    // explicit color tags suppress component gradients unless overridden.
                    var vertex = target.overrideColorTags ? component : color;
                    vertex.a = Math.Min(component.a, vertex.a);
                    var bottomLeft = vertex; var topLeft = vertex; var topRight = vertex; var bottomRight = vertex;
                    var colorGlyph = character.fontAsset.atlasRenderMode is GlyphRenderMode.COLOR or GlyphRenderMode.COLOR_HINTED;
                    if (colorGlyph) bottomLeft = topLeft = topRight = bottomRight = new Color32(255, 255, 255, vertex.a);
                    else if (target.enableVertexGradient && (target.overrideColorTags || !item.colorTag)) {
                        var preset = target.colorGradientPreset;
                        var gradient = preset != null ? new VertexGradient(preset.topLeft, preset.topRight, preset.bottomLeft, preset.bottomRight) : target.colorGradient;
                        bottomLeft = gradient.bottomLeft * vertex; topLeft = gradient.topLeft * vertex;
                        topRight = gradient.topRight * vertex; bottomRight = gradient.bottomRight * vertex;
                    }
                    character.vertex_BL.color = bottomLeft; character.vertex_TL.color = topLeft;
                    character.vertex_TR.color = topRight; character.vertex_BR.color = bottomRight;
                    var colors = info.meshInfo[character.materialReferenceIndex].colors32;
                    colors[character.vertexIndex] = bottomLeft; colors[character.vertexIndex + 1] = topLeft;
                    colors[character.vertexIndex + 2] = topRight; colors[character.vertexIndex + 3] = bottomRight;
                }
                character.index = item.sourceIndex;
                var scalar = item.scalar;
                character.stringLength = item.sourceLength;
                character.character = scalar <= 0xFFFF ? (char)scalar : source[item.sourceIndex];
                if (character.textElement != null) {
                    var glyph = character.textElement.glyph;
                    character.textElement = new TMP_Character((uint)scalar, item.native ? character.fontAsset : atlas,
                        new Glyph(item.native ? glyph.index : item.glyph, glyph.metrics, glyph.glyphRect, glyph.scale, glyph.atlasIndex));
                }
                info.characterInfo[index] = character;
            }
        }
        public void Dispose() {
            if (target != null) { target.OnPreRenderText -= Reorder; target.textPreprocessor = preprocessor; target.font = original; target.fontSharedMaterial = material; }
            foreach (var face in faces.Values) {
                face.shaper.Dispose(); UnityEngine.Object.DestroyImmediate(face.asset.material); UnityEngine.Object.DestroyImmediate(face.asset);
                if (face.upperAsset != null) { UnityEngine.Object.DestroyImmediate(face.upperAsset.material); UnityEngine.Object.DestroyImmediate(face.upperAsset); }
            } faces.Clear(); items.Clear();
            if (atlas != null) { atlas.atlasTextures = Array.Empty<Texture2D>(); UnityEngine.Object.DestroyImmediate(atlas); atlas = null; }
            if (atlasMaterial != null) { UnityEngine.Object.DestroyImmediate(atlasMaterial); atlasMaterial = null; }
            foreach (var texture in textures) if (texture != null && !borrowedTextures.Contains(texture)) UnityEngine.Object.DestroyImmediate(texture); textures.Clear(); borrowedTextures.Clear();
        }
    }
}
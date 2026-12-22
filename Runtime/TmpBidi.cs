using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using Topten.RichTextKit;
using Topten.RichTextKit.Utils;
using UnityEngine;
using UnityEngine.TextCore;

namespace RiseOn.Localization {
    internal static class TmpBidi {
        internal static void SetText(TMP_Text target, string logical, bool rightToLeft) {
            // TMP performs one logical LTR layout. UBA supplies paragraph direction separately.
            target.isRightToLeftText = false;
            // GPOS belongs to text layout, before any bidi movement. Keep all game features.
            var features = new List<OTL_FeatureTag>(target.fontFeatures);
            if (!features.Contains(OTL_FeatureTag.mark)) features.Add(OTL_FeatureTag.mark);
            if (!features.Contains(OTL_FeatureTag.mkmk)) features.Add(OTL_FeatureTag.mkmk);
            target.fontFeatures = features;
            if (target.font.atlasPopulationMode is not AtlasPopulationMode.Static) target.font.TryAddCharacters(logical, true);
            target.text = rightToLeft ? Mirror(logical) : logical;
        }
        // Resolve each paragraph first. UAX #9 L1/L2 then apply to TMP's actual wrapped lines.
        internal static sbyte[] Levels(int[] scalars, sbyte paragraphLevel = 1) {
            var types = new Directionality[scalars.Length];
            var brackets = new PairedBracketType[scalars.Length];
            var pairs = new int[scalars.Length];
            var levels = new sbyte[scalars.Length];
            for (var index = 0; index < scalars.Length; index++) {
                types[index] = BidiCharacters.Class(scalars[index]);
                brackets[index] = BidiCharacters.Bracket(scalars[index], out var pair);
                pairs[index] = brackets[index] is PairedBracketType.o ? Canon(pair) : Canon(scalars[index]);
            }
            for (var start = 0; start < scalars.Length;) {
                var end = start;
                while (end < scalars.Length && types[end] is not Directionality.B) end++;
                if (end < scalars.Length) end++;
                var length = end - start;
                Bidi.instance.Value.Process(new Slice<Directionality>(types, start, length), new Slice<PairedBracketType>(brackets, start, length), new Slice<int>(pairs, start, length), paragraphLevel, null, null, null, new Slice<sbyte>(levels, start, length));
                start = end;
            }
            return levels;
        }
        /// <summary>Whether a character is mirrored or moved. White space that ends a paragraph takes the paragraph's level but nothing visible moves.</summary>
        internal static bool Reorders(int[] scalars, sbyte[] levels) {
            var trailing = true;
            for (var index = scalars.Length - 1; index >= 0; index--) {
                var type = BidiCharacters.Class(scalars[index]);
                if (type is Directionality.B) trailing = true;
                else if (type is not (Directionality.WS or Directionality.S or Directionality.BN)) trailing = false;
                if (!trailing && (levels[index] & 1) != 0) return true;
            }
            return false;
        }
        private static int Canon(int scalar) { return scalar is 0x3008 ? 0x2329 : scalar is 0x3009 ? 0x232A : scalar; }
        internal static int[] Order(int[] scalars, sbyte[] paragraphLevels, int start, int count, sbyte paragraphLevel = 1) {
            var levels = new sbyte[count];
            Array.Copy(paragraphLevels, start, levels, 0, count);
            for (var index = count - 1; index >= 0; index--) {
                var type = BidiCharacters.Class(scalars[start + index]);
                if (type is not (Directionality.WS or Directionality.S or Directionality.B or Directionality.BN or Directionality.PDF or Directionality.LRE or Directionality.RLE or Directionality.LRO or Directionality.RLO or Directionality.LRI or Directionality.RLI or Directionality.FSI or Directionality.PDI)) break;
                levels[index] = paragraphLevel;
            }
            var order = new int[count];
            sbyte maximum = 0;
            for (var index = 0; index < count; index++) { order[index] = index; maximum = Math.Max(maximum, levels[index]); }
            for (var level = maximum; level >= 1; level--) {
                for (var index = 0; index < count;) {
                    if (levels[index] < level) { index++; continue; }
                    var first = index++;
                    while (index < count && levels[index] >= level) index++;
                    Array.Reverse(order, first, index - first);
                }
            }
            return order;
        }
        internal static string Mirror(string logical) {
            var scalars = new List<int>(); var offsets = new List<int>();
            for (var index = 0; index < logical.Length;) {
                if (logical[index] is '<' && index + 1 < logical.Length && (char.IsLetter(logical[index + 1]) || logical[index + 1] is '/')) {
                    var end = logical.IndexOf('>', index + 1);
                    if (end >= 0) { index = end + 1; continue; }
                }
                var scalar = char.ConvertToUtf32(logical, index);
                offsets.Add(index); scalars.Add(scalar); index += scalar > 0xFFFF ? 2 : 1;
            }
            var levels = Levels(scalars.ToArray()); var characters = new StringBuilder(logical.Length);
            var copied = 0;
            for (var index = 0; index < levels.Length; index++) {
                characters.Append(logical, copied, offsets[index] - copied);
                characters.Append(char.ConvertFromUtf32((levels[index] & 1) is 1 ? BidiCharacters.Mirror(scalars[index]) : scalars[index]));
                copied = offsets[index] + (scalars[index] > 0xFFFF ? 2 : 1);
            }
            characters.Append(logical, copied, logical.Length - copied);
            return characters.ToString();
        }
        internal static void Apply(TMP_TextInfo info, string logical) {
            var scalars = new int[info.characterCount]; var owners = new int[info.characterCount];
            var starts = StringInfo.ParseCombiningCharacters(logical);
            for (var index = 0; index < scalars.Length; index++) {
                var offset = info.characterInfo[index].index;
                scalars[index] = char.ConvertToUtf32(logical, offset);
                var element = Array.BinarySearch(starts, offset); owners[index] = element < 0 ? ~element - 1 : element;
            }
            ApplyClusters(info, scalars, owners);
        }
        internal static void ApplyClusters(TMP_TextInfo info, int[] scalars, int[] owners, sbyte paragraphLevel = 1) {
            var levels = Levels(scalars, paragraphLevel);
            for (var lineIndex = 0; lineIndex < info.lineCount; lineIndex++) {
                var line = info.lineInfo[lineIndex]; var start = line.firstCharacterIndex;
                var count = Math.Min(line.lastVisibleCharacterIndex + 1, info.characterCount) - start;
                if (count <= 0) continue;
                var first = new List<int> { 0 }; var clusters = new int[count];
                for (var index = 1; index < count; index++) {
                    if (owners[start + index] != owners[start + index - 1]) first.Add(index);
                    clusters[index] = first.Count - 1;
                }
                var origins = new float[first.Count]; var advances = new float[first.Count];
                for (var cluster = 0; cluster < first.Count; cluster++) {
                    var end = cluster + 1 < first.Count ? first[cluster + 1] : count;
                    origins[cluster] = cluster is 0 ? info.characterInfo[start].origin : info.characterInfo[start + first[cluster] - 1].xAdvance;
                    advances[cluster] = info.characterInfo[start + end - 1].xAdvance - origins[cluster];
                }
                var cursor = origins[0]; var placed = new bool[first.Count];
                var paragraphStart = start;
                while (paragraphStart > 0 && BidiCharacters.Class(scalars[paragraphStart - 1]) is not Directionality.B) paragraphStart--;
                var paragraphEnd = start;
                while (paragraphEnd < scalars.Length && BidiCharacters.Class(scalars[paragraphEnd]) is not Directionality.B) paragraphEnd++;
                var types = new Directionality[paragraphEnd - paragraphStart];
                for (var index = 0; index < types.Length; index++) types[index] = BidiCharacters.Class(scalars[paragraphStart + index]);
                var resolved = paragraphLevel is 2 ? Bidi.ResolveEmbeddingLevel(new Slice<Directionality>(types)) : paragraphLevel;
                foreach (var position in Order(scalars, levels, start, count, resolved)) {
                    var cluster = clusters[position]; if (placed[cluster]) continue; placed[cluster] = true;
                    var offset = cursor - origins[cluster];
                    var end = cluster + 1 < first.Count ? first[cluster + 1] : count;
                    for (var index = first[cluster]; index < end; index++) Move(info, start + index, offset);
                    cursor += advances[cluster];
                }
            }
            static void Move(TMP_TextInfo textInfo, int index, float offset) {
                var character = textInfo.characterInfo[index];
                character.origin += offset; character.xAdvance += offset;
                character.bottomLeft.x += offset; character.topLeft.x += offset; character.topRight.x += offset; character.bottomRight.x += offset;
                if (character.isVisible) {
                    var vertices = textInfo.meshInfo[character.materialReferenceIndex].vertices;
                    for (var vertex = 0; vertex < 4; vertex++) vertices[character.vertexIndex + vertex].x += offset;
                }
                textInfo.characterInfo[index] = character;
            }
        }
    }
}
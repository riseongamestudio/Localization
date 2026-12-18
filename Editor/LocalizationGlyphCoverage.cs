using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace RiseOn.Localization.Editor {
    // One synchronous validation/discovery pass owns this cache. No face handle is retained:
    // TMP and other editor code may change FontEngine's globally loaded face between calls.
    internal sealed class LocalizationGlyphCoverage {
        private readonly uint[] scalars;
        private readonly HashSet<uint> requested;
        private readonly Dictionary<Font, HashSet<uint>> coverage = new();
        private long revision = LocalizationValidation.Revision;
        internal LocalizationGlyphCoverage(IEnumerable<uint> scalars) { this.scalars = scalars.Distinct().ToArray(); requested = new HashSet<uint>(this.scalars); }
        internal bool Contains(Font source, uint scalar) {
            if (!requested.Contains(scalar)) throw new ArgumentOutOfRangeException(nameof(scalar), "Scalar is outside this validation batch.");
            if (revision != LocalizationValidation.Revision) { coverage.Clear(); revision = LocalizationValidation.Revision; }
            if (!coverage.TryGetValue(source, out var present)) {
                present = new HashSet<uint>();
                if (!source.dynamic) {
                    var characters = source.characterInfo;
                    foreach (var value in scalars) if (characters.Any(character => character.index == value)) present.Add(value);
                } else {
                    // Load once for the whole batch, then finish every query before yielding the face.
                    // A failed load is not cached, so a later query can retry just as before.
                    if (FontEngine.LoadFontFace(source, 90) != FontEngineError.Success) return false;
                    foreach (var value in scalars) if (FontEngine.TryGetGlyphIndex(value, out var glyph) && glyph > 0) present.Add(value);
                }
                coverage.Add(source, present);
            }
            return present.Contains(scalar);
        }
    }
}
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;

namespace RiseOn.Localization {
    public enum TextPresentationDirection { LeftToRight, RightToLeft, FirstStrong }
    public readonly struct TextPresentationOptions {
        public TextPresentationOptions(TextPresentationDirection direction, bool richText = false, string locale = null) {
            if (direction is not (TextPresentationDirection.LeftToRight or TextPresentationDirection.RightToLeft or TextPresentationDirection.FirstStrong)) throw new ArgumentOutOfRangeException(nameof(direction));
            Direction = direction; RichText = richText; Locale = locale == null ? null : LocalePolicy.Normalize(locale);
        }
        public TextPresentationDirection Direction { get; }
        public bool RichText { get; }
        public string Locale { get; }
        public static TextPresentationOptions ForLocale(string locale, bool richText = false) {
            var normalized = LocalePolicy.Normalize(locale);
            return new(LocaleDirection.IsRightToLeft(normalized) ? TextPresentationDirection.RightToLeft : TextPresentationDirection.LeftToRight, richText, normalized);
        }
        public static TextPresentationOptions ForUserText() => new(TextPresentationDirection.FirstStrong);
    }
    [Flags] internal enum PresentationScripts { None = 0, Arabic = 1, Hebrew = 2, Thai = 4 }
    [Serializable] internal sealed class PresentationFont {
        [SerializeField] internal TMP_FontAsset asset;
        [SerializeField, HideInInspector] internal string identity;
    }
    /// <summary>Editor-captured identity for one declared TMP root. Serialize it alongside the label that uses the same font.</summary>
    [Serializable] public struct TmpPresentationRoot {
        [SerializeField, HideInInspector] internal TMP_FontAsset asset;
        [SerializeField, HideInInspector] internal string guid;
        [SerializeField, HideInInspector] internal long localId;
        internal string Address => "raw:" + guid + ":" + localId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        internal TMP_FontAsset Resolve(TMP_FontAsset source) {
            if (source == null || asset != source || localId == 0 || !Guid.TryParseExact(guid, "N", out _))
                throw new InvalidOperationException("The declared TMP root does not match this label. Capture its original font on the same prefab.");
            return FontData.PresentationFont(Address, source, localId);
        }
    }
    internal static class PresentationRequirements {
        internal static PresentationScripts Required(LocalizationSettings settings) {
            var result = settings.presentationScripts;
            foreach (var language in settings.languages.Where(row => row.enabled)) result |= LocaleDirection.Language(language.tag) switch {
                "ar" or "fa" or "ur" => PresentationScripts.Arabic,
                "he" => PresentationScripts.Hebrew,
                "th" => PresentationScripts.Thai,
                _ => PresentationScripts.None
            };
            return result;
        }
        internal static string Encode(LocalizationSettings settings) => ((int)Required(settings)) + ":" + string.Join(",", settings.presentationFonts.Select(row => row.identity ?? "").OrderBy(value => value, StringComparer.Ordinal));
        internal static PresentationScripts Script(uint scalar) => scalar switch {
            >= 0x0590 and <= 0x05FF or >= 0xFB1D and <= 0xFB4F => PresentationScripts.Hebrew,
            >= 0x0600 and <= 0x06FF or >= 0x0750 and <= 0x077F or >= 0x0870 and <= 0x08FF or >= 0xFB50 and <= 0xFDFF or >= 0xFE70 and <= 0xFEFF => PresentationScripts.Arabic,
            >= 0x0E00 and <= 0x0E7F => PresentationScripts.Thai,
            _ => PresentationScripts.None
        };
        internal static bool RequiresBidi(string text, TextPresentationDirection direction, bool richText = false) {
            return RequiresBidi(Scalars(text, richText), direction);
        }
        internal static bool RequiresBidi(IEnumerable<uint> scalars, TextPresentationDirection direction) {
            if (direction == TextPresentationDirection.RightToLeft) return true;
            // Native glyphs can still need UBA (for example an RTL override around Latin).
            // Reuse the same Unicode classes as layout; do not require shaping payloads.
            foreach (var scalar in scalars) {
                var type = Topten.RichTextKit.BidiCharacters.Class((int)scalar);
                if (type is Topten.RichTextKit.Directionality.R or Topten.RichTextKit.Directionality.AL
                    or Topten.RichTextKit.Directionality.LRE or Topten.RichTextKit.Directionality.RLE
                    or Topten.RichTextKit.Directionality.LRO or Topten.RichTextKit.Directionality.RLO
                    or Topten.RichTextKit.Directionality.PDF or Topten.RichTextKit.Directionality.LRI
                    or Topten.RichTextKit.Directionality.RLI or Topten.RichTextKit.Directionality.FSI
                    or Topten.RichTextKit.Directionality.PDI) return true;
            }
            return false;
        }
        internal static PresentationScripts Analyze(string text, bool richText, bool rejectUnsupported = true) {
            return Analyze(Scalars(text, richText), rejectUnsupported);
        }
        internal static PresentationScripts Analyze(IEnumerable<uint> scalars, bool rejectUnsupported = true) {
            var result = PresentationScripts.None;
            foreach (var scalar in scalars) {
                if (rejectUnsupported && (scalar is >= 0x0700 and <= 0x074F or >= 0x0780 and <= 0x086F or >= 0x0900 and <= 0x0DFF or >= 0x0F00 and <= 0x109F or >= 0x1780 and <= 0x17FF))
                    throw new NotSupportedException("This complex script is outside the supported TMP presentation families (Arabic, Hebrew and Thai). Use a renderer with verified support for this script.");
                result |= Script(scalar);
            }
            return result;
        }
        // TMP owns markup acceptance, including resource-dependent and malformed
        // tags. Runtime routing reads its actual semantic character/source spans,
        // never assumes that a tag-looking substring has been consumed.
        internal static IEnumerable<uint> ParsedScalars(TMP_Text target, string logical) {
            foreach (var character in ParsedCharacters(target, logical)) {
                if (character.elementType == TMP_TextElementType.Sprite) continue;
                if (character.index >= 0 && character.index < logical.Length) {
                    var source = logical[character.index];
                    // TMP may already have substituted a missing glyph. Its source
                    // span still owns routing; do not let the replacement hide the
                    // original script or a malformed visible surrogate.
                    if (char.IsSurrogate(source)) { yield return (uint)char.ConvertToUtf32(logical, character.index); continue; }
                    if (character.stringLength == 1 && (source != '<' || character.character == '<')) { yield return source; continue; }
                }
                yield return character.textElement?.unicode ?? character.character;
            }
        }
        // GetTextInfo publishes a post-layout count. Ellipsis/truncation and
        // reveal limits must never hide source from routing or UTF-16 validation.
        // Ask the same real TMP parser for a complete, non-rendering semantic
        // stream, then restore every temporary layout setting before returning.
        internal static TMP_CharacterInfo[] ParsedCharacters(TMP_Text target, string logical) {
            var overflow = target.overflowMode; var autoSize = target.enableAutoSizing;
            var size = target.fontSize; var characters = target.maxVisibleCharacters;
            var words = target.maxVisibleWords; var lines = target.maxVisibleLines;
            var first = target.firstVisibleCharacter; var page = target.pageToDisplay;
            var wrapping = target.textWrappingMode;
            try {
                target.overflowMode = TextOverflowModes.Overflow; target.enableAutoSizing = false;
                target.maxVisibleCharacters = int.MaxValue; target.maxVisibleWords = int.MaxValue;
                target.maxVisibleLines = int.MaxValue; target.firstVisibleCharacter = 0; target.pageToDisplay = 1;
                target.textWrappingMode = TextWrappingModes.NoWrap;
                var info = target.GetTextInfo(logical);
                return info.characterInfo.Take(info.characterCount).ToArray();
            } finally {
                target.overflowMode = overflow; target.fontSize = size; target.enableAutoSizing = autoSize;
                target.maxVisibleCharacters = characters; target.maxVisibleWords = words;
                target.maxVisibleLines = lines; target.firstVisibleCharacter = first; target.pageToDisplay = page;
                target.textWrappingMode = wrapping;
            }
        }
        // Script and bidi routing must inspect the same visible source, including noparse literals.
        private static IEnumerable<uint> Scalars(string text, bool richText) {
            var literal = false;
            for (var index = 0; index < text.Length;) {
                if (richText && text[index] is '<') {
                    var end = text.IndexOf('>', index + 1);
                    if (end >= 0) {
                        var tag = text.Substring(index + 1, end - index - 1).ToLowerInvariant();
                        if (tag is "/noparse") { literal = false; index = end + 1; continue; }
                        var name = tag.TrimStart('/').Split('=', ' ')[0];
                        if (!literal && (name is "b" or "i" or "u" or "s" or "color" or "alpha" or "size" or "font" or "material" or "style" or "gradient" or "sprite" or "link" or "mark" or "sub" or "sup" or "uppercase" or "lowercase" or "allcaps" or "smallcaps" or "br" or "space" or "nobr" or "noparse" or "align" or "indent" or "line-indent" or "margin" or "margin-left" or "margin-right" or "line-height" or "cspace" or "mspace" or "voffset" or "pos" or "width" or "page" || tag.StartsWith("#", StringComparison.Ordinal))) {
                            if (name is "noparse") literal = true;
                            index = end + 1; continue;
                        }
                    }
                }
                var scalar = (uint)char.ConvertToUtf32(text, index);
                yield return scalar; index += scalar > 0xFFFF ? 2 : 1;
            }
        }
    }
    internal static class PresentationPreparation {
        private static Task loading;
        private static int generation;
        private static PresentationScripts ready;
        private static string declaration;
        internal static async Task Prepare(CancellationToken token) {
            token.ThrowIfCancellationRequested();
            var settings = LocalizationSettings.Load();
            if (string.IsNullOrEmpty(settings.appliedSchema) || settings.appliedSchema != AuthoringSchema.Encode(settings)) throw new InvalidOperationException(LocalizationApply.Label + " before preparing presentation.");
            var required = PresentationRequirements.Required(settings);
            var stamp = PresentationRequirements.Encode(settings) + ":" + settings.appliedPresentation;
            if (declaration != null && declaration != stamp) Reset();
            declaration = stamp;
            if (loading?.IsFaulted is true || loading?.IsCanceled is true) loading = null;
            var epoch = generation;
            var shared = loading ??= Load(settings, required, epoch);
            var canceled = new TaskCompletionSource<bool>();
            using (token.Register(() => canceled.TrySetResult(true))) {
                if (await Task.WhenAny(shared, canceled.Task) != shared) token.ThrowIfCancellationRequested();
                await shared;
            }
            token.ThrowIfCancellationRequested();
            if (epoch != generation) throw new OperationCanceledException("Presentation preparation was superseded.");
            static async Task Load(LocalizationSettings catalog, PresentationScripts scripts, int version) {
                // Begin after callers can join or cancel their independent wait.
                await Task.Yield();
                if (version != generation) throw new OperationCanceledException("Presentation preparation was superseded.");
                if (scripts != PresentationScripts.None) {
                    await FontData.Prepare("ar");
                    if (FontData.Declaration != PresentationRequirements.Encode(catalog) || FontData.Fingerprint != catalog.appliedPresentation) throw new InvalidOperationException("Presentation font data is stale; " + LocalizationApply.Label + ".");
                }
                if ((scripts & PresentationScripts.Thai) != 0) await TextProcessing.Prepare("th");
                if (version != generation) throw new OperationCanceledException("Presentation preparation was superseded.");
                ready = scripts;
            }
        }
        internal static int PreparedGeneration {
            get {
                if (loading?.IsCompletedSuccessfully is not true || ready == PresentationScripts.None)
                    throw new InvalidOperationException("Prepare the declared user-content scripts and TMP roots before binding a raw font.");
                return generation;
            }
        }
        internal static void Require(PresentationScripts scripts) {
            if (scripts == PresentationScripts.None) return;
            if (loading?.IsCompletedSuccessfully is not true || (ready & scripts) != scripts) throw new InvalidOperationException("Declare these user-content scripts and font roots, " + LocalizationApply.Label + ", then await LocalizationSdk.PreparePresentationAsync before presenting shaped text.");
        }
        internal static void Reset() { generation++; loading = null; declaration = null; ready = PresentationScripts.None; FontData.ResetCache(); TextProcessing.Reset(); }
    }
    public sealed class TmpTextPresentation : IDisposable {
        private static readonly Dictionary<TMP_Text, TmpTextPresentation> owners = new();
        private readonly TMP_Text target;
        private readonly TMP_FontAsset font;
        private readonly Material material;
        private readonly ITextPreprocessor preprocessor;
        private readonly List<UnityEngine.TextCore.OTL_FeatureTag> features;
        private readonly bool rtl, richText;
        private readonly TMP_FontAsset prepared;
        private readonly int? preparedGeneration;
        private Material preparedMaterial;
        private ShapedTmp shaping;
        private bool disposed;
        internal TmpTextPresentation(TMP_Text target, TmpPresentationRoot? root = null) {
            LocalizationSdk.CheckThread();
            if (target == null) throw new ArgumentNullException(nameof(target));
            if (owners.ContainsKey(target)) throw new InvalidOperationException("A presentation owner already writes this TMP target. Dispose it before replacing the writer.");
            this.target = target; font = target.font; material = target.fontSharedMaterial; preprocessor = target.textPreprocessor;
            features = new(target.fontFeatures); rtl = target.isRightToLeftText; richText = target.richText;
            if (root.HasValue) {
                preparedGeneration = PresentationPreparation.PreparedGeneration;
                prepared = root.Value.Resolve(font);
            }
            owners.Add(target, this);
        }
        public void SetText(string logicalText, TextPresentationOptions options) {
            LocalizationSdk.CheckThread();
            if (disposed || target == null) throw new ObjectDisposedException(nameof(TmpTextPresentation));
            var text = logicalText ?? "";
            try {
                if (preparedGeneration.HasValue && (preparedGeneration.Value != PresentationPreparation.PreparedGeneration || prepared == null || font == null))
                    throw new InvalidOperationException("Presentation roots changed. Dispose this owner and bind again.");
                target.richText = options.RichText;
                IEnumerable<uint> visible = null;
                if (options.RichText && text.IndexOf('<') >= 0) {
                    // A previous shaping adapter is not the source parser. Restore
                    // the owner graph before asking TMP which source is visible.
                    ReleaseShaping();
                    visible = PresentationRequirements.ParsedScalars(target, text).ToArray();
                }
                var scripts = visible == null ? PresentationRequirements.Analyze(text, options.RichText) : PresentationRequirements.Analyze(visible);
                PresentationPreparation.Require(scripts);
                var bidi = visible == null ? PresentationRequirements.RequiresBidi(text, options.Direction, options.RichText) : PresentationRequirements.RequiresBidi(visible, options.Direction);
                if (scripts != PresentationScripts.None || bidi) {
                    if (!target.isActiveAndEnabled) throw new InvalidOperationException("Enable the TMP target before presenting shaped text.");
                    if (shaping == null && prepared != null && prepared != font) {
                        preparedMaterial = TmpMaterials.Derive(material != null ? material : prepared.material, prepared.material);
                        target.font = prepared; target.fontSharedMaterial = preparedMaterial;
                    }
                    shaping ??= new ShapedTmp(target); shaping.SetText(text, options);
                } else {
                    ReleaseShaping();
                    target.isRightToLeftText = false; target.text = text;
                }
            } catch { ReleaseShaping(); if (preparedGeneration.HasValue) RestoreTarget(); target.text = ""; throw; }
        }
        public void Dispose() {
            LocalizationSdk.CheckThread();
            if (disposed) return;
            disposed = true; owners.Remove(target);
            ReleaseShaping(); RestoreTarget();
        }
        private void RestoreTarget() {
            if (target != null) { target.font = font; target.fontSharedMaterial = material; target.textPreprocessor = preprocessor; target.fontFeatures = new(features); target.isRightToLeftText = rtl; target.richText = richText; }
        }
        private void ReleaseShaping() {
            shaping?.Dispose(); shaping = null;
            if (preparedMaterial != null) {
                if (target != null) { target.font = font; target.fontSharedMaterial = material; }
                UnityEngine.Object.DestroyImmediate(preparedMaterial); preparedMaterial = null;
            }
            if (target != null) target.fontFeatures = new(features);
        }
        internal static void Reset() { foreach (var owner in owners.Values.ToArray()) owner.Dispose(); owners.Clear(); }
    }
}
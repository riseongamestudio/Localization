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
        internal static PresentationScripts Analyze(string text, bool richText, bool rejectUnsupported = true) {
            var result = PresentationScripts.None;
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
                if (rejectUnsupported && (scalar is >= 0x0700 and <= 0x074F or >= 0x0780 and <= 0x086F or >= 0x0900 and <= 0x0DFF or >= 0x0F00 and <= 0x109F or >= 0x1780 and <= 0x17FF))
                    throw new NotSupportedException("This complex script is outside the supported TMP presentation families (Arabic, Hebrew and Thai). Use a renderer with verified support for this script.");
                result |= Script(scalar); index += scalar > 0xFFFF ? 2 : 1;
            }
            return result;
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
            if (string.IsNullOrEmpty(settings.appliedSchema) || settings.appliedSchema != AuthoringSchema.Encode(settings)) throw new InvalidOperationException("Apply Localization catalog declarations before preparing presentation.");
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
                    if (FontData.Declaration != PresentationRequirements.Encode(catalog) || FontData.Fingerprint != catalog.appliedPresentation) throw new InvalidOperationException("Presentation font data is stale; Apply Localization catalog declarations.");
                }
                if ((scripts & PresentationScripts.Thai) != 0) await TextProcessing.Prepare("th");
                if (version != generation) throw new OperationCanceledException("Presentation preparation was superseded.");
                ready = scripts;
            }
        }
        internal static void Require(PresentationScripts scripts) {
            if (scripts == PresentationScripts.None) return;
            if (loading?.IsCompletedSuccessfully is not true || (ready & scripts) != scripts) throw new InvalidOperationException("Declare these user-content scripts and font roots, Apply catalog declarations, then await LocalizationSdk.PreparePresentationAsync before presenting shaped text.");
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
        private ShapedTmp shaping;
        private bool disposed;
        internal TmpTextPresentation(TMP_Text target) {
            LocalizationSdk.CheckThread();
            if (target == null) throw new ArgumentNullException(nameof(target));
            if (owners.ContainsKey(target)) throw new InvalidOperationException("A presentation owner already writes this TMP target. Dispose it before replacing the writer.");
            this.target = target; font = target.font; material = target.fontSharedMaterial; preprocessor = target.textPreprocessor;
            features = new(target.fontFeatures); rtl = target.isRightToLeftText; richText = target.richText;
            owners.Add(target, this);
        }
        public void SetText(string logicalText, TextPresentationOptions options) {
            LocalizationSdk.CheckThread();
            if (disposed || target == null) throw new ObjectDisposedException(nameof(TmpTextPresentation));
            var text = logicalText ?? "";
            try {
                var scripts = PresentationRequirements.Analyze(text, options.RichText);
                PresentationPreparation.Require(scripts);
                target.richText = options.RichText;
                if (scripts != PresentationScripts.None) {
                    if (!target.isActiveAndEnabled) throw new InvalidOperationException("Enable the TMP target before presenting shaped text.");
                    shaping ??= new ShapedTmp(target); shaping.SetText(text, options);
                } else {
                    ReleaseShaping();
                    target.isRightToLeftText = false; target.text = text;
                }
            } catch { ReleaseShaping(); target.text = ""; throw; }
        }
        public void Dispose() {
            LocalizationSdk.CheckThread();
            if (disposed) return;
            disposed = true; owners.Remove(target);
            ReleaseShaping();
            if (target != null) { target.font = font; target.fontSharedMaterial = material; target.textPreprocessor = preprocessor; target.fontFeatures = new(features); target.isRightToLeftText = rtl; target.richText = richText; }
        }
        private void ReleaseShaping() {
            shaping?.Dispose(); shaping = null;
            if (target != null) target.fontFeatures = new(features);
        }
        internal static void Reset() { foreach (var owner in owners.Values.ToArray()) owner.Dispose(); owners.Clear(); }
    }
}
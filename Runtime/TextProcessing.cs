using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEngine;

namespace RiseOn.Localization {
    internal static class TextProcessing {
        private static PhEngine.ThaiTextCare.PhTokenizer thaiTokenizer;
        private static readonly object thaiLock = new();
        internal static string Present(string text, string locale, out bool rightToLeft, out long elapsedTicks) {
            var timer = Stopwatch.StartNew();
            rightToLeft = LocaleDirection.IsRightToLeft(locale);
            var result = text ?? "";
            if (rightToLeft) {
                var output = new RTLTMPro.FastStringBuilder(result.Length + 64);
                var farsi = string.Equals(LocaleDirection.Language(locale), "fa", StringComparison.OrdinalIgnoreCase);
                RTLTMPro.RTLSupport.FixRTL(result, output, farsi, true, true);
                result = output.ToString();
            }
            if (string.Equals(LocaleDirection.Language(locale), "th", StringComparison.OrdinalIgnoreCase) && ContainsThai(result)) {
                result = ThaiBreaks(result);
            }
            elapsedTicks = timer.ElapsedTicks;
            return result;
        }
        internal static bool ContainsThai(string value) {
            if (string.IsNullOrEmpty(value)) return false;
            foreach (var character in value) if (character >= '\u0E00' && character <= '\u0E7F') return true;
            return false;
        }
        internal static string ThaiBreaks(string value) {
            EnsureThaiTokenizer();
            if (thaiTokenizer == null) throw new InvalidOperationException("Thai dictionary resource thai-dictionary is missing; Thai word breaking cannot continue.");
            var result = thaiTokenizer.Tokenize(value, true);
            return string.Join("\u200B", result);
        }
        private static void EnsureThaiTokenizer() {
            if (thaiTokenizer != null) return;
            lock (thaiLock) {
                if (thaiTokenizer != null) return;
                var asset = Resources.Load<TextAsset>("thai-dictionary");
                if (asset == null) throw new InvalidOperationException("Thai dictionary resource thai-dictionary is missing; Thai word breaking cannot continue.");
                var words = new List<string>();
                using var reader = new StringReader(asset.text);
                string line;
                while ((line = reader.ReadLine()) != null) {
                    line = line.Trim();
                    if (line.Length > 0 && !line.StartsWith("/", StringComparison.Ordinal)) words.Add(line);
                }
                thaiTokenizer = new PhEngine.ThaiTextCare.PhTokenizer(words);
            }
        }
    }
    public static class LocaleDirection {
        public static bool IsRightToLeft(string tag) => string.Equals(Language(tag), "ar", StringComparison.OrdinalIgnoreCase) || string.Equals(Language(tag), "he", StringComparison.OrdinalIgnoreCase) || string.Equals(Language(tag), "fa", StringComparison.OrdinalIgnoreCase) || string.Equals(Language(tag), "ur", StringComparison.OrdinalIgnoreCase);
        internal static string Language(string tag) => string.IsNullOrWhiteSpace(tag) ? "" : tag.Split('-')[0];
    }
}
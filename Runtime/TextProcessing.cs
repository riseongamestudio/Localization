using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace RiseOn.Localization {
    internal static class TextProcessing {
        private static PhEngine.ThaiTextCare.PhTokenizer thaiTokenizer;
        private static Task thaiPreparation;
        internal static double ThaiPreparationMainThreadMs { get; private set; }
        internal static int ThaiPreparationThread { get; private set; }
        internal static Task Prepare(string locale) {
            if (!string.Equals(LocaleDirection.Language(locale), "th", StringComparison.OrdinalIgnoreCase)) return Task.CompletedTask;
            if (thaiPreparation?.IsFaulted is true) thaiPreparation = null;
            return thaiPreparation ??= PrepareThai();
            static async Task PrepareThai() {
                // Unity resource APIs stay on the main thread; dictionary construction does not.
                var timer = Stopwatch.StartNew();
                var request = Resources.LoadAsync<TextAsset>("thai-dictionary");
                ThaiPreparationMainThreadMs = timer.Elapsed.TotalMilliseconds;
                if (!request.isDone) {
                    var completion = new TaskCompletionSource<bool>();
                    request.completed += _ => completion.TrySetResult(true);
                    await completion.Task;
                }
                timer.Restart();
                var asset = request.asset as TextAsset;
                if (asset == null) throw new InvalidOperationException("Thai dictionary resource thai-dictionary is missing; Thai word breaking cannot continue.");
                // TextAsset.text decodes UTF-8 on the caller. Copy bytes and decode on the worker.
                var bytes = asset.bytes;
                ThaiPreparationMainThreadMs = Math.Max(ThaiPreparationMainThreadMs, timer.Elapsed.TotalMilliseconds);
                thaiTokenizer = await Task.Run(() => {
                    ThaiPreparationThread = Environment.CurrentManagedThreadId;
                    var words = new List<string>();
                    using var stream = new MemoryStream(bytes, false);
                    using var reader = new StreamReader(stream, System.Text.Encoding.UTF8, true);
                    string line;
                    while ((line = reader.ReadLine()) != null) {
                        line = line.Trim();
                        if (line.Length > 0 && !line.StartsWith("/", StringComparison.Ordinal)) words.Add(line);
                    }
                    return new PhEngine.ThaiTextCare.PhTokenizer(words);
                });
            }
        }
        internal static string Present(string text, string locale, out bool rightToLeft, out long elapsedTicks) {
            var timer = Stopwatch.StartNew();
            rightToLeft = LocaleDirection.IsRightToLeft(locale);
            var result = text ?? "";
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
            if (thaiTokenizer == null) throw new InvalidOperationException("Thai text was requested before locale preparation completed. Await Localization Boot or the language switch first.");
            var result = thaiTokenizer.Tokenize(value, true);
            return string.Join("\u200B", result);
        }
    }
    public static class LocaleDirection {
        public static bool IsRightToLeft(string tag) => string.Equals(Language(tag), "ar", StringComparison.OrdinalIgnoreCase) || string.Equals(Language(tag), "he", StringComparison.OrdinalIgnoreCase) || string.Equals(Language(tag), "fa", StringComparison.OrdinalIgnoreCase) || string.Equals(Language(tag), "ur", StringComparison.OrdinalIgnoreCase);
        internal static string Language(string tag) => string.IsNullOrWhiteSpace(tag) ? "" : tag.Split('-')[0];
    }
}
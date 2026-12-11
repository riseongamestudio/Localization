using System;
using System.Globalization;
using UnityEngine.Localization.SmartFormat.Extensions;

namespace RiseOn.Localization {
    internal sealed class CldrProvider : IFormatProvider {
        private readonly CultureInfo culture;
        private readonly CustomPluralRuleProvider plural;
        internal readonly string[] categories;
        internal CldrProvider(string tag) {
            categories = Categories(tag);
            culture = CultureInfo.GetCultureInfo(tag);
            plural = new CustomPluralRuleProvider((number, branches) => {
                if (number < 0 || decimal.Truncate(number) != number) throw new ArgumentOutOfRangeException(nameof(number), "Plural requires a nonnegative integer.");
                if (branches != categories.Length) throw new FormatException($"{tag} requires {string.Join(", ", categories)} plural branches; found {branches}.");
                return Array.IndexOf(categories, Category(tag, number));
            });
        }
        public object GetFormat(Type type) { return type == typeof(CustomPluralRuleProvider) ? plural : culture.GetFormat(type); }
        internal static string[] Categories(string tag) {
            return Rule(tag) switch {
                "other" => new[] { "other" },
                "ar" => new[] { "zero", "one", "two", "few", "many", "other" },
                "he" => new[] { "one", "two", "other" },
                "ru" or "pl" => new[] { "one", "few", "many", "other" },
                "fr" or "pt" or "pt-PT" or "es" or "it" => new[] { "one", "many", "other" },
                _ => new[] { "one", "other" }
            };
        }
        private static string Rule(string tag) {
            var full = LocalePolicy.Normalize(tag);
            if (full is "pt-PT") return full;
            var language = full.Split('-')[0];
            return language switch {
                "ja" or "ko" or "zh" or "th" or "id" or "ms" => "other",
                "en" or "de" or "nl" or "sv" or "da" or "no" or "fi" or "vi" or "hi" or "fr" or "pt" or "es" or "it" or "ru" or "pl" or "ar" or "he" or "tr" => language,
                _ => throw new NotSupportedException("Unsupported CLDR 49 cardinal rule: " + tag)
            };
        }
        internal static string Category(string tag, decimal n) {
            if (n < 0 || n != decimal.Truncate(n)) throw new ArgumentOutOfRangeException(nameof(n));
            var m10 = n % 10; var m100 = n % 100;
            return Rule(tag) switch {
                "other" => "other",
                "ar" => n is 0 ? "zero" : n is 1 ? "one" : n is 2 ? "two" : m100 >= 3 && m100 <= 10 ? "few" : m100 >= 11 && m100 <= 99 ? "many" : "other",
                "he" => n is 1 ? "one" : n is 2 ? "two" : "other",
                "ru" => m10 is 1 && m100 is not 11 ? "one" : m10 >= 2 && m10 <= 4 && (m100 < 12 || m100 > 14) ? "few" : m10 is 0 || m10 >= 5 || (m100 >= 11 && m100 <= 14) ? "many" : "other",
                "pl" => n is 1 ? "one" : m10 >= 2 && m10 <= 4 && (m100 < 12 || m100 > 14) ? "few" : "many",
                "fr" or "pt" => n is 0 or 1 ? "one" : n % 1000000 is 0 ? "many" : "other",
                "pt-PT" or "es" or "it" => n is 1 ? "one" : n is not 0 && n % 1000000 is 0 ? "many" : "other",
                "vi" or "hi" => n is 0 or 1 ? "one" : "other",
                _ => n is 1 ? "one" : "other"
            };
        }
    }
}
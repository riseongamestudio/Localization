using System;
using System.Globalization;
using UnityEngine.Localization.SmartFormat.Extensions;

namespace RiseOn.Localization {
    internal sealed class CldrProvider : IFormatProvider {
        private readonly string locale;
        private readonly CustomPluralRuleProvider plural;
        internal readonly string[] categories;
        internal CldrProvider(string tag) {
            categories = Categories(tag);
            locale = tag;
            plural = new CustomPluralRuleProvider((number, branches) => {
                if (number < 0 || decimal.Truncate(number) != number) throw new ArgumentOutOfRangeException(nameof(number), "Plural requires a nonnegative integer.");
                if (branches != categories.Length) throw new FormatException($"{tag} requires {string.Join(", ", categories)} plural branches; found {branches}.");
                return Array.IndexOf(categories, Category(tag, number));
            });
        }
        public object GetFormat(Type type) { return type == typeof(CustomPluralRuleProvider) ? plural : CultureInfo.GetCultureInfo(locale).GetFormat(type); }
        internal static string[] Categories(string tag) => CldrRules.Categories(CldrRules.Rule(tag));
        internal static string Category(string tag, decimal n) {
            if (n < 0 || n != decimal.Truncate(n)) throw new ArgumentOutOfRangeException(nameof(n));
            return CldrRules.Category(CldrRules.Rule(tag), n);
        }
    }
}
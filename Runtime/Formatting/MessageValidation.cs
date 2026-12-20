using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine.Localization.SmartFormat;
using UnityEngine.Localization.SmartFormat.Core.Parsing;
using UnityEngine.Localization.SmartFormat.Core.Settings;

namespace RiseOn.Localization {
    internal static class MessageValidation {
        internal static SmartFormatter CreateFormatter() {
            var formatter = Smart.CreateDefaultSmartFormat();
            formatter.Settings.ParseErrorAction = ErrorAction.ThrowError;
            formatter.Settings.FormatErrorAction = ErrorAction.ThrowError;
            return formatter;
        }
        internal static Format Parse(string value) { var formatter = CreateFormatter(); return formatter.Parser.ParseFormat(value, formatter.GetNotEmptyFormatterExtensionNames()); }
        internal static void ValidateArguments(KeyDefinition key, IDictionary<string, object> values) {
            if (key.args.Count != values.Count) throw new ArgumentException("The supplied argument names do not match the schema for " + key.path);
            foreach (var arg in key.args) {
                if (!values.TryGetValue(arg.name, out var value) || value == null) throw new ArgumentException("Missing argument: " + arg.name);
                var valid = arg.kind switch {
                    ArgumentKind.String => value is string,
                    ArgumentKind.Integer => value is long or int,
                    ArgumentKind.Count => value is long number && number >= 0 || value is int integer && integer >= 0,
                    ArgumentKind.Decimal => value is decimal,
                    _ => false
                };
                if (!valid) throw new ArgumentException("Invalid argument type or range: " + arg.name);
            }
        }
        internal static Dictionary<string, object> Samples(KeyDefinition key, long count = 2) {
            return key.args.ToDictionary(a => a.name, a => a.kind switch {
                ArgumentKind.String => (object)(a.sample ?? ""),
                ArgumentKind.Count => count,
                ArgumentKind.Integer => long.Parse(a.sample, CultureInfo.InvariantCulture),
                _ => decimal.Parse(a.sample, CultureInfo.InvariantCulture)
            }, StringComparer.Ordinal);
        }
        internal static void Validate(KeyDefinition key, string value, string locale, bool smart) {
            if (key.smart != smart || key.args.Count > 0 && !smart) throw new FormatException("The table Smart flag must match the key schema.");
            if (string.IsNullOrEmpty(value)) { if (!key.allowEmpty) throw new FormatException("Missing or empty translation."); return; }
            ValidateTags(value, key.plain);
            if (LocaleDirection.IsRightToLeft(locale) || LocaleDirection.Language(locale) is "th" || PresentationRequirements.Analyze(value, true, false) != PresentationScripts.None) ValidateShapedTags(value);
            if (!smart) { if (key.args.Count > 0) throw new FormatException("Plain text cannot have arguments."); return; }
            var formatter = CreateFormatter();
            var parsed = formatter.Parser.ParseFormat(value, formatter.GetNotEmptyFormatterExtensionNames());
            try {
                var used = new HashSet<string>(StringComparer.Ordinal);
                Walk(parsed, key, locale, used, false);
                if (key.args.Any(a => !used.Contains(a.name))) throw new FormatException("The message omits a declared argument.");
                foreach (var count in new long[] { 0, 1, 2, 3, 5, 11, 21, 22, 100, 1000000 }) {
                    var samples = Samples(key, count);
                    ValidateArguments(key, samples);
                    formatter.Format(new CldrProvider(locale), value, new object[] { samples });
                }
            } finally { parsed.ReleaseToPool(); }
        }
        private static void Walk(Format format, KeyDefinition key, string locale, ISet<string> used, bool pluralContext) {
            foreach (var placeholder in format.Items.OfType<Placeholder>()) {
                if (placeholder.Selectors.Count > 1) throw new FormatException("Object traversal and global variables are not allowed.");
                var name = placeholder.Selectors.Count is 0 ? "" : placeholder.Selectors[0].RawText;
                var argument = key.args.FirstOrDefault(a => a.name == name);
                if (name.Length > 0) {
                    if (argument == null || !string.IsNullOrEmpty(placeholder.Selectors[0].Operator)) throw new FormatException("Unknown argument or selector operator: " + name);
                    used.Add(name);
                } else if (!pluralContext) throw new FormatException("An unnamed argument is allowed only inside a plural branch.");
                if (placeholder.FormatterName is "plural") {
                    if (argument?.kind is not ArgumentKind.Count || !string.IsNullOrEmpty(placeholder.FormatterOptions)) throw new FormatException("Plural requires Count and cannot override the locale.");
                    var categories = CldrProvider.Categories(locale);
                    if (placeholder.Format == null || placeholder.Format.Split('|').Count != categories.Length) throw new FormatException("Required plural branches: " + string.Join(", ", categories));
                    var branches = placeholder.Format.Split('|');
                    for (var index = 0; index < branches.Count; index++) Walk(branches[index], key, locale, used, true);
                } else {
                    if (!string.IsNullOrEmpty(placeholder.FormatterName)) throw new FormatException("Unsupported formatter: " + placeholder.FormatterName);
                    if (!string.IsNullOrEmpty(placeholder.FormatterOptions)) throw new FormatException("Formatter options are not supported.");
                    if (placeholder.Format != null && placeholder.Format.HasNested) throw new FormatException("Nested formats require an explicit plural.");
                    if (placeholder.Format != null && placeholder.Format.Split('|').Count > 1) throw new FormatException("Implicit plural aliases are not supported; use an explicit plural formatter and Count schema.");
                }
            }
        }
        internal static void ValidateTags(string value, bool plain) {
            var stack = new Stack<string>();
            foreach (Match match in Regex.Matches(value, "<(/?)([A-Za-z][A-Za-z0-9-]*)(?:=[^<>]*| [^<>]*)?(/?)>")) {
                if (plain) throw new FormatException("Plain content cannot contain rich-text tags.");
                var tag = match.Groups[2].Value;
                if (tag is "br" or "sprite" or "space" or "page" || match.Groups[3].Value is "/") continue;
                if (match.Groups[1].Value is "/") {
                    if (stack.Count is 0 || stack.Pop() != tag) throw new FormatException("Rich-text tag nesting is invalid.");
                } else stack.Push(tag);
            }
            if (stack.Count is not 0) throw new FormatException("Rich-text tags are not closed.");
        }
        internal static void ValidateShapedTags(string value, TMP_CharacterInfo[] parsed = null) {
            // Catalog validation has no TMP instance and keeps its lexical policy.
            // At runtime, only TMP-consumed markup is subject to this restriction.
            // A one-unit source span at '<' is literal even if TMP replaced its glyph;
            // sprite/style expansions and synthetic <br> spans are still markup.
            var literalStarts = parsed == null ? null : new HashSet<int>(parsed
                .Where(c => c.elementType == TMP_TextElementType.Character && c.stringLength == 1 &&
                    c.index >= 0 && c.index < value.Length && value[c.index] == '<')
                .Select(c => c.index));
            foreach (Match match in Regex.Matches(value, "<(/?)([A-Za-z][A-Za-z0-9-]*)(?:=[^<>]*| [^<>]*)?(/?)>")) {
                if (literalStarts != null && literalStarts.Contains(match.Index)) continue;
                var tag = match.Groups[2].Value.ToLowerInvariant();
                if (tag is not ("b" or "i" or "color" or "alpha" or "size" or "sub" or "sup" or "uppercase" or "lowercase" or "allcaps" or "smallcaps" or "br" or "space" or "nobr" or "noparse" or "align" or "indent" or "line-indent" or "margin" or "margin-left" or "margin-right" or "line-height" or "cspace" or "mspace" or "voffset" or "pos" or "width" or "page"))
                    throw new FormatException("TMP <" + tag + "> cannot be preserved by shaped localization. Remove this tag from the Arabic/Hebrew/Thai translation or use separate native TMP labels.");
            }
        }
        internal static string EscapeArgument(string value) { return value?.Replace("<", "\uFF1C").Replace(">", "\uFF1E"); }
    }
}
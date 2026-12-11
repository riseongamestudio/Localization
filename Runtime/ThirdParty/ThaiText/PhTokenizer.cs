using System.Collections.Generic;
using System.Globalization;

namespace PhEngine.ThaiTextCare {
    // Adapted from Thai Text Care's dictionary longest-match tokenizer; see LICENSE.txt.
    internal sealed class PhTokenizer {
        private sealed class TrieNode {
            internal readonly Dictionary<char, TrieNode> children = new();
            internal bool end;
        }
        private readonly TrieNode root = new();
        internal PhTokenizer(IEnumerable<string> dictionary) {
            foreach (var word in dictionary) {
                var node = root;
                foreach (var character in word) {
                    if (!node.children.TryGetValue(character, out var child)) node.children.Add(character, child = new TrieNode());
                    node = child;
                }
                node.end = true;
            }
        }
        internal List<string> Tokenize(string input, bool supportRichText) {
            var tokens = new List<string>();
            for (var index = 0; index < input.Length;) {
                var start = index;
                if (supportRichText && input[index] is '<') {
                    var end = input.IndexOf('>', index + 1);
                    if (end >= 0) { tokens.Add(input.Substring(index, end - index + 1)); index = end + 1; continue; }
                }
                if (!IsThai(input[index])) {
                    // Keep complete non-Thai runs, including surrogate, ZWJ and combining sequences.
                    do { index++; } while (index < input.Length && !IsThai(input[index]) && (!supportRichText || input[index] is not '<'));
                    tokens.Add(input.Substring(start, index - start));
                    continue;
                }
                var node = root;
                var longest = 0;
                for (var cursor = index; cursor < input.Length && node.children.TryGetValue(input[cursor], out node); cursor++) {
                    if (node.end && (cursor + 1 >= input.Length || !Follows(input[cursor + 1]))) longest = cursor - index + 1;
                }
                if (longest is 0) {
                    longest = StringInfo.GetNextTextElement(input, index).Length;
                    while (index + longest < input.Length && Follows(input[index + longest])) longest++;
                }
                tokens.Add(input.Substring(index, longest)); index += longest;
            }
            return tokens;
        }
        private static bool IsThai(char value) { return value >= '\u0E01' && value <= '\u0E5B'; }
        private static bool Follows(char value) {
            var category = char.GetUnicodeCategory(value);
            return category is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark || value is '\u0E30' or '\u0E32' or '\u0E33' or '\u0E45' or '\u0E46';
        }
    }
}
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Syntax;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class ApplyContractChecks {
    // Each package owns its operation vocabulary; these checks run without Unity.
    internal static void Run(string pack, string[] labels, string releasedHistoryHash, [CallerFilePath] string caller = "") {
        var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(caller), "../.."));
        var contract = Path.Combine(root, "Runtime", pack + "Apply.cs");
        var failures = new List<string>();
        var sources = new[] { "Runtime", "Editor", "Generator~" }.SelectMany(d => Directory.GetFiles(Path.Combine(root, d), "*.cs", SearchOption.AllDirectories))
            .Where(p => !p.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(s => s is "Tests" or "bin" or "obj")).ToArray();
        Require(File.Exists(contract), "Operation contract is missing.");
        var trees = sources.ToDictionary(path => path, path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), path: path));
        var compilation = CSharpCompilation.Create("Instructions", trees.Values, new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) });
        foreach (var path in sources) {
            var values = Strings(trees[path], compilation, labels);
            var words = values.Where(v => Regex.IsMatch(v, @"\bApply\b", RegexOptions.CultureInvariant)).ToArray();
            if (path == contract) Require(words.OrderBy(v => v).SequenceEqual(labels.OrderBy(v => v)), "The contract must declare exactly the approved operation labels.");
            else if (words.Length > 0) failures.Add(path + ": use " + pack + "Apply constants instead of literal text: " + string.Join(" | ", words));
        }
        var documents = Directory.GetFiles(root, "README.md", SearchOption.AllDirectories)
            .Where(p => !p.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(s => s is "bin" or "obj" or ".git" or "tools"))
            .Append(Path.Combine(root, "CHANGELOG.md")).ToArray();
        foreach (var path in documents) {
            var text = File.ReadAllText(path);
            if (File.ReadAllBytes(path).Take(3).SequenceEqual(new byte[] { 239, 187, 191 })) failures.Add(path + ": Markdown must not have a BOM.");
            var changelog = Path.GetFileName(path) is "CHANGELOG.md";
            if (changelog) {
                var history = ReleasedHistory(text);
                using var sha = SHA256.Create();
                var actual = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(history))).Replace("-", "").ToLowerInvariant();
                Require(actual == releasedHistoryHash, "Released changelog history changed. Add changes only to Unreleased; update the frozen hash deliberately when releasing.");
            }
            var rendered = Prose(text, changelog);
            if (Unscoped(rendered, labels)) failures.Add(path + ": name the exact scoped operation in instructions containing Apply.");
        }
        // Negative controls cover decoded literals, interpolation, inactive branches, and Markdown structure.
        foreach (var code in new[] { "class C { string s = \"Apply settings.\"; }", "class C { string s = \"\\u0041pply.\"; }", "class C { string s = $\"{1}: Apply next.\"; }", "#if NEVER_DEFINED\nclass C { string s = \"Apply.\"; }\n#endif" })
            Require(Strings(code).Any(v => Regex.IsMatch(v, @"\bApply\b")), "A source regression escaped the scanner: " + code);
        Require(Strings("class C { const string s = \"Ap\" + \"ply next.\"; }").Any(v => v.Contains("Apply")), "Folded constants must be inspected semantically.");
        Require(Strings("class C { const string s = \"Ap\" + \"ply flags and tools\"; }").Any(v => v.Contains("Apply flags and tools")), "Even a correctly scoped label must come from the contract.");
        Require(!Strings("// Apply here\nclass Apply {} ").Any(), "Comments and identifiers are not user instructions.");
        Require(Unscoped(Prose("Choose **Apply** next.", false), labels), "Emphasis must not hide an unscoped operation.");
        Require(Unscoped(Prose("Choose `Apply` next.", false), labels), "Inline code must not hide an unscoped operation.");
        Require(Unscoped(Prose("Choose &#65;pply next.", false), labels), "Entities must be decoded.");
        Require(Unscoped(Prose("Choose [Apply](https://example.invalid) next.", false), labels), "Links must not hide an unscoped operation.");
        Require(!Unscoped(Prose("Choose **" + labels[0] + "** next.", false), labels), "The exact scoped label is valid.");
        Require(Unscoped(Prose("## [Unreleased]\nApply next.\n## [1.0.0]\nHistory.", true), labels), "Unreleased instructions must be checked.");
        Require(!Unscoped(Prose("## [Unreleased]\nCurrent.\n```md\n## [1.0.0]\n```\n## [1.0.0]\nApply in released history.", true), labels), "Fenced headings must not change the release boundary.");
        Require(Unscoped(Prose("[Unreleased]\n------------\nApply next.\n\n[1.0.0]\n-------\nHistory.", true), labels), "Setext headings must be understood.");
        Require(Strings("class C { string s = \"\"\"Apply next.\"\"\"; }").Any(v => v.Contains("Apply")), "Raw string literals must be decoded by Roslyn.");
        var first = CSharpSyntaxTree.ParseText("class A { internal const string Verb = \"Ap\"; }");
        var second = CSharpSyntaxTree.ParseText("class B { const string Message = A.Verb + \"ply settings.\"; }");
        var crossFile = CSharpCompilation.Create("CrossFile", new[] { first, second }, new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) });
        Require(Strings(second, crossFile).Any(v => v.Contains("Apply settings")), "Constants from another file must be resolved semantically.");
        Require(Unscoped(Prose("| Action |\n| --- |\n| **Apply** |", false), labels), "Table cells must be inspected.");
        Require(Unscoped(Prose("Choose [Apply][action].\n\n[action]: https://example.invalid", false), labels), "Reference links must be inspected.");
        Require(!Unscoped("ApplyModifiedProperties", labels), "API names are not bare operation words.");
        Require(failures.Count is 0, string.Join("\n", failures));
        Console.WriteLine("Apply contract checks passed: " + sources.Length + " sources, " + documents.Length + " documents; 20 scanner controls.");

        static string Prose(string source, bool unreleased) {
            var document = Markdown.Parse(source, new MarkdownPipelineBuilder().UsePipeTables().Build());
            var text = new StringBuilder(); var active = !unreleased; var found = false;
            foreach (var block in document) {
                if (unreleased && block is HeadingBlock heading && heading.Level is 2) {
                    var name = Markdown.ToPlainText(source.Substring(heading.Span.Start, heading.Span.Length)).Trim();
                    if (name is "[Unreleased]" or "Unreleased") { active = true; found = true; }
                    else if (found) break;
                }
                if (!active) continue;
                foreach (var leaf in block.Descendants<LeafBlock>().Prepend(block as LeafBlock).Where(b => b?.Inline != null)) text.AppendLine(Markdown.ToPlainText(source.Substring(leaf.Span.Start, leaf.Span.Length)));
            }
            if (unreleased) Require(found, "CHANGELOG needs an Unreleased heading.");
            return text.ToString();
        }

        static string ReleasedHistory(string source) {
            var headings = Markdown.Parse(source).OfType<HeadingBlock>().Where(h => h.Level is 2).ToArray();
            Require(headings.Length > 1, "CHANGELOG must contain released history.");
            return source.Substring(headings[1].Span.Start).Replace("\r\n", "\n").TrimEnd() + "\n";
        }
    }
    private static IEnumerable<string> Strings(string source) { return Strings(CSharpSyntaxTree.ParseText(source)); }
    private static IEnumerable<string> Strings(SyntaxTree tree, CSharpCompilation compilation = null, string[] labels = null) {
        var root = tree.GetRoot();
        foreach (var literal in root.DescendantNodes().OfType<LiteralExpressionSyntax>().Where(n => n.IsKind(SyntaxKind.StringLiteralExpression))) yield return literal.Token.ValueText;
        foreach (var token in root.DescendantTokens().Where(t => t.IsKind(SyntaxKind.InterpolatedStringTextToken))) yield return token.ValueText;
        compilation ??= CSharpCompilation.Create("Instructions", new[] { tree }, new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) });
        var model = compilation.GetSemanticModel(root.SyntaxTree);
        foreach (var expression in root.DescendantNodes().OfType<ExpressionSyntax>().Where(n => n is BinaryExpressionSyntax or InterpolatedStringExpressionSyntax)) {
            var value = model.GetConstantValue(expression);
            if (!value.HasValue || value.Value is not string text || !Regex.IsMatch(text, @"\bApply\b")) continue;
            var usesContract = expression.DescendantNodes().Any(n => model.GetSymbolInfo(n).Symbol is IFieldSymbol field && field.ContainingType.Name is "DebugApply" or "LocalizationApply");
            if (!usesContract || Unscoped(text, labels ?? Array.Empty<string>())) yield return text;
        }
        // Roslyn preserves disabled code as trivia. Inspect it too, independently of build symbols.
        foreach (var trivia in root.DescendantTrivia().Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia)))
            foreach (var value in Strings(trivia.ToString())) yield return value;
    }
    private static bool Unscoped(string text, string[] labels) {
        foreach (var label in labels.OrderByDescending(v => v.Length)) text = Regex.Replace(text, @"\b" + Regex.Escape(label) + @"\b", "", RegexOptions.CultureInvariant);
        return Regex.IsMatch(text, @"\bApply\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
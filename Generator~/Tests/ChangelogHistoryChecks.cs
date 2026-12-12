using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Syntax;

internal static class ChangelogHistoryChecks {
    private static readonly UTF8Encoding utf8 = new UTF8Encoding(false, true);
    private const string Version = @"[0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?";

    internal static void Run(string root) {
        Check(root, Console.Out, "3a6fa19e3f66f6f3d8bb9fc5e4d6b03b75143bb3");
        Fixtures();

        static void Fixtures() {
            var root = Path.Combine(Path.GetTempPath(), "riseon-changelog-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try {
                Git(root, "init", "--quiet");
                Git(root, "config", "core.autocrlf", "false");
                using var unborn = new StringWriter();
                Check(root, unborn);
                Require(unborn.ToString().Contains("skipped: no reachable release tag"), "An empty repository must report the skipped check.");
                var path = Path.Combine(root, "CHANGELOG.md");
                const string original = "# Changelog\n\n## [Unreleased]\n\n- Pending.\n\n## [1.0.0] - 2026-01-01\n\n- Published café.\n\n## [0.9.0] - 2025-12-01\n\n- Older.\n";
                File.WriteAllText(path, original, utf8);
                Commit(root);
                using var skipped = new StringWriter();
                Check(root, skipped);
                Require(skipped.ToString().Contains("skipped: no reachable release tag"), "A repository without tags must report the skipped check.");
                Git(root, "tag", "maintenance");
                using var nonRelease = new StringWriter();
                Check(root, nonRelease);
                Require(nonRelease.ToString().Contains("skipped:"), "Non-release tags must not select a baseline.");
                Git(root, "tag", "v1.0.0");
                Check(root, TextWriter.Null);
                Reject(root, path, original.Replace("Published café.", "Published edited."), "changed");
                Reject(root, path, original.Substring(0, original.IndexOf("## [0.9.0]", StringComparison.Ordinal)), "removed or renamed");
                Reject(root, path, original.Replace("[0.9.0]", "[0.8.0]"), "removed or renamed");
                Reject(root, path, original.Replace("- Older.\n", "- Older.\r\n"), "changed");
                Reject(root, path, original.TrimEnd(), "changed");
                Reject(root, path, original + "\n## [1.0.0]\n\n- Duplicate.\n", "Duplicate");
                const string unreleased = "## [Unreleased]\n\n- Pending.\n";
                var promoted = original.Replace(unreleased, "## [Unreleased]\n\n## [1.1.0] - 2026-02-01\n\n- Pending.\n");
                File.WriteAllText(path, promoted, utf8);
                Check(root, TextWriter.Null);
                Commit(root);
                Git(root, "tag", "v1.1.0");
                Check(root, TextWriter.Null);
                Reject(root, path, promoted.Replace("- Pending.", "- Edited after release."), "changed");
                // CommonMark fences and setext headings use the same section parser.
                var fenced = original.Replace("- Pending.", "```md\n## [0.9.0]\n```");
                File.WriteAllText(path, fenced, utf8);
                var entries = Sections(utf8.GetBytes(fenced));
                Require(entries.Count is 2, "Fenced headings must not become version sections.");
                var setext = original.Replace("## [0.9.0] - 2025-12-01", "[0.9.0] - 2025-12-01\n--------------------");
                Require(Sections(utf8.GetBytes(setext)).Count is 2, "Setext version headings must be preserved.");
                var linked = "## [1.0.0](https://example.invalid/release)\n\n- Published.\n";
                Require(Sections(utf8.GetBytes(linked)).ContainsKey("1.0.0"), "Linked version headings must be preserved.");
                var translated = promoted.Replace("Published café.", "Published in English.");
                File.WriteAllText(path, translated, utf8); Commit(root);
                var english = utf8.GetString(Git(root, "rev-parse", "HEAD")).Trim();
                Check(root, TextWriter.Null, english);
                Reject(root, path, translated.Replace("Published in English.", "Changed after translation."), "changed", english);
                Reject(root, path, translated.Replace("[0.9.0]", "[0.8.0]"), "removed or renamed", english);
                Reject(root, path, translated.Replace("- Older.\n", "- Older.\r\n"), "changed", english);
                // A subsequent release uses its own published bytes, not the older translation.
                var nextRelease = translated.Replace("## [Unreleased]\n\n", "## [Unreleased]\n\n## [1.2.0] - 2026-03-01\n\n- Next release.\n\n");
                File.WriteAllText(path, nextRelease, utf8); Commit(root); Git(root, "tag", "v1.2.0");
                Check(root, TextWriter.Null, english);
                Reject(root, path, nextRelease.Replace("Published in English.", "Edited new release."), "changed", english);
                Console.WriteLine("Released changelog fixtures passed: 22 controls (bytes, promotion, tags, Markdown, reviewed translation, subsequent release).");
            }
            finally {
                foreach (var file in Directory.GetFiles(root, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
                Directory.Delete(root, true);
            }

            static void Reject(string root, string path, string text, string expected, string english = null) {
                File.WriteAllText(path, text, utf8);
                try { Check(root, TextWriter.Null, english); }
                catch (InvalidOperationException error) when (error.Message.Contains(expected)) { return; }
                throw new InvalidOperationException("A changelog regression escaped the check: " + expected);
            }

            static void Commit(string root) {
                Git(root, "add", "CHANGELOG.md");
                Git(root, "-c", "user.name=Changelog fixture", "-c", "user.email=fixture@example.invalid", "commit", "--quiet", "-m", "Fixture changelog");
            }
        }
    }

    private static void Check(string root, TextWriter output, string englishBaseline = null) {
        var tags = utf8.GetString(Git(root, "tag", "--list", "--sort=-version:refname"))
            .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        tags = tags.Where(t => Regex.IsMatch(t, "^v" + Version + "$", RegexOptions.CultureInvariant)).ToArray();
        if (tags.Length > 0) {
            var reachable = utf8.GetString(Git(root, "tag", "--merged", "HEAD"))
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            tags = tags.Where(reachable.Contains).ToArray();
        }
        var tag = tags.FirstOrDefault();
        if (tag == null) {
            output.WriteLine("Released changelog history skipped: no reachable release tag (v<SemVer>). Fetch full history and tags in CI.");
            return;
        }
        // Match Git's checkout conversion, then preserve every section byte.
        var released = Sections(Git(root, "cat-file", "--filters", tag + ":CHANGELOG.md"));
        var current = Sections(File.ReadAllBytes(Path.Combine(root, "CHANGELOG.md")));
        Dictionary<string, byte[]> translated = null;
        if (englishBaseline != null) {
            // The owner mandated English prose. Its reviewed commit is an immutable
            // baseline only for releases that precede that conversion.
            var releaseCommit = utf8.GetString(Git(root, "rev-parse", tag + "^{commit}")).Trim();
            var ancestor = utf8.GetString(Git(root, "merge-base", releaseCommit, englishBaseline)).Trim();
            Require(utf8.GetString(Git(root, "merge-base", englishBaseline, "HEAD")).Trim() == englishBaseline, "The reviewed English history baseline must be an ancestor of HEAD.");
            if (ancestor == releaseCommit) translated = Sections(Git(root, "cat-file", "--filters", englishBaseline + ":CHANGELOG.md"));
        }
        Require(released.Count > 0, "Release tag " + tag + " has no version sections in CHANGELOG.md.");
        foreach (var entry in released) {
            Require(current.TryGetValue(entry.Key, out var bytes), "Released changelog section " + entry.Key + " from " + tag + " was removed or renamed.");
            var expected = entry.Value;
            if (translated != null) Require(translated.TryGetValue(entry.Key, out expected), "Reviewed English history removed or renamed " + entry.Key + ".");
            Require(expected.SequenceEqual(bytes), "Released changelog section " + entry.Key + " from " + tag + " changed. Keep published sections byte-for-byte; add changes to Unreleased or a new version.");
        }
        output.WriteLine("Released changelog history passed: " + released.Count + " version sections match " + (translated != null ? "reviewed English commit " + englishBaseline : tag) + " byte-for-byte.");
    }

    private static Dictionary<string, byte[]> Sections(byte[] bytes) {
        var source = utf8.GetString(bytes);
        var headings = Markdown.Parse(source).OfType<HeadingBlock>().Where(h => h.Level is 2).ToArray();
        var sections = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        for (var i = 0; i < headings.Length; i++) {
            var heading = headings[i];
            var name = Markdown.ToPlainText(source.Substring(heading.Span.Start, heading.Span.Length)).Trim();
            var match = Regex.Match(name, @"^(?:\[(?<version>" + Version + @")\]|(?<version>" + Version + @"))(?:\s|$)", RegexOptions.CultureInvariant);
            if (!match.Success) continue;
            var version = match.Groups["version"].Value;
            Require(!sections.ContainsKey(version), "Duplicate changelog version section: " + version + ".");
            var start = utf8.GetByteCount(source.Substring(0, heading.Span.Start));
            var end = i + 1 < headings.Length ? utf8.GetByteCount(source.Substring(0, headings[i + 1].Span.Start)) : bytes.Length;
            sections.Add(version, bytes.Skip(start).Take(end - start).ToArray());
        }
        return sections;
    }

    private static byte[] Git(string root, params string[] args) {
        var start = new ProcessStartInfo("git") {
            WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        start.Environment["GCM_INTERACTIVE"] = "Never";
        start.Environment["GIT_ASKPASS"] = "";
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = Process.Start(start);
        var error = process.StandardError.ReadToEndAsync();
        using var output = new MemoryStream();
        process.StandardOutput.BaseStream.CopyTo(output);
        process.WaitForExit();
        var message = error.GetAwaiter().GetResult();
        Require(process.ExitCode is 0, "git " + string.Join(" ", args) + " failed: " + message);
        return output.ToArray();
    }

    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
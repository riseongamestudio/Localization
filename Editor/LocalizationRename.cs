using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RiseOn.Utils.Editor;

namespace RiseOn.Localization.Editor {
    internal static class LocalizationRename {
        internal sealed class Preview {
            internal string revision;
            internal readonly List<CodeRename.Plan> plans = new();
            internal Dictionary<string, string> sourceHashes;
            internal string[] Paths => plans.SelectMany(p => p.Paths).Distinct().ToArray();
        }
        internal static Preview Create(LocalizationSettings settings) {
            var preview = new Preview { revision = AuthoringSchema.Encode(settings) };
            foreach (var change in Changes(settings)) {
                var type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(change.Type)).FirstOrDefault(t => t != null);
                if (type == null) throw new InvalidOperationException("The previous generated type is unavailable: " + change.Type + ". Restore compilation before renaming.");
                var plan = CodeRename.Preview(type, new[] { (change.From, change.To) });
                if (change.Deleted && plan.Paths.Count > 0) throw new InvalidOperationException("Cannot delete a key/language still used by code:\n" + string.Join("\n", plan.Paths));
                if (!change.Deleted) preview.plans.Add(plan);
            }
            preview.sourceHashes = preview.Paths.ToDictionary(path => path, path => LocalizationAuthoring.Hash(Convert.ToBase64String(File.ReadAllBytes(path))), StringComparer.OrdinalIgnoreCase);
            return preview;
        }
        internal static IReadOnlyList<string> Refactor(LocalizationSettings settings, Preview preview) {
            if (preview == null || preview.revision != AuthoringSchema.Encode(settings)) throw new InvalidOperationException("Rename preview is stale. Preview again.");
            foreach (var pair in preview.sourceHashes) if (!File.Exists(pair.Key) || pair.Value != LocalizationAuthoring.Hash(Convert.ToBase64String(File.ReadAllBytes(pair.Key)))) throw new InvalidOperationException("Rename source preview is stale: " + pair.Key);
            // Plans can overlap files. Re-preview each semantic rename after the preceding write.
            var reviewed = new HashSet<string>(preview.Paths, StringComparer.OrdinalIgnoreCase);
            var written = new List<string>();
            foreach (var change in Changes(settings)) {
                if (change.Deleted) continue;
                var type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(change.Type)).First(t => t != null);
                var plan = CodeRename.Preview(type, new[] { (change.From, change.To) });
                if (plan.Paths.Any(p => !reviewed.Contains(p))) throw new InvalidOperationException("The current rename would write an unreviewed file. Preview again.");
                written.AddRange(CodeRename.Apply(plan));
            }
            return written.Distinct().ToArray();
        }
        internal static void Validate(LocalizationSettings settings) {
            var preview = Create(settings);
            if (preview.Paths.Length > 0) throw new InvalidOperationException("Refactor callers before " + LocalizationApply.Label + ":\n" + string.Join("\n", preview.Paths));
            var old = Rows(settings.appliedSchema);
            var current = Rows(AuthoringSchema.Encode(settings));
            var deleted = old.Where(r => r[0] is "T" or "A" || r[0] is "L" && r[4] is "1").Where(r => !current.Any(c => c[0] == r[0] && c[1] == r[1] && (c[0] is not "L" || c[4] is "1"))).ToArray();
            if (deleted.Length is 0) return;
            var usages = LocalizationReferences.Find(deleted.Select(row => row[1]).ToArray());
            if (usages.Count > 0) throw new InvalidOperationException("Deleted identity is still serialized in:\n" + string.Join("\n", usages));
        }
        private static IEnumerable<(string Type, string From, string To, bool Deleted)> Changes(LocalizationSettings settings) {
            var old = Rows(settings.appliedSchema);
            if (old.Length is 0) yield break;
            var ns = old.Single(r => r[0] is "N")[1];
            if (ns != settings.generatedNamespace) throw new InvalidOperationException("Namespace migration needs a namespace/type semantic rename in Utils. Restore the previous namespace before " + LocalizationApply.Label + ".");
            var current = Rows(AuthoringSchema.Encode(settings));
            foreach (var row in old.Where(r => r[0] is "T" or "A" or "L")) {
                if (row[0] is "L" && row[4] is not "1") continue;
                var target = current.FirstOrDefault(r => r[0] == row[0] && r[1] == row[1]);
                if (target != null && target[0] is "L" && target[4] is not "1") target = null;
                if (target == null && row[0] is "T" && old.Any(argument => argument[0] is "R" && argument[1] == row[1])) throw new InvalidOperationException("Deleting a typed key with an args type requires semantic type-usage support in Utils. Restore its declaration until its callers can be certified.");
                var root = row[0] switch { "T" => "TextKeys", "A" => "AssetKeys", _ => "Languages" };
                var path = row[row[0] is "L" ? 2 : 3];
                var next = target == null ? "Deleted" + row[1] : target[target[0] is "L" ? 2 : 3];
                if (path == next) continue;
                var parts = path.Split('/'); var nextParts = next.Split('/');
                if (target != null && string.Join("/", parts.Take(parts.Length - 1)) != string.Join("/", nextParts.Take(nextParts.Length - 1))) throw new InvalidOperationException(path + ": Utils CodeRename currently cannot move a member between containing types. Restore the path; the required Utils enhancement is documented in RESULT.md.");
                if (row[0] is "T" && old.Any(a => a[0] is "R" && a[1] == row[1]) && target != null) throw new InvalidOperationException(path + ": renaming the generated args type requires type/constructor-parameter support in Utils CodeRename. No alias or text replacement is emitted.");
                yield return (ns + "." + root + (parts.Length is 1 ? "" : "+" + string.Join("+", parts.Take(parts.Length - 1))), parts.Last(), nextParts.Last(), target == null);
            }
            foreach (var row in old.Where(r => r[0] is "R")) {
                var target = current.FirstOrDefault(r => r[0] is "R" && r[1] == row[1] && r[2] == row[2]);
                if (target == null && current.Any(r => r[0] is "T" && r[1] == row[1])) throw new InvalidOperationException("Removing an argument requires a schema usage migration; existing typed args callers must be updated before " + LocalizationApply.Label + ".");
                if (target != null && target[3] != row[3]) throw new InvalidOperationException("Argument rename requires constructor/named-argument support in Utils CodeRename; this operation is blocked before writes.");
            }
        }
        private static string[][] Rows(string schema) { return (schema ?? "").Split('\n').Where(l => l.Length > 0).Select(l => l.Split('|')).ToArray(); }
    }
}
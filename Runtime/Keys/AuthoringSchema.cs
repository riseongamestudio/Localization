using System;
using System.Linq;
using System.Text;

namespace RiseOn.Localization {
    internal static class AuthoringSchema {
        internal static string Encode(LocalizationSettings settings) {
            var text = new StringBuilder("V|1\nP|1\nN|" + settings.generatedNamespace + "|Assembly-CSharp\nS|" + settings.source + "\nC|" + settings.stringCollection + "|" + settings.assetCollection + "\n");
            foreach (var language in settings.languages.OrderBy(l => l.id, StringComparer.Ordinal)) text.AppendLine(string.Join("|", "L", language.id, language.symbol, language.tag, language.enabled ? "1" : "0", EncodeText(language.nativeName)));
            foreach (var key in settings.keys.OrderBy(k => k.id, StringComparer.Ordinal)) {
                text.AppendLine(string.Join("|", "T", key.id, key.entry, key.path, key.smart ? "1" : "0", key.allowEmpty ? "1" : "0", key.plain ? "1" : "0", EncodeText(key.context)));
                foreach (var arg in key.args.OrderBy(a => a.id, StringComparer.Ordinal)) text.AppendLine(string.Join("|", "R", key.id, arg.id, arg.name, (int)arg.kind, EncodeText(arg.sample)));
            }
            foreach (var key in settings.assets.OrderBy(k => k.id, StringComparer.Ordinal)) text.AppendLine(string.Join("|", "A", key.id, key.entry, key.path, (int)key.kind));
            foreach (var entry in settings.entries.OrderBy(e => e.guid, StringComparer.Ordinal)) text.AppendLine("E|" + entry.guid + "|" + EncodeText(entry.address));
            if (settings.presentationScripts != PresentationScripts.None || settings.presentationFonts.Count > 0) text.AppendLine("U|" + (int)settings.presentationScripts + "|" + string.Join(",", settings.presentationFonts.Select(row => row.identity ?? "").OrderBy(value => value, StringComparer.Ordinal)));
            return text.ToString().Replace("\r\n", "\n");
        }
        private static string EncodeText(string value) { return Convert.ToBase64String(Encoding.UTF8.GetBytes(value ?? "")); }
    }
}
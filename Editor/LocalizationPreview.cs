using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Localization.Pseudo;
using UnityEngine.Localization.Tables;

namespace RiseOn.Localization.Editor {
    internal static class LocalizationPreview {
        internal static string Resolve(LocalizationSettings settings, string identity, string locale, IDictionary<string, object> arguments, bool pseudo) {
            var key = settings.keys.FirstOrDefault(key => key.id == identity) ?? throw new InvalidOperationException("Choose a preview key.");
            if (!settings.languages.Any(language => language.enabled && language.tag == locale)) throw new InvalidOperationException("Choose an enabled preview language.");
            var entry = (LocalizationAuthoring.Texts(settings)?.GetTable(locale) as StringTable)?.GetEntry(key.entry) ?? throw new InvalidOperationException("Missing preview translation.");
            MessageValidation.Validate(key, entry.LocalizedValue, locale, entry.IsSmart);
            MessageValidation.ValidateArguments(key, arguments);
            var value = entry.IsSmart ? MessageValidation.CreateFormatter().Format(new CldrProvider(locale), entry.LocalizedValue, new object[] { arguments }) : entry.LocalizedValue;
            if (!pseudo) return value;
            var preview = PseudoLocale.CreatePseudoLocale();
            try { return preview.GetPseudoString(value); }
            finally { UnityEngine.Object.DestroyImmediate(preview); }
        }
    }
}
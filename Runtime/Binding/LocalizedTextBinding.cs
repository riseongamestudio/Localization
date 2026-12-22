using System;
using System.Collections.Generic;
using System.Linq;
using RiseOn.Core;
using UnityEngine;

namespace RiseOn.Localization {
    [Serializable] internal sealed class InspectorArgument {
        [SerializeField] internal string name;
        [SerializeField] internal ArgumentKind kind;
        [SerializeField] internal string text;
        [SerializeField] internal long integer;
        [SerializeField] internal string number;
        internal static Dictionary<string, object> Values(IEnumerable<InspectorArgument> arguments) {
            return arguments.ToDictionary(a => a.name, a => a.kind switch {
                ArgumentKind.String => (object)a.text,
                ArgumentKind.Integer or ArgumentKind.Count => a.integer,
                _ => decimal.Parse(a.number, System.Globalization.CultureInfo.InvariantCulture)
            }, StringComparer.Ordinal);
        }
    }
    public abstract class LocalizedTextBinding : MonoBehaviour {
        [SerializeField] protected internal TextKey key;
        [SerializeField] internal List<InspectorArgument> arguments = new();
        private Dictionary<string, object> boundArguments;
        public Result<LocaleCode> LastFailure { get; private set; }
        // Derived bindings can present preformatted text without first resolving a key.
        protected string ResolvedLocale => LocalizationSdk.Snapshot.Locale;
        public virtual void Bind(TextKey textKey) { key = textKey; boundArguments = new(); Refresh(); }
        public virtual void Bind<TArgs>(TextKey<TArgs> textKey, TArgs args) where TArgs : struct, ILocalizationArgs {
            var values = new Dictionary<string, object>(StringComparer.Ordinal);
            args.Write(values);
            key = textKey.Key; boundArguments = values; Refresh();
        }
        protected virtual void OnEnable() { Refresh(); LocalizationSdk.Changed += OnLocalizationChanged; }
        protected virtual void OnDisable() { LocalizationSdk.Changed -= OnLocalizationChanged; Clear(); }
        protected virtual void OnDestroy() { LocalizationSdk.Changed -= OnLocalizationChanged; Clear(); }
        private void OnLocalizationChanged(LocalizationSnapshot state) => Refresh();
        protected abstract void Present(string value);
        protected abstract void Clear();
        internal void SetupTarget() { SetupEditor(); }
        protected abstract void SetupEditor();
        protected virtual void Refresh() {
            if (!isActiveAndEnabled) return;
            if (LocalizationSdk.Snapshot.Status is not LocalizationStatus.Ready) { Clear(); return; }
            try {
                var values = boundArguments != null ? new Dictionary<string, object>(boundArguments, StringComparer.Ordinal) : InspectorArgument.Values(arguments);
                foreach (var name in values.Keys.ToArray()) if (values[name] is string text) values[name] = MessageValidation.EscapeArgument(text);
                var result = LocalizationSdk.Resolve(key, values);
                if (!result.IsSuccess) { Fail(result.Failure); return; }
                Present(Preview(result.Value)); LastFailure = null;
            } catch (Exception error) { Fail(LocalizationSdk.Error(LocaleCode.InvalidState, "Binding", error, key.ToString())); }
        }
        private void Fail(Result<LocaleCode> error) { Clear(); LastFailure = error; LocalizationSdk.Report(error); }
        internal static string Preview(string value) {
#if UNITY_EDITOR || DEBUG_TOOLS
            if (preview != null) return preview(value);
#endif
            return value;
        }
#if UNITY_EDITOR || DEBUG_TOOLS
        internal static Func<string, string> preview;
        internal static void RefreshPreview() {
            foreach (var binding in FindObjectsByType<LocalizedTextBinding>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) binding.Refresh();
        }
#endif
    }
}
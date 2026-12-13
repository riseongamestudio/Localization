namespace RiseOn.Localization.Tests {
    // A consumer can present an already formatted literal without first resolving a catalog key.
    internal sealed class LiteralLocaleProbe : LocalizedTmpText {
        private string literal;
        internal string PresentedLocale { get; private set; }
        internal void SetLiteral(string value) { literal = value; Refresh(); }
        internal void SetKey(TextKey value) { literal = null; Bind(value); }
        protected override void Refresh() {
            if (!isActiveAndEnabled) return;
            if (literal == null) { base.Refresh(); return; }
            if (LocalizationSdk.Snapshot.Status == LocalizationStatus.Ready) Present(literal);
            else Clear();
        }
        protected override void Present(string value) {
            base.Present(value);
            PresentedLocale = ResolvedLocale;
        }
    }
}
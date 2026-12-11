using TMPro;
using UnityEngine;

namespace RiseOn.Localization {
    [DisallowMultipleComponent]
    public class LocalizedTmpText : LocalizedTextBinding {
        [SerializeField] protected internal TMP_Text target;
        [SerializeField] protected internal AssetKey<TMP_FontAsset> font;
        private TMP_FontAsset originalFont;
        private Material originalMaterial;
        private bool originalRightToLeft;
        private string logicalDisplay;
        private AssetLease<TMP_FontAsset> lease;
        protected virtual void Reset() { SetupEditor(); }
        [ContextMenu("Setup Target")]
        protected override void SetupEditor() { target = GetComponent<TMP_Text>(); }
        protected override void OnEnable() {
            if (target != null) { originalFont = target.font; originalMaterial = target.fontSharedMaterial; originalRightToLeft = target.isRightToLeftText; }
            if (target != null) target.OnPreRenderText += Reorder;
            base.OnEnable();
        }
        protected override void OnDisable() { if (target != null) target.OnPreRenderText -= Reorder; base.OnDisable(); }
        private void Reorder(TMP_TextInfo info) { if (target.isRightToLeftText && logicalDisplay != null) TmpBidi.Apply(info, logicalDisplay); }
        protected override void Present(string value) {
            if (target == null) throw new System.InvalidOperationException("Assign a TMP text target.");
            if (!string.IsNullOrEmpty(font.id)) {
                var acquired = LocalizationSdk.Acquire<TMP_FontAsset>(font.id);
                var previous = lease;
                target.font = acquired.Value;
                target.fontSharedMaterial = acquired.Value.material;
                lease = acquired;
                previous?.Dispose();
            }
            var display = TextProcessing.Present(value, LocalizationSdk.Snapshot.Locale, out var rightToLeft, out _);
            // Keep logical order through wrapping; reorder each generated line before rendering.
            target.isRightToLeftText = rightToLeft;
            logicalDisplay = display;
            target.text = rightToLeft ? TmpBidi.Mirror(display) : display;
        }
        protected override void Clear() {
            if (target != null) { target.text = ""; target.isRightToLeftText = originalRightToLeft; if (lease != null) { target.font = originalFont; target.fontSharedMaterial = originalMaterial; } }
            lease?.Dispose(); lease = null;
        }
    }
}
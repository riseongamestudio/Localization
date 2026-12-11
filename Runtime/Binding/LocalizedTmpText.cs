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
        private bool rightToLeft;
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
        private void Reorder(TMP_TextInfo info) { if (rightToLeft && logicalDisplay != null) TmpBidi.Apply(info, logicalDisplay); }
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
            var display = TextProcessing.Present(value, LocalizationSdk.Snapshot.Locale, out rightToLeft, out _);
            logicalDisplay = display;
            TmpBidi.SetText(target, display, rightToLeft);
        }
        protected override void Clear() {
            rightToLeft = false; logicalDisplay = null;
            if (target != null) { target.text = ""; target.isRightToLeftText = originalRightToLeft; if (lease != null) { target.font = originalFont; target.fontSharedMaterial = originalMaterial; } }
            lease?.Dispose(); lease = null;
        }
    }
}
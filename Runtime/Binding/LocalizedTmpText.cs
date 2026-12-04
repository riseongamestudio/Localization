using TMPro;
using UnityEngine;

namespace RiseOn.Localization {
    [DisallowMultipleComponent]
    public class LocalizedTmpText : LocalizedTextBinding {
        [SerializeField] protected internal TMP_Text target;
        [SerializeField] protected internal AssetKey<TMP_FontAsset> font;
        private TMP_FontAsset originalFont;
        private Material originalMaterial;
        private AssetLease<TMP_FontAsset> lease;
        protected virtual void Reset() { SetupEditor(); }
        [ContextMenu("Setup Target")]
        protected override void SetupEditor() { target = GetComponent<TMP_Text>(); }
        protected override void OnEnable() {
            if (target != null) { originalFont = target.font; originalMaterial = target.fontSharedMaterial; }
            base.OnEnable();
        }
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
            target.text = value;
        }
        protected override void Clear() {
            if (target != null) { target.text = ""; if (lease != null) { target.font = originalFont; target.fontSharedMaterial = originalMaterial; } }
            lease?.Dispose(); lease = null;
        }
    }
}
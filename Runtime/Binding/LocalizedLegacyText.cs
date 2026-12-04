using UnityEngine;
using UnityEngine.UI;

namespace RiseOn.Localization {
    [DisallowMultipleComponent]
    public class LocalizedLegacyText : LocalizedTextBinding {
        [SerializeField] protected internal Text target;
        [SerializeField] protected internal AssetKey<Font> font;
        private Font originalFont;
        private AssetLease<Font> lease;
        protected virtual void Reset() { SetupEditor(); }
        [ContextMenu("Setup Target")]
        protected override void SetupEditor() { target = GetComponent<Text>(); }
        protected override void OnEnable() { if (target != null) originalFont = target.font; base.OnEnable(); }
        protected override void Present(string value) {
            if (target == null) throw new System.InvalidOperationException("Assign a legacy text target.");
            if (!string.IsNullOrEmpty(font.id)) {
                var acquired = LocalizationSdk.Acquire<Font>(font.id);
                var previous = lease;
                target.font = acquired.Value; lease = acquired; previous?.Dispose();
            }
            target.text = value;
        }
        protected override void Clear() {
            if (target != null) { target.text = ""; if (lease != null) target.font = originalFont; }
            lease?.Dispose(); lease = null;
        }
    }
}
using System.Collections.Generic;
using UnityEngine.TextCore;
using TMPro;
using UnityEngine;

namespace RiseOn.Localization {
    [DisallowMultipleComponent]
    public class LocalizedTmpText : LocalizedTextBinding {
        [SerializeField] protected internal TMP_Text target;
        [SerializeField] protected internal AssetKey<TMP_FontAsset> font;
        private TMP_FontAsset originalFont;
        private Material originalMaterial, mappedMaterial;
        private bool originalRightToLeft;
        private List<OTL_FeatureTag> originalFeatures;
        private AssetLease<TMP_FontAsset> lease;
        private ShapedTmp shaping;
        protected virtual void Reset() { SetupEditor(); }
        [ContextMenu("Setup Target")]
        protected override void SetupEditor() { target = GetComponent<TMP_Text>(); }
        protected override void OnEnable() {
            if (target != null) { originalFont = target.font; originalMaterial = target.fontSharedMaterial; originalRightToLeft = target.isRightToLeftText; originalFeatures = new List<OTL_FeatureTag>(target.fontFeatures); }
            base.OnEnable();
        }
        protected override void Present(string value) {
            if (target == null) throw new System.InvalidOperationException("Assign a TMP text target.");
            if (!string.IsNullOrEmpty(font.id)) {
                var acquired = LocalizationSdk.Acquire<TMP_FontAsset>(font.id);
                if (lease != null && acquired.Value == lease.Value) acquired.Dispose();
                else {
                    shaping?.Dispose(); shaping = null;
                    var previous = lease;
                    target.font = acquired.Value;
                    var nextMaterial = TmpMaterials.Derive(originalMaterial != null ? originalMaterial : acquired.Value.material, acquired.Value.material);
                    target.fontSharedMaterial = nextMaterial;
                    if (mappedMaterial != null) DestroyImmediate(mappedMaterial);
                    mappedMaterial = nextMaterial;
                    lease = acquired;
                    previous?.Dispose();
                }
            }
            var display = TextProcessing.Present(value, LocalizationSdk.Snapshot.Locale, out var rightToLeft, out _);
            if (rightToLeft || LocaleDirection.Language(LocalizationSdk.Snapshot.Locale) is "th") {
                shaping ??= new ShapedTmp(target); shaping.SetText(display, rightToLeft);
            } else { shaping?.Dispose(); shaping = null; TmpBidi.SetText(target, display, false); }
        }
        protected override void Clear() {
            shaping?.Dispose(); shaping = null;
            if (target != null) { target.text = ""; target.isRightToLeftText = originalRightToLeft; if (originalFeatures != null) target.fontFeatures = new List<OTL_FeatureTag>(originalFeatures); if (lease != null) { target.font = originalFont; target.fontSharedMaterial = originalMaterial; } }
            if (mappedMaterial != null) { DestroyImmediate(mappedMaterial); mappedMaterial = null; }
            lease?.Dispose(); lease = null;
        }
    }
}
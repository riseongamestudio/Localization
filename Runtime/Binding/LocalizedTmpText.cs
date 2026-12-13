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
        private TmpTextPresentation presentation;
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
                var presentationFont = acquired.PresentationValue;
                if (lease != null && acquired.Value == lease.Value && presentationFont == lease.PresentationValue) acquired.Dispose();
                else {
                    presentation?.Dispose(); presentation = null;
                    var previous = lease;
                    target.font = presentationFont;
                    var nextMaterial = TmpMaterials.Derive(originalMaterial != null ? originalMaterial : presentationFont.material, presentationFont.material);
                    target.fontSharedMaterial = nextMaterial;
                    if (mappedMaterial != null) DestroyImmediate(mappedMaterial);
                    mappedMaterial = nextMaterial;
                    lease = acquired;
                    previous?.Dispose();
                }
            }
            presentation ??= LocalizationSdk.CreateTmpPresentation(target);
            presentation.SetText(value, TextPresentationOptions.ForLocale(ResolvedLocale, target.richText));
        }
        protected override void Clear() {
            presentation?.Dispose(); presentation = null;
            if (target != null) { target.text = ""; target.isRightToLeftText = originalRightToLeft; if (originalFeatures != null) target.fontFeatures = new List<OTL_FeatureTag>(originalFeatures); if (lease != null) { target.font = originalFont; target.fontSharedMaterial = originalMaterial; } }
            if (mappedMaterial != null) { DestroyImmediate(mappedMaterial); mappedMaterial = null; }
            lease?.Dispose(); lease = null;
        }
    }
}
using System;
using RiseOn.Core;
using UnityEngine;
using UnityEngine.UI;

namespace RiseOn.Localization {
    [DisallowMultipleComponent]
    public class LocalizedImage : MonoBehaviour {
        [SerializeField] protected internal Image target;
        [SerializeField] protected internal AssetKey<Sprite> key;
        private Sprite original;
        private AssetLease<Sprite> lease;
        public Result<LocaleCode> LastFailure { get; private set; }
        public virtual void Bind(AssetKey<Sprite> assetKey) { key = assetKey; Refresh(); }
        protected virtual void Reset() { SetupEditor(); }
        [ContextMenu("Setup Target")]
        protected virtual void SetupEditor() { target = GetComponent<Image>(); }
        protected virtual void OnEnable() { if (target != null) original = target.sprite; Refresh(); LocalizationSdk.Changed += OnLocalizationChanged; }
        protected virtual void OnDisable() { LocalizationSdk.Changed -= OnLocalizationChanged; Clear(); }
        protected virtual void OnDestroy() { LocalizationSdk.Changed -= OnLocalizationChanged; Clear(); }
        private void OnLocalizationChanged(LocalizationSnapshot state) => Refresh();
        protected virtual void Refresh() {
            if (!isActiveAndEnabled) return;
            if (LocalizationSdk.Snapshot.Status is not LocalizationStatus.Ready) { Clear(); return; }
            try {
                if (target == null) throw new InvalidOperationException("Assign an Image target.");
                var acquired = LocalizationSdk.Acquire<Sprite>(key.id);
                var previous = lease;
                target.sprite = acquired.Value; lease = acquired; previous?.Dispose(); LastFailure = null;
            } catch (Exception cause) {
                Clear(); LastFailure = LocalizationSdk.Error(LocaleCode.InvalidState, "Image binding", cause, key.ToString()); LocalizationSdk.Report(LastFailure);
            }
        }
        protected virtual void Clear() { if (target != null) target.sprite = original; lease?.Dispose(); lease = null; }
    }
}
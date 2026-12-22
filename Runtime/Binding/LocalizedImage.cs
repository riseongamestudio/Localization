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
        private IDisposable subscription;
        public Result<LocaleCode> LastError { get; private set; }
        public virtual void Bind(AssetKey<Sprite> assetKey) { key = assetKey; Refresh(); }
        protected virtual void Reset() { SetupEditor(); }
        [ContextMenu("Setup Target")]
        protected virtual void SetupEditor() { target = GetComponent<Image>(); }
        protected virtual void OnEnable() { if (target != null) original = target.sprite; subscription = LocalizationSdk.Observe(_ => Refresh()); }
        protected virtual void OnDisable() { subscription?.Dispose(); subscription = null; Clear(); }
        protected virtual void OnDestroy() { subscription?.Dispose(); Clear(); }
        protected virtual void Refresh() {
            if (!isActiveAndEnabled) return;
            if (LocalizationSdk.Snapshot.Status is not LocalizationStatus.Ready) { Clear(); return; }
            try {
                if (target == null) throw new InvalidOperationException("Assign an Image target.");
                var acquired = LocalizationSdk.Acquire<Sprite>(key.id);
                var previous = lease;
                target.sprite = acquired.Value; lease = acquired; previous?.Dispose(); LastError = null;
            } catch (Exception cause) {
                Clear(); LastError = LocalizationSdk.Error(LocaleCode.InvalidState, "Image binding", cause, key.ToString()); LocalizationSdk.Report(LastError);
            }
        }
        protected virtual void Clear() { if (target != null) target.sprite = original; lease?.Dispose(); lease = null; }
    }
}
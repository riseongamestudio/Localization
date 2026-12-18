using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.Localization.Addressables;
using UnityEngine;
using UnityEngine.Localization;
using Object = UnityEngine.Object;

namespace RiseOn.Localization.Editor {
    /// <summary>Preserves existing Addressables ownership; the original rule still owns new assets.</summary>
    [Serializable]
    public sealed class PreserveExistingGroupResolver : GroupResolver {
        [SerializeReference] private GroupResolver fallback;

        public PreserveExistingGroupResolver() { }
        public PreserveExistingGroupResolver(GroupResolver fallback) {
            this.fallback = fallback ?? throw new ArgumentNullException(nameof(fallback));
            if (fallback is PreserveExistingGroupResolver) throw new ArgumentException("Preserving resolvers must not be nested.", nameof(fallback));
        }
        internal bool IsConfigured => fallback != null && !(fallback is PreserveExistingGroupResolver);

        private static AddressableAssetEntry Existing(Object asset, AddressableAssetSettings settings) {
            if (asset == null) throw new ArgumentNullException(nameof(asset));
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string guid, out long _))
                throw new InvalidOperationException("Cannot preserve Addressables ownership for a non-persistent asset: " + asset.name);
            return settings.FindAssetEntry(guid);
        }
        private GroupResolver Fallback => IsConfigured ? fallback : throw new InvalidOperationException("The preserved Localization Group Rules resolver lost its fallback or contains nested wrappers. Restore the rules asset from source control.");

        public override AddressableAssetEntry AddToGroup(Object asset, IList<LocaleIdentifier> locales, AddressableAssetSettings settings, bool createUndo) {
            // Do not run the fallback first: Localization 2.0 resolves/creates a group before moving entries.
            _ = Fallback;
            return Existing(asset, settings) ?? Fallback.AddToGroup(asset, locales, settings, createUndo);
        }
        public override string GetExpectedGroupName(IList<LocaleIdentifier> locales, Object asset, AddressableAssetSettings settings) {
            // Analyze/Fix must agree with AddToGroup, otherwise it reports preserved user groups as drift.
            _ = Fallback;
            var existing = Existing(asset, settings);
            return existing != null ? existing.parentGroup.Name : Fallback.GetExpectedGroupName(locales, asset, settings);
        }
    }
}
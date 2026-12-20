using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Localization.Addressables;
using UnityEngine;

namespace RiseOn.Localization.Editor {
    internal static class LocalizationUserGroups {
        internal static bool Respects(GroupResolver resolver) =>
            resolver is PreserveExistingGroupResolver preserved && preserved.IsConfigured;
        internal static bool Respects(AddressableGroupRules rules) {
            return rules != null && Respects(rules.LocaleResolver) && Respects(rules.StringTablesResolver)
                && Respects(rules.AssetTablesResolver) && Respects(rules.AssetResolver)
                && Respects(rules.ResourceTablesResolver);
        }
        private static GroupResolver Preserve(GroupResolver resolver) {
            if (resolver == null) throw new InvalidOperationException("Localization Group Rules contain a missing resolver. Restore the rules asset before configuring group ownership.");
            if (resolver is PreserveExistingGroupResolver preserved) {
                if (!preserved.IsConfigured) throw new InvalidOperationException("Localization Group Rules contain a damaged preserving resolver. Restore the rules asset before configuring group ownership.");
                return resolver;
            }
            return new PreserveExistingGroupResolver(resolver);
        }
        internal static void ConfigureCopy(AddressableGroupRules rules) {
            // Validate all resolvers before changing any of them.
            var all = new[] { rules.LocaleResolver, rules.StringTablesResolver, rules.AssetTablesResolver, rules.AssetResolver, rules.ResourceTablesResolver };
            if (all.Any(r => r == null || r is PreserveExistingGroupResolver preserved && !preserved.IsConfigured))
                throw new InvalidOperationException("Localization Group Rules contain a missing resolver. Restore the rules asset before configuring group ownership.");
            rules.LocaleResolver = Preserve(rules.LocaleResolver);
            rules.StringTablesResolver = Preserve(rules.StringTablesResolver);
            rules.AssetTablesResolver = Preserve(rules.AssetTablesResolver);
            rules.AssetResolver = Preserve(rules.AssetResolver);
            rules.ResourceTablesResolver = Preserve(rules.ResourceTablesResolver);
        }

        [MenuItem("RiseOn/Tools/Preserve Existing Addressables Groups", priority = 2000)]
        internal static void PreserveExistingGroups() {
            var current = AddressableGroupRules.Instance;
            if (Respects(current)) return;
            // Keep the original asset and its resolver policy untouched.
            var copy = UnityEngine.Object.Instantiate(current);
            try {
                ConfigureCopy(copy);
                Directory.CreateDirectory(LocalizationAuthoring.Root); AssetDatabase.Refresh();
                var path = AssetDatabase.GenerateUniqueAssetPath(LocalizationAuthoring.Root + "/PreservedAddressableGroupRules.asset");
                AssetDatabase.CreateAsset(copy, path);
                Undo.RegisterCreatedObjectUndo(copy, "Preserve existing Localization Addressables groups");
                AddressableGroupRules.Instance = copy;
                EditorUtility.SetDirty(copy); AssetDatabase.SaveAssets();
                Selection.activeObject = copy;
                LocalizationValidation.Invalidate();
            } catch {
                if (!EditorUtility.IsPersistent(copy)) UnityEngine.Object.DestroyImmediate(copy);
                throw;
            }
        }
    }
}
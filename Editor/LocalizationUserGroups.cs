using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Localization.Addressables;
using UnityEngine;

namespace RiseOn.Localization.Editor {
    internal static class LocalizationUserGroups {
        private static readonly PropertyInfo ResourceResolver = typeof(AddressableGroupRules).GetProperty("ResourceTablesResolver", BindingFlags.Instance | BindingFlags.Public);

        internal static bool Respects(GroupResolver resolver) {
            if (resolver is PreserveExistingGroupResolver preserved) return preserved.IsConfigured;
            var property = resolver?.GetType().GetProperty("RespectUserGroups", BindingFlags.Instance | BindingFlags.Public);
            // An absent option is not proof of safe behavior (Localization 2.0 removed it).
            return property != null && property.PropertyType == typeof(bool) && property.CanRead && (bool)property.GetValue(resolver);
        }
        internal static bool Respects(AddressableGroupRules rules) {
            return rules != null && Respects(rules.LocaleResolver) && Respects(rules.StringTablesResolver)
                && Respects(rules.AssetTablesResolver) && Respects(rules.AssetResolver)
                && (ResourceResolver == null || Respects((GroupResolver)ResourceResolver.GetValue(rules)));
        }
        private static GroupResolver Preserve(GroupResolver resolver) {
            if (resolver == null) throw new InvalidOperationException("Localization Group Rules contain a missing resolver. Restore the rules asset before migration.");
            if (resolver is PreserveExistingGroupResolver preserved) {
                if (!preserved.IsConfigured) throw new InvalidOperationException("Localization Group Rules contain a damaged preserving resolver. Restore the rules asset before migration.");
                return resolver;
            }
            return new PreserveExistingGroupResolver(resolver);
        }
        internal static void ConfigureCopy(AddressableGroupRules rules) {
            // Validate all resolvers before changing any of them.
            var all = new[] { rules.LocaleResolver, rules.StringTablesResolver, rules.AssetTablesResolver, rules.AssetResolver };
            if (ResourceResolver != null) all = all.Concat(new[] { (GroupResolver)ResourceResolver.GetValue(rules) }).ToArray();
            if (all.Any(r => r == null || r is PreserveExistingGroupResolver preserved && !preserved.IsConfigured))
                throw new InvalidOperationException("Localization Group Rules contain a missing resolver. Restore the rules asset before migration.");
            rules.LocaleResolver = Preserve(rules.LocaleResolver);
            rules.StringTablesResolver = Preserve(rules.StringTablesResolver);
            rules.AssetTablesResolver = Preserve(rules.AssetTablesResolver);
            rules.AssetResolver = Preserve(rules.AssetResolver);
            if (ResourceResolver != null) ResourceResolver.SetValue(rules, Preserve((GroupResolver)ResourceResolver.GetValue(rules)));
        }

        [MenuItem("RiseOn/Tools/Preserve Existing Addressables Groups", priority = 2000)]
        internal static void Migrate() {
            var current = AddressableGroupRules.Instance;
            if (Respects(current)) return;
            // Explicit, persistent migration. Keep the original asset and its resolver policy untouched.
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
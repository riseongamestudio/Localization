using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;

namespace RiseOn.Localization.Editor {
    [InitializeOnLoad]
    internal static class LocalizationPrefabPaths {
        private static string[] cached;
        static LocalizationPrefabPaths() { EditorApplication.projectChanged += Invalidate; }
        internal static void Invalidate() { cached = null; }
        // Cache only the ordered candidate paths. Bindings, live scenes, prefab stages,
        // font roots, fallbacks and weight graphs are read anew on EVERY discovery pass.
        internal static IReadOnlyList<string> All => cached ??= AssetDatabase.FindAssets("t:Prefab")
            .Select(AssetDatabase.GUIDToAssetPath).OrderBy(path => path, StringComparer.Ordinal).ToArray();
    }
}
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RiseOn.Utils.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RiseOn.Localization.Editor {
    internal static class LocalizationReferences {
        internal static IReadOnlyList<string> Find(params string[] identities) {
            var requested = new HashSet<string>(identities, StringComparer.Ordinal);
            var usages = new SortedSet<string>(StringComparer.Ordinal);
            var openPaths = new HashSet<string>(StringComparer.Ordinal);
            // Live authoring objects are authoritative; never replace unsaved edits with disk data.
            for (var index = 0; index < SceneManager.sceneCount; index++) {
                var scene = SceneManager.GetSceneAt(index);
                if (!scene.isLoaded) continue;
                var path = string.IsNullOrEmpty(scene.path) ? "Unsaved scene: " + scene.name + " (" + scene.handle + ")" : scene.path;
                Inspect(path, scene.GetRootGameObjects(), null, requested, usages);
                openPaths.Add(scene.path);
            }
            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null) {
                Inspect(stage.assetPath, new[] { stage.prefabContentsRoot }, null, requested, usages);
                openPaths.Add(stage.assetPath);
            }
            foreach (var path in AssetDatabase.FindAssets("").Select(AssetDatabase.GUIDToAssetPath).OrderBy(path => path, StringComparer.Ordinal)) {
                if (!path.StartsWith("Assets/", StringComparison.Ordinal) || path.StartsWith(LocalizationAuthoring.Root + "/", StringComparison.Ordinal) || AssetDatabase.IsValidFolder(path) || openPaths.Contains(path)) continue;
                if (Path.GetExtension(path) is ".unity") {
                    var scene = default(Scene);
                    try {
                        scene = EditorSceneManager.OpenPreviewScene(path);
                        Inspect(path, scene.GetRootGameObjects(), null, requested, usages);
                    } catch (Exception cause) { throw new InvalidOperationException("Cannot certify deletion: could not inspect " + path + ". Restore its assets/scripts and inspect usages.", cause); }
                    finally { if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene); }
                } else {
                    try {
                        var importer = AssetImporter.GetAtPath(path);
                        // Native bundle directories are imported as one plugin, not serialized Unity assets.
                        if (Directory.Exists(path) && importer is PluginImporter) continue;
                        if (!File.Exists(path)) throw new InvalidOperationException("The asset file is missing.");
                        var assets = AssetDatabase.LoadAllAssetsAtPath(path);
                        var registered = AssetDatabase.GetDefaultImporter(path) != null || AssetDatabase.GetImporterOverride(path) != null;
                        // Unrecognized files and platform-excluded code have no serialized Unity objects.
                        if (assets.Any(asset => asset == null) || assets.Length is 0 && registered && importer is not PluginImporter && importer is not MonoImporter) throw new InvalidOperationException("Serialized asset or script could not be loaded.");
                        Inspect(path, assets.OfType<GameObject>().ToArray(), assets.OfType<ScriptableObject>(), requested, usages);
                    } catch (Exception cause) { throw new InvalidOperationException("Cannot certify deletion: could not inspect " + path + ". Restore its assets/scripts and inspect usages.", cause); }
                }
            }
            return usages.ToArray();

            static void Inspect(string path, GameObject[] roots, IEnumerable<ScriptableObject> assets, ISet<string> requested, ISet<string> usages) {
                try {
                    var objects = roots.SelectMany(root => root.GetComponentsInChildren<MonoBehaviour>(true)).Cast<UnityEngine.Object>();
                    if (assets != null) objects = objects.Concat(assets);
                    foreach (var asset in objects) {
                        if (asset == null) throw new InvalidOperationException("A serialized script is missing.");
                        if (UnityEditor.SerializationUtility.HasManagedReferencesWithMissingTypes(asset)) throw new InvalidOperationException("A serialized managed reference type is missing.");
                        using var serialized = new SerializedObject(asset);
                        foreach (var property in Walk(serialized)) {
                            if (KeyType(property) == null) continue;
                            var identity = property.FindPropertyRelative("id").stringValue;
                            if (!string.IsNullOrEmpty(identity) && requested.Contains(identity)) usages.Add(path);
                        }
                    }
                } catch (Exception cause) { throw new InvalidOperationException("Cannot certify deletion: could not inspect " + path + ". Restore its assets/scripts and inspect usages.", cause); }
            }
        }
        internal static IEnumerable<SerializedProperty> Walk(SerializedObject serialized) {
            var visited = new HashSet<long>();
            using var property = serialized.GetIterator();
            var enter = true;
            while (property.Next(enter)) {
                enter = property.propertyType is SerializedPropertyType.Generic || property.propertyType is SerializedPropertyType.ManagedReference && visited.Add(property.managedReferenceId);
                if (enter && property.isArray && property.arraySize > 0) {
                    using var element = property.GetArrayElementAtIndex(0);
                    enter = element.propertyType is SerializedPropertyType.Generic or SerializedPropertyType.ManagedReference;
                }
                yield return property;
            }
        }
        internal static Type KeyType(SerializedProperty property) {
            // The name filter avoids boxedValue's unsupported built-in structs; CLR identity decides membership.
            if (property.propertyType is not SerializedPropertyType.Generic || property.isArray || property.type is not "TextKey" && property.type is not "LocaleKey" && !property.type.StartsWith("AssetKey", StringComparison.Ordinal)) return null;
            var type = property.boxedValue?.GetType();
            return type == typeof(TextKey) || type == typeof(LocaleKey) || type != null && type.IsGenericType && type.GetGenericTypeDefinition() == typeof(AssetKey<>) ? type : null;
        }
    }
}
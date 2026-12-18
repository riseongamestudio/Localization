using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RiseOn.Localization.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace RiseOn.Localization.Tests {
    internal sealed class LocalizationReferenceTests {
        private const string Folder = "Assets/LocalizationReferenceTests";
        [SetUp] public void Setup() {
            Directory.CreateDirectory(Folder); AssetDatabase.Refresh();
            var context = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Assert.That(EditorSceneManager.SaveScene(context, Folder + "/Context.unity"), Is.True);
        }
        [TearDown] public void Cleanup() {
            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null) { stage.ClearDirtiness(); StageUtility.GoToMainStage(); }
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(Folder); LocalizationValidation.Invalidate();
        }
        [TestCase("SavedActive")] [TestCase("SavedAdditive")] [TestCase("Untitled")] [TestCase("UntitledAdditive")]
        public void LiveSceneReferencesBlockDeletionWithoutSavingOrChangingSetup(string kind) {
            var basePath = Folder + "/Base.prefab";
            var root = new GameObject("Base", typeof(RectTransform)); root.SetActive(false);
            var binding = root.AddComponent<LocalizedImage>(); binding.target = root.AddComponent<Image>();
            var prefab = UnityEditor.PrefabUtility.SaveAsPrefabAsset(root, basePath); UnityEngine.Object.DestroyImmediate(root);
            var context = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            var instance = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(prefab, scene);
            var path = Folder + "/Consumer.unity";
            if (kind.StartsWith("Saved", StringComparison.Ordinal)) Assert.That(EditorSceneManager.SaveScene(scene, path), Is.True);
            SceneManager.SetActiveScene(kind.EndsWith("Additive", StringComparison.Ordinal) ? context : scene);
            var live = instance.GetComponent<LocalizedImage>(); live.key = new AssetKey<Sprite>(LocalizationAcceptance.SpriteId);
            UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(live); EditorSceneManager.MarkSceneDirty(scene);
            var before = File.Exists(path) ? File.ReadAllBytes(path) : null;
            var usages = LocalizationReferences.Find(LocalizationAcceptance.SpriteId);
            var consumer = before != null ? path : usages.Single(usage => usage.StartsWith("Unsaved scene:", StringComparison.Ordinal));
            Assert.That(usages, Does.Contain(consumer)); Assert.That(usages, Does.Not.Contain(basePath));
            AssertBlocked(consumer);
            Assert.That(scene.isDirty, Is.True); Assert.That(live.key.id, Is.EqualTo(LocalizationAcceptance.SpriteId));
            Assert.That(UnityEditor.PrefabUtility.GetPropertyModifications(instance).Any(modification => modification.propertyPath is "key.id" && modification.value is LocalizationAcceptance.SpriteId), Is.True);
            Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(kind.EndsWith("Additive", StringComparison.Ordinal) ? context : scene));
            if (before != null) Assert.That(File.ReadAllBytes(path), Is.EqualTo(before));
            else Assert.That(File.Exists(path), Is.False);
        }
        [Test] public void UnsavedPrefabStageReferenceBlocksDeletionAndRetainsEdits() {
            var path = Folder + "/Editing.prefab";
            var root = new GameObject("Editing", typeof(RectTransform)); root.SetActive(false);
            root.AddComponent<LocalizedImage>().target = root.AddComponent<Image>();
            UnityEditor.PrefabUtility.SaveAsPrefabAsset(root, path); UnityEngine.Object.DestroyImmediate(root);
            var bytes = File.ReadAllBytes(path); var autoSave = EditorSettings.prefabModeAllowAutoSave;
            try {
                EditorSettings.prefabModeAllowAutoSave = false;
                var stage = PrefabStageUtility.OpenPrefab(path);
                var binding = stage.prefabContentsRoot.GetComponent<LocalizedImage>();
                binding.key = new AssetKey<Sprite>(LocalizationAcceptance.SpriteId); EditorSceneManager.MarkSceneDirty(stage.scene);
                Assert.That(LocalizationReferences.Find(LocalizationAcceptance.SpriteId), Does.Contain(path));
                AssertBlocked(path);
                Assert.That(PrefabStageUtility.GetCurrentPrefabStage(), Is.SameAs(stage));
                Assert.That(stage.scene.isDirty, Is.True); Assert.That(binding.key.id, Is.EqualTo(LocalizationAcceptance.SpriteId));
                Assert.That(File.ReadAllBytes(path), Is.EqualTo(bytes));
            } finally {
                var stage = PrefabStageUtility.GetCurrentPrefabStage();
                if (stage != null) { stage.ClearDirtiness(); StageUtility.GoToMainStage(); }
                EditorSettings.prefabModeAllowAutoSave = autoSave;
            }
        }
        [TestCase(false)] [TestCase(true)]
        public void DirtyScriptableObjectAndSubassetAreInspectedWithoutSaving(bool subasset) {
            var path = Folder + "/Data.asset";
            var main = ScriptableObject.CreateInstance<LocalizationReferenceFixture>(); AssetDatabase.CreateAsset(main, path);
            var fixture = main;
            if (subasset) { fixture = ScriptableObject.CreateInstance<LocalizationReferenceFixture>(); fixture.name = "Child"; AssetDatabase.AddObjectToAsset(fixture, main); }
            AssetDatabase.SaveAssets(); var bytes = File.ReadAllBytes(path);
            fixture.sprite = new AssetKey<Sprite>(LocalizationAcceptance.SpriteId); EditorUtility.SetDirty(fixture);
            Assert.That(LocalizationReferences.Find(LocalizationAcceptance.SpriteId), Does.Contain(path));
            AssertBlocked(path);
            Assert.That(EditorUtility.IsDirty(fixture), Is.True); Assert.That(fixture.sprite.id, Is.EqualTo(LocalizationAcceptance.SpriteId));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(bytes));
        }
        [TestCase("Text")] [TestCase("Locale")] [TestCase("Sprite")] [TestCase("Font")] [TestCase("TmpFont")]
        public void NestedListsAndManagedReferencesUseRealKeyTypes(string kind) {
            var path = Folder + "/Graph.asset";
            var fixture = ScriptableObject.CreateInstance<LocalizationReferenceFixture>();
            var payload = new LocalizationReferenceFixture.Payload();
            var identity = "graph-" + kind;
            switch (kind) {
                case "Text": payload.text = new TextKey(identity); break;
                case "Locale": payload.locale = new LocaleKey(identity); break;
                case "Sprite": payload.sprites.Add(new AssetKey<Sprite>(identity)); break;
                case "Font": payload.font = new AssetKey<Font>(identity); break;
                case "TmpFont": payload.tmpFont = new AssetKey<TMPro.TMP_FontAsset>(identity); break;
            }
            fixture.nested.Add(payload); AssetDatabase.CreateAsset(fixture, path);
            Assert.That(LocalizationReferences.Find(identity), Does.Contain(path));
            fixture.nested.Clear(); fixture.managed = payload; EditorUtility.SetDirty(fixture);
            Assert.That(LocalizationReferences.Find(identity), Does.Contain(path));
            Assert.That(LocalizationValidation.BindingErrors().Any(error => error.Contains(path) && error.Contains(identity)), Is.True);
        }
        [Test] public void LookalikeTypeNamesAreNeitherUsagesNorBindingErrors() {
            var fixture = ScriptableObject.CreateInstance<LocalizationReferenceFixture>();
            var identity = "unrelated-lookalike";
            fixture.otherText.id = identity; fixture.otherLocale.id = identity; fixture.otherAsset.id = identity;
            var path = Folder + "/Lookalikes.asset"; AssetDatabase.CreateAsset(fixture, path);
            Assert.That(LocalizationReferences.Find(identity), Does.Not.Contain(path));
            Assert.That(LocalizationValidation.BindingErrors().Where(error => error.Contains(path)), Is.Empty);
        }
        [Test] public void UnsupportedAssetTypeIsAUsageButCannotMasqueradeAsACatalogAsset() {
            var fixture = ScriptableObject.CreateInstance<LocalizationReferenceFixture>(); fixture.texture = new AssetKey<Texture2D>(LocalizationAcceptance.SpriteId);
            var path = Folder + "/WrongType.asset"; AssetDatabase.CreateAsset(fixture, path);
            Assert.That(LocalizationReferences.Find(LocalizationAcceptance.SpriteId), Does.Contain(path));
            Assert.That(LocalizationValidation.BindingErrors().Where(error => error.Contains(path)), Has.Some.Contains("wrong asset key type"));
        }
        [Test] public void FilesWithoutARegisteredImporterAreNotSerializedConsumers() {
            var path = Folder + "/Unimported.opaque"; File.WriteAllText(path, LocalizationAcceptance.SpriteId);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            Assert.That(AssetDatabase.GetDefaultImporter(path), Is.Null); Assert.That(AssetDatabase.GetImporterOverride(path), Is.Null);
            Assert.That(LocalizationReferences.Find(LocalizationAcceptance.SpriteId), Does.Not.Contain(path));
        }
        [Test] public void SharedAndCyclicManagedReferencesAreVisitedAsAGraph() {
            var first = new LocalizationReferenceFixture.Payload();
            var second = new LocalizationReferenceFixture.Payload { sprites = { new AssetKey<Sprite>(LocalizationAcceptance.SpriteId) } };
            first.next = second; second.next = first;
            var fixture = ScriptableObject.CreateInstance<LocalizationReferenceFixture>(); fixture.managed = first; fixture.shared = first;
            var path = Folder + "/Cyclic.asset"; AssetDatabase.CreateAsset(fixture, path); AssetDatabase.SaveAssets();
            using (var serialized = new SerializedObject(fixture)) {
                Assert.That(LocalizationReferences.Walk(serialized).Take(1000).Count(), Is.LessThan(1000), "Traversal must terminate by managed-reference identity, including aliases and back edges.");
            }
            Assert.That(LocalizationReferences.Find(LocalizationAcceptance.SpriteId), Does.Contain(path));
            Assert.That(LocalizationValidation.BindingErrors().Where(error => error.Contains(path)), Is.Empty);
            AssertBlocked(path);
        }
        [Test] public void UnityBinarySerializationHasTheSameUsageSemantics() {
            var fixture = ScriptableObject.CreateInstance<LocalizationBinaryFixture>(); fixture.sprite = new AssetKey<Sprite>(LocalizationAcceptance.SpriteId);
            var path = Folder + "/Binary.asset"; AssetDatabase.CreateAsset(fixture, path); AssetDatabase.SaveAssets();
            Assert.That(File.ReadAllText(path).StartsWith("%YAML", StringComparison.Ordinal), Is.False);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            Assert.That(AssetDatabase.LoadAssetAtPath<LocalizationBinaryFixture>(path).sprite.id, Is.EqualTo(LocalizationAcceptance.SpriteId));
            Assert.That(LocalizationReferences.Find(LocalizationAcceptance.SpriteId), Does.Contain(path));
            AssertBlocked(path);
        }
        [Test] public void LiveSceneEditsReplaceSavedReferencesAndEveryScanSeesTheCurrentState() {
            var scene = SceneManager.GetActiveScene(); var path = scene.path;
            var root = new GameObject("Current state", typeof(RectTransform)); root.SetActive(false);
            var binding = root.AddComponent<LocalizedImage>(); binding.target = root.AddComponent<Image>();
            binding.key = new AssetKey<Sprite>(LocalizationAcceptance.SpriteId);
            EditorSceneManager.SaveScene(scene); var bytes = File.ReadAllBytes(path);
            Assert.That(LocalizationReferences.Find(LocalizationAcceptance.SpriteId), Does.Contain(path));
            binding.key = default; EditorSceneManager.MarkSceneDirty(scene);
            Assert.That(LocalizationReferences.Find(LocalizationAcceptance.SpriteId), Does.Not.Contain(path));
            binding.key = new AssetKey<Sprite>(LocalizationAcceptance.SpriteId);
            Assert.That(LocalizationReferences.Find(LocalizationAcceptance.SpriteId), Does.Contain(path));
            Assert.That(scene.isDirty, Is.True); Assert.That(File.ReadAllBytes(path), Is.EqualTo(bytes));
            binding.key = default;
            var context = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(context); EditorSceneManager.SaveScene(context, Folder + "/Other.unity");
            EditorSceneManager.CloseScene(scene, true);
            Assert.That(LocalizationReferences.Find(LocalizationAcceptance.SpriteId), Does.Contain(path), "Closing without saving restores the persisted consumer as the source.");
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(bytes));
        }
        [Test] public void NativePluginDirectoryIsNotMistakenForAMissingSerializedFile() {
            var path = Folder + "/ReferenceProbe.androidlib";
            Directory.CreateDirectory(path);
            File.WriteAllText(path + "/AndroidManifest.xml", "<manifest xmlns:android=\"http://schemas.android.com/apk/res/android\" package=\"com.riseon.referenceprobe\" />");
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            Assert.That(Directory.Exists(path), Is.True);
            Assert.That(File.Exists(path), Is.False);
            Assert.That(AssetImporter.GetAtPath(path), Is.InstanceOf<PluginImporter>());
            Assert.DoesNotThrow(() => LocalizationReferences.Find("native-plugin-inspection"));
        }
        [Test] public void ScriptableSubassetsDoNotDependOnTheFileExtension() {
            var path = Folder + "/Consumer.controller";
            var controller = UnityEditor.Animations.AnimatorController.CreateAnimatorControllerAtPath(path);
            var fixture = ScriptableObject.CreateInstance<LocalizationReferenceFixture>(); fixture.sprite = new AssetKey<Sprite>(LocalizationAcceptance.SpriteId);
            AssetDatabase.AddObjectToAsset(fixture, controller); AssetDatabase.SaveAssets();
            Assert.That(AssetDatabase.LoadAllAssetsAtPath(path).OfType<LocalizationReferenceFixture>().Single().sprite.id, Is.EqualTo(LocalizationAcceptance.SpriteId));
            Assert.That(LocalizationReferences.Find(LocalizationAcceptance.SpriteId), Does.Contain(path));
            AssertBlocked(path);
        }
        [Test] public void MissingManagedReferenceTypeBlocksCertificationBeforeWrites() {
            var fixture = ScriptableObject.CreateInstance<LocalizationReferenceFixture>();
            fixture.managed = new LocalizationReferenceFixture.Payload { text = new TextKey("missing-managed-type") };
            var path = Folder + "/MissingType.asset"; AssetDatabase.CreateAsset(fixture, path); AssetDatabase.SaveAssets();
            var yaml = File.ReadAllText(path);
            Assert.That(yaml, Does.Contain("class: LocalizationReferenceFixture/Payload"));
            File.WriteAllText(path, yaml.Replace("class: LocalizationReferenceFixture/Payload", "class: MissingPayload"));
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            var error = Assert.Throws<InvalidOperationException>(() => LocalizationReferences.Find(LocalizationAcceptance.SpriteId));
            Assert.That(error.Message, Does.Contain(path)); Assert.That(error.GetBaseException().Message, Does.Contain("managed reference type is missing"));
            AssertBlocked(path);
        }
        private static void AssertBlocked(string consumer) {
            var settings = LocalizationAuthoring.Find(); var key = settings.assets.Single(key => key.id is LocalizationAcceptance.SpriteId);
            var index = settings.assets.IndexOf(key); var snapshot = settings.appliedSchema;
            var shared = LocalizationAuthoring.Assets(settings).SharedData;
            var paths = LocalizationAuthoring.Assets(settings).AssetTables.Select(AssetDatabase.GetAssetPath)
                .Concat(LocalizationAuthoring.Texts(settings).StringTables.Select(AssetDatabase.GetAssetPath))
                .Concat(new[] { AssetDatabase.GetAssetPath(shared), settings.output, LocalizationCodeGeneration.Output(settings), AssetDatabase.GetAssetPath(settings) })
                .Concat(AssetDatabase.FindAssets("", new[] { Folder }).Select(AssetDatabase.GUIDToAssetPath).Where(File.Exists)).Distinct().ToDictionary(path => path, File.ReadAllBytes);
            var setup = EditorSceneManager.GetSceneManagerSetup().Select(scene => (scene.path, scene.isLoaded, scene.isActive)).ToArray(); var active = SceneManager.GetActiveScene();
            var states = Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt).Select(scene => (scene.handle, scene.isDirty)).ToArray();
            var previews = EditorSceneManager.previewSceneCount;
            settings.assets.RemoveAt(index);
            try {
                Assert.That(Assert.Throws<InvalidOperationException>(() => LocalizationRename.Validate(settings)).Message, Does.Contain(consumer));
                Assert.That(Assert.Throws<InvalidOperationException>(() => LocalizationAuthoring.Apply(settings)).Message, Does.Contain(consumer));
                Assert.That(settings.appliedSchema, Is.EqualTo(snapshot)); Assert.That(shared.GetEntry(key.entry), Is.Not.Null);
                Assert.That(LocalizationAuthoring.Assets(settings).AssetTables.All(table => table.GetEntry(key.entry) != null), Is.True);
                foreach (var pair in paths) Assert.That(File.ReadAllBytes(pair.Key), Is.EqualTo(pair.Value), pair.Key);
                Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(active));
                Assert.That(EditorSceneManager.GetSceneManagerSetup().Select(scene => (scene.path, scene.isLoaded, scene.isActive)).ToArray(), Is.EqualTo(setup));
                Assert.That(Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt).Select(scene => (scene.handle, scene.isDirty)).ToArray(), Is.EqualTo(states));
                Assert.That(EditorSceneManager.previewSceneCount, Is.EqualTo(previews));
            } finally { settings.assets.Insert(index, key); }
        }
    }
}
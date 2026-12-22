using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RiseOn.Localization.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.Localization.Components;
using UnityEngine.UI;

namespace RiseOn.Localization.Tests {
    internal sealed class LocalizationValidationTests {
        private const string Folder = "Assets/LocalizationValidationFixtures";
        [SetUp] public void Setup() { Directory.CreateDirectory(Folder); AssetDatabase.Refresh(); }
        [TearDown] public void Cleanup() { AssetDatabase.DeleteAsset(Folder); LocalizationValidation.Invalidate(); }
        [Test] public void MalformedSmartTextIsReportedWithoutBreakingSettings() {
            var settings = LocalizationAuthoring.Find(); var key = settings.keys.First(key => key.smart);
            var entry = ((UnityEngine.Localization.Tables.StringTable)LocalizationAuthoring.Texts(settings).GetTable("en")).GetEntry(key.entry); var saved = entry.Value;
            try {
                entry.Value = "{count"; LocalizationValidation.Invalidate();
                var issues = LocalizationValidation.Issues(settings);
                Assert.That(issues.Any(issue => issue.Blocking && issue.Message.Contains(key.path) && issue.Message.Contains("en") && issue.Message.Contains("closing brace")), Is.True);
                Assert.That(entry.Value, Is.EqualTo("{count"));
            } finally { entry.Value = saved; }
        }
        [Test] public void MappedLegacyFontChecksChineseAndSmartBranchLiterals() {
            var settings = LocalizationAuthoring.Find(); var key = settings.assets.First(key => key.kind is LocalizedAssetKind.LegacyFont);
            var table = (UnityEngine.Localization.Tables.AssetTable)LocalizationAuthoring.Assets(settings).GetTable("zh-Hans");
            var saved = LocalizationAuthoring.MappedAsset(table, key.entry, typeof(Font));
            var font = new Font { name = "OnlyA", characterInfo = new[] { new CharacterInfo { index = 'A', advance = 10 } } };
            var path = Folder + "/OnlyA.fontsettings"; AssetDatabase.CreateAsset(font, path); var guid = LocalizationAuthoring.GuidOf(font);
            try {
                Assert.That(font.HasCharacter('\u4F60'), Is.False);
                _ = table.GetEntry(key.entry).Guid;
                LocalizationAuthoring.SetAsset(settings, key, "zh-Hans", font);
                Assert.That(table.GetEntry(key.entry).Guid, Is.EqualTo(guid), "Replacing a mapping must invalidate Unity's cached GUID immediately.");
                Assert.That(LocalizationAuthoring.MappedAsset(table, key.entry, typeof(Font)), Is.SameAs(font));
                Assert.That(LocalizationValidation.DataErrors(settings), Has.Some.Contains("zh-Hans: missing glyph U+4F60"));
            } finally {
                LocalizationAuthoring.SetAsset(settings, key, "zh-Hans", saved);
                settings.entries.RemoveAll(entry => entry.guid == guid); LocalizationAuthoring.Addressables.RemoveAssetEntry(guid);
            }
        }
        [TestCase(null)] [TestCase("{")] [TestCase("{}")] [TestCase("[]")]
        public void DamagedTextSchemaBlocksAcceptAndApplyWithoutRepair(string damaged) {
            var settings = LocalizationAuthoring.Find(); var key = settings.keys.First();
            var metadata = LocalizationAuthoring.Texts(settings).SharedData.GetEntry(key.entry).Metadata.GetMetadata<LocalizationKeyMetadata>(); var saved = metadata.schema;
            var output = File.ReadAllBytes(settings.output);
            try {
                metadata.schema = damaged;
                Assert.That(LocalizationValidation.MetadataErrors(settings), Has.Some.Contains("schema metadata"));
                Assert.Throws<InvalidOperationException>(() => LocalizationAuthoring.UseTableChanges(settings));
                Assert.Throws<InvalidOperationException>(() => LocalizationAuthoring.Apply(settings));
                Assert.That(metadata.schema, Is.EqualTo(damaged)); Assert.That(File.ReadAllBytes(settings.output), Is.EqualTo(output));
            } finally { metadata.schema = saved; }
        }
        [Test] public void AssetSchemaIsCheckedEvenWhenDeletionIsStaged() {
            var settings = LocalizationAuthoring.Find(); var key = settings.assets.Last();
            var metadata = LocalizationAuthoring.Assets(settings).SharedData.GetEntry(key.entry).Metadata.GetMetadata<LocalizationKeyMetadata>(); var saved = metadata.schema;
            try {
                settings.assets.Remove(key); metadata.schema = null;
                Assert.That(LocalizationValidation.MetadataErrors(settings), Has.Some.Contains("schema metadata"));
            } finally { settings.assets.Add(key); metadata.schema = saved; }
        }
        [Test] public void MetadataChecksAppliedSchemaWhileAllowingUnappliedAuthoring() {
            var settings = LocalizationAuthoring.Find(); var key = settings.keys.First(key => key.smart); var sample = key.args[0].sample; var path = key.path;
            var metadata = LocalizationAuthoring.Texts(settings).SharedData.GetEntry(key.entry).Metadata.GetMetadata<LocalizationKeyMetadata>(); var schema = metadata.schema;
            try {
                key.args[0].sample = "7"; key.path = "Changed/Items";
                Assert.That(LocalizationValidation.MetadataErrors(settings), Is.Empty);
                metadata.schema = JsonUtility.ToJson(key);
                Assert.That(LocalizationValidation.MetadataErrors(settings), Has.Some.Contains("differs from the applied snapshot"));
            } finally { metadata.schema = schema; key.path = path; key.args[0].sample = sample; }
        }
        [Test] public void GlyphsAddedToADynamicFontAreNotAnEdit() {
            var settings = LocalizationAuthoring.Find(); const string path = "Assets/LocalizationAcceptance/Body.asset";
            var font = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>(path); var bytes = File.ReadAllBytes(path);
            Assert.That(font.atlasPopulationMode, Is.EqualTo(TMPro.AtlasPopulationMode.Dynamic));
            var (content, assets, stamp, imported) = (LocalizationAuthoring.ContentHash(settings), LocalizationAuthoring.AssetHash(settings), LocalizationAuthoring.AssetStamp(path), AssetDatabase.GetAssetDependencyHash(path));
            var tab = font.tabSize;
            try {
                font.ClearFontAssetData(); Assert.That(font.TryAddCharacters("QZ"), Is.True); Save();
                Assert.That(AssetDatabase.GetAssetDependencyHash(path), Is.Not.EqualTo(imported), "The file did change.");
                Assert.That((LocalizationAuthoring.ContentHash(settings), LocalizationAuthoring.AssetHash(settings), LocalizationAuthoring.AssetStamp(path)), Is.EqualTo((content, assets, stamp)));
                font.tabSize++; Save();
                Assert.That(LocalizationAuthoring.AssetHash(settings), Is.Not.EqualTo(assets), "An author's edit needs new content.");
                Assert.That(LocalizationAuthoring.ContentHash(settings), Is.EqualTo(content));
            } finally { font.tabSize = tab; File.WriteAllBytes(path, bytes); AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate); }

            void Save() { EditorUtility.SetDirty(font); AssetDatabase.SaveAssetIfDirty(font); }
        }
        [Test] public void EditorPreviewResolvesLocaleSamplesAndPseudoWithoutChangingState() {
            var settings = LocalizationAuthoring.Find(); var key = settings.keys.First(key => key.smart);
            var selected = UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocale;
            var prefs = PlayerPrefs.GetString(LocalizationSdk.PreferenceKey); var content = LocalizationAuthoring.ContentHash(settings);
            var values = MessageValidation.Samples(key, 3);
            Assert.That(LocalizationPreview.Resolve(settings, key.id, "en", values, false), Is.EqualTo("3 items"));
            Assert.That(LocalizationPreview.Resolve(settings, key.id, "zh-Hans", values, false), Is.EqualTo("3 個"));
            Assert.That(LocalizationPreview.Resolve(settings, key.id, "en", values, true), Is.Not.EqualTo("3 items"));
            Assert.That(UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocale, Is.SameAs(selected));
            Assert.That(PlayerPrefs.GetString(LocalizationSdk.PreferenceKey), Is.EqualTo(prefs));
            Assert.That(LocalizationAuthoring.ContentHash(settings), Is.EqualTo(content));
            values["count"] = -1L;
            Assert.Throws<ArgumentException>(() => LocalizationPreview.Resolve(settings, key.id, "en", values, false));
        }
        [Test] public void UnknownSerializedScriptableObjectReferenceIsRejected() {
            var fixture = ScriptableObject.CreateInstance<LocalizationReferenceFixture>(); fixture.text = new TextKey("unknown-fixture");
            AssetDatabase.CreateAsset(fixture, Folder + "/Reference.asset");
            Assert.That(LocalizationValidation.BindingErrors().Any(error => error.Contains("unknown-fixture")), Is.True);
            Assert.That(LocalizationReferences.Find("unknown-fixture"), Does.Contain(Folder + "/Reference.asset"));
        }
        [Test] public void SerializedUsagesIgnoreTextureHexButKeepActualKeyFields() {
            var texture = Folder + "/HexPayload.asset"; var pixels = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            pixels.LoadRawTextureData(Enumerable.Range(0, 16).Select(index => Convert.ToByte(LocalizationAcceptance.SpriteId.Substring(index * 2, 2), 16)).ToArray());
            AssetDatabase.CreateAsset(pixels, texture);
            Assert.That(File.ReadAllText(texture).Contains(LocalizationAcceptance.SpriteId), Is.True, "The sprite fixture GUID must occur inside the texture hex payload.");
            var fixture = ScriptableObject.CreateInstance<LocalizationReferenceFixture>();
            fixture.sprite = new AssetKey<Sprite>(LocalizationAcceptance.SpriteId);
            var path = Folder + "/ActualReference.asset"; AssetDatabase.CreateAsset(fixture, path);
            var usages = LocalizationReferences.Find(LocalizationAcceptance.SpriteId).ToArray();
            Assert.That(usages, Does.Contain(path)); Assert.That(usages, Does.Not.Contain(texture));
        }
        [TestCase("Variant")] [TestCase("NestedVariant")] [TestCase("Scene")]
        [TestCase("InheritedVariant")] [TestCase("InheritedScene")]
        public void ResolvedPrefabReferencesBlockApplyBeforeDeletingEntries(string kind) {
            var settings = LocalizationAuthoring.Find(); var key = settings.assets.Single(key => key.id is LocalizationAcceptance.SpriteId);
            var inherited = kind.StartsWith("Inherited", StringComparison.Ordinal); var inScene = kind.EndsWith("Scene", StringComparison.Ordinal);
            var basePath = Folder + "/Base.prefab"; var variantPath = Folder + "/Variant.prefab";
            var consumerPath = inScene ? Folder + "/DisabledBuildScene.unity" : kind is "NestedVariant" ? Folder + "/Nested.prefab" : variantPath;
            if (inScene) {
                var context = UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
                UnityEditor.SceneManagement.EditorSceneManager.SaveScene(context, Folder + "/Active.unity");
            }
            var activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var scene = default(UnityEngine.SceneManagement.Scene);
            GameObject root = null, instance = null, nested = null;
            try {
                root = new GameObject("Base", typeof(RectTransform)); root.SetActive(false);
                var binding = root.AddComponent<LocalizedImage>(); binding.target = root.AddComponent<Image>();
                binding.key = inherited ? new AssetKey<Sprite>(key.id) : default;
                var prefab = UnityEditor.PrefabUtility.SaveAsPrefabAsset(root, basePath);
                instance = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(prefab);
                if (!inherited) {
                    var overridden = instance.GetComponent<LocalizedImage>(); overridden.key = new AssetKey<Sprite>(key.id);
                    UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(overridden);
                }
                if (inScene) {
                    scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Additive);
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(instance, scene);
                    UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, consumerPath);
                    UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true); instance = null; scene = default;
                    Assert.That(EditorBuildSettings.scenes.Any(build => build.enabled && build.path == consumerPath), Is.False);
                } else {
                    var variant = UnityEditor.PrefabUtility.SaveAsPrefabAsset(instance, variantPath);
                    if (kind is "NestedVariant") {
                        nested = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(variant);
                        UnityEditor.PrefabUtility.SaveAsPrefabAsset(nested, consumerPath);
                    }
                    Assert.That(AssetDatabase.LoadAssetAtPath<GameObject>(consumerPath).GetComponent<LocalizedImage>().key.id, Is.EqualTo(key.id));
                }
                AssetDatabase.SaveAssets();
                var consumerBytes = File.ReadAllBytes(consumerPath);
                if (!inherited && kind is not "NestedVariant") {
                    Assert.That(File.ReadAllText(consumerPath), Does.Contain("propertyPath: key.id"));
                    Assert.That(File.ReadAllText(consumerPath), Does.Contain("value: " + key.id));
                }
                var sceneCount = UnityEngine.SceneManagement.SceneManager.sceneCount;
                var usages = LocalizationReferences.Find(key.id).ToArray();
                Assert.That(usages, Does.Contain(consumerPath));
                Assert.That(UnityEngine.SceneManagement.SceneManager.sceneCount, Is.EqualTo(sceneCount));
                Assert.That(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), Is.EqualTo(activeScene));
                var index = settings.assets.IndexOf(key); var snapshot = settings.appliedSchema;
                var output = File.ReadAllBytes(settings.output); var generated = File.ReadAllBytes(LocalizationCodeGeneration.Output(settings));
                var shared = LocalizationAuthoring.Assets(settings).SharedData;
                var sharedBytes = File.ReadAllBytes(AssetDatabase.GetAssetPath(shared));
                var entries = LocalizationAuthoring.Assets(settings).AssetTables.Select(table => table.GetEntry(key.entry)).ToArray();
                var tables = LocalizationAuthoring.Assets(settings).AssetTables.Select(table => AssetDatabase.GetAssetPath(table)).ToDictionary(path => path, File.ReadAllBytes);
                settings.assets.RemoveAt(index);
                try {
                    var gate = Assert.Throws<InvalidOperationException>(() => LocalizationRename.Validate(settings));
                    Assert.That(gate.Message, Does.Contain(consumerPath));
                    var apply = Assert.Throws<InvalidOperationException>(() => LocalizationAuthoring.Apply(settings));
                    Assert.That(apply.Message, Does.Contain(consumerPath));
                    Assert.That(settings.appliedSchema, Is.EqualTo(snapshot));
                    Assert.That(File.ReadAllBytes(settings.output), Is.EqualTo(output));
                    Assert.That(File.ReadAllBytes(LocalizationCodeGeneration.Output(settings)), Is.EqualTo(generated));
                    Assert.That(File.ReadAllBytes(AssetDatabase.GetAssetPath(shared)), Is.EqualTo(sharedBytes));
                    Assert.That(shared.GetEntry(key.entry), Is.Not.Null);
                    Assert.That(LocalizationAuthoring.Assets(settings).AssetTables.Select(table => table.GetEntry(key.entry)).ToArray(), Is.EqualTo(entries));
                    foreach (var table in tables) Assert.That(File.ReadAllBytes(table.Key), Is.EqualTo(table.Value), table.Key);
                    Assert.That(File.ReadAllBytes(consumerPath), Is.EqualTo(consumerBytes));
                } finally { settings.assets.Insert(index, key); }
            } finally {
                if (scene.IsValid() && scene.isLoaded) UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true);
                if (nested != null) UnityEngine.Object.DestroyImmediate(nested);
                if (instance != null) UnityEngine.Object.DestroyImmediate(instance);
                if (root != null) UnityEngine.Object.DestroyImmediate(root);
                if (activeScene.IsValid()) UnityEngine.SceneManagement.SceneManager.SetActiveScene(activeScene);
                if (inScene) UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
            }
        }
        [Test] public void UnreadableAssetPreventsCertifyingDeletion() {
            var fixture = ScriptableObject.CreateInstance<LocalizationReferenceFixture>();
            var path = Folder + "/Binary.asset"; AssetDatabase.CreateAsset(fixture, path);
            var bytes = File.ReadAllBytes(path);
            try {
                File.WriteAllBytes(path, new byte[] { 0, 1, 2, 3 });
                UnityEngine.TestTools.LogAssert.Expect(LogType.Error, "Unknown error occurred while loading '" + path + "'.");
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                var error = Assert.Throws<InvalidOperationException>(() => LocalizationReferences.Find(LocalizationAcceptance.SpriteId).ToArray());
                Assert.That(error.Message, Does.Contain("Cannot certify deletion")); Assert.That(error.Message, Does.Contain(path));
            } finally { File.WriteAllBytes(path, bytes); }
        }
        [Test] public void UnrelatedIdentityFieldIsNotALocalizationUsage() {
            var fixture = ScriptableObject.CreateInstance<LocalizationReferenceFixture>(); fixture.id = LocalizationAcceptance.SpriteId;
            var path = Folder + "/Unrelated.asset"; AssetDatabase.CreateAsset(fixture, path);
            Assert.That(LocalizationReferences.Find(LocalizationAcceptance.SpriteId).ToArray(), Does.Not.Contain(path));
        }
        [Test] public void MissingPrefabScriptPreventsCertifyingDeletion() {
            var root = new GameObject("Missing script"); root.SetActive(false);
            var path = Folder + "/MissingScript.prefab";
            try {
                var binding = root.AddComponent<LocalizedImage>(); binding.key = new AssetKey<Sprite>(LocalizationAcceptance.SpriteId);
                var script = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(MonoScript.FromMonoBehaviour(binding)));
                UnityEditor.PrefabUtility.SaveAsPrefabAsset(root, path);
                File.WriteAllText(path, File.ReadAllText(path).Replace(script, "abcdefabcdefabcdefabcdefabcdefab"));
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                var error = Assert.Throws<InvalidOperationException>(() => LocalizationReferences.Find(LocalizationAcceptance.SpriteId).ToArray());
                Assert.That(error.Message, Does.Contain("Cannot certify deletion")); Assert.That(error.Message, Does.Contain(path));
                Assert.That(error.GetBaseException().Message, Does.Contain("script"));
            } finally { UnityEngine.Object.DestroyImmediate(root); }
        }
        [Test] public void DuplicateTextAndRawUnityWritersAreRejected() {
            var root = new GameObject("Fixture"); root.SetActive(false);
            try {
                var target = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text)); target.transform.SetParent(root.transform);
                var first = root.AddComponent<LocalizedLegacyText>(); first.target = target.GetComponent<Text>(); first.key = new TextKey(LocalizationAcceptance.Hello);
                var child = new GameObject("Second"); child.transform.SetParent(root.transform);
                var second = child.AddComponent<LocalizedLegacyText>(); second.target = first.target; second.key = first.key;
                var raw = child.AddComponent<LocalizeStringEvent>();
                raw.StringReference.TableReference = new Guid(LocalizationAuthoring.Find().stringCollection);
                UnityEditor.PrefabUtility.SaveAsPrefabAsset(root, Folder + "/Duplicate.prefab");
                var errors = LocalizationValidation.BindingErrors().ToArray();
                Assert.That(errors.Any(error => error.Contains("two RiseOn bindings")), Is.True);
                Assert.That(errors.Any(error => error.Contains("raw LocalizeStringEvent")), Is.True);
            } finally { UnityEngine.Object.DestroyImmediate(root); }
        }
        [Test] public void EnabledBuildSceneIsValidatedAndRestored() {
            var previous = EditorBuildSettings.scenes;
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
            try {
                var root = new GameObject("Missing image target"); root.SetActive(false);
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
                root.AddComponent<LocalizedImage>();
                var path = Folder + "/MissingTarget.unity";
                UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, path);
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(path, true) };
                Assert.That(LocalizationValidation.BindingErrors().Any(error => error.Contains("Image target is missing")), Is.True);
            } finally { EditorBuildSettings.scenes = previous; UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single); }
        }
        [Test] public void AssetTypeCannotChangeUnderAnAppliedIdentity() {
            var settings = LocalizationAuthoring.Find(); var key = settings.assets.First(); var original = key.kind;
            try {
                key.kind = original is LocalizedAssetKind.Sprite ? LocalizedAssetKind.TmpFont : LocalizedAssetKind.Sprite;
                Assert.That(LocalizationValidation.DataErrors(settings).Any(error => error.Contains("asset type is immutable")), Is.True);
            } finally { key.kind = original; }
        }
        [Test] public void ClearingAssetMappingPreservesItsAddressablesEntry() {
            var settings = LocalizationAuthoring.Find(); var key = settings.assets.First(key => key.kind is LocalizedAssetKind.Sprite);
            var table = LocalizationAuthoring.Assets(settings).GetTable("vi") as UnityEngine.Localization.Tables.AssetTable;
            var sprite = LocalizationAuthoring.MappedAsset(table, key.entry, typeof(Sprite));
            var guid = LocalizationAuthoring.GuidOf(sprite); var entry = LocalizationAuthoring.Addressables.FindAssetEntry(guid);
            var address = entry.address; var group = entry.parentGroup.Guid;
            try {
                LocalizationAuthoring.SetAsset(settings, key, "vi", null);
                Assert.That(LocalizationAuthoring.Addressables.FindAssetEntry(guid), Is.SameAs(entry));
                Assert.That(entry.address, Is.EqualTo(address)); Assert.That(entry.parentGroup.Guid, Is.EqualTo(group));
            } finally { LocalizationAuthoring.SetAsset(settings, key, "vi", sprite); }
        }
        [Test] public void GlobalResolverConflictIsReportedWithoutChangingIt() {
            var original = UnityEditor.Localization.Addressables.AddressableGroupRules.Instance;
            var rules = UnityEngine.Object.Instantiate(original);
            var resolver = new UnityEditor.Localization.Addressables.GroupResolver();
            try {
                rules.AssetResolver = resolver;
                UnityEditor.Localization.Addressables.AddressableGroupRules.Instance = rules;
                Assert.That(LocalizationValidation.IntegrationErrors(LocalizationAuthoring.Find()).Any(error => error.Contains("Localization Group Rules")), Is.True);
                Assert.That(rules.AssetResolver, Is.SameAs(resolver), "Validation must not replace the user's resolver.");
            } finally {
                UnityEditor.Localization.Addressables.AddressableGroupRules.Instance = original;
                UnityEngine.Object.DestroyImmediate(rules);
            }
        }
        [Test] public void MissingTableAddressableIsAnIssueWithoutAnExceptionOrAutomaticRepair() {
            var settings = LocalizationAuthoring.Find();
            var table = LocalizationAuthoring.Texts(settings).GetTable("zh-Hans"); var guid = LocalizationAuthoring.GuidOf(table);
            try {
                LocalizationAuthoring.Addressables.RemoveAssetEntry(guid);
                Assert.That(LocalizationValidation.IntegrationErrors(settings).Any(error => error.Contains("entry drift")), Is.True);
                Assert.That(LocalizationAuthoring.Addressables.FindAssetEntry(guid), Is.Null);
            } finally { LocalizationAuthoring.RepairEntries(settings); }
        }
        [Test] public void UnsupportedSemanticMoveIsRejectedBeforeWritingCallers() {
            var settings = LocalizationAuthoring.Find(); var key = settings.keys.First(key => key.id is LocalizationAcceptance.Hello); var original = key.path;
            const string caller = "Assets/LocalizationAcceptance/RenameCaller.cs"; var bytes = File.ReadAllBytes(caller);
            try { key.path = "Other/Hello"; Assert.Throws<InvalidOperationException>(() => LocalizationRename.Create(settings)); Assert.That(File.ReadAllBytes(caller), Is.EqualTo(bytes)); }
            finally { key.path = original; }
        }
        [Test] public void DeletingKeyWithCallersDoesNotRefactorThemToAnInvalidSymbol() {
            var settings = LocalizationAuthoring.Find(); var key = settings.keys.First(key => key.id is LocalizationAcceptance.Hello); var index = settings.keys.IndexOf(key);
            const string caller = "Assets/LocalizationAcceptance/RenameCaller.cs"; var bytes = File.ReadAllBytes(caller);
            try { settings.keys.Remove(key); Assert.Throws<InvalidOperationException>(() => LocalizationRename.Create(settings)); Assert.That(File.ReadAllBytes(caller), Is.EqualTo(bytes)); }
            finally { settings.keys.Insert(index, key); }
        }
        [Test] public void MissingContentReceiptFailsWithoutBuildingOrRepairing() {
            const string receipt = "Library/RiseOn/LocalizationContent.json";
            var original = File.Exists(receipt) ? File.ReadAllBytes(receipt) : null;
            try {
                if (File.Exists(receipt)) File.Delete(receipt);
                Assert.Throws<UnityEditor.Build.BuildFailedException>(() => LocalizationContentBuild.Validate(LocalizationAuthoring.Find(), EditorUserBuildSettings.activeBuildTarget));
                Assert.That(File.Exists(receipt), Is.False);
            } finally { if (original != null) File.WriteAllBytes(receipt, original); }
        }
        [Test] public void LauncherLocaleDeclarationPreservesOtherFieldsAndRejectsConflict() {
            var library = Path.Combine(Folder, "Gradle/unityLibrary"); var manifest = Path.Combine(Folder, "Gradle/launcher/src/main/AndroidManifest.xml");
            Directory.CreateDirectory(library); Directory.CreateDirectory(Path.GetDirectoryName(manifest));
            File.WriteAllText(manifest, "<manifest xmlns:android=\"http://schemas.android.com/apk/res/android\"><application android:label=\"Keep\" /></manifest>");
            LocalizationNativeBuild.MergeAndroidLauncher(library);
            var document = System.Xml.Linq.XDocument.Load(manifest); System.Xml.Linq.XNamespace android = "http://schemas.android.com/apk/res/android";
            Assert.That((string)document.Root.Element("application").Attribute(android + "label"), Is.EqualTo("Keep"));
            Assert.That((string)document.Root.Element("application").Attribute(android + "localeConfig"), Is.EqualTo("@xml/riseon_locales"));
            document.Root.Element("application").SetAttributeValue(android + "localeConfig", "@xml/game_locales"); document.Save(manifest); var before = File.ReadAllBytes(manifest);
            Assert.Throws<UnityEditor.Build.BuildFailedException>(() => LocalizationNativeBuild.MergeAndroidLauncher(library));
            Assert.That(File.ReadAllBytes(manifest), Is.EqualTo(before));
        }
    }
}
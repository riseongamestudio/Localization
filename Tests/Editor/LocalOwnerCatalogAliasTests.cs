using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEngine;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.ResourceManagement.ResourceProviders;
using RiseOn.Localization.LocalOwnership;
using RiseOn.Localization.LocalOwnership.Editor;

namespace RiseOn.Localization.Tests {
    public sealed class LocalOwnerCatalogAliasTests {
        static LocalOwnerBuildPlan.Row Row(Type type, long localId, params string[] keys) => new() {
            guid = "04df969453990ae4abaff0c0897e1bda",
            localId = localId,
            runtimeType = type.AssemblyQualifiedName,
            keys = keys
        };
        [Test]
        public void BaseAddressGuidLabelAndNamedSubassetKeepExactIdentity() {
            var row = Row(typeof(Material), 6934324024434566560, "font[material]", "guid[material]");
            var standard = new ContentCatalogDataEntry(typeof(Material), "font-path", typeof(BundledAssetProvider).FullName, new object[] { "font", "guid", "Locale-zh-Hant" });
            var order = new[] { new LocalOwnerCatalogAliases.PlayerObject { Identity = row.Identity, RuntimeType = typeof(Material) } };
            var projected = LocalOwnerCatalogAliases.Project(new[] { standard }, new[] { row }, order);
            row.keys = row.keys.Concat(standard.Keys.Cast<string>()).ToArray();
            var catalog = LocalOwnerCatalogAliases.WithNamedAliases(projected, new[] { row });
            Assert.AreEqual(1, catalog.Count);
            CollectionAssert.AreEqual(standard.Keys, catalog.Single().Keys);
            Assert.IsTrue(LocalOwnerRoute.TryResolve(catalog[0].Data as string, catalog[0].InternalId + "[material]", typeof(UnityEngine.Object), out var identity));
            Assert.AreEqual(row.Identity, identity);
            CollectionAssert.AreEqual(new object[] { "font", "guid", "Locale-zh-Hant" }, standard.Keys, "Projection must not mutate stock locations");
        }
        [Test]
        public void TwoAtlasTexturesCannotAcquireAnArbitraryBaseAlias() {
            var stock = new ContentCatalogDataEntry(typeof(Texture2D), "font", typeof(BundledAssetProvider).FullName, new object[] { "font", "guid", "Locale-zh-Hant" });
            Assert.Throws<InvalidOperationException>(() => LocalOwnerCatalogAliases.Project(new[] { stock }, new[] { Row(typeof(Texture2D), 1), Row(typeof(Texture2D), 2) }));
        }
        [Test]
        public void OrderedPlayerMetadataPreservesStockSelectionRatherThanSmallestId() {
            var first = Row(typeof(Texture2D), 99);
            var second = Row(typeof(Texture2D), -99);
            var stock = new ContentCatalogDataEntry(typeof(Texture2D), "font", typeof(BundledAssetProvider).FullName, new object[] { "font", "guid", "label" });
            var order = new[] { new LocalOwnerCatalogAliases.PlayerObject { Identity = first.Identity, RuntimeType = typeof(Texture2D) }, new LocalOwnerCatalogAliases.PlayerObject { Identity = second.Identity, RuntimeType = typeof(Texture2D) } };
            var projected = LocalOwnerCatalogAliases.Project(new[] { stock }, new[] { second, first }, order);
            Assert.AreEqual(first.Identity, LocalOwnerCatalogAliases.Identity(projected.Single()));
            CollectionAssert.AreEqual(stock.Keys, projected.Single().Keys);
        }
        [Test]
        public void StockMainRoutingPrecedesTypedObjectsWhileIdentityStaysSeparate() {
            var main = Row(typeof(ScriptableObject), 11400000, "font", "guid", "label");
            var texture = Row(typeof(Texture2D), -10, "font", "guid", "label", "font[atlas]");
            var order = new[] { new LocalOwnerCatalogAliases.PlayerObject { Identity = main.Identity, RuntimeType = typeof(ScriptableObject) }, new LocalOwnerCatalogAliases.PlayerObject { Identity = texture.Identity, RuntimeType = typeof(Texture2D) } };
            var standard = new[] { new ContentCatalogDataEntry(typeof(Texture2D), "asset-path", typeof(BundledAssetProvider).FullName, new object[] { "font", "guid", "label" }), new ContentCatalogDataEntry(typeof(ScriptableObject), "asset-path", typeof(BundledAssetProvider).FullName, new object[] { "font", "guid", "label" }) };
            var projected = LocalOwnerCatalogAliases.Project(standard, new[] { texture, main }, order);
            var first = projected.OrderBy(e => e.InternalId, StringComparer.Ordinal).First();
            Assert.AreEqual("asset-path", first.InternalId);
            Assert.AreEqual(main.Identity, LocalOwnerCatalogAliases.Identity(first));
            var named = LocalOwnerCatalogAliases.WithNamedAliases(projected, new[] { main, texture }, new Dictionary<string, string> { { main.guid, "asset-path" } });
            Assert.AreEqual(projected.Count, named.Count);
            Assert.IsFalse(named.Any(e => e.Keys.Contains("font[atlas]")));
            Assert.IsTrue(LocalOwnerRoute.TryResolve(named[0].Data as string, named[0].InternalId + "[atlas]", typeof(UnityEngine.Object), out var identity));
            Assert.AreEqual(texture.Identity, identity);
        }
        [Test]
        public void RepeatedTextureTypeKeepsExactNamedSelectionAndRejectsMissingMetadata() {
            var main = Row(typeof(ScriptableObject), 11400000, "font", "guid", "label");
            var a = Row(typeof(Texture2D), 99, "font[a]", "guid[a]", "font", "guid", "label");
            var b = Row(typeof(Texture2D), -99, "font[b]", "guid[b]");
            var order = new[] { main, a, b }.Select(r => new LocalOwnerCatalogAliases.PlayerObject { Identity = r.Identity, RuntimeType = Type.GetType(r.runtimeType, true) }).ToArray();
            var stock = new[] { new ContentCatalogDataEntry(typeof(ScriptableObject), "asset", typeof(BundledAssetProvider).FullName, new object[] { "font", "guid", "label" }), new ContentCatalogDataEntry(typeof(Texture2D), "asset", typeof(BundledAssetProvider).FullName, new object[] { "font", "guid", "label" }) };
            var catalog = LocalOwnerCatalogAliases.WithNamedAliases(LocalOwnerCatalogAliases.Project(stock, new[] { main, a, b }, order), new[] { main, a, b });
            Assert.AreEqual(2, catalog.Count);
            foreach (var e in catalog) {
                Assert.IsTrue(LocalOwnerRoute.TryResolve(e.Data as string, e.InternalId + "[b]", typeof(UnityEngine.Object), out var id));
                Assert.AreEqual(b.Identity, id);
                Assert.IsFalse(LocalOwnerRoute.TryResolve(e.Data as string, e.InternalId + "[missing]", typeof(UnityEngine.Object), out _));
            }
            b.keys = new[] { "unreachable[b]" };
            Assert.Throws<InvalidOperationException>(() => LocalOwnerCatalogAliases.WithNamedAliases(LocalOwnerCatalogAliases.Project(stock, new[] { main, a, b }, order), new[] { main, a, b }));
        }
        [Test]
        public void FirstCompatiblePlayerObjectCannotBeSkippedWhenNotPrepared() {
            var known = Row(typeof(Texture2D), 2);
            var missing = Row(typeof(Texture2D), 1);
            var stock = new ContentCatalogDataEntry(typeof(Texture2D), "font", typeof(BundledAssetProvider).FullName, new object[] { "font" });
            var order = new[] { new LocalOwnerCatalogAliases.PlayerObject { Identity = missing.Identity, RuntimeType = typeof(Texture2D) }, new LocalOwnerCatalogAliases.PlayerObject { Identity = known.Identity, RuntimeType = typeof(Texture2D) } };
            Assert.Throws<InvalidOperationException>(() => LocalOwnerCatalogAliases.Project(new[] { stock }, new[] { known }, order));
        }
        [Test]
        public void DuplicatePlayerMetadataFailsClosed() {
            var known = Row(typeof(Texture2D), 2);
            var stock = new ContentCatalogDataEntry(typeof(Texture2D), "font", typeof(BundledAssetProvider).FullName, new object[] { "font" });
            var item = new LocalOwnerCatalogAliases.PlayerObject { Identity = known.Identity, RuntimeType = typeof(Texture2D) };
            Assert.Throws<InvalidOperationException>(() => LocalOwnerCatalogAliases.Project(new[] { stock }, new[] { known }, new[] { item, item }));
        }
        [Test]
        public void MissingPersistentRepresentationFailsClosed() {
            var stock = new ContentCatalogDataEntry(typeof(Material), "font", typeof(BundledAssetProvider).FullName, new object[] { "font" });
            Assert.Throws<InvalidOperationException>(() => LocalOwnerCatalogAliases.Project(new[] { stock }, new[] { Row(typeof(Texture2D), 1) }));
        }
        [Test]
        public void StaleKeysCannotBeSilentlyRegeneratedDuringBuild() {
            var row = Row(typeof(Material), 1, "old");
            var stock = new ContentCatalogDataEntry(typeof(Material), "font", typeof(BundledAssetProvider).FullName, new object[] { "new" });
            Assert.Throws<InvalidOperationException>(() => LocalOwnerCatalogAliases.WithNamedAliases(LocalOwnerCatalogAliases.Project(new[] { stock }, new[] { row }), new[] { row }));
        }
        // Uses the actual Addressables generator and persistent AssetDatabase identities.
        // This test is supplied for the downstream Unity run; command-line model tests
        // deliberately do not claim to have executed the AssetDatabase.
        [Test]
        public void ActualAddressablesGeneratorProjectsUniqueImportedSubassetTypes() {
            var root = "Assets/__LocalOwnerAliasTest_" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", root.Substring("Assets/".Length));
            var defaultSettings = UnityEditor.AddressableAssets.AddressableAssetSettingsDefaultObject.Settings;
            var defaultGroups = defaultSettings == null ? Array.Empty<string>() : defaultSettings.groups.Select(g => g == null ? "<missing>" : AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(g))).ToArray();
            AddressableAssetGroup transientGroup = null;
            try {
                var settings = AddressableAssetSettings.Create(root, "Settings", false, true);
                var group = settings.CreateGroup(root.Substring("Assets/".Length) + "_Owners", false, false, false, null, typeof(BundledAssetGroupSchema));
                transientGroup = group;
                var schema = group.GetSchema<BundledAssetGroupSchema>();
                schema.IncludeAddressInCatalog = true;
                schema.IncludeGUIDInCatalog = true;
                schema.IncludeLabelsInCatalog = true;
                var shader = Shader.Find("UI/Default");
                Assert.IsNotNull(shader);
                var material = new Material(shader) { name = "Material" };
                var texture = new Texture2D(2, 2) { name = "Atlas" };
                var path = root + "/Material.asset";
                AssetDatabase.CreateAsset(material, path);
                AssetDatabase.AddObjectToAsset(texture, path);
                AssetDatabase.SaveAssets();
                AssetDatabase.ImportAsset(path);
                var entry = settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(path), group);
                entry.address = "font";
                entry.SetLabel("Locale-zh-Hant", true, true);
                var before = EditorJsonUtility.ToJson(group) + EditorJsonUtility.ToJson(schema);
                var catalog = new List<ContentCatalogDataEntry>();
                entry.CreateCatalogEntries(catalog, true, typeof(BundledAssetProvider).FullName, Array.Empty<object>(), null, null, new HashSet<Type>(), true, true, true, null, schema.IncludeFolderKeysInCatalog, schema.IncludeAddressesForFolderChildren);
                var variants = new[] { AssetDatabase.LoadMainAssetAtPath(path) }.Concat(AssetDatabase.LoadAllAssetRepresentationsAtPath(path)).Where(o => o != null && o is not Component).Distinct();
                var rows = variants.Select(o => { AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o, out string guid, out long id); return new LocalOwnerBuildPlan.Row { guid = guid, localId = id, runtimeType = o.GetType().AssemblyQualifiedName }; }).ToArray();
                var projected = LocalOwnerCatalogAliases.Project(catalog, rows);
                Assert.IsTrue(catalog.Any(e => e.ResourceType == typeof(Texture2D)), "The actual builder must expose the typed texture base alias");
                foreach (var alias in catalog) {
                    var expected = rows.Single(r => alias.ResourceType.IsAssignableFrom(Type.GetType(r.runtimeType, true)));
                    var actual = projected.Single(e => e.ResourceType == alias.ResourceType);
                    Assert.AreEqual(expected.Identity, actual.InternalId);
                    CollectionAssert.AreEqual(alias.Keys, actual.Keys);
                }
                Assert.AreEqual(before, EditorJsonUtility.ToJson(group) + EditorJsonUtility.ToJson(schema));
            } finally {
                // Stock Addressables postprocessing admits imported groups into the
                // default settings even when this fixture owns separate settings.
                // Remove only our still-live group before deleting its asset, so a
                // later Editor/player build cannot inherit a dangling group reference.
                if (defaultSettings != null && transientGroup != null && defaultSettings.groups.Contains(transientGroup)) {
                    defaultSettings.RemoveGroup(transientGroup);
                    AssetDatabase.SaveAssetIfDirty(defaultSettings);
                }
                AssetDatabase.DeleteAsset(root);
                if (defaultSettings != null)
                    CollectionAssert.AreEquivalent(defaultGroups, defaultSettings.groups.Select(g => g == null ? "<missing>" : AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(g))).ToArray(), "Fixture must preserve every pre-existing default group reference");
            }
        }
    }
}
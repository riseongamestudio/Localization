using System;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using RiseOn.Localization.LocalOwnership;
using RiseOn.Localization.LocalOwnership.Editor;
namespace RiseOn.Localization.Tests {
    public sealed class LocalOwnerPreparedStateTests {
        private string root, indexPath; private Texture2D source; private LocalOwnerBuildPlan plan;
        [SetUp]
        public void SetUp() {
            root = "Assets/LocalOwnerPreparedStateTests_" + System.Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(root + "/RiseOnLocalization/Owners");
            AssetDatabase.Refresh();
            source = new Texture2D(1, 1);
            AssetDatabase.CreateAsset(source, root + "/source.asset");
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source, out string guid, out long id);
            var row = new LocalOwnerBuildPlan.Row { guid = guid, localId = id, resource = "RiseOnLocalization/Owners/" + guid + "_" + id, runtimeType = typeof(Texture2D).AssemblyQualifiedName, keys = new[] { "shared" } };
            plan = new LocalOwnerBuildPlan { sourceStamp = "persistent fixture", selectedGuids = new[] { guid }, sourceIdentities = new[] { guid + ":" + id }, rows = new[] { row } };
            plan.fingerprint = plan.ComputeFingerprint();
            indexPath = root + "/index.asset";
        }
        [TearDown]
        public void TearDown() {
            AssetDatabase.DeleteAsset(root);
        }
        private void Holder(LocalOwnerBuildPlan.Row row, string path = null) {
            var holder = ScriptableObject.CreateInstance<LocalOwnerHolder>();
            holder.guid = row.guid;
            holder.localId = row.localId;
            holder.asset = source;
            AssetDatabase.CreateAsset(holder, path ?? root + "/" + row.resource + ".asset");
            AssetDatabase.SaveAssets();
        }
        private void Index() {
            var index = ScriptableObject.CreateInstance<LocalOwnerIndex>();
            index.preparedJson = JsonUtility.ToJson(plan);
            AssetDatabase.CreateAsset(index, indexPath);
            AssetDatabase.SaveAssets();
        }
        [Test]
        public void MissingIndexWithRealHolderFailsWithoutDeletingOrMutating() {
            Holder(plan.rows[0]);
            var path = root + "/" + plan.rows[0].resource + ".asset";
            var before = File.ReadAllBytes(path);
            Assert.Throws<InvalidOperationException>(() => LocalOwnerAuthoring.ReadPrepared(indexPath, root));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(before));
        }
        [Test]
        public void ExactIndexMetadataRecoveryMakesHolderOwnedAgain() {
            Holder(plan.rows[0]);
            Index();
            var bytes = File.ReadAllBytes(indexPath);
            var meta = File.ReadAllBytes(indexPath + ".meta");
            var guid = AssetDatabase.AssetPathToGUID(indexPath);
            AssetDatabase.DeleteAsset(indexPath);
            Assert.Throws<InvalidOperationException>(() => LocalOwnerAuthoring.ReadPrepared(indexPath, root));
            File.WriteAllBytes(indexPath, bytes);
            File.WriteAllBytes(indexPath + ".meta", meta);
            AssetDatabase.ImportAsset(indexPath, ImportAssetOptions.ForceSynchronousImport);
            Assert.That(AssetDatabase.AssetPathToGUID(indexPath), Is.EqualTo(guid));
            Assert.That(LocalOwnerAuthoring.ReadPrepared(indexPath, root).fingerprint, Is.EqualTo(plan.fingerprint));
        }
        [Test]
        public void InterruptedNewHolderIsRejectedEvenWhenOldIndexExists() {
            Holder(plan.rows[0]);
            Index();
            Holder(plan.rows[0], root + "/RiseOnLocalization/Owners/orphan.asset");
            Assert.Throws<InvalidOperationException>(() => LocalOwnerAuthoring.ReadPrepared(indexPath, root));
            Assert.That(File.Exists(indexPath), Is.True);
        }
        [Test]
        public void MissingIndexedHolderCanBeRepreparedButConflictingIdentityCannot() {
            Index();
            Assert.That(LocalOwnerAuthoring.ReadPrepared(indexPath, root).fingerprint, Is.EqualTo(plan.fingerprint));
            Holder(plan.rows[0]);
            var holder = AssetDatabase.LoadAssetAtPath<LocalOwnerHolder>(root + "/" + plan.rows[0].resource + ".asset");
            holder.localId++;
            EditorUtility.SetDirty(holder);
            AssetDatabase.SaveAssets();
            Assert.Throws<InvalidOperationException>(() => LocalOwnerAuthoring.ReadPrepared(indexPath, root));
        }
    }
}
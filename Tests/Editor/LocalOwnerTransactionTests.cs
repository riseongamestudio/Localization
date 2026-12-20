using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using RiseOn.Localization.Editor;
using RiseOn.Localization.LocalOwnership;
using RiseOn.Localization.LocalOwnership.Editor;
namespace RiseOn.Localization.Tests {
    // A real Unity AssetDatabase callback. It vetoes only the fixture's exact path.
    public sealed class LocalOwnerDeleteVeto : AssetModificationProcessor {
        internal static string PathToVeto;
        internal static int Calls;
        internal static bool PretendSuccess;
        private static AssetDeleteResult OnWillDeleteAsset(string path, RemoveAssetOptions options) {
            if (path != PathToVeto)
                return AssetDeleteResult.DidNotDelete;
            Calls++;
            return PretendSuccess ? AssetDeleteResult.DidDelete : AssetDeleteResult.FailedDelete;
        }
    }
    public sealed class LocalOwnerTransactionTests {
        private string root, index, holder; private Texture2D source; private LocalOwnerBuildPlan plan;
        [SetUp]
        public void SetUp() {
            root = "Assets/LocalOwnerTransactionTests_" + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(root + "/RiseOnLocalization/Owners");
            AssetDatabase.Refresh();
            source = new Texture2D(1, 1);
            AssetDatabase.CreateAsset(source, root + "/source.asset");
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source, out string guid, out long id);
            var row = new LocalOwnerBuildPlan.Row { guid = guid, localId = id, resource = "RiseOnLocalization/Owners/" + guid + "_" + id, runtimeType = typeof(Texture2D).AssemblyQualifiedName, keys = new[] { "fixture" } };
            plan = new LocalOwnerBuildPlan { sourceStamp = "transaction fixture", selectedGuids = new[] { guid }, sourceIdentities = new[] { guid + ":" + id }, rows = new[] { row } };
            plan.fingerprint = plan.ComputeFingerprint();
            index = root + "/index.asset";
            holder = root + "/" + row.resource + ".asset";
        }
        [TearDown]
        public void TearDown() {
            LocalOwnerDeleteVeto.PathToVeto = null;
            LocalOwnerDeleteVeto.PretendSuccess = false;
            AssetDatabase.DeleteAsset(root);
            if (Directory.Exists(root))
                Directory.Delete(root, true);
            if (File.Exists(root + ".meta"))
                File.Delete(root + ".meta");
            AssetDatabase.Refresh();
        }
        private void Prepare() {
            var h = ScriptableObject.CreateInstance<LocalOwnerHolder>();
            h.guid = plan.rows[0].guid;
            h.localId = plan.rows[0].localId;
            h.asset = source;
            AssetDatabase.CreateAsset(h, holder);
            var i = ScriptableObject.CreateInstance<LocalOwnerIndex>();
            i.preparedJson = JsonUtility.ToJson(plan);
            AssetDatabase.CreateAsset(i, index);
            AssetDatabase.SaveAssets();
        }
        internal static void ImportInvalid(string path) {
            File.WriteAllText(path, "not a Unity serialized asset\n");
            var prior = LogAssert.ignoreFailingMessages;
            try {
                LogAssert.ignoreFailingMessages = true;
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            } finally { LogAssert.ignoreFailingMessages = prior; }
            Assert.That(AssetDatabase.LoadMainAssetAtPath(path), Is.Null, "fixture must actually be unimportable");
            Assert.That(File.Exists(path), Is.True);
        }
        [Test]
        public void FailedHolderDeleteRetainsExactIndexAndCanRetry() {
            Prepare();
            var bytes = File.ReadAllBytes(index);
            var meta = File.ReadAllBytes(index + ".meta");
            LocalOwnerDeleteVeto.PathToVeto = holder;
            LocalOwnerDeleteVeto.Calls = 0;
            Assert.Throws<InvalidOperationException>(() => LocalOwnerAuthoring.RemovePrepared(index, root));
            Assert.That(LocalOwnerDeleteVeto.Calls, Is.GreaterThan(0));
            Assert.That(File.ReadAllBytes(index), Is.EqualTo(bytes));
            Assert.That(File.ReadAllBytes(index + ".meta"), Is.EqualTo(meta));
            Assert.That(File.Exists(holder), Is.True);
            LocalOwnerDeleteVeto.PathToVeto = null;
            LocalOwnerAuthoring.RemovePrepared(index, root);
            Assert.That(File.Exists(index) || File.Exists(index + ".meta") || File.Exists(holder) || File.Exists(holder + ".meta"), Is.False);
        }
        [Test]
        public void FailedIndexDeleteRetainsRecoveryAuthorityAfterHolderRemoval() {
            Prepare();
            var bytes = File.ReadAllBytes(index);
            LocalOwnerDeleteVeto.PathToVeto = index;
            Assert.Throws<InvalidOperationException>(() => LocalOwnerAuthoring.RemovePrepared(index, root));
            Assert.That(File.ReadAllBytes(index), Is.EqualTo(bytes));
            Assert.That(File.Exists(holder), Is.False);
            LocalOwnerDeleteVeto.PathToVeto = null;
            LocalOwnerAuthoring.RemovePrepared(index, root);
            Assert.That(File.Exists(index) || File.Exists(index + ".meta"), Is.False);
        }
        [Test]
        public void ReportedDeleteSuccessWithoutByteRemovalIsRejected() {
            Prepare();
            var bytes = File.ReadAllBytes(index);
            LocalOwnerDeleteVeto.PathToVeto = holder;
            LocalOwnerDeleteVeto.PretendSuccess = true;
            Assert.Throws<InvalidOperationException>(() => LocalOwnerAuthoring.RemovePrepared(index, root));
            Assert.That(File.Exists(holder), Is.True);
            Assert.That(File.ReadAllBytes(index), Is.EqualTo(bytes));
            LocalOwnerDeleteVeto.PathToVeto = null;
            LocalOwnerDeleteVeto.PretendSuccess = false;
            LocalOwnerAuthoring.RemovePrepared(index, root);
        }
        [Test]
        public void UnimportableIndexBytesAreNotAbsence() {
            ImportInvalid(index);
            var bytes = File.ReadAllBytes(index);
            Assert.Throws<InvalidOperationException>(() => LocalOwnerAuthoring.ReadPrepared(index, root));
            Assert.That(File.ReadAllBytes(index), Is.EqualTo(bytes));
        }
        [Test]
        public void UnimportableIndexedHolderRetainsExactIndex() {
            Prepare();
            var bytes = File.ReadAllBytes(index);
            AssetDatabase.DeleteAsset(holder);
            ImportInvalid(holder);
            Assert.Throws<InvalidOperationException>(() => LocalOwnerAuthoring.RemovePrepared(index, root));
            Assert.That(File.ReadAllBytes(index), Is.EqualTo(bytes));
            Assert.That(File.Exists(holder), Is.True);
        }
        [Test]
        public void OrphanIndexMetadataIsRejected() {
            File.WriteAllText(index + ".meta", "fileFormatVersion: 2\nguid: 11111111111111111111111111111111\n");
            Assert.Throws<InvalidOperationException>(() => LocalOwnerAuthoring.ReadPrepared(index, root));
            Assert.That(File.Exists(index + ".meta"), Is.True);
        }
        [Test]
        public void OrphanIndexedHolderMetadataIsRejected() {
            Prepare();
            var meta = File.ReadAllBytes(holder + ".meta");
            AssetDatabase.DeleteAsset(holder);
            File.WriteAllBytes(holder + ".meta", meta);
            Assert.Throws<InvalidOperationException>(() => LocalOwnerAuthoring.ReadPrepared(index, root));
            Assert.That(File.Exists(index), Is.True);
        }
        [Test]
        public void UnindexedNonAssetResourcesFileIsRejected() {
            Prepare();
            var path = root + "/RiseOnLocalization/Owners/unrelated.txt";
            File.WriteAllText(path, "unrelated");
            Assert.Throws<InvalidOperationException>(() => LocalOwnerAuthoring.RemovePrepared(index, root));
            Assert.That(File.ReadAllText(path), Is.EqualTo("unrelated"));
        }
        [Test]
        public void WrongTypedImportedBuilderIsPreserved() {
            var path = root + "/builder.asset";
            AssetDatabase.CreateAsset(new Texture2D(1, 1), path);
            var bytes = File.ReadAllBytes(path);
            Assert.Throws<InvalidOperationException>(() => LocalOwnerIntegration.ReadBuilder(path));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(bytes));
        }
        [Test]
        public void UnimportableBuilderBytesArePreserved() {
            var path = root + "/builder.asset";
            ImportInvalid(path);
            var bytes = File.ReadAllBytes(path);
            Assert.Throws<InvalidOperationException>(() => LocalOwnerIntegration.ReadBuilder(path));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(bytes));
        }
        [Test]
        public void OrphanBuilderMetadataIsPreserved() {
            var path = root + "/builder.asset";
            File.WriteAllText(path + ".meta", "fileFormatVersion: 2\nguid: 22222222222222222222222222222222\n");
            Assert.Throws<InvalidOperationException>(() => LocalOwnerIntegration.ReadBuilder(path));
            Assert.That(File.Exists(path + ".meta"), Is.True);
        }
    }
}
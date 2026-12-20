using System;
using System.Reflection;
using NUnit.Framework;
using RiseOn.Localization.Editor;
using UnityEditor;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.Localization.Addressables;
using UnityEngine;

namespace RiseOn.Localization.Tests {
    internal sealed class LocalizationUserGroupTests {
        private string folder;
        private AddressableAssetSettings settings;
        [SetUp] public void Setup() {
            folder = "Assets/RiseOnGroupPreservationTests-" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", folder.Substring("Assets/".Length));
            settings = AddressableAssetSettings.Create(folder, "Settings", false, true);
        }
        [TearDown] public void Cleanup() { AssetDatabase.DeleteAsset(folder); }

        [Test] public void ExistingEntryAndAnalyzeKeepOwnershipWhileNewAssetsUseOriginalPolicy() {
            var owner = settings.CreateGroup("Game-owned", false, false, false, null);
            var source = new Texture2D(1, 1); AssetDatabase.CreateAsset(source, folder + "/Existing.asset");
            var guid = AssetDatabase.AssetPathToGUID(folder + "/Existing.asset");
            var entry = settings.CreateOrMoveEntry(guid, owner, false);
            entry.address = "game/address"; entry.SetLabel("game-label", true, true);
            var resolver = new PreserveExistingGroupResolver(new GroupResolver("New assets") { MarkEntriesReadOnly = true });
            var count = settings.groups.Count;
            Assert.That(resolver.AddToGroup(source, null, settings, true), Is.SameAs(entry));
            Assert.That(resolver.GetExpectedGroupName(null, source, settings), Is.EqualTo("Game-owned"));
            Assert.That(settings.groups.Count, Is.EqualTo(count));
            Assert.That(entry.parentGroup, Is.SameAs(owner));
            Assert.That(entry.address, Is.EqualTo("game/address"));
            Assert.That(entry.labels, Is.EquivalentTo(new[] { "game-label" }));
            Assert.That(entry.ReadOnly, Is.False);
            var fresh = new Texture2D(1, 1); AssetDatabase.CreateAsset(fresh, folder + "/New.asset");
            var added = resolver.AddToGroup(fresh, null, settings, true);
            Assert.That(added.parentGroup.Name, Is.EqualTo("New assets"));
            Assert.That(added.ReadOnly, Is.True);
        }
        [Test] public void MigrationCopyPreservesOriginalAndRoundTripsSerializedFallbackPolicy() {
            var original = ScriptableObject.CreateInstance<AddressableGroupRules>();
            var copy = UnityEngine.Object.Instantiate(original);
            var restored = ScriptableObject.CreateInstance<AddressableGroupRules>();
            try {
                original.AssetResolver = new GroupResolver("Original-custom-name") { MarkEntriesReadOnly = false };
                UnityEngine.Object.DestroyImmediate(copy); copy = UnityEngine.Object.Instantiate(original);
                LocalizationUserGroups.ConfigureCopy(copy);
                Assert.That(original.AssetResolver, Is.Not.InstanceOf<PreserveExistingGroupResolver>());
                Assert.That(LocalizationUserGroups.Respects(copy), Is.True);
                var resolver = copy.AssetResolver; LocalizationUserGroups.ConfigureCopy(copy);
                Assert.That(copy.AssetResolver, Is.SameAs(resolver));
                EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(copy), restored);
                Assert.That(LocalizationUserGroups.Respects(restored), Is.True);
                var fresh = new Texture2D(1, 1); AssetDatabase.CreateAsset(fresh, folder + "/RoundTrip.asset");
                var added = restored.AssetResolver.AddToGroup(fresh, null, settings, false);
                Assert.That(added.parentGroup.Name, Is.EqualTo("Original-custom-name"));
                Assert.That(added.ReadOnly, Is.False);
                var resources = typeof(AddressableGroupRules).GetProperty("ResourceTablesResolver", BindingFlags.Instance | BindingFlags.Public);
                if (resources != null) Assert.That(resources.GetValue(restored), Is.InstanceOf<PreserveExistingGroupResolver>());
            } finally { UnityEngine.Object.DestroyImmediate(original); UnityEngine.Object.DestroyImmediate(copy); UnityEngine.Object.DestroyImmediate(restored); }
        }
        [Test] public void MissingCapabilityAndDamagedWrapperAreNeverAccepted() {
            var legacyFlag = typeof(GroupResolver).GetProperty("RespectUserGroups", BindingFlags.Instance | BindingFlags.Public);
            if (legacyFlag == null) Assert.That(LocalizationUserGroups.Respects(new GroupResolver()), Is.False);
            Assert.That(LocalizationUserGroups.Respects((GroupResolver)null), Is.False);
            Assert.That(LocalizationUserGroups.Respects(new PreserveExistingGroupResolver()), Is.False);
            var temporary = new Texture2D(1, 1);
            try {
                Assert.Throws<InvalidOperationException>(() => new PreserveExistingGroupResolver(new GroupResolver()).AddToGroup(temporary, null, settings, false));
            } finally { UnityEngine.Object.DestroyImmediate(temporary); }
        }
    }
}
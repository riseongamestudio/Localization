using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using RiseOn.Localization.Editor;

namespace RiseOn.Localization.Tests {
    internal sealed class LocalizationOpeningCostTests {
        [Test] public void BatchedGlyphCoverageMatchesScalarFontEngineChecks() {
            var settings = LocalizationAuthoring.Find();
            Assert.That(settings, Is.Not.Null);
            var sources = settings.presentationFonts.Select(row => LocalizationFontData.Source(row.asset)).Where(font => font != null).Distinct().ToArray();
            Assert.That(sources, Is.Not.Empty);
            uint[] scalars = { 0, 32, 65, 0xE9, 0x301, 0x5D0, 0x628, 0x64E, 0xE17, 0xE48, 0x4E00, 0x1F600, 0x10FFFF };
            var batch = new LocalizationGlyphCoverage(scalars);
            foreach (var source in sources) foreach (var scalar in scalars)
                Assert.That(batch.Contains(source, scalar), Is.EqualTo(LocalizationFontData.Contains(source, scalar)), source.name + " U+" + scalar.ToString("X"));
            foreach (var source in sources.Reverse()) foreach (var scalar in scalars.Reverse())
                Assert.That(batch.Contains(source, scalar), Is.EqualTo(LocalizationFontData.Contains(source, scalar)), "Another caller may have switched the globally loaded face.");
        }
        [Test] public void RevisionInvalidatesPositiveAndNegativeStaticCoverage() {
            var source = new Font();
            try {
                Assert.That(source.dynamic, Is.False);
                source.characterInfo = new[] { new CharacterInfo { index = 65 } };
                var batch = new LocalizationGlyphCoverage(new uint[] { 65, 66 });
                Assert.That(batch.Contains(source, 65), Is.True); Assert.That(batch.Contains(source, 66), Is.False);
                source.characterInfo = new[] { new CharacterInfo { index = 66 } };
                LocalizationValidation.Invalidate();
                Assert.That(batch.Contains(source, 65), Is.False); Assert.That(batch.Contains(source, 66), Is.True);
                Assert.Throws<ArgumentOutOfRangeException>(() => batch.Contains(source, 67));
            } finally { UnityEngine.Object.DestroyImmediate(source); LocalizationValidation.Invalidate(); }
        }
        [Test] public void EveryPassReadsTheCurrentFontEvenWithoutAnEditorEvent() {
            var source = new Font();
            try {
                source.characterInfo = new[] { new CharacterInfo { index = 65 } };
                Assert.That(new LocalizationGlyphCoverage(new uint[] { 65 }).Contains(source, 65), Is.True);
                source.characterInfo = Array.Empty<CharacterInfo>();
                Assert.That(new LocalizationGlyphCoverage(new uint[] { 65 }).Contains(source, 65), Is.False);
            } finally { UnityEngine.Object.DestroyImmediate(source); }
        }
        [Test] public void PrefabPathCachePreservesTheFullOrderedSearchAndImportMoveDeleteFreshness() {
            const string folder = "Assets/LocalizationOpeningCostTests";
            Assert.That(AssetDatabase.IsValidFolder(folder), Is.False, "Do not overwrite any existing fixture.");
            GameObject root = null;
            try {
                AssetDatabase.CreateFolder("Assets", "LocalizationOpeningCostTests");
                LocalizationPrefabPaths.Invalidate(); AssertPaths();
                root = new GameObject("Opening cost fixture"); root.SetActive(false);
                var first = folder + "/First.prefab"; var second = folder + "/Second.prefab";
                PrefabUtility.SaveAsPrefabAsset(root, first);
                AssetDatabase.ImportAsset(first, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                AssertPaths(); Assert.That(LocalizationPrefabPaths.All, Does.Contain(first));
                Assert.That(AssetDatabase.MoveAsset(first, second), Is.Empty);
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                AssertPaths(); Assert.That(LocalizationPrefabPaths.All, Does.Contain(second)); Assert.That(LocalizationPrefabPaths.All, Does.Not.Contain(first));
                Assert.That(AssetDatabase.DeleteAsset(second), Is.True);
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                AssertPaths(); Assert.That(LocalizationPrefabPaths.All, Does.Not.Contain(second));
            } finally { if (root != null) UnityEngine.Object.DestroyImmediate(root); AssetDatabase.DeleteAsset(folder); LocalizationPrefabPaths.Invalidate(); }
            static void AssertPaths() {
                Assert.That(LocalizationPrefabPaths.All, Is.EqualTo(AssetDatabase.FindAssets("t:Prefab").Select(AssetDatabase.GUIDToAssetPath).OrderBy(path => path, StringComparer.Ordinal).ToArray()));
            }
        }
    }
}
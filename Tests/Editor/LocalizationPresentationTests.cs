using System;
using System.Linq;
using System.IO;
using TMPro;
using UnityEditor;
using NUnit.Framework;
using UnityEngine;

namespace RiseOn.Localization.Tests {
    internal sealed class LocalizationPresentationTests {
        [Test] public void AdditionalScriptsAreIndependentOfSelectableLocalesAndEnterTheSchema() {
            var settings = ScriptableObject.CreateInstance<LocalizationSettings>();
            try {
                var plain = AuthoringSchema.Encode(settings);
                Assert.That(PresentationRequirements.Required(settings), Is.EqualTo(PresentationScripts.None));
                settings.presentationScripts = PresentationScripts.Arabic | PresentationScripts.Thai;
                Assert.That(settings.languages.Single().tag, Is.EqualTo("en"));
                Assert.That(PresentationRequirements.Required(settings), Is.EqualTo(PresentationScripts.Arabic | PresentationScripts.Thai));
                Assert.That(AuthoringSchema.Encode(settings), Is.Not.EqualTo(plain));
                settings.presentationScripts = PresentationScripts.None;
                settings.languages.Add(new LanguageDefinition { tag = "he" });
                Assert.That(PresentationRequirements.Required(settings), Is.EqualTo(PresentationScripts.Hebrew));
            } finally { UnityEngine.Object.DestroyImmediate(settings); }
        }
        [Test] public void ContentAnalysisAndPlainNamesDoNotUseTheUiLanguage() {
            Assert.That(PresentationRequirements.Analyze("Shop سلام สวัสดี", false), Is.EqualTo(PresentationScripts.Arabic | PresentationScripts.Thai));
            Assert.That(PresentationRequirements.Analyze("<noparse><اسم></noparse>", true), Is.EqualTo(PresentationScripts.Arabic));
            Assert.That(PresentationRequirements.Analyze("<color=red>Shop</color>", true), Is.EqualTo(PresentationScripts.None));
            Assert.That(PresentationRequirements.Analyze("<اسم>", false), Is.EqualTo(PresentationScripts.Arabic));
            Assert.Throws<NotSupportedException>(() => PresentationRequirements.Analyze("नमस्ते", false));
            Assert.That(PresentationRequirements.Analyze("नमस्ते", false, false), Is.EqualTo(PresentationScripts.None), "Catalog validation is renderer independent; only TMP presentation rejects unsupported complex scripts");
            Assert.That(TextPresentationOptions.ForLocale("ar-EG").Direction, Is.EqualTo(TextPresentationDirection.RightToLeft));
            Assert.That(TextPresentationOptions.ForUserText().Direction, Is.EqualTo(TextPresentationDirection.FirstStrong));
            Assert.Throws<FormatException>(() => TextPresentationOptions.ForLocale("not_a_tag"));
        }
        [Test] public void MixedRtlRunReordersInsideAnLtrParagraphAndFirstStrongSkipsIsolates() {
            var text = "A אב B"; var scalars = text.Select(character => (int)character).ToArray();
            var order = TmpBidi.Order(scalars, TmpBidi.Levels(scalars, 0), 0, scalars.Length, 0);
            Assert.That(new string(order.Select(index => text[index]).ToArray()), Is.EqualTo("A בא B"));
            var isolated = "\u2067אב\u2069 A".Select(character => (int)character).ToArray();
            var firstStrong = TmpBidi.Levels(isolated, 2);
            Assert.That(firstStrong.Last(), Is.EqualTo(0), "First-strong paragraph resolution ignores nested isolate content");
        }
        [Test] public void RawRootCapturesTheDeclaredAssetAndExactLocalFileIdWithoutAnAssetTable() {
            var settings = Editor.LocalizationAuthoring.Find();
            var original = settings.presentationFonts.Single().asset;
            Assert.That(settings.assets, Is.Empty, "The raw fixture must not rely on localized asset keys");
            var binding = Editor.TmpPresentationRootAuthoring.Capture(original);
            Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original, out string guid, out long localId), Is.True);
            Assert.That(binding.asset, Is.SameAs(original));
            Assert.That(binding.guid, Is.EqualTo(guid)); Assert.That(binding.localId, Is.EqualTo(localId));
            Assert.Throws<InvalidOperationException>(() => Editor.TmpPresentationRootAuthoring.Capture(original.fallbackFontAssetTable[0]));
            Assert.That(Editor.LocalizationFontData.TryMappings(settings, out var rows, out var error), Is.True, error);
            var row = rows.Single(item => item.address == binding.Address);
            Assert.That(row.localId, Is.EqualTo(localId)); Assert.That(row.asset, Is.SameAs(original));
            var duplicate = new PresentationFont { asset = original, identity = guid };
            settings.presentationFonts.Add(duplicate);
            try {
                Assert.Throws<InvalidOperationException>(() => Editor.TmpPresentationRootAuthoring.Capture(original));
                Assert.That(Editor.LocalizationFontData.TryMappings(settings, out _, out _), Is.False);
            } finally { settings.presentationFonts.Remove(duplicate); }
        }
        [Test] public void MappedFontUsesThePreparedGraphWithoutRegisteringBundleCopies() {
            var source = Editor.LocalizationAuthoring.Find().presentationFonts[0].asset;
            var canonical = UnityEngine.Object.Instantiate(source);
            var bundled = UnityEngine.Object.Instantiate(source);
            var fallback = UnityEngine.Object.Instantiate(source.fallbackFontAssetTable[0]);
            var other = UnityEngine.Object.Instantiate(source);
            var data = ScriptableObject.CreateInstance<FontData>();
            const string address = "0123456789abcdef0123456789abcdef[Body]";
            try {
                canonical.name = bundled.name = other.name = "Same display name";
                bundled.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset> { fallback };
                var prepared = new FontData.Entry { asset = canonical };
                FontData.registered.Add(canonical, prepared);
                FontData.registered.Add(other, new FontData.Entry { asset = other });
                data.mappings.Add(new FontData.Mapping { address = address, asset = canonical, localId = 11400000 });
                Assert.Throws<InvalidOperationException>(() => FontData.Get(bundled));
                var mapped = data.Resolve(address, bundled);
                Assert.That(mapped, Is.SameAs(canonical));
                Assert.That(mapped.fallbackFontAssetTable[0], Is.SameAs(source.fallbackFontAssetTable[0]));
                Assert.That(bundled.fallbackFontAssetTable[0], Is.SameAs(fallback));
                Assert.That(FontData.Get(mapped), Is.SameAs(prepared));
                Assert.That(FontData.registered.ContainsKey(bundled), Is.False);
                Assert.That(FontData.registered.ContainsKey(fallback), Is.False);
                Assert.That(data.Resolve(address, canonical), Is.SameAs(canonical));
                Assert.Throws<InvalidOperationException>(() => data.Resolve(address, bundled, 11400001));
                Assert.Throws<InvalidOperationException>(() => data.Resolve(address, other));
                Assert.Throws<InvalidOperationException>(() => data.Resolve(address.Replace("[Body]", "[Header]"), bundled));
                Assert.Throws<InvalidOperationException>(() => data.Resolve(address.Split('[')[0], bundled));
                data.mappings.Add(new FontData.Mapping { address = address, asset = other, localId = 11400001 });
                Assert.Throws<InvalidOperationException>(() => data.Resolve(address, bundled));
                data.mappings.RemoveAt(1);
                FontData.registered.Remove(canonical);
                Assert.Throws<InvalidOperationException>(() => data.Resolve(address, bundled));
            } finally {
                FontData.registered.Remove(canonical); FontData.registered.Remove(other);
                UnityEngine.Object.DestroyImmediate(data);
                DestroyClone(bundled); DestroyClone(fallback);
                DestroyClone(canonical); DestroyClone(other);
            }
            static void DestroyClone(TMP_FontAsset clone) {
                // Instantiate shares the authored material and atlas assets. TMP destroys both in OnDestroy.
                clone.atlasTextures = Array.Empty<Texture2D>();
                clone.material = null;
                UnityEngine.Object.DestroyImmediate(clone);
            }
        }
        [Test] public void MappedFontStampBindsExactAddressAndLocalFileId() {
            var root = Editor.LocalizationAuthoring.Find().presentationFonts[0].asset;
            Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(root, out string guid, out long localId), Is.True);
            var row = new FontData.Mapping { address = guid, localId = localId, asset = root };
            var rows = new[] { row };
            var stamp = Editor.LocalizationPresentationBuild.MappingStamp(rows);
            Assert.That(Editor.LocalizationPresentationBuild.MappingStamp(Array.Empty<FontData.Mapping>()), Is.Empty);
            row.localId++;
            Assert.That(Editor.LocalizationPresentationBuild.MappingStamp(rows), Is.Not.EqualTo(stamp));
            row.localId = localId; row.address += "[Body]";
            Assert.That(Editor.LocalizationPresentationBuild.MappingStamp(rows), Is.Not.EqualTo(stamp));
        }
        [Test] public void NewPreparationStampRejectsModifiedFontSources() {
            var settings = Editor.LocalizationAuthoring.Find();
            Assert.That(settings.source, Is.EqualTo("en"));
            Assert.That(Editor.LocalizationPresentationBuild.Errors(settings), Is.Empty);
            var root = settings.presentationFonts[0]; var original = root.asset;
            try {
                root.asset = original.fallbackFontAssetTable[0];
                Assert.That(Editor.LocalizationAuthoring.IsPending(settings), Is.True, "Changing a root reference invalidates Apply even before its stored GUID is regenerated");
            } finally { root.asset = original; }
            var stamp = settings.appliedPresentation;
            try {
                settings.appliedPresentation = "stale";
                Assert.That(Editor.LocalizationPresentationBuild.Errors(settings), Is.Not.Empty);
            } finally { settings.appliedPresentation = stamp; }
            var global = TMP_Settings.fallbackFontAssets; var originalGlobal = global.ToArray();
            Assert.That(originalGlobal.Length, Is.GreaterThanOrEqualTo(2), "The focused fixture supplies two real ordered global fallback roots");
            var outputPath = Editor.LocalizationShapingBuild.DictionaryPath;
            var sourcePath = Editor.LocalizationShapingBuild.DictionarySource;
            var outputFile = Physical(outputPath); var sourceFile = Physical(sourcePath);
            var outputBytes = File.ReadAllBytes(outputFile); var sourceBytes = File.ReadAllBytes(sourceFile);
            var extra = UnityEngine.Object.Instantiate(original);
            var extraPath = AssetDatabase.GenerateUniqueAssetPath("Assets/PresentationProof/UnpreparedFallback.asset");
            try {
                AssetDatabase.CreateAsset(extra, extraPath);
                global.Add(extra);
                Assert.That(Editor.LocalizationPresentationBuild.Errors(settings), Has.Some.Contains("fallback/weight graph"), "A newly reachable real font without a prepared entry must invalidate Apply");
                global.Clear(); global.AddRange(originalGlobal);
                Assert.That(Editor.LocalizationPresentationBuild.Errors(settings), Is.Empty);
                global.RemoveAt(0);
                Assert.That(Editor.LocalizationPresentationBuild.Errors(settings), Has.Some.Contains("fallback/weight graph"), "Removing global membership invalidates the applied input graph");
                global.Clear(); global.AddRange(originalGlobal.Reverse());
                Assert.That(Editor.LocalizationPresentationBuild.Errors(settings), Has.Some.Contains("fallback/weight graph"), "Changing lookup order invalidates preparation even when the prepared entry set is identical");
                global.Clear(); global.AddRange(originalGlobal);
                Assert.That(Editor.LocalizationPresentationBuild.Errors(settings), Is.Empty);
                File.WriteAllBytes(outputFile, outputBytes.Concat(System.Text.Encoding.UTF8.GetBytes("\nchanged-output\n")).ToArray());
                AssetDatabase.ImportAsset(outputPath, ImportAssetOptions.ForceSynchronousImport);
                Assert.That(Editor.LocalizationPresentationBuild.Errors(settings), Has.Some.Contains("dictionary"), "Existing dictionary output with modified bytes is stale");
                File.WriteAllBytes(outputFile, outputBytes); AssetDatabase.ImportAsset(outputPath, ImportAssetOptions.ForceSynchronousImport);
                Assert.That(Editor.LocalizationPresentationBuild.Errors(settings), Is.Empty);
                File.WriteAllBytes(sourceFile, sourceBytes.Concat(System.Text.Encoding.UTF8.GetBytes("\nchanged-source\n")).ToArray());
                AssetDatabase.ImportAsset(sourcePath, ImportAssetOptions.ForceSynchronousImport);
                Assert.That(Editor.LocalizationPresentationBuild.Errors(settings), Has.Some.Contains("dictionary"), "Changing the authoritative source invalidates an unchanged generated output");
            } finally {
                global.Clear(); global.AddRange(originalGlobal);
                File.WriteAllBytes(outputFile, outputBytes); File.WriteAllBytes(sourceFile, sourceBytes);
                AssetDatabase.ImportAsset(outputPath, ImportAssetOptions.ForceSynchronousImport); AssetDatabase.ImportAsset(sourcePath, ImportAssetOptions.ForceSynchronousImport);
                AssetDatabase.DeleteAsset(extraPath);
            }
            Assert.That(Editor.LocalizationPresentationBuild.Errors(settings), Is.Empty, "All temporary inputs are restored before Play acceptance");
            static string Physical(string path) {
                var package = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(path);
                return package == null ? Path.GetFullPath(path) : Path.Combine(package.resolvedPath, path.Substring(package.assetPath.Length + 1));
            }
        }
    }
}
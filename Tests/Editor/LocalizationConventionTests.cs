using System.IO;
using System.Linq;
using NUnit.Framework;
using RiseOn.Localization.Editor;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Localization.Tests {
    internal sealed class LocalizationConventionTests {
        [Test] public void DiscardAppliedDeclarationsRetainsTranslationAndGeneratedFiles() {
            var settings = LocalizationAuthoring.Find();
            var snapshot = EditorJsonUtility.ToJson(settings);
            const string snapshotPath = "UserSettings/RiseOnLocalizationSchema.json";
            var original = File.Exists(snapshotPath) ? File.ReadAllBytes(snapshotPath) : null;
            var key = settings.keys.Single(k => k.id is LocalizationAcceptance.Hello);
            var path = key.path;
            var table = LocalizationAuthoring.Texts(settings).StringTables.First();
            var entry = table.GetEntry(key.entry); var value = entry.Value;
            var input = File.ReadAllBytes(settings.output);
            var code = File.ReadAllBytes(LocalizationCodeGeneration.Output(settings));
            try {
                LocalizationAuthoring.WriteSnapshot(settings);
                key.path = "UI/PendingCaption"; entry.Value = "Retained translation edit";
                Assert.That(LocalizationAuthoring.IsPending(settings), Is.True);
                LocalizationAuthoring.Discard(settings, null);
                Assert.That(settings.keys.Single(k => k.id == key.id).path, Is.EqualTo(path));
                Assert.That(entry.Value, Is.EqualTo("Retained translation edit"));
                Assert.That(LocalizationAuthoring.IsPending(settings), Is.False);
                Assert.That(File.ReadAllBytes(settings.output), Is.EqualTo(input));
                Assert.That(File.ReadAllBytes(LocalizationCodeGeneration.Output(settings)), Is.EqualTo(code));
            } finally {
                entry.Value = value; EditorJsonUtility.FromJsonOverwrite(snapshot, settings); LocalizationValidation.Invalidate();
                if (original != null) File.WriteAllBytes(snapshotPath, original); else File.Delete(snapshotPath);
            }
        }
        [Test] public void DiscardOnFreshCloneRestoresEntryDeclarationsWithoutChangingOutputs() {
            const string path = "UserSettings/RiseOnLocalizationSchema.json";
            var original = File.Exists(path) ? File.ReadAllBytes(path) : null;
            var settings = Object.Instantiate(LocalizationAuthoring.Find());
            var input = File.ReadAllBytes(settings.output);
            var code = File.ReadAllBytes(LocalizationCodeGeneration.Output(settings));
            try {
                if (File.Exists(path)) File.Delete(path);
                Assert.That(settings.appliedSchema, Is.Not.Empty);
                var baseline = EditorJsonUtility.ToJson(settings);
                var originalPath = settings.keys[0].path;
                settings.keys[0].path = "Pending/FreshClone";
                settings.stringCollection = "Retained collection reference";
                Assert.That(LocalizationAuthoring.Changed(settings, baseline), Is.True);
                LocalizationAuthoring.Discard(settings, baseline);
                Assert.That(settings.keys[0].path, Is.EqualTo(originalPath));
                Assert.That(settings.stringCollection, Is.EqualTo("Retained collection reference"));
                Assert.That(File.ReadAllBytes(settings.output), Is.EqualTo(input));
                Assert.That(File.ReadAllBytes(LocalizationCodeGeneration.Output(settings)), Is.EqualTo(code));
                Assert.That(File.Exists(path), Is.False);
            } finally {
                Object.DestroyImmediate(settings);
                if (original != null) File.WriteAllBytes(path, original);
            }
        }
        [Test] public void PendingCatalogOnlyPromptsForChangesMadeDuringThisVisit() {
            var settings = ScriptableObject.CreateInstance<LocalizationSettings>();
            try {
                var baseline = EditorJsonUtility.ToJson(settings);
                Assert.That(LocalizationAuthoring.IsPending(settings), Is.True);
                Assert.That(LocalizationAuthoring.Changed(settings, baseline), Is.False);
                var symbol = settings.languages[0].symbol;
                settings.languages[0].symbol = "Edited";
                Assert.That(LocalizationAuthoring.Changed(settings, baseline), Is.True);
                settings.languages[0].symbol = symbol;
                Assert.That(LocalizationAuthoring.Changed(settings, baseline), Is.False);
                settings.output += ".changed";
                Assert.That(LocalizationAuthoring.Changed(settings, baseline), Is.True);
            } finally { Object.DestroyImmediate(settings); }
        }
        [Test] public void DefaultsUsePackGeneratedFolderAndDiscardRestoresOnlyDeclarations() {
            var settings = ScriptableObject.CreateInstance<LocalizationSettings>();
            try {
                Assert.That(settings.output, Does.StartWith("Assets/RiseOn/Localization/Generated/"));
                var baseline = EditorJsonUtility.ToJson(settings);
                settings.languages[0].symbol = "Renamed";
                settings.stringCollection = "retained-table-reference";
                LocalizationAuthoring.Discard(settings, baseline);
                Assert.That(settings.languages[0].symbol, Is.EqualTo("English"));
                Assert.That(settings.stringCollection, Is.EqualTo("retained-table-reference"));
                Assert.That(LocalizationAuthoring.IsPending(settings), Is.True, "A catalog without generated output still needs Apply.");
            } finally { Object.DestroyImmediate(settings); }
        }
    }
}
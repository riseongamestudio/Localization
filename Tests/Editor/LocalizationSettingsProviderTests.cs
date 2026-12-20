using System;
using System.IO;
using NUnit.Framework;

namespace RiseOn.Localization.Tests {
    internal sealed class LocalizationSettingsProviderTests {
        [Test] public void ContentValidationRunsFromInvalidationRefreshNotEveryGuiEvent() {
            var source = ReadProviderSource();
            var start = source.IndexOf("public override void OnGUI", StringComparison.Ordinal);
            var end = source.IndexOf("private void DrawLanguages", start, StringComparison.Ordinal);
            Assert.That(start, Is.GreaterThanOrEqualTo(0)); Assert.That(end, Is.GreaterThan(start));
            var gui = source.Substring(start, end - start);
            Assert.That(gui, Does.Not.Contain("LocalizationContentBuild.Validate"));
            Assert.That(source, Does.Contain("QueueValidation"));
            Assert.That(source, Does.Contain("FileSystemWatcher"));
        }
        [Test] public void LanguagesAreASeparateFoldedReorderableList() {
            var source = ReadProviderSource();
            var start = source.IndexOf("private void DrawLanguages", StringComparison.Ordinal);
            var end = source.IndexOf("private void DrawTexts", start, StringComparison.Ordinal);
            var body = source.Substring(start, end - start);
            Assert.That(body, Does.Contain("languageRows.Draw"));
            Assert.That(body, Does.Contain("Section.NamedFoldout(\"RiseOn.Localization.Language.\" + language.id, language.nativeName"));
            Assert.That(body, Does.Contain("suffix: language.tag"));
            Assert.That(body, Does.Not.Contain("TextField(\"Native name\""));
        }
        private static string ReadProviderSource() {
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(Editor.LocalizationAuthoring).Assembly);
            Assert.That(package, Is.Not.Null, "Resolve the installed Localization package instead of a developer checkout.");
            return File.ReadAllText(Path.Combine(package.resolvedPath, "Editor", "LocalizationSettingsProvider.cs"));
        }
    }
}
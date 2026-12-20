using System;
using System.Collections.Generic;
using NUnit.Framework;
using RiseOn.Core.Editor;
using RiseOn.Localization.Editor;
using UnityEditor;

namespace RiseOn.Localization.Tests {
    public sealed class AiProviderTests {
        [TestCase(BuildTarget.NoTarget, true)]
        [TestCase(BuildTarget.Android, false)]
        [TestCase(BuildTarget.iOS, true)]
        public void ProjectionPreservesPolicyAndNeverInvokesFix(BuildTarget target, bool blocking) {
            int calls = 0;
            var callback = new Action(() => ++calls);
            var issue = new SettingsIssue(target, blocking, "PRIVATE UI", "PRIVATE BUTTON", callback, fieldPath: "privateField")
                .WithPrivateIdentity("data-catalog", "Review catalog declarations.");
            var result = LocalizationIssueProvider.Project(new[] { issue });
            Assert.That(result.Length, Is.EqualTo(1));
            Assert.That(calls, Is.Zero);
            Assert.That(issue.Fix, Is.SameAs(callback));
            Assert.That(issue.Message, Is.EqualTo("PRIVATE UI"));
            Assert.That(issue.FieldPath, Is.EqualTo("privateField"));
            Assert.That(result[0].target, Is.EqualTo(target == BuildTarget.NoTarget ? "all" : target.ToString()));
            Assert.That(result[0].blocking, Is.EqualTo(blocking));
            Assert.That(result[0].severity, Is.EqualTo(blocking ? IssueSeverity.Error : IssueSeverity.Warning));
            Assert.That(result[0].message, Is.EqualTo("Review catalog declarations."));
            Assert.That(result[0].subject, Is.EqualTo("diagnostic-0"));
            Assert.That(result[0].id, Does.Not.Contain("PRIVATE"));
            Assert.That(result[0].edit, Is.Null);
            Assert.That(result[0].fixes, Is.Empty);
        }
        [Test] public void RepeatedPreviewIsStableAndCoalescesOnlyExactDuplicates() {
            var issue = new SettingsIssue(BuildTarget.NoTarget, true, "private").WithIdentity("data-catalog", "catalog", "Review catalog.");
            var a = LocalizationIssueProvider.Project(new[] { issue, issue });
            var b = LocalizationIssueProvider.Project(new[] { issue });
            Assert.That(a.Length, Is.EqualTo(1)); Assert.That(a[0].id, Is.EqualTo(b[0].id));
            Assert.That(a[0].fixes, Is.Empty); Assert.That(b[0].edit, Is.Null);
        }
        [Test] public void EmptyPreviewIsANoop() { Assert.That(LocalizationIssueProvider.Project(Array.Empty<SettingsIssue>()), Is.Empty); }
        [Test] public void LazyExceptionIsSanitizedWithoutInnerException() {
            var e = Assert.Throws<InvalidOperationException>(() => LocalizationIssueProvider.Project(Fail()));
            Assert.That(e.Message, Does.Not.Contain("SECRET")); Assert.That(e.InnerException, Is.Null);
        }
        [Test] public void LocalOwnershipFailureIsProjectableWithoutRepair() {
            var settings = UnityEngine.ScriptableObject.CreateInstance<LocalizationSettings>();
            try {
                settings.localFontOwnership = true;
                settings.appliedLocalOwners = "retained-preparation";
                var issue = LocalizationValidation.LocalOwnershipIssue(settings, "PRIVATE Assets/Game/Font.ttf: stale owner");
                var result = LocalizationIssueProvider.Project(new[] { issue });
                Assert.That(result.Length, Is.EqualTo(1));
                Assert.That(result[0].ruleId, Is.EqualTo("localization.local-font-ownership"));
                Assert.That(result[0].blocking, Is.True);
                Assert.That(result[0].target, Is.EqualTo("all"));
                Assert.That(result[0].message, Does.Not.Contain("PRIVATE"));
                Assert.That(result[0].subject, Is.EqualTo("diagnostic-0"));
                Assert.That(result[0].id, Does.Not.Contain("Assets"));
                Assert.That(result[0].edit, Is.Null);
                Assert.That(result[0].fixes, Is.Empty);
                Assert.That(issue.Message, Does.Contain("PRIVATE Assets/Game/Font.ttf"));
                Assert.That(issue.FixLabel, Is.EqualTo(LocalizationApply.Label));
                Assert.That(issue.Fix, Is.Not.Null);
                Assert.That(settings.localFontOwnership, Is.True);
                Assert.That(settings.appliedLocalOwners, Is.EqualTo("retained-preparation"));
            } finally { UnityEngine.Object.DestroyImmediate(settings); }
        }
        private static IEnumerable<SettingsIssue> Fail() { yield return new SettingsIssue(BuildTarget.NoTarget, true, "private").WithIdentity("data-catalog", "catalog", "Review catalog."); throw new Exception("SECRET path and identifier"); }
        [Test] public void UntaggedIssueFailsSafelyInsteadOfExportingRawText() {
            var e = Assert.Throws<InvalidOperationException>(() => LocalizationIssueProvider.Project(new[] { new SettingsIssue(BuildTarget.NoTarget, true, "SECRET") }));
            Assert.That(e.Message, Does.Not.Contain("SECRET")); Assert.That(e.InnerException, Is.Null);
        }
        [Test] public void ConflictingIdentityDoesNotSilentlyDropDiagnostics() {
            var a = new SettingsIssue(BuildTarget.NoTarget, true, "private").WithIdentity("data-catalog", "catalog", "First.");
            var b = new SettingsIssue(BuildTarget.NoTarget, false, "private").WithIdentity("data-catalog", "catalog", "Second.");
            Assert.Throws<InvalidOperationException>(() => LocalizationIssueProvider.Project(new[] { a, b }));
        }
    }
}
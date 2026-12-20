using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RiseOn.Core.Editor;
using RiseOn.Localization.Editor;
namespace RiseOn.Localization.Tests {
    public sealed class LocalizationSetupActionTests {
        sealed class B : ILocalizationSetupBackend {
            public string Revision => "r"; public string State => "s"; public List<FileChange> c = new() { new FileChange("Assets/x", "a", "b", "update") }; public List<FileChange> Preview(string id) => c.Select(x => new FileChange(x.path, x.beforeHash, x.afterHash, x.operation)).ToList(); public void Apply(string id) {
            }
            public List<FileChange> Readback(List<FileChange> x) => x;
        }
        [TestCase(LocalizationSetupAction.Create)]
        [TestCase(LocalizationSetupAction.Validate)]
        [TestCase(LocalizationSetupAction.PreviewCatalog)]
        [TestCase(LocalizationSetupAction.ApplyCatalog)]
        [TestCase(LocalizationSetupAction.BuildContent)]
        public void ActionsRegister(string id) {
            Assert.That(ProviderRegistry.TryGetAction(id, out var a), Is.True);
            Assert.That(a, Is.InstanceOf<ITypedCoreAction>());
            Assert.That(a.Descriptor.headless, Is.True);
        }
        [Test]
        public void RejectsEditedOutputPlan() {
            var backend = new B();
            var action = new LocalizationSetupAction(LocalizationSetupAction.ApplyCatalog, backend);
            var plan = action.Preview("{}");
            plan.changes[0].path = "Assets/Foreign.asset";
            Assert.That(action.Apply(plan, "r").status, Is.EqualTo("stalePlan"));
        }
        [Test]
        public void ValidateIsReadOnlyAndNoOpIsAccurate() {
            var b = new B();
            var v = new LocalizationSetupAction(LocalizationSetupAction.Validate, b);
            Assert.That(v.Apply(v.Preview("{}"), "r").status, Is.EqualTo("validated"));
            b.c.Clear();
            var a = new LocalizationSetupAction(LocalizationSetupAction.ApplyCatalog, b);
            Assert.That(a.Apply(a.Preview("{}"), "r").status, Is.EqualTo("noOp"));
        }
    }
}
using System;
using System.Collections.Generic;
using RiseOn.Core.Editor;
using UnityEditor;

namespace RiseOn.Localization.Editor {
    [InitializeOnLoad]
    internal static class LocalizationIssueProviderRegistration {
        static LocalizationIssueProviderRegistration() {
            ProviderRegistry.Register(new LocalizationIssueProvider());
            ProviderRegistry.Register<EmptyActionInput>(new LocalizationSetupAction(LocalizationSetupAction.Create));
            ProviderRegistry.Register<EmptyActionInput>(new LocalizationSetupAction(LocalizationSetupAction.Validate));
            ProviderRegistry.Register<EmptyActionInput>(new LocalizationSetupAction(LocalizationSetupAction.PreviewCatalog));
            ProviderRegistry.Register<EmptyActionInput>(new LocalizationSetupAction(LocalizationSetupAction.ApplyCatalog));
            ProviderRegistry.Register<EmptyActionInput>(new LocalizationSetupAction(LocalizationSetupAction.BuildContent));
        }
    }

    /// <summary>Catalog diagnostics only. Explicit collection bypasses the UI revision cache;
    /// never invalidates it, schedules work, builds content, opens preview scenes or invokes fixes.</summary>
    internal sealed class LocalizationIssueProvider : IIssueProvider {
        public string Id => "localization";
        public string DisplayName => "RiseOn Localization";
        public IEnumerable<IssueDescriptor> Collect(IssueCollectContext context) {
            try { return Project(LocalizationValidation.Issues(LocalizationAuthoring.Find(), fresh: true)); }
            catch (Exception) { throw Unavailable(); }
        }
        internal static IssueDescriptor[] Project(IEnumerable<SettingsIssue> issues) {
            try {
                // Materialize under the boundary: lazy validators/projections must not leak exceptions.
                return SettingsIssueProjection.DescribeAll("localization", issues);
            } catch (Exception) { throw Unavailable(); }
        }
        private static InvalidOperationException Unavailable() => new InvalidOperationException("Localization catalog validation could not complete. Inspect the Localization settings locally.");
    }
}
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RiseOn.Core.Editor;

namespace RiseOn.Localization.Editor {
    internal sealed class LocalizationSetupAction : ICoreAction {
        internal const string Create = "localization.settings.create";
        internal const string Validate = "localization.catalog.validate";
        internal const string PreviewCatalog = "localization.catalog.preview";
        internal const string ApplyCatalog = "localization.catalog.apply";
        internal const string BuildContent = "localization.content.build";
        readonly ILocalizationSetupBackend backend;
        public ActionDescriptor Descriptor {
            get;
        }
        internal LocalizationSetupAction(string id) : this(id, new LocalizationSetupBackend()) { }
        internal LocalizationSetupAction(string id, ILocalizationSetupBackend backend) {
            if (id is not (Create or Validate or PreviewCatalog or ApplyCatalog or BuildContent))
                throw new ArgumentException("Unknown Localization setup action.", nameof(id));
            this.backend = backend ?? throw new ArgumentNullException(nameof(backend));
            Descriptor = new ActionDescriptor {
                id = id,
                kind = id is Validate or PreviewCatalog ? ActionKind.Edit : ActionKind.Mutation,
                headless = true,
                requiresRequestId = id is Create or ApplyCatalog or BuildContent,
                requiresRecompile = id == ApplyCatalog,
                description = id switch { Create => "Create Localization settings without replacing an existing asset", Validate => "Validate Localization authoring and bindings without writing", PreviewCatalog => "Preview Localization declarations and generated code without writing", ApplyCatalog => LocalizationApply.Label + " through the official authoring path", _ => "Build Localization Addressables content through the official content path" },
                sideEffects = id is Validate or PreviewCatalog ? "None" : id switch {
                    Create => "Creates the Localization settings asset and Unity metadata.",
                    ApplyCatalog => "Updates the settings, tables, generated code, schema, shaping fonts and prepared local owners. Unity imports generated assets and requests compilation.",
                    _ => "Builds Addressables for the active target and profile, including dynamic bundles, catalogs and build receipts."
                }
            };
        }
        public ActionPlan Preview(string inputJson) {
            ActionInput.Parse<EmptyActionInput>(inputJson);
            var revision = backend.Revision;
            var state = backend.State;
            var changes = backend.Preview(Descriptor.id);
            if (revision != backend.Revision || state != backend.State)
                throw new InvalidOperationException("Localization authoring changed during preview. Preview again.");
            return new ActionPlan {
                actionId = Descriptor.id,
                inputJson = inputJson ?? "{}",
                revision = revision,
                preparationJson = state,
                changes = changes,
                warnings = changes.Count == 0 ? Array.Empty<string>() : new[] { Descriptor.sideEffects },
                requiresRecompile = Descriptor.requiresRecompile && changes.Any(x => x.path.EndsWith("LocalizationKeys.g.cs", StringComparison.OrdinalIgnoreCase))
            };
        }
        public ActionResult Apply(ActionPlan plan, string expectedRevision) {
            if (plan == null || string.IsNullOrEmpty(expectedRevision) || plan.revision != expectedRevision || expectedRevision != backend.Revision)
                return Error("stalePlan", "Localization project revision changed. Preview again.");
            if (plan.actionId != Descriptor.id)
                return Error("invalidInput", "The plan belongs to another action.");
            try {
                ActionInput.Parse<EmptyActionInput>(plan.inputJson);
            } catch (ArgumentException) { return Error("invalidInput", "Localization setup requires an empty JSON object."); }
            try {
                if (plan.preparationJson != backend.State)
                    return Error("stalePlan", "Localization authoring changed. Preview again.");
                var changes = backend.Preview(Descriptor.id);
                if (expectedRevision != backend.Revision || plan.preparationJson != backend.State || !Same(plan.changes, changes))
                    return Error("stalePlan", "Localization outputs changed after preview. Preview again.");
                if (Descriptor.id is Validate or PreviewCatalog)
                    return new ActionResult { status = Descriptor.id == Validate ? "validated" : "previewed", changes = changes };
                if (changes.Count == 0)
                    return new ActionResult { status = "noOp" };
                backend.Apply(Descriptor.id);
                return new ActionResult { status = "applied", changed = true, changes = backend.Readback(changes), requiresRecompile = Descriptor.requiresRecompile };
            } catch (InvalidOperationException) { return Error("needsInput", "Localization authoring or content needs valid settings. Review validation and preview again."); } catch (UnityEditor.Build.BuildFailedException) { return Error("buildFailed", "Review the Localization content build log."); } catch (UnauthorizedAccessException) { return Error("writeFailed", "Check write access to Localization outputs."); } catch (IOException) { return Error("writeFailed", "Localization output could not be written. Check paths and preview again."); }
        }
        static bool Same(List<FileChange> a, List<FileChange> b) => a != null && b != null && a.Count == b.Count && a.Zip(b, (x, y) => x != null && y != null && x.path == y.path && x.beforeHash == y.beforeHash && x.afterHash == y.afterHash && x.operation == y.operation).All(x => x); static ActionResult Error(string c, string m) => new() { status = c, errorCode = c, message = m };
    }
    internal interface ILocalizationSetupBackend {
        string Revision {
            get;
        }
        string State {
            get;
        }
        List<FileChange> Preview(string id); void Apply(string id); List<FileChange> Readback(List<FileChange> changes);
    }
}
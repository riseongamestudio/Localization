using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.AddressableAssets.Build;
using UnityEditor.AddressableAssets.Build.CatalogBuilders;
using UnityEditor.AddressableAssets.Build.DataBuilders;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.Build.Pipeline.Interfaces;
using UnityEngine;
using UnityEngine.AddressableAssets.ResourceLocators;
namespace RiseOn.Localization.LocalOwnership.Editor {
    // Use a fresh builder instance for each invocation: the base caches SchemaBuilders.
    public sealed class BuildScriptLocalOwners : BuildScriptSchemaDriven {
        public AddressableAssetSettings preparedSettings;
        public Font[] exactSourceFonts;
        public string finalDeclarationStamp;
        public bool captureStockCatalogOrder;
        private bool? schemaCaptureMode;
        public const string StockOrderPath = "Library/RiseOn.Localization/LocalOwnerStockOrder.json";
        public override string Name => "Prepared local font ownership (experimental staged)";
        private LocalOwnerBuildPlan ValidatePlan() => LocalOwnerAuthoring.Validate(preparedSettings, exactSourceFonts, finalDeclarationStamp);
        private string OrderStamp() => ValidatePlan().fingerprint + "|" + EditorUserBuildSettings.activeBuildTarget + "|" +
            typeof(BuildScriptSchemaDriven).Assembly.ManifestModule.ModuleVersionId + "|" + typeof(ContentCatalogData).Assembly.ManifestModule.ModuleVersionId + "|" +
            typeof(List<>).Assembly.ManifestModule.ModuleVersionId;
        public override ISchemaBuilder[] CreateSchemaBuilders() {
            if (preparedSettings == null || exactSourceFonts == null || string.IsNullOrEmpty(finalDeclarationStamp))
                throw new InvalidOperationException("Configure explicit prepared settings, exact source fonts and final declaration stamp.");
            var plan = ValidatePlan();
            schemaCaptureMode = captureStockCatalogOrder;
            if (preparedSettings.BuildRemoteCatalog)
                throw new InvalidOperationException("Stock ordering capture supports full local builds only.");
            if (captureStockCatalogOrder)
                return base.CreateSchemaBuilders();
            // Reject before an expensive build, and recheck at the serializer boundary.
            ReadOrder(OrderStamp());
            return new ISchemaBuilder[] { new LocalOwnerSchemaBuilder(plan, preparedSettings, () => {
                if (ValidatePlan().fingerprint != plan.fingerprint) throw new InvalidOperationException("Local-owner plan changed during build.");
            }) };
        }
        protected override TResult BuildDataImplementation<TResult>(AddressablesDataBuilderInput input) {
            if (schemaCaptureMode.HasValue && schemaCaptureMode.Value != captureStockCatalogOrder)
                throw new InvalidOperationException("Use a fresh builder instance when changing stock capture mode; the base caches schema builders.");
            return base.BuildDataImplementation<TResult>(input);
        }
        private static LocalOwnerCatalogOrder ReadOrder(string stamp) {
            if (!File.Exists(StockOrderPath))
                throw new InvalidOperationException("Capture the complete stock catalog order first.");
            var order = JsonUtility.FromJson<LocalOwnerCatalogOrder>(File.ReadAllText(StockOrderPath));
            if (order == null || order.stamp != stamp)
                throw new InvalidOperationException("Stock catalog order is stale.");
            return order;
        }
        protected override ICatalogBuilder CreateCatalogBuilder(AddressableAssetSettings settings) =>
            new OrderedCatalogBuilder(base.CreateCatalogBuilder(settings), entries => {
                var stamp = OrderStamp();
                if (captureStockCatalogOrder) {
                    var order = LocalOwnerCatalogOrder.Capture(entries, stamp);
                    Directory.CreateDirectory(Path.GetDirectoryName(StockOrderPath));
                    File.WriteAllText(StockOrderPath, JsonUtility.ToJson(order, true));
                    return entries;
                }
                return ReadOrder(stamp).Restore(entries, stamp);
            });
        private sealed class OrderedCatalogBuilder : ICatalogBuilder {
            private readonly ICatalogBuilder inner;
            private readonly Func<IList<ContentCatalogDataEntry>, IList<ContentCatalogDataEntry>> order;
            internal OrderedCatalogBuilder(ICatalogBuilder inner, Func<IList<ContentCatalogDataEntry>, IList<ContentCatalogDataEntry>> order) {
                if (inner.GetType() != typeof(BinaryCatalogBuilder))
                    throw new InvalidOperationException("Stock ordering is audited for the standard binary catalog builder only.");
                this.inner = inner;
                this.order = order;
            }
            public Type CatalogProviderType => inner.CatalogProviderType;
            public string CatalogExtension => inner.CatalogExtension;
            public bool SupportsLocalCatalogBundling => inner.SupportsLocalCatalogBundling;
            public ContentCatalogData GenerateCatalog(IBuildLogger logger, CatalogPathConfig paths, string id, IList<ContentCatalogDataEntry> entries,
                List<ResourceLocationData> locations, HashSet<Type> providers, FileRegistry registry, string hash, bool remote, int timeout, CatalogBundleConfig bundle = null) {
                if (remote || id != UnityEngine.AddressableAssets.Initialization.ResourceManagerRuntimeData.kCatalogAddress)
                    throw new InvalidOperationException("Require one full local stock catalog.");
                return inner.GenerateCatalog(logger, paths, id, order(entries), locations, providers, registry, hash, remote, timeout, bundle);
            }
        }
    }
}
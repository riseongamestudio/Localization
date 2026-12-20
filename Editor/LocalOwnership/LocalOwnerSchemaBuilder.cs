using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.AddressableAssets.Build;
using UnityEditor.AddressableAssets.Build.BuildPipelineTasks;
using UnityEditor.AddressableAssets.Build.DataBuilders;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.Build.Content;
using UnityEditor.Build.Pipeline;
using UnityEditor.Build.Pipeline.Interfaces;
using UnityEditor.Build.Pipeline.Tasks;
using UnityEditor.Build.Pipeline.Utilities;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.AddressableAssets.Initialization;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.ResourceManagement.Util;
namespace RiseOn.Localization.LocalOwnership.Editor {
    // New explicit local-only/full-build schema builder. No private fields, group edits,
    // dependency deletion, global callback replacement or font-name substitution.
    internal sealed class LocalOwnerSchemaBuilder : ISchemaBuilder {
        readonly LocalOwnerBuildPlan plan;
        readonly AddressableAssetSettings preparedSettings;
        readonly Action validatePrepared;
        readonly List<AssetBundleBuild> definitions = new();
        readonly Dictionary<string, AddressableAssetGroup> groups = new(StringComparer.Ordinal);
        List<ContentCatalogDataEntry> locations;
        AddressablesDataBuilderInput input;
        BuildContext context;
        IBundleBuildResults results;
        LinkXmlGenerator linker;
        bool built;
        internal LocalOwnerSchemaBuilder(LocalOwnerBuildPlan plan, AddressableAssetSettings preparedSettings, Action validatePrepared) {
            this.plan = plan ?? throw new ArgumentNullException(nameof(plan));
            this.preparedSettings = preparedSettings ?? throw new ArgumentNullException(nameof(preparedSettings));
            this.validatePrepared = validatePrepared ?? throw new ArgumentNullException(nameof(validatePrepared));
        }
        public string Name => "Prepared Local Font Owners (staged)";
        public bool CanBuildSchema(AddressableAssetGroupSchema schema) => schema is BundledAssetGroupSchema;
        public void Init(AddressableAssetsBuildContext aa, AddressablesDataBuilderInput buildInput, BuildContext buildContext, IDataBuilder dataBuilder) {
            if (aa.Settings != preparedSettings)
                throw new InvalidOperationException("Build settings differ from prepared settings.");
            plan.Validate(n => Type.GetType(n, false));
            validatePrepared();
            if (buildInput.PreviousContentState != null || aa.Settings.BuildRemoteCatalog)
                throw new InvalidOperationException("Prepared local ownership supports full local builds only.");
            if (aa.Settings.ExtractTypeTreeData)
                throw new InvalidOperationException("Prepared local ownership does not support extracted type trees.");
            if (aa.Settings.groups.Where(g => g != null && g.IncludeInBuild).SelectMany(g => g.Schemas).Any(s => s.GetType().Name == "ContentDirectoryGroupSchema" && s.IsEnabled))
                throw new InvalidOperationException("Content-directory groups require a separate ownership audit.");
            input = buildInput;
            context = buildContext;
            definitions.Clear();
            groups.Clear();
            built = false;
            linker = LinkXmlGenerator.CreateDefault();
            linker.AddTypes(typeof(LocalOwnerProvider), typeof(LocalOwnerHolder), typeof(LocalOwnerIndex), typeof(Addressables), typeof(UnityEngine.ResourceManagement.ResourceManager));
        }
        public string ProcessGroupSchema(AddressableAssetsBuildContext aa, AddressableAssetGroupSchema value) {
            var schema = (BundledAssetGroupSchema)value;
            var group = schema.Group;
            if (!group.IncludeInBuild || !schema.IsEnabled)
                return string.Empty;
            var build = schema.BuildPath.GetValue(aa.Settings);
            var load = schema.LoadPath.GetValue(aa.Settings);
            if (string.IsNullOrEmpty(build) || string.IsNullOrEmpty(load) || build == AddressableAssetProfileSettings.undefinedEntryValue || load == AddressableAssetProfileSettings.undefinedEntryValue || ResourceManagerConfig.ShouldPathUseWebRequest(build) || ResourceManagerConfig.ShouldPathUseWebRequest(load))
                return "Prepared ownership requires valid local build/load paths: " + group.Name;
            var defs = new List<AssetBundleBuild>();
            var retained = LocalOwnerAuthoring.CompileBundleInputs(group, schema, plan, defs);
            aa.assetEntries.AddRange(retained);
            // Preserve catalog/provider/key semantics via official generator, while using
            // deterministic group-qualified names instead of private stock naming state.
            foreach (var original in defs) {
                if (original.assetNames == null || original.assetNames.Length == 0)
                    continue;
                var def = original;
                def.assetBundleName = Hash128.Compute(group.Guid + "/" + original.assetBundleName).ToString() + ".bundle";
                if (groups.ContainsKey(def.assetBundleName))
                    throw new InvalidOperationException("Duplicate generated bundle name.");
                groups.Add(def.assetBundleName, group);
                aa.bundleToAssetGroup.Add(def.assetBundleName, group.Guid);
                definitions.Add(def);
            }
            aa.providerTypes.Add(schema.AssetBundleProviderType.Value);
            aa.providerTypes.Add(schema.BundledAssetProviderType.Value);
            return string.Empty;
        }
        public void Build(AddressableAssetsBuildContext aa, AddressablesPlayerBuildResult result) {
            validatePrepared();
            locations = new List<ContentCatalogDataEntry>();
            if (definitions.Count == 0)
                throw new InvalidOperationException("All-builtin projections need separate zero-bundle build coverage.");
            var parameters = new AddressableAssetsBundleBuildParameters(aa.Settings, aa.bundleToAssetGroup, input, aa.Settings.buildSettings.bundleBuildPath);
            if (aa.Settings.DisableWriteTypeTree)
                parameters.ContentBuildFlags |= ContentBuildFlags.DisableWriteTypeTree;
            var tasks = DefaultBuildTasks.Create(DefaultBuildTasks.Preset.AssetBundleBuiltInShaderExtraction);
            // Keep every dependency and serialized object. Names stay stable until catalog
            // generation; hash keys/content-update naming are deliberately not supported.
            for (var i = tasks.Count - 1; i >= 0; i--)
                if (tasks[i] is AppendBundleHash || tasks[i] is GenerateLinkXml)
                    tasks.RemoveAt(i);
            tasks.Add(new GenerateLocationListsTask());
            var previousSlim = ScriptableBuildPipeline.slimWriteResults;
            try {
                ScriptableBuildPipeline.slimWriteResults = false;
                var code = ContentPipeline.BuildAssetBundles(context, parameters, new BundleBuildContent(definitions), out results, tasks, aa, input.Logger);
                if (code < ReturnCode.Success || results == null)
                    throw new InvalidOperationException("Local-owner SBP failed: " + code);
                var write = context.GetContextObject<IBundleWriteData>();
                // Audit every written serialized file, including implicit dependency bundles.
                if (!new HashSet<string>(write.FileToBundle.Keys, StringComparer.Ordinal).SetEquals(results.WriteResults.Keys))
                    throw new InvalidOperationException("SBP write map differs from actual serialized results.");
                var actual = LocalOwnerWriteProof.Capture(results.BundleInfos.Keys.ToArray(), results.WriteResults.Select(p => new LocalOwnerWriteProof.File {
                    Name = p.Key,
                    Bundle = write.FileToBundle[p.Key],
                    Objects = p.Value.serializedObjects.Select(o => o.serializedObject).Where(o => !o.guid.Empty()).Select(o => o.guid + ":" + o.localIdentifierInFile.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray()
                }));
                var ownerCatalog = LocalOwnerAuthoring.CompileOwnerCatalog(plan, aa.providerTypes, preparedSettings);
                var coveredOwners = LocalOwnerCatalogCoverage.Capture(plan, ownerCatalog);
                LocalOwnerPackedGate.Validate(plan, actual, results.BundleInfos.Keys, coveredOwners);
                // Run official catalog generator as an SBP task above; it retains expanded
                // cross-bundle dependencies, folder/subasset keys, providers and asset IDs.
                locations.AddRange(aa.locations);
                locations.AddRange(ownerCatalog);
                foreach (var pair in results.BundleInfos) {
                    var group = groups.TryGetValue(pair.Key, out var mapped) ? mapped : aa.Settings.GetSharedBundleGroup();
                    if (group == null)
                        throw new InvalidOperationException("Missing shared bundle group.");
                    var schema = group.GetSchema<BundledAssetGroupSchema>();
                    if (schema == null || !schema.IsEnabled)
                        throw new InvalidOperationException("Missing enabled shared schema.");
                    var outputName = BuildUtility.GetNameWithHashNaming(schema.BundleNaming, pair.Value.Hash.ToString(), pair.Key);
                    var destination = Path.Combine(schema.BuildPath.GetValue(aa.Settings), outputName);
                    Directory.CreateDirectory(Path.GetDirectoryName(destination));
                    if (Path.GetFullPath(pair.Value.FileName) != Path.GetFullPath(destination))
                        File.Copy(pair.Value.FileName, destination, true);
                    var bundleLocations = locations.Where(l => l.ResourceType == typeof(IAssetBundleResource) && l.Keys.Contains(pair.Key)).ToArray();
                    if (bundleLocations.Length != 1)
                        throw new InvalidOperationException("Missing/duplicate emitted bundle location: " + pair.Key);
                    var originalId = bundleLocations[0].InternalId;
                    var nameIndex = originalId.LastIndexOf(pair.Key, StringComparison.Ordinal);
                    if (nameIndex < 0 || (nameIndex > 0 && originalId[nameIndex - 1] != '/' && originalId[nameIndex - 1] != '\\'))
                        throw new InvalidOperationException("Unexpected official bundle load path.");
                    // Retain the official generator's complete suffix without needing its internal schema property.
                    bundleLocations[0].InternalId = originalId.Substring(0, nameIndex) + outputName + originalId.Substring(nameIndex + pair.Key.Length);
                    bundleLocations[0].Data = new AssetBundleRequestOptions {
                        Crc = schema.UseAssetBundleCrc ? pair.Value.Crc : 0,
                        Hash = schema.UseAssetBundleCache ? pair.Value.Hash.ToString() : "",
                        BundleName = Path.GetFileNameWithoutExtension(pair.Value.FileName),
                        BundleSize = new FileInfo(destination).Length,
                        UseUnityWebRequestForLocalBundles = schema.UseUnityWebRequestForLocalBundles,
                        UseCrcForCachedBundle = schema.UseAssetBundleCrcForCachedBundles,
                        Timeout = schema.Timeout,
                        RetryCount = schema.RetryCount,
                        RedirectLimit = schema.RedirectLimit,
                        AssetLoadMode = schema.AssetLoadMode,
                        CacheProbeMode = schema.CacheProbeMode,
                        ChunkedTransfer = schema.ChunkedTransfer,
                        ClearOtherCachedVersionsWhenLoaded = schema.AssetBundledCacheClearBehavior == BundledAssetGroupSchema.CacheClearBehavior.ClearWhenWhenNewVersionLoaded
                    };
                    input.Registry.AddFile(destination);
                    aa.internalToOutputBundleName[pair.Key] = outputName;
                    if (result != null)
                        result.AssetBundleBuildResults.Add(new AddressablesPlayerBuildResult.BundleBuildResult { SourceAssetGroup = group, CatalogName = ResourceManagerRuntimeData.kCatalogAddress, FilePath = destination, InternalBundleName = Path.GetFileNameWithoutExtension(pair.Value.FileName), Hash = pair.Value.Hash.ToString(), Crc = pair.Value.Crc });
                }
                foreach (var value in results.WriteResults.Values) {
                    linker.AddTypes(value.includedTypes);
                    linker.AddSerializedClass(value.includedSerializeReferenceFQN);
                }
                var receipt = new BuildReceipt {
                    planFingerprint = plan.fingerprint,
                    sourceGraphStamp = plan.sourceStamp,
                    bundles = actual.Select(b => new BundleReceipt {
                        bundle = b.Path,
                        objectIdentities = b.ObjectIdentities,
                        outputPath = result?.AssetBundleBuildResults.FirstOrDefault(v => v.InternalBundleName == Path.GetFileNameWithoutExtension(results.BundleInfos[b.Path].FileName))?.FilePath
                    }).ToArray(),
                    localOwnerIdentities = coveredOwners.OrderBy(x => x, StringComparer.Ordinal).ToArray()
                };
                // Keep proof in Library, not in Player output. Do not stamp Apply settings.
                var proofPath = "Library/RiseOn.Localization/LocalOwnerBuildProof.json";
                Directory.CreateDirectory(Path.GetDirectoryName(proofPath));
                File.WriteAllText(proofPath, JsonUtility.ToJson(receipt, true));
                aa.ContainsAssetBundleData = true;
                built = true;
            } finally { ScriptableBuildPipeline.slimWriteResults = previousSlim; }
        }
        public Dictionary<string, List<ContentCatalogDataEntry>> GenerateCatalogLocations(AddressableAssetsBuildContext aa, AddressablesPlayerBuildResult result) {
            if (!built)
                throw new InvalidOperationException("Local-owner SBP did not finish.");
            return new() { { ResourceManagerRuntimeData.kCatalogAddress, locations } };
        }
        public void GenerateTypeStrippingInfo(AddressableAssetsBuildContext aa, ContentCatalogData catalog) {
            foreach (var provider in catalog.ResourceProviderData) {
                linker.AddTypes(provider.ObjectType.Value);
                linker.AddTypes(provider.GetRuntimeTypes());
            }
            linker.AddTypes(catalog.InstanceProviderData.ObjectType.Value);
            linker.AddTypes(catalog.SceneProviderData.ObjectType.Value);
            foreach (var entry in locations)
                if (entry.ResourceType != null)
                    linker.AddTypes(entry.ResourceType);
            foreach (var initializer in aa.Settings.InitializationObjects)
                if (initializer is IObjectInitializationDataProvider factory) {
                    var data = factory.CreateObjectInitializationData();
                    aa.runtimeData.InitializationObjects.Add(data);
                    linker.AddTypes(data.ObjectType.Value);
                    linker.AddTypes(data.GetRuntimeTypes());
                }
            var path = Path.Combine(Addressables.BuildPath, "AddressablesLink", "link.xml");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            linker.Save(path);
        }
        [Serializable]
        sealed class BuildReceipt {
            public string planFingerprint, sourceGraphStamp; public BundleReceipt[] bundles; public string[] localOwnerIdentities;
        }
        [Serializable]
        sealed class BundleReceipt {
            public string bundle, outputPath; public string[] objectIdentities;
        }
        public void GenerateContentUpdate(AddressableAssetsBuildContext aa, AddressablesPlayerBuildResult result) {
            if (input.PreviousContentState != null)
                throw new InvalidOperationException("Content updates unsupported by prepared local ownership.");
            if (result != null)
                result.IsUpdateContentBuild = false;
        }
    }
}
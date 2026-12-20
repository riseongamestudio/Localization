using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.ResourceLocations;
using RiseOn.Localization.LocalOwnership;
using RiseOn.Localization.LocalOwnership.Editor;
namespace RiseOn.Localization.Tests {
    public sealed class LocalOwnerCatalogCoverageTests {
        private const string Guid = "11111111111111111111111111111111";
        private static LocalOwnerBuildPlan Plan() {
            var plan = new LocalOwnerBuildPlan {
                sourceStamp = "synthetic exact catalog coverage",
                selectedGuids = new[] { Guid },
                sourceIdentities = new[] { Guid + ":12800000" },
                rows = new[] { Row(1, "base", "base[first]"), Row(2, "base[second]") }
            };
            plan.fingerprint = plan.ComputeFingerprint();
            return plan;
        }
        private static LocalOwnerBuildPlan.Row Row(long id, params string[] keys) => new() { guid = Guid, localId = id, resource = "RiseOnLocalization/Owners/" + Guid + "_" + id, runtimeType = typeof(Texture2D).AssemblyQualifiedName, keys = keys };
        private static ContentCatalogDataEntry Entry(LocalOwnerBuildPlan plan, bool includeSecond = true) {
            var choices = new List<LocalOwnerRoute.Choice> { new() { identity = plan.rows[0].Identity, runtimeType = typeof(Texture2D).AssemblyQualifiedName, named = true, subKey = "first" } };
            if (includeSecond)
                choices.Add(new() {
                    identity = plan.rows[1].Identity,
                    runtimeType = typeof(Texture2D).AssemblyQualifiedName,
                    named = true,
                    subKey = "second"
                });
            return new ContentCatalogDataEntry(typeof(Texture2D), "source.asset", typeof(LocalOwnerProvider).FullName, new object[] { "base" }, null, LocalOwnerRoute.EncodeSelection(plan.rows[0].Identity, "source.asset", choices.ToArray()));
        }
        [Test]
        public void NamedSecondAtlasIsCoveredWithoutDuplicatingSerializedAliases() {
            var plan = Plan();
            var entry = Entry(plan);
            Assert.That(LocalOwnerCatalogCoverage.Capture(plan, new[] { entry }), Is.EquivalentTo(new[] { plan.rows[0].Identity, plan.rows[1].Identity }));
            Assert.That(entry.Keys, Is.EqualTo(new object[] { "base" }));
        }
        [Test]
        public void MissingNamedSelectionCannotSubstituteTheExpectedPlanIdentity() {
            var plan = Plan();
            Assert.Throws<InvalidOperationException>(() => LocalOwnerCatalogCoverage.Capture(plan, new[] { Entry(plan, false) }));
        }
        [Test]
        public void RewrittenCatalogRouteCannotPassCoverage() {
            var plan = Plan();
            var entry = Entry(plan);
            entry.InternalId = "rewritten.asset";
            Assert.Throws<InvalidOperationException>(() => LocalOwnerCatalogCoverage.Capture(plan, new[] { entry }));
        }
        [Test]
        public void CoverageMatchesUnmodifiedStockDynamicLocatorForNamedOnlyAtlas() {
            var plan = Plan();
            var entry = Entry(plan);
            var catalog = new ResourceLocationMap("private-coverage");
            var baseLocation = new ResourceLocationBase("base", entry.InternalId, entry.Provider, entry.ResourceType) { Data = entry.Data };
            catalog.Add("base", baseLocation);
            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            var implType = typeof(Addressables).Assembly.GetType("UnityEngine.AddressableAssets.AddressablesImpl", true);
            var impl = Activator.CreateInstance(implType, flags, null, new object[] { null }, null);
            try {
                implType.GetMethod("AddResourceLocator", flags).Invoke(impl, new object[] { catalog, null, null });
                var dynamicType = typeof(Addressables).Assembly.GetType("UnityEngine.AddressableAssets.DynamicResourceLocator", true);
                var dynamic = (IResourceLocator)Activator.CreateInstance(dynamicType, flags, null, new[] { impl }, null);
                Assert.That(dynamic.Locate("base[second]", typeof(Texture2D), out IList<IResourceLocation> locations), Is.True);
                Assert.That(locations.Count, Is.EqualTo(1));
                Assert.That(LocalOwnerRoute.TryResolve(locations[0].Data as string, locations[0].InternalId, typeof(Texture2D), out var identity), Is.True);
                Assert.That(identity, Is.EqualTo(plan.rows[1].Identity));
                Assert.That(LocalOwnerCatalogCoverage.Capture(plan, new[] { entry }), Does.Contain(identity));
            } finally { ((IDisposable)impl).Dispose(); }
        }
        private static LocalOwnerBuildPlan SharedPlan() {
            var plan = new LocalOwnerBuildPlan {
                sourceStamp = "shared typed catalog",
                selectedGuids = new[] { Guid },
                sourceIdentities = new[] { Guid + ":12800000" },
                rows = new[] { Row(1, "shared", "same-address", "shared[atlas]"), Row(2, "shared", "same-address", "shared[atlas]") }
            };
            plan.fingerprint = plan.ComputeFingerprint();
            return plan;
        }
        private static ContentCatalogDataEntry SharedEntry(LocalOwnerBuildPlan.Row row, string route) {
            return new ContentCatalogDataEntry(typeof(Texture2D), route, typeof(LocalOwnerProvider).FullName, new object[] { "shared", "same-address" }, null,
                LocalOwnerRoute.EncodeSelection(row.Identity, route, new[] { new LocalOwnerRoute.Choice { identity = row.Identity, runtimeType = row.runtimeType, named = true, subKey = "atlas" } }));
        }
        [Test]
        public void SharedTypedLabelAddressAndNamedSelectionKeepEveryPreparedOwner() {
            var plan = SharedPlan();
            var entries = plan.rows.Select((r, i) => SharedEntry(r, "route" + i)).ToArray();
            var stock = new ResourceLocationMap("shared-typed");
            foreach (var e in entries) {
                var location = new ResourceLocationBase("shared", e.InternalId, e.Provider, e.ResourceType) { Data = e.Data };
                stock.Add("shared", location);
            }
            Assert.That(stock.Locate("shared", typeof(Texture2D), out var found), Is.True);
            Assert.That(found.Count, Is.EqualTo(2));
            Assert.That(LocalOwnerCatalogCoverage.Capture(plan, entries), Is.EquivalentTo(plan.rows.Select(r => r.Identity)));
        }
        [Test]
        public void MissingMemberOfSharedSelectionIsRejected() {
            var plan = SharedPlan();
            Assert.Throws<InvalidOperationException>(() => LocalOwnerCatalogCoverage.Capture(plan, new[] { SharedEntry(plan.rows[0], "route0") }));
        }
        [Test]
        public void UnexpectedMemberOfSharedSelectionIsRejected() {
            var plan = SharedPlan();
            var extra = Row(3, "shared");
            var entries = plan.rows.Select((r, i) => SharedEntry(r, "route" + i)).Append(SharedEntry(extra, "unexpected"));
            Assert.Throws<InvalidOperationException>(() => LocalOwnerCatalogCoverage.Capture(plan, entries));
        }
        [Test]
        public void SharedLabelKeepsSeparateTypedSelections() {
            var plan = SharedPlan();
            plan.rows[1].runtimeType = typeof(Material).AssemblyQualifiedName;
            plan.fingerprint = plan.ComputeFingerprint();
            var entries = plan.rows.Select((r, i) => new ContentCatalogDataEntry(Type.GetType(r.runtimeType), "route" + i, typeof(LocalOwnerProvider).FullName,
                r.keys.Cast<object>().ToArray(), null, LocalOwnerRoute.Encode(r.Identity, "route" + i))).ToArray();
            Assert.That(LocalOwnerCatalogCoverage.Capture(plan, entries), Is.EquivalentTo(plan.rows.Select(r => r.Identity)));
        }
    }
}
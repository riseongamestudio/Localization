using NUnit.Framework;
using RiseOn.Localization.LocalOwnership;
namespace RiseOn.Localization.Tests {
    public sealed class LocalOwnerRouteTests {
        [Test]
        public void ArbitraryRouteRoundTripsAndMustMatchExactly() {
            const string id = "0123456789abcdef0123456789abcdef:-99";
            const string route = "Assets/字[atlas]|x:y#z\n";
            var data = LocalOwnerRoute.Encode(id, route);
            Assert.IsTrue(LocalOwnerRoute.TryRead(data, out var owner, out var value));
            Assert.AreEqual(id, owner);
            Assert.AreEqual(route, value);
            Assert.IsTrue(LocalOwnerRoute.TryMatch(data, route, out _));
            Assert.IsFalse(LocalOwnerRoute.TryMatch(data, route + "[other]", out _));
        }
        [TestCase(null)]
        [TestCase("")]
        [TestCase("RiseOn.LocalOwner.v1|999999999999:x")]
        [TestCase("RiseOn.LocalOwner.v1|0:x")]
        [TestCase("RiseOn.LocalOwner.v1|3:abc")]
        [TestCase("RiseOn.LocalOwner.v1|-1:ab")]
        public void MalformedDataFailsClosed(string value) {
            Assert.IsFalse(LocalOwnerRoute.TryRead(value, out _, out _));
        }
        [Test]
        public void BaseSelectionUsesRequestedTypeInsteadOfAdvisoryLocationType() {
            var values = new[] { new LocalOwnerRoute.Choice { identity = "font:1", runtimeType = typeof(UnityEngine.ScriptableObject).AssemblyQualifiedName }, new LocalOwnerRoute.Choice { identity = "font:2", runtimeType = typeof(UnityEngine.Texture2D).AssemblyQualifiedName } };
            var data = LocalOwnerRoute.EncodeSelection("font:2", "route", values);
            Assert.IsTrue(LocalOwnerRoute.TryResolve(data, "route", typeof(UnityEngine.Object), out var broad));
            Assert.AreEqual("font:1", broad);
            Assert.IsTrue(LocalOwnerRoute.TryResolve(data, "route", typeof(UnityEngine.Texture), out var typed));
            Assert.AreEqual("font:2", typed);
            Assert.IsFalse(LocalOwnerRoute.TryResolve(data, "route[other]", typeof(UnityEngine.Object), out _));
            Assert.IsFalse(LocalOwnerRoute.TryResolve(data, "route", typeof(UnityEngine.Material), out _));
        }
        [Test]
        public void StockDynamicSuffixSelectsExactNameRatherThanFirstCompatibleType() {
            var values = new[] { new LocalOwnerRoute.Choice { identity = "font:1", runtimeType = typeof(UnityEngine.ScriptableObject).AssemblyQualifiedName }, new LocalOwnerRoute.Choice { identity = "font:99", runtimeType = typeof(UnityEngine.Texture2D).AssemblyQualifiedName, named = true, subKey = "atlas" }, new LocalOwnerRoute.Choice { identity = "font:-99", runtimeType = typeof(UnityEngine.Texture2D).AssemblyQualifiedName, named = true, subKey = "atlas [字]|x:y" } };
            var data = LocalOwnerRoute.EncodeSelection("font:1", "route", values);
            Assert.IsTrue(LocalOwnerRoute.TryResolve(data, "route[atlas [字]|x:y]", typeof(UnityEngine.Object), out var id));
            Assert.AreEqual("font:-99", id);
            Assert.IsTrue(LocalOwnerRoute.TryResolve(data, "route[atlas [字]|x:y]", typeof(UnityEngine.Texture), out id));
            Assert.AreEqual("font:-99", id);
            Assert.IsFalse(LocalOwnerRoute.TryResolve(data, "route[atlas [字]|x:y]junk", typeof(UnityEngine.Object), out _));
            Assert.IsFalse(LocalOwnerRoute.TryResolve(data, "route[atlas]", typeof(UnityEngine.Material), out _));
            Assert.IsFalse(LocalOwnerRoute.TryResolve(data, "route[missing]", typeof(UnityEngine.Object), out _));
        }
    }
}
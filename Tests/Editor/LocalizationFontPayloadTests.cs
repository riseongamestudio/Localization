using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Localization.Tests {
    internal sealed class LocalizationFontPayloadTests {
        [Test]
        public void PayloadTableStoresOneCopyAndEntriesPointAtIt() {
            var data = ScriptableObject.CreateInstance<FontData>();
            try {
                var bytes = new byte[] { 1, 2, 3, 4 };
                data.payloadVersion = FontData.PayloadFormatVersion;
                data.payloads.Add(new FontData.Payload { identity = "sha256:fixture", bytes = bytes });
                var first = new FontData.Entry { payloadIndex = 0, bytes = bytes };
                var second = new FontData.Entry { payloadIndex = 0, bytes = bytes };
                data.entries.Add(first); data.entries.Add(second);
                Assert.That(data.payloads, Has.Count.EqualTo(1));
                Assert.That(data.entries.Select(item => item.payloadIndex), Is.EqualTo(new[] { 0, 0 }));
                Assert.That(data.entries.Select(item => item.bytes).Distinct().Count(), Is.EqualTo(1));
                Assert.That(EditorJsonUtility.ToJson(data), Does.Contain("payloadVersion"));
            } finally { Object.DestroyImmediate(data); }
        }

        [Test]
        public void UnsupportedPayloadVersionIsExplicitlyRejectedBeforeRuntimeUse() {
            var data = ScriptableObject.CreateInstance<FontData>();
            try {
                data.payloadVersion = FontData.PayloadFormatVersion - 1;
                Assert.Throws<System.InvalidOperationException>(() => data.ValidatePayloadFormat());
            } finally { Object.DestroyImmediate(data); }
        }
    }
}
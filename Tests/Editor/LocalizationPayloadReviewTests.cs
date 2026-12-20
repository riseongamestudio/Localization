using System;
using NUnit.Framework;
using UnityEngine;

namespace RiseOn.Localization.Tests {
    internal sealed class LocalizationPayloadReviewTests {
        [Test]
        public void PayloadFingerprintBindsIndexOrderUsedByEntries() {
            var data = ScriptableObject.CreateInstance<FontData>();
            try {
                data.payloadVersion = FontData.PayloadFormatVersion;
                var first = new FontData.Payload { identity = "A", bytes = new byte[] { 1 } };
                var second = new FontData.Payload { identity = "B", bytes = new byte[] { 2 } };
                data.payloads.Add(first); data.payloads.Add(second);
                var stamp = Editor.LocalizationPresentationBuild.Fingerprint(data);
                data.payloads.Reverse();
                Assert.That(Editor.LocalizationPresentationBuild.Fingerprint(data), Is.Not.EqualTo(stamp),
                    "Entries address payloads by index: swapping table rows changes runtime font identity");
            } finally { UnityEngine.Object.DestroyImmediate(data); }
        }

        [Test]
        public void InvalidLaterPayloadDoesNotPublishEarlierViewAndCanBeCorrected() {
            var data = ScriptableObject.CreateInstance<FontData>();
            try {
                data.payloadVersion = FontData.PayloadFormatVersion;
                var bytes = new byte[] { 1, 2, 3 };
                data.payloads.Add(new FontData.Payload { identity = "fixture", bytes = bytes });
                var first = new FontData.Entry { payloadIndex = 0 };
                var bad = new FontData.Entry { payloadIndex = 1 };
                var native = new FontData.Entry { payloadIndex = -1, bytes = new byte[] { 7 } };
                data.entries.Add(first); data.entries.Add(bad); data.entries.Add(native);
                Assert.Throws<InvalidOperationException>(() => data.BindPayloads());
                Assert.That(first.bytes, Is.Null, "A failed bind is atomic");
                bad.payloadIndex = 0;
                Assert.DoesNotThrow(() => data.BindPayloads());
                Assert.That(first.bytes, Is.SameAs(bytes));
                Assert.That(bad.bytes, Is.SameAs(bytes));
                Assert.That(native.bytes, Is.Null);
            } finally { UnityEngine.Object.DestroyImmediate(data); }
        }
    }
}
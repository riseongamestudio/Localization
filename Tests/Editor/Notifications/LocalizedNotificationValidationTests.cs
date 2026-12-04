#pragma warning disable ROLLOC001 // Tests deliberately mutate Unity data to verify failure boundaries.
using System;
using System.Linq;
using NUnit.Framework;
using RiseOn.Localization.Editor;
using RiseOn.Localization.Notifications;
using RiseOn.Notifications;
using UnityEditor;
using UnityEngine;
using UnityEngine.Localization.Tables;

namespace RiseOn.Localization.Tests {
    internal sealed class LocalizedNotificationValidationTests {
        [Test] public void DefinitionChecksRequiredKeysArgumentsAndEveryLocalePlainOutput() {
            const string path = "Assets/LocalizationNotificationReview.asset";
            var type = typeof(NotificationContentSource).Assembly.GetType("RiseOn.Notifications.NotificationDefinition", true);
            var definition = ScriptableObject.CreateInstance(type); AssetDatabase.CreateAsset(definition, path);
            var source = new LocalizedNotificationContent();
            var serialized = new SerializedObject(definition); serialized.FindProperty("content").managedReferenceValue = source; serialized.ApplyModifiedPropertiesWithoutUndo();
            var settings = LocalizationAuthoring.Find(); var key = settings.keys.First(key => key.smart);
            var entry = ((StringTable)LocalizationAuthoring.Texts(settings).GetTable("vi")).GetEntry(key.entry); var saved = entry.Value;
            try {
                Assert.That(LocalizationValidation.BindingErrors().Where(error => error.Contains(path)), Has.Some.Contains("Choose a text key"));
                Configure(definition, key.id, false);
                Assert.That(LocalizationValidation.BindingErrors().Where(error => error.Contains(path)), Has.Some.Contains("argument names"));
                Configure(definition, key.id, true);
                Assert.That(LocalizationValidation.BindingErrors().Where(error => error.Contains(path)), Is.Empty);
                entry.Value = "<b>{count}</b>";
                Assert.That(LocalizationValidation.BindingErrors().Any(error => error.Contains(path) && error.IndexOf("plain", StringComparison.OrdinalIgnoreCase) >= 0), Is.True);
                entry.Value = "";
                Assert.That(LocalizationValidation.BindingErrors().Where(error => error.Contains(path)), Has.Some.Contains("empty"));
            } finally { entry.Value = saved; AssetDatabase.DeleteAsset(path); LocalizationValidation.Invalidate(); }

            static void Configure(ScriptableObject definition, string identity, bool arguments) {
                var serialized = new SerializedObject(definition); var content = serialized.FindProperty("content");
                foreach (var field in new[] { "title", "body" }) {
                    content.FindPropertyRelative(field).FindPropertyRelative("id").stringValue = identity;
                    var values = content.FindPropertyRelative(field + "Arguments"); values.arraySize = arguments ? 1 : 0;
                    if (!arguments) continue;
                    var value = values.GetArrayElementAtIndex(0);
                    value.FindPropertyRelative("name").stringValue = "count"; value.FindPropertyRelative("kind").enumValueIndex = (int)ArgumentKind.Count; value.FindPropertyRelative("integer").longValue = 3;
                }
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
        }
    }
}
using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Localization.Tests {
    internal static class LocalizationNotificationAcceptance {
        internal static void Prepare() {
            var assembly = AppDomain.CurrentDomain.GetAssemblies().Single(assembly => assembly.GetName().Name is "RiseOn.Notifications.Editor");
            var flags = BindingFlags.NonPublic | BindingFlags.Static;
            var type = assembly.GetType("RiseOn.Notifications.Editor.NotificationProjectSettings", true);
            var settings = (ScriptableObject)(type.GetMethod("Find", flags).Invoke(null, null) ?? type.GetMethod("Create", flags).Invoke(null, null));
            var serialized = new SerializedObject(settings);
            serialized.FindProperty("outputNamespace").stringValue = "LocalizationNotificationFixture";
            serialized.FindProperty("outputAssembly").stringValue = "Assembly-CSharp";
            serialized.ApplyModifiedPropertiesWithoutUndo();
            var catalog = new SerializedObject(serialized.FindProperty("data").objectReferenceValue);
            catalog.FindProperty("autoRequestPermissionOnAppOpen").boolValue = false; catalog.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            assembly.GetType("RiseOn.Notifications.Editor.NotificationSetup", true).GetMethod("Apply", flags).Invoke(null, null);
            assembly.GetType("RiseOn.Notifications.Editor.NotificationCompiler", true).GetMethod("Apply", flags).Invoke(null, new object[] { settings });
            AssetDatabase.SaveAssets();
            UnityEngine.Debug.Log("LOCALIZATION_OPTIONAL_NOTIFICATIONS_FIXTURE_APPLIED");
        }
    }
}
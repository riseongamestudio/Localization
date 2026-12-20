using System;
using System.Collections.Generic;
using System.Linq;
using RiseOn.Core.Editor;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Localization.Editor {
    [CustomPropertyDrawer(typeof(TextKey))]
    [CustomPropertyDrawer(typeof(LocaleKey))]
    [CustomPropertyDrawer(typeof(AssetKey<>))]
    internal sealed class LocalizationKeyDrawer : PropertyDrawer {
        public override void OnGUI(Rect rect, SerializedProperty property, GUIContent label) {
            var identity = property.FindPropertyRelative("id");
            if (identity == null) { EditorGUI.LabelField(rect, label.text, "Invalid localization reference"); return; }
            var settings = LocalizationAuthoring.Find();
            var choices = new List<(string Name, string Value)> { ("None", "") };
            if (settings != null) {
                var fieldType = fieldInfo.FieldType;
                if (fieldType.IsArray) fieldType = fieldType.GetElementType();
                if (fieldType.IsGenericType && fieldType.GetGenericTypeDefinition() == typeof(List<>)) fieldType = fieldType.GetGenericArguments()[0];
                if (fieldType == typeof(TextKey)) choices.AddRange(settings.keys.Select(k => (k.path, k.id)));
                else if (fieldType == typeof(LocaleKey)) choices.AddRange(settings.languages.Where(l => l.enabled).Select(l => (l.nativeName, l.id)));
                else {
                    if (fieldType.IsGenericType) {
                        var assetType = fieldType.GetGenericArguments()[0];
                        choices.AddRange(settings.assets.Where(k => LocalizationAuthoring.AssetType(k.kind) == assetType).Select(k => (k.path, k.id)));
                    }
                }
            }
            var serialized = property.serializedObject; var path = identity.propertyPath;
            ChoiceFieldUtility.Value(EditorGUI.PrefixLabel(rect, label), choices, identity.stringValue, value => {
                serialized.Update(); serialized.FindProperty(path).stringValue = value; serialized.ApplyModifiedProperties();
            });
        }
    }
}
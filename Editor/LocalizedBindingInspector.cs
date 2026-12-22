using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Localization.Editor {
    [CustomEditor(typeof(LocalizedTextBinding), true)]
    internal sealed class LocalizedBindingInspector : UnityEditor.Editor {
        public override void OnInspectorGUI() {
            if (GUILayout.Button("Setup Target")) {
                Undo.RecordObject(target, "Setup localization target");
                ((LocalizedTextBinding)target).SetupTarget(); EditorUtility.SetDirty(target);
            }
            serializedObject.Update();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("target"));
            var key = serializedObject.FindProperty("key"); var before = key.FindPropertyRelative("id").stringValue;
            EditorGUILayout.PropertyField(key);
            var font = serializedObject.FindProperty("font"); if (font != null) EditorGUILayout.PropertyField(font);
            serializedObject.ApplyModifiedProperties();
            var binding = (LocalizedTextBinding)target;
            var settings = LocalizationAuthoring.Find();
            var definition = settings?.keys.FirstOrDefault(k => k.id == binding.key.id);
            if (definition == null) {
                EditorGUILayout.HelpBox("Choose a declared text key in Localization settings. Unknown identities cannot resolve.", MessageType.Error); return;
            }
            if (before != binding.key.id || !definition.args.Select(a => a.name).SequenceEqual(binding.arguments.Select(a => a.name))) {
                EditorGUILayout.HelpBox("Arguments differ from the selected key schema. Sync creates scalar fields; it does not read gameplay objects.", MessageType.Info);
                if (GUILayout.Button("Sync argument fields")) {
                    Undo.RecordObject(binding,"Sync localization arguments");
                    binding.arguments = definition.args.Select(arg => binding.arguments.FirstOrDefault(a => a.name == arg.name && a.kind == arg.kind) ?? new InspectorArgument { name=arg.name,kind=arg.kind,text=arg.sample,integer=arg.kind is ArgumentKind.Count or ArgumentKind.Integer && long.TryParse(arg.sample,out var number) ? number : 0, number=arg.kind is ArgumentKind.Decimal ? arg.sample : "0" }).ToList();
                    EditorUtility.SetDirty(binding); serializedObject.Update();
                }
            }
            foreach (var argument in binding.arguments) {
                Undo.RecordObject(binding,"Edit localized text argument"); EditorGUI.BeginChangeCheck();
                switch(argument.kind) {
                    case ArgumentKind.String: argument.text=EditorGUILayout.TextField(argument.name,argument.text); break;
                    case ArgumentKind.Integer: argument.integer=EditorGUILayout.LongField(argument.name,argument.integer); break;
                    case ArgumentKind.Count: argument.integer=EditorGUILayout.LongField(argument.name,argument.integer); if(argument.integer<0)EditorGUILayout.HelpBox("Count must be nonnegative.",MessageType.Error); break;
                    default: argument.number=EditorGUILayout.TextField(argument.name,argument.number); break;
                }
                if(EditorGUI.EndChangeCheck())EditorUtility.SetDirty(binding);
            }
            if(binding.LastFailure != null)EditorGUILayout.HelpBox(binding.LastFailure.ToString(),MessageType.Error);
        }
    }
}
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace RiseOn.Localization.Editor {
    [InitializeOnLoad]
    internal sealed class LocalizationShapingBuild : IPreprocessBuildWithReport {
        static LocalizationShapingBuild() { Register(); }
        public int callbackOrder => -1000;
        internal const string DictionaryPath = "Assets/RiseOn/Localization/Resources/thai-dictionary.txt";
        internal static string DictionarySource => AssetDatabase.GetAllAssetPaths().Single(path => path.EndsWith("/Editor/ThaiDictionary.txt", StringComparison.Ordinal));
        internal static bool Required() {
            var settings = LocalizationAuthoring.Find();
            return settings != null && PresentationRequirements.Required(settings) != PresentationScripts.None;
        }
        internal static void Register() {
            foreach (var path in AssetDatabase.GetAllAssetPaths().Where(p => p.Contains("/ThirdParty/HarfBuzz/"))) {
                if (AssetImporter.GetAtPath(path) is PluginImporter importer) importer.SetIncludeInBuildDelegate(_ => Required());
            }
        }
        internal static void Prepare() {
            const string root = "Assets/RiseOn/Localization/Resources/";
            var settings = LocalizationAuthoring.Find();
            var thai = settings != null && (PresentationRequirements.Required(settings) & PresentationScripts.Thai) != 0;
            var destination = DictionaryPath;
            if (thai) {
                var source = DictionarySource;
                Directory.CreateDirectory(root);
                if (!File.Exists(destination) || !File.ReadAllBytes(source).SequenceEqual(File.ReadAllBytes(destination))) {
                    File.Copy(source, destination, true); AssetDatabase.ImportAsset(destination, ImportAssetOptions.ForceSynchronousImport);
                }
            } else if (File.Exists(destination)) AssetDatabase.DeleteAsset(destination);
            if (!Required()) {
                var path = root + "LocalizationFontData.asset";
                if (File.Exists(path)) AssetDatabase.DeleteAsset(path);
                FontData.registered.Clear();
                if (settings != null) settings.appliedPresentation = null;
            }
            Register();
        }
        public void OnPreprocessBuild(BuildReport report) { Register(); }
    }
}
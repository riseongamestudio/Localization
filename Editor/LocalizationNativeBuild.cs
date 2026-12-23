using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace RiseOn.Localization.Editor {
    internal static class LocalizationNativeBuild {
        internal const string AndroidRoot = "Assets/RiseOn/Localization/Native/Localization.androidlib";
        internal const string AndroidManifest = AndroidRoot + "/AndroidManifest.xml";
        internal const string LocaleConfig = AndroidRoot + "/res/xml/riseon_locales.xml";
        internal const string Declaration = "Assets/RiseOn/Localization/Native/locales.json";
        private const string Gradle = "apply plugin: 'com.android.library'\nandroid {\n    namespace 'com.riseon.localization'\n    compileSdkVersion providers.gradleProperty('unity.compileSdkVersion').get().toInteger()\n    defaultConfig { minSdkVersion providers.gradleProperty('unity.minSdkVersion').get().toInteger() }\n    sourceSets { main { manifest.srcFile 'AndroidManifest.xml'; res.srcDirs = ['res'] } }\n}\n";
        internal static string Expected(LocalizationSettings settings) { return settings.source + "\n" + string.Join("\n", settings.languages.Where(l => l.enabled).Select(l => l.tag).OrderBy(t => t, StringComparer.Ordinal)); }
        internal static void Configure(LocalizationSettings settings) {
            var folder = Path.GetDirectoryName(Declaration); Directory.CreateDirectory(folder);
            File.WriteAllText(Declaration, Expected(settings), new System.Text.UTF8Encoding(false));
            Directory.CreateDirectory(Path.GetDirectoryName(LocaleConfig));
            XNamespace android = "http://schemas.android.com/apk/res/android";
            var config = new XDocument(new XElement("locale-config", new XAttribute(XNamespace.Xmlns + "android", android), settings.languages.Where(l => l.enabled).Select(l => new XElement("locale", new XAttribute(android + "name", l.tag)))));
            config.Save(LocaleConfig);
            new XDocument(new XElement("manifest", new XAttribute(XNamespace.Xmlns + "android", android), new XAttribute("package", "com.riseon.localization"), new XElement("application", new XAttribute(android + "localeConfig", "@xml/riseon_locales")))).Save(AndroidManifest);
            File.WriteAllText(AndroidRoot + "/project.properties", "android.library=true\n");
            File.WriteAllText(AndroidRoot + "/build.gradle", Gradle);
            AssetDatabase.Refresh();
        }
        internal static void Validate(LocalizationSettings settings) {
            if (!File.Exists(Declaration) || File.ReadAllText(Declaration) != Expected(settings)) throw new BuildFailedException("Localization: the native language list does not match the enabled languages. Press Configure Native Languages in Project Settings > RiseOn > Localization.");
            if (!File.Exists(LocaleConfig) || !File.Exists(AndroidManifest)) throw new BuildFailedException("Localization: the Android language list is missing. Press Configure Native Languages in Project Settings > RiseOn > Localization.");
            if (!File.Exists(AndroidRoot + "/build.gradle") || File.ReadAllText(AndroidRoot + "/build.gradle").Replace("\r\n", "\n") is not Gradle || !File.Exists(AndroidRoot + "/project.properties") || File.ReadAllText(AndroidRoot + "/project.properties").Trim() is not "android.library=true") throw new BuildFailedException("Localization: the generated Android library was changed. Press Configure Native Languages in Project Settings > RiseOn > Localization.");
            XNamespace android = "http://schemas.android.com/apk/res/android";
            var tags = XDocument.Load(LocaleConfig).Root?.Elements("locale").Select(e => (string)e.Attribute(android + "name")).OrderBy(t => t, StringComparer.Ordinal).ToArray();
            if (tags == null || !tags.SequenceEqual(settings.languages.Where(l => l.enabled).Select(l => l.tag).OrderBy(t => t, StringComparer.Ordinal))) throw new BuildFailedException("Localization: the generated Android language list was changed. Press Configure Native Languages in Project Settings > RiseOn > Localization.");
            var application = XDocument.Load(AndroidManifest).Root?.Element("application");
            if ((string)application?.Attribute(android + "localeConfig") is not "@xml/riseon_locales") throw new BuildFailedException("Localization: the generated Android manifest no longer points to the language list. Press Configure Native Languages in Project Settings > RiseOn > Localization.");
        }
        internal static void MergeAndroidLauncher(string unityLibrary) {
            Validate(LocalizationAuthoring.Find());
            var path = Path.Combine(Path.GetDirectoryName(unityLibrary), "launcher/src/main/AndroidManifest.xml");
            var document = XDocument.Load(path);
            XNamespace android = "http://schemas.android.com/apk/res/android";
            var application = document.Root?.Element("application") ?? throw new BuildFailedException("Localization needs the generated launcher application element: " + path);
            var previous = (string)application.Attribute(android + "localeConfig");
            if (!string.IsNullOrEmpty(previous) && previous is not "@xml/riseon_locales") throw new BuildFailedException("The launcher already declares another localeConfig: " + previous + ". Resolve native language ownership before building.");
            // AGP discards a library localeConfig. Emit the explicitly configured declaration on the application module.
            application.SetAttributeValue(android + "localeConfig", "@xml/riseon_locales");
            document.Save(path);
        }
        [PostProcessBuild(100)]
        private static void IOS(BuildTarget target, string path) {
            if (target is not BuildTarget.iOS) return;
            var merged = false;
#if UNITY_IOS
            var settings = LocalizationAuthoring.Find(); Validate(settings);
            var plist = new UnityEditor.iOS.Xcode.PlistDocument();
            var file = Path.Combine(path, "Info.plist"); plist.ReadFromFile(file);
            plist.root.SetString("CFBundleDevelopmentRegion", settings.source);
            var existing = plist.root.values.TryGetValue("CFBundleLocalizations", out var value) ? value.AsArray().values.Select(v => v.AsString()).ToArray() : Array.Empty<string>();
            var locales = plist.root.CreateArray("CFBundleLocalizations");
            foreach (var tag in existing.Concat(settings.languages.Where(l => l.enabled).Select(l => l.tag)).Distinct(StringComparer.OrdinalIgnoreCase)) locales.AddString(tag);
            plist.WriteToFile(file);
            merged = true;
#endif
            if (!merged) throw new BuildFailedException("iOS module is required to merge Localization bundle declarations.");
        }
    }
#if UNITY_ANDROID
    internal sealed class LocalizationAndroidBuild : UnityEditor.Android.IPostGenerateGradleAndroidProject {
        public int callbackOrder => 100;
        public void OnPostGenerateGradleAndroidProject(string path) { LocalizationNativeBuild.MergeAndroidLauncher(path); }
    }
#endif
}
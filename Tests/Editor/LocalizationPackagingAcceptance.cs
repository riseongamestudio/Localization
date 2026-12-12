using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using RiseOn.Localization.Editor;

namespace RiseOn.Localization.Tests {
    internal static class LocalizationPackagingAcceptance {
        internal static void PlainCatalog() {
            // Independent packaging cases start from a fresh catalog. This is
            // ordinary first-time Apply, not a language-rename acceptance gate.
            AssetDatabase.DeleteAsset(LocalizationAuthoring.Root);
            AssetDatabase.DeleteAsset("Assets/LocalizationAcceptance");
            LocalizationAcceptance.Prepare(); LocalizationAcceptance.CompletePrepare();
            if (LocalizationShapingBuild.Required()) throw new InvalidOperationException("Plain catalog unexpectedly needs shaping.");
            UnityEngine.Debug.Log("LOCALIZATION_PLAIN_CATALOG_APPLIED");
        }
        internal static void BuildPlain() {
            if (LocalizationShapingBuild.Required()) throw new InvalidOperationException("Apply the plain catalog before this build.");
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            new GameObject("Plain localization").AddComponent<LocalizationPlainPlayer>();
            const string path="Assets/LocalizationReview/Plain.unity";EditorSceneManager.SaveScene(scene,path);
            Build(path);
        }
        internal static void BuildIosShaped() {
            if (!LocalizationShapingBuild.Required()) throw new InvalidOperationException("Apply the shaped catalog before this build.");
            // Compile a linked scene that keeps the real runtime binding, not a
            // standalone P/Invoke sample. The existing corpus owns its fonts.
            Build("Assets/LocalizationReview/Corpus.unity");
        }
        private static void Build(string scene) {
            var target=EditorUserBuildSettings.activeBuildTarget;
            PlayerSettings.SetScriptingBackend(BuildPipeline.GetBuildTargetGroup(target),ScriptingImplementation.IL2CPP);
            PlayerSettings.SetManagedStrippingLevel(BuildPipeline.GetBuildTargetGroup(target),ManagedStrippingLevel.High);
            PlayerSettings.stripEngineCode=true;
            var folder=Path.Combine(LocalizationAcceptance.Evidence,"Build");Directory.CreateDirectory(folder);
            var output=Path.Combine(folder,target is BuildTarget.iOS?"Xcode":target is BuildTarget.Android?"Plain.apk":"Plain.exe");
            var setupType=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("RiseOn.Bootstrapper.Testing.BootTestSetup")).First(t=>t!=null);
            var setup=(UnityEngine.TestTools.IPrebuildSetup)Activator.CreateInstance(setupType);setup.Setup();
            var previous=EditorBuildSettings.scenes;
            try {
                EditorBuildSettings.scenes=new[]{new EditorBuildSettingsScene(scene,true)};
                var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{scene},target=target,locationPathName=output,options=BuildOptions.IncludeTestAssemblies});
                File.WriteAllText(Path.Combine(LocalizationAcceptance.Evidence,"packaging-build.json"),JsonUtility.ToJson(new Row{shaped=LocalizationShapingBuild.Required(),target=target.ToString(),result=result.summary.result.ToString(),errors=result.summary.totalErrors},true));
                if(result.summary.result!=BuildResult.Succeeded)throw new InvalidOperationException("Packaging build failed");
            } finally {EditorBuildSettings.scenes=previous;((UnityEngine.TestTools.IPostBuildCleanup)setup).Cleanup();}
        }
        [Serializable] private sealed class Row { public bool shaped;public string target,result;public int errors; }
    }
}
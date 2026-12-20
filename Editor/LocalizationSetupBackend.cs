using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using RiseOn.Core.Editor;
using UnityEditor;

namespace RiseOn.Localization.Editor {
    internal sealed class LocalizationSetupBackend : ILocalizationSetupBackend {
        RiseOn.Localization.LocalizationSettings AuthoringSettings => LocalizationAuthoring.Find();
        public string Revision => RiseOn.Core.Editor.Revision.Current();
        public string State => Hash(Encoding.UTF8.GetBytes((AuthoringSettings ? EditorJsonUtility.ToJson(AuthoringSettings) : "absent") + "\n" + string.Join("\n", new[] { LocalizationAuthoring.SettingsPath, AuthoringSettings?.output ?? "", "UserSettings/RiseOnLocalizationSchema.json" }.Select(FileState))));
        public List<FileChange> Preview(string id) {
            var settings = AuthoringSettings;
            if (id == LocalizationSetupAction.Create) { if (settings) return new(); RequireFree(LocalizationAuthoring.SettingsPath); return new(){Change(LocalizationAuthoring.SettingsPath,null,"create")}; }
            if (!settings) throw new InvalidOperationException("Create Localization settings before validating or applying the catalog.");
            Validate(settings);
            if (id == LocalizationSetupAction.Validate) return new();
            if (id == LocalizationSetupAction.BuildContent) return new[] { "Library/RiseOn/LocalizationContent.json" }.Concat(LocalizationContentBuild.ValidationInputs()).Distinct(StringComparer.OrdinalIgnoreCase).Select(path => Change(path, null, "update")).ToList();
            if (id == LocalizationSetupAction.ApplyCatalog && !LocalizationAuthoring.IsPending(settings)) return new();
            var changes = new List<FileChange> { Change(settings.output, null, "update"), Change(LocalizationCodeGeneration.Output(settings), null, "update"), Change("UserSettings/RiseOnLocalizationSchema.json", null, "update") };
            AddMetadata(changes, settings.output); AddMetadata(changes, LocalizationCodeGeneration.Output(settings)); return changes;
        }
        public void Apply(string id){IssueService.RequireMutation();if(id==LocalizationSetupAction.Create){LocalizationAuthoring.CreateSettings();return;}var settings=AuthoringSettings??throw new InvalidOperationException("Create Localization settings first.");Validate(settings);if(id==LocalizationSetupAction.ApplyCatalog)LocalizationAuthoring.Apply(settings);else if(id==LocalizationSetupAction.BuildContent)LocalizationContentBuild.Build();}
        public List<FileChange> Readback(List<FileChange> changes)=>changes.Select(x=>{if(!File.Exists(x.path))throw new IOException("Localization output missing: "+x.path);return new FileChange(x.path,x.beforeHash,FileHash(x.path),x.operation);}).ToList();
        static void Validate(RiseOn.Localization.LocalizationSettings settings){var errors=LocalizationValidation.Issues(settings,true).Where(x=>x.Blocking).Select(x=>x.Message).Concat(LocalizationValidation.BindingErrors()).ToArray();if(errors.Length>0)throw new InvalidOperationException(string.Join("\n",errors));}
        static void RequireFree(string p){if(File.Exists(p)||Directory.Exists(p)||File.Exists(p+".meta")||AssetDatabase.LoadMainAssetAtPath(p)!=null)throw new InvalidOperationException("Localization settings path is occupied.");}
        static FileChange Change(string p,string a,string o)=>new(p,FileHash(p),a,o);static string FileState(string p)=>p+":"+FileHash(p)+":"+FileHash(p+".meta");static string FileHash(string p)=>File.Exists(p)?Hash(File.ReadAllBytes(p)):"";static string Hash(byte[]b){using var s=SHA256.Create();return BitConverter.ToString(s.ComputeHash(b)).Replace("-","").ToLowerInvariant();}static void AddMetadata(List<FileChange> c,string p){while(p.StartsWith("Assets/",StringComparison.Ordinal)){if(!File.Exists(p+".meta")&&!c.Any(x=>x.path==p+".meta"))c.Add(Change(p+".meta",null,"create"));p=Path.GetDirectoryName(p)?.Replace('\\','/')??"";}}
    }
}
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEngine;

namespace RiseOn.Localization.Editor {
    internal static class LocalizationCodeGeneration {
        internal static string Output(LocalizationSettings settings) { return Path.Combine(Path.GetDirectoryName(settings.output), "LocalizationKeys.g.cs").Replace('\\', '/'); }
        internal static void Write(LocalizationSettings settings, string input) {
            var folder = Path.GetFullPath("Library/RiseOn/LocalizationGenerator"); Directory.CreateDirectory(folder);
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(LocalizationSdk).Assembly).resolvedPath;
            var contents = EditorApplication.applicationContentsPath;
            var data = Application.platform switch {
                RuntimePlatform.WindowsEditor => contents,
                RuntimePlatform.OSXEditor => Path.Combine(contents, "Resources/Scripting"),
                RuntimePlatform.LinuxEditor => contents,
                _ => throw new PlatformNotSupportedException("Localization code generation requires a Unity Editor platform.")
            };
            var compiler = Path.Combine(data, "DotNetSdkRoslyn");
            var runtime = Path.Combine(data, "NetCoreRuntime");
            var dotnet = Path.Combine(runtime, Application.platform is RuntimePlatform.WindowsEditor ? "dotnet.exe" : "dotnet");
            var framework = Directory.GetDirectories(Path.Combine(runtime, "shared/Microsoft.NETCore.App")).Single();
            var generator = Path.Combine(package, "Runtime/Analyzer/RiseOn.Localization.Generator.dll");
            var source = Path.Combine(package, "Editor/CodeGeneration~/Emit.cs");
            var executable = Path.Combine(folder, "LocalizationEmit.dll");
            var references = Directory.GetFiles(framework, "*.dll").Where(Managed).Concat(new[] { generator, Path.Combine(compiler,"Microsoft.CodeAnalysis.dll"), Path.Combine(compiler,"Microsoft.CodeAnalysis.CSharp.dll") });
            var response = Path.Combine(folder, "build.rsp");
            File.WriteAllLines(response, new[] { "-nologo", "-nostdlib", "-target:exe", "-out:" + Quote(executable), Quote(source) }.Concat(references.Select(p => "-reference:" + Quote(p))));
            Run(dotnet, "exec " + Quote(Path.Combine(compiler,"csc.dll")) + " @" + Quote(response));
            foreach (var name in new[] { "Microsoft.CodeAnalysis.dll", "Microsoft.CodeAnalysis.CSharp.dll" }) File.Copy(Path.Combine(compiler,name), Path.Combine(folder,name), true);
            File.Copy(generator,Path.Combine(folder,Path.GetFileName(generator)),true);
            File.Copy(Path.Combine(compiler,"csc.runtimeconfig.json"),Path.Combine(folder,"LocalizationEmit.runtimeconfig.json"),true);
            var request = Path.Combine(folder,"input.txt"); var generated = Path.Combine(folder,"output.cs");
            File.WriteAllText(request,input);
            Run(dotnet, Quote(executable)+" "+Quote(request)+" "+Quote(generated));
            var bytes = File.ReadAllBytes(generated);
            Directory.CreateDirectory(Path.GetDirectoryName(settings.output));
            File.WriteAllBytes(Output(settings),bytes);

            static bool Managed(string path) {
                using var stream = File.OpenRead(path); using var reader = new BinaryReader(stream);
                stream.Position = 0x3c; var pe = reader.ReadUInt32(); stream.Position = pe;
                if (reader.ReadUInt32() is not 0x00004550) return false;
                stream.Position = pe + 24; var magic = reader.ReadUInt16();
                if (magic is not (0x10b or 0x20b)) return false;
                stream.Position = pe + 24 + (magic is 0x20b ? 112 : 96) + 14 * 8;
                return reader.ReadUInt32() is not 0;
            }
            static string Quote(string value) {
                if (value.Contains('"') || value.Contains('\n') || value.Contains('\r')) throw new ArgumentException("Invalid generator path.");
                return "\""+value+"\"";
            }
            static void Run(string executable, string arguments) {
                using var process = Process.Start(new ProcessStartInfo(executable, arguments) { UseShellExecute=false, CreateNoWindow=true, RedirectStandardOutput=true, RedirectStandardError=true });
                var output=process.StandardOutput.ReadToEndAsync(); var error=process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(60000)) { process.Kill(); throw new TimeoutException("Localization code generation exceeded 60 seconds."); }
                if (process.ExitCode is not 0) throw new InvalidOperationException("Localization code generation failed: "+output.GetAwaiter().GetResult()+" "+error.GetAwaiter().GetResult());
            }
        }
    }
}
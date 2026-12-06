using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using RiseOn.Localization.Generator;

internal static class Program {
    private static int passed;
    private static readonly MetadataReference[] framework = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")).Split(Path.PathSeparator).Select(p => MetadataReference.CreateFromFile(p)).ToArray();
    private const string UnityStub = @"namespace UnityEngine.Localization.Settings { public class LocalizationSettings { public static object SelectedLocale {get;set;} public static event System.Action Changed; public static void Raise() { Changed?.Invoke(); } } public class LocalizedDatabase<TTable,TEntry> { public object GetTableAsync() => null; } public class LocalizedStringDatabase : LocalizedDatabase<object,object> {} } namespace UnityEngine.Localization { public class LocalizedString { public string GetLocalizedString() => null; } public class LocalizedAsset<TObject> { public void Load() {} } public class LocalizedSprite : LocalizedAsset<object> {} public class Locale { public string Identifier {get;set;} } } namespace UnityEngine.Localization.Tables { public class StringTableEntry { public string GetLocalizedString() => null; public string Value {get;set;} } public class StringTable { public void AddEntry() {} } }";
    private const string PackStub = @"namespace RiseOn.Localization { public static class LocalizationSdk { public static void Text() {} } public readonly struct TextKey { public TextKey(string id) {} } public readonly struct TextKey<T> { public TextKey(string id) {} } public readonly struct LocaleKey { public LocaleKey(string id) {} } public readonly struct AssetKey<T> { public AssetKey(string id) {} } public interface ILocalizationArgs { void Write(System.Collections.Generic.IDictionary<string, object> values); } } namespace UnityEngine { public class Sprite {} public class Font {} } namespace TMPro { public class TMP_FontAsset {} }";
    private static int Main() {
        try { RunChecks(); return 0; }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
    private static void RunChecks() {
        ApplyContractChecks.Run("Localization", new[] { "Apply catalog declarations", "Apply Languages", "Apply text schema", "Apply asset schema" }, "5726fd8b1bfb3da4c93806187a60082be9143799a2e72c020b3c5225b069fe4c");
        var unity = Reference("Unity.Localization", UnityStub);
        var pack = Reference("RiseOn.Localization", PackStub);
        var addressables = Reference("Unity.Addressables", "namespace UnityEngine.AddressableAssets { public static class Addressables { public static void LoadAssetAsync(string key) {} public static void Release(object handle) {} } }");
        Check(Analyze("class C { void M() { UnityEngine.AddressableAssets.Addressables.LoadAssetAsync(\"GameText\"); } }", "Consumer", unity, pack, addressables) is 1, "Known own collection Addressables bypass");
        Check(Analyze("class C { void M() { UnityEngine.AddressableAssets.Addressables.LoadAssetAsync(\"GameLevel\"); } }", "Consumer", unity, pack, addressables) is 0, "Game-owned Addressables content remains valid");
        Check(Analyze("class C { void M(string dynamicKey) { UnityEngine.AddressableAssets.Addressables.LoadAssetAsync(dynamicKey); } }", "Consumer", unity, pack, addressables) is 0, "Dynamic ownership is not guessed");
        Check(Analyze("class C { void M() { UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocale = null; } }", "Consumer", unity, pack) is 1, "Static property setter");
        Check(Analyze("class C { void M() { new UnityEngine.Localization.LocalizedString().GetLocalizedString(); } }", "Consumer", unity, pack) >= 1, "Construction and method overload");
        Check(Analyze("class C { void M() { new UnityEngine.Localization.LocalizedSprite().Load(); } }", "Consumer", unity, pack) >= 1, "Derived asset operations");
        Check(Analyze("class C { void M(UnityEngine.Localization.Settings.LocalizedStringDatabase db) { db.GetTableAsync(); } }", "Consumer", unity, pack) is 1, "Instance database inherited member");
        Check(Analyze("class C { void M() { UnityEngine.Localization.Settings.LocalizationSettings.Changed += () => {}; } }", "Consumer", unity, pack) is 1, "Event subscription");
        Check(Analyze("class C { void M(UnityEngine.Localization.Tables.StringTable table) { table.AddEntry(); } }", "Consumer", unity, pack) is 1, "Table mutation");
        Check(Analyze("class C { void M(UnityEngine.Localization.Locale locale) { locale.Identifier = \"vi\"; } }", "Consumer", unity, pack) is 1, "Locale mutation");
        Check(Analyze("class C { UnityEngine.Localization.LocalizedString field; void M() { RiseOn.Localization.LocalizationSdk.Text(); } }", "Consumer", unity, pack) is 0, "Type declarations and wrapped calls");
        Check(Analyze("class C { void M() { UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocale = null; } }", "RiseOn.Localization", unity, pack) is 0, "Exact pack assembly exemption");
        Check(Analyze("class C { void M() { UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocale = null; } }", "Game.Adapter", unity, pack) is 1, "No broad adapter exemption");
        Check(Analyze("class C { void M() { UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocale = null; } }", "Consumer", unity) is 0, "Assembly without runtime reference");
        Check(Analyze("#pragma warning disable ROLLOC001\nclass C { void M() { UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocale = null; } }", "Consumer", unity, pack) is 0, "Local pragma suppression");
        var input = "V|1\nN|Game.Localization|Consumer\nL|33333333333333333333333333333333|Vietnamese|vi|1|\nT|11111111111111111111111111111111|12|Shop/Buy|1|0|0|\nR|11111111111111111111111111111111|22222222222222222222222222222222|price|0|\nA|44444444444444444444444444444444|13|Logo|0\n";
        var first = Generate(input, "Consumer", pack); var second = Generate(input, "Consumer", pack);
        Check(first == second, "Stable generated bytes");
        Check(first.Contains("#if ODIN_INSPECTOR") && first.EndsWith("#endif", StringComparison.Ordinal), "Physical output gates every declaration");
        var absent = CSharpCompilation.Create("WithoutOdin", new[] { CSharpSyntaxTree.ParseText(RiseOnLocalizationGenerator.Generate(input)) }, framework, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Check(!absent.GetDiagnostics().Any(d => d.Severity is DiagnosticSeverity.Error), "Physical generated catalog compiles without Odin or any pack reference"); Check(first.Contains("class TextKeys") && first.Contains("class AssetKeys") && first.Contains("class Languages"), "Three separate generated roots");
        Check(first.Contains("ShopBuyArgs") && first.Contains("string price") && first.Contains("values.Add(\"price\", price)"), "Typed scalar args without reflection");
        Check(Generate(input, "Other", pack) is "", "Only target assembly gets declarations");
        Check(Generate(input.Replace("Shop/Buy", "class"), "Consumer", pack, true).Contains("ROLLOC002"), "Keyword rejected");
        Check(Generate(input + "T|55555555555555555555555555555555|14|Shop|0|0|0|\n", "Consumer", pack, true).Contains("ROLLOC002"), "Class/leaf collision rejected");
        Check(Generate(input.Replace("|price|", "|Write|"), "Consumer", pack, true).Contains("ROLLOC002"), "Argument cannot collide with its writer method");
        Check(Generate(input.Replace("|price|", "|ShopBuyArgs|"), "Consumer", pack, true).Contains("ROLLOC002"), "Argument cannot collide with its containing type");
        Check(Generate(input.Replace("Shop/Buy", "class"), "Consumer", pack, true).Contains("Apply catalog declarations:"), "Invalid declarations name the exact Apply button");
        Console.WriteLine("Localization generator/analyzer checks passed: " + passed);
    }
    private static MetadataReference Reference(string name, string source) {
        var compilation = CSharpCompilation.Create(name, new[] { CSharpSyntaxTree.ParseText(source) }, framework, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream(); var result = compilation.Emit(stream);
        if (!result.Success) throw new Exception(string.Join("\n", result.Diagnostics));
        return MetadataReference.CreateFromImage(stream.ToArray());
    }
    private static int Analyze(string source, string assembly, params MetadataReference[] refs) {
        var compilation = CSharpCompilation.Create(assembly, new[] { CSharpSyntaxTree.ParseText(source) }, framework.Concat(refs), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        return compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new LocalizationAnalyzer())).GetAnalyzerDiagnosticsAsync().GetAwaiter().GetResult().Count(d => d.Id is "ROLLOC001");
    }
    private static string Generate(string input, string assembly, MetadataReference pack, bool error = false) {
        var parse = new CSharpParseOptions(preprocessorSymbols: new[] { "ODIN_INSPECTOR" });
        var compilation = CSharpCompilation.Create(assembly, new[] { CSharpSyntaxTree.ParseText("class Consumer {}", parse) }, framework.Append(pack), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new[] { new RiseOnLocalizationGenerator() }, new[] { new Input(input) }, parse);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var updated, out var diagnostics);
        if (error) return string.Join("\n", diagnostics.Select(d => d.ToString()));
        var errors = updated.GetDiagnostics().Where(d => d.Severity is DiagnosticSeverity.Error).ToArray();
        if (errors.Length > 0) throw new Exception(string.Join("\n", errors.Select(e => e.ToString())));
        return string.Join("\n", driver.GetRunResult().GeneratedTrees.Select(t => t.ToString()));
    }
    private static void Check(bool value, string label) { if (!value) throw new Exception(label); passed++; }
    private sealed class Input : AdditionalText {
        private readonly string text;
        internal Input(string text) { this.text = text; }
        public override string Path => "Localization.RiseOnLocalizationGenerator.additionalfile";
        public override SourceText GetText(System.Threading.CancellationToken cancellationToken = default) { return SourceText.From(text); }
    }
}
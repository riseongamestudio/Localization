using System.IO;
using System.Text;
using RiseOn.Localization.Generator;
internal static class LocalizationEmit {
    private static void Main(string[] args) {
        var source = RiseOnLocalizationGenerator.Generate(File.ReadAllText(args[0])).Replace("\r\n", "\n").TrimEnd('\r','\n').Replace("\n", "\r\n");
        File.WriteAllText(args[1], source, new UTF8Encoding(true));
    }
}
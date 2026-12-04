using System.Collections.Immutable;
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace RiseOn.Localization.Generator {
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class LocalizationAnalyzer : DiagnosticAnalyzer {
        private static readonly DiagnosticDescriptor bypass = new("ROLLOC001", "Use the RiseOn localization boundary", "Use LocalizationSdk.Text / SelectLocaleAsync / Observe or a RiseOn localized component; direct Unity localization bypasses the pack contract ({0})", "RiseOn.Localization", DiagnosticSeverity.Warning, true);
        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(bypass);
        public override void Initialize(AnalysisContext context) {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterCompilationStartAction(start => {
                if (start.Compilation.AssemblyName is "RiseOn.Localization" or "RiseOn.Localization.Editor" or "RiseOn.Localization.Debug" or "RiseOn.Localization.Notifications" or "RiseOn.Localization.Tests" or "RiseOn.Localization.PlayTests") return;
                var sdk = start.Compilation.GetTypeByMetadataName("RiseOn.Localization.LocalizationSdk");
                if (sdk == null || !start.Compilation.SourceModule.ReferencedAssemblySymbols.Any(a => a.Name is "RiseOn.Localization")) return;
                var owned = new HashSet<string>(StringComparer.Ordinal) { "GameText", "GameAssets" };
                foreach (var input in start.Options.AdditionalFiles.Where(f => f.Path.EndsWith(".RiseOnLocalizationGenerator.additionalfile", StringComparison.Ordinal))) {
                    foreach (var row in (input.GetText()?.ToString() ?? "").Split('\n').Select(l => l.TrimEnd('\r').Split('|')).Where(r => r.Length is 3 && r[0] is "C" or "E")) {
                        if (row[1].Length > 0) owned.Add(row[1]);
                        if (row[2].Length > 0) {
                            if (row[0] is "C") owned.Add(row[2]);
                            else {
                                try { owned.Add(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(row[2]))); }
                                catch (FormatException) { }
                            }
                        }
                    }
                }
                start.RegisterOperationAction(action => {
                    ISymbol member = action.Operation switch {
                        IInvocationOperation call => call.TargetMethod,
                        IObjectCreationOperation create => create.Constructor,
                        IPropertyReferenceOperation property => property.Property,
                        IEventReferenceOperation evt => evt.Event,
                        _ => null
                    };
                    if (member == null) return;
                    var type = member.ContainingType;
                    if (type?.ContainingAssembly.Name is "Unity.Addressables" && type.ToDisplayString() is "UnityEngine.AddressableAssets.Addressables" && action.Operation is IInvocationOperation addressable && addressable.Arguments.Any(a => a.Value.ConstantValue.HasValue && a.Value.ConstantValue.Value is string value && owned.Contains(value) || a.Value.Type?.OriginalDefinition.ToDisplayString() is "RiseOn.Localization.AssetKey<T>")) {
                        action.ReportDiagnostic(Diagnostic.Create(bypass, action.Operation.Syntax.GetLocation(), member.ToDisplayString()));
                        return;
                    }
                    if (type?.ContainingAssembly.Name is not "Unity.Localization") return;
                    var name = type.OriginalDefinition.ToDisplayString();
                    var matches = name is "UnityEngine.Localization.Settings.LocalizationSettings" or "UnityEngine.Localization.LocalizedString" || Inherits(type, "UnityEngine.Localization.LocalizedAsset<TObject>") || Inherits(type, "UnityEngine.Localization.Settings.LocalizedDatabase<TTable, TEntry>") || name is "UnityEngine.Localization.Tables.StringTableEntry" && member.Name is "GetLocalizedString" || name.StartsWith("UnityEngine.Localization.Tables.") && (member.Name.StartsWith("Add") || member.Name.StartsWith("Remove") || member.Name.StartsWith("Set") || member.Name.StartsWith("Rename") || action.Operation is IPropertyReferenceOperation p && p.Parent is ISimpleAssignmentOperation) || name is "UnityEngine.Localization.Locale" && (member.Name.StartsWith("Set") || action.Operation is IPropertyReferenceOperation prop && prop.Parent is ISimpleAssignmentOperation);
                    if (matches) action.ReportDiagnostic(Diagnostic.Create(bypass, action.Operation.Syntax.GetLocation(), member.ToDisplayString()));
                }, OperationKind.Invocation, OperationKind.ObjectCreation, OperationKind.PropertyReference, OperationKind.EventReference);
            });
        }
        private static bool Inherits(INamedTypeSymbol type, string name) {
            for (var current = type; current != null; current = current.BaseType) if (current.OriginalDefinition.ToDisplayString() == name) return true;
            return false;
        }
    }
}
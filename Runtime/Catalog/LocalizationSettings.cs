using System;
using System.Collections.Generic;
using RiseOn.Bootstrap;
using UnityEngine;
using UnityEngine.Localization.Metadata;

namespace RiseOn.Localization {
    internal enum ArgumentKind { String, Integer, Decimal, Count }
    internal enum LocalizedAssetKind { Sprite, TmpFont, LegacyFont }
    [Serializable] internal sealed class ArgumentDefinition {
        [SerializeField] internal string id = Guid.NewGuid().ToString("N");
        [SerializeField] internal string name = "value";
        [SerializeField] internal ArgumentKind kind;
        [SerializeField] internal string sample = "Sample";
    }
    [Serializable] internal sealed class KeyDefinition {
        [SerializeField] internal string id = Guid.NewGuid().ToString("N");
        [SerializeField] internal long entry;
        [SerializeField] internal string path = "NewKey";
        [SerializeField] internal string context;
        [SerializeField] internal bool smart;
        [SerializeField] internal bool allowEmpty;
        [SerializeField] internal bool plain;
        [SerializeField] internal List<ArgumentDefinition> args = new();
    }
    [Serializable] internal sealed class LanguageDefinition {
        [SerializeField] internal string id = Guid.NewGuid().ToString("N");
        [SerializeField] internal string tag = "en";
        [SerializeField] internal string symbol = "English";
        [SerializeField] internal string nativeName = "English";
        [SerializeField] internal bool enabled = true;
    }
    [Serializable] internal sealed class AssetDefinition {
        [SerializeField] internal string id = Guid.NewGuid().ToString("N");
        [SerializeField] internal long entry;
        [SerializeField] internal string path = "NewAsset";
        [SerializeField] internal LocalizedAssetKind kind;
    }
    [Serializable] internal sealed class OwnedEntry {
        [SerializeField] internal string guid, group, address;
        [SerializeField] internal List<string> labels = new();
        [SerializeField] internal bool created;
    }
    [Serializable, Metadata(AllowedTypes = MetadataType.AllSharedTableEntries)]
    internal sealed class LocalizationKeyMetadata : IMetadata {
        [SerializeField] internal string identity;
        [SerializeField] internal string context;
        [SerializeField] internal string schema;
    }
    internal sealed class LocalizationSettings : ScriptableObject {
        internal const string ResourceName = "RiseOnLocalizationSettings";
        [SerializeField] internal string source = "en";
        [SerializeField] internal PresentationScripts presentationScripts;
        [SerializeField] internal List<PresentationFont> presentationFonts = new();
        [SerializeField] internal string appliedPresentation;
        [SerializeField] internal List<LanguageDefinition> languages = new() { new() };
        [SerializeField] internal List<KeyDefinition> keys = new();
        [SerializeField] internal List<AssetDefinition> assets = new();
        [SerializeField] internal string stringCollection, assetCollection, groupGuid;
        [SerializeField] internal string backendGuid, addressablesGuid;
        [SerializeField] internal string generatedNamespace = "Game.Localization";
        [SerializeField] internal string output = "Assets/RiseOn/Localization/Generated/Localization.RiseOnLocalizationGenerator.additionalfile";
        [SerializeField] internal string appliedSchema, appliedContent, appliedIntegration;
        [SerializeField] internal string appliedCode;
        [SerializeField] internal bool localFontOwnership;
        [SerializeField, HideInInspector] internal string appliedLocalOwners, previousLocalOwnerBuilder;
        [SerializeField] internal List<OwnedEntry> entries = new();
        internal static bool Exists => Resources.Load<LocalizationSettings>(ResourceName) != null;
        internal static LocalizationSettings Load() { return Resources.Load<LocalizationSettings>(ResourceName) ?? throw new InvalidOperationException("Create settings and use " + LocalizationApply.Label + " in Project Settings > RiseOn > Localization."); }

    }
}
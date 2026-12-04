using UnityEngine;

namespace RiseOn.Localization.Tests {
    internal sealed class LocalizationReferenceFixture : ScriptableObject {
        [SerializeField] internal string id;
        [SerializeField] internal TextKey text;
        [SerializeField] internal LocaleKey locale;
        [SerializeField] internal AssetKey<Sprite> sprite;
        [SerializeField] internal AssetKey<Texture2D> texture;
        [SerializeField] internal System.Collections.Generic.List<Payload> nested = new();
        [SerializeReference] internal Payload managed;
        [SerializeReference] internal Payload shared;
        [SerializeField] internal Unrelated.TextKey otherText;
        [SerializeField] internal Unrelated.LocaleKey otherLocale;
        [SerializeField] internal Unrelated.AssetKey<Sprite> otherAsset;
        [System.Serializable] internal sealed class Payload {
            [SerializeReference] internal Payload next;
            [SerializeField] internal TextKey text;
            [SerializeField] internal LocaleKey locale;
            [SerializeField] internal System.Collections.Generic.List<AssetKey<Sprite>> sprites = new();
            [SerializeField] internal AssetKey<Font> font;
            [SerializeField] internal AssetKey<TMPro.TMP_FontAsset> tmpFont;
        }
    }
}
namespace RiseOn.Localization.Tests.Unrelated {
    [System.Serializable] internal struct TextKey { [SerializeField] internal string id; }
    [System.Serializable] internal struct LocaleKey { [SerializeField] internal string id; }
    [System.Serializable] internal struct AssetKey<T> { [SerializeField] internal string id; }
}
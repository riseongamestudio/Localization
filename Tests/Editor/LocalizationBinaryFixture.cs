using UnityEngine;

namespace RiseOn.Localization.Tests {
    [PreferBinarySerialization]
    internal sealed class LocalizationBinaryFixture : ScriptableObject {
        [SerializeField] internal AssetKey<Sprite> sprite;
    }
}
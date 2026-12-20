using UnityEngine;

namespace RiseOn.Localization.LocalOwnership {
    // Exactly one direct asset reference per lazy Resources container. The index
    // uses string paths, never serialized holder/object references.
    internal sealed class LocalOwnerHolder : ScriptableObject {
        [SerializeField] internal string guid;
        [SerializeField] internal long localId;
        [SerializeField] internal UnityEngine.Object asset;
    }
}
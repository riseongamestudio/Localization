using TMPro;
using UnityEngine;

namespace RiseOn.Localization {
    internal static class TmpMaterials {
        internal static Material Derive(Material appearance, Material atlas) {
            var result = new Material(appearance);
            result.mainTexture = atlas.mainTexture;
            foreach (var property in new[] { ShaderUtilities.ID_TextureWidth, ShaderUtilities.ID_TextureHeight, ShaderUtilities.ID_GradientScale })
                if (result.HasProperty(property) && atlas.HasProperty(property)) result.SetFloat(property, atlas.GetFloat(property));
            return result;
        }
    }
}
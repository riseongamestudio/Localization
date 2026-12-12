using System;
using System.Collections;
using TMPro;
using UnityEngine;

namespace RiseOn.Localization.Tests {
    public sealed class LocalizationPlainPlayer : MonoBehaviour {
        private IEnumerator Start() {
            var canvas=new GameObject("Plain canvas",typeof(Canvas));canvas.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
            var owner=new GameObject("Text",typeof(RectTransform));owner.transform.SetParent(canvas.transform,false);
            var target=owner.AddComponent<TextMeshProUGUI>();target.text="Shop 123";target.ForceMeshUpdate(true,true);
            yield return null;
            if(target.textInfo.characterCount is not 8)throw new InvalidOperationException("Plain TMP failed without shaping native library");
            UnityEngine.Debug.Log("LOCALIZATION_PLAIN_PLAYER_PASS");Application.Quit(0);
        }
    }
}
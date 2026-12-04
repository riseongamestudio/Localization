using System;
using System.Threading;
using UnityEngine;
using UnityEngine.UI;

namespace RiseOn.Localization.Tests {
    public class LocalizationPlayerProbe : MonoBehaviour {
        protected virtual async void Start() {
            try {
                PlayerPrefs.DeleteKey(LocalizationSdk.PreferenceKey);
                LocalizationSdk.readPreferences = () => new[] { "en" };
                var before = GC.GetTotalMemory(true); var timer = System.Diagnostics.Stopwatch.StartNew();
                await LocalizationSdk.Initialize(CancellationToken.None);
                UnityEngine.Debug.Log("LOCALIZATION_PROBE_BOOT_MS " + timer.Elapsed.TotalMilliseconds);
                var canvas = new GameObject("Canvas", typeof(Canvas)).GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                var labelObject = new GameObject("TMP", typeof(RectTransform)); labelObject.transform.SetParent(canvas.transform, false);
                labelObject.SetActive(false);
                var text = labelObject.AddComponent<TMPro.TextMeshProUGUI>();
                var binding = labelObject.AddComponent<LocalizedTmpText>(); binding.target = text; binding.font = new AssetKey<TMPro.TMP_FontAsset>("55555555555555555555555555555555"); binding.Bind(new TextKey("11111111111111111111111111111111")); labelObject.SetActive(true);
                var imageObject = new GameObject("Image", typeof(RectTransform)); imageObject.transform.SetParent(canvas.transform, false);
                imageObject.SetActive(false);
                var image = imageObject.AddComponent<Image>();
                var sprite = imageObject.AddComponent<LocalizedImage>(); sprite.target = image; sprite.Bind(new AssetKey<Sprite>("66666666666666666666666666666666")); imageObject.SetActive(true);
                var late = 0; using var subscription = LocalizationSdk.Observe(_ => late++);
                for (var i = 0; i < 12; i++) {
                    timer.Restart();
                    var locale = (i % 3) switch { 0 => "44444444444444444444444444444444", 1 => "88888888888888888888888888888888", _ => "33333333333333333333333333333333" };
                    var result = await LocalizationSdk.SelectLocaleAsync(LocaleSelection.Explicit(new LocaleKey(locale)));
                    if (result.Outcome is not LocaleSelectionOutcome.Changed) throw new InvalidOperationException("Switch failed: " + result.Error);
                    if (string.IsNullOrEmpty(text.text) || text.font == null || text.font.material == null || image.sprite == null || image.sprite.texture == null) throw new InvalidOperationException("A live binding lost its font/sprite bundle dependency.");
                    UnityEngine.Debug.Log("LOCALIZATION_PROBE_SWITCH_MS " + timer.Elapsed.TotalMilliseconds);
                    labelObject.SetActive(false); imageObject.SetActive(false);
                    labelObject.SetActive(true); imageObject.SetActive(true);
                    if (text.font == null || image.sprite?.texture == null) throw new InvalidOperationException("Re-enable lost localized assets.");
                }
                if (late is not 13) throw new InvalidOperationException("Sticky state delivered the wrong number of versions: " + late);
                UnityEngine.Debug.Log("LOCALIZATION_PROBE_MEMORY_DELTA " + (GC.GetTotalMemory(true) - before));
                UnityEngine.Debug.Log("LOCALIZATION_PROBE_PASS " + LocalizationSdk.Snapshot.Locale);
                if (!Application.isEditor) Application.Quit(0);
            } catch (Exception error) { UnityEngine.Debug.LogException(error); UnityEngine.Debug.LogError("LOCALIZATION_PROBE_FAILED"); if (!Application.isEditor) Application.Quit(1); }
        }
    }
}
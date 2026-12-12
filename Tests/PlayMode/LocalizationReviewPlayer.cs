using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;

namespace RiseOn.Localization.Tests {
    // Reusable corpus runner for batch graphics, IL2CPP and the allocated Android device.
    public class LocalizationReviewPlayer : MonoBehaviour {
        [SerializeField] public TMP_FontAsset[] fonts;
        internal static readonly string[] Tags = { "ar", "ar-yeh", "ar-mixed", "th", "zh-Hans", "ja", "ko", "ar-astral", "th-astral" };
        internal static readonly string[] Families = { "notosansarabic", "notosansarabic", "notosansarabic", "notosansthai", "notosanssc", "notosansjp", "notosanskr", "notosansarabic", "notosansthai" };
        internal static readonly string[] Texts = {
            "السَّلَامُ عَلَيْكُمْ (123) Shop $4.99 لاعب واحد، 22 لاعبًا",
            "علي في دبي يشتري 123 Shop",
            "المتجر <uppercase>Shop</uppercase> 123 (Level 22)<br>السعر $4.99! 123 Shop: اللاعب 22، ABC 45.",
            "สวัสดีผู้เล่นเก้าอี้น้ำชาผู้เล่นระดับที่ 22 (123) Shop",
            "你好，世界！玩家 22 人。（商店）这是很长的句子，用于测试自动换行。",
            "こんにちは、世界！プレイヤー 22 人。（ショップ）長い文章の改行を確認します。Shop 123",
            "안녕하세요, 세계! 플레이어 22명. (상점) 긴 문장의 줄바꿈을 확인합니다. Shop 123",
            "بِسْمِ \U0001F600 \U0001F469\u200D\U0001F4BB Shop 123",
            "สวัสดี \U0001F600 \U0001F469\u200D\U0001F4BB ผู้เล่น 123"
        };
        [Serializable] internal sealed class Evidence {
            public string unity, platform, device, error;
            public double thaiPreparationMs, thaiPreparationMainThreadMs, thaiColdMs, thai1000Ms, arabic1000Ms, bidi1000Ms;
            public List<Row> rows = new();
        }
        [Serializable] internal sealed class Row { public string tag, logical, presented, visualLines; public int characters, lines, missing; }
        private IEnumerator Start() {
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            yield return null;
            var output = Application.persistentDataPath;
            var args = Environment.GetCommandLineArgs(); var location = Array.IndexOf(args, "-localizationEvidence");
            if (location >= 0 && location + 1 < args.Length) output = args[location + 1];
            var timer = Stopwatch.StartNew();
            var preparation = System.Threading.Tasks.Task.WhenAll(TextProcessing.Prepare("th"), FontData.Prepare("th"));
            while (!preparation.IsCompleted) yield return null;
            if (preparation.IsFaulted) throw preparation.Exception;
            var success = Run(fonts, output, timer.Elapsed.TotalMilliseconds);
            UnityEngine.Debug.Log(success ? "LOCALIZATION_CORPUS_PASS" : "LOCALIZATION_CORPUS_FAIL");
            if (!Application.isEditor) Application.Quit(success ? 0 : 1);
        }
        internal static bool Run(TMP_FontAsset[] assets, string output, double preparationMs = 0) {
            var evidence = new Evidence { unity = Application.unityVersion, platform = Application.platform.ToString(), device = SystemInfo.deviceModel, thaiPreparationMs = preparationMs, thaiPreparationMainThreadMs = TextProcessing.ThaiPreparationMainThreadMs };
            GameObject cameraObject = null, canvasObject = null; RenderTexture render = null;
            try {
                Directory.CreateDirectory(output);
                var timer = Stopwatch.StartNew();
                TextProcessing.Present(Texts[3], "th", out _, out _); evidence.thaiColdMs = timer.Elapsed.TotalMilliseconds;
                timer.Restart(); for (var index = 0; index < 1000; index++) TextProcessing.Present(Texts[3], "th", out _, out _); evidence.thai1000Ms = timer.Elapsed.TotalMilliseconds;
                using (var shaper = new HarfBuzz(FontData.Get(assets[0]).bytes)) {
                    timer.Restart(); for (var index = 0; index < 1000; index++) shaper.Shape("السَّلَامُ عَلَيْكُمْ", true); evidence.arabic1000Ms = timer.Elapsed.TotalMilliseconds;
                }
                cameraObject = new GameObject("Corpus camera", typeof(Camera)); var camera = cameraObject.GetComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.white; camera.orthographic = true; camera.orthographicSize = 250;
                camera.transform.position = new Vector3(0, 0, -10); camera.nearClipPlane = .1f; camera.farClipPlane = 100;
                render = new RenderTexture(600, 500, 24); camera.targetTexture = render;
                canvasObject = new GameObject("Corpus canvas", typeof(Canvas)); var canvas = canvasObject.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
                Capture(camera, render, Path.Combine(output, "before.png"));
                for (var sample = 0; sample < Tags.Length; sample++) {
                    var go = new GameObject("Corpus text", typeof(RectTransform)); go.transform.SetParent(canvas.transform, false);
                    var target = go.AddComponent<TextMeshProUGUI>(); target.font = assets[sample]; target.fontSize = 32; target.color = Color.black;
                    target.rectTransform.sizeDelta = new Vector2(280, 450); target.margin = Vector4.zero;
                    Material preset = null;
                    if (Tags[sample] is "ar-mixed") {
                        preset = new Material(target.fontSharedMaterial); preset.SetFloat("_OutlineWidth", .25f); preset.EnableKeyword("OUTLINE_ON"); preset.SetColor("_FaceColor", Color.red);
                        target.fontSharedMaterial = preset; target.color = Color.white;
                    }
                    var tag = Tags[sample].StartsWith("ar", StringComparison.Ordinal) ? "ar" : Tags[sample] is "th-astral" ? "th" : Tags[sample];
                    var logical = TextProcessing.Present(Texts[sample], tag, out var rtl, out _);
                    target.alignment = rtl ? TextAlignmentOptions.TopRight : TextAlignmentOptions.TopLeft;
                    var shaping = rtl || tag is "th" ? new ShapedTmp(target) : null;
                    try {
                    if (shaping != null) shaping.SetText(logical, rtl); else TmpBidi.SetText(target, logical, false);
                    Canvas.ForceUpdateCanvases(); target.ForceMeshUpdate(true, true); camera.Render();
                    if (preset != null && (target.fontSharedMaterial.GetFloat("_OutlineWidth") is not .25f || target.fontSharedMaterial.GetColor("_FaceColor") != Color.red || !target.fontSharedMaterial.IsKeywordEnabled("OUTLINE_ON"))) throw new InvalidOperationException("Shaping changed the material preset.");
                    var info = target.textInfo;
                    var row = new Row { tag = Tags[sample], logical = Texts[sample], presented = logical, characters = info.characterCount, lines = info.lineCount };
                    evidence.rows.Add(row);
                    row.missing = Enumerable.Range(0, info.characterCount).Count(index => info.characterInfo[index].isVisible && (info.characterInfo[index].textElement == null || info.characterInfo[index].textElement.glyphIndex is 0));
                    row.visualLines = string.Join("\n", Enumerable.Range(0, info.characterCount).Select(index => info.characterInfo[index]).Where(character => character.isVisible).GroupBy(character => character.lineNumber).OrderBy(line => line.Key).Select(line => string.Concat(line.OrderBy(character => character.origin).GroupBy(character => shaping?.SourceIndex(character) ?? character.index).Select(group => group.First()).Select(character => char.ConvertFromUtf32((int)(character.textElement?.unicode ?? (uint)char.ConvertToUtf32(logical, shaping?.SourceIndex(character) ?? character.index)))))));
                    Capture(camera, render, Path.Combine(output, "tmp-" + Tags[sample] + ".png"));
                    if (row.missing > 0 || row.characters is 0) throw new InvalidOperationException("Missing glyphs or empty mesh: " + row.tag + " / " + row.missing);
                    if (sample is 0) {
                        timer.Restart(); for (var index = 0; index < 1000; index++) { target.ForceMeshUpdate(true, true); }
                        evidence.bidi1000Ms = timer.Elapsed.TotalMilliseconds;
                    }
                    go.SetActive(false);
                    } finally { shaping?.Dispose(); if (preset != null) DestroyImmediate(preset); }
                }
            } catch (Exception error) { evidence.error = error.ToString(); UnityEngine.Debug.LogException(error); }
            finally {
                if (canvasObject != null) DestroyImmediate(canvasObject); if (cameraObject != null) DestroyImmediate(cameraObject); if (render != null) DestroyImmediate(render);
                File.WriteAllText(Path.Combine(output, "corpus-" + Application.platform + ".json"), JsonUtility.ToJson(evidence, true), new System.Text.UTF8Encoding(false));
            }
            return evidence.error == null;
        }
        private static void Capture(Camera camera, RenderTexture render, string path) {
            camera.Render(); var previous = RenderTexture.active; RenderTexture.active = render;
            var pixels = new Texture2D(render.width, render.height, TextureFormat.RGB24, false);
            try { pixels.ReadPixels(new Rect(0, 0, render.width, render.height), 0, 0); pixels.Apply(); File.WriteAllBytes(path, pixels.EncodeToPNG()); }
            finally { RenderTexture.active = previous; DestroyImmediate(pixels); }
        }
    }
}
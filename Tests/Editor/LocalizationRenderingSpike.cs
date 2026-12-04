using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Localization.Tests {
    internal static class LocalizationRenderingSpike {
        [Serializable] private sealed class Row { public string locale, logicalText, font, error; public uint[] glyphs; public int characters, sprites, missingGlyphs; public bool rightToLeft; }
        [Serializable] private sealed class Output { public string unity, tmp; public List<Row> rows = new(); }
        internal static void Run() {
            var output = new Output { unity = Application.unityVersion, tmp = typeof(TMPro.TMP_Text).Assembly.GetName().Version.ToString() };
            var corpus = new[] {
                ("ar", "notosansarabic", "السَّلَامُ عَلَيْكُمْ (123) Shop $4.99\nلاعب واحد، 22 لاعبًا"),
                ("he", "notosanshebrew", "שָׁלוֹם (123) Shop $4.99\nשני שחקנים"),
                ("th", "notosansthai", "สวัสดี ผู้เล่น เก้าอี้ น้ำ\nผู้เล่น 22 คน (123)"),
                ("hi", "notosansdevanagari", "नमस्ते खिलाड़ी क्ष त्र ज्ञ श्र कि क्रिया\n22 खिलाड़ी (123)"),
                ("zh-Hans", "notosanssc", "你好，世界！玩家 22 人。（商店）")
            };
            Directory.CreateDirectory("Assets/LocalizationSpike");
            foreach (var (tag, family, text) in corpus) {
                var row = new Row { locale = tag, font = family, logicalText = text, rightToLeft = tag is "ar" or "he" }; output.rows.Add(row);
                GameObject gameObject = null, canvas = null;
                try {
                    var path = "Assets/LocalizationSpike/" + family + ".ttf";
                    File.Copy(Path.Combine(LocalizationAcceptance.Fonts, family + ".ttf"), path, true); AssetDatabase.ImportAsset(path);
                    var source = AssetDatabase.LoadAssetAtPath<Font>(path); var font = TMPro.TMP_FontAsset.CreateFontAsset(source);
                    canvas = new GameObject("Spike canvas", typeof(Canvas)); canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                    gameObject = new GameObject("TMP spike", typeof(RectTransform));
                    gameObject.transform.SetParent(canvas.transform, false);
                    var target = gameObject.AddComponent<TMPro.TextMeshProUGUI>(); target.font = font; target.fontSize = 30; target.rectTransform.sizeDelta = new Vector2(320, 600); target.isRightToLeftText = row.rightToLeft; target.text = text; target.ForceMeshUpdate(true, true);
                    var info = target.textInfo;
                    if (info.characterCount is 0) throw new InvalidOperationException("TMP produced no character mesh; this spike is inconclusive.");
                    row.characters = info.characterCount; row.sprites = info.spriteCount;
                    row.glyphs = Enumerable.Range(0, info.characterCount).Select(i => info.characterInfo[i].textElement?.glyphIndex ?? 0).ToArray();
                    row.missingGlyphs = row.glyphs.Count(g => g is 0);
                    var fontPath = "Assets/LocalizationSpike/" + family + ".asset";
                    if (AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>(fontPath) != null) AssetDatabase.DeleteAsset(fontPath);
                    AssetDatabase.CreateAsset(font, fontPath);
                    if (font.material != null && !AssetDatabase.Contains(font.material)) AssetDatabase.AddObjectToAsset(font.material, font);
                    foreach (var texture in font.atlasTextures) if (texture != null && !AssetDatabase.Contains(texture)) AssetDatabase.AddObjectToAsset(texture, font);
                    EditorUtility.SetDirty(font);
                } catch (Exception error) { row.error = error.ToString(); }
                finally { if (canvas != null) UnityEngine.Object.DestroyImmediate(canvas); else if (gameObject != null) UnityEngine.Object.DestroyImmediate(gameObject); }
            }
            AssetDatabase.SaveAssets();
            File.WriteAllText(Path.Combine(LocalizationAcceptance.Evidence, "tmp-shaping-spike.json"), JsonUtility.ToJson(output, true));
            UnityEngine.Debug.Log("LOCALIZATION_RENDERING_SPIKE " + output.rows.Count);
        }
        internal static void DrawSettings() {
            var window = ScriptableObject.CreateInstance<LocalizationSettingsProbeWindow>();
            window.position = new Rect(0,0,340,900); window.Show();
            window.Repaint();
            EditorApplication.delayCall += () => { window.Repaint(); UnityEngine.Debug.Log("LOCALIZATION_SETTINGS_DRAW_REQUESTED width=340"); window.Close(); };
        }
    }
    internal sealed class LocalizationSettingsProbeWindow : EditorWindow {
        private readonly Editor.LocalizationSettingsProvider provider = new();
        private void OnGUI() { provider.OnGUI(""); UnityEngine.Debug.Log("LOCALIZATION_SETTINGS_ON_GUI " + position.width); }
    }
}
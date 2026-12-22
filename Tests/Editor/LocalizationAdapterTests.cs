using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Localization.Tests {
    internal sealed class LocalizationAdapterTests {
        [TestCase("Shop<br>123")]
        [TestCase("<uppercase>Shop</uppercase> 123")]
        [TestCase("<lowercase>SHOP</lowercase> <smallcaps>Shop</smallcaps>")]
        [TestCase("<b>Shop</b> <i>Buy</i> <u>123</u> <s>456</s>")]
        [TestCase("<color=red>Shop</color> <alpha=#80>123<alpha=#FF>")]
        [TestCase("<size=140%>Shop</size> <sub>123</sub> <sup>456</sup>")]
        [TestCase("<link=shop>Shop 123</link> <mark=#FFFF0080>Buy</mark>")]
        [TestCase("<align=right>Shop 123</align><br><indent=10>Buy 456</indent>")]
        [TestCase("<cspace=4>Shop</cspace> <mspace=20>123</mspace>")]
        [TestCase("<nobr>Shop 123</nobr><br><noparse>Buy <b>now</noparse>")]
        [TestCase("<voffset=4>Shop</voffset><space=10>123")]
        [TestCase("<margin=8><line-height=120%>Shop<br>123</line-height></margin>")]
        [TestCase("<width=100><pos=8>Shop<br><line-indent=5>123</line-indent></width>")]
        [TestCase("<allcaps>Shop</allcaps><page>Buy 123")]
        [TestCase("Shop 123 Buy 456 Coins and many more words to wrap")]
        public void LatinAdapterIsNativeTmpIdentity(string message) {
            var canvas = new GameObject("Identity canvas", typeof(Canvas)); canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var owner = new GameObject("Identity", typeof(RectTransform)); owner.transform.SetParent(canvas.transform, false);
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/LocalizationReview/notosansarabic.asset");
            Assert.That(font, Is.Not.Null, "Stage the shipped corpus font first");
            var material = new Material(font.material); material.SetFloat("_OutlineWidth", .25f); material.SetColor("_FaceColor", Color.red);
            try {
                var target = owner.AddComponent<TextMeshProUGUI>(); target.font = font; target.fontSharedMaterial = material;
                target.fontSize = 32; target.rectTransform.sizeDelta = new Vector2(150, 100);
                foreach (var mode in new[] { TextOverflowModes.Overflow, TextOverflowModes.Ellipsis, TextOverflowModes.Truncate, TextOverflowModes.Page, TextOverflowModes.Masking, TextOverflowModes.ScrollRect }) {
                    foreach (var autosize in new[] { false, true }) {
                        target.overflowMode = mode; target.enableAutoSizing = autosize; target.maxVisibleCharacters = 30;
                        target.text = message; target.ForceMeshUpdate(true, true);
                        Assert.That(target.textInfo.characterCount, Is.GreaterThan(0));
                        var expected = Snapshot(target);
                        using (var adapter = new ShapedTmp(target)) {
                            adapter.SetText(message, true); target.ForceMeshUpdate(true, true);
                            Assert.That(Snapshot(target), Is.EqualTo(expected), message + " / " + mode + " / auto=" + autosize);
                            Assert.That(target.fontSharedMaterial, Is.SameAs(material));
                        }
                    }
                }
            } finally { UnityEngine.Object.DestroyImmediate(canvas); UnityEngine.Object.DestroyImmediate(material); }
            static string Snapshot(TMP_Text target) {
                var info = target.textInfo; var result = new System.Text.StringBuilder();
                result.Append(target.preferredWidth.ToString("R")).Append('|').Append(target.preferredHeight.ToString("R"));
                result.Append('|').Append(info.characterCount).Append('|').Append(info.lineCount).Append('|').Append(info.wordCount).Append('|').Append(info.linkCount);
                foreach (var c in info.characterInfo.Take(info.characterCount)) result.Append('|').Append(c.character).Append(':').Append(c.index).Append(':').Append(c.stringLength).Append(':').Append(c.lineNumber).Append(':').Append(ObjectIdentity(c.fontAsset)).Append(':').Append(c.textElement.glyphIndex);
                foreach (var link in info.linkInfo.Take(info.linkCount)) result.Append('|').Append(link.GetLinkID()).Append(':').Append(link.GetLinkText());
                foreach (var mesh in info.meshInfo.Take(info.materialCount)) for (var i=0;i<mesh.vertexCount;i++) result.Append('|').Append(mesh.vertices[i].ToString("R")).Append(':').Append(mesh.colors32[i]);
                foreach (var mat in target.fontSharedMaterials) result.Append('|').Append(ObjectIdentity(mat)).Append(':').Append(mat.GetFloat("_OutlineWidth")).Append(':').Append(mat.GetColor("_FaceColor"));
                return result.ToString();
            }
            static string ObjectIdentity(UnityEngine.Object value) {
                return value.GetEntityId().ToString();
            }
        }
        [Test] public void UnsupportedShapedMeshesFailAtMessageValidation() {
            var key = new KeyDefinition { path = "UI/Rich" };
            foreach (var tag in new[] { "font", "material", "style", "gradient", "sprite", "link", "u", "s", "strikethrough", "mark", "unknown" }) {
                var value = tag is "sprite" ? "<sprite=0>بسم" : "<" + tag + ">بسم</" + tag + ">";
                Assert.DoesNotThrow(() => MessageValidation.Validate(key, value.Replace("بسم", "Shop"), "en", false));
                // The content decides, not only the locale: an English row may quote Arabic.
                foreach (var locale in new[] { "en", "ar", "he", "fa", "ur", "th" })
                    Assert.That(Assert.Throws<FormatException>(() => MessageValidation.Validate(key, value, locale, false)).Message, Does.Contain("<" + tag + ">"));
            }
        }
        [Test] public void ShapedComponentStyleFailsBeforeApplyAndRevealAtRuntime() {
            var settings = Editor.LocalizationAuthoring.Find();
            var canvas = new GameObject("Reveal validation", typeof(Canvas)); canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var owner = new GameObject("Label", typeof(RectTransform)); owner.transform.SetParent(canvas.transform, false); owner.SetActive(false);
            const string path = "Assets/LocalizationRevealValidation.prefab";
            try {
                var target = owner.AddComponent<TextMeshProUGUI>(); target.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/LocalizationReview/notosansarabic.asset"); target.fontStyle = FontStyles.Underline;
                var binding = owner.AddComponent<LocalizedTmpText>(); binding.target = target; binding.key = new TextKey(LocalizationAcceptance.Hello);
                _ = Editor.LocalizationValidation.BindingErrors(true).ToArray();
                UnityEditor.PrefabUtility.SaveAsPrefabAsset(canvas, path);
                Assert.That(Editor.LocalizationValidation.BindingErrors(true).Any(e => e.Contains(path) && e.Contains("decoration meshes")), Is.True);
                Assert.That(Assert.Throws<InvalidOperationException>(() => Editor.LocalizationAuthoring.Apply(settings)).Message, Does.Contain("decoration meshes"));
                target.fontStyle = FontStyles.Normal; target.maxVisibleCharacters = 3;
                using (var adapter = new ShapedTmp(target)) Assert.That(Assert.Throws<InvalidOperationException>(() => adapter.SetText("بسم", true)).Message, Does.Contain("reveal limits"));
            } finally { AssetDatabase.DeleteAsset(path); UnityEngine.Object.DestroyImmediate(canvas); }
        }
        [Test] public void ParsedTagsFallbackAndMaterialSurviveShaping() {
            var primary = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/LocalizationReview/notosanssc.asset");
            var arabic = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/LocalizationReview/notosansarabic.asset");
            Assert.That(primary, Is.Not.Null); Assert.That(arabic, Is.Not.Null);
            var previous = primary.fallbackFontAssetTable.ToList();
            var canvas = new GameObject("Semantic canvas", typeof(Canvas)); canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var owner = new GameObject("Semantic", typeof(RectTransform)); owner.transform.SetParent(canvas.transform, false); var material = new Material(primary.material);
            material.SetFloat("_OutlineWidth", .25f); material.SetColor("_FaceColor", Color.red);
            var unused = UnityEngine.Object.Instantiate(primary); unused.name = "Unused static localization font";
            var creation = unused.creationSettings; creation.sourceFontFileGUID = ""; unused.creationSettings = creation;
            unused.atlasPopulationMode = AtlasPopulationMode.Static;
            const string unusedPath = "Assets/LocalizationUnusedStatic.asset";
            AssetDatabase.CreateAsset(unused, unusedPath);
            try {
                var target=owner.AddComponent<TextMeshProUGUI>();target.font=primary;target.fontSharedMaterial=material;target.fontSize=32;target.rectTransform.sizeDelta=new Vector2(600,200);
                owner.SetActive(false);
                var binding = owner.AddComponent<LocalizedTmpText>(); binding.enabled = false; binding.target = target;
                owner.SetActive(true);
                primary.fallbackFontAssetTable.Insert(0, arabic); Editor.LocalizationFontData.Prepare();
                Assert.That(FontData.registered.ContainsKey(primary), Is.True);
                Assert.That(FontData.registered.ContainsKey(arabic), Is.True, "Reachable Arabic fallback remains required");
                Assert.That(FontData.registered.ContainsKey(unused), Is.False, "Unrelated static assets are not preparation roots");
                target.font = unused;
                Editor.LocalizationFontData.Prepare();
                Assert.That(FontData.registered[unused].payloadIndex, Is.EqualTo(-1), "A static root without shaped glyphs needs no source font");
                Assert.That(Assert.Throws<InvalidOperationException>(() => Editor.LocalizationFontData.SourceBytes(unused)).Message, Does.Contain(unused.name));
                target.font = primary; Editor.LocalizationFontData.Prepare();
                using (var adapter=new ShapedTmp(target)) {
                    foreach (var word in new[] { "سلام", "سِلام" }) {
                    adapter.SetText(word, true); target.ForceMeshUpdate(true, true);
                    var plain = target.textInfo.characterInfo.Take(target.textInfo.characterCount).ToArray();
                    using (var oracle = new HarfBuzz(FontData.Get(arabic).bytes))
                        Assert.That(plain.Select(c => c.textElement.glyphIndex).OrderBy(id => id), Is.EqualTo(oracle.Shape(word, true).Select(g => g.id).OrderBy(id => id)));
                    foreach (var formatted in new[] { word[0] + "<color=red>" + word[1] + "</color>" + word.Substring(2), word[0] + "<alpha=#80>" + word[1] + "<alpha=#FF>" + word.Substring(2) }) {
                        adapter.SetText(formatted, true); target.ForceMeshUpdate(true, true);
                        for (var rebuild = 0; rebuild < 2; rebuild++) {
                            var colored = target.textInfo.characterInfo.Take(target.textInfo.characterCount).ToArray();
                            Assert.That(colored.Length, Is.EqualTo(plain.Length));
                            for (var index = 0; index < colored.Length; index++) {
                                var actual = colored[index]; var expected = plain[index];
                                Assert.That(actual.textElement.glyphIndex, Is.EqualTo(expected.textElement.glyphIndex), "Non-shaping tags must preserve whole-word joining");
                                Assert.That(Vector3.Distance(actual.bottomLeft, expected.bottomLeft), Is.LessThan(.01f));
                                Assert.That(Vector3.Distance(actual.topRight, expected.topRight), Is.LessThan(.01f));
                                Assert.That(actual.index, Is.EqualTo(formatted.IndexOf(word[index])));
                                var sourceEnd = index + 1 < word.Length ? formatted.IndexOf(word[index + 1]) : formatted.Length;
                                Assert.That(actual.stringLength, Is.GreaterThan(0).And.LessThanOrEqualTo(sourceEnd - actual.index));
                                var color = formatted.Contains("color") && index is 1 ? (Color32)Color.red : (Color32)Color.white;
                                if (formatted.Contains("alpha") && index is 1) color.a = 128;
                                Assert.That(actual.color, Is.EqualTo(color));
                                var vertices = target.textInfo.meshInfo[actual.materialReferenceIndex].colors32;
                                for (var vertex = 0; vertex < 4; vertex++) Assert.That(vertices[actual.vertexIndex + vertex], Is.EqualTo(color));
                            }
                            Canvas.ForceUpdateCanvases(); target.ForceMeshUpdate(true, false);
                        }
                        Assert.That(target.text, Is.EqualTo(formatted));
                    }
                    }
                    var controlOwner = new GameObject("Native color oracle", typeof(RectTransform)); controlOwner.transform.SetParent(canvas.transform, false);
                    var control = controlOwner.AddComponent<TextMeshProUGUI>(); control.font = primary;
                    control.fontSize = target.fontSize; control.rectTransform.sizeDelta = target.rectTransform.sizeDelta;
                    var gradient = ScriptableObject.CreateInstance<TMP_ColorGradient>();
                    try {
                        foreach (var message in new[] {
                            "سلام Shop 123",
                            "س<color=red>ِ</color>لام Shop 123",
                            "س<alpha=#80>ِ<alpha=#FF>لام Shop 123",
                            "<alpha=#80>س<color=red>ِ<color=blue>ل</color>ا</color>م Shop 123",
                            "س<#FF000080>ِ</color>لام Shop 123"
                        }) {
                            target.color = new Color(0, 0, 0, .05f); target.enableVertexGradient = false; target.overrideColorTags = false;
                            adapter.SetText(message, true);
                            control.text = message;
                            for (var appearance = 0; appearance < 7; appearance++) {
                                if (appearance is 0) target.color = Color.green;
                                else if (appearance is 1) target.alpha = .25f;
                                else target.color = new Color(.75f, .5f, .25f, .8f);
                                target.enableVertexGradient = appearance >= 2;
                                target.colorGradient = new VertexGradient(Color.red, Color.green, Color.blue, new Color(1, 1, 0, .5f));
                                gradient.topLeft = Color.cyan; gradient.topRight = Color.magenta;
                                gradient.bottomLeft = new Color(.5f, 1, .5f, .5f); gradient.bottomRight = Color.yellow;
                                target.colorGradientPreset = appearance >= 3 ? gradient : null;
                                if (appearance is 4) gradient.topLeft = Color.white;
                                target.overrideColorTags = appearance is 5;
                                if (appearance is 6) { target.enableVertexGradient = false; target.colorGradientPreset = null; }
                                control.color = target.color; control.enableVertexGradient = target.enableVertexGradient;
                                control.colorGradient = target.colorGradient; control.colorGradientPreset = target.colorGradientPreset;
                                control.overrideColorTags = target.overrideColorTags;
                                control.ForceMeshUpdate(true, true);
                                Canvas.ForceUpdateCanvases(); target.ForceMeshUpdate(true, appearance is 0);
                                var visible = target.textInfo.characterInfo.Take(target.textInfo.characterCount).Where(c => c.isVisible).ToArray();
                                Assert.That(visible, Is.Not.Empty);
                                foreach (var actual in visible) {
                                    var expected = control.textInfo.characterInfo.Take(control.textInfo.characterCount).First(c => c.index == actual.index);
                                    Assert.That(actual.color, Is.EqualTo(expected.color), message + " / state " + appearance + " / source " + actual.index);
                                    var expectedColors = new[] { expected.vertex_BL.color, expected.vertex_TL.color, expected.vertex_TR.color, expected.vertex_BR.color };
                                    var actualColors = new[] { actual.vertex_BL.color, actual.vertex_TL.color, actual.vertex_TR.color, actual.vertex_BR.color };
                                    Assert.That(actualColors, Is.EqualTo(expectedColors), "Live native TMP four-vertex decoration");
                                    var mesh = target.textInfo.meshInfo[actual.materialReferenceIndex].colors32;
                                    for (var vertex = 0; vertex < 4; vertex++) Assert.That(mesh[actual.vertexIndex + vertex], Is.EqualTo(expectedColors[vertex]));
                                    if (message is "سلام Shop 123" && appearance < 2) {
                                        var absolute = (Color32)Color.green; if (appearance is 1) absolute.a = 64;
                                        Assert.That(actualColors, Is.All.EqualTo(absolute), "Review 9 absolute tint/alpha oracle");
                                    }
                                }
                            }
                        }
                    } finally {
                        target.color = Color.white; target.enableVertexGradient = false; target.colorGradientPreset = null; target.overrideColorTags = false;
                        UnityEngine.Object.DestroyImmediate(gradient); UnityEngine.Object.DestroyImmediate(controlOwner);
                    }
                    foreach (var message in new[] { "بسم Shop<br>123", "بسم <uppercase>Shop</uppercase> 123", "بسم <b>Shop</b> 新文 123" }) {
                        adapter.SetText(message,true);target.ForceMeshUpdate(true,true);
                        Canvas.ForceUpdateCanvases(); target.ForceMeshUpdate(true, false);
                        Assert.That(target.text, Is.EqualTo(message), "TMP source must remain logical");
                        var chars=target.textInfo.characterInfo.Take(target.textInfo.characterCount).ToArray();
                        CollectionAssert.DoesNotContain(chars.Select(c=>c.character).ToArray(), '<');
                        Assert.That(target.textInfo.lineCount, Is.EqualTo(message.Contains("<br>") ? 2 : 1));
                        if(message.Contains("uppercase")) Assert.That(new string(chars.Select(c=>c.character).ToArray()), Does.Contain("SHOP"));
                        Assert.That(target.fontSharedMaterial.GetFloat("_OutlineWidth"),Is.EqualTo(.25f));
                        Assert.That(target.fontSharedMaterial.GetColor("_FaceColor"),Is.EqualTo(Color.red));
                    }
                }
                Assert.That(target.font,Is.SameAs(primary));Assert.That(target.fontSharedMaterial,Is.SameAs(material));
            } finally {
                primary.fallbackFontAssetTable=previous;
                unused.atlasTextures = Array.Empty<Texture2D>(); unused.material = null; AssetDatabase.DeleteAsset(unusedPath);
                UnityEngine.Object.DestroyImmediate(canvas);UnityEngine.Object.DestroyImmediate(material);
            }
        }
        [Test] public void EveryCldr49LocaleMatchesItsOwnIntegerSamplesAndCategoryList() {
            var path=AssetDatabase.GetAllAssetPaths().First(p=>p.EndsWith("/Runtime/Formatting/CldrProvider.cs",StringComparison.Ordinal));
            var root=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path),"../.."));
            var rows=(JObject)JObject.Parse(File.ReadAllText(Path.Combine(root,"Documentation~/cldr49-cardinals.json")))["supplemental"]["plurals-type-cardinal"];
            Assert.That(rows.Count,Is.EqualTo(225));var samples=0;
            foreach(var locale in rows.Properties()) {
                var rules=(JObject)locale.Value;
                var categories=rules.Properties().Select(p=>p.Name.Replace("pluralRule-count-","")).ToArray();
                Assert.That(CldrProvider.Categories(locale.Name),Is.EqualTo(categories),locale.Name);
                foreach(var rule in rules.Properties()) {
                    var text=(string)rule.Value;var start=text.IndexOf("@integer",StringComparison.Ordinal);if(start<0)continue;
                    var integer=text.Substring(start+8).Split('@')[0];
                    foreach(var token in integer.Split(',')) {
                        var value=token.Trim();if(value.Length is 0 || value is "…")continue;
                        var limits=value.Split('~');var first=Number(limits[0]);var last=Number(limits[limits.Length-1]);
                        for(var n=first;n<=last;n++) { Assert.That(CldrProvider.Category(locale.Name,n),Is.EqualTo(rule.Name.Replace("pluralRule-count-","")),locale.Name+" / "+n);samples++; }
                    }
                }
            }
            UnityEngine.Debug.Log("CLDR49_INTEGER_SAMPLES "+samples);
            static decimal Number(string value) { var parts=value.Split('c','e');return decimal.Parse(parts[0],System.Globalization.CultureInfo.InvariantCulture)*(parts.Length is 1?1:(decimal)Math.Pow(10,int.Parse(parts[1]))); }
        }
    }
}
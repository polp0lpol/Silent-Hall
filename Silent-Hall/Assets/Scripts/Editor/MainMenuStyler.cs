using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace SilentHall.EditorTools
{
    /// <summary>
    /// Dresses the MainMenu scene as the start of the investigation: a darkened still of the manor (one texture, no 3D
    /// scene), the SILENT HALL title in old-paper colour and entries with warm hover / keyboard / pressed looks.
    /// Object names and the existing OnClick wiring stay as they are, so the menu keeps working with the same tests.
    /// <para>Background from a raw render (e.g. <c>BatchTasks.RenderScene -shArgs "8,g1.6,21|175,-9|menu_raw" -shW 1920 -shH 1080</c>):
    /// <c>-executeMethod SilentHall.EditorTools.MainMenuStyler.BakeBackground -shArgs raw.jpg</c>;
    /// scene: <c>MainMenuStyler.Apply</c>; previews: <c>MainMenuStyler.Preview -shOut dir</c>.</para>
    /// </summary>
    public static class MainMenuStyler
    {
        const string ScenePath = "Assets/Scenes/MainMenu.unity";
        const string UiDir = "Assets/Textures/UI";
        const string BackgroundPath = UiDir + "/MainMenuBackground.jpg";
        const string GlowPath = UiDir + "/MenuGlow.png";

        static readonly Color Paper = new Color32(233, 221, 194, 255);
        static readonly Color PaperDim = new Color32(190, 176, 150, 220);
        static readonly Color Ember = new Color32(255, 186, 104, 255);
        static readonly Color Warm = new Color(1f, 0.73f, 0.42f);

        // ---------------------------------------------------------------- background still

        public static void BakeBackground() => Guard(() =>
        {
            string raw = BatchTasks.Arg("-shArgs");
            var src = new Texture2D(2, 2);
            src.LoadImage(File.ReadAllBytes(raw));
            int w = src.width, h = src.height;
            var px = src.GetPixels();
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = x / (w - 1f), v = y / (h - 1f);
                var c = px[y * w + x];
                float luma = c.r * 0.299f + c.g * 0.587f + c.b * 0.114f;
                c = Color.Lerp(new Color(luma, luma, luma), c, 0.72f);          // a little less saturated
                c *= new Color(1f, 0.95f, 0.86f);                               // old photograph warmth
                c *= 1.12f;                                                      // the raw render is already a night frame
                float left = Mathf.Lerp(0.38f, 1f, Mathf.SmoothStep(0.04f, 0.6f, u)); // reading side for the title
                float bottom = Mathf.Lerp(0.6f, 1f, Mathf.SmoothStep(0f, 0.3f, v));
                float d = new Vector2((u - 0.62f) * 1.2f, v - 0.5f).magnitude / 0.85f;
                float vignette = 1f - 0.45f * Mathf.SmoothStep(0.4f, 1.1f, d);
                c *= left * bottom * vignette;
                c.a = 1f;
                px[y * w + x] = c;
            }
            var dst = new Texture2D(w, h, TextureFormat.RGB24, false);
            dst.SetPixels(px);
            dst.Apply();
            Directory.CreateDirectory(UiDir);
            File.WriteAllBytes(BackgroundPath, dst.EncodeToJPG(92));
            AssetDatabase.ImportAsset(BackgroundPath, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(BackgroundPath);
            imp.textureType = TextureImporterType.Default;
            imp.mipmapEnabled = false;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.npotScale = TextureImporterNPOTScale.None;
            imp.maxTextureSize = 2048;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.SaveAndReimport();
            return $"background {w}x{h} -> {BackgroundPath}";
        });

        static Sprite GlowSprite()
        {
            if (!File.Exists(GlowPath))
            {
                const int w = 256, h = 64;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = x / (w - 1f), v = y / (h - 1f);
                    float a = Mathf.Pow(1f - u, 1.7f) * Mathf.Pow(Mathf.Sin(Mathf.PI * v), 0.9f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
                tex.Apply();
                Directory.CreateDirectory(UiDir);
                File.WriteAllBytes(GlowPath, tex.EncodeToPNG());
                AssetDatabase.ImportAsset(GlowPath, ImportAssetOptions.ForceUpdate);
                var imp = (TextureImporter)AssetImporter.GetAtPath(GlowPath);
                imp.textureType = TextureImporterType.Sprite;
                imp.mipmapEnabled = false;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.alphaIsTransparency = true;
                imp.textureCompression = TextureImporterCompression.Uncompressed;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(GlowPath);
        }

        // ---------------------------------------------------------------- scene

        public static void Apply() => Guard(() =>
        {
            var scene = EditorSceneManager.OpenScene(ScenePath);
            var log = new StringBuilder();
            var canvasGo = GameObject.Find("Canvas");
            var canvas = (RectTransform)canvasGo.transform;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;

            // nothing 3D is drawn: the backdrop is a single texture
            var cam = GameObject.Find("Main Camera").GetComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.cullingMask = 0;
            var sun = GameObject.Find("Directional Light");
            if (sun != null) Object.DestroyImmediate(sun);

            var backdrop = Child(canvas, "Backdrop", typeof(RawImage), typeof(AspectRatioFitter));
            backdrop.SetSiblingIndex(0);
            Stretch(backdrop);
            var raw = backdrop.GetComponent<RawImage>();
            raw.texture = AssetDatabase.LoadAssetAtPath<Texture2D>(BackgroundPath);
            raw.raycastTarget = false;
            var fitter = backdrop.GetComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = raw.texture != null ? raw.texture.width / (float)raw.texture.height : 16f / 9f;
            log.AppendLine("backdrop " + (raw.texture != null ? raw.texture.name : "MISSING"));

            var font = GameObject.Find("GameTitle").GetComponent<TextMeshProUGUI>().font;

            // title block
            var title = Find(canvas, "GameTitle").GetComponent<TextMeshProUGUI>();
            Place(title.rectTransform, new Vector2(150, 250), new Vector2(1100, 150));
            Text(title, "SILENT HALL", 124, Paper, 20f);
            title.fontStyle = FontStyles.Normal;
            var rule = Child(canvas, "TitleRule", typeof(Image));
            rule.SetSiblingIndex(title.transform.GetSiblingIndex() + 1);
            Place(rule, new Vector2(156, 168), new Vector2(540, 2));
            Img(rule, new Color(Paper.r, Paper.g, Paper.b, 0.4f));
            var subtitle = Label(canvas, "Subtitle", font, "Расследование в старом поместье", 30, PaperDim, 6f);
            subtitle.fontStyle = FontStyles.Italic;
            subtitle.transform.SetSiblingIndex(rule.GetSiblingIndex() + 1);
            Place(subtitle.rectTransform, new Vector2(156, 132), new Vector2(1000, 44));

            // main entries
            var glow = GlowSprite();
            var main = Find(canvas, "MainPanel");
            PlaceTop(main, new Vector2(120, 50), new Vector2(560, 240));
            var play = StyleEntry(Find(main, "PlayButton"), glow, font, "Играть", 0);
            var settings = StyleEntry(Find(main, "SettingsButton"), glow, font, "Настройки", 1);
            var quit = StyleEntry(Find(main, "QuitButton"), glow, font, "Выход", 2);
            Chain(play, settings, quit);

            // settings
            var panel = Find(canvas, "SettingsPanel");
            PlaceTop(panel, new Vector2(152, 50), new Vector2(640, 380));
            var header = Label(panel, "SettingsHeader", font, "Настройки", 40, Paper, 6f);
            header.transform.SetSiblingIndex(0);
            Top(header.rectTransform, 0, 560, 56);
            var volumeLabel = Find(panel, "VolumeLabel").GetComponent<TextMeshProUGUI>();
            Text(volumeLabel, "Громкость звука", 28, PaperDim, 2f);
            Top(volumeLabel.rectTransform, 78, 420, 40);
            var volume = StyleSlider(Find(panel, "VolumeSlider").GetComponent<Slider>(), 124);
            var volumeValue = Label(panel, "VolumeValue", font, "50", 28, Paper, 0f);
            volumeValue.alignment = TextAlignmentOptions.MidlineRight;
            Top(volumeValue.rectTransform, 78, 480, 40);
            var sensLabel = Find(panel, "SensitivityLabel").GetComponent<TextMeshProUGUI>();
            Text(sensLabel, "Чувствительность мыши", 28, PaperDim, 2f);
            Top(sensLabel.rectTransform, 182, 420, 40);
            var sensitivity = StyleSlider(Find(panel, "SensitivitySlider").GetComponent<Slider>(), 228);
            var sensValue = Label(panel, "SensitivityValue", font, "1.0", 28, Paper, 0f);
            sensValue.alignment = TextAlignmentOptions.MidlineRight;
            Top(sensValue.rectTransform, 182, 480, 40);
            var back = StyleEntry(Find(panel, "BackButton"), glow, font, "Назад", 0);
            Top((RectTransform)back.transform, 300, 480, 68);
            ((RectTransform)back.transform).anchoredPosition = new Vector2(-32f, -300f); // caption in the label column
            Chain(volume, sensitivity, back);

            var menuSettings = canvasGo.GetComponent<MenuSettings>();
            var so = new SerializedObject(menuSettings);
            so.FindProperty("volumeValue").objectReferenceValue = volumeValue;
            so.FindProperty("sensitivityValue").objectReferenceValue = sensValue;
            so.ApplyModifiedPropertiesWithoutUndo();

            // footer hint
            var hint = Label(canvas, "Hint", font, "Мышь или стрелки и Enter  ·  Esc — назад", 22,
                new Color(PaperDim.r, PaperDim.g, PaperDim.b, 0.55f), 2f);
            hint.rectTransform.anchorMin = hint.rectTransform.anchorMax = hint.rectTransform.pivot = new Vector2(0f, 0f);
            hint.rectTransform.anchoredPosition = new Vector2(156, 56);
            hint.rectTransform.sizeDelta = new Vector2(1000, 32);
            hint.transform.SetAsLastSibling();

            var controller = new SerializedObject(canvasGo.GetComponent<MainMenuController>());
            controller.FindProperty("mainPanel").objectReferenceValue = main.gameObject;
            controller.FindProperty("settingsPanel").objectReferenceValue = panel.gameObject;
            controller.FindProperty("firstMain").objectReferenceValue = play;
            controller.FindProperty("firstSettings").objectReferenceValue = volume;
            controller.FindProperty("settingsBack").objectReferenceValue = back;
            controller.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            log.AppendLine("MainMenu restyled and saved");
            return log.ToString();
        });

        static Button StyleEntry(RectTransform rect, Sprite glow, TMP_FontAsset font, string caption, int row)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(0f, -row * 80f);
            rect.sizeDelta = new Vector2(480f, 68f);
            var image = rect.GetComponent<Image>();
            image.sprite = glow;
            image.type = Image.Type.Simple;
            image.color = Color.white;
            image.raycastTarget = true;
            var button = rect.GetComponent<Button>();
            button.transition = Selectable.Transition.ColorTint;
            button.targetGraphic = image;
            var colors = button.colors;
            colors.normalColor = new Color(Warm.r, Warm.g, Warm.b, 0f);
            colors.highlightedColor = new Color(Warm.r, Warm.g, Warm.b, 0.34f);
            colors.selectedColor = new Color(Warm.r, Warm.g, Warm.b, 0.16f);
            colors.pressedColor = new Color(1f, 0.6f, 0.28f, 0.62f);
            colors.disabledColor = new Color(1f, 1f, 1f, 0f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.08f;
            button.colors = colors;

            var text = rect.GetComponentInChildren<TextMeshProUGUI>(true);
            Stretch(text.rectTransform);
            Text(text, caption, 40, Paper, 4f);
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.margin = new Vector4(30f, 0f, 0f, 0f);

            var marker = Child(rect, "Marker", typeof(Image));
            marker.anchorMin = new Vector2(0f, 0.2f);
            marker.anchorMax = new Vector2(0f, 0.8f);
            marker.pivot = new Vector2(0f, 0.5f);
            marker.anchoredPosition = new Vector2(6f, 0f);
            marker.sizeDelta = new Vector2(4f, 0f);
            var markerImage = Img(marker, Ember);
            markerImage.enabled = false;

            var fx = rect.GetComponent<MenuButtonFx>();
            if (fx == null) fx = rect.gameObject.AddComponent<MenuButtonFx>();
            fx.caption = text;
            fx.marker = markerImage;
            return button;
        }

        static Slider StyleSlider(Slider slider, float top)
        {
            var rect = (RectTransform)slider.transform;
            Top(rect, top, 480, 30);
            var background = Find(rect, "Background").GetComponent<Image>();
            background.color = new Color32(28, 23, 20, 230);
            var bgRect = background.rectTransform;
            bgRect.anchorMin = new Vector2(0f, 0.35f);
            bgRect.anchorMax = new Vector2(1f, 0.65f);
            var fill = slider.fillRect.GetComponent<Image>();
            fill.color = new Color32(190, 132, 70, 255);
            var fillArea = (RectTransform)slider.fillRect.parent;
            fillArea.anchorMin = new Vector2(0f, 0.35f);
            fillArea.anchorMax = new Vector2(1f, 0.65f);
            var handle = slider.handleRect.GetComponent<Image>();
            handle.color = Color.white;
            slider.targetGraphic = handle;
            slider.transition = Selectable.Transition.ColorTint;
            var colors = slider.colors;
            colors.normalColor = Paper;
            colors.highlightedColor = new Color32(255, 232, 186, 255);
            colors.selectedColor = Ember;
            colors.pressedColor = new Color32(255, 160, 80, 255);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.08f;
            slider.colors = colors;
            return slider;
        }

        static void Chain(params Selectable[] items)
        {
            for (int i = 0; i < items.Length; i++)
            {
                var nav = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = items[(i + items.Length - 1) % items.Length],
                    selectOnDown = items[(i + 1) % items.Length]
                };
                items[i].navigation = nav;
            }
        }

        // ---------------------------------------------------------------- previews

        /// <summary>Renders the menu at 1280x720 and 1920x1080 (main screen, entry states, settings) into -shOut.</summary>
        public static void Preview() => Guard(() =>
        {
            string dir = BatchTasks.Arg("-shOut");
            EditorSceneManager.OpenScene(ScenePath);
            var canvasGo = GameObject.Find("Canvas");
            var canvas = canvasGo.GetComponent<Canvas>();
            var main = GameObject.Find("Canvas/MainPanel");
            var settings = canvasGo.transform.Find("SettingsPanel").gameObject;
            var fx = main.GetComponentsInChildren<MenuButtonFx>(true);
            var log = new StringBuilder();
            foreach (var size in new[] { new Vector2Int(1280, 720), new Vector2Int(1920, 1080) })
            {
                Render(canvas, size, Path.Combine(dir, $"menu_{size.x}x{size.y}.png"), log);
                fx.Single(f => f.name == "PlayButton").ShowState(MenuButtonFx.State.Hover);
                fx.Single(f => f.name == "SettingsButton").ShowState(MenuButtonFx.State.Selected);
                fx.Single(f => f.name == "QuitButton").ShowState(MenuButtonFx.State.Pressed);
                Render(canvas, size, Path.Combine(dir, $"menu_states_{size.x}x{size.y}.png"), log);
                foreach (var f in fx) f.ShowState(MenuButtonFx.State.Normal);
                main.SetActive(false);
                settings.SetActive(true);
                Render(canvas, size, Path.Combine(dir, $"menu_settings_{size.x}x{size.y}.png"), log);
                settings.SetActive(false);
                main.SetActive(true);
            }
            return log.ToString();
        });

        static void Render(Canvas canvas, Vector2Int size, string file, StringBuilder log)
        {
            var rt = new RenderTexture(size.x, size.y, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var camGo = new GameObject("PreviewUICam");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.cullingMask = 1 << 5;
            cam.targetTexture = rt;
            var mode = canvas.renderMode;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 10f;
            var scaler = canvas.GetComponent<CanvasScaler>();
            typeof(CanvasScaler).GetMethod("Handle", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(scaler, null);
            foreach (var t in canvas.GetComponentsInChildren<TMP_Text>(true)) t.ForceMeshUpdate(true, true);
            foreach (var f in canvas.GetComponentsInChildren<AspectRatioFitter>(true)) f.SendMessage("UpdateRect", SendMessageOptions.DontRequireReceiver);
            Canvas.ForceUpdateCanvases();
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(size.x, size.y, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllBytes(file, tex.EncodeToPNG());
            log.AppendLine($"{file}: canvas scale {canvas.scaleFactor:0.###}");
            canvas.renderMode = mode;
            canvas.worldCamera = null;
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(camGo);
            rt.Release();
            Object.DestroyImmediate(rt);
        }

        // ---------------------------------------------------------------- helpers

        static void Guard(Func<string> task)
        {
            try { BatchTasks.Write(task()); }
            catch (Exception e)
            {
                BatchTasks.Write("FAILED: " + e);
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        static RectTransform Find(Transform parent, string name)
        {
            var t = parent.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == name);
            if (t == null) throw new Exception("MainMenu has no " + name);
            return (RectTransform)t;
        }

        static RectTransform Child(Transform parent, string name, params Type[] components)
        {
            var existing = parent.Find(name);
            if (existing != null) return (RectTransform)existing;
            var go = new GameObject(name, new[] { typeof(RectTransform) }.Concat(components).ToArray());
            go.layer = 5;
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        /// <summary>Left-middle anchored block: position of its left edge and vertical centre.</summary>
        static void Place(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        /// <summary>Left-middle anchored block hanging from its top-left corner.</summary>
        static void PlaceTop(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 0.5f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        /// <summary>Row inside a panel: top-left anchored, <paramref name="top"/> pixels below the panel top.</summary>
        static void Top(RectTransform rect, float top, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(0f, -top);
            rect.sizeDelta = new Vector2(width, height);
        }

        static Image Img(RectTransform rect, Color color)
        {
            var image = rect.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        static void Text(TMP_Text text, string value, float size, Color color, float spacing)
        {
            text.text = value;
            text.fontSize = size;
            text.enableAutoSizing = false;
            text.color = color;
            text.characterSpacing = spacing;
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.enableWordWrapping = false;
            text.raycastTarget = false;
        }

        static TextMeshProUGUI Label(Transform parent, string name, TMP_FontAsset font, string value, float size, Color color, float spacing)
        {
            var rect = Child(parent, name, typeof(TextMeshProUGUI));
            var text = rect.GetComponent<TextMeshProUGUI>();
            text.font = font;
            Text(text, value, size, color, spacing);
            return text;
        }
    }
}

using UnityEngine;
using UnityEngine.UI;

namespace SilentHall.Gameplay
{
    internal static class EvidenceUI
    {
        internal static RectTransform Rect(Transform parent, string name, Vector2 min, Vector2 max,
            float left = 0f, float bottom = 0f, float right = 0f, float top = 0f)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
            return rect;
        }

        internal static Image Panel(RectTransform rect, Color color, bool interactive = false)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = interactive;
            return image;
        }

        internal static Text Label(RectTransform rect, Font font, string value, int size, Color color,
            TextAnchor align = TextAnchor.MiddleLeft)
        {
            var text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.text = value;
            text.fontSize = size;
            text.color = color;
            text.alignment = align;
            text.supportRichText = false;
            text.raycastTarget = false;
            return text;
        }

        internal static Button Button(Image image)
        {
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.highlightedColor = new Color(0.85f, 0.82f, 0.72f);
            colors.pressedColor = new Color(0.72f, 0.66f, 0.53f);
            button.colors = colors;
            return button;
        }

        internal static RawImage Photo(RectTransform parent)
        {
            var rect = Rect(parent, "PNG", Vector2.zero, Vector2.one);
            var image = rect.gameObject.AddComponent<RawImage>();
            image.raycastTarget = false;
            image.enabled = false;
            rect.gameObject.AddComponent<AspectRatioFitter>().aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            return image;
        }

        internal static void SetPhoto(RawImage image, Texture texture)
        {
            image.texture = texture;
            image.enabled = texture != null;
            if (texture != null)
                image.GetComponent<AspectRatioFitter>().aspectRatio = (float)texture.width / texture.height;
        }

        internal static ScrollRect Scroll(RectTransform root, int spacing)
        {
            Panel(root, Color.clear, true);
            var scroll = root.gameObject.AddComponent<ScrollRect>();
            root.gameObject.AddComponent<RectMask2D>();
            var content = Rect(root, "Content", Vector2.up, Vector2.one);
            content.pivot = new Vector2(0.5f, 1f);
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.viewport = root;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 26f;
            return scroll;
        }
    }
}

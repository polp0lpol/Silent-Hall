using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SilentHall.Gameplay
{
    [DefaultExecutionOrder(-35)]
    [DisallowMultipleComponent]
    public sealed class EvidenceJournalUI : MonoBehaviour
    {
        [SerializeField] KeyCode journalKey = KeyCode.Tab;
        [SerializeField, Min(0.05f)] float animationDuration = 0.21f;
        [SerializeField] Color cover = new Color32(26, 22, 21, 255);
        [SerializeField] Color paper = new Color32(203, 188, 156, 255);
        [SerializeField] Color ink = new Color32(37, 29, 24, 255);
        [SerializeField] Color accent = new Color32(222, 198, 139, 255);
        [SerializeField] Sprite paperTexture;
        [SerializeField] Sprite coverTexture;

        readonly Dictionary<string, EvidenceEntryUI> m_Rows = new();
        readonly Dictionary<string, Texture2D> m_Thumbnails = new();
        EvidenceManager m_Manager;
        EvidenceRecord m_Selected;
        Texture2D m_FullPhoto;
        Font m_Font;
        CanvasGroup m_Group;
        RectTransform m_Book;
        RectTransform m_Detail;
        ScrollRect m_List;
        ScrollRect m_DescriptionScroll;
        Text m_Empty;
        Text m_Count;
        Text m_Badge;
        Text m_Title;
        Text m_Metadata;
        Text m_Description;
        Text m_PhotoUnavailable;
        RawImage m_Photo;
        AspectRatioFitter m_PhotoMount;
        CursorLockMode m_PreviousLock;
        bool m_PreviousCursor;
        float m_Animation;
        int m_ConsumedFrame = -1;

        public bool IsOpen { get; private set; }
        public bool InputConsumedThisFrame => m_ConsumedFrame == Time.frameCount;

        internal void Initialize(Transform canvas, Font font, EvidenceManager manager)
        {
            m_Manager = manager;
            m_Font = font;
            Build(canvas);
            m_Manager.Changed += Refresh;
            Refresh();
            Animate();
        }

        void Update()
        {
            if (m_Group == null)
                return;

            bool escape = Input.GetKeyDown(KeyCode.Escape);
            if (IsOpen && escape)
            {
                TrySetOpen(false);
                PauseMenu.SuppressEscapeThisFrame();
            }
            else if (!escape && Input.GetKeyDown(journalKey))
                TrySetOpen(!IsOpen);

            Animate();
        }

        public bool TrySetOpen(bool open)
        {
            if (m_Group == null || IsOpen == open || (open && FirstPersonController.InputBlocked))
                return false;

            IsOpen = open;
            m_ConsumedFrame = Time.frameCount;
            if (open)
            {
                FirstPersonController.PushBlock();
                m_PreviousLock = Cursor.lockState;
                m_PreviousCursor = Cursor.visible;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else
            {
                FirstPersonController.PopBlock();
                if (!FirstPersonController.InputBlocked)
                {
                    Cursor.lockState = m_PreviousLock;
                    Cursor.visible = m_PreviousCursor;
                }
                EventSystem.current?.SetSelectedGameObject(null);
            }
            m_Group.interactable = open;
            m_Group.blocksRaycasts = open;
            Refresh();
            return true;
        }

        void OnDisable()
        {
            if (IsOpen)
                TrySetOpen(false);
        }

        void OnDestroy()
        {
            if (m_Manager != null)
                m_Manager.Changed -= Refresh;
            foreach (var texture in m_Thumbnails.Values)
            {
                if (texture != null)
                    Destroy(texture);
            }
            if (m_FullPhoto != null)
                Destroy(m_FullPhoto);
        }

        void Animate()
        {
            m_Animation = Mathf.MoveTowards(m_Animation, IsOpen ? 1f : 0f,
                Time.unscaledDeltaTime / animationDuration);
            m_Group.alpha = Mathf.SmoothStep(0f, 1f, m_Animation);
            m_Book.localScale = Vector3.one * Mathf.Lerp(0.965f, 1f, m_Group.alpha);
            m_Group.gameObject.SetActive(IsOpen || m_Animation > 0f);
        }

        void Refresh()
        {
            var records = m_Manager.Records;
            int unread = records.Count(record => !record.viewed);
            m_Count.text = $"Найдено {records.Count}    ·    Новых {unread}";
            m_Badge.text = $"Tab    ·    Новых улик {unread}";
            m_Badge.transform.parent.gameObject.SetActive(!IsOpen && unread > 0);
            m_Empty.text = records.Count == 0 ? "Улики пока не найдены" : "Выберите улику из списка";
            m_Empty.enabled = m_Selected == null;
            m_Detail.gameObject.SetActive(m_Selected != null);
            if (!IsOpen)
                return;

            foreach (var record in records)
            {
                if (!m_Rows.TryGetValue(record.id, out var row))
                {
                    var rect = EvidenceUI.Rect(m_List.content, "Evidence " + record.order, Vector2.zero, Vector2.one);
                    EvidenceUI.Button(EvidenceUI.Panel(rect, paper, true));
                    row = rect.gameObject.AddComponent<EvidenceEntryUI>();
                    row.Initialize(record, m_Font, ink, Select);
                    if (!m_Thumbnails.TryGetValue(record.photoId, out var thumbnail))
                    {
                        thumbnail = MakeThumbnail(record);
                        m_Thumbnails.Add(record.photoId, thumbnail);
                    }
                    EvidenceUI.SetPhoto(row.Thumbnail, thumbnail);
                    m_Rows.Add(record.id, row);
                }
                row.Refresh(record, record == m_Selected ? accent : new Color32(220, 193, 149, 140));
            }
        }

        Texture2D MakeThumbnail(EvidenceRecord record)
        {
            var full = m_Manager.LoadPhoto(record);
            if (full == null)
                return null;

            int width = Mathf.Min(144, full.width);
            int height = Mathf.Max(1, Mathf.RoundToInt((float)width * full.height / full.width));
            var target = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            try
            {
                Graphics.Blit(full, target);
                RenderTexture.active = target;
                var thumbnail = new Texture2D(width, height, TextureFormat.RGB24, false);
                thumbnail.ReadPixels(new Rect(0f, 0f, width, height), 0, 0, false);
                thumbnail.Apply(false, true);
                return thumbnail;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Destroy(full);
            }
        }

        void Select(EvidenceRecord record)
        {
            if (m_Selected != record)
            {
                m_Selected = record;
                if (m_FullPhoto != null)
                    Destroy(m_FullPhoto);
                m_FullPhoto = m_Manager.LoadPhoto(record);
                EvidenceUI.SetPhoto(m_Photo, m_FullPhoto);
                m_PhotoMount.aspectRatio = m_FullPhoto != null ? (float)m_FullPhoto.width / m_FullPhoto.height : 1.5f;
                m_PhotoUnavailable.enabled = m_FullPhoto == null;
                m_Title.text = record.title;
                m_Metadata.text = $"{record.category}  ·  № {record.order}  ·  {FormatTime(record.foundUtc)}";
                m_Description.text = string.IsNullOrWhiteSpace(record.investigation)
                    ? record.description : record.investigation + "\n" + record.description;
                LayoutRebuilder.ForceRebuildLayoutImmediate(m_DescriptionScroll.content);
                m_DescriptionScroll.verticalNormalizedPosition = 1f;
                Refresh();
            }
            m_Manager.TryMarkRead(record);
        }

        static string FormatTime(string timestamp) =>
            System.DateTimeOffset.TryParse(timestamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out var found)
                ? found.ToLocalTime().ToString("dd.MM.yyyy  HH:mm") : "Время неизвестно";

        void Build(Transform canvas)
        {
            var badge = EvidenceUI.Rect(canvas, "Unread evidence", Vector2.one, Vector2.one, -230, -63, 24, 24);
            Surface(badge, cover, coverTexture);
            m_Badge = EvidenceUI.Label(EvidenceUI.Rect(badge, "Unread count", Vector2.zero, Vector2.one, 9, 0, 9, 0),
                m_Font, "", 16, paper, TextAnchor.MiddleCenter);
            var root = EvidenceUI.Rect(canvas, "Evidence journal", Vector2.zero, Vector2.one);
            m_Group = root.gameObject.AddComponent<CanvasGroup>();
            m_Group.interactable = false;
            m_Group.blocksRaycasts = false;
            EvidenceUI.Panel(root, new Color(.035f, .026f, .02f, .79f), true);

            var min = new Vector2(.055f, .064f);
            var max = new Vector2(.945f, .936f);
            var shadow = EvidenceUI.Rect(root, "Book shadow", min, max, -5, -12, -5, 1);
            EvidenceUI.Panel(shadow, new Color(.05f, .022f, .016f, .80f));
            m_Book = EvidenceUI.Rect(root, "Journal cover", min, max);
            Surface(m_Book, cover, coverTexture);

            var edge = EvidenceUI.Rect(m_Book, "Page block", Vector2.zero, Vector2.one, 20, 19, 20, 19);
            EvidenceUI.Panel(edge, new Color32(142, 113, 81, 255));
            for (int i = 0; i < 3; i++)
            {
                float height = 3 + i * 3;
                var bottomEdge = EvidenceUI.Rect(edge, "Page edge", Vector2.zero, Vector2.right, 2, height, 2, -height - 1);
                EvidenceUI.Panel(bottomEdge, new Color32(194, 162, 116, 255));
            }
            var spread = EvidenceUI.Rect(m_Book, "Open journal", Vector2.zero, Vector2.one, 23, 30, 23, 24);
            const float gutter = .382f;
            var leftPage = EvidenceUI.Rect(spread, "Left page", Vector2.zero, new Vector2(gutter, 1f));
            var rightPage = EvidenceUI.Rect(spread, "Right page", new Vector2(gutter, 0f), Vector2.one);
            Surface(leftPage, paper, paperTexture);
            Surface(rightPage, paper, paperTexture);
            DrawGutter(spread, gutter);
            BuildIndex(leftPage);
            BuildDetail(rightPage);
        }

        static Image Surface(RectTransform rect, Color tint, Sprite texture, bool interactive = false)
        {
            var image = EvidenceUI.Panel(rect, tint, interactive);
            image.sprite = texture;
            return image;
        }

        static void DrawGutter(RectTransform spread, float position)
        {
            var binding = EvidenceUI.Rect(spread, "Binding", new Vector2(position, 0f), new Vector2(position, 1f),
                -2, 0, -2, 0);
            EvidenceUI.Panel(binding, new Color32(95, 63, 47, 200));
            for (int i = 0; i < 4; i++)
            {
                float inset = 2 + i * 3;
                Color shadow = new Color(.27f, .13f, .07f, .19f - i * .041f);
                var left = EvidenceUI.Rect(binding, "Left fold shadow", Vector2.zero, Vector2.up, -inset - 3, 0, inset, 0);
                var right = EvidenceUI.Rect(binding, "Right fold shadow", Vector2.right, Vector2.one, inset, 0, -inset - 3, 0);
                EvidenceUI.Panel(left, shadow);
                EvidenceUI.Panel(right, shadow);
            }
        }

        void BuildIndex(RectTransform page)
        {
            var heading = EvidenceUI.Label(EvidenceUI.Rect(page, "Heading", new Vector2(0f, .89f), Vector2.one,
                25, 0, 22, 14), m_Font, "Дневник улик", 36, ink);
            heading.fontStyle = FontStyle.Bold;
            heading.resizeTextForBestFit = true;
            heading.resizeTextMinSize = 23;
            heading.resizeTextMaxSize = 36;
            m_Count = EvidenceUI.Label(EvidenceUI.Rect(page, "Counts", new Vector2(0f, .815f),
                new Vector2(1f, .895f), 27, 0, 22, 0), m_Font, "", 16, ink);
            var rule = EvidenceUI.Rect(page, "Index rule", new Vector2(0f, .79f), new Vector2(1f, .79f), 25, 0, 23, -1);
            EvidenceUI.Panel(rule, new Color32(131, 90, 61, 164));

            var cards = EvidenceUI.Rect(page, "Found evidence list", Vector2.zero, new Vector2(1f, .79f),
                25, 20, 23, 11);
            m_List = EvidenceUI.Scroll(cards, 8);
        }

        void BuildDetail(RectTransform page)
        {
            var close = EvidenceUI.Rect(page, "Close", Vector2.one, Vector2.one, -124, -55, 24, 17);
            EvidenceUI.Button(Surface(close, cover, coverTexture, true)).onClick.AddListener(() => TrySetOpen(false));
            EvidenceUI.Label(EvidenceUI.Rect(close, "Caption", Vector2.zero, Vector2.one), m_Font, "Закрыть",
                16, new Color32(250, 234, 205, 255), TextAnchor.MiddleCenter);

            var body = EvidenceUI.Rect(page, "Evidence detail page", Vector2.zero, Vector2.one, 29, 21, 28, 17);
            m_Empty = EvidenceUI.Label(EvidenceUI.Rect(body, "Empty state", Vector2.zero, Vector2.one, 12, 12, 12, 12),
                m_Font, "", 24, ink, TextAnchor.MiddleCenter);
            m_Empty.fontStyle = FontStyle.Italic;
            m_Detail = EvidenceUI.Rect(body, "Selected evidence", Vector2.zero, Vector2.one);

            m_Title = EvidenceUI.Label(EvidenceUI.Rect(m_Detail, "Title", new Vector2(0f, .89f), Vector2.one,
                0, 0, 110, 0), m_Font, "", 29, ink);
            m_Title.fontStyle = FontStyle.Bold;
            m_Title.resizeTextForBestFit = true;
            m_Title.resizeTextMinSize = 17;
            m_Title.resizeTextMaxSize = 29;
            m_Metadata = EvidenceUI.Label(EvidenceUI.Rect(m_Detail, "Metadata", new Vector2(0f, .835f),
                new Vector2(1f, .89f), 1, 0, 1, 0), m_Font, "", 15, new Color32(98, 69, 50, 255));
            m_Metadata.resizeTextForBestFit = true;
            m_Metadata.resizeTextMinSize = 11;
            m_Metadata.resizeTextMaxSize = 15;

            var photoArea = EvidenceUI.Rect(m_Detail, "Photograph area", new Vector2(.015f, .375f),
                new Vector2(.985f, .813f));
            var mount = EvidenceUI.Rect(photoArea, "Photograph mount", new Vector2(.5f, .5f), new Vector2(.5f, .5f));
            m_PhotoMount = mount.gameObject.AddComponent<AspectRatioFitter>();
            m_PhotoMount.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            var printShadow = EvidenceUI.Rect(mount, "Print shadow", Vector2.zero, Vector2.one, 3, -4, -4, 3);
            EvidenceUI.Panel(printShadow, new Color32(97, 63, 39, 135));
            var print = EvidenceUI.Rect(mount, "Print border", Vector2.zero, Vector2.one);
            EvidenceUI.Panel(print, new Color32(247, 235, 206, 255));
            var mat = EvidenceUI.Rect(print, "Print area", Vector2.zero, Vector2.one, 9, 21, 9, 8);
            m_Photo = EvidenceUI.Photo(mat);
            m_PhotoUnavailable = EvidenceUI.Label(EvidenceUI.Rect(mat, "Photo unavailable", Vector2.zero, Vector2.one),
                m_Font, "Фотография недоступна", 20, ink, TextAnchor.MiddleCenter);
            m_DescriptionScroll = EvidenceUI.Scroll(EvidenceUI.Rect(m_Detail, "Description scroll", Vector2.zero,
                new Vector2(1f, .349f), 2, 0, 2, 0), 0);
            m_Description = EvidenceUI.Label(EvidenceUI.Rect(m_DescriptionScroll.content, "Description",
                Vector2.zero, Vector2.one), m_Font, "", 18, ink, TextAnchor.UpperLeft);
            m_Description.lineSpacing = 1.12f;
        }
    }
}

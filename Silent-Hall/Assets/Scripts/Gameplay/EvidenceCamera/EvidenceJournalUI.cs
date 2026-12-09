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
                row.Refresh(record, record == m_Selected ? accent : paper);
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
                m_PhotoUnavailable.enabled = m_FullPhoto == null;
                m_Title.text = record.title;
                m_Metadata.text = $"{record.category}  ·  № {record.order}  ·  {FormatTime(record.foundUtc)}";
                m_Description.text = string.IsNullOrWhiteSpace(record.investigation)
                    ? record.description : record.investigation + "\n\n" + record.description;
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
            EvidenceUI.Panel(badge, cover);
            m_Badge = EvidenceUI.Label(EvidenceUI.Rect(badge, "Unread count", Vector2.zero, Vector2.one, 9, 0, 9, 0),
                m_Font, "", 16, accent, TextAnchor.MiddleCenter);
            var root = EvidenceUI.Rect(canvas, "Evidence journal", Vector2.zero, Vector2.one);
            m_Group = root.gameObject.AddComponent<CanvasGroup>();
            m_Group.interactable = false;
            m_Group.blocksRaycasts = false;
            EvidenceUI.Panel(root, new Color(0.04f, 0.035f, 0.03f, 0.83f), true);

            m_Book = EvidenceUI.Rect(root, "Journal cover", new Vector2(0.055f, 0.07f), new Vector2(0.945f, 0.93f));
            EvidenceUI.Panel(m_Book, cover);
            var page = EvidenceUI.Rect(m_Book, "Journal paper", Vector2.zero, Vector2.one, 11, 11, 11, 11);
            EvidenceUI.Panel(page, paper).sprite = paperTexture;
            var heading = EvidenceUI.Label(EvidenceUI.Rect(page, "Heading", new Vector2(0f, 0.91f), Vector2.one,
                24, 0, 130, 9), m_Font, "Дневник улик", 34, ink);
            heading.fontStyle = FontStyle.Bold;
            m_Count = EvidenceUI.Label(EvidenceUI.Rect(page, "Counts", new Vector2(0f, 0.83f), new Vector2(1f, 0.91f),
                26, 4, 130, 3), m_Font, "", 16, ink);
            var close = EvidenceUI.Rect(page, "Close", Vector2.one, Vector2.one, -123, -65, 24, 24);
            EvidenceUI.Button(EvidenceUI.Panel(close, cover, true)).onClick.AddListener(() => TrySetOpen(false));
            EvidenceUI.Label(EvidenceUI.Rect(close, "Caption", Vector2.zero, Vector2.one), m_Font,
                "Закрыть", 16, paper, TextAnchor.MiddleCenter);

            var listPanel = EvidenceUI.Rect(page, "Found evidence list", Vector2.zero, new Vector2(0.36f, 0.81f),
                23, 23, 0, 0);
            EvidenceUI.Panel(listPanel, new Color32(94, 76, 62, 255));
            m_List = EvidenceUI.Scroll(EvidenceUI.Rect(listPanel, "List scroll", Vector2.zero, Vector2.one, 7, 7, 7, 7), 5);

            var detailPage = EvidenceUI.Rect(page, "Evidence detail page", new Vector2(0.36f, 0f), new Vector2(1f, 0.81f),
                16, 23, 23, 0);
            EvidenceUI.Panel(detailPage, new Color32(183, 166, 136, 255));
            m_Empty = EvidenceUI.Label(EvidenceUI.Rect(detailPage, "Empty state", Vector2.zero, Vector2.one, 12, 12, 12, 12),
                m_Font, "", 23, ink, TextAnchor.MiddleCenter);
            m_Detail = EvidenceUI.Rect(detailPage, "Selected evidence", Vector2.zero, Vector2.one, 16, 12, 16, 12);

            var print = EvidenceUI.Rect(m_Detail, "Polaroid mount", new Vector2(0.025f, 0.39f), new Vector2(0.975f, 1f));
            EvidenceUI.Panel(print, new Color32(231, 221, 196, 255));
            var mat = EvidenceUI.Rect(print, "Print area", Vector2.zero, Vector2.one, 10, 23, 10, 10);
            EvidenceUI.Panel(mat, cover);
            m_Photo = EvidenceUI.Photo(mat);
            m_PhotoUnavailable = EvidenceUI.Label(EvidenceUI.Rect(mat, "Photo unavailable", Vector2.zero, Vector2.one),
                m_Font, "Фотография недоступна", 20, paper, TextAnchor.MiddleCenter);
            m_Title = EvidenceUI.Label(EvidenceUI.Rect(m_Detail, "Title", new Vector2(0f, 0.28f), new Vector2(1f, 0.39f), 7, 0, 7, 0),
                m_Font, "", 26, ink);
            m_Title.fontStyle = FontStyle.Bold;
            m_Title.resizeTextForBestFit = true;
            m_Title.resizeTextMinSize = 14;
            m_Title.resizeTextMaxSize = 26;
            m_Metadata = EvidenceUI.Label(EvidenceUI.Rect(m_Detail, "Metadata", new Vector2(0f, 0.21f),
                new Vector2(1f, 0.28f), 8, 0, 8, 0), m_Font, "", 15, ink);
            m_Metadata.resizeTextForBestFit = true;
            m_Metadata.resizeTextMinSize = 10;
            m_Metadata.resizeTextMaxSize = 15;
            m_DescriptionScroll = EvidenceUI.Scroll(EvidenceUI.Rect(m_Detail, "Description scroll", Vector2.zero,
                new Vector2(1f, 0.2f), 8, 0, 8, 0), 0);
            m_Description = EvidenceUI.Label(EvidenceUI.Rect(m_DescriptionScroll.content, "Description",
                Vector2.zero, Vector2.one), m_Font, "", 17, ink, TextAnchor.UpperLeft);
        }
    }
}

using System;
using UnityEngine;
using UnityEngine.UI;

namespace SilentHall.Gameplay
{
    [RequireComponent(typeof(Button))]
    public sealed class EvidenceEntryUI : MonoBehaviour
    {
        Text m_State;
        Image m_Paper;
        public RawImage Thumbnail { get; private set; }

        internal void Initialize(EvidenceRecord record, Font font, Color ink, Action<EvidenceRecord> onSelect)
        {
            m_Paper = GetComponent<Image>();
            gameObject.AddComponent<LayoutElement>().preferredHeight = 88f;
            var photo = EvidenceUI.Rect(transform, "Polaroid",
                new Vector2(0f, 0f), new Vector2(0.38f, 1f), 8, 8, 3, 8);
            var edge = EvidenceUI.Rect(photo, "Print shadow", Vector2.zero, Vector2.one, 1, -2, -2, 1);
            EvidenceUI.Panel(edge, new Color32(102, 65, 36, 119));
            var mount = EvidenceUI.Rect(photo, "Print mount", Vector2.zero, Vector2.one, 0, 0, 1, 0);
            EvidenceUI.Panel(mount, new Color32(247, 235, 206, 255));
            Thumbnail = EvidenceUI.Photo(EvidenceUI.Rect(mount, "Print",
                Vector2.zero, Vector2.one, 4, 12, 4, 4));

            var title = EvidenceUI.Label(EvidenceUI.Rect(transform, "Title", new Vector2(0.38f, 0.34f),
                Vector2.one, 7, 1, 7, 6), font, record.title, 18, ink);
            title.fontStyle = FontStyle.Bold;
            title.resizeTextForBestFit = true;
            title.resizeTextMinSize = 12;
            title.resizeTextMaxSize = 18;
            m_State = EvidenceUI.Label(EvidenceUI.Rect(transform, "Status", new Vector2(0.38f, 0f),
                new Vector2(1f, 0.36f), 7, 6, 6, 0), font, "", 13, ink);
            GetComponent<Button>().onClick.AddListener(() => onSelect(record));
        }

        internal void Refresh(EvidenceRecord record, Color background)
        {
            m_Paper.color = background;
            m_State.text = record.viewed ? $"№ {record.order}" : $"№ {record.order}  ·  Новая";
            m_State.fontStyle = record.viewed ? FontStyle.Normal : FontStyle.Bold;
        }
    }
}

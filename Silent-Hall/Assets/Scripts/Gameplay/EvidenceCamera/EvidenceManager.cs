using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace SilentHall.Gameplay
{
    [DisallowMultipleComponent]
    public sealed class EvidenceManager : MonoBehaviour
    {
        public static EvidenceManager Current { get; private set; }

        readonly HashSet<string> m_Found = new(StringComparer.Ordinal);
        EvidenceSaveSystem m_Save;
        EvidenceProgress m_Progress;

        public event Action Changed;
        public event Action<IReadOnlyList<EvidenceRecord>> Discovered;
        public string Profile { get; private set; }
        public IReadOnlyList<EvidenceRecord> Records => m_Progress.records;

        internal void Initialize(string profile)
        {
            m_Save = new EvidenceSaveSystem(profile);
            m_Progress = m_Save.Load();
            UpdateStoryRecordText();
            Profile = profile;
            foreach (var record in m_Progress.records)
                m_Found.Add(record.id);
            Current = this;
        }

        // Match the revised documents by persistent ID so existing cases retain their discoveries and photographs.
        void UpdateStoryRecordText()
        {
            bool changed = false;
            foreach (var clue in Evidence.Available)
            {
                if (clue.Id is not ("manor-housekeeper-statement" or "manor-solicitor-letter" or "manor-duty-ledger"))
                    continue;

                var saved = m_Progress.records.Find(record => record.id == clue.Id);
                if (saved == null || (saved.title == clue.Title && saved.description == clue.Description))
                    continue;

                saved.title = clue.Title;
                saved.description = clue.Description;
                changed = true;
            }

            if (changed)
                m_Save.TrySave(m_Progress);
        }

        void OnDestroy()
        {
            if (Current == this)
                Current = null;
        }

        public bool HasDiscovered(string id) => m_Found.Contains(id);

        public bool TryMarkRead(EvidenceRecord record)
        {
            if (!m_Progress.records.Contains(record))
                return false;
            if (record.viewed)
                return true;

            record.viewed = true;
            if (!m_Save.TrySave(m_Progress))
            {
                record.viewed = false;
                return false;
            }

            Changed?.Invoke();
            return true;
        }

        public Texture2D LoadPhoto(EvidenceRecord record) => m_Save.LoadPhoto(m_Progress.caseId, record.photoId);

        internal bool RecordPhoto(byte[] png, IReadOnlyList<Evidence> clues)
        {
            string photo = Guid.NewGuid().ToString("N");
            if (!m_Save.TrySavePhoto(m_Progress.caseId, photo, png))
                return false;

            var unique = new HashSet<string>(m_Found, StringComparer.Ordinal);
            var added = new List<EvidenceRecord>();
            string timestamp = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            foreach (var clue in clues)
            {
                if (!unique.Add(clue.Id))
                    continue;
                added.Add(new EvidenceRecord
                {
                    id = clue.Id,
                    title = clue.Title,
                    description = clue.Description,
                    category = clue.Category,
                    investigation = clue.Investigation,
                    investigationOrder = clue.InvestigationOrder,
                    order = m_Progress.records.Count + added.Count + 1,
                    foundUtc = timestamp,
                    photoId = photo
                });
            }

            if (added.Count == 0)
                return true;

            var next = new EvidenceProgress { caseId = m_Progress.caseId, records = m_Progress.records.Concat(added).ToList() };
            if (!m_Save.TrySave(next))
                return false;

            m_Progress = next;
            m_Found.UnionWith(added.Select(record => record.id));
            Changed?.Invoke();
            Discovered?.Invoke(added);
            return true;
        }
    }

    [Serializable]
    public sealed class EvidenceRecord
    {
        public string id;
        public string title;
        public string description;
        public string category;
        public string investigation;
        public int investigationOrder;
        public int order;
        public string foundUtc;
        public string photoId;
        public bool viewed;
    }
}

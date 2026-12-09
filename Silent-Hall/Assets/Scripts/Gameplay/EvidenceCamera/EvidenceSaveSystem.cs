using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace SilentHall.Gameplay
{
    public sealed class EvidenceSaveSystem
    {
        readonly string m_Directory;
        string JournalPath => Path.Combine(m_Directory, "journal.json");

        public EvidenceSaveSystem(string profile = "campaign")
        {
            if (string.IsNullOrEmpty(profile) || profile.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                || profile == "." || profile == "..")
                throw new ArgumentException("Expected a single evidence profile name.", nameof(profile));
            m_Directory = Path.Combine(Application.persistentDataPath, "EvidenceCamera", profile);
        }

        public bool StartNewGame() => TrySave(new EvidenceProgress());

        internal EvidenceProgress Load()
        {
            if (TryLoad(JournalPath, out var progress))
                return progress;

            return TryLoad(JournalPath + ".backup", out progress) ? progress : new EvidenceProgress();
        }

        static bool TryLoad(string path, out EvidenceProgress progress)
        {
            progress = null;
            if (!File.Exists(path))
                return false;

            try
            {
                var data = JsonUtility.FromJson<EvidenceProgress>(File.ReadAllText(path, Encoding.UTF8));
                if (data == null || !ValidId(data.caseId) || data.records == null)
                    throw new InvalidDataException("Invalid evidence journal");

                var ids = new HashSet<string>(StringComparer.Ordinal);
                data.records.RemoveAll(record => record == null || string.IsNullOrWhiteSpace(record.id)
                    || !ValidId(record.photoId) || !ids.Add(record.id));
                data.records.Sort((a, b) => a.order.CompareTo(b.order));
                for (int i = 0; i < data.records.Count; i++)
                    data.records[i].order = i + 1;
                progress = data;
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                Debug.LogWarning($"Could not load the evidence journal: {error.Message}");
                return false;
            }
        }

        internal bool TrySave(EvidenceProgress progress) =>
            TryWrite(JournalPath, Encoding.UTF8.GetBytes(JsonUtility.ToJson(progress, true)), true);

        internal bool TrySavePhoto(string caseId, string photoId, byte[] png)
        {
            if (png == null || png.Length == 0)
                return false;
            if (!File.Exists(JournalPath) && !TrySave(new EvidenceProgress { caseId = caseId }))
                return false;
            return TryWrite(PhotoPath(caseId, photoId), png, false);
        }

        internal Texture2D LoadPhoto(string caseId, string photoId)
        {
            if (!ValidId(caseId) || !ValidId(photoId))
                return null;

            Texture2D texture = null;
            try
            {
                byte[] png = File.ReadAllBytes(PhotoPath(caseId, photoId));
                texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
                if (ImageConversion.LoadImage(texture, png, true))
                    return texture;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Debug.LogWarning($"Could not load evidence photograph: {error.Message}");
            }

            if (texture != null)
                UnityEngine.Object.Destroy(texture);
            return null;
        }

        string PhotoPath(string caseId, string photoId) =>
            Path.Combine(m_Directory, caseId, "Photos", photoId + ".png");

        static bool ValidId(string id) => Guid.TryParseExact(id, "N", out _);

        static bool TryWrite(string path, byte[] contents, bool replace)
        {
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(contents, 0, contents.Length);
                    stream.Flush(true);
                }

                if (replace && File.Exists(path))
                    File.Replace(temporary, path, path + ".backup");
                else
                    File.Move(temporary, path);
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Debug.LogWarning($"Could not save evidence camera data: {error.Message}");
                try { File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                return false;
            }
        }
    }

    [Serializable]
    internal sealed class EvidenceProgress
    {
        public string caseId = Guid.NewGuid().ToString("N");
        public List<EvidenceRecord> records = new();
    }
}

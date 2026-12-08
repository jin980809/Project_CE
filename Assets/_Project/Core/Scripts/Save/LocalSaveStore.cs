using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using ProjectCE.Core.Api;

namespace ProjectCE.Core
{
    /// <summary>
    /// 한 월드의 로컬 저장 폴더. (보통 persistentDataPath/saves/{계정}/{월드})
    /// <code>
    /// latest.sav       가장 최근 (gzip)
    /// latest.sav.bak   그 직전 것. latest.sav가 깨졌을 때 대신 읽는다.
    /// morning.sav      그날 아침 (+ .bak)
    /// index.json       번호들 (<see cref="LocalSaveIndex"/>)
    /// </code>
    /// 쓰기는 임시 파일에 다 쓴 뒤 바꿔치기한다. 쓰는 도중 꺼져도 원래 파일은 온전하다.
    /// </summary>
    public sealed class LocalSaveStore
    {
        private const string IndexFile = "index.json";

        public LocalSaveStore(string directory)
        {
            if (string.IsNullOrEmpty(directory)) throw new ArgumentException("저장 폴더가 비어 있습니다.", nameof(directory));
            Directory = directory;
            System.IO.Directory.CreateDirectory(directory);
            Index = LoadIndex();
        }

        public string Directory { get; }

        public LocalSaveIndex Index { get; }

        public static string FileName(SaveSlot slot) => slot == SaveSlot.Morning ? "morning.sav" : "latest.sav";

        /// <summary>저장 파일 바이트를 쓴다. 번호·생성기 버전은 파일 머리에서 읽어 index.json에 남긴다.</summary>
        public void Write(SaveSlot slot, byte[] gzip)
        {
            var header = WorldSaveFile.Read(gzip); // 깨진 파일을 남기지 않도록 쓰기 전에 한 번 읽어 본다.
            ReplaceFile(PathOf(slot), gzip);
            if (slot == SaveSlot.Morning)
            {
                Index.Morning = header.SaveIndex;
            }
            else
            {
                Index.Latest = header.SaveIndex;
                Index.GenVersion = header.GenVersion;
            }

            NoteIndex(header.SaveIndex);
            SaveIndex();
        }

        /// <summary>저장 파일 바이트. 없거나 둘 다 깨졌으면 null. 본 파일이 깨졌으면 .bak을 준다.</summary>
        public byte[] ReadBytes(SaveSlot slot)
        {
            var path = PathOf(slot);
            foreach (var candidate in new[] { path, path + ".bak" })
            {
                if (!File.Exists(candidate)) continue;
                try
                {
                    var bytes = File.ReadAllBytes(candidate);
                    WorldSaveFile.Read(bytes);
                    return bytes;
                }
                catch (SaveFileException)
                {
                }
                catch (IOException)
                {
                }
            }

            return null;
        }

        public WorldSaveData Read(SaveSlot slot)
        {
            var bytes = ReadBytes(slot);
            return bytes == null ? null : WorldSaveFile.Read(bytes);
        }

        /// <summary>클라우드에 올렸거나 클라우드에서 받아 온 번호를 남긴다. 아침 칸을 올리면 서버 latest도 같이 바뀐다.</summary>
        public void MarkUploaded(SaveSlot slot, long saveIndex)
        {
            if (slot == SaveSlot.Morning)
            {
                Index.UploadedMorning = Math.Max(Index.UploadedMorning, saveIndex);
            }

            Index.UploadedLatest = Math.Max(Index.UploadedLatest, saveIndex);
            NoteIndex(saveIndex);
            SaveIndex();
        }

        /// <summary>어디선가 본 번호(클라우드 등). 다음 저장 번호가 이것보다 커지게 한다.</summary>
        public void NoteIndex(long saveIndex)
        {
            if (saveIndex > Index.Highest) Index.Highest = saveIndex;
        }

        /// <summary>다음 저장에 쓸 번호. 부를 때마다 올라간다.</summary>
        public long NextIndex()
        {
            Index.Highest++;
            SaveIndex();
            return Index.Highest;
        }

        private string PathOf(SaveSlot slot) => Path.Combine(Directory, FileName(slot));

        private void SaveIndex() =>
            ReplaceFile(Path.Combine(Directory, IndexFile), Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(Index, Formatting.Indented)), keepBackup: false);

        /// <summary>
        /// index.json을 읽고 실제 파일과 맞춘다. index.json이 없거나 깨졌으면 올린 기록은 모르므로 0(= 다시 올림).
        /// Latest/Morning은 지금 실제로 읽히는 파일(깨졌으면 .bak)의 번호로 바꾼다. 둘 다 못 읽으면 0 → 클라우드에서 받는다.
        /// Highest는 줄이지 않는다(이미 쓴 번호를 다시 쓰지 않게).
        /// </summary>
        private LocalSaveIndex LoadIndex()
        {
            var index = new LocalSaveIndex();
            var path = Path.Combine(Directory, IndexFile);
            if (File.Exists(path))
            {
                try
                {
                    index = JsonConvert.DeserializeObject<LocalSaveIndex>(File.ReadAllText(path, Encoding.UTF8)) ?? new LocalSaveIndex();
                }
                catch (Exception e) when (e is JsonException || e is IOException)
                {
                }
            }

            var latest = TryReadHeader(SaveSlot.Latest);
            var morning = TryReadHeader(SaveSlot.Morning);
            index.Latest = latest?.SaveIndex ?? 0;
            index.GenVersion = latest?.GenVersion ?? 0;
            index.Morning = morning?.SaveIndex ?? 0;
            index.Highest = Math.Max(index.Highest, Math.Max(index.Latest, index.Morning));
            return index;
        }

        private WorldSaveData TryReadHeader(SaveSlot slot)
        {
            try
            {
                return Read(slot);
            }
            catch (SaveFileException)
            {
                return null;
            }
        }

        private static void ReplaceFile(string path, byte[] bytes, bool keepBackup = true)
        {
            var temp = path + ".tmp";
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true); // 디스크까지 쓴 뒤에 바꿔치기한다.
            }

            if (File.Exists(path))
            {
                File.Replace(temp, path, keepBackup ? path + ".bak" : null);
            }
            else
            {
                File.Move(temp, path);
            }
        }
    }
}

using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;

namespace ProjectCE.Core
{
    /// <summary>
    /// 저장 파일 ↔ <see cref="WorldSaveData"/>. 파일 = UTF-8 JSON을 gzip으로 압축한 것. 서버에도 이 바이트를 그대로 올린다.
    /// </summary>
    public static class WorldSaveFile
    {
        // 칸 안 문자열이 날짜처럼 보여도 바꾸지 않고 그대로 둔다. (기능이 저장한 값이 다시 읽을 때 달라지면 안 된다)
        private static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            DateParseHandling = DateParseHandling.None,
            NullValueHandling = NullValueHandling.Include,
        };

        public static byte[] Write(WorldSaveData save)
        {
            if (save == null) throw new ArgumentNullException(nameof(save));
            var json = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(save, Formatting.None, Settings));
            using (var output = new MemoryStream())
            {
                using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
                {
                    gzip.Write(json, 0, json.Length);
                }

                return output.ToArray();
            }
        }

        /// <summary>파일을 읽는다. 깨졌거나 이 클라이언트가 모르는 새 형식이면 <see cref="SaveFileException"/>.</summary>
        public static WorldSaveData Read(byte[] gzip)
        {
            if (gzip == null || gzip.Length < 2 || gzip[0] != 0x1f || gzip[1] != 0x8b)
            {
                throw new SaveFileException("gzip 저장 파일이 아닙니다.");
            }

            WorldSaveData save;
            try
            {
                using (var input = new GZipStream(new MemoryStream(gzip), CompressionMode.Decompress))
                using (var reader = new StreamReader(input, Encoding.UTF8))
                {
                    save = JsonConvert.DeserializeObject<WorldSaveData>(reader.ReadToEnd(), Settings);
                }
            }
            catch (Exception e) when (e is InvalidDataException || e is JsonException || e is IOException)
            {
                throw new SaveFileException("저장 파일이 깨졌습니다: " + e.Message, e);
            }

            if (save == null)
            {
                throw new SaveFileException("저장 파일이 비어 있습니다.");
            }

            if (save.Format < 1 || save.Format > WorldSaveData.CurrentFormat)
            {
                throw new SaveFileException($"모르는 저장 형식입니다(format {save.Format}). 게임을 업데이트하세요.");
            }

            // 머리 필수 값이 빠진 파일은 깨진 것으로 본다. (정상 파일처럼 번호 복구·슬롯 교체에 쓰이지 않게)
            if (save.SaveIndex < 1)
            {
                throw new SaveFileException("저장 번호가 없습니다.");
            }

            if (save.WorldId < 1)
            {
                throw new SaveFileException("월드 번호가 없습니다.");
            }

            if (save.GenVersion < 1)
            {
                throw new SaveFileException("섬 생성기 버전이 없습니다.");
            }

            if (save.Sections == null)
            {
                save.Sections = new System.Collections.Generic.Dictionary<string, SaveSectionData>(StringComparer.Ordinal);
            }

            return save;
        }

        /// <summary>SHA-256 (소문자 16진수). 서버가 주는 X-Save-Sha256과 비교한다.</summary>
        public static string Sha256(byte[] data)
        {
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(data);
                var text = new StringBuilder(hash.Length * 2);
                foreach (var b in hash) text.Append(b.ToString("x2"));
                return text.ToString();
            }
        }
    }
}

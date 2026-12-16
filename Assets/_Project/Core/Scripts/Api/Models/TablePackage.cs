using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ProjectCE.Core.Api
{
    /// <summary>서버가 배포한 기획 표 한 버전. 표마다 JSON 글자 하나(빌드에 든 Resources/SheetTables/*.json과 같은 모양).</summary>
    public sealed class TablePackage
    {
        public long Version { get; private set; }

        public IReadOnlyList<string> Tables { get; private set; } = Array.Empty<string>();

        /// <summary>서버 응답 { version, tables: [...] }을 읽는다. 날짜처럼 생긴 글자도 글자 그대로 둔다(기획 문구가 바뀌지 않게).</summary>
        public static TablePackage Parse(string json)
        {
            using var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None };
            var root = JObject.Load(reader);
            if (!(root["tables"] is JArray tables) || root["version"]?.Type != JTokenType.Integer)
            {
                throw new FormatException("표 응답에 version이나 tables가 없습니다.");
            }

            var texts = new List<string>(tables.Count);
            foreach (var table in tables)
            {
                texts.Add(table.ToString(Formatting.None));
            }

            return new TablePackage { Version = root.Value<long>("version"), Tables = texts };
        }
    }
}

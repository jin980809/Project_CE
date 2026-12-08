using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ProjectCE.Core
{
    /// <summary>
    /// 기획 표 JSON 여러 개를 읽어 메모리에 들고 있는 묶음. 빌드 기본본이든 서버가 내려준 버전이든 같은 형식이라 이 클래스 하나로 읽습니다.
    /// JSON 모양: {"table": "SurvivalStat", "rows": [{"ID": 2001, "StatKey": "Fullness", ...}, ...]}
    /// </summary>
    public sealed class GameTableSet
    {
        public const string GlobalConfigTable = "GlobalConfig";
        public const string LanguageTable = "Language";

        private readonly Dictionary<long, GameTableRow> _byId = new Dictionary<long, GameTableRow>();
        private readonly Dictionary<string, List<GameTableRow>> _byTable = new Dictionary<string, List<GameTableRow>>(StringComparer.Ordinal);
        private readonly Dictionary<string, GameTableRow> _configByKey = new Dictionary<string, GameTableRow>(StringComparer.Ordinal);

        /// <param name="version">어떤 표 묶음인지(빌드 기본본이면 "builtin", 서버 배포본이면 그 버전). 세이브의 tableVersion과 맞춰 볼 때 씁니다.</param>
        public GameTableSet(string version, IEnumerable<string> jsonTexts)
        {
            Version = version;
            foreach (var json in jsonTexts) Add(json);

            if (_byTable.TryGetValue(GlobalConfigTable, out var config))
                foreach (var row in config)
                {
                    var key = row.TextOrNull("Key");
                    if (key != null && !_configByKey.ContainsKey(key)) _configByKey.Add(key, row);
                }
        }

        public string Version { get; }

        public IEnumerable<string> TableNames => _byTable.Keys;

        public bool HasTable(string table) => _byTable.ContainsKey(table);

        public GameTableRow Row(long id) =>
            _byId.TryGetValue(id, out var row) ? row : throw new KeyNotFoundException($"[수치표] ID {id}인 행이 어느 표에도 없습니다. (표 버전: {Version})");

        public bool TryRow(long id, out GameTableRow row) => _byId.TryGetValue(id, out row);

        /// <summary>정해진 표에서 ID로 찾습니다. 다른 표의 ID면 오류(참조 칸이 엉뚱한 표를 가리키지 않게).</summary>
        public GameTableRow Row(string table, long id)
        {
            var row = Row(id);
            if (row.Table != table) throw new KeyNotFoundException($"[수치표] ID {id}는 {table}가 아니라 {row.Table} 표에 있습니다. (표 버전: {Version})");
            return row;
        }

        public IReadOnlyList<GameTableRow> Rows(string table) =>
            _byTable.TryGetValue(table, out var rows)
                ? rows
                : throw new KeyNotFoundException($"[수치표] '{table}' 표가 없습니다. 있는 표: {string.Join(", ", _byTable.Keys)}");

        /// <summary>GlobalConfig의 Key로 행을 찾습니다(Value 열을 읽으면 됨).</summary>
        public GameTableRow ConfigRow(string key) =>
            _configByKey.TryGetValue(key, out var row) ? row : throw new KeyNotFoundException($"[수치표] GlobalConfig에 Key '{key}'가 없습니다.");

        /// <summary>Language 표의 글자. 그 언어 칸이 비어 있으면 KO로, KO도 없으면 "#ID"를 돌려줘 화면에서 빠진 글자를 알아볼 수 있게 합니다.</summary>
        public string Text(long textId, string language = "KO")
        {
            if (!_byId.TryGetValue(textId, out var row) || row.Table != LanguageTable) return "#" + textId;
            var text = row.Has(language) ? row.TextOrNull(language) : null;
            if (text == null && language != "KO" && row.Has("KO")) text = row.TextOrNull("KO");
            return text ?? "#" + textId;
        }

        private void Add(string json)
        {
            // 날짜처럼 생긴 글자("2026-12-08T00:00:00Z")를 날짜로 바꾸지 않고 글자 그대로 둡니다.
            JObject root;
            using (var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None })
                root = JObject.Load(reader);
            var table = (string)root["table"] ?? throw new FormatException($"[수치표] JSON에 table 이름이 없습니다. (표 버전: {Version})");
            if (_byTable.ContainsKey(table)) throw new FormatException($"[수치표] '{table}' 표가 두 번 들어왔습니다.");
            var list = new List<GameTableRow>();
            _byTable.Add(table, list);

            if (!(root["rows"] is JArray rows)) throw new FormatException($"[수치표] {table} 표에 rows 배열이 없습니다. (표 버전: {Version})");
            for (var i = 0; i < rows.Count; i++)
            {
                if (!(rows[i] is JObject obj)) throw new FormatException($"[수치표] {table} 표의 {i + 1}번째 행이 객체가 아닙니다. (표 버전: {Version})");
                var values = new Dictionary<string, object>(StringComparer.Ordinal);
                foreach (var property in obj.Properties()) values[property.Name] = ToValue(property.Value, table);
                if (!(values.TryGetValue("ID", out var idValue) && idValue is long id))
                    throw new FormatException($"[수치표] {table} 표에 ID가 정수가 아닌 행이 있습니다.");
                if (_byId.TryGetValue(id, out var other))
                    throw new FormatException($"[수치표] ID {id}가 {other.Table}와 {table}에 함께 있습니다. ID는 모든 표를 통틀어 하나여야 합니다.");

                var row = new GameTableRow(this, table, id, values);
                _byId.Add(id, row);
                list.Add(row);
            }
        }

        private static object ToValue(JToken token, string table)
        {
            switch (token.Type)
            {
                case JTokenType.Null:
                case JTokenType.Undefined:
                    return null;
                case JTokenType.Integer:
                    return token.Value<long>();
                case JTokenType.Boolean:
                    return token.Value<bool>();
                case JTokenType.String:
                    return token.Value<string>();
                default:
                    throw new FormatException($"[수치표] {table} 표에 읽을 수 없는 값({token.Type})이 있습니다.");
            }
        }
    }
}

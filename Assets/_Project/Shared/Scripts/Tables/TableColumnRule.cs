using System;
using System.Collections.Generic;
using System.Globalization;

namespace ProjectCE.Shared.Tables
{
    /// <summary>
    /// 시트 B1의 "[추출 지정 규칙]" 아래 한 줄(@column Name=...;Type=...;...)을 읽은 결과.
    /// </summary>
    public sealed class TableColumnRule
    {
        public string Name { get; private set; }
        public TableColumnType Type { get; private set; }
        public long? Minimum { get; private set; }
        public long? Maximum { get; private set; }

        /// <summary>AllowedValues=a|b|c. 비어 있으면 제한 없음.</summary>
        public IReadOnlyList<string> AllowedValues { get; private set; } = Array.Empty<string>();

        /// <summary>이 열의 값이 가리키는 다른 표의 이름(그 표의 ID).</summary>
        public string ReferenceTable { get; private set; }

        /// <summary>Optional=Y면 빈 칸을 허용하고 null로 내보냅니다.</summary>
        public bool Optional { get; private set; }

        /// <summary>x100, ms 같은 단위 표시. 값 변환은 하지 않고 정보로만 들고 있습니다.</summary>
        public string Unit { get; private set; }

        /// <summary>ZeroMeansNone=Y: 참조 열에서 0은 "없음"이라 참조 표에서 찾지 않습니다.</summary>
        public bool ZeroMeansNone { get; private set; }

        /// <summary>AllowKorean=Y: Text 열에 한글을 허용합니다. 없으면 코드가 찾는 키 열로 보고 한글을 막습니다.</summary>
        public bool AllowKorean { get; private set; }

        /// <summary>ID 열은 규칙 줄이 없어도 항상 있으므로 고정 규칙을 씁니다.</summary>
        public static TableColumnRule Id() => new TableColumnRule { Name = "ID", Type = TableColumnType.Integer, Minimum = 1 };

        /// <summary>
        /// "@column " 뒤의 "키=값;키=값" 부분을 읽습니다. 쓸 수 없는 규칙이면 null과 함께 이유를 problems에 넣고,
        /// 모르는 키처럼 무시해도 되는 것은 warnings에 넣습니다(기획이 새 키를 먼저 적어도 추출이 멈추지 않게).
        /// </summary>
        public static TableColumnRule Parse(string body, List<string> problems, List<string> warnings)
        {
            var rule = new TableColumnRule();
            var hasType = false;
            var badType = false;
            var seenKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var part in body.Split(';'))
            {
                var pair = part.Trim();
                if (pair.Length == 0) continue;
                var eq = pair.IndexOf('=');
                if (eq <= 0)
                {
                    problems.Add($"'{pair}'는 키=값 형태가 아닙니다.");
                    continue;
                }
                var key = pair.Substring(0, eq).Trim();
                var value = pair.Substring(eq + 1).Trim();
                if (!seenKeys.Add(key))
                {
                    problems.Add($"{key}가 한 줄에 두 번 있습니다.");
                    continue;
                }
                switch (key)
                {
                    case "Name":
                        rule.Name = value;
                        break;
                    case "Type":
                        if (value == "Integer") rule.Type = TableColumnType.Integer;
                        else if (value == "Text") rule.Type = TableColumnType.Text;
                        else if (value == "Flag") rule.Type = TableColumnType.Flag;
                        else
                        {
                            problems.Add($"Type '{value}'는 모릅니다. Integer, Text, Flag 중 하나여야 합니다.");
                            badType = true;
                            continue;
                        }
                        hasType = true;
                        break;
                    case "Minimum":
                        rule.Minimum = ParseLimit(key, value, problems);
                        break;
                    case "Maximum":
                        rule.Maximum = ParseLimit(key, value, problems);
                        break;
                    case "AllowedValues":
                        rule.AllowedValues = SplitAllowed(value);
                        break;
                    case "ReferenceTable":
                        rule.ReferenceTable = value;
                        break;
                    case "Optional":
                        rule.Optional = value == "Y";
                        break;
                    case "Unit":
                        rule.Unit = value;
                        break;
                    case "ZeroMeansNone":
                        rule.ZeroMeansNone = value == "Y";
                        break;
                    case "AllowKorean":
                        rule.AllowKorean = value == "Y";
                        break;
                    default:
                        warnings.Add($"규칙 키 '{key}'는 모르는 키라 무시합니다.");
                        break;
                }
            }

            if (string.IsNullOrEmpty(rule.Name)) problems.Add("Name이 없습니다.");
            if (!hasType && !badType) problems.Add("Type이 없습니다.");
            if (!string.IsNullOrEmpty(rule.ReferenceTable) && hasType && rule.Type != TableColumnType.Integer)
                problems.Add("ReferenceTable은 Type=Integer 열에만 쓸 수 있습니다(ID를 가리키므로).");
            if (rule.Minimum.HasValue && rule.Maximum.HasValue && rule.Minimum > rule.Maximum)
                problems.Add($"Minimum({rule.Minimum})이 Maximum({rule.Maximum})보다 큽니다.");
            return string.IsNullOrEmpty(rule.Name) || !hasType ? null : rule;
        }

        private static long? ParseLimit(string key, string value, List<string> problems)
        {
            if (long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n)) return n;
            problems.Add($"{key} '{value}'는 정수가 아닙니다.");
            return null;
        }

        private static string[] SplitAllowed(string value)
        {
            var list = new List<string>();
            foreach (var item in value.Split('|'))
            {
                var trimmed = item.Trim();
                if (trimmed.Length > 0) list.Add(trimmed);
            }
            return list.ToArray();
        }
    }
}

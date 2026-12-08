using System;
using System.Collections.Generic;
using System.Globalization;

namespace ProjectCE.Shared.Tables
{
    /// <summary>
    /// 기획 시트 한 장(칸 문자열의 2차원 배열)을 표로 읽습니다.
    /// 엑셀·구글 시트 어느 쪽에서 가져오든 칸 배열만 넘기면 같은 규칙으로 읽히게, 파일 형식은 모릅니다.
    /// 시트 모양:
    ///   1행 B: 설명 + "[추출 지정 규칙]" 아래 "@column Name=..;Type=..;.." 줄들
    ///   2행 B: "JSON,설명" (첫 쉼표 앞이 내보내기 형식)
    ///   3·4행: 역할·의도 (읽지 않음)
    ///   5행 B: 내보내지 않는 열 이름들 (쉼표로 구분, 예: "Name, Note")
    ///   6행: 머리글(A6 = ID), 7행부터 데이터. A열(ID)이 처음 비는 행에서 표가 끝납니다.
    /// 필수 칸(Optional=Y가 아닌 칸)이 비어 있으면 "미정 값"으로 보고 null로 내보내며 경고만 합니다.
    /// 시연·제출용으로 뽑을 때는 strict를 켜서 미정 값도 오류로 막습니다(기획 README 12-07 합의).
    /// </summary>
    public static class SheetTableParser
    {
        public const string RulesMarker = "[추출 지정 규칙]";
        public const string ColumnPrefix = "@column";
        public const string ExportFormat = "JSON";

        // 시트에 보이는 행 번호(1부터).
        private const int RulesRow = 1;
        private const int FormatRow = 2;
        private const int ExcludedRow = 5;
        private const int HeaderRow = 6;
        private const int FirstDataRow = 7;

        /// <summary>
        /// 시트 한 장을 읽습니다. 내보내기 대상이 아니거나(B2가 JSON이 아님) 오류가 있으면 null.
        /// 오류·경고는 issues에 쌓입니다.
        /// </summary>
        /// <param name="cells">cells[행][열], 0부터. 비어 있는 칸은 null이나 ""이어도 되고, 행 길이가 달라도 됩니다.</param>
        /// <param name="strict">true면 미정 값(비어 있는 필수 칸)도 오류로 막습니다.</param>
        public static SheetTable Parse(string sheetName, IReadOnlyList<IReadOnlyList<string>> cells, List<TableIssue> issues, bool strict = false)
        {
            var errorsBefore = CountErrors(issues);
            void Error(int row, string column, string message) => issues.Add(new TableIssue(true, sheetName, row, column, message));
            void Warn(int row, string column, string message) => issues.Add(new TableIssue(false, sheetName, row, column, message));

            var format = Cell(cells, FormatRow, 1);
            var comma = format.IndexOf(',');
            var description = comma >= 0 ? format.Substring(comma + 1).Trim() : "";
            format = (comma >= 0 ? format.Substring(0, comma) : format).Trim();
            if (!string.Equals(format, ExportFormat, StringComparison.OrdinalIgnoreCase))
            {
                // README처럼 A1이 "규칙"이 아닌 안내용 시트는 표가 아니므로 조용히 넘어갑니다.
                if (Cell(cells, RulesRow, 0) != "규칙") return null;
                Warn(FormatRow, null, $"기능 칸이 '{ExportFormat},...'이 아니라서 내보내지 않습니다. (지금 값: '{format}')");
                return null;
            }

            var rules = ParseRules(Cell(cells, RulesRow, 1), message => Error(RulesRow, null, message), message => Warn(RulesRow, null, message));
            var excluded = new HashSet<string>(StringComparer.Ordinal);
            foreach (var name in Cell(cells, ExcludedRow, 1).Split(','))
            {
                var trimmed = name.Trim();
                if (trimmed.Length > 0) excluded.Add(trimmed);
            }

            // 머리글: 내보낼 열의 (규칙, 칸 번호)를 머리글 순서대로 모읍니다. ID가 맨 앞.
            var columns = new List<TableColumnRule>();
            var columnIndex = new List<int>();
            var headerSeen = new HashSet<string>(StringComparer.Ordinal);
            var header = RowAt(cells, HeaderRow);
            var idIndex = -1;
            for (var c = 0; c < header.Count; c++)
            {
                var name = (header[c] ?? "").Trim();
                if (name.Length == 0) continue;
                if (!headerSeen.Add(name))
                {
                    Error(HeaderRow, name, "머리글에 같은 열 이름이 두 번 있습니다.");
                    continue;
                }
                if (name == "ID")
                {
                    idIndex = c;
                    continue;
                }
                if (excluded.Contains(name)) continue;
                if (!rules.TryGetValue(name, out var rule))
                {
                    Error(HeaderRow, name, $"이 열의 @column 규칙이 없습니다. 내보내지 않을 열이면 5행 비고에 이름을 적어 주세요.");
                    continue;
                }
                columns.Add(rule);
                columnIndex.Add(c);
            }
            if (idIndex < 0) Error(HeaderRow, "ID", "머리글에 ID 열이 없습니다.");
            else if (idIndex != 0) Error(HeaderRow, "ID", $"ID 열은 A6에 있어야 합니다. (지금 {ColumnLetter(idIndex)}6)");
            foreach (var name in rules.Keys)
            {
                if (!headerSeen.Contains(name)) Error(RulesRow, name, "규칙은 있는데 머리글에 이 열이 없습니다.");
                else if (excluded.Contains(name)) Warn(ExcludedRow, name, "규칙이 있지만 비고에 있어 내보내지 않습니다.");
            }
            if (CountErrors(issues) > errorsBefore) return null;

            columns.Insert(0, TableColumnRule.Id());
            columnIndex.Insert(0, idIndex);

            // 머리글이 빈 열에 값이 있으면 병합 머리글이나 이름 빠진 열일 수 있어 막습니다(조용히 빠지면 못 알아챔).
            var namedColumns = new HashSet<int>();
            for (var c = 0; c < header.Count; c++)
                if ((header[c] ?? "").Trim().Length > 0) namedColumns.Add(c);
            var reportedBlankHeader = new HashSet<int>();

            var rows = new List<SheetTableRow>();
            var missing = new Dictionary<string, List<int>>(StringComparer.Ordinal);
            var r = FirstDataRow;
            for (; r <= cells.Count; r++)
            {
                var line = RowAt(cells, r);
                var idText = Cell(line, idIndex);
                if (idText.Length == 0) break; // ID 열이 처음 비는 행 = 표의 끝

                for (var c = 0; c < line.Count; c++)
                {
                    if (namedColumns.Contains(c) || Cell(line, c).Length == 0 || !reportedBlankHeader.Add(c)) continue;
                    Error(r, null, $"{ColumnLetter(c)}{r}에 값이 있는데 {ColumnLetter(c)}6 머리글이 비어 있습니다. 열 이름을 적거나(내보내지 않으려면 5행 비고에도) 값을 지워 주세요.");
                }

                var values = new Dictionary<string, object>(StringComparer.Ordinal);
                var rowOk = true;
                for (var i = 0; i < columns.Count; i++)
                {
                    var rule = columns[i];
                    var text = Cell(line, columnIndex[i]);
                    if (text.Length == 0 && !rule.Optional && rule.Name != "ID")
                    {
                        // 노란 칸(기획 미정)일 수 있어서 평소엔 null로 두고 경고만 모아 둡니다.
                        if (!missing.TryGetValue(rule.Name, out var list)) missing[rule.Name] = list = new List<int>();
                        list.Add(r);
                        values[rule.Name] = null;
                        continue;
                    }
                    if (TryReadValue(rule, text, out var value, out var problem)) values[rule.Name] = value;
                    else
                    {
                        Error(r, rule.Name, problem);
                        rowOk = false;
                    }
                }
                if (rowOk) rows.Add(new SheetTableRow((long)values["ID"], r, values));
            }

            // 표가 끝난 뒤에 값이 또 있으면 ID 빈칸 때문에 아래 행이 빠진 것일 수 있어 알려 줍니다.
            for (var after = r + 1; after <= cells.Count; after++)
            {
                var line = RowAt(cells, after);
                if (Cell(line, idIndex).Length == 0) continue;
                Warn(r, "ID", $"ID가 빈 {r}행에서 표가 끝났는데 {after}행에 ID가 또 있습니다. 중간 빈 행을 지우지 않으면 그 아래는 읽지 않습니다.");
                break;
            }

            foreach (var pair in missing)
            {
                var message = $"미정 값(빈 칸) {pair.Value.Count}개: {string.Join(", ", pair.Value.ConvertAll(n => n + "행"))}. " +
                              (strict ? "시연·제출용 추출이라 막습니다." : "null로 내보냅니다. 비워도 되는 열이면 규칙에 Optional=Y를 적어 주세요.");
                issues.Add(new TableIssue(strict, sheetName, pair.Value[0], pair.Key, message));
            }

            if (CountErrors(issues) > errorsBefore) return null;
            if (rows.Count == 0) Warn(FirstDataRow, null, "데이터 행이 하나도 없습니다.");
            return new SheetTable(sheetName, ExportFormat, columns, rows, description);
        }

        /// <summary>B1 칸에서 "[추출 지정 규칙]" 아래의 @column 줄들을 열 이름 → 규칙으로 읽습니다.</summary>
        public static Dictionary<string, TableColumnRule> ParseRules(string text, Action<string> error, Action<string> warn)
        {
            var rules = new Dictionary<string, TableColumnRule>(StringComparer.Ordinal);
            var marker = text.IndexOf(RulesMarker, StringComparison.Ordinal);
            if (marker < 0)
            {
                error($"규칙 칸에 '{RulesMarker}'가 없습니다.");
                return rules;
            }

            var lines = text.Substring(marker + RulesMarker.Length).Replace("\r", "").Split('\n');
            foreach (var raw in lines)
            {
                var line = raw.Trim();
                if (!line.StartsWith(ColumnPrefix, StringComparison.Ordinal)) continue;
                var problems = new List<string>();
                var warnings = new List<string>();
                var rule = TableColumnRule.Parse(line.Substring(ColumnPrefix.Length), problems, warnings);
                foreach (var problem in problems) error($"'{line}': {problem}");
                foreach (var warning in warnings) warn($"'{line}': {warning}");
                if (rule == null) continue;
                if (rule.Name == "ID") error("ID 열은 규칙을 따로 적지 않습니다(항상 1 이상의 정수).");
                else if (rules.ContainsKey(rule.Name)) error($"'{rule.Name}' 열의 규칙이 두 번 있습니다.");
                else rules.Add(rule.Name, rule);
            }
            if (rules.Count == 0) error("@column 규칙이 하나도 없습니다.");
            return rules;
        }

        /// <summary>칸 문자열 하나를 규칙에 맞춰 값으로 바꿉니다. Integer → long, Text → string, Flag → bool, 빈 Optional → null.</summary>
        public static bool TryReadValue(TableColumnRule rule, string text, out object value, out string problem)
        {
            value = null;
            problem = null;
            text = (text ?? "").Trim();
            if (text.Length == 0)
            {
                if (rule.Optional) return true;
                problem = "빈 칸입니다. 비워도 되는 열이면 규칙에 Optional=Y를 적어 주세요.";
                return false;
            }

            if (rule.Type == TableColumnType.Integer)
            {
                if (!TryParseInteger(text, out var n))
                {
                    problem = $"'{text}'는 정수가 아닙니다.";
                    return false;
                }
                // 게임 코드는 int로 읽으므로 그 범위를 넘으면 여기서 막습니다(읽을 때 터지지 않게).
                if (n < int.MinValue || n > int.MaxValue)
                {
                    problem = $"{n}은 정수 범위(-2147483648 ~ 2147483647)를 넘습니다.";
                    return false;
                }
                if (rule.Minimum.HasValue && n < rule.Minimum.Value)
                {
                    problem = $"{n}은 최소값 {rule.Minimum.Value}보다 작습니다.";
                    return false;
                }
                if (rule.Maximum.HasValue && n > rule.Maximum.Value)
                {
                    problem = $"{n}은 최대값 {rule.Maximum.Value}보다 큽니다.";
                    return false;
                }
                if (!IsAllowed(rule, n.ToString(CultureInfo.InvariantCulture), out problem)) return false;
                value = n;
                return true;
            }

            if (rule.Type == TableColumnType.Flag)
            {
                var upper = text.ToUpperInvariant();
                string flag;
                if (upper == "Y" || upper == "TRUE") flag = "Y";
                else if (upper == "N" || upper == "FALSE") flag = "N";
                else
                {
                    problem = $"'{text}'는 Y/N이 아닙니다.";
                    return false;
                }
                if (!IsAllowed(rule, flag, out problem)) return false;
                value = flag == "Y";
                return true;
            }

            if (!rule.AllowKorean && ContainsHangul(text))
            {
                problem = $"'{text}'에 한글이 있습니다. 코드가 찾는 값이라 영문으로 적거나, 한글이 들어가는 열이면 규칙에 AllowKorean=Y를 적어 주세요.";
                return false;
            }
            if (!IsAllowed(rule, text, out problem)) return false;
            value = text;
            return true;
        }

        private static bool ContainsHangul(string text)
        {
            foreach (var ch in text)
                if ((ch >= '\uAC00' && ch <= '\uD7A3') || (ch >= '\u1100' && ch <= '\u11FF') || (ch >= '\u3130' && ch <= '\u318F')) return true;
            return false;
        }

        // 드라이브에서 저장하면 정수가 "2001.0"처럼 올 때가 있어서, 소수점 아래가 모두 0일 때만 정수로 받습니다.
        // 반올림하는 숫자 변환을 거치지 않고 글자 그대로 판단해, 1E-40 같은 값이 0으로 바뀌어 통과하지 않게 합니다.
        private static bool TryParseInteger(string text, out long value)
        {
            value = 0;
            var dot = text.IndexOf('.');
            var whole = dot >= 0 ? text.Substring(0, dot) : text;
            if (dot >= 0)
                for (var i = dot + 1; i < text.Length; i++)
                    if (text[i] != '0') return false;
            if (whole.Length == 0 || whole == "+" || whole == "-") return false;
            for (var i = 0; i < whole.Length; i++)
                if (!(char.IsDigit(whole[i]) && whole[i] < 128) && !(i == 0 && (whole[i] == '+' || whole[i] == '-'))) return false;
            return long.TryParse(whole, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
        }

        /// <summary>0부터 센 열 번호를 엑셀 열 글자로(0 → A, 26 → AA).</summary>
        public static string ColumnLetter(int index)
        {
            var s = "";
            for (var n = index + 1; n > 0; n = (n - 1) / 26) s = (char)('A' + (n - 1) % 26) + s;
            return s;
        }

        private static bool IsAllowed(TableColumnRule rule, string text, out string problem)
        {
            problem = null;
            if (rule.AllowedValues.Count == 0) return true;
            foreach (var allowed in rule.AllowedValues)
                if (string.Equals(allowed, text, StringComparison.Ordinal)) return true;
            problem = $"'{text}'는 허용 값({string.Join("|", rule.AllowedValues)})이 아닙니다.";
            return false;
        }

        private static IReadOnlyList<string> RowAt(IReadOnlyList<IReadOnlyList<string>> cells, int sheetRow) =>
            sheetRow - 1 < cells.Count ? cells[sheetRow - 1] ?? Array.Empty<string>() : Array.Empty<string>();

        private static string Cell(IReadOnlyList<IReadOnlyList<string>> cells, int sheetRow, int column) => Cell(RowAt(cells, sheetRow), column);

        private static string Cell(IReadOnlyList<string> row, int column) =>
            column >= 0 && column < row.Count ? (row[column] ?? "").Trim() : "";

        private static int CountErrors(List<TableIssue> issues)
        {
            var count = 0;
            foreach (var issue in issues) if (issue.IsError) count++;
            return count;
        }
    }
}

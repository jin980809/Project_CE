using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ProjectCE.Shared.Tables
{
    /// <summary>
    /// 표를 JSON 문자열로 씁니다. Unity·서버 양쪽에서 같은 결과가 나오도록 외부 라이브러리 없이 직접 씁니다.
    /// 모양은 기존 Data/Tables와 같은 {"table": 이름, "rows": [...]}이고, 행마다 한 줄이라 git diff로 바뀐 행이 바로 보입니다.
    /// 열 이름은 시트 머리글 그대로, 빈 칸은 null, Flag는 true/false입니다.
    /// </summary>
    public static class SheetTableJson
    {
        public static string Write(SheetTable table)
        {
            var sb = new StringBuilder();
            sb.Append("{\n  \"table\": ");
            AppendString(sb, table.Name);
            sb.Append(",\n  \"rows\": [");
            for (var r = 0; r < table.Rows.Count; r++)
            {
                sb.Append(r == 0 ? "\n    { " : ",\n    { ");
                var values = table.Rows[r].Values;
                for (var c = 0; c < table.Columns.Count; c++)
                {
                    var name = table.Columns[c].Name;
                    if (c > 0) sb.Append(", ");
                    AppendString(sb, name);
                    sb.Append(": ");
                    AppendValue(sb, values.TryGetValue(name, out var v) ? v : null);
                }
                sb.Append(" }");
            }
            sb.Append(table.Rows.Count > 0 ? "\n  ]\n}\n" : "]\n}\n");
            return sb.ToString();
        }

        private static void AppendValue(StringBuilder sb, object value)
        {
            if (value == null) sb.Append("null");
            else if (value is long n) sb.Append(n.ToString(CultureInfo.InvariantCulture));
            else if (value is bool b) sb.Append(b ? "true" : "false");
            else AppendString(sb, value.ToString());
        }

        private static void AppendString(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (var ch in s)
            {
                switch (ch)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (ch < 0x20) sb.Append("\\u").Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(ch);
                        break;
                }
            }
            sb.Append('"');
        }
    }
}

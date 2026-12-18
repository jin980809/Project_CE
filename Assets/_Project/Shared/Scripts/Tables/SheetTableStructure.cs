using System;
using System.Collections.Generic;

namespace ProjectCE.Shared.Tables
{
    /// <summary>
    /// 표의 "구조"를 글자 줄로 적은 것. 자동 생성 코드가 기대하는 것(표, 열과 그 종류, GlobalConfig의 Key)만 담고 숫자 값은 담지 않습니다.
    /// 새 표가 예전 빌드의 구조를 모두 갖고 있으면 그 빌드에서도 읽을 수 있습니다.
    /// 그래서 열이나 시트가 늘기만 하면 예전 빌드도 새 값을 받고, 지워지거나 종류가 바뀌면 받지 않습니다.
    /// </summary>
    public static class SheetTableStructure
    {
        private const string ConfigTable = "GlobalConfig";
        private const string ConfigKey = "Key";

        public static List<string> Describe(IEnumerable<SheetTable> tables)
        {
            var lines = new List<string>();
            foreach (var table in tables)
            {
                lines.Add(table.Name);
                foreach (var c in table.Columns)
                    lines.Add($"{table.Name}.{c.Name}:{c.Type}{(c.Optional ? "?" : "")}" +
                              (string.IsNullOrEmpty(c.Unit) ? "" : " " + c.Unit) +
                              (string.IsNullOrEmpty(c.ReferenceTable) ? "" : " ->" + c.ReferenceTable));
                if (table.Name != ConfigTable) continue;
                foreach (var row in table.Rows)
                    if (row.Values.TryGetValue(ConfigKey, out var key) && key is string text) lines.Add($"{ConfigTable}#{text}");
            }
            lines.Sort(StringComparer.Ordinal);
            return lines;
        }

        /// <summary>needed 구조를 기대하는 빌드가 offered 구조의 표를 읽을 수 있는지.</summary>
        public static bool IsCompatible(IEnumerable<string> needed, IEnumerable<string> offered) =>
            new HashSet<string>(offered, StringComparer.Ordinal).IsSupersetOf(needed);
    }
}

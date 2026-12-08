using System;
using System.Collections.Generic;

namespace ProjectCE.Shared.Tables
{
    /// <summary>
    /// 여러 표를 함께 봐야 알 수 있는 규칙을 검사합니다.
    /// - 표 이름 중복
    /// - ID는 모든 표를 통틀어 하나 (기획 합의: 표가 달라도 ID가 겹치지 않음)
    /// - ReferenceTable 열의 값이 그 표에 있는 ID인지
    /// </summary>
    public static class SheetTableValidator
    {
        public static void Validate(IReadOnlyList<SheetTable> tables, List<TableIssue> issues)
        {
            var byName = new Dictionary<string, SheetTable>(StringComparer.Ordinal);
            foreach (var table in tables)
            {
                if (byName.ContainsKey(table.Name)) issues.Add(new TableIssue(true, table.Name, 0, null, "같은 이름의 표(시트)가 두 개 있습니다."));
                else byName.Add(table.Name, table);
            }

            var owner = new Dictionary<long, (string Table, int Row)>();
            foreach (var table in tables)
            {
                foreach (var row in table.Rows)
                {
                    if (owner.TryGetValue(row.Id, out var first))
                        issues.Add(new TableIssue(true, table.Name, row.SheetRow, "ID", $"ID {row.Id}가 이미 {first.Table} {first.Row}행에 있습니다. ID는 모든 표를 통틀어 겹치면 안 됩니다."));
                    else owner.Add(row.Id, (table.Name, row.SheetRow));
                }
            }

            foreach (var table in tables)
            {
                foreach (var column in table.Columns)
                {
                    if (string.IsNullOrEmpty(column.ReferenceTable)) continue;
                    if (!byName.TryGetValue(column.ReferenceTable, out var target))
                    {
                        // 아직 만들지 않은 표(예: Language)를 가리킬 수 있어서 막지는 않습니다.
                        issues.Add(new TableIssue(false, table.Name, 0, column.Name, $"참조하는 표 '{column.ReferenceTable}'가 없어 값을 확인하지 못했습니다."));
                        continue;
                    }

                    var ids = new HashSet<long>();
                    foreach (var row in target.Rows) ids.Add(row.Id);
                    foreach (var row in table.Rows)
                    {
                        if (!(row.Values[column.Name] is long id)) continue;
                        if (id == 0 && column.ZeroMeansNone) continue; // 0 = 없음
                        if (!ids.Contains(id))
                            issues.Add(new TableIssue(true, table.Name, row.SheetRow, column.Name, $"{id}는 {target.Name} 표에 없는 ID입니다."));
                    }
                }
            }
        }
    }
}

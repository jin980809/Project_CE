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
        /// <param name="strict">true면(시연·제출용) 아직 없는 표를 가리키는 ReferenceTable도 오류로 막습니다.</param>
        public static void Validate(IReadOnlyList<SheetTable> tables, List<TableIssue> issues, bool strict = false)
        {
            // 표 이름은 파일 이름(Loot.json, LootRow.cs)이 되는데 Windows는 대소문자를 구분하지 않아서, 대소문자만 다른 이름도 같은 이름으로 봅니다.
            var byName = new Dictionary<string, SheetTable>(StringComparer.OrdinalIgnoreCase);
            foreach (var table in tables)
            {
                if (byName.TryGetValue(table.Name, out var same))
                    issues.Add(new TableIssue(true, table.Name, 0, null, same.Name == table.Name
                        ? "같은 이름의 표(시트)가 두 개 있습니다."
                        : $"'{same.Name}' 표와 대소문자만 다릅니다. 파일 이름이 겹치므로 이름을 바꿔 주세요."));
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
                    if (!byName.TryGetValue(column.ReferenceTable, out var target) || target.Name != column.ReferenceTable)
                    {
                        // 기획이 아직 만들지 않은 표를 가리킬 수 있어서 평소엔 경고만 하고, 제출용 추출에서는 막습니다.
                        issues.Add(new TableIssue(strict, table.Name, 0, column.Name, $"참조하는 표 '{column.ReferenceTable}'가 없어 값을 확인하지 못했습니다. 표 이름 오타인지 확인해 주세요."));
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

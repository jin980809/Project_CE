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

    /// <summary>
    /// 기획이 곧 지울 표·열·GlobalConfig Key(12-22 전달 문서 4장). 여기 적으면 생성 코드와 구조 목록에서 빠져서,
    /// 시트에서 지우기 전 표와 지운 뒤 표를 이 빌드가 모두 받을 수 있다. JSON에는 시트에 있는 동안 그대로 남는다.
    /// 시트에서 실제로 지워지고 다시 가져온 뒤에는 그 줄을 여기서도 지운다.
    /// </summary>
    public static class SheetTableRetired
    {
        /// <summary>"표", "표.열", "GlobalConfig#Key".</summary>
        public static readonly IReadOnlyCollection<string> Names = new HashSet<string>(StringComparer.Ordinal)
        {
            "Workbench",
            "Animal.PinATKPerSec",
            "Buildable.NeedHammer",
            "GlobalConfig#PlayerMaxMvp",
            "GlobalConfig#StartShelterCount",
            "GlobalConfig#WorkbenchMaxLevel",
            "GlobalConfig#CaptainCareFood",
            "GlobalConfig#CaptainCareWater",
            "GlobalConfig#FuelCanSmall",
            "GlobalConfig#FuelCanBigTree",
            "GlobalConfig#FuelCanBoar",
            "GlobalConfig#FuelCanWolf",
            "GlobalConfig#FuelCanCliff",
            "GlobalConfig#ReviveCampfireRadius",
            "GlobalConfig#SeaWaterHydrationLoss",
        };

        /// <summary>곧 지울 것을 뺀 표 목록. 원래 표는 바꾸지 않는다.</summary>
        public static List<SheetTable> Without(IEnumerable<SheetTable> tables)
        {
            var retired = (HashSet<string>)Names;
            var result = new List<SheetTable>();
            foreach (var table in tables)
            {
                if (retired.Contains(table.Name)) continue;
                var columns = new List<TableColumnRule>();
                foreach (var column in table.Columns)
                    if (!retired.Contains(table.Name + "." + column.Name)) columns.Add(column);
                var rows = new List<SheetTableRow>();
                foreach (var row in table.Rows)
                    if (!(row.Values.TryGetValue("Key", out var key) && retired.Contains(table.Name + "#" + key))) rows.Add(row);
                result.Add(new SheetTable(table.Name, table.Format, columns, rows, table.Description));
            }
            return result;
        }
    }
}

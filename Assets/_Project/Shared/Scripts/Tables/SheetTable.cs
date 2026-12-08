using System.Collections.Generic;

namespace ProjectCE.Shared.Tables
{
    /// <summary>
    /// 기획 시트 한 장을 읽은 결과. 시트 이름이 곧 표 이름입니다.
    /// </summary>
    public sealed class SheetTable
    {
        public SheetTable(string name, string format, IReadOnlyList<TableColumnRule> columns, IReadOnlyList<SheetTableRow> rows, string description = "")
        {
            Description = description ?? "";
            Name = name;
            Format = format;
            Columns = columns;
            Rows = rows;
        }

        public string Name { get; }

        /// <summary>B2 "기능" 칸의 첫 쉼표 뒤 설명 문장. 자동 생성 클래스의 주석에 씁니다.</summary>
        public string Description { get; }

        /// <summary>B2 "기능" 칸의 첫 쉼표 앞(예: JSON).</summary>
        public string Format { get; }

        /// <summary>내보내는 열. 첫 번째는 항상 ID이고, 나머지는 시트 머리글 순서입니다.</summary>
        public IReadOnlyList<TableColumnRule> Columns { get; }

        public IReadOnlyList<SheetTableRow> Rows { get; }
    }
}

using System.Collections.Generic;

namespace ProjectCE.Shared.Tables
{
    /// <summary>표의 데이터 한 행. 값은 Integer 열이면 long, Text 열이면 string, Flag 열이면 bool, 빈 칸이면 null.</summary>
    public sealed class SheetTableRow
    {
        public SheetTableRow(long id, int sheetRow, Dictionary<string, object> values)
        {
            Id = id;
            SheetRow = sheetRow;
            Values = values;
        }

        public long Id { get; }

        /// <summary>시트에 보이는 행 번호(1부터). 오류 메시지용.</summary>
        public int SheetRow { get; }

        /// <summary>열 이름 → 값. 내보내는 열(ID 포함)만 들어 있습니다.</summary>
        public IReadOnlyDictionary<string, object> Values { get; }
    }
}

namespace ProjectCE.Shared.Tables
{
    /// <summary>
    /// 표를 읽다 나온 오류·경고 하나. 기획자가 시트에서 바로 찾아갈 수 있게 시트 이름과 행 번호(1부터, 시트에 보이는 번호)를 같이 남깁니다.
    /// </summary>
    public sealed class TableIssue
    {
        public TableIssue(bool isError, string table, int row, string column, string message)
        {
            IsError = isError;
            Table = table;
            Row = row;
            Column = column;
            Message = message;
        }

        public bool IsError { get; }
        public string Table { get; }

        /// <summary>시트의 행 번호. 표 전체에 대한 문제면 0.</summary>
        public int Row { get; }

        /// <summary>열 이름. 행 전체에 대한 문제면 null.</summary>
        public string Column { get; }

        public string Message { get; }

        public override string ToString()
        {
            var where = Table;
            if (Row > 0) where += $" {Row}행";
            if (!string.IsNullOrEmpty(Column)) where += $" {Column}";
            return $"[{(IsError ? "오류" : "경고")}] {where}: {Message}";
        }
    }
}

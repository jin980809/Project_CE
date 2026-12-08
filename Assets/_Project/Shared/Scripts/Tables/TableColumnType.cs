namespace ProjectCE.Shared.Tables
{
    /// <summary>기획 시트 @column 규칙의 Type 값.</summary>
    public enum TableColumnType
    {
        Integer,
        Text,

        /// <summary>Y/N 칸. JSON에는 true/false로 나갑니다.</summary>
        Flag,
    }
}

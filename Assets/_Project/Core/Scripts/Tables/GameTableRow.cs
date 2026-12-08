using System;
using System.Collections.Generic;
using System.Globalization;

namespace ProjectCE.Core
{
    /// <summary>
    /// 기획 표의 한 행. 열 이름은 기획 시트 머리글 그대로입니다(예: "ChangePerMin").
    /// 값이 비어 있으면(기획 미정) Int·Text 등은 오류를 내고, ...OrNull은 null을 줍니다.
    /// </summary>
    public sealed class GameTableRow
    {
        private readonly Dictionary<string, object> _values;

        internal GameTableRow(GameTableSet set, string table, long id, Dictionary<string, object> values)
        {
            Set = set;
            Table = table;
            Id = id;
            _values = values;
        }

        /// <summary>이 행이 들어 있는 표 묶음. 자동 생성 코드가 참조 칸(SurvivalStatID 등)을 같은 버전 안에서 찾을 때 씁니다.</summary>
        internal GameTableSet Set { get; }

        /// <summary>이 행이 들어 있는 표 이름(예: "SurvivalStat").</summary>
        public string Table { get; }

        public long Id { get; }

        /// <summary>열 이름 목록. 디버그 표시용.</summary>
        public IEnumerable<string> Columns => _values.Keys;

        public bool Has(string column) => _values.ContainsKey(column);

        /// <summary>정수 값. 비어 있으면 오류.</summary>
        public int Int(string column) => IntOrNull(column) ?? throw Empty(column, nameof(IntOrNull));

        public int? IntOrNull(string column)
        {
            var value = Get(column);
            if (value == null) return null;
            if (value is long n)
            {
                if (n < int.MinValue || n > int.MaxValue)
                    throw new OverflowException($"[수치표] {Table} {Id}의 {column} 값 {n}이 int 범위를 넘습니다.");
                return (int)n;
            }
            throw WrongType(column, "정수", value);
        }

        /// <summary>
        /// x100으로 적힌 값을 실제 값으로(500 → 5.0). 기획 단위 규칙상 소수가 나올 수 있는 값은 모두 x100으로 저장합니다.
        /// ID·개수·ms 시간 열에는 쓰지 않습니다(그대로 Int).
        /// </summary>
        public float Scaled(string column) => Int(column) / 100f;

        public float? ScaledOrNull(string column)
        {
            var n = IntOrNull(column);
            return n.HasValue ? n.Value / 100f : (float?)null;
        }

        /// <summary>글자 값. 비어 있으면 오류.</summary>
        public string Text(string column) => TextOrNull(column) ?? throw Empty(column, nameof(TextOrNull));

        public string TextOrNull(string column)
        {
            var value = Get(column);
            if (value == null) return null;
            if (value is string s) return s;
            throw WrongType(column, "글자", value);
        }

        /// <summary>Y/N 값. 비어 있으면 오류.</summary>
        public bool Flag(string column) => FlagOrNull(column) ?? throw Empty(column, nameof(FlagOrNull));

        public bool? FlagOrNull(string column)
        {
            var value = Get(column);
            if (value == null) return null;
            if (value is bool b) return b;
            throw WrongType(column, "Y/N", value);
        }

        public override string ToString() => $"{Table} {Id}";

        private object Get(string column)
        {
            if (_values.TryGetValue(column, out var value)) return value;
            throw new KeyNotFoundException($"[수치표] {Table} 표에 '{column}' 열이 없습니다. 있는 열: {string.Join(", ", _values.Keys)}");
        }

        private InvalidOperationException Empty(string column, string orNull) =>
            new InvalidOperationException($"[수치표] {Table} {Id}의 {column} 칸이 비어 있습니다(기획 미정). 비어 있을 수 있으면 {orNull}로 읽고 기본값을 정해 주세요.");

        private InvalidOperationException WrongType(string column, string expected, object value) =>
            new InvalidOperationException($"[수치표] {Table} {Id}의 {column}는 {expected} 칸이 아닙니다. (값: {Convert.ToString(value, CultureInfo.InvariantCulture)})");
    }
}

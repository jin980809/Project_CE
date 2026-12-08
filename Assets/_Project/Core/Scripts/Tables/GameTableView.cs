using System;
using System.Collections;
using System.Collections.Generic;

namespace ProjectCE.Core
{
    /// <summary>
    /// 표 하나를 자동 생성 행 클래스(예: SurvivalStatRow)로 보여 줍니다. Tables.SurvivalStat 같은 입구가 이 타입입니다.
    ///   var row = Tables.SurvivalStat[2003];            // ID로 찾기
    ///   foreach (var debuff in Tables.SurvivalDebuff) // 표 전체
    /// GameTables의 표 묶음이 바뀌면(서버 배포본 등) 다음에 쓸 때 새 묶음으로 다시 만듭니다.
    /// </summary>
    public sealed class GameTableView<T> : IEnumerable<T> where T : class
    {
        private readonly Func<GameTableRow, T> _wrap;
        private GameTableSet _set;
        private Dictionary<long, T> _byId;
        private List<T> _all;

        public GameTableView(string table, Func<GameTableRow, T> wrap)
        {
            Name = table;
            _wrap = wrap;
        }

        /// <summary>표 이름(시트 이름).</summary>
        public string Name { get; }

        /// <summary>ID로 행을 찾습니다. 이 표에 없는 ID면 오류.</summary>
        public T this[long id]
        {
            get
            {
                Ensure();
                return _byId.TryGetValue(id, out var row) ? row : throw new KeyNotFoundException($"[수치표] {Name} 표에 ID {id}가 없습니다.");
            }
        }

        public bool TryGet(long id, out T row)
        {
            Ensure();
            return _byId.TryGetValue(id, out row);
        }

        /// <summary>시트 순서 그대로의 모든 행.</summary>
        public IReadOnlyList<T> All
        {
            get
            {
                Ensure();
                return _all;
            }
        }

        public int Count => All.Count;

        public IEnumerator<T> GetEnumerator() => All.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        private void Ensure()
        {
            var set = GameTables.Current;
            if (ReferenceEquals(set, _set)) return;
            var rows = set.Rows(Name);
            var byId = new Dictionary<long, T>(rows.Count);
            var all = new List<T>(rows.Count);
            foreach (var source in rows)
            {
                var row = _wrap(source);
                byId[source.Id] = row;
                all.Add(row);
            }
            _byId = byId;
            _all = all;
            _set = set;
        }
    }
}

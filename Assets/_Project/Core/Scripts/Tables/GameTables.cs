using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 기획 수치표(데이터 테이블)를 꺼내 쓰는 창구. 기획 표에 있는 수치는 SO나 코드 상수 대신 여기서 읽습니다.
    ///
    ///   var fullness = GameTables.Row(2001);              // ID는 모든 표를 통틀어 하나라 ID만으로 찾음
    ///   float perMin = fullness.Scaled("ChangePerMin");   // x100 값 → 실제 값 (500 → 5.0)
    ///   int? warm = fullness.IntOrNull("WarmPerMin");     // 빈 칸(기획 미정)이면 null
    ///   foreach (var row in GameTables.Rows("SurvivalDebuff")) ...
    ///   int slots = GameTables.Config("InventoryBaseSlots");
    ///   string name = GameTables.Text(30001);             // Language 표 → "포만감"
    ///
    /// 처음 쓸 때 빌드에 들어 있는 기본 표(Resources/SheetTables/*.json, 에디터 메뉴 "기획 시트 가져오기"가 만듦)를 한 번 읽어 메모리에 둡니다.
    /// 나중에 서버가 섬마다 표 버전을 내려주면 Use()로 메모리 표만 바꿉니다. 부르는 쪽 코드는 표가 어디서 왔든 같습니다.
    /// 메인 스레드에서 처음 불러 주세요(Resources를 씀).
    /// </summary>
    public static class GameTables
    {
        /// <summary>Resources 안의 폴더 이름. 기본 표 JSON이 여기에 있습니다.</summary>
        public const string ResourceFolder = "SheetTables";
        public const string BuiltinVersion = "builtin";

        private static GameTableSet _current;

        /// <summary>지금 쓰는 표 묶음. 처음 부를 때 기본 표를 읽습니다.</summary>
        public static GameTableSet Current => _current ?? (_current = LoadBuiltinCached());

        private static GameTableSet _builtin;

        // 빌드 기본본은 바뀌지 않으므로 한 번 읽어 두고, Use에서 "빠진 표가 없는지" 비교할 때도 씁니다.
        private static GameTableSet LoadBuiltinCached() => _builtin ?? (_builtin = LoadBuiltin());

        /// <summary>지금 쓰는 표의 버전. 빌드 기본본이면 "builtin". 세이브의 tableVersion에 넣을 값.</summary>
        public static string Version => Current.Version;

        /// <summary>표 묶음이 바뀌면 알립니다(예: 서버 배포본으로 교체). 값을 캐시해 둔 쪽은 다시 읽으면 됩니다.</summary>
        public static event Action Changed;

        public static GameTableRow Row(long id) => Current.Row(id);

        public static bool TryRow(long id, out GameTableRow row) => Current.TryRow(id, out row);

        public static IReadOnlyList<GameTableRow> Rows(string table) => Current.Rows(table);

        public static bool HasTable(string table) => Current.HasTable(table);

        /// <summary>GlobalConfig의 Value. 비어 있으면(기획 미정) 오류.</summary>
        public static int Config(string key) => Current.ConfigRow(key).Int("Value");

        public static int? ConfigOrNull(string key) => Current.ConfigRow(key).IntOrNull("Value");

        public static string Text(long textId, string language = "KO") => Current.Text(textId, language);

        /// <summary>
        /// 다른 표 묶음으로 바꿉니다(서버가 내려준 버전 등). 받은 JSON을 버전별로 저장해 두는 일은 받는 쪽에서 하고,
        /// 여기서는 메모리 표만 교체합니다. 빌드에 들어 있는 기본 표 파일은 건드리지 않습니다.
        /// 받은 묶음이 깨졌거나 빌드 기본본에 있는 표가 빠져 있으면 오류를 내고, 지금 표를 그대로 둡니다.
        /// </summary>
        public static void Use(string version, IEnumerable<string> jsonTexts)
        {
            var next = new GameTableSet(version, jsonTexts);
            var missing = LoadBuiltinCached().TableNames.Where(name => !next.HasTable(name)).ToArray();
            if (missing.Length > 0)
                throw new InvalidOperationException($"[수치표] 표 버전 {version}에 {string.Join(", ", missing)} 표가 없어 쓰지 않습니다.");
            _current = next;
            Changed?.Invoke();
        }

        /// <summary>빌드 기본 표로 되돌립니다. 다음에 쓸 때 다시 읽습니다.</summary>
        public static void ResetToBuiltin()
        {
            var hadTables = _current != null;
            _current = null;
            _builtin = null; // 에디터에서 JSON을 다시 가져온 경우 새 파일을 읽게
            if (hadTables) Changed?.Invoke();
        }

        private static GameTableSet LoadBuiltin()
        {
            var assets = Resources.LoadAll<TextAsset>(ResourceFolder);
            if (assets.Length == 0) Debug.LogWarning($"[수치표] Resources/{ResourceFolder}에 표가 없습니다. 에디터 메뉴 ProjectCE/Tables/기획 시트 가져오기를 먼저 실행해 주세요.");
            var set = new GameTableSet(BuiltinVersion, assets.Select(a => a.text).ToArray());
            foreach (var asset in assets) Resources.UnloadAsset(asset);
            return set;
        }

        // 도메인 리로드를 끈 채 플레이할 때 이전 플레이의 표가 남지 않게 합니다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            _current = null;
            _builtin = null;
            Changed = null;
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Construction
{
    /// <summary>
    /// 건설 설계도 모음. 원본 수치는 Data/Tables/buildables.json이고, 이 에셋은 에디터 가져오기가 Data/Generated/Resources/에 만듭니다(손으로 고치지 않음).
    /// 프리팹·크기 같은 모양 정보는 각 설계도 에셋(Data/Construction/)에 그대로 있습니다.
    /// </summary>
    public sealed class BuildableDatabase : ScriptableObject
    {
        public const string ResourceName = "BuildableDatabase";

        [SerializeField] private ConstructionBlueprint[] _blueprints = Array.Empty<ConstructionBlueprint>();

        private Dictionary<string, ConstructionBlueprint> _byId;

        private static BuildableDatabase _current;
        private static bool _missingLogged;

        public static BuildableDatabase Current
        {
            get
            {
                if (_current == null)
                {
                    _current = Resources.Load<BuildableDatabase>(ResourceName);
                    if (_current == null && !_missingLogged)
                    {
                        _missingLogged = true;
                        Debug.LogError("BuildableDatabase가 없습니다. 메뉴 ProjectCE > Tables > Import를 실행하세요.");
                    }
                }
                return _current;
            }
        }

        public static IReadOnlyList<ConstructionBlueprint> All => Current != null ? Current._blueprints : Array.Empty<ConstructionBlueprint>();

        /// <summary>id로 찾기. 예: BuildableDatabase.Get("campfire"). 없으면 null.</summary>
        public static ConstructionBlueprint Get(string id)
        {
            var db = Current;
            if (db == null || string.IsNullOrEmpty(id)) return null;
            if (db._byId == null)
            {
                db._byId = new Dictionary<string, ConstructionBlueprint>();
                foreach (var blueprint in db._blueprints)
                    if (blueprint != null) db._byId[blueprint.Id] = blueprint;
            }
            return db._byId.TryGetValue(id, out var found) ? found : null;
        }

#if UNITY_EDITOR
        /// <summary>에디터 가져오기 전용.</summary>
        public void EditorSetBlueprints(ConstructionBlueprint[] blueprints)
        {
            _blueprints = blueprints;
            _byId = null;
        }
#endif

        private void OnEnable() => _byId = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _current = null;
            _missingLogged = false;
        }
    }
}

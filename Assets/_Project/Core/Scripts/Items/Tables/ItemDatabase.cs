using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 아이템 정의 모음. 원본은 Data/Tables/items.json이고, 이 에셋은 에디터 가져오기가 Data/Generated/Resources/에 만듭니다(손으로 고치지 않음).
    /// 기능 코드는 ResourceTypeNames를 거쳐 읽으므로 이 클래스를 직접 부를 일은 드뭅니다.
    /// </summary>
    public sealed class ItemDatabase : ScriptableObject
    {
        public const string ResourceName = "ItemDatabase";

        [SerializeField] private ItemDef[] _items = System.Array.Empty<ItemDef>();

        // OnGUI에서 매 프레임 이름을 찾으므로 enum 번호로 바로 꺼내도록 배열로 둡니다.
        private ItemDef[] _byType;
        private Dictionary<string, ItemDef> _byId;

        private static ItemDatabase _current;
        private static bool _missingLogged;

        /// <summary>Resources에서 불러온 표. 아직 가져오기를 안 했으면 null.</summary>
        public static ItemDatabase Current
        {
            get
            {
                if (_current == null)
                {
                    _current = Resources.Load<ItemDatabase>(ResourceName);
                    if (_current == null && !_missingLogged)
                    {
                        _missingLogged = true;
                        Debug.LogError("ItemDatabase가 없습니다. 메뉴 ProjectCE > Tables > Import를 실행하세요.");
                    }
                }
                return _current;
            }
        }

        public IReadOnlyList<ItemDef> Items => _items;

        public static ItemDef Find(ResourceType type)
        {
            var db = Current;
            if (db == null) return null;
            db.BuildIndex();
            int i = (int)type;
            return i >= 0 && i < db._byType.Length ? db._byType[i] : null;
        }

        public static bool TryGet(string id, out ItemDef def)
        {
            def = null;
            var db = Current;
            if (db == null || string.IsNullOrEmpty(id)) return false;
            db.BuildIndex();
            return db._byId.TryGetValue(id, out def);
        }

#if UNITY_EDITOR
        /// <summary>에디터 가져오기 전용.</summary>
        public void EditorSetItems(ItemDef[] items)
        {
            _items = items;
            _byType = null;
            _byId = null;
        }
#endif

        private void OnEnable()
        {
            _byType = null;
            _byId = null;
        }

        private void BuildIndex()
        {
            if (_byType != null) return;
            int max = 0;
            foreach (var item in _items) max = Mathf.Max(max, (int)item.Type + 1);
            _byType = new ItemDef[max];
            _byId = new Dictionary<string, ItemDef>();
            foreach (var item in _items)
            {
                _byType[(int)item.Type] = item;
                _byId[item.Id] = item;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _current = null;
            _missingLogged = false;
        }
    }
}

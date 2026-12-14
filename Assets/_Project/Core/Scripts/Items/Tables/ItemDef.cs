using System;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>items.json 한 줄. 에디터 가져오기(TableImporter)가 채우고, 게임은 ItemDatabase로 읽기만 합니다.</summary>
    [Serializable]
    public sealed class ItemDef
    {
        [SerializeField] private string _id;
        [SerializeField] private ResourceType _type;
        [SerializeField] private string _name;
        [SerializeField] private ItemCategory _category;
        [SerializeField, Min(0)] private int _stack;
        [SerializeField] private bool _hold;
        [SerializeField] private int _sheet;
        [SerializeField, Min(0)] private int _durability;

        public ItemDef(string id, ResourceType type, string name, ItemCategory category, int stack, bool hold, int sheet, int durability)
        {
            _sheet = sheet;
            _durability = durability;
            _id = id;
            _type = type;
            _name = name;
            _category = category;
            _stack = stack;
            _hold = hold;
        }

        /// <summary>표·저장본에서 쓰는 문자열 ID (소문자 snake_case).</summary>
        public string Id => _id;

        /// <summary>옮기는 동안 코드가 쓰는 옛 enum 값(표의 legacy 칸).</summary>
        public ResourceType Type => _type;

        /// <summary>items.json의 name 칸. 기획 시트에 있는 아이템(Sheet &gt; 0)은 비어 있고 ResourceTypeNames가 시트 이름을 씁니다.</summary>
        public string Name => _name;
        public ItemCategory Category => _category;

        /// <summary>한 칸 최대 개수. 0이면 가방·상자의 기본값을 따릅니다.</summary>
        public int Stack => _stack;

        /// <summary>퀵슬롯에 넣어 손에 들 수 있는지.</summary>
        public bool Hold => _hold;

        /// <summary>기획 시트 Item 표의 ID(6001~). 0이면 시트에 없는 아이템(이름·겹침을 items.json에서 읽음).</summary>
        public int Sheet => _sheet;

        /// <summary>새것의 내구도. 0이면 닳지 않음. 시트 값이 먼저이므로 코드에서는 <see cref="ItemDurability"/>로 읽습니다.</summary>
        public int Durability => _durability;
    }
}

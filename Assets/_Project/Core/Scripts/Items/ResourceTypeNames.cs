using System.Collections.Generic;
using System.Text;

namespace ProjectCE.Core
{
    /// <summary>
    /// 재료 이름과 "나무 2, 돌 4" 같은 표시 문자열을 만듭니다.
    /// 기획 시트 Item 표에 있는 아이템(items.json의 sheet 칸)은 이름·겹침을 Tables.Item에서 읽고, 시트에 없는 아이템만 items.json(ItemDatabase) 값을 씁니다.
    /// </summary>
    public static class ResourceTypeNames
    {
        /// <summary>기획 시트 Item 표의 줄. 시트에 없는 아이템이면 null.</summary>
        public static ItemRow Sheet(ResourceType type)
        {
            var def = ItemDatabase.Find(type);
            return def != null && def.Sheet > 0 && Tables.Item.TryGet(def.Sheet, out var row) ? row : null;
        }

        /// <summary>표시 이름. 시트 아이템은 Language 글자, 아니면 items.json의 name 칸.</summary>
        public static string Korean(ResourceType type)
        {
            // 섬에서 누가 중독되기 전에는 독 열매도 그냥 열매로 보인다.
            if (type == ResourceType.PoisonBerry && !BerryLore.Known) type = ResourceType.Berry;
            string sheetName = Sheet(type)?.Text;
            if (!string.IsNullOrEmpty(sheetName)) return sheetName;
            var def = ItemDatabase.Find(type);
            return !string.IsNullOrEmpty(def?.Name) ? def.Name : type.ToString();
        }

        /// <summary>표시 이름에 을/를을 붙인다. 예: "상한 음식을", "바나나를".</summary>
        public static string KoreanObject(ResourceType type)
        {
            string name = Korean(type);
            char last = name.Length > 0 ? name[name.Length - 1] : ' ';
            bool batchim = last >= '가' && last <= '힣' && (last - '가') % 28 != 0;
            return name + (batchim ? "을" : "를");
        }

        /// <summary>채집으로 얻는 기본 재료인지(나무·돌·천·풀잎). 왼쪽 위 재료 표시에 씁니다.</summary>
        public static bool IsMaterial(ResourceType type) => type <= ResourceType.Herb;

        /// <summary>게임에서 뺀 아이템인지(번호 자리만 남음). 옛 저장을 불러올 때 조용히 버린다.</summary>
        public static bool Removed(ResourceType type)
        {
#pragma warning disable CS0618 // 옛 저장에 남아 있는지 보려고 여기서만 쓴다.
            return type is ResourceType.Sword or ResourceType.Shield or ResourceType.StoneHammer or ResourceType.TentKit
                or ResourceType.Mushroom or ResourceType.PoisonMushroom;
#pragma warning restore CS0618
        }

        public static bool IsAxe(ResourceType type) => type == ResourceType.StoneAxe || type == ResourceType.EmergencyAxe;

        /// <summary>돌칼과 하는 일이 같은 칼인지.</summary>
        public static bool IsKnife(ResourceType type) => Souvenirs.Original(type) == ResourceType.StoneKnife;

        /// <summary>모닥불에 올려 요리하는 것(냄비·프라이팬)인지.</summary>
        public static bool IsPot(ResourceType type) => Souvenirs.Original(type) == ResourceType.StonePot || type == ResourceType.FryingPan;

        /// <summary>바닥에 놓인 코코넛을 깰 수 있는 도구인지(12-21).</summary>
        public static bool CracksCoconut(ResourceType type) => IsAxe(type) || IsKnife(type);

        /// <summary>한 칸에 하나만 들어가는 도구·장비인지. items.json의 category가 tool·equipment인 것.</summary>
        public static bool IsTool(ResourceType type)
        {
            var def = ItemDatabase.Find(type);
            return def != null && (def.Category == ItemCategory.Tool || def.Category == ItemCategory.Equipment);
        }

        /// <summary>
        /// 한 칸에 몇 개까지 쌓이는지. 순서: 시트 Item MaxStack → items.json stack → 재료면 GlobalConfig MaterialMaxStack → 가방·상자 기본값(normal).
        /// 12-28: 모두 30개로 올리던 것(12-18)을 빼고 시트대로 되돌렸다.
        /// </summary>
        public static int StackLimit(ResourceType type, int normal)
        {
            // 12-28 사용자: 횃불은 하나하나 남은 시간이 달라서 겹치지 않는다(시트는 5개).
            if (type == ResourceType.Torch) return 1;
            int? sheetStack = Sheet(type)?.MaxStack;
            if (sheetStack.HasValue && sheetStack.Value > 0) return sheetStack.Value;
            var def = ItemDatabase.Find(type);
            if (def != null && def.Stack > 0) return def.Stack;
            if (def != null && def.Category == ItemCategory.Material) return Tables.Config.MaterialMaxStack ?? normal;
            return normal;
        }

        /// <summary>도구·무기로 손에 드는 것(items.json의 hold 칸). 12-08부터 퀵슬롯에는 모든 아이템을 넣고 들 수 있습니다.</summary>
        public static bool IsHoldable(ResourceType type) => ItemDatabase.Find(type)?.Hold ?? false;

        public static string Format(IReadOnlyList<ResourceCost> costs)
        {
            if (costs == null || costs.Count == 0) return "재료 없음";
            var builder = new StringBuilder();
            foreach (var cost in costs)
            {
                if (cost.Amount <= 0) continue;
                if (builder.Length > 0) builder.Append(", ");
                builder.Append(Korean(cost.Type)).Append(' ').Append(cost.Amount);
            }
            return builder.Length > 0 ? builder.ToString() : "재료 없음";
        }
    }
}

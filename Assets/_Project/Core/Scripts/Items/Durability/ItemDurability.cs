namespace ProjectCE.Core
{
    /// <summary>
    /// 도구·무기·복장의 내구도 규칙. 최대값은 기획 시트 Item 표의 Durability가 먼저이고, 비어 있으면 items.json의 durability 칸입니다.
    /// 칸·메시지·저장본에서 남은 내구도 0은 "적혀 있지 않음 = 새것"입니다(내구도가 생기기 전 저장본도 그대로 열리게).
    /// 다 닳은 것은 칸에 남지 않고 바로 부서지므로 0과 헷갈리지 않습니다.
    /// </summary>
    public static class ItemDurability
    {
        /// <summary>나무 베기·땅 파기·회수처럼 작업하는 동안 1초에 닳는 양.</summary>
        public const float WorkPerSecond = 1f;
        /// <summary>도끼로 나무를, 곡괭이로 바위를 한 번 찍을 때 닳는 양(12-15, 누르고 있는 시간 대신 찍는 횟수로).</summary>
        public const float ToolStrike = 1f;
        /// <summary>도끼·곡괭이·삽으로 짐승을 맞혔을 때 한 번에 닳는 양.</summary>
        public const float ToolHit = 2f;
        /// <summary>창으로 맞혔을 때, 던진 창이 박혔을 때, 활을 쏠 때, 낚싯대로 잡았을 때 한 번에 닳는 양.</summary>
        public const float WeaponHit = 1f;
        /// <summary>복장은 쓴 횟수가 아니라 입고 지낸 게임 속 일수로 닳는다(시트 Item 규칙, 12-22). 입고 아침을 맞을 때마다 1.</summary>
        public static bool ByDay(ResourceType type) => CosmeticItems.TryGet(type, out _, out _);

        /// <summary>새것의 내구도. 0이면 닳지 않는 아이템. 한 칸에 여러 개 쌓이는 것은 낱개마다 값을 둘 수 없어 닳지 않습니다.</summary>
        public static int Max(ResourceType type)
        {
            // 횃불의 내구도는 남은 시간(초)이다(12-28 사용자). 타는 시간은 시트 GlobalConfig TorchBurnTime에 있다.
            if (type == ResourceType.Torch) return System.Math.Max(1, (Tables.Config.TorchBurnTime ?? 30000) / 100);
            int? sheet = ResourceTypeNames.Sheet(Souvenirs.Original(type))?.Durability;
            int max = sheet.HasValue && sheet.Value > 0 ? sheet.Value : ItemDatabase.Find(type)?.Durability ?? 0;
            return max > 0 && ResourceTypeNames.StackLimit(type, 2) == 1 ? max : 0;
        }

        public static bool Has(ResourceType type) => Max(type) > 0;

        /// <summary>남은 내구도를 쓸 수 있는 값으로 맞춥니다: 닳지 않는 것은 0, 적혀 있지 않거나(0) 최대를 넘으면 최대.</summary>
        public static int Normalize(ResourceType type, int durability)
        {
            int max = Max(type);
            return durability <= 0 || durability > max ? max : durability;
        }
    }
}

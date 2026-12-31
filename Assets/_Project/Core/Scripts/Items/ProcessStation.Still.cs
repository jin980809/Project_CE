using System;

namespace ProjectCE.Core
{
    // 정제기 칸(12-31 사용자): 위에 물, 아래에 빈 그릇(코코넛 껍데기·물통)을 놓아야 증류가 시작된다.
    // 다 되면 위에는 물을 담았던 빈 그릇, 아래에는 정제수가 남고, 바닷물이면 소금이 옆 칸에 쌓인다. 셋은 따로 꺼낸다.
    public sealed partial class ProcessStation
    {
        public const int StillWater = 0, StillVessel = 1, StillSalt = 2, StillSlots = 3;

        /// <summary>증류 1번이 끝나 칸이 바뀌었다. 멀티에서는 방장 PC에서만 불린다.</summary>
        public static event Action<ProcessStation> Distilled;

        public bool IsStill => Style == Look.Still;

        /// <summary>위 칸에 증류할 물이 있는지(다 되고 남은 빈 그릇은 아님).</summary>
        public bool StillHasWater => !_slots[StillWater].Empty && _slots[StillWater].Recipe != null;

        /// <summary>아래 칸에 정제수를 받을 빈 그릇이 있는지.</summary>
        public bool StillHasVessel => !_slots[StillVessel].Empty && WaterVessels.IsEmptyVessel(_slots[StillVessel].Type);

        /// <summary>넣은 물에서 나올 소금이 소금 칸에 다 들어가는지. 소금 칸은 가방 한 칸만큼 쌓인다.</summary>
        public bool StillSaltFits
        {
            get
            {
                int salt = SaltFrom(_slots[StillWater].Recipe), held = _slots[StillSalt].Count;
                return salt == 0 || held == 0 || held + salt <= ResourceTypeNames.StackLimit(ResourceType.Salt, 10);
            }
        }

        public bool StillWorking => StillHasWater && StillHasVessel && StillSaltFits;

        private static int SaltFrom(Recipe recipe)
        {
            int salt = 0;
            if (recipe != null)
                foreach (var o in recipe.Outputs)
                    if (o.Type == ResourceType.Salt) salt += o.Amount;
            return salt;
        }

        /// <summary>가방에서 넣으면 들어갈 칸: 증류할 물은 위, 빈 그릇은 아래. 넣을 수 없는 것은 -1.</summary>
        public int StillSlotFor(ResourceType type) =>
            RecipeFor(type) != null ? StillWater : WaterVessels.IsEmptyVessel(type) ? StillVessel : -1;

        private bool FitsStill(int index, ResourceType type)
        {
            switch (index)
            {
                case StillWater: return RecipeFor(type) != null || WaterVessels.IsEmptyVessel(type);
                case StillVessel: return WaterVessels.IsEmptyVessel(type) || WaterVessels.Water(type) == ResourceType.PureWater;
                case StillSalt: return type == ResourceType.Salt;
                default: return false;
            }
        }

        private int PutStill(ResourceType type, int amount)
        {
            int index = StillSlotFor(type);
            if (index < 0 || amount <= 0 || !_slots[index].Empty) return 0;
            _slots[index] = new Slot { Type = type, Count = 1, Recipe = index == StillWater ? RecipeFor(type) : null };
            Changed?.Invoke();
            return 1;
        }

        private void TickStill(float dt)
        {
            if (!StillWorking) return;
            var water = _slots[StillWater];
            water.Elapsed += dt;
            if (water.Elapsed >= water.Recipe.Seconds)
            {
                if (Net == null || Net.Decides)
                {
                    Distill(water);
                    return;
                }
                // 참가자가 먼저 끝내면 방장에게는 아직 빈 그릇인 칸을 정제수로 알고 꺼내게 된다. 끝난 것은 방장이 알려 준다.
                water.Elapsed = water.Recipe.Seconds - .01f;
            }
            _slots[StillWater] = water;
        }

        private void Distill(Slot water)
        {
            int salt = SaltFrom(water.Recipe);
            _slots[StillWater] = new Slot { Type = WaterVessels.Empty(water.Type), Count = 1 };
            _slots[StillVessel] = new Slot { Type = WaterVessels.Fill(_slots[StillVessel].Type, ResourceType.PureWater), Count = 1 };
            if (salt > 0) _slots[StillSalt] = new Slot { Type = ResourceType.Salt, Count = _slots[StillSalt].Count + salt };
            Changed?.Invoke();
            Distilled?.Invoke(this);
        }
    }
}

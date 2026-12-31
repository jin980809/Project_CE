using System;

namespace ProjectCE.Core
{
    // 정제기(12-31 사용자): 전용 창 없이, 물을 들고 E로 위 항아리에 붓는다. 물이 담겼던 그릇은 바로 돌려받는다.
    // 물은 아래 그릇으로 뚝뚝 떨어지고, 위의 물이 다 떨어지면 빈 그릇을 들고 E로 정제수를 옮겨 담는다.
    // 바닷물에서 나온 소금은 정제수를 담을 때 같이 받는다. 위아래 물은 그릇 없이 원래 물(SeaWater·PondWater·PureWater)로 적는다.
    public sealed partial class ProcessStation
    {
        public const int StillWater = 0, StillPure = 1, StillSalt = 2, StillSlots = 3;

        /// <summary>증류 1번이 끝나 칸이 바뀌었다. 멀티에서는 방장 PC에서만 불린다.</summary>
        public static event Action<ProcessStation> Distilled;

        public bool IsStill => Style == Look.Still;

        /// <summary>위 항아리에 물이 남아 떨어지는 중인지.</summary>
        public bool StillWorking => !_slots[StillWater].Empty && _slots[StillWater].Recipe != null;

        /// <summary>아래 그릇에 다 된 정제수가 있는지.</summary>
        public bool StillReady => !_slots[StillPure].Empty;

        /// <summary>지금 type을 든 사람이 할 수 있는 일이 있는지: 비었으면 물 붓기, 다 됐으면 빈 그릇에 담기.</summary>
        public bool CanPutStill(ResourceType type) =>
            StillReady ? WaterVessels.IsEmptyVessel(type) : !StillWorking && RecipeFor(type) != null;

        private bool FitsStill(int index, ResourceType type)
        {
            switch (index)
            {
                case StillWater: return RecipeFor(type) != null;
                case StillPure: return type == ResourceType.PureWater;
                case StillSalt: return type == ResourceType.Salt;
                default: return false;
            }
        }

        private int PutStill(ResourceType type, int amount)
        {
            if (amount <= 0 || !CanPutStill(type)) return 0;
            if (StillReady)
            {
                _givenBack.Add(new ResourceCost(WaterVessels.Fill(type, ResourceType.PureWater), 1));
                var salt = _slots[StillSalt];
                if (!salt.Empty) _givenBack.Add(new ResourceCost(salt.Type, salt.Count));
                _slots[StillPure] = default;
                _slots[StillSalt] = default;
            }
            else
            {
                _givenBack.Add(new ResourceCost(WaterVessels.Empty(type), 1));
                var water = WaterVessels.Water(type);
                _slots[StillWater] = new Slot { Type = water, Count = 1, Recipe = RecipeFor(water) };
            }
            Changed?.Invoke();
            return 1;
        }

        private void TickStill(float dt)
        {
            if (!StillWorking || StillReady) return;
            var water = _slots[StillWater];
            water.Elapsed += dt;
            if (water.Elapsed >= water.Recipe.Seconds)
            {
                if (Net == null || Net.Decides)
                {
                    Distill(water);
                    return;
                }
                // 참가자가 먼저 끝내면 방장에게는 아직 덜 된 정제수를 담으려 하게 된다. 끝난 것은 방장이 알려 준다.
                water.Elapsed = water.Recipe.Seconds - .01f;
            }
            _slots[StillWater] = water;
        }

        private void Distill(Slot water)
        {
            int salt = 0;
            foreach (var o in water.Recipe.Outputs)
                if (o.Type == ResourceType.Salt) salt += o.Amount;
            _slots[StillWater] = default;
            _slots[StillPure] = new Slot { Type = ResourceType.PureWater, Count = 1 };
            if (salt > 0) _slots[StillSalt] = new Slot { Type = ResourceType.Salt, Count = _slots[StillSalt].Count + salt };
            Changed?.Invoke();
            Distilled?.Invoke(this);
        }
    }
}

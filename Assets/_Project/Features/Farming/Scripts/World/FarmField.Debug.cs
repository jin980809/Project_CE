#if UNITY_EDITOR
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Farming
{
    // 테스트 창(ProjectCE > Test > 농사·목축)이 쓰는 것. 빌드에는 들어가지 않는다. 모두 방장(혼자)에서만 된다.
    public static partial class FarmField
    {
        /// <summary>center 둘레 side×side칸을 괭이 없이 간다. 규칙(흙인지, 겹치는지, 최대 칸 수)은 그대로 본다. 만든 칸 수와 못 간 까닭 하나.</summary>
        public static int DebugTill(Vector3 center, int side, out string problem)
        {
            problem = null;
            if (!IsHost) return 0;
            int made = 0;
            for (int x = 0; x < side; x++)
                for (int z = 0; z < side; z++)
                {
                    var at = center + new Vector3(x - (side - 1) * .5f, 0, z - (side - 1) * .5f) * PlotSize;
                    string failed = Do(new FarmRequest { Op = FarmOp.Till, Position = at });
                    if (failed == null) made++;
                    else problem = failed;
                }
            return made;
        }

        /// <summary>빈 밭에 당근·토마토·감자를 번갈아 심는다. 심은 칸 수.</summary>
        public static int DebugPlant()
        {
            if (!IsHost) return 0;
            int count = 0;
            foreach (var thing in FarmThing.All)
                if (thing.Kind == FarmKind.Plot && !thing.State.Item.HasValue
                    && Do(new FarmRequest { Op = FarmOp.Plant, Id = thing.Id, Item = Crops.SeedOf(Crops.All[count % Crops.All.Length]) }) == null) count++;
            return count;
        }

        /// <summary>모든 밭에 물을 준다. 준 칸 수.</summary>
        public static int DebugWater(bool pure)
        {
            if (!IsHost) return 0;
            int count = 0;
            float now = Livestock.WorldDays;
            foreach (var thing in FarmThing.All)
            {
                if (thing.Kind != FarmKind.Plot) continue;
                var state = thing.State;
                state.Settle(now);
                state.WetUntil = now + 1;
                state.Pure = pure;
                Update(thing, state);
                count++;
            }
            return count;
        }

        /// <summary>심은 것을 모두 바로 다 자라게 한다. 바뀐 칸 수.</summary>
        public static int DebugRipen()
        {
            if (!IsHost) return 0;
            int count = 0;
            foreach (var thing in FarmThing.All)
            {
                if (thing.Kind != FarmKind.Plot || !thing.State.Item.HasValue || thing.Ripe) continue;
                var state = thing.State;
                state.Grown = 1;
                state.Since = Livestock.WorldDays;
                Update(thing, state);
                count++;
            }
            return count;
        }

        /// <summary>밭을 모두 치운다. 치운 칸 수.</summary>
        public static int DebugClearPlots()
        {
            if (!IsHost) return 0;
            int count = 0;
            for (int i = FarmThing.All.Count - 1; i >= 0; i--)
            {
                if (FarmThing.All[i].Kind != FarmKind.Plot) continue;
                Remove(FarmThing.All[i]);
                count++;
            }
            return count;
        }
    }
}
#endif

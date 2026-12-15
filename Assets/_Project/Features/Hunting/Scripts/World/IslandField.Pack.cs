using ProjectCE.Core;
using ProjectCE.Features.Survival;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // Animal pack 장식 동물(PackCritters: 게·개구리·달팽이·나비·거위·독사·상어)을 섬에 붙이는 부분(preview/animal, 12-15).
    // 물 지도(waterMap)가 있는 섬에서만 쓴다. IslandField.cs에는 만들기·Tick·정리 세 줄만 둔다.
    public sealed partial class IslandField
    {
        PackCritters packCritters;

        void MakePackCritters()
        {
            if (waterMap == null) return;
            packCritters = new PackCritters(transform, waterMap, new PackCritters.Hooks
            {
                Land = at => (GroundAt(at, out var point), point),
                Blocked = ObstacleAt,
                Bite = (from, push, damage) => !Health.Fainted && Gore(from, push, damage),
                Venom = () => Effects.Apply(SurvivorStatusEffects.Effect.Venom),
                Notify = text => camp?.Notify(text),
            });
        }

        void TickPackCritters(float dt)
        {
            if (packCritters == null) return;
            // 바다에서 헤엄치는 중(연못은 아님)이면 상어가 노린다.
            bool inSea = swimming && !waterMap.TryGetPondColumn(_player.position, out _, out _);
            packCritters.Tick(dt, _player.position, inSea, WorldClock.Running && WorldClock.IsNight);
        }
    }
}

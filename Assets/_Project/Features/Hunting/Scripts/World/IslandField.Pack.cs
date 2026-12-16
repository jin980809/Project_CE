using ProjectCE.Core;
using ProjectCE.Features.Survival;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // Animal pack 동물(PackCritters: 게·상어, 보류 중인 개구리·달팽이·나비·거위·독사)을 섬에 붙이는 부분(preview/animal, 12-15).
    // 물 지도(waterMap)가 있는 섬에서만 쓴다. IslandField.cs에는 만들기·Tick·정리, 화살·창 판정, 안내 문구 몇 줄만 둔다.
    // 게·상어는 PC마다 따로 움직이므로 맞히기·잡기도 그 PC에서만 한다(다른 사람 화살은 지나간다).
    public sealed partial class IslandField
    {
        PackCritters packCritters;
        // 손 닿는 곳에 잡을 게·죽은 상어가 있는지(E 안내와 물 마시기 양보에 씀).
        PackCritters.Catch packCatch;
        // 맨손으로 잡은 게: 작은 고기 1. 죽은 상어: 고기 SharkMeat.
        const int SharkMeat = 3;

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
            bool free = !Health.Fainted && !PlayerFocus.CursorWanted && !MovementLocked && !Stunned && !Picking && !aiming && !butchering;
            packCatch = free ? packCritters.Nearest(_player.position) : PackCritters.Catch.None;
            if (packCatch != PackCritters.Catch.None && HuntInput.InteractTapped && !ActionBusy) TakePackCatch();
        }

        void TakePackCatch()
        {
            if (supplies == null) return;
            bool shark = packCatch == PackCritters.Catch.Shark;
            var item = shark ? ResourceType.Meat : ResourceType.SmallMeat;
            int count = shark ? SharkMeat : 1;
            if (supplies.SpaceFor(item) < 1)
            {
                camp.Notify("가방이 가득 찼어요");
                return;
            }
            bool alive = packCatch == PackCritters.Catch.Crab;
            packCritters.Take(_player.position);
            int added = supplies.Add(item, count);
            camp.Notify(shark ? "+고기 " + added + " (상어)" : "+작은 고기 1 (게)");
            // 게는 땅에 있으니 재료 줍기와 같은 쪼그려 줍는 동작을 튼다(12-16 사용자). 상어는 물가에서 고기만 얻는다.
            if (!shark) PlayOnce(SurvivorMotion.Activity.Gather);
            // 산 게를 맨손으로 잡으면 가끔 집게에 찔린다.
            if (alive && Random.value < PackCritters.CrabPinch)
            {
                bool wasBleeding = Vitals.Bleeding;
                Effects.Apply(SurvivorStatusEffects.Effect.Bleeding);
                if (!wasBleeding) camp.Notify("게 집게에 찔려 피가 나요! " + TreatHint().Trim());
            }
        }

        string PackHint() =>
            packCatch == PackCritters.Catch.Crab ? "[E] 게 잡기"
            : packCatch == PackCritters.Catch.DeadCrab ? "[E] 게 줍기"
            : packCatch == PackCritters.Catch.Shark ? "[E] 상어 고기 얻기"
            : null;

        /// <summary>
        /// 화살·창이 from→to 사이에서 게·상어에 맞았으면 true(나무·바위·땅이 먼저 막으면 false).
        /// damage: 화살 1, 창 2. point: 맞은 자리, bone: 꽂을 곳.
        /// </summary>
        bool PackStrike(Vector3 from, Vector3 to, int damage, out Vector3 point, out Transform bone)
        {
            point = to;
            bone = null;
            if (packCritters == null) return false;
            var way = to - from;
            float length = way.magnitude;
            if (length < 1e-4f) return false;
            var ray = new Ray(from, way / length);
            if (world.Obstacle(ray, out var hit, length)) length = hit.distance;
            if (world.Ground(ray, out hit, length)) length = hit.distance;
            return packCritters.Strike(ray, length, damage, out point, out bone);
        }
    }
}

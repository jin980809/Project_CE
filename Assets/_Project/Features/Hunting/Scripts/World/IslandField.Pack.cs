using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Features.Survival;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // Animal pack 동물(PackCritters: 게·상어, 보류 중인 개구리·달팽이·나비·거위·독사)을 섬에 붙이는 부분(preview/animal, 12-15).
    // 물 지도(waterMap)가 있는 섬에서만 쓴다. IslandField.cs에는 만들기·Tick·정리, 화살·창 판정, 안내 문구 몇 줄만 둔다.
    // 게는 PC마다 따로 움직이므로 맞히기·잡기도 그 PC에서만 한다(다른 사람 화살은 지나간다).
    // 상어는 12-17부터 방장이 움직이고 다른 동물처럼 번호로 맞춘다(IslandField.Net). 맞히기는 HitAnimal, 고기는 쓰러진 몸 가져가기(MayTake)를 거친다.
    public sealed partial class IslandField
    {
        PackCritters packCritters;
        WaterSplash waterSplash;
        WaterBlood waterBlood;
        // 손 닿는 곳에 잡을 게·죽은 상어가 있는지(E 안내와 물 마시기 양보에 씀).
        PackCritters.Catch packCatch;
        // 맨손으로 잡은 게: 작은 고기 1. 죽은 상어: 고기 SharkMeat.
        const int SharkMeat = 3;
        // 방장: 상어가 함께 보는 다른 참가자(매 프레임 채움).
        readonly List<PackCritters.SharkPrey> sharkPrey = new List<PackCritters.SharkPrey>();

        void MakePackCritters()
        {
            if (waterMap == null) return;
            packCritters = new PackCritters(transform, waterMap, new PackCritters.Hooks
            {
                Land = at => (GroundAt(at, out var point), point),
                Blocked = ObstacleAt,
                Aware = Aware,
                Bite = (from, push, damage) => !Health.Fainted && Gore(from, push, damage),
                Venom = () => Effects.Apply(SurvivorStatusEffects.Effect.Venom),
                Notify = text => camp?.Notify(text),
                PeerBite = (slot, from, push, damage) => PeerGored?.Invoke(slot, from, push, damage),
                SharkSpawned = shark => Announce(WildlifeKind.Shark, shark, shark.Body),
                SharkGone = Forget,
                Splash = (at, strength) => (waterSplash ??= new WaterSplash(transform)).Play(at, strength),
                Blood = (at, burst) => (waterBlood ??= new WaterBlood(transform)).Play(at, burst),
            });
        }

        void TickPackCritters(float dt)
        {
            if (packCritters == null) return;
            packCritters.RemoteSharks = RemoteWildlife;
            // 바다에서 헤엄치거나(연못은 아님) 뗏목을 타는 중이면 상어가 노린다.
            // 몰지 않고 갑판에 서 있는 사람도 뗏목을 탄 것으로 친다(12-23).
            var myRaft = swimming ? null : ridingRaft != null ? ridingRaft : FieldRaft.DeckAround(_player.position);
            bool inSea = !Health.Fainted && AtSea(_player.position, swimming, myRaft != null);
            List<PackCritters.SharkPrey> others = null;
            if (wildlifeRole == WildlifeRole.Host)
            {
                sharkPrey.Clear();
                foreach (var p in peers)
                {
                    var raft = p.Swimming ? null : FieldRaft.DeckAround(p.Position);
                    bool rafting = !p.Swimming && (p.Rafting || raft != null);
                    sharkPrey.Add(new PackCritters.SharkPrey { Slot = p.Slot, Position = p.Position, AtSea = !p.Down && AtSea(p.Position, p.Swimming, rafting), Rafting = rafting, Raft = raft });
                }
                others = sharkPrey;
            }
            packCritters.Tick(dt, _player.position, inSea, WorldClock.Running && WorldClock.IsNight, others, myRaft != null, myRaft);
            bool free = !Health.Fainted && !PlayerFocus.CursorWanted && !MovementLocked && !Stunned && !Picking && !aiming && !butchering;
            packCatch = free ? packCritters.Nearest(_player.position) : PackCritters.Catch.None;
            if (packCatch == PackCritters.Catch.None) return;
            packOffer.Show(packCritters.NearestPoint(_player.position) ?? _player.position);
            if (packOffer.Wins && HuntInput.InteractTapped && !ActionBusy) TakePackCatch();
        }

        // 바다(연못 아님) 위에서 헤엄치거나 뗏목을 타는지.
        bool AtSea(Vector3 at, bool swim, bool raft) =>
            (swim || raft) && !waterMap.TryGetPondColumn(at, out _, out _);

        void TakePackCatch()
        {
            if (supplies == null) return;
            bool shark = packCatch == PackCritters.Catch.Shark;
            var item = shark ? ResourceType.Meat : ResourceType.SmallMeat;
            int count = shark ? SharkMeat : 1;
            // 상어 고기는 바닥에 나오므로 가방 자리를 보지 않는다(12-23).
            if (!shark && supplies.SpaceFor(item) < 1)
            {
                camp.Notify("가방이 가득 찼어요");
                return;
            }
            // 멀티: 죽은 상어는 먼저 말한 사람이 가져간다. 방장에게 묻고 답이 오면 TakeGranted에서 고기를 받는다.
            if (shark)
            {
                var body = packCritters.NearestDeadShark(_player.position);
                if (body == null || !MayTake(body)) return;
                TakeShark(body);
                return;
            }
            bool alive = packCatch == PackCritters.Catch.Crab;
            packCritters.Take(_player.position);
            supplies.Add(item, count);
            camp.Notify("+작은 고기 1 (게)");
            // 게는 땅에 있으니 재료 줍기와 같은 쪼그려 줍는 동작을 튼다(12-16 사용자). 상어는 물가에서 고기만 얻는다(TakeShark).
            PlayOnce(SurvivorMotion.Activity.Gather);
            // 산 게를 맨손으로 잡으면 가끔 집게에 찔린다.
            if (alive && Random.value < PackCritters.CrabPinch)
            {
                bool wasBleeding = Vitals.Bleeding;
                Effects.Apply(SurvivorStatusEffects.Effect.Bleeding);
                if (!wasBleeding) camp.Notify("게 집게에 찔려 피가 나요! " + TreatHint().Trim());
            }
        }

        // 죽은 상어에게서 고기를 얻고 몸을 치운다(혼자이거나 방장이 내 것이라고 함).
        void TakeShark(PackCritters.Critter body)
        {
            if (supplies == null || !packCritters.Has(body)) return;
            // 몸은 물 위에 있어서 고기는 내 앞에 떨어뜨린다.
            var toBody = Vector3.ProjectOnPlane(body.Body.position - _player.position, Vector3.up);
            DropFromBush(ResourceType.Meat, SharkMeat, toBody.sqrMagnitude > 1e-4f ? toBody.normalized : _player.forward);
            packCritters.RemoveShark(body);
            camp.Notify("상어에서 고기 " + SharkMeat + "개가 나왔어요");
        }

        string PackHint() =>
            !packOffer.Wins ? null
            : packCatch == PackCritters.Catch.Crab ? "[E] 게 잡기"
            : packCatch == PackCritters.Catch.DeadCrab ? "[E] 게 줍기"
            : packCatch == PackCritters.Catch.Shark ? "[E] 상어 고기 얻기"
            : null;

        /// <summary>
        /// 화살·창이 from→to 사이에서 게·상어에 맞았으면 true(나무·바위·땅이 먼저 막으면 false).
        /// damage: 게에게 주는 피해(화살 1, 창 2). 상어는 다른 동물처럼 blow로 방장에게 맞혔다고 알린다(HitAnimal, 데미지는 SharkDamageOf).
        /// point: 맞은 자리, bone: 꽂을 곳.
        /// </summary>
        bool PackStrike(Vector3 from, Vector3 to, int damage, Vector3 blow, out Vector3 point, out Transform bone)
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
            if (!packCritters.Strike(ray, length, damage, out point, out bone, out var shark)) return false;
            // 맞은 자리는 몸 가운데로 보낸다: 상어는 길어서 꼬리 끝이 방장 판정(맞은 자리와 몸 사이 4m)을 넘을 수 있고, 머리 판정도 없다.
            if (shark != null) HitAnimal(shark, blow, shark.Body.position);
            return true;
        }

        // 창 찌르기가 닿은 상어(12-23 사용자: 뗏목 위에서 찌르기). 다른 근접 무기는 짧아서 물속까지 닿지 않는다.
        bool MeleeHitShark(Vector3 origin, Vector3 ahead, Vector3 blow, ref Vector3 struck)
        {
            if (swingWeapon != MeleeWeapon.Spear || packCritters == null) return false;
            var shark = packCritters.Stab(origin, ahead, swingStats.reach, out var point);
            if (shark == null) return false;
            struck = point;
            HitAnimal(shark, blow, shark.Body.position);
            return true;
        }

        // 상어가 받는 피해: 창 찌르기 1, 던진 창(힘 15~32m/s, HuntRule.ThrownBlow 20) 2, 화살 1.
        static int SharkDamageOf(Vector3 blow)
        {
            float speed = blow.magnitude;
            return speed > MeleeBlowTop && speed <= 32f ? 2 : 1;
        }
    }
}

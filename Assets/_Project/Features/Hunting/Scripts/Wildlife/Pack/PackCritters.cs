using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 섬 분위기용 작은 동물과 물속 위험(preview/animal, 12-15). Animal pack 모델을 쓴다.
    // - 게: 바닷가 모래, 옆으로 걷다가 가까이 오면 재빨리 달아난다.
    // - 개구리·거위: 연못가. 거위는 연못 위에 떠 있기도 한다. 가까이 오면 달아난다.
    // - 달팽이: 숲 바닥을 아주 느리게 기어간다.
    // - 나비: 낮에만 땅 위 0.5~1.8m를 팔랑거리며 날아다닌다.
    // - 독사: 숲 바닥에 똬리를 틀고 있다가 가까이 오면 쉿 소리(경고), 더 다가오면 물어 체력을 깎고 중독시킨다.
    // - 상어: 바다 깊은 곳을 돈다. 생존자가 바다에서 헤엄치면 다가와 문다(출혈).
    // 생존자 둘레에서만 만들고 멀어지면 없앤다. 멀티에서는 PC마다 따로 움직이는 장식이다(나무 위 다람쥐·새처럼 맞추지 않음).
    // 아직 사냥(화살·창 판정, 손질)은 붙이지 않았다. 숫자와 거리는 모두 임시값.
    public sealed class PackCritters : System.IDisposable
    {
        /// <summary>섬(IslandField)이 알려 주는 것. 기능 사이를 직접 묶지 않으려고 대리자로 받는다.</summary>
        public sealed class Hooks
        {
            /// <summary>그 자리의 땅(연못 물 위는 아님). 없으면 false.</summary>
            public System.Func<Vector3, (bool ok, Vector3 point)> Land;
            /// <summary>나무·바위에 막히면 true.</summary>
            public System.Func<Vector3, bool> Blocked;
            /// <summary>생존자가 물림: 물린 자리, 밀려나는 방향·비율, 피해. 들어갔으면 true.</summary>
            public System.Func<Vector3, Vector3, float, bool> Bite;
            /// <summary>독사에게 물렸을 때 중독.</summary>
            public System.Action Venom;
            /// <summary>안내 문구.</summary>
            public System.Action<string> Notify;
        }

        enum Kind { Crab, Frog, Snail, Butterfly, Goose, Viper, Shark }

        // 종류마다 생존자 둘레에 두는 수, 만드는 거리(m). 모두에게서 Despawn보다 멀면 없앤다.
        static readonly int[] Counts = { 4, 4, 3, 6, 3, 2, 1 };
        const float SpawnNear = 14, SpawnFar = 40, Despawn = 60, SpawnEvery = .7f;
        // 땅 동물: 돌아다니는 반경(m), 걷기·달아나기 빠르기(m/s), 알아채는 거리(m).
        static readonly float[] WalkSpeed = { .35f, .5f, .03f, 1.2f, .6f, .35f, 2.2f };
        static readonly float[] RunSpeed = { 1.6f, 2.2f, .03f, 2f, 2.6f, 1.4f, 5f };
        static readonly float[] Alarm = { 3, 3, 0, 0, 5, 0, 0 };
        const float WanderRange = 4, FleeDistance = 7;
        // 독사: 쉿 하는 거리, 무는 거리, 피해, 다시 물 때까지(초).
        const float ViperWarn = 4, ViperStrike = 1.3f, ViperDamage = 8, ViperRest = 3;
        // 상어: 바다 수심 이만큼은 돼야 산다, 수면 아래 깊이, 생존자를 쫓는 거리, 무는 거리, 피해, 다시 물 때까지(초).
        const float SharkDepth = 2.5f, SharkSwimDepth = 1.1f, SharkHunt = 22, SharkBiteReach = 2.2f, SharkDamage = 20, SharkRest = 5;

        sealed class Critter
        {
            public Kind kind;
            public Transform body;
            public PackMotion motion;
            public Vector3 goal;
            public float timer, cooldown, phase;
            public bool fleeing, floating;
        }

        readonly Transform parent;
        readonly IWaterMap water;
        readonly Hooks hooks;
        readonly List<Critter> critters = new List<Critter>();
        float spawnClock;
        bool sharkWarned;

        public PackCritters(Transform parent, IWaterMap water, Hooks hooks)
        {
            this.parent = parent;
            this.water = water;
            this.hooks = hooks;
        }

        /// <summary>player: 이 PC 생존자 위치. inSea: 바다에서 헤엄치는 중. night: 밤이면 나비가 없다.</summary>
        public void Tick(float dt, Vector3 player, bool inSea, bool night)
        {
            for (int i = critters.Count - 1; i >= 0; i--)
            {
                var c = critters[i];
                if (!c.body || Flat(c.body.position - player).sqrMagnitude > Despawn * Despawn || night && c.kind == Kind.Butterfly)
                {
                    Remove(i);
                    continue;
                }
                switch (c.kind)
                {
                    case Kind.Butterfly: Flutter(c, dt); break;
                    case Kind.Viper: Viper(c, dt, player); break;
                    case Kind.Shark: Shark(c, dt, player, inSea); break;
                    default: Walk(c, dt, player); break;
                }
                c.motion.Tick(dt);
            }
            if ((spawnClock -= dt) > 0) return;
            spawnClock = SpawnEvery;
            for (int k = 0; k < Counts.Length; k++)
            {
                var kind = (Kind)k;
                if (kind == Kind.Butterfly && night) continue;
                if (Count(kind) < Counts[k]) TrySpawn(kind, player);
            }
        }

        int Count(Kind kind)
        {
            int n = 0;
            foreach (var c in critters) if (c.kind == kind) n++;
            return n;
        }

        // 한 번에 몇 자리만 시험해 본다(못 찾으면 다음 차례에 다시).
        void TrySpawn(Kind kind, Vector3 player)
        {
            for (int attempt = 0; attempt < 6; attempt++)
            {
                var around = Random.insideUnitCircle.normalized * Random.Range(SpawnNear, SpawnFar);
                var at = player + new Vector3(around.x, 0, around.y);
                if (!Place(kind, at, out var point, out bool floating)) continue;
                Spawn(kind, point, floating);
                return;
            }
        }

        bool Place(Kind kind, Vector3 at, out Vector3 point, out bool floating)
        {
            point = at;
            floating = false;
            if (water == null) return false;
            switch (kind)
            {
                case Kind.Shark:
                    if (water.WaterNear(at, .5f) != WaterKind.Sea || !water.TryGetWaterColumn(at, out float surface, out float depth) || depth < SharkDepth)
                        return false;
                    point = new Vector3(at.x, surface - SharkSwimDepth, at.z);
                    return true;
                case Kind.Goose when Random.value < .5f:
                    // 연못 위에 떠 있는 거위.
                    if (!water.TryGetPondColumn(at, out float pond, out float pondDepth) || pondDepth < .3f) return false;
                    point = new Vector3(at.x, pond - .05f, at.z);
                    floating = true;
                    return true;
            }
            var land = hooks.Land(at);
            if (!land.ok || hooks.Blocked(land.point)) return false;
            point = land.point;
            var near = water.WaterNear(point, 6);
            switch (kind)
            {
                case Kind.Crab: return near == WaterKind.Sea;
                case Kind.Frog:
                case Kind.Goose: return near == WaterKind.Fresh;
                case Kind.Butterfly:
                    point += Vector3.up * Random.Range(.6f, 1.6f);
                    return water.WaterNear(point, 12) != WaterKind.Sea;
                default: return water.WaterNear(point, 10) == WaterKind.None;
            }
        }

        void Spawn(Kind kind, Vector3 at, bool floating)
        {
            var body = new GameObject("Pack " + kind).transform;
            body.SetParent(parent, false);
            body.SetPositionAndRotation(at, Quaternion.Euler(0, Random.Range(0, 360f), 0));
            var species = Species(kind);
            var model = PackModels.Spawn(species, body, Random.Range(.9f, 1.1f));
            var c = new Critter
            {
                kind = kind,
                body = body,
                motion = new PackMotion(model, species),
                goal = at,
                timer = Random.Range(1f, 4f),
                phase = Random.Range(0, 10f),
                floating = floating,
            };
            c.motion.Play(kind == Kind.Butterfly ? "FLY" : kind == Kind.Shark ? "SWIM" : kind == Kind.Viper ? "SLEEP" : "IDLE", true, Random.value);
            critters.Add(c);
        }

        static PackSpecies Species(Kind kind)
        {
            switch (kind)
            {
                case Kind.Crab: return PackSpecies.Crab;
                case Kind.Frog: return PackSpecies.Frog;
                case Kind.Snail: return PackSpecies.Snail;
                case Kind.Butterfly: return PackSpecies.Butterfly;
                case Kind.Goose: return PackSpecies.Goose;
                case Kind.Viper: return PackSpecies.Viper;
                default: return PackSpecies.Shark;
            }
        }

        // 땅 동물(게·개구리·달팽이·거위): 가만히 있다가 가까운 곳으로 걷고, 생존자가 다가오면 반대쪽으로 달아난다.
        void Walk(Critter c, float dt, Vector3 player)
        {
            int k = (int)c.kind;
            var away = Flat(c.body.position - player);
            if (Alarm[k] > 0 && away.sqrMagnitude < Alarm[k] * Alarm[k] && !c.fleeing)
            {
                c.fleeing = true;
                c.goal = c.body.position + away.normalized * FleeDistance;
            }
            var gap = Flat(c.goal - c.body.position);
            if (gap.sqrMagnitude < .04f)
            {
                c.fleeing = false;
                c.motion.Play("IDLE");
                if ((c.timer -= dt) > 0) return;
                c.timer = Random.Range(2f, 6f);
                var step = Random.insideUnitCircle * WanderRange;
                c.goal = c.body.position + new Vector3(step.x, 0, step.y);
                return;
            }
            float speed = c.fleeing ? RunSpeed[k] : WalkSpeed[k];
            var next = c.body.position + gap.normalized * Mathf.Min(gap.magnitude, speed * dt);
            if (c.floating)
            {
                // 연못 위 거위: 물 밖으로 나가지 않는다.
                if (water == null || !water.TryGetPondColumn(next, out float surface, out _))
                {
                    c.goal = c.body.position;
                    return;
                }
                next.y = surface - .05f;
                c.motion.Play("IDLE");
            }
            else
            {
                var land = hooks.Land(next);
                if (!land.ok || hooks.Blocked(land.point) || water != null && water.TryGetPondColumn(land.point, out _, out float depth) && depth > .15f)
                {
                    // 막히면 다른 곳을 고른다.
                    c.goal = c.body.position;
                    c.fleeing = false;
                    return;
                }
                next = land.point;
                c.motion.Play(c.fleeing && c.motion.Has("RUN") ? "RUN" : "WALK");
            }
            c.body.position = next;
            // 게는 옆으로 걷는다.
            var face = c.kind == Kind.Crab ? Quaternion.LookRotation(Vector3.Cross(Vector3.up, gap.normalized)) : Quaternion.LookRotation(gap.normalized);
            c.body.rotation = Quaternion.RotateTowards(c.body.rotation, face, 360 * dt);
        }

        // 나비: 둘레 몇 m 안을 오르내리며 날아다닌다.
        void Flutter(Critter c, float dt)
        {
            c.phase += dt;
            var gap = c.goal - c.body.position;
            if (gap.sqrMagnitude < .05f || (c.timer -= dt) < 0)
            {
                c.timer = Random.Range(2f, 5f);
                var step = Random.insideUnitCircle * 3;
                var at = c.body.position + new Vector3(step.x, 0, step.y);
                var land = hooks.Land(at);
                if (land.ok) c.goal = land.point + Vector3.up * Random.Range(.5f, 1.8f);
                return;
            }
            var move = gap.normalized * (WalkSpeed[(int)Kind.Butterfly] * dt);
            move.y += Mathf.Sin(c.phase * 7) * .6f * dt;
            c.body.position += move;
            var flat = Flat(gap);
            if (flat.sqrMagnitude > 1e-4f) c.body.rotation = Quaternion.RotateTowards(c.body.rotation, Quaternion.LookRotation(flat), 270 * dt);
        }

        // 독사: 자다가 생존자가 오면 고개를 들고 쉿, 더 오면 문다. 문 뒤에는 잠깐 쉰다.
        void Viper(Critter c, float dt, Vector3 player)
        {
            c.cooldown -= dt;
            var toPlayer = Flat(player - c.body.position);
            float gap = toPlayer.magnitude;
            if (c.motion.Current == "ATTACK" && !c.motion.Finished) return;
            if (gap > ViperWarn)
            {
                c.motion.Play(gap > ViperWarn * 2 ? "SLEEP" : "IDLE");
                return;
            }
            if (toPlayer.sqrMagnitude > 1e-4f)
                c.body.rotation = Quaternion.RotateTowards(c.body.rotation, Quaternion.LookRotation(toPlayer), 200 * dt);
            if (gap > ViperStrike || c.cooldown > 0)
            {
                c.motion.Play("HISS", c.motion.Current == "HISS" && c.motion.Finished);
                return;
            }
            c.cooldown = ViperRest;
            c.motion.Play("ATTACK", true);
            if (hooks.Bite(c.body.position, toPlayer.normalized * .1f, ViperDamage))
            {
                hooks.Venom();
                hooks.Notify("독사에게 물렸어요! 독이 퍼져요");
            }
        }

        // 상어: 깊은 바다를 천천히 돌다가, 생존자가 바다에서 헤엄치면 쫓아와 문다.
        void Shark(Critter c, float dt, Vector3 player, bool inSea)
        {
            c.cooldown -= dt;
            var toPlayer = player - c.body.position;
            bool hunting = inSea && Flat(toPlayer).sqrMagnitude < SharkHunt * SharkHunt && c.cooldown <= 0;
            if (hunting && !sharkWarned)
            {
                sharkWarned = true;
                hooks.Notify("물속에 커다란 그림자가… 바다에서 나가세요!");
            }
            if (!inSea) sharkWarned = false;
            Vector3 target;
            if (hunting)
            {
                target = player;
                if (toPlayer.magnitude < SharkBiteReach)
                {
                    c.cooldown = SharkRest;
                    c.motion.Play("ATTACK", true);
                    hooks.Bite(c.body.position, Flat(toPlayer).normalized * .5f, SharkDamage);
                    // 물고 나서 반대쪽으로 빠진다.
                    c.goal = c.body.position - Flat(toPlayer).normalized * 15;
                    return;
                }
            }
            else
            {
                if (Flat(c.goal - c.body.position).sqrMagnitude < 4 || (c.timer -= dt) < 0)
                {
                    c.timer = Random.Range(6f, 12f);
                    var step = Random.insideUnitCircle.normalized * Random.Range(8f, 16f);
                    var at = c.body.position + new Vector3(step.x, 0, step.y);
                    if (water != null && water.WaterNear(at, .5f) == WaterKind.Sea && water.TryGetWaterColumn(at, out float s, out float d) && d >= SharkDepth)
                        c.goal = new Vector3(at.x, s - SharkSwimDepth, at.z);
                }
                target = c.goal;
            }
            if (c.motion.Current == "ATTACK" && !c.motion.Finished) return;
            float speed = hunting ? RunSpeed[(int)Kind.Shark] : WalkSpeed[(int)Kind.Shark];
            c.motion.Play(hunting ? "DASH" : "SWIM");
            var dir = Flat(target - c.body.position);
            if (dir.sqrMagnitude < 1e-4f) return;
            var next = c.body.position + c.body.forward * (speed * dt);
            // 얕은 곳으로는 들어가지 않는다(물가에 걸리지 않게). 수면 높이는 그 자리 기준.
            if (water != null && water.WaterNear(next, .5f) == WaterKind.Sea && water.TryGetWaterColumn(next, out float surface, out float depth) && depth >= SharkDepth * .8f)
            {
                next.y = Mathf.MoveTowards(c.body.position.y, hunting ? Mathf.Min(player.y, surface - .6f) : surface - SharkSwimDepth, dt);
                c.body.position = next;
            }
            else c.goal = c.body.position - c.body.forward * 10;
            c.body.rotation = Quaternion.RotateTowards(c.body.rotation, Quaternion.LookRotation(dir.normalized), (hunting ? 90 : 35) * dt);
        }

        void Remove(int i)
        {
            var c = critters[i];
            c.motion.Dispose();
            if (c.body) Object.Destroy(c.body.gameObject);
            critters.RemoveAt(i);
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0;
            return v;
        }

        public void Dispose()
        {
            for (int i = critters.Count - 1; i >= 0; i--) Remove(i);
        }
    }
}

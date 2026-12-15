using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 섬 둘레 작은 동물과 물속 위험(preview/animal, 12-15). Animal pack 모델을 쓴다.
    // - 게: 바닷가 모래, 옆으로 걷다가 가까이 오면 재빨리 달아난다. 맨손(E)으로 잡거나 화살·창으로 잡는다.
    //   맨손으로 산 게를 잡으면 CrabPinch 확률로 집게에 찔려 출혈.
    // - 상어: 섬에서 멀리 떨어진 깊은 바다(SharkDepth 이상)에만 산다. 생존자가 그 바다에서 헤엄치면 다가와 문다(출혈).
    //   화살·창에 SharkHealth번 맞으면 죽어 수면 가까이 떠오르고, 다가가 E로 고기를 얻는다.
    // - 개구리·달팽이·나비·거위·독사: 12-15 사용자 요청으로 보류(Counts 0). 움직임 코드는 다시 쓸 수 있게 남겨 둔다.
    // 생존자 둘레에서만 만들고 멀어지면 없앤다. 멀티에서는 PC마다 따로 움직인다(나무 위 다람쥐·새처럼 맞추지 않음).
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

        /// <summary>E로 잡을 수 있는 것.</summary>
        public enum Catch { None, Crab, DeadCrab, Shark }

        enum Kind { Crab, Frog, Snail, Butterfly, Goose, Viper, Shark }

        // 종류마다 생존자 둘레에 두는 수. 개구리·달팽이·나비·거위·독사는 보류(0).
        static readonly int[] Counts = { 4, 0, 0, 0, 0, 0, 1 };
        // 만드는 거리(m). 모두에게서 Despawn보다 멀면 없앤다. 상어는 먼바다에 있어서 더 멀리까지 둔다.
        const float SpawnNear = 14, SpawnFar = 40, Despawn = 60, SpawnEvery = .7f;
        const float SharkSpawnNear = 30, SharkSpawnFar = 80, SharkDespawn = 110;
        // 땅 동물: 돌아다니는 반경(m), 걷기·달아나기 빠르기(m/s), 알아채는 거리(m).
        static readonly float[] WalkSpeed = { .35f, .5f, .03f, 1.2f, .6f, .35f, 2.2f };
        static readonly float[] RunSpeed = { 1.6f, 2.2f, .03f, 2f, 2.6f, 1.4f, 5f };
        static readonly float[] Alarm = { 3, 3, 0, 0, 5, 0, 0 };
        const float WanderRange = 4, FleeDistance = 7;
        // 독사(보류): 쉿 하는 거리, 무는 거리, 피해, 다시 물 때까지(초).
        const float ViperWarn = 4, ViperStrike = 1.3f, ViperDamage = 8, ViperRest = 3;
        // 상어: 바다 수심이 이만큼은 돼야 산다(물가에서 대략 50m 밖), 수면 아래 깊이, 생존자를 쫓는 거리, 무는 거리, 피해, 다시 물 때까지(초).
        const float SharkDepth = 8, SharkSwimDepth = 1.1f, SharkHunt = 22, SharkBiteReach = 2.2f, SharkDamage = 20, SharkRest = 5;
        // 사냥: 체력(화살 1, 창 2), 맨손으로 잡는 거리, 산 게를 잡다 찔릴 확률, 죽은 상어에게서 고기를 얻는 거리.
        const int CrabHealth = 1, SharkHealth = 6;
        public const float CatchReach = 1.4f, SharkReach = 4f, CrabPinch = .05f;
        // 맞을 판정 크기(모델 크기 1 기준, m). 게는 공, 상어는 꼬리~주둥이 캡슐.
        const float CrabRadius = .2f, SharkTail = 2.4f, SharkNose = 1.8f, SharkRadius = .75f;
        // 죽은 상어가 떠오르는 깊이(수면 아래, m).
        const float SharkFloat = .5f;

        sealed class Critter
        {
            public Kind kind;
            public Transform body, model;
            public PackMotion motion;
            public Vector3 goal;
            public float timer, cooldown, phase, size;
            public int health;
            public bool fleeing, floating, dead;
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
                float far = c.kind == Kind.Shark ? SharkDespawn : Despawn;
                if (!c.body || Flat(c.body.position - player).sqrMagnitude > far * far || night && c.kind == Kind.Butterfly)
                {
                    Remove(i);
                    continue;
                }
                if (c.dead) Dead(c, dt);
                else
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
            bool shark = kind == Kind.Shark;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                var around = Random.insideUnitCircle.normalized * (shark ? Random.Range(SharkSpawnNear, SharkSpawnFar) : Random.Range(SpawnNear, SpawnFar));
                var at = player + new Vector3(around.x, 0, around.y);
                if (!Place(kind, at, out var point, out bool floating)) continue;
                Spawn(kind, point, floating);
                return;
            }
        }

        bool DeepSea(Vector3 at, float depthNeeded, out float surface) =>
            water.WaterNear(at, .5f) == WaterKind.Sea & water.TryGetWaterColumn(at, out surface, out float depth) && depth >= depthNeeded;

        bool Place(Kind kind, Vector3 at, out Vector3 point, out bool floating)
        {
            point = at;
            floating = false;
            if (water == null) return false;
            switch (kind)
            {
                case Kind.Shark:
                    if (!DeepSea(at, SharkDepth, out float surface)) return false;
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
            float size = Random.Range(.9f, 1.1f);
            var model = PackModels.Spawn(species, body, size);
            var c = new Critter
            {
                kind = kind,
                body = body,
                model = model.transform,
                motion = new PackMotion(model, species),
                goal = at,
                timer = Random.Range(1f, 4f),
                phase = Random.Range(0, 10f),
                size = PackModels.Scale(species) * size,
                health = kind == Kind.Shark ? SharkHealth : CrabHealth,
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

        // ---- 사냥

        /// <summary>
        /// 화살·창이 ray를 따라 length(m) 안에서 산 게·상어에 맞으면 피해(damage, 화살 1·창 2)를 주고 true.
        /// point: 맞은 자리, bone: 화살을 꽂을 곳(모델). 죽으면 그 자리에 쓰러진다.
        /// </summary>
        public bool Strike(Ray ray, float length, int damage, out Vector3 point, out Transform bone)
        {
            point = Vector3.zero;
            bone = null;
            Critter best = null;
            float nearest = length;
            foreach (var c in critters)
            {
                if (c.dead || c.kind != Kind.Crab && c.kind != Kind.Shark) continue;
                float at;
                if (c.kind == Kind.Crab)
                {
                    var center = c.body.position + Vector3.up * (.06f * c.size);
                    if (!SphereHit(ray, center, CrabRadius * c.size, nearest, out at)) continue;
                }
                else if (!CapsuleHit(ray, c.body.TransformPoint(0, 0, -SharkTail * c.size), c.body.TransformPoint(0, 0, SharkNose * c.size),
                             SharkRadius * c.size, nearest, out at)) continue;
                nearest = at;
                best = c;
            }
            if (best == null) return false;
            point = ray.GetPoint(nearest);
            bone = best.body;
            Hurt(best, damage, ray.direction);
            return true;
        }

        void Hurt(Critter c, int damage, Vector3 from)
        {
            c.health -= damage;
            if (c.health <= 0)
            {
                c.dead = true;
                c.motion.Play("DIE", true);
                if (c.kind == Kind.Shark) hooks.Notify("상어를 잡았어요! 떠오르면 다가가서 [E]");
                return;
            }
            if (c.kind != Kind.Shark) return;
            // 상어는 맞으면 사냥을 멈추고 화살이 온 쪽 반대로 빠졌다가 다시 온다.
            c.cooldown = SharkRest;
            var away = Flat(from);
            if (away.sqrMagnitude > 1e-4f) c.goal = c.body.position + away.normalized * 15;
            c.motion.Play("DASH");
        }

        // 죽은 게는 그 자리에 쓰러져 있다. 죽은 상어는 천천히 수면 가까이 떠오른다.
        void Dead(Critter c, float dt)
        {
            if (c.kind != Kind.Shark || water == null || !water.TryGetWaterColumn(c.body.position, out float surface, out _)) return;
            var p = c.body.position;
            p.y = Mathf.MoveTowards(p.y, surface - SharkFloat, .5f * dt);
            c.body.position = p;
        }

        /// <summary>player 손이 닿는 곳의 잡을 거리(게 CatchReach, 죽은 상어 SharkReach) 안 가장 가까운 것.</summary>
        public Catch Nearest(Vector3 player)
        {
            var found = Find(player, out _);
            return found == null ? Catch.None : found.kind == Kind.Shark ? Catch.Shark : found.dead ? Catch.DeadCrab : Catch.Crab;
        }

        Critter Find(Vector3 player, out int index)
        {
            index = -1;
            float best = float.MaxValue;
            for (int i = 0; i < critters.Count; i++)
            {
                var c = critters[i];
                float reach;
                if (c.kind == Kind.Crab) reach = CatchReach;
                else if (c.kind == Kind.Shark && c.dead) reach = SharkReach;
                else continue;
                var gap = c.body.position - player;
                if (Mathf.Abs(gap.y) > reach + 1) continue;
                float d = Flat(gap).sqrMagnitude;
                if (d > reach * reach || d >= best) continue;
                best = d;
                index = i;
            }
            return index >= 0 ? critters[index] : null;
        }

        /// <summary>가장 가까운 것을 잡아 없애고 무엇이었는지 돌려준다(Nearest와 같은 것).</summary>
        public Catch Take(Vector3 player)
        {
            var c = Find(player, out int index);
            if (c == null) return Catch.None;
            var what = c.kind == Kind.Shark ? Catch.Shark : c.dead ? Catch.DeadCrab : Catch.Crab;
            Remove(index);
            return what;
        }

        static bool SphereHit(Ray ray, Vector3 center, float radius, float length, out float at)
        {
            at = Vector3.Dot(center - ray.origin, ray.direction);
            if (at < 0 || at > length) return false;
            return (ray.GetPoint(at) - center).sqrMagnitude <= radius * radius;
        }

        // 선분 a~b 둘레 radius 캡슐과 ray가 length 안에서 만나는지(가장 가까운 점 어림, 짧은 화살 한 걸음이면 충분).
        static bool CapsuleHit(Ray ray, Vector3 a, Vector3 b, float radius, float length, out float at)
        {
            at = length;
            var end = ray.GetPoint(length);
            ClosestPoints(ray.origin, end, a, b, out float s, out var onRay, out var onBody);
            if ((onRay - onBody).sqrMagnitude > radius * radius) return false;
            at = s * length;
            return true;
        }

        static void ClosestPoints(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out float s, out Vector3 c1, out Vector3 c2)
        {
            var d1 = q1 - p1;
            var d2 = q2 - p2;
            var r = p1 - p2;
            float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
            float t;
            if (a < 1e-6f) { s = 0; t = Mathf.Clamp01(f / e); }
            else
            {
                float c = Vector3.Dot(d1, r);
                float b = Vector3.Dot(d1, d2);
                float denom = a * e - b * b;
                s = denom > 1e-6f ? Mathf.Clamp01((b * f - c * e) / denom) : 0;
                t = (b * s + f) / e;
                if (t < 0) { t = 0; s = Mathf.Clamp01(-c / a); }
                else if (t > 1) { t = 1; s = Mathf.Clamp01((b - c) / a); }
            }
            c1 = p1 + d1 * s;
            c2 = p2 + d2 * t;
        }

        // ---- 움직임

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

        // 나비(보류): 둘레 몇 m 안을 오르내리며 날아다닌다.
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

        // 독사(보류): 자다가 생존자가 오면 고개를 들고 쉿, 더 오면 문다. 문 뒤에는 잠깐 쉰다.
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

        // 상어: 먼바다 깊은 곳을 천천히 돌다가, 생존자가 그 바다에서 헤엄치면 쫓아와 문다.
        // 깊이가 SharkDepth의 0.8배보다 얕은 곳으로는 들어가지 않아서 섬 가까이에는 오지 않는다.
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
                    if (water != null && DeepSea(at, SharkDepth, out float s)) c.goal = new Vector3(at.x, s - SharkSwimDepth, at.z);
                }
                target = c.goal;
            }
            if (c.motion.Current == "ATTACK" && !c.motion.Finished) return;
            float speed = hunting ? RunSpeed[(int)Kind.Shark] : WalkSpeed[(int)Kind.Shark];
            c.motion.Play(hunting || c.cooldown > SharkRest - 2 ? "DASH" : "SWIM");
            var dir = Flat(target - c.body.position);
            if (dir.sqrMagnitude < 1e-4f) return;
            var next = c.body.position + c.body.forward * (speed * dt);
            // 얕은 곳으로는 들어가지 않는다(섬 가까이 오지 않게). 수면 높이는 그 자리 기준.
            if (water != null && DeepSea(next, SharkDepth * .8f, out float surface))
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
            if (c.body)
            {
                // 꽂힌 화살은 몸과 같이 없애지 않고 그 자리에 남긴다(회수할 수 있게).
                for (int k = c.body.childCount - 1; k >= 0; k--)
                {
                    var child = c.body.GetChild(k);
                    if (child != c.model) child.SetParent(parent, true);
                }
                Object.Destroy(c.body.gameObject);
            }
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

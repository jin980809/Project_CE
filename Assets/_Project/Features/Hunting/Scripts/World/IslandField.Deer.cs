using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 사슴(FieldDeer)을 섬에 두고 움직이는 부분. 늑대와 같은 방식이라 맞히기·손질·멀티 동기화는 늑대 옆에 한 줄씩 붙어 있고,
    // 사슴만의 목록·만들기·치우기는 여기에 모은다. 서식지 모드에서는 WildlifeSpawner가 늑대 영역 밖에 무리를 낸다.
    public sealed partial class IslandField
    {
        // preview/animal(12-15): Animal pack 사슴. 무리마다 한 마리(우두머리)는 예전 CastEmber 사슴을 수사슴으로 쓴다(12-17).
        const string DeerModel = "Hunting/Models/Pack/Deer/Deer_Rig", StagModel = "Hunting/Models/FieldDeer";
        // CastEmber 사슴은 원본이 작아서(머리 높이 약 1m) 1.5배로 키운다. 걸음 박자·화살 판정·랙돌은 몸 크기를 따라간다.
        const float DeerScale = 1.5f;
        // 무리를 처음 둘 때 사슴 사이 거리(m).
        const float HerdSpread = 3;

        readonly List<FieldDeer> deer = new List<FieldDeer>();
        Transform deerRoot;
        int deerCount;

        void SpawnDeer()
        {
            if (!Resources.Load<GameObject>(DeerModel)) throw new System.InvalidOperationException("FieldDeer model missing");
            deerRoot = new GameObject("Field deer").transform;
            deerRoot.SetParent(transform, false);
        }

        void TickDeer(float dt)
        {
            foreach (var d in deer)
            {
                if (RemoteWildlife && !d.Dead)
                {
                    d.Follow(dt);
                    continue;
                }
                var target = BoarTarget(d.Body.position, out bool running, out _, true);
                d.Tick(dt, target, running);
            }
        }

        FieldDeer AddDeerAt(Vector3 point, Quaternion rotation, bool stag = false)
        {
            var body = new GameObject("Deer " + (++deerCount)).transform;
            body.SetParent(deerRoot, false);
            body.SetPositionAndRotation(point, rotation);
            body.localScale = Vector3.one * DeerScale;
            // 사슴은 자기 머티리얼(텍스처 털)을 그대로 쓴다. 수사슴 모델이 없으면 보통 사슴으로 둔다.
            var stagPrefab = stag ? Resources.Load<GameObject>(StagModel) : null;
            if (stag && !stagPrefab) Debug.LogWarning("[Deer] 수사슴 모델(" + StagModel + ")이 없어 보통 사슴으로 둡니다.");
            stag = stagPrefab != null;
            var model = Instantiate(stag ? stagPrefab : Resources.Load<GameObject>(DeerModel), body, false);
            var d = new FieldDeer(this, body, model, fur, stag);
            deer.Add(d);
            d.NetId = Announce(stag ? WildlifeKind.Stag : WildlifeKind.Deer, d, body);
            return d;
        }

        // point 둘레에 count마리 무리. 첫 마리가 우두머리이고 수사슴이다(12-17: 무리마다 한 마리).
        int AddDeerHerd(Vector3 point, int count)
        {
            var herd = new DeerHerd();
            float yaw = Random.Range(0f, 360f);
            for (int i = 0; i < count; i++)
            {
                var at = i == 0 ? point : point + Quaternion.Euler(0, yaw + i * 95, 0) * Vector3.forward * HerdSpread;
                if (!OpenGround(at, out var ground, out _)) continue;
                var d = AddDeerAt(ground, Quaternion.Euler(0, yaw + Random.Range(-40f, 40f), 0), herd.Members.Count == 0);
                d.Herd = herd;
                herd.Members.Add(d);
            }
            return herd.Members.Count;
        }

        /// <summary>point 근처에 count마리 사슴 무리를 내보낸다. 한 마리도 못 두면 false.</summary>
        internal bool SpawnDeerHerdNear(Vector3 point, int count)
        {
            if (!OpenGround(point, out var ground, out _)) return false;
            return AddDeerHerd(ground, count) > 0;
        }

        /// <summary>살아 있는 사슴 무리 수(평면 거리 radius 안에 우두머리가 있는 무리).</summary>
        internal int CountDeerHerds(Vector3 around, float radius)
        {
            int count = 0;
            foreach (var d in deer)
                if (!d.Dead && (d.Herd == null || d.Herd.Leader == d) && FlatGap(d.Body.position, around) < radius * radius) count++;
            return count;
        }

        /// <summary>around에서 range 안의 가장 가까운 살아 있는 늑대 위치. 사슴이 달아날 때 본다.</summary>
        internal bool NearestWolf(Vector3 around, float range, out Vector3 point)
        {
            point = default;
            float best = range * range;
            bool found = false;
            foreach (var w in wolves)
            {
                if (w.Dead) continue;
                float gap = FlatGap(w.Body.position, around);
                if (gap >= best) continue;
                best = gap;
                point = w.Body.position;
                found = true;
            }
            return found;
        }

        void RemoveDeer(FieldDeer d)
        {
            d.Herd?.Members.Remove(d);
            for (int i = arrows.Count - 1; i >= 0; i--)
                if (arrows[i].deer == d) arrows.RemoveAt(i);
            deer.Remove(d);
            Forget(d.NetId);
            d.Dispose();
            // 박힌 화살은 뼈의 자식이라 같이 사라진다.
            Destroy(d.Body.gameObject);
        }

        void DespawnDeerBeyond(Vector3 from, float r2)
        {
            for (int i = deer.Count - 1; i >= 0; i--)
            {
                var d = deer[i];
                if (!d.Dead && FarFromAll(d.Body.position, from, r2) && !InView(d.Body.position)) RemoveDeer(d);
            }
        }

        // 쓰러진 사슴 중 손이 닿는 가장 가까운 것. 몸이 커서 몸통 중심이 조금 멀어도 닿는다.
        void NearestDeerCarcass(ref object best, ref float bestGap)
        {
            foreach (var d in deer)
            {
                if (!d.Lying || Mathf.Abs(d.Center.y - _player.position.y) > PickHeight) continue;
                float reach = Mathf.Max(0, Mathf.Sqrt(Gap(d.Center)) - BoarReachBonus), gap = reach * reach;
                if (!Facing(d.Center, reach)) continue;
                if (gap >= bestGap) continue;
                bestGap = gap;
                best = d;
            }
        }

        // 창 찌르기가 닿는 사슴. 몸통·코 중 가까운 쪽으로 재고, 몸통 쪽 점으로 맞힌다.
        bool MeleeHitDeer(Vector3 origin, Vector3 ahead, Vector3 blow, ref Vector3 struck)
        {
            bool any = false;
            for (int i = 0; i < deer.Count; i++)
            {
                var d = deer[i];
                if (d.Dead) continue;
                var at = (d.Nose - origin).sqrMagnitude < (d.Body.position - origin).sqrMagnitude ? d.Nose : d.Body.position;
                if (!InSwing(at, origin, ahead)) continue;
                struck = d.Body.position + Vector3.up * .7f;
                HitAnimal(d, blow, struck);
                any = true;
            }
            return any;
        }
    }
}

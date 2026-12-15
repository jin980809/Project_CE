using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 늑대(FieldWolf)를 섬에 두고 움직이는 부분. 멧돼지와 같은 방식이라 맞히기·손질·멀티 동기화는 멧돼지 옆에 한 줄씩 붙어 있고,
    // 늑대만의 목록·만들기·치우기는 여기에 모은다. IslandField.cs가 길어서 나눴다.
    public sealed partial class IslandField
    {
        // preview/animal(12-15): Animal pack 늑대. 예전 CastEmber 모델은 "Hunting/Models/FieldWolf".
        const string WolfModel = "Hunting/Models/Pack/Wolf/Wolf_Rig";
        // CastEmber 늑대는 원본 크기가 작아서(어깨 약 0.45m) 1.5배로 키운다. 걸음 박자·화살 판정·랙돌은 몸 크기를 따라간다.
        const float WolfScale = 1.5f;

        readonly List<FieldWolf> wolves = new List<FieldWolf>();
        Transform wolfRoot;
        int wolfCount;

        // 장면에 둔 늑대 자리(HuntSpot Wolf)마다 한 마리. 서식지 모드에서는 WildlifeSpawner가 가끔 내보낸다.
        void SpawnWolves()
        {
            if (!Resources.Load<GameObject>(WolfModel)) throw new System.InvalidOperationException("FieldWolf model missing");
            wolfRoot = new GameObject("Field wolves").transform;
            wolfRoot.SetParent(transform, false);
            if (RemoteWildlife) return;
            foreach (var (centre, radius) in Spots(HuntSpot.Kind.Wolf))
            {
                var offset = Random.insideUnitCircle * radius;
                if (OpenGround(centre + new Vector3(offset.x, 0, offset.y), out var ground, out var normal))
                    AddWolf(ground, Random.Range(0f, 360f));
            }
        }

        void TickWolves(float dt)
        {
            foreach (var wolf in wolves)
            {
                if (RemoteWildlife && !wolf.Dead)
                {
                    wolf.Follow(dt);
                    continue;
                }
                // 노릴 사람 고르기는 멧돼지와 같다(쓰러지지 않은 사람 중 가장 가까운 사람).
                var target = BoarTarget(wolf.Body.position, out bool targetRunning, out bool targetable);
                wolf.Tick(dt, target, targetRunning, targetable);
            }
        }

        void AddWolf(Vector3 point, float yaw)
        {
            var forward = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            AddWolfAt(point, Quaternion.LookRotation(Vector3.ProjectOnPlane(forward, Vector3.up), Vector3.up));
        }

        FieldWolf AddWolfAt(Vector3 point, Quaternion rotation)
        {
            var body = new GameObject("Wolf " + (++wolfCount)).transform;
            body.SetParent(wolfRoot, false);
            body.SetPositionAndRotation(point, rotation);
            body.localScale = Vector3.one * WolfScale;
            // 늑대는 자기 머티리얼(PackWolf, 텍스처 털)을 그대로 쓴다. 팔레트 머티리얼로 바꾸지 않는다.
            var model = Instantiate(Resources.Load<GameObject>(WolfModel), body, false);
            var wolf = new FieldWolf(this, body, model, fur);
            wolves.Add(wolf);
            wolf.NetId = Announce(WildlifeKind.Wolf, wolf, body);
            return wolf;
        }

        // 무리 한 떼: point 둘레에 count마리. 첫 마리가 우두머리. home·radius는 무리가 돌아다니는 영역.
        internal int AddWolfPack(Vector3 point, Vector3 home, float radius, int count, bool resident = false)
        {
            var pack = new WolfPack(home, radius) { Resident = resident };
            float yaw = Random.Range(0f, 360f);
            for (int i = 0; i < count; i++)
            {
                var at = i == 0 ? point : point + Quaternion.Euler(0, yaw + i * 120, 0) * Vector3.forward * PackSpread;
                if (!OpenGround(at, out var ground, out _)) continue;
                var wolf = AddWolfAt(ground, Quaternion.Euler(0, yaw + Random.Range(-25f, 25f), 0));
                wolf.Pack = pack;
                pack.Members.Add(wolf);
            }
            return pack.Members.Count;
        }

        // 무리를 처음 둘 때 늑대 사이 거리(m).
        const float PackSpread = 2.5f;
        // 늑대가 들어가지 않는 곳: 켜진 불(모닥불·횃불 등 FireSource)에서 FireRepel(m), 텐트(LieSpot)에서 TentRepel(m) 안.
        const float FireRepel = 8, TentRepel = 5;

        /// <summary>늑대가 다가가지 않는 자리(켜진 불·텐트 곁, 짐승이 못 들어가는 깊은 연못 물)면 true.</summary>
        internal bool Repels(Vector3 point)
        {
            if (DeepWater(point)) return true;
            var fires = FireSource.All;
            for (int i = 0; i < fires.Count; i++)
                if (fires[i].Lit && FlatGap(fires[i].Position, point) < FireRepel * FireRepel) return true;
            foreach (var spot in lieSpots)
                if (spot != null && FlatGap(spot.transform.position, point) < TentRepel * TentRepel) return true;
            return false;
        }

        /// <summary>
        /// 이 PC 생존자가 남긴 핏방울 중 around에서 range 안, youngerThan초보다 새로운 것 가운데 가장 새로운 방울.
        /// 늑대가 핏자국을 따라간다(기획 시트 Animal: 늑대 TrackBlood). 불·텐트 곁 방울은 무시한다.
        /// </summary>
        internal bool BloodScent(Vector3 around, float range, float youngerThan, out Vector3 point, out float age)
        {
            point = default;
            age = 0;
            if (bloodTrail == null || !bloodTrail.Freshest(around, range, youngerThan, out point, out age)) return false;
            return !Repels(point);
        }

        void RemoveWolf(FieldWolf w)
        {
            w.Pack?.Members.Remove(w);
            for (int i = arrows.Count - 1; i >= 0; i--)
                if (arrows[i].wolf == w) arrows.RemoveAt(i);
            wolves.Remove(w);
            Forget(w.NetId);
            w.Dispose();
            // 박힌 화살은 뼈의 자식이라 같이 사라진다.
            Destroy(w.Body.gameObject);
        }

        /// <summary>살아 있는 늑대 수 (평면 거리 radius 안).</summary>
        internal int CountWolves(Vector3 around, float radius)
        {
            int count = 0;
            foreach (var w in wolves)
                if (!w.Dead && FlatGap(w.Body.position, around) < radius * radius) count++;
            return count;
        }

        /// <summary>point 근처의 탁 트인 땅에 늑대를 내보낸다. 자리가 없으면 false.</summary>
        internal bool SpawnWolfNear(Vector3 point)
        {
            if (!OpenGround(point, out var ground, out _)) return false;
            AddWolf(ground, Random.Range(0f, 360f));
            return true;
        }

        /// <summary>point 근처에 count마리 무리를 내보낸다(영역 home·radius, resident면 늑대 서식지 상주 무리). 한 마리도 못 두면 false.</summary>
        internal bool SpawnWolfPackNear(Vector3 point, Vector3 home, float radius, int count, bool resident = false)
        {
            if (!OpenGround(point, out var ground, out _)) return false;
            return AddWolfPack(ground, home, radius, count, resident) > 0;
        }

        void DespawnWolvesBeyond(Vector3 from, float r2)
        {
            for (int i = wolves.Count - 1; i >= 0; i--)
            {
                var w = wolves[i];
                // 상주 무리는 더 멀리 떠나야 치운다(서식지에 늘 늑대가 보이게).
                float limit = w.Pack != null && w.Pack.Resident ? Mathf.Max(r2, WolfPack.ResidentKeep * WolfPack.ResidentKeep) : r2;
                if (!w.Dead && FarFromAll(w.Body.position, from, limit) && !InView(w.Body.position)) RemoveWolf(w);
            }
        }

        // 쉬는 곳 판정: 살아 있는 늑대가 가까우면 정상 휴식이 아니다.
        bool WolfNear()
        {
            foreach (var w in wolves)
                if (!w.Dead && (w.Center - _player.position).sqrMagnitude < RestDanger * RestDanger) return true;
            return false;
        }

        // 쓰러진 늑대 중 손이 닿는 가장 가까운 것. 멧돼지처럼 몸이 커서 몸통 중심이 조금 멀어도 닿는다.
        void NearestWolfCarcass(ref object best, ref float bestGap)
        {
            foreach (var w in wolves)
            {
                if (!w.Lying || Mathf.Abs(w.Center.y - _player.position.y) > PickHeight) continue;
                float reach = Mathf.Max(0, Mathf.Sqrt(Gap(w.Center)) - BoarReachBonus), gap = reach * reach;
                if (!Facing(w.Center, reach)) continue;
                if (gap >= bestGap) continue;
                bestGap = gap;
                best = w;
            }
        }

        // 창 찌르기가 닿는 늑대. 멧돼지처럼 몸통·코 중 가까운 쪽으로 재고, 몸통 쪽 점으로 맞힌다(창은 몸통 1).
        bool MeleeHitWolves(Vector3 origin, Vector3 ahead, Vector3 blow, ref Vector3 struck)
        {
            bool any = false;
            for (int i = 0; i < wolves.Count; i++)
            {
                var w = wolves[i];
                if (w.Dead) continue;
                var at = (w.Nose - origin).sqrMagnitude < (w.Body.position - origin).sqrMagnitude ? w.Nose : w.Body.position;
                if (!InSwing(at, origin, ahead)) continue;
                struck = w.Body.position + Vector3.up * .4f;
                HitAnimal(w, blow, struck);
                any = true;
            }
            return any;
        }

#if UNITY_EDITOR
        // 테스트용(에디터에서만 F7): 바라보는 쪽 앞 DebugWolfDistance 떨어진 땅에 늑대 무리(DebugPackSize마리).
        const float DebugWolfDistance = 12;
        const int DebugPackSize = 3;

        void DebugSummonWolf()
        {
            if (!HuntInput.DebugWolfPressed || RemoteWildlife) return;
            var point = _player.position + Flat(_player.forward) * DebugWolfDistance;
            if (!OpenGround(point, out var ground, out _))
            {
                camp.Notify("[테스트] 늑대를 둘 땅이 없어요");
                return;
            }
            AddWolfPack(ground, ground, 40, DebugPackSize);
            camp.Notify("[테스트] 늑대 무리 소환");
        }
#endif
    }
}

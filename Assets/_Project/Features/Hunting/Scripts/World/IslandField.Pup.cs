using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 새끼 늑대(FieldWolfPup, GDD 4-1)를 늑대 굴 안에 두고 움직이는 부분. 맞히기·손질·멀티 동기화는 사슴 옆에 한 줄씩 붙어 있고,
    // 새끼만의 목록·만들기·치우기는 여기에 모은다. 굴에 언제 몇 마리 둘지는 WildlifeSpawner가 정한다.
    public sealed partial class IslandField
    {
        const string PupModel = "Hunting/Models/WolfPup/CE_WolfPup";
        // 원본(코~엉덩이 약 0.46m)은 1.5배로 키운 다 큰 늑대 옆에서 너무 작아 보여(12-16 사용자) 같은 비율로 키운다. 속도·걸음·화살 판정은 몸 크기를 따라간다.
        const float PupScale = 1.5f;
        // 굴 가운데(통 자리)에서 새끼를 두는 거리(m).
        const float PupSpreadMin = 1.2f, PupSpreadMax = 2.6f;
        // 둥지에 눕힐 때 둥지 가운데에서 떨어진 거리(m).
        const float NestSpreadMin = .25f, NestSpreadMax = .55f;
        // 찾은 땅이 굴 바닥보다 이만큼(m) 넘게 높거나 낮으면 굴 지붕·바깥 비탈을 찾은 것으로 보고 굴 바닥 높이를 쓴다.
        const float PupFloorSlack = .8f;

        readonly List<FieldWolfPup> pups = new List<FieldWolfPup>();
        Transform pupRoot;
        int pupCount;

        /// <summary>방장(혼자): 새끼 늑대가 맞았다(HP 1이라 곧 쓰러짐). 달아났던 무리가 굴 입구로 몰려온다(WildlifeSpawner).</summary>
        internal event System.Action<FieldWolfPup> PupHurt;

        void SpawnPupRoot()
        {
            pupRoot = new GameObject("Field wolf pups").transform;
            pupRoot.SetParent(transform, false);
        }

        void TickPups(float dt)
        {
            foreach (var p in pups)
            {
                if (RemoteWildlife && !p.Dead)
                {
                    p.Follow(dt);
                    continue;
                }
                var target = BoarTarget(p.Body.position, out bool running, out _, true);
                p.Tick(dt, target, running);
            }
        }

        FieldWolfPup AddPupAt(Vector3 point, Quaternion rotation, Vector3 home)
        {
            var prefab = Resources.Load<GameObject>(PupModel);
            if (!prefab)
            {
                Debug.LogWarning("새끼 늑대 모델이 없습니다: Resources/" + PupModel);
                return null;
            }
            var body = new GameObject("Wolf pup " + (++pupCount)).transform;
            body.SetParent(pupRoot, false);
            body.SetPositionAndRotation(point, rotation);
            body.localScale = Vector3.one * PupScale;
            // 새끼는 자기 머티리얼(CE_WolfPup 털 텍스처)을 그대로 쓴다.
            var model = Instantiate(prefab, body, false);
            var pup = new FieldWolfPup(this, body, model, home);
            pups.Add(pup);
            pup.NetId = Announce(WildlifeKind.WolfPup, pup, body);
            return pup;
        }

        /// <summary>방장(혼자): 늑대 굴 가운데(home, 굴 안 통 자리) 둘레에 새끼 count마리를 둔다. 둔 마릿수.</summary>
        // nested: 둥지 안(home = 둥지 바닥 가운데)에 바짝 붙여 눕혀 둔다. 다가가도 달아나지 않는다(12-17 사용자: 등을 돌려 어색했음).
        internal int SpawnPups(Vector3 home, int count, bool nested = false)
        {
            int placed = 0;
            float yaw = Random.Range(0f, 360f);
            for (int i = 0; i < count; i++)
            {
                float spread = nested ? Random.Range(NestSpreadMin, NestSpreadMax) : Random.Range(PupSpreadMin, PupSpreadMax);
                var at = home + Quaternion.Euler(0, yaw + i * (360f / Mathf.Max(1, count)) + Random.Range(-25f, 25f), 0)
                    * Vector3.forward * spread;
                if (!GroundPoint(at, out var ground) || Mathf.Abs(ground.y - home.y) > PupFloorSlack) ground = new Vector3(at.x, home.y, at.z);
                var pup = AddPupAt(ground, Quaternion.Euler(0, Random.Range(0f, 360f), 0), home);
                if (pup == null) continue;
                if (nested) pup.Nest();
                placed++;
            }
            return placed;
        }

        /// <summary>살아 있는 새끼 늑대 수(평면 거리 radius 안).</summary>
        internal int CountPups(Vector3 around, float radius)
        {
            int count = 0;
            foreach (var p in pups)
                if (!p.Dead && FlatGap(p.Body.position, around) < radius * radius) count++;
            return count;
        }

        void RaisePupHurt(FieldWolfPup pup) => PupHurt?.Invoke(pup);

        void RemovePup(FieldWolfPup p)
        {
            for (int i = arrows.Count - 1; i >= 0; i--)
                if (arrows[i].pup == p) arrows.RemoveAt(i);
            pups.Remove(p);
            Forget(p.NetId);
            p.Dispose();
            Destroy(p.Body.gameObject);
        }

        // 쓰러진 새끼 중 손이 닿는 가장 가까운 것.
        void NearestPupCarcass(ref object best, ref float bestGap)
        {
            foreach (var p in pups)
            {
                if (!p.Lying || Mathf.Abs(p.Center.y - _player.position.y) > PickHeight) continue;
                if (!Facing(p.Center)) continue;
                float gap = Gap(p.Center);
                if (gap >= bestGap) continue;
                bestGap = gap;
                best = p;
            }
        }

        // 창·칼 휘두르기가 닿는 새끼.
        bool MeleeHitPups(Vector3 origin, Vector3 ahead, Vector3 blow, ref Vector3 struck)
        {
            bool any = false;
            for (int i = 0; i < pups.Count; i++)
            {
                var p = pups[i];
                if (p.Dead || !InSwing(p.Body.position, origin, ahead)) continue;
                struck = p.Body.position + Vector3.up * .15f;
                HitAnimal(p, blow, struck);
                any = true;
            }
            return any;
        }
    }
}

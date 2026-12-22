using System;
using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Shared.Procedural;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    // 섬에 놓인 바위를 Play에서 다듬는다(12-15 사용자): 줍는 돌은 FieldRock 모델 하나로, 나머지 바위는 수를 줄여 모두 곡괭이로 캐게 한다.
    // 배치 규칙(프로필)을 고치면 시드마다 섬 전체 배치가 달라져 검증된 시드와 저장본이 어긋난다. 그래서 배치는 그대로 두고 놓인 뒤에 고른다.
    // 씬에 배치된 섬도 다시 굽지 않고 쓸 수 있고, 시드와 오브젝트 번호로만 정해 모든 PC가 같다.
    public sealed partial class IslandWorld
    {
        // 낱개 큰 바위(Boulder_*) 중 남기는 비율. 돌산 둘레의 바위는 돌산이 허전하지 않게 줄이지 않는다.
        private const float RockKeepRatio = .6f;
        // 바위가 땅 위로 보이는 높이: 바위 키의 이 비율, 단 큰 바위가 벽이 되지 않게 허리 높이(m)까지만.
        private const float RockVisibleRatio = .7f, RockVisibleMax = 1.1f;
        // 올린 뒤에도 땅 위로 이만큼(m) 안 나오는 작은 바위는 없앤다(12-15 사용자: 잔디에 묻힌 듯한 낮은 바위는 없게).
        private const float RockVisibleMin = .7f;
        private const string RockPrefix = "Boulder_";
        private const string FieldRockName = "FieldRock";
        private const string FieldRockPath = "WorldGen/Rocks/CE_FieldRock";
        // 줍는 돌의 원점은 바닥이라, 비탈에서 한쪽이 뜨지 않게 이만큼(모델 기준 m) 묻는다.
        private const float FieldRockSink = .08f;

        private void ThinRocks()
        {
            var scatter = Map.Rules.Scatter;
            var removed = new HashSet<int>();
            foreach (var o in Map.Objects)
            {
                if (scatter[o.Rule].Formation != IslandFormationPart.None) continue;
                if (!_objects.TryGetValue(o.Id, out var go) || go == null || !BaseName(go.name).StartsWith(RockPrefix, StringComparison.Ordinal)) continue;
                ulong roll = SeedHash.Combine(Map.Seed, SeedHash.Id("rock-keep"), (ulong)o.Id) % 1000UL;
                if (roll < (ulong)(RockKeepRatio * 1000f)) continue;
                // 지우는 것은 프레임 끝이므로 이번 프레임의 레이캐스트에 걸리지 않게 먼저 끈다.
                go.SetActive(false);
                Remove(go);
                removed.Add(o.Id);
            }
            ForgetRocks(removed);
        }

        // 지도(IslandMapPainter)에도 없는 바위가 찍히지 않게 배치 목록에서도 뺀다.
        private void ForgetRocks(HashSet<int> removed)
        {
            foreach (int id in removed) _objects.Remove(id);
            Map.Objects.RemoveAll(o => removed.Contains(o.Id));
        }

        // Boulder 모델은 원점이 가운데인데 배치 규칙이 배율 × 0.3m를 더 묻어, 작은 바위는 땅 위로 15cm쯤만 나왔다(12-15 사용자: 너무 파묻힘).
        // 둘레에서 가장 낮은 땅을 기준으로 올려 비탈에서도 아래쪽이 뜨지 않게 한다. 이미 더 나와 있는 바위는 그대로 둔다.
        // 돌산 둘레에 흩어진 바위도 같은 규칙으로 묻혀 있어 함께 다룬다.
        private void RaiseRocks()
        {
            var f = Map.Field;
            var low = new HashSet<int>();
            foreach (var o in Map.Objects)
            {
                if (!_objects.TryGetValue(o.Id, out var go) || go == null || !BaseName(go.name).StartsWith(RockPrefix, StringComparison.Ordinal)) continue;
                var r = go.GetComponentInChildren<Renderer>();
                if (r == null) continue;
                // 월드 상자는 기운 만큼 부풀어 실제보다 아래까지 잡히므로 모델 상자로 잰다.
                var size = Vector3.Scale(r.localBounds.size, r.transform.lossyScale);
                var center = r.transform.TransformPoint(r.localBounds.center);
                float height = Mathf.Abs(size.y);
                float reach = Mathf.Min(Mathf.Abs(size.x), Mathf.Abs(size.z)) * .35f;
                float middle = f.SampleHeight(center.x, center.z), ground = middle;
                ground = Mathf.Min(ground, Mathf.Min(f.SampleHeight(center.x + reach, center.z), f.SampleHeight(center.x - reach, center.z)));
                ground = Mathf.Min(ground, Mathf.Min(f.SampleHeight(center.x, center.z + reach), f.SampleHeight(center.x, center.z - reach)));
                float top = center.y + height * .5f;
                float raise = Mathf.Max(0f, ground + Mathf.Min(height * RockVisibleRatio, RockVisibleMax) - top);
                if (top + raise - middle < RockVisibleMin)
                {
                    go.SetActive(false);
                    Remove(go);
                    low.Add(o.Id);
                }
                else if (raise > 0f) go.transform.position += Vector3.up * raise;
            }
            ForgetRocks(low);
        }

        // 예전 작은 돌무더기(PN_Boulder_12·13_Harvest)를 같은 자리·방향·배율의 FieldRock으로 바꾼다. 자리가 같아 저장·멀티 번호도 같다.
        private void ReplaceFieldRocks()
        {
            var model = Resources.Load<GameObject>(FieldRockPath);
            if (model == null)
            {
                Debug.LogWarning($"[IslandWorld] 줍는 돌 모델({FieldRockPath})이 없어 예전 돌무더기를 그대로 씁니다.", this);
                return;
            }
            var staging = NewStaging();
            foreach (int id in new List<int>(_objects.Keys))
            {
                var old = _objects[id];
                if (old == null || !BaseName(old.name).StartsWith(HarvestPrefix + RockPrefix, StringComparison.Ordinal)) continue;
                _objects[id] = SpawnFieldRock(model, staging, id, old.transform.parent, old.transform.position, old.transform.rotation, old.transform.localScale);
                old.SetActive(false);
                Remove(old);
            }
            AddFieldRocks(model, staging);
            Remove(staging.gameObject);
        }

        // 강가·연못가와 섬 전체에 줍는 돌을 더 놓는다(12-22 사용자). 원래 번호 뒤에 이어 붙고, 저장·멀티 번호는 자리로 만들어 있던 돌의 번호가 바뀌지 않는다.
        private void AddFieldRocks(GameObject model, Transform staging)
        {
            var root = _generated.Find("Objects");
            var objects = _profile.ValidObjects;
            Transform prefab = null;
            int rule = 0;
            for (; rule < objects.Count; rule++)
            {
                var found = Array.Find(objects[rule].Prefabs, p => p != null && p.name.StartsWith(HarvestPrefix + RockPrefix, StringComparison.Ordinal));
                if (found == null) continue;
                prefab = found.transform;
                break;
            }
            if (prefab == null || root == null) return;
            foreach (var o in IslandMapGenerator.ExtraFieldRocks(Map, rule))
                _objects[o.Id] = SpawnFieldRock(model, staging, o.Id, root, o.Position, o.Rotation * prefab.localRotation, prefab.localScale * o.Scale);
        }

        // 콜라이더를 맞춘 뒤에 켜지도록 꺼진 부모(staging) 아래에서 만들어 옮긴다.
        private static GameObject SpawnFieldRock(GameObject model, Transform staging, int id, Transform parent, Vector3 position, Quaternion rotation, Vector3 scale)
        {
            var go = new GameObject(FieldRockName + "#" + id);
            go.transform.SetParent(staging, false);
            go.transform.SetPositionAndRotation(position, rotation);
            go.transform.localScale = scale;
            var rock = Instantiate(model, go.transform);
            rock.name = FieldRockName;
            rock.transform.localPosition += Vector3.down * FieldRockSink;
            ColliderFit.Fit(go, FieldRockName);
            go.transform.SetParent(parent, true);
            SetLayer(go.transform, WorldLayers.Obstacle);
            return go;
        }

        /// <summary>
        /// 바위를 채집 쪽에 내놓는다(Core MineableRocks): FieldRock은 E로 줍고, Boulder_*는 곡괭이로 캔다.
        /// 놓인 순서(오브젝트 번호)대로 내놓아 모든 PC에서 같은 바위가 같은 순서로 채집물이 된다. Play 중에만.
        /// </summary>
        private void PrepareRocks()
        {
            var ids = new List<int>(_objects.Keys);
            ids.Sort();
            foreach (int id in ids)
            {
                var go = _objects[id];
                if (go == null) continue;
                string name = BaseName(go.name);
                if (name == FieldRockName) MineableRocks.Offer(go, true);
                else if (name.StartsWith(RockPrefix, StringComparison.Ordinal)) MineableRocks.Offer(go, false);
            }
        }
    }
}

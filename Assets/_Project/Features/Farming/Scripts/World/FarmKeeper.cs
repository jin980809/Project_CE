using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Farming
{
    /// <summary>
    /// 방장(혼자): 들작물을 섬에 드문드문 두고 매일 아침 모자란 만큼 채운다. 밑의 땅을 파거나 돋운 밭은 치운다.
    /// 참가자 PC에서는 아무것도 하지 않는다. Quickbar가 내 생존자에 붙인다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FarmKeeper : MonoBehaviour
    {
        // 섬 전체 들작물 수(작물마다 같은 몫), 서로 떨어지는 거리(m), 첫날 시작 자리 근처에 작물마다 하나씩 두는 범위(m).
        private const int WildCrops = 15;
        private const float WildApart = 14f, NearStart = 15f, FarStart = 90f;
        // 매일 채울 때 사람이 보는 앞에서 솟아나지 않게 두는 거리(m).
        private const float RefillClear = 35f;
        private const float CheckEvery = 1f;
        // 밭 밑 땅이 이만큼(m) 바뀌면 밭이 뜨거나 묻힌다.
        private const float Shifted = .15f;

        private IWildlifeHabitat _habitat;
        private float _nextCheck;
        private int _filledDay;

        private void Update()
        {
            if (!FarmField.IsHost || IslandLoadProgress.Building || Time.time < _nextCheck) return;
            _nextCheck = Time.time + CheckEvery;
            Upkeep();
            if (_filledDay == WorldClock.Day || !Ready()) return;
            Fill(_filledDay == 0);
            _filledDay = WorldClock.Day;
        }

        private bool Ready()
        {
            if (_habitat == null)
                foreach (var behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
                    if (behaviour is IWildlifeHabitat habitat)
                    {
                        _habitat = habitat;
                        break;
                    }
            return _habitat != null && _habitat.HabitatReady && _habitat.HabitatPoints.Count > 0;
        }

        private static void Upkeep()
        {
            float now = Livestock.WorldDays;
            for (int i = FarmThing.All.Count - 1; i >= 0; i--)
            {
                var thing = FarmThing.All[i];
                if (thing.Kind == FarmKind.Trough) continue;
                if (!FarmField.GroundUnder(thing.Position, out var hit) || Mathf.Abs(hit.point.y - thing.Position.y) > Shifted)
                {
                    FarmField.Remove(thing);
                    continue;
                }
                // 아침 되감기로 시계가 앞으로 돌아갔으면, 그때부터 다시 자라게 때를 맞춘다.
                var state = thing.State;
                if (state.Since <= now + .01f) continue;
                state.WetUntil = Mathf.Clamp(state.WetUntil - state.Since, 0, 1) + now;
                state.Since = now;
                FarmField.Update(thing, state);
            }
        }

        private void Fill(bool first)
        {
            var counts = new Dictionary<ResourceType, int>();
            foreach (var crop in Crops.All) counts[crop] = 0;
            foreach (var thing in FarmThing.All)
                if (thing.Kind == FarmKind.WildCrop && thing.State.Item.HasValue) counts[thing.State.Item.Value]++;
            foreach (var crop in Crops.All)
                for (int n = counts[crop]; n < WildCrops / Crops.All.Length; n++)
                    if (FindSpot(first && n == 0, first, out var spot)) FarmField.Add(FarmKind.WildCrop, spot, Random.Range(0f, 360f), crop);
        }

        private bool FindSpot(bool near, bool first, out Vector3 spot)
        {
            var points = _habitat.HabitatPoints;
            var me = transform.position;
            spot = default;
            for (int attempt = 0; attempt < 150; attempt++)
            {
                var at = points[Random.Range(0, points.Count)];
                // 사냥감 풀밭에서 더 자주 나온다.
                if (attempt % 2 == 0 && Meadow(out var meadow)) at = meadow;
                var side = Random.insideUnitCircle * 4f;
                at += new Vector3(side.x, 0, side.y);
                float gap = FarmField.Flat(at, me);
                if (near && attempt < 110 && (gap < NearStart || gap > FarStart) || !first && gap < RefillClear || Prowled(at) || Crowded(at)) continue;
                if (!Physics.Raycast(at + Vector3.up * 40f, Vector3.down, out var hit, 80f, 1 << WorldLayers.Ground, QueryTriggerInteraction.Ignore) || hit.normal.y < .93f) continue;
                if (TerrainDig.Current != null && !TerrainDig.Current.CanFarm(hit.point, out _)) continue;
                if (Physics.CheckSphere(hit.point + Vector3.up * .7f, .6f, 1 | (1 << WorldLayers.Obstacle), QueryTriggerInteraction.Ignore)) continue;
                spot = hit.point;
                return true;
            }
            return false;
        }

        private bool Meadow(out Vector3 at)
        {
            at = default;
            int seen = 0;
            foreach (var zone in _habitat.Zones)
            {
                if (zone.Kind != WildlifeZoneKind.Meadow || Random.Range(0, ++seen) != 0) continue;
                var side = Random.insideUnitCircle * zone.Radius;
                at = zone.Center + new Vector3(side.x, 0, side.y);
            }
            return seen > 0;
        }

        // 멧돼지·늑대 서식지 안에는 두지 않는다.
        private bool Prowled(Vector3 at)
        {
            foreach (var zone in _habitat.Zones)
                if (zone.Kind != WildlifeZoneKind.Meadow && FarmField.Flat(at, zone.Center) < zone.Radius) return true;
            return false;
        }

        private static bool Crowded(Vector3 at)
        {
            foreach (var thing in FarmThing.All)
                if (FarmField.Flat(at, thing.Position) < WildApart) return true;
            return false;
        }
    }
}

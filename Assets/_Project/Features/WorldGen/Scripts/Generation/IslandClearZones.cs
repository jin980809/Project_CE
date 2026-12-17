using System;
using System.Collections.Generic;
using ProjectCE.Shared.Procedural;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>서식지와 큰 나무 빈터에서 무엇이 자라도 되는지(L01 5장). 흩뿌리기가 자리마다 묻습니다.</summary>
    internal sealed class IslandClearZones
    {
        private readonly List<IslandLandmark> _zones = new List<IslandLandmark>();
        private readonly ulong _clumpSeed;

        // 시작 해안에서 큰 나무 꼭대기를 보는 선(L01 5-3). 숲이 가리지 않게 선보다 높이 솟는 것만 비운다.
        private const float SightHalfWidth = 6f, TreeTop = 16f, FormationTop = 32f;
        private readonly IslandHeightField _field;
        private readonly IslandMountain _mountain;
        private readonly bool _sight;
        private readonly Vector3 _eye, _top;

        private readonly List<IslandGroundMark> _channel = new List<IslandGroundMark>();

        public IslandClearZones(IslandMap map)
        {
            _clumpSeed = SeedHash.Combine(map.Seed, SeedHash.Id("boar-clumps"));
            foreach (var l in map.Landmarks)
                if (l.Kind == IslandLandmarkKind.WolfHabitat || l.Kind == IslandLandmarkKind.BoarHabitat || l.Kind == IslandLandmarkKind.BigTree) _zones.Add(l);
            foreach (var m in map.GroundMarks)
                if (m.Kind == IslandGroundKind.DryChannel) _channel.Add(m);
            _field = map.Field;
            _mountain = map.Mountain;
            _eye = map.SpawnPosition + Vector3.up * 1.6f;
            foreach (var l in map.Landmarks)
                if (l.Kind == IslandLandmarkKind.BigTree)
                {
                    _sight = true;
                    _top = l.Position + Vector3.up * (IslandLandmarks.TreeHeight - IslandLandmarks.TreeShown);
                }
        }

        private bool BlocksSight(float x, float z, float radius, float height)
        {
            if (!_sight) return false;
            float vx = _top.x - _eye.x, vz = _top.z - _eye.z, px = x - _eye.x, pz = z - _eye.z, length2 = vx * vx + vz * vz;
            float t = (px * vx + pz * vz) / length2;
            if (t <= 0f || t >= 1f) return false;
            float across = Math.Abs(px * vz - pz * vx) / (float)Math.Sqrt(length2);
            return across < SightHalfWidth + radius && _field.SampleHeight(x, z) + height > _eye.y + (_top.y - _eye.y) * t;
        }

        private bool OnChannel(float x, float z, float room)
        {
            foreach (var m in _channel)
            {
                float dx = x - m.Center.x, dz = z - m.Center.y, r = m.Radius + room;
                if (dx * dx + dz * dz < r * r) return true;
            }
            return false;
        }

        /// <summary>돌산은 서식지와 빈터, 동굴 앞 물길에 들어오지 못합니다(시야와 평지를 막음).</summary>
        public bool AllowFormation(float x, float z, float radius)
        {
            // 높은 산은 바위산이 아니라 숲으로 덮는다.
            if (_mountain != null && _mountain.Out(x, z) < 1.05f) return false;
            if (OnChannel(x, z, radius + 6f) || BlocksSight(x, z, radius, FormationTop)) return false;
            foreach (var l in _zones)
            {
                float room = l.Kind == IslandLandmarkKind.WolfHabitat ? IslandLandmarks.WolfNightRadius
                    : l.Kind == IslandLandmarkKind.BoarHabitat ? IslandLandmarks.HabitatRadius : IslandLandmarks.TreeClearing;
                if (Distance(l, x, z) < room + radius + 8f) return false;
            }
            return true;
        }

        public bool Allow(IslandScatterKind kind, float x, float z, float radius)
        {
            if (OnChannel(x, z, radius)) return false;
            if (kind == IslandScatterKind.Tree && BlocksSight(x, z, radius, TreeTop)) return false;
            foreach (var l in _zones)
            {
                float d = Distance(l, x, z);
                switch (l.Kind)
                {
                    case IslandLandmarkKind.BigTree:
                        if (d < IslandLandmarks.TreeClearing + radius) return false;
                        break;
                    case IslandLandmarkKind.WolfHabitat:
                        // 활동 범위 안에는 나무가 없다. 땔감은 밖에서 가져온다.
                        if (kind == IslandScatterKind.Tree && d < IslandLandmarks.HabitatRadius + 4f) return false;
                        break;
                    case IslandLandmarkKind.BoarHabitat:
                        if (d >= IslandLandmarks.HabitatRadius || kind == IslandScatterKind.Other) break;
                        // 덤불은 고리로 따로 심었다.
                        if (d < (kind == IslandScatterKind.Bush ? BushRingOuter : IslandLandmarks.HabitatCore)) return false;
                        // 덩어리와 트인 땅(10~20m)이 번갈아 나오게 한다.
                        if (kind != IslandScatterKind.Bush && ValueNoise.Fbm(_clumpSeed, x / 17f, z / 17f, 1) < 0.08f) return false;
                        break;
                }
            }
            return true;
        }

        /// <summary>멧돼지 서식지 열매 덤불 고리의 안팎 반지름(L01 5-1).</summary>
        public const float BushRingInner = 30f, BushRingOuter = 60f;

        private static float Distance(in IslandLandmark l, float x, float z)
        {
            float dx = x - l.Position.x, dz = z - l.Position.z;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }
    }
}

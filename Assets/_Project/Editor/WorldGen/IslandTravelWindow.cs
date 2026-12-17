using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Features.Hunting;
using ProjectCE.Features.WorldGen;
using UnityEditor;
using UnityEngine;

namespace ProjectCE.Editor.WorldGen
{
    /// <summary>
    /// Play 중에 섬의 구조물 앞으로 내 생존자를 바로 옮기는 테스트 창. 섬이 2km라 걸어가면 한 곳에 몇 분씩 걸린다.
    /// 목록은 지금 열린 섬의 생성 데이터(IslandMap.Landmarks)에서 읽으므로 시드가 달라도 그대로 쓴다.
    /// </summary>
    public sealed class IslandTravelWindow : EditorWindow
    {
        public struct Stop
        {
            public string Group, Name;
            /// <summary>바라볼 곳(구조물 가운데).</summary>
            public Vector3 Target;
            /// <summary>설 자리를 찾기 시작할 방향과 거리.</summary>
            public Vector3 Direction;
            public float Distance;
            /// <summary>땅을 찾는 광선을 쏘기 시작할 높이. 굴 안은 천장 밑에서 쏴야 지붕에 서지 않는다.</summary>
            public float From;
        }

        private readonly List<Stop> _stops = new List<Stop>();
        private IslandMap _map;
        private Vector2 _scroll;
        private Vector3? _back;
        private string _message;

        [MenuItem("ProjectCE/Test/구조물 이동")]
        private static void Open() => GetWindow<IslandTravelWindow>("구조물 이동");

        private void OnInspectorUpdate() => Repaint();

        private void OnGUI()
        {
            var world = Application.isPlaying ? IslandWorld.Current : null;
            var field = world != null && world.Map != null ? FindFirstObjectByType<IslandField>() : null;
            if (field == null)
            {
                _map = null;
                _back = null;
                _message = null;
                EditorGUILayout.HelpBox("Play를 눌러 섬이 열리면 이동할 곳이 나옵니다.", MessageType.Info);
                return;
            }
            if (_map != world.Map)
            {
                _map = world.Map;
                _back = null;
                Collect(world, _stops);
            }

            EditorGUILayout.LabelField("시드 " + _map.Seed);
            using (new EditorGUI.DisabledScope(_back == null))
                if (GUILayout.Button("이동하기 전 자리로 돌아가기")) GoBack(field);
            if (!string.IsNullOrEmpty(_message)) EditorGUILayout.HelpBox(_message, MessageType.Warning);

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            string group = null;
            foreach (var stop in _stops)
            {
                if (stop.Group != group)
                {
                    group = stop.Group;
                    EditorGUILayout.Space();
                    EditorGUILayout.LabelField(group, EditorStyles.boldLabel);
                }
                if (GUILayout.Button(stop.Name)) Go(field, stop);
            }
            EditorGUILayout.EndScrollView();
            EditorGUILayout.HelpBox("친구 방에 들어간 참가자로 쓰면, 방장이 위치를 따라잡을 때까지 줍기·채집이 잠시 거절됩니다.", MessageType.None);
        }

        private void Go(IslandField field, in Stop stop)
        {
            var before = field.DebugPosition;
            if (!TryStand(stop, out var at)) _message = stop.Name + ": 설 자리를 찾지 못했습니다.";
            else if (field.DebugTravel(at, stop.Target, out _message)) _back = before;
        }

        private void GoBack(IslandField field)
        {
            var before = field.DebugPosition;
            if (field.DebugTravel(_back.Value, _back.Value, out _message)) _back = before;
        }

        // ---------------- 이동할 곳 ----------------

        public static void Collect(IslandWorld world, List<Stop> stops)
        {
            stops.Clear();
            var map = world.Map;
            var start = map.SpawnPosition;
            stops.Add(new Stop { Group = "시작", Name = "시작 위치", Target = start, Direction = Vector3.forward, Distance = 0f, From = 3f });

            foreach (var l in map.Landmarks)
            {
                var front = Quaternion.Euler(0f, l.Yaw, 0f) * Vector3.forward;
                var toStart = start - l.Position;
                toStart.y = 0f;
                toStart.Normalize();
                switch (l.Kind)
                {
                    case IslandLandmarkKind.BigTree:
                        Add("큰 나무", "거목 앞", l.Position, toStart, 12f);
                        Add("큰 나무", "거목 빈터 가장자리", l.Position, toStart, 38f);
                        break;
                    case IslandLandmarkKind.RamRock:
                        Add("멧돼지 서식지", "박치기 바위 앞", l.Position, toStart, 12f);
                        Add("멧돼지 서식지", "서식지 바로 밖", l.Position, toStart, IslandLandmarks.HabitatRadius + 8f);
                        break;
                    case IslandLandmarkKind.MudWallow:
                        Add("멧돼지 서식지", "진흙탕", l.Position, toStart, l.Radius + 3f);
                        break;
                    case IslandLandmarkKind.WolfDen:
                        // 입구 앞 40m까지는 무리가 있어, 도착하자마자 물리지 않게 그 바깥에 선다.
                        Add("늑대 서식지", "늑대 굴 앞", l.Position, front, 45f);
                        // 굴 천장(3~4m) 밑에서 땅을 찾는다.
                        Add("늑대 서식지", "늑대 굴 안", l.Position, front, 4f, 1.6f);
                        Add("늑대 서식지", "서식지 바로 밖", l.Position, front, IslandLandmarks.WolfNightRadius + 8f);
                        break;
                    case IslandLandmarkKind.Cave:
                        Add("고인돌 동굴", "동굴 앞", l.Position, front, 14f);
                        break;
                    case IslandLandmarkKind.Plateau:
                        Add("절벽 고원", "고원 아래", l.Position, toStart, IslandLandmarks.PlateauHalfLength + 8f);
                        var top = FindCan(world, "FuelCan_CliffPlateau");
                        if (top != null) Add("절벽 고원", "고원 꼭대기", top.position, -front, 2f);
                        break;
                    case IslandLandmarkKind.FuelCan:
                        if (l.Site == IslandLandmarkKind.FuelCan)
                            Add("자연배치 연료통", "연료통 " + Where(l.Position, start), l.Position, toStart, 2.5f);
                        break;
                    case IslandLandmarkKind.Mountain:
                        Add("산줄기와 강", "산꼭대기", l.Position, toStart, 1f);
                        Add("산줄기와 강", "산 중턱 숲", l.Position, toStart, 60f);
                        for (int i = 0; map.Mountain != null && i < map.Mountain.Passes.Count; i++)
                        {
                            var p = map.Mountain.Passes[i];
                            Add("산줄기와 강", "고개 " + (i + 1), new Vector3(p.x, map.Field.SampleHeight(p.x, p.y), p.y), toStart, 1f);
                        }
                        break;
                    case IslandLandmarkKind.CargoPile:
                        Add("길 중간에 들를 곳", "화물 잔해 무리 " + Where(l.Position, start), l.Position, toStart, l.Radius + 2f);
                        break;
                    case IslandLandmarkKind.BananaSpring:
                        Add("길 중간에 들를 곳", "바위틈 샘과 바나나 " + Where(l.Position, start), l.Position, toStart, l.Radius + 3f);
                        break;
                    case IslandLandmarkKind.GameMeadow:
                        Add("길 중간에 들를 곳", "사냥감 풀밭 " + Where(l.Position, start), l.Position, toStart, l.Radius + 20f);
                        break;
                    case IslandLandmarkKind.River when map.River != null:
                    {
                        var points = map.River.Points;
                        foreach (var (name, k) in new[] { ("강 상류", .08f), ("강 중류", .5f), ("강 하구(헤엄치는 곳)", .93f) })
                        {
                            var r = points[(int)((points.Count - 1) * k)];
                            Add("산줄기와 강", name, new Vector3(r.At.x, r.Surface, r.At.y), toStart, r.HalfWidth + 3f);
                        }
                        break;
                    }
                    case IslandLandmarkKind.Pond:
                        Add("연못", PondName(l.Site) + " " + Where(l.Position, start), l.Position, toStart, l.Radius + 3f);
                        break;
                }
            }
            // 같은 묶음끼리 모은다(묶음은 처음 나온 순서, 수가 많은 연못은 맨 아래).
            var order = new List<string>();
            foreach (var s in stops)
                if (!order.Contains(s.Group)) order.Add(s.Group);
            if (order.Remove("연못")) order.Add("연못");
            var sorted = new List<Stop>();
            foreach (string g in order) sorted.AddRange(stops.FindAll(s => s.Group == g));
            stops.Clear();
            stops.AddRange(sorted);

            void Add(string group, string name, Vector3 target, Vector3 direction, float distance, float from = 8f) =>
                stops.Add(new Stop { Group = group, Name = name, Target = target, Direction = direction, Distance = distance, From = from });
        }

        private static string PondName(IslandLandmarkKind site)
        {
            switch (site)
            {
                case IslandLandmarkKind.BaseSite: return "시작 연못";
                case IslandLandmarkKind.BigTree: return "큰 나무 연못";
                case IslandLandmarkKind.WolfHabitat: return "늑대 서식지 연못";
                default: return "연못";
            }
        }

        private static string Where(Vector3 p, Vector3 start)
        {
            string[] names = { "북", "북동", "동", "남동", "남", "남서", "서", "북서" };
            var d = p - start;
            int i = Mathf.RoundToInt(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg / 45f);
            return $"(시작에서 {names[(i % 8 + 8) % 8]} {new Vector2(d.x, d.z).magnitude:0}m)";
        }

        private static Transform FindCan(IslandWorld world, string name)
        {
            foreach (var t in world.GetComponentsInChildren<Transform>())
                if (t.name == name) return t;
            return null;
        }

        /// <summary>정한 방향부터 좌우로 돌려 가며, 몸이 들어가고 물 밖인 자리를 찾습니다(나무·바위에 끼지 않게).</summary>
        public static bool TryStand(in Stop stop, out Vector3 at)
        {
            const int Mask = 1 << WorldLayers.Ground | 1 << WorldLayers.Obstacle;
            const float Body = .35f;
            Physics.SyncTransforms();
            foreach (float more in new[] { 0f, 1.5f, 3f, 6f })
                for (int k = 0; k < 24; k++)
                {
                    float turn = (k + 1) / 2 * 15f * (k % 2 == 0 ? 1f : -1f);
                    var p = stop.Target + Quaternion.Euler(0f, turn, 0f) * stop.Direction * (stop.Distance + more);
                    // 언덕이 있으면 높은 곳에서 쏴야 땅속에서 시작하지 않는다. 가까운 자리는 지붕·가지에 서지 않게 낮게 쏜다.
                    float up = stop.Distance > 10f ? 60f : stop.From;
                    if (!Physics.Raycast(p + Vector3.up * up, Vector3.down, out var hit, up + 60f, Mask, QueryTriggerInteraction.Ignore)) continue;
                    if (hit.normal.y < .8f || hit.point.y < .2f) continue;
                    // 멀리 서는 곳은 땅만. 나무 꼭대기나 바위 위에 서지 않게 한다.
                    if (stop.Distance > 10f && hit.collider.gameObject.layer != WorldLayers.Ground) continue;
                    if (Physics.CheckCapsule(hit.point + Vector3.up * (Body + .15f), hit.point + Vector3.up * 1.5f, Body, Mask, QueryTriggerInteraction.Ignore)) continue;
                    at = hit.point + Vector3.up * .05f;
                    return true;
                }
            at = default;
            return false;
        }
    }
}

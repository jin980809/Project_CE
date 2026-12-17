using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// L01 8장(시드 검증)과 5장 배치 조건을 생성 데이터(IslandMap)로 검사합니다. Terrain·오브젝트를 만들지 않으므로 빠릅니다.
    /// 통과한 시드만 검증된 시드 목록에 넣습니다.
    /// </summary>
    public static class IslandValidator
    {
        public const float RequiredMapSize = 2000f;
        public const float RequiredLand = 1560f;
        public const float RequiredMainShare = 0.7f;
        /// <summary>동굴·멧돼지·늑대 서식지가 시작 위치에서 벌어져 있어야 하는 각도.</summary>
        private const float MidSpread = 30f;
        // 큰 나무 2+1, 멧돼지·늑대·고원 3+1씩, 자연배치 1씩.
        private const int RequiredClues = 18;

        /// <summary>문제 목록. 비어 있으면 통과입니다.</summary>
        public static List<string> Check(IslandMap map)
        {
            var problems = new List<string>(map.LandmarkErrors);
            var f = map.Field;

            if (f.Size < RequiredMapSize - 1f) problems.Add($"지형 크기 {f.Size:0}m < {RequiredMapSize:0}m");
            LandExtent(f, out float width, out float depth, out float share);
            if (width < RequiredLand || depth < RequiredLand) problems.Add($"육지 범위 {width:0}m x {depth:0}m < {RequiredLand:0}m");
            if (share < RequiredMainShare) problems.Add($"본섬이 육지의 {share * 100f:0}% < {RequiredMainShare * 100f:0}%");
            int smallIslands = IslandLandmarks.SmallIslandCenters(f).Count;
            if (smallIslands < IslandLandmarks.MinSmallIslands) problems.Add($"작은 섬 {smallIslands}개 < {IslandLandmarks.MinSmallIslands}개");

            Require(map, problems, IslandLandmarkKind.Plane, IslandLandmarkKind.BaseSite, "불시착 비행기");
            Require(map, problems, IslandLandmarkKind.Pilot, IslandLandmarkKind.BaseSite, "기장");
            Require(map, problems, IslandLandmarkKind.BaseSite, IslandLandmarkKind.BaseSite, "거점 터");
            Require(map, problems, IslandLandmarkKind.Pond, IslandLandmarkKind.BaseSite, "시작 민물 수원");
            Require(map, problems, IslandLandmarkKind.BigTree, IslandLandmarkKind.BigTree, "큰 나무");
            Require(map, problems, IslandLandmarkKind.FuelCan, IslandLandmarkKind.BigTree, "큰 나무 연료통");
            Require(map, problems, IslandLandmarkKind.Pond, IslandLandmarkKind.BigTree, "큰 나무 근처 수원");
            Require(map, problems, IslandLandmarkKind.Cave, IslandLandmarkKind.Cave, "동굴");
            Require(map, problems, IslandLandmarkKind.BoarHabitat, IslandLandmarkKind.BoarHabitat, "멧돼지 서식지");
            Require(map, problems, IslandLandmarkKind.RamRock, IslandLandmarkKind.BoarHabitat, "박치기 바위");
            Require(map, problems, IslandLandmarkKind.FuelCan, IslandLandmarkKind.BoarHabitat, "멧돼지 서식지 연료통");
            Require(map, problems, IslandLandmarkKind.MudWallow, IslandLandmarkKind.BoarHabitat, "멧돼지 진흙탕");
            Require(map, problems, IslandLandmarkKind.WolfHabitat, IslandLandmarkKind.WolfHabitat, "늑대 서식지");
            Require(map, problems, IslandLandmarkKind.WolfDen, IslandLandmarkKind.WolfHabitat, "늑대 굴");
            Require(map, problems, IslandLandmarkKind.FuelCan, IslandLandmarkKind.WolfHabitat, "늑대 서식지 연료통");
            Require(map, problems, IslandLandmarkKind.Pond, IslandLandmarkKind.WolfHabitat, "늑대 서식지 수원");
            Require(map, problems, IslandLandmarkKind.Plateau, IslandLandmarkKind.Plateau, "절벽 고원");
            Require(map, problems, IslandLandmarkKind.FuelCan, IslandLandmarkKind.Plateau, "절벽 고원 연료통");

            Require(map, problems, IslandLandmarkKind.Mountain, IslandLandmarkKind.Mountain, "산줄기");
            Require(map, problems, IslandLandmarkKind.River, IslandLandmarkKind.Mountain, "강");

            CheckWalks(map, problems);
            CheckRidge(map, problems);
            CheckRiver(map, problems);
            CheckOverlap(map, problems);
            CheckGround(map, problems);
            return problems;
        }

        // 거리대와 걸어서 닿는지. 연못 깊은 곳을 피해 걷는 길이라 연료통을 들고 돌아오는 길도 같다.
        private static void CheckWalks(IslandMap map, List<string> problems)
        {
            CheckNeighbours(map, problems);
            var walk = IslandLandmarks.WalkAround(map);
            CheckWaypoints(map, walk, problems);
            int ponds = 0, traces = 0, clues = 0;
            bool first = false;
            foreach (var l in map.Landmarks)
            {
                float d = walk.At(IslandLandmarks.WalkTarget(map, l));
                switch (l.Kind)
                {
                    case IslandLandmarkKind.BigTree: Band(problems, "큰 나무", d, IslandLandmarks.NearMin, IslandLandmarks.NearMax); break;
                    case IslandLandmarkKind.Cave: Band(problems, "동굴", d, IslandLandmarks.MidMin, IslandLandmarks.MidMax); break;
                    case IslandLandmarkKind.BoarHabitat: Band(problems, "멧돼지 서식지", d, IslandLandmarks.MidMin, IslandLandmarks.MidMax); break;
                    case IslandLandmarkKind.WolfHabitat: Band(problems, "늑대 서식지", d, IslandLandmarks.MidMin, IslandLandmarks.MidMax); break;
                    case IslandLandmarkKind.Plateau: Band(problems, "절벽 고원", d, IslandLandmarks.FarMin, IslandLandmarks.FarMax); break;
                    case IslandLandmarkKind.ClueCargo: clues++; break;
                    case IslandLandmarkKind.Pond:
                        if (l.Site != IslandLandmarkKind.BaseSite) ponds++;
                        if (float.IsPositiveInfinity(d)) problems.Add($"{l.Site} 연못에 걸어서 못 감");
                        break;
                    case IslandLandmarkKind.FuelCan when l.Site == IslandLandmarkKind.FuelCan:
                        traces++;
                        if (d <= IslandLandmarks.FirstCanMax) first = true;
                        if (float.IsPositiveInfinity(d)) problems.Add("자연배치 연료통에 걸어서 못 감");
                        break;
                }
            }
            if (ponds < IslandLandmarks.OuterPonds) problems.Add($"시작 위치 밖 수원 {ponds}곳 < {IslandLandmarks.OuterPonds}곳");
            if (traces != IslandLandmarks.TraceCans) problems.Add($"자연배치 연료통 {traces}개(필요 {IslandLandmarks.TraceCans}개)");
            if (!first) problems.Add("시작 위치 200m 안에 자연배치 연료통이 없음");
            if (clues < RequiredClues) problems.Add($"화물 잔해 {clues}개 < {RequiredClues}개");
        }

        // 시작 위치에서 기믹으로 걷는 길마다 들를 곳이 고르게 있는지.
        private static void CheckWaypoints(IslandMap map, IslandWalkDistance walk, List<string> problems)
        {
            var stops = new List<Vector2>();
            foreach (var l in map.Landmarks)
            {
                if (!IslandLandmarks.IsWaypoint(l.Kind)) continue;
                stops.Add(new Vector2(l.Position.x, l.Position.z));
                if (float.IsPositiveInfinity(walk.At(IslandLandmarks.WalkTarget(map, l)))) problems.Add($"들를 곳: {l.Kind}에 걸어서 못 감");
            }
            if (stops.Count < IslandLandmarks.WaypointsMin || stops.Count > IslandLandmarks.WaypointsMax) problems.Add($"들를 곳 {stops.Count}곳");
            foreach (var (to, path) in IslandLandmarks.GimmickPaths(map, walk))
            {
                var on = new List<float>();
                foreach (var p in stops)
                {
                    float s = IslandLandmarks.AlongPath(path, p);
                    if (s >= 0f) on.Add(s);
                }
                float gap = IslandLandmarks.LongestGap(on, path.Count * 4f);
                if (gap > IslandLandmarks.WaypointGapMax) problems.Add($"들를 곳: {to} 가는 길에 {gap:0}m가 비어 있음");
            }
        }

        // 기믹마다 걸어서 500m 안에 다른 기믹이 있는지.
        private static void CheckNeighbours(IslandMap map, List<string> problems)
        {
            var gimmicks = new List<IslandLandmark>();
            foreach (var l in map.Landmarks)
                if (IslandLandmarks.IsGimmick(l.Kind)) gimmicks.Add(l);
            var near = new float[gimmicks.Count];
            for (int i = 0; i < near.Length; i++) near[i] = float.PositiveInfinity;
            for (int i = 0; i + 1 < gimmicks.Count; i++)
            {
                var walk = IslandLandmarks.WalkFrom(map, IslandLandmarks.WalkTarget(map, gimmicks[i]));
                for (int j = i + 1; j < gimmicks.Count; j++)
                {
                    float d = walk.At(IslandLandmarks.WalkTarget(map, gimmicks[j]));
                    near[i] = Mathf.Min(near[i], d);
                    near[j] = Mathf.Min(near[j], d);
                }
            }
            for (int i = 0; i < near.Length; i++)
                if (near[i] > IslandLandmarks.GimmickApart) problems.Add($"기믹 사이: {gimmicks[i].Kind}에서 가장 가까운 기믹까지 {near[i]:0}m > {IslandLandmarks.GimmickApart:0}m");
        }

        // 산줄기: 정상 높이, 섬에서 가장 높은 땅인지, 고개 둘 이상, 시작 위치에서 정상이 보이는지.
        private static void CheckRidge(IslandMap map, List<string> problems)
        {
            var m = map.Mountain;
            if (m == null) return;
            var f = map.Field;
            float summit = f.SampleHeight(m.Center.x, m.Center.y);
            if (summit < IslandLandmarks.SummitMin || summit > IslandLandmarks.SummitMax) problems.Add($"산: 정상 높이 {summit:0}m");
            foreach (var l in map.Landmarks)
                if (l.Kind == IslandLandmarkKind.Plateau && l.Position.y + l.Height <= summit) problems.Add("산: 정상이 절벽 고원보다 높음");
            float high = 0f;
            for (int i = 0; i < f.Heights.Length; i += 7) high = Mathf.Max(high, f.Heights[i]);
            if (high > summit + 1.5f) problems.Add($"산: 정상보다 {high - summit:0}m 높은 땅이 있음");
            int passes = 0;
            foreach (var p in m.Passes)
                if (f.SampleHeight(p.x, p.y) < summit - IslandLandmarks.PassDrop) passes++;
            if (passes < IslandLandmarks.MinPasses) problems.Add($"산: 고개 {passes}곳 < {IslandLandmarks.MinPasses}곳");
            float hidden = IslandLandmarks.HiddenHeight(map, m.Center, summit + 1f, IslandLandmarks.SummitBald);
            if (hidden > 0f) problems.Add($"산: 시작 위치에서 정상이 {hidden:0.0}m 가림");
            // 비탈은 대부분 걸어서 오르고 급경사는 일부만.
            int steep = 0, total = 0;
            for (float z = -m.MaxReach; z <= m.MaxReach; z += 8f)
                for (float x = -m.MaxReach; x <= m.MaxReach; x += 8f)
                {
                    if (m.Out(m.Center.x + x, m.Center.y + z) >= 1f) continue;
                    total++;
                    if (f.SampleSlope(m.Center.x + x, m.Center.y + z) > 40f) steep++;
                }
            if (steep > total * 0.1f) problems.Add($"산: 급경사가 {steep * 100f / Mathf.Max(1, total):0}%로 많음");
        }

        // 강이 끊기거나 거꾸로 흐르지 않고 바다까지 닿는지, 헤엄치지 않고 건널 수 있는지.
        private static void CheckRiver(IslandMap map, List<string> problems)
        {
            if (map.River == null) return;
            var points = map.River.Points;
            var f = map.Field;
            int wet = 0, land = 0, uphill = 0, firstDeep = -1, lastDeep = -1, middle = 0;
            float length = 0f, mouth = 0f, shallow = float.MaxValue;
            var run = new float[points.Count];
            var depths = new float[points.Count];
            for (int i = 0; i < points.Count; i++)
            {
                var p = points[i];
                if (i > 0 && p.Surface > points[i - 1].Surface + 0.001f) uphill++;
                if (i > 0) length += Vector2.Distance(p.At, points[i - 1].At);
                run[i] = length;
                depths[i] = -1f;
                if (f.SampleCoast(p.At.x, p.At.y) <= 2f) continue;
                // 폭포 턱은 지형 칸보다 가팔라 깊이를 재는 뜻이 없다.
                if (i == 0 || i + 1 == points.Count || points[i - 1].Surface - points[i + 1].Surface > 0.5f) continue;
                float depth = map.River.SurfaceAt(i, p.At.x, p.At.y) - f.SampleHeight(p.At.x, p.At.y);
                land++;
                if (depth > 0.1f) wet++;
                depths[i] = depth;
                mouth = length;
                if (depth <= 1.2f) continue;
                if (firstDeep < 0) firstDeep = i;
                lastDeep = i;
            }
            float end = points[points.Count - 1].Surface;
            if (uphill > 0) problems.Add($"강: 거꾸로 오르는 곳 {uphill}곳");
            if (end > 0.3f) problems.Add($"강: 하구 수면이 {end:0.0}m로 바다와 이어지지 않음");
            if (wet < land) problems.Add($"강: 물이 끊긴 곳 {land - wet}곳");
            // 깊은 구간은 하구 쪽 끝에만 있고, 바로 위에 여울이 있다.
            if (firstDeep < 0)
            {
                problems.Add("강: 하구에 헤엄치는 깊은 구간이 없음");
                return;
            }
            for (int i = firstDeep; i <= lastDeep; i++)
                if (depths[i] >= 2f) middle++;
            if (middle < 6) problems.Add("강: 깊은 구간이 2m보다 얕음");
            float deep = mouth - run[firstDeep];
            if (deep > Mathf.Min(IslandLandmarks.RiverDeepMax, mouth * IslandLandmarks.RiverDeepShare) + 4f) problems.Add($"강: 깊은 구간이 {deep:0}m로 긺");
            for (int i = firstDeep - 1; i >= 0 && run[firstDeep] - run[i] <= IslandLandmarks.FordReach; i--)
                if (depths[i] > 0f) shallow = Mathf.Min(shallow, depths[i]);
            if (shallow > IslandLandmarks.FordDepth + 0.1f) problems.Add("강: 깊은 구간 위 50m 안에 여울이 없음");
        }

        private static void Band(List<string> problems, string name, float d, float min, float max)
        {
            if (d < min || d > max) problems.Add($"{name}: 걷는 거리 {d:0}m가 {min:0}~{max:0}m 밖");
        }

        // 큰 자리끼리 겹치지 않는지, 중거리 셋이 서로 다른 방향인지.
        private static void CheckOverlap(IslandMap map, List<string> problems)
        {
            var big = new List<(string Name, Vector2 At, float Radius, bool Mid)>();
            foreach (var l in map.Landmarks)
            {
                var p = new Vector2(l.Position.x, l.Position.z);
                switch (l.Kind)
                {
                    case IslandLandmarkKind.BaseSite: big.Add(("거점 터", p, IslandLandmarks.BaseSiteRadius, false)); break;
                    case IslandLandmarkKind.BigTree: big.Add(("큰 나무", p, IslandLandmarks.TreeClearing, false)); break;
                    case IslandLandmarkKind.Cave: big.Add(("동굴", p, l.Radius, true)); break;
                    case IslandLandmarkKind.BoarHabitat: big.Add(("멧돼지 서식지", p, l.Radius, true)); break;
                    case IslandLandmarkKind.WolfHabitat: big.Add(("늑대 서식지", p, IslandLandmarks.WolfNightRadius, true)); break;
                    case IslandLandmarkKind.Plateau: big.Add(("절벽 고원", p, l.Radius, false)); break;
                    case IslandLandmarkKind.Pond when l.Site != IslandLandmarkKind.WolfHabitat: big.Add(("연못", p, l.Radius, false)); break;
                }
            }
            var camp = new Vector2(map.CampPosition.x, map.CampPosition.z);
            for (int i = 0; i < big.Count; i++)
                for (int j = i + 1; j < big.Count; j++)
                {
                    var a = big[i];
                    var b = big[j];
                    if (Vector2.Distance(a.At, b.At) < a.Radius + b.Radius) problems.Add($"겹침: {a.Name}, {b.Name}");
                    if (!a.Mid || !b.Mid) continue;
                    float angle = Vector2.Angle(a.At - camp, b.At - camp);
                    if (angle < MidSpread) problems.Add($"같은 방향: {a.Name}, {b.Name}({angle:0}도)");
                }
        }

        // 서식지 땅: 평평함, 바다 없음, 분지 깊이. 큰 나무가 시작 해안에서 보이는지.
        private static void CheckGround(IslandMap map, List<string> problems)
        {
            var f = map.Field;
            foreach (var l in map.Landmarks)
            {
                var p = new Vector2(l.Position.x, l.Position.z);
                switch (l.Kind)
                {
                    case IslandLandmarkKind.WolfHabitat:
                        Flat(map, problems, "늑대 서식지", p, IslandLandmarks.WolfNightRadius);
                        break;
                    case IslandLandmarkKind.BoarHabitat:
                    {
                        Flat(map, problems, "멧돼지 서식지", p, IslandLandmarks.HabitatRadius);
                        float edge = 0f;
                        for (int k = 0; k < 24; k++) edge += f.SampleHeight(p.x + Mathf.Cos(k * .2618f) * 80f, p.y + Mathf.Sin(k * .2618f) * 80f) / 24f;
                        float drop = edge - f.SampleHeight(p.x, p.y);
                        if (drop < 2f || drop > 4f) problems.Add($"멧돼지 서식지: 분지 깊이 {drop:0.0}m");
                        break;
                    }
                    case IslandLandmarkKind.BigTree:
                    {
                        Flat(map, problems, "큰 나무 빈터", p, IslandLandmarks.TreeClearing);
                        float hidden = IslandLandmarks.HiddenHeight(map, p);
                        if (hidden > 0f) problems.Add($"큰 나무: 시작 위치에서 언덕에 {hidden:0.0}m 가림");
                        break;
                    }
                }
            }
        }

        private static void Flat(IslandMap map, List<string> problems, string name, Vector2 p, float radius)
        {
            var f = map.Field;
            float steep = 0f, coast = float.MaxValue;
            for (float z = -radius; z <= radius; z += 4f)
                for (float x = -radius; x <= radius; x += 4f)
                {
                    if (x * x + z * z > radius * radius) continue;
                    var q = p + new Vector2(x, z);
                    coast = Mathf.Min(coast, f.SampleCoast(q.x, q.y));
                    if (!InPond(map, q)) steep = Mathf.Max(steep, f.SampleSlope(q.x, q.y));
                }
            if (coast < 0f) problems.Add($"{name}: 반지름 {radius:0}m 안에 바다가 있음");
            if (steep > 24f) problems.Add($"{name}: 가파른 비탈 {steep:0}도");
        }

        private static bool InPond(IslandMap map, Vector2 p)
        {
            foreach (var l in map.Landmarks)
            {
                if (l.Kind != IslandLandmarkKind.Pond && l.Kind != IslandLandmarkKind.MudWallow) continue;
                if ((new Vector2(l.Position.x, l.Position.z) - p).sqrMagnitude < l.Radius * l.Radius) return true;
            }
            return false;
        }

        /// <summary>육지 전체(작은 섬 포함)의 가로·세로 범위(m)와 본섬이 차지하는 비율.</summary>
        public static void LandExtent(IslandHeightField f, out float width, out float depth, out float mainShare)
        {
            int n = f.Resolution, land = 0, main = 0;
            int minX = n, maxX = -1, minZ = n, maxZ = -1;
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    int region = f.Region[z * n + x];
                    if (region == 0) continue;
                    land++;
                    if (region == 1) main++;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (z < minZ) minZ = z;
                    if (z > maxZ) maxZ = z;
                }
            width = maxX < 0 ? 0f : (maxX - minX) * f.Cell;
            depth = maxZ < 0 ? 0f : (maxZ - minZ) * f.Cell;
            mainShare = land > 0 ? main / (float)land : 0f;
        }

        private static void Require(IslandMap map, List<string> problems, IslandLandmarkKind kind, IslandLandmarkKind site, string name)
        {
            foreach (var l in map.Landmarks)
                if (l.Kind == kind && l.Site == site) return;
            problems.Add(name + " 없음");
        }
    }
}

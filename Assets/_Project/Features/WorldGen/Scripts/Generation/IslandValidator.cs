using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 레벨 요청서 L01의 완료 조건을 생성 데이터(IslandMap)로 검사합니다. Terrain·오브젝트를 만들지 않으므로 빠릅니다.
    /// 통과한 시드만 검증된 시드 목록(L01-01)에 넣습니다.
    /// </summary>
    public static class IslandValidator
    {
        public const float RequiredMapSize = 1200f;
        public const float RequiredLand = 900f;

        /// <summary>문제 목록. 비어 있으면 통과입니다.</summary>
        public static List<string> Check(IslandMap map)
        {
            var problems = new List<string>(map.LandmarkErrors);
            var f = map.Field;

            // L01-02 맵 크기
            if (f.Size < RequiredMapSize - 1f) problems.Add($"지형 크기 {f.Size:0}m < {RequiredMapSize:0}m");
            MainIslandExtent(f, out float width, out float depth);
            if (width < RequiredLand || depth < RequiredLand) problems.Add($"육지 범위 {width:0}m x {depth:0}m < {RequiredLand:0}m");

            // L01-03 작은 섬: 2개 이상
            int smallIslands = IslandLandmarks.SmallIslandCenters(f).Count;
            if (smallIslands < IslandLandmarks.MinSmallIslands) problems.Add($"작은 섬 {smallIslands}개 < {IslandLandmarks.MinSmallIslands}개");

            // L01-04~17 필수 구조물(L02 기준 섬 배치)
            Require(map, problems, IslandLandmarkKind.Plane, IslandLandmarkKind.BaseSite, "불시착 비행기");
            Require(map, problems, IslandLandmarkKind.Pilot, IslandLandmarkKind.BaseSite, "기장");
            Require(map, problems, IslandLandmarkKind.BaseSite, IslandLandmarkKind.BaseSite, "거점 터");
            // 12-10: 시작 구역에는 비행기·기장만 둔다(화물 잔해·첫 연료통 없음).
            Require(map, problems, IslandLandmarkKind.Pond, IslandLandmarkKind.BaseSite, "시작 민물 수원");
            Require(map, problems, IslandLandmarkKind.BigTree, IslandLandmarkKind.BigTree, "큰 나무");
            Require(map, problems, IslandLandmarkKind.FuelCan, IslandLandmarkKind.BigTree, "큰 나무 연료통");
            Require(map, problems, IslandLandmarkKind.Cave, IslandLandmarkKind.Cave, "동굴 입구");
            Require(map, problems, IslandLandmarkKind.FuelCan, IslandLandmarkKind.Cave, "동굴 연료통");
            Require(map, problems, IslandLandmarkKind.BoarHabitat, IslandLandmarkKind.BoarHabitat, "멧돼지 서식지");
            Require(map, problems, IslandLandmarkKind.FuelCan, IslandLandmarkKind.BoarHabitat, "멧돼지 서식지 연료통");
            Require(map, problems, IslandLandmarkKind.Pond, IslandLandmarkKind.BoarHabitat, "멧돼지 서식지 수원");
            Require(map, problems, IslandLandmarkKind.WolfHabitat, IslandLandmarkKind.WolfHabitat, "늑대 서식지");
            Require(map, problems, IslandLandmarkKind.WolfDen, IslandLandmarkKind.WolfHabitat, "늑대 서식지 뼈 굴");
            Require(map, problems, IslandLandmarkKind.FuelCan, IslandLandmarkKind.WolfHabitat, "늑대 서식지 연료통");
            Require(map, problems, IslandLandmarkKind.Pond, IslandLandmarkKind.WolfHabitat, "늑대 서식지 수원");
            Require(map, problems, IslandLandmarkKind.Plateau, IslandLandmarkKind.Plateau, "절벽 고원");
            Require(map, problems, IslandLandmarkKind.FuelCan, IslandLandmarkKind.Plateau, "절벽 고원 연료통");
            Require(map, problems, IslandLandmarkKind.Ladder, IslandLandmarkKind.Plateau, "절벽 고원 사다리 자리");

            // 수원: 시작 위치 밖 6곳(서식지 안 2 + 빈 곳 4), 미량 연료통 5개.
            int ponds = 0, traces = 0;
            foreach (var l in map.Landmarks)
            {
                if (l.Kind == IslandLandmarkKind.Pond && l.Site != IslandLandmarkKind.BaseSite) ponds++;
                if (l.Kind == IslandLandmarkKind.FuelCan && l.Site == IslandLandmarkKind.FuelCan) traces++;
            }
            if (ponds < 2 + IslandLandmarks.GapPonds) problems.Add($"시작 위치 밖 수원 {ponds}곳 < {2 + IslandLandmarks.GapPonds}곳");
            if (traces < IslandLandmarks.TraceCans) problems.Add($"미량 연료통 {traces}개 < {IslandLandmarks.TraceCans}개");

            // 걸어서 갈 수 있는지: 본섬 연료통(절벽 고원 위는 사다리 자리)과 수원에 시작 위치에서 닿아야 합니다.
            // 미량 연료통은 얕은 물을 걸어 건너 닿는 작은 섬에도 있어 그쪽 격자로 봅니다.
            var camp = new Vector2(map.CampPosition.x, map.CampPosition.z);
            var grid = new IslandWalkGrid(f);
            grid.Flood(camp);
            var wade = new IslandWalkDistance(f, camp, IslandWalkDistance.Wading);
            int fuelsNeedingClues = 0, clues = 0;
            foreach (var l in map.Landmarks)
            {
                if (l.Kind == IslandLandmarkKind.ClueCargo) clues++;
                bool fuel = l.Kind == IslandLandmarkKind.FuelCan && l.Site != IslandLandmarkKind.BaseSite && l.Site != IslandLandmarkKind.FuelCan;
                if (fuel) fuelsNeedingClues++;
                if (l.Kind == IslandLandmarkKind.FuelCan && l.Site == IslandLandmarkKind.FuelCan)
                {
                    if (!wade.Reachable(new Vector2(l.Position.x, l.Position.z))) problems.Add("미량 연료통에 걸어서 못 감");
                    continue;
                }
                if (!fuel && l.Kind != IslandLandmarkKind.Pond) continue;
                if (!grid.Reachable(IslandLandmarks.WalkTarget(map, l))) problems.Add($"{l.Site} {l.Kind}에 걸어서 못 감");
            }

            // L01-17: 단서 잔해는 연료통마다 있어야 합니다(시작 위치 통은 화물 잔해 옆이라 제외).
            if (clues < fuelsNeedingClues) problems.Add($"단서 잔해 {clues}개 < 연료통 {fuelsNeedingClues}개");
            return problems;
        }

        /// <summary>가장 큰 섬(Region 1)이 차지하는 가로·세로 범위, m.</summary>
        public static void MainIslandExtent(IslandHeightField f, out float width, out float depth)
        {
            int n = f.Resolution;
            int minX = n, maxX = -1, minZ = n, maxZ = -1;
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    if (f.Region[z * n + x] != 1) continue;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (z < minZ) minZ = z;
                    if (z > maxZ) maxZ = z;
                }
            width = maxX < 0 ? 0f : (maxX - minX) * f.Cell;
            depth = maxZ < 0 ? 0f : (maxZ - minZ) * f.Cell;
        }

        private static void Require(IslandMap map, List<string> problems, IslandLandmarkKind kind, IslandLandmarkKind site, string name)
        {
            foreach (var l in map.Landmarks)
                if (l.Kind == kind && l.Site == site) return;
            problems.Add(name + " 없음");
        }
    }
}

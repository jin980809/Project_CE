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

            // L01-04~17 필수 구조물
            Require(map, problems, IslandLandmarkKind.Plane, IslandLandmarkKind.BaseSite, "불시착 비행기");
            Require(map, problems, IslandLandmarkKind.Pilot, IslandLandmarkKind.BaseSite, "기장");
            Require(map, problems, IslandLandmarkKind.BaseSite, IslandLandmarkKind.BaseSite, "거점 터");
            Require(map, problems, IslandLandmarkKind.Cargo, IslandLandmarkKind.BaseSite, "화물 잔해");
            Require(map, problems, IslandLandmarkKind.FuelCan, IslandLandmarkKind.BaseSite, "첫 연료통");
            Require(map, problems, IslandLandmarkKind.Pond, IslandLandmarkKind.BaseSite, "시작 민물 수원");
            Require(map, problems, IslandLandmarkKind.Cave, IslandLandmarkKind.Cave, "동굴");
            Require(map, problems, IslandLandmarkKind.FuelCan, IslandLandmarkKind.Cave, "동굴 연료통");
            Require(map, problems, IslandLandmarkKind.Plateau, IslandLandmarkKind.Plateau, "고원·절벽");
            Require(map, problems, IslandLandmarkKind.Ladder, IslandLandmarkKind.Plateau, "절벽 사다리");
            Require(map, problems, IslandLandmarkKind.FuelCan, IslandLandmarkKind.Plateau, "절벽 위 연료통");
            Require(map, problems, IslandLandmarkKind.Pond, IslandLandmarkKind.Pond, "시작 위치 밖 수원");
            Require(map, problems, IslandLandmarkKind.WolfDen, IslandLandmarkKind.WolfDen, "늑대 서식지");
            Require(map, problems, IslandLandmarkKind.FuelCan, IslandLandmarkKind.WolfDen, "늑대 서식지 연료통");
            Require(map, problems, IslandLandmarkKind.BoarDen, IslandLandmarkKind.BoarDen, "멧돼지 서식지");
            Require(map, problems, IslandLandmarkKind.FuelCan, IslandLandmarkKind.BoarDen, "멧돼지 서식지 연료통");
            Require(map, problems, IslandLandmarkKind.BigTree, IslandLandmarkKind.BigTree, "큰 나무");
            Require(map, problems, IslandLandmarkKind.FuelCan, IslandLandmarkKind.BigTree, "큰 나무 연료통");

            // 걸어서 갈 수 있는지: 사다리를 열면 모든 본섬 연료통에 닿고, 사다리를 막으면 절벽 위에 못 닿아야 합니다.
            var camp = new Vector2(map.CampPosition.x, map.CampPosition.z);
            var walls = IslandLandmarks.Walls(map);
            var open = new IslandWalkGrid(f, walls, sealLadders: false);
            open.Flood(camp);
            int clues = 0;
            foreach (var l in map.Landmarks)
                if (l.Kind == IslandLandmarkKind.ClueCargo) clues++;
            foreach (var l in map.Landmarks)
            {
                if (l.Kind != IslandLandmarkKind.FuelCan || l.Site == IslandLandmarkKind.BaseSite || l.Site == IslandLandmarkKind.FuelCan) continue;
                if (l.Site == IslandLandmarkKind.BigTree) continue; // 나무 꼭대기는 나무 밑동으로 봅니다(아래에서 확인).
                if (!open.Reachable(new Vector2(l.Position.x, l.Position.z))) problems.Add($"{l.Site} 연료통에 걸어서 못 감");
            }
            foreach (var l in map.Landmarks)
            {
                if (l.Kind == IslandLandmarkKind.BigTree && !open.Reachable(new Vector2(l.Position.x, l.Position.z))) problems.Add("큰 나무에 걸어서 못 감");
                if (l.Kind == IslandLandmarkKind.Pond && !open.Reachable(new Vector2(l.Position.x, l.Position.z) + new Vector2(l.Radius + 2f, 0f))
                    && !open.Reachable(new Vector2(l.Position.x, l.Position.z) - new Vector2(l.Radius + 2f, 0f))) problems.Add("수원에 걸어서 못 감");
            }
            foreach (var l in map.Landmarks)
            {
                if (l.Kind != IslandLandmarkKind.Plateau) continue;
                var sealedGrid = new IslandWalkGrid(f, walls, sealLadders: true);
                sealedGrid.Flood(camp);
                if (sealedGrid.Reachable(new Vector2(l.Position.x, l.Position.z))) problems.Add("절벽 위에 사다리 없이 올라갈 수 있음");
            }

            // L01-17: 단서 잔해는 연료통마다 있어야 합니다(시작 위치 통은 화물 잔해 옆이라 제외).
            int fuelsNeedingClues = 0;
            foreach (var l in map.Landmarks)
                if (l.Kind == IslandLandmarkKind.FuelCan && l.Site != IslandLandmarkKind.BaseSite && l.Site != IslandLandmarkKind.FuelCan) fuelsNeedingClues++;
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

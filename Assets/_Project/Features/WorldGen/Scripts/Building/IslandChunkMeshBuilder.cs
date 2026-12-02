using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 높이맵의 한 청크 → 지형 메시. 높이맵 기울기로 연속적인 조명을 만들고,
    /// 표면(모래·풀·바위)마다 서브메시를 나눠 기존 단색 머티리얼(M_Sand, M_Grass, M_Rock)을 그대로 씁니다.
    /// </summary>
    public static class IslandChunkMeshBuilder
    {
        // 청크마다 새로 할당하지 않도록 재사용 (메인 스레드에서만 호출)
        private static readonly List<Vector3> Vertices = new List<Vector3>();
        private static readonly List<Vector3> Normals = new List<Vector3>();
        private static readonly List<int>[] Indices =
        {
            new List<int>(), new List<int>(), new List<int>(),
        };

        /// <summary>
        /// 격자 칸 (cellX0, cellZ0)부터 cellsX × cellsZ 칸을 메시로 만듭니다. 정점 좌표는 월드 좌표이고,
        /// 청크 오브젝트는 원점에 둡니다. (청크 경계 정점이 이웃과 정확히 같은 값이 되도록)
        /// </summary>
        public static Mesh Build(IslandHeightmap map, IslandGenSettings settings, int cellX0, int cellZ0, int cellsX, int cellsZ)
        {
            Vertices.Clear();
            Normals.Clear();
            foreach (var list in Indices) list.Clear();

            for (int cz = cellZ0; cz < cellZ0 + cellsZ; cz++)
            {
                for (int cx = cellX0; cx < cellX0 + cellsX; cx++)
                {
                    Vector3 p00 = Point(map, cx, cz);
                    Vector3 p10 = Point(map, cx + 1, cz);
                    Vector3 p01 = Point(map, cx, cz + 1);
                    Vector3 p11 = Point(map, cx + 1, cz + 1);
                    // 대각선 00-11로 나눕니다. IslandHeightmap.SampleHeight와 같은 분할이어야 합니다.
                    AddTriangle(map, settings, p00, p11, p10);
                    AddTriangle(map, settings, p00, p01, p11);
                }
            }

            var mesh = new Mesh { name = $"IslandChunk_{cellX0}_{cellZ0}" };
            if (Vertices.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(Vertices);
            mesh.SetNormals(Normals);
            mesh.subMeshCount = TerrainSurfaceRules.Count;
            for (int i = 0; i < TerrainSurfaceRules.Count; i++) mesh.SetTriangles(Indices[i], i, false);
            mesh.RecalculateBounds();
            return mesh;
        }

        // 청크 전체에서 같은 높이맵 기울기를 사용해 삼각형·청크 경계의 톱니 모양 명암을 없앱니다.
        private static Vector3 SurfaceNormal(IslandHeightmap map, Vector3 point)
        {
            int x = Mathf.RoundToInt((point.x - map.OriginX) / map.CellSize);
            int z = Mathf.RoundToInt((point.z - map.OriginZ) / map.CellSize);
            int x0 = Mathf.Max(0, x - 1), x1 = Mathf.Min(map.PointsX - 1, x + 1);
            int z0 = Mathf.Max(0, z - 1), z1 = Mathf.Min(map.PointsZ - 1, z + 1);
            float dx = (map.GetMeters(x1, z) - map.GetMeters(x0, z)) / ((x1 - x0) * map.CellSize);
            float dz = (map.GetMeters(x, z1) - map.GetMeters(x, z0)) / ((z1 - z0) * map.CellSize);
            return new Vector3(-dx, 1f, -dz).normalized;
        }

        private static Vector3 Point(IslandHeightmap map, int ix, int iz) =>
            new Vector3(map.WorldX(ix), map.GetMeters(ix, iz), map.WorldZ(iz));

        private static void AddTriangle(IslandHeightmap map, IslandGenSettings settings, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
            float averageHeight = (a.y + b.y + c.y) / 3f;
            var surface = TerrainSurfaceRules.Classify(averageHeight, normal.y, settings);
            var list = Indices[(int)surface];

            int start = Vertices.Count;
            Vertices.Add(a);
            Vertices.Add(b);
            Vertices.Add(c);
            Normals.Add(normal);
            Normals.Add(normal);
            Normals.Add(normal);
            list.Add(start);
            list.Add(start + 1);
            list.Add(start + 2);
        }
    }
}


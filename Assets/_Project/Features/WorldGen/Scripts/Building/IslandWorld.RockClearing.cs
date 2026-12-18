using System;
using System.Threading.Tasks;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 바위와 겹친 풀숲(알로에 등 Terrain 디테일)을 비운다(12-15 사용자: 바위를 뚫고 나온 식물이 없게).
    /// 디테일은 좌표·경사만 보고 뿌려서 바위 자리를 모른다. 바위 모양은 모델을 놓아 봐야 알 수 있어 오브젝트를 만든 뒤에 지운다.
    /// 씬에 배치된 섬도 Play에서 이것을 거치므로 다시 굽지 않아도 된다. 장식이라 섬 체크섬·저장에는 영향이 없다.
    /// </summary>
    public sealed partial class IslandWorld
    {
        // 바위에서 이 거리(m) 안에는 잎이 넓은 식물을 두지 않는다(뿌리가 밖이어도 잎이 바위를 뚫음).
        private const float RockPlantMargin = .5f;
        // 잔디는 칸(약 2.3m)의 이만큼 넘게 바위가 덮을 때만 지운다. 닿기만 해도 지우면 바위 둘레가 맨땅이 된다.
        private const float RockGrassCover = .5f;
        private static readonly string[] RockNames = { RockPrefix, HarvestPrefix + RockPrefix, FieldRockName, "IslandCli" };

        private void ClearPlantsUnderRocks()
        {
            var td = Terrain.terrainData;
            var prototypes = td.detailPrototypes;
            // 새로 세운 섬이면 풀 배열이 아직 지형에 들어가지 않고 메모리에 있다(BuildTerrain). 거기서 지우고 한 번만 넣는다.
            var pending = _pendingDetails;
            _pendingDetails = null;
            if (prototypes.Length == 0) return;
            Physics.SyncTransforms();

            int res = td.detailResolution;
            float cell = td.size.x / res;
            var origin = Terrain.transform.position;
            var near = new bool[res, res];
            var cover = new float[res, res];
            bool any = false;
            foreach (var go in _objects.Values)
            {
                if (go == null || !IsRockName(BaseName(go.name))) continue;
                foreach (var c in go.GetComponentsInChildren<Collider>())
                    if (!c.isTrigger) any |= MarkRock(c, origin, cell, near, cover);
            }
            if (pending != null)
            {
                ApplyPendingDetails(OwnTerrainData(td), prototypes, pending, any, near, cover);
                return;
            }
            if (!any) return;

            td = OwnTerrainData(td);
            for (int l = 0; l < prototypes.Length; l++)
            {
                bool grass = IsGrass(prototypes[l].prototype);
                var layer = td.GetDetailLayer(0, 0, res, res, l);
                bool changed = false;
                for (int z = 0; z < res; z++)
                    for (int x = 0; x < res; x++)
                    {
                        if (layer[z, x] == 0 || !(grass ? cover[z, x] > RockGrassCover : near[z, x])) continue;
                        layer[z, x] = 0;
                        changed = true;
                    }
                if (changed) td.SetDetailLayer(0, 0, l, layer);
            }
        }

        // 메모리에 있는 풀 배열에서 바위 자리를 지우고(규칙마다 동시에) 지형에 넣는다. 빈 규칙은 넣지 않는다(새 지형은 처음부터 비어 있음).
        private static void ApplyPendingDetails(TerrainData td, DetailPrototype[] prototypes, byte[][] pending, bool any, bool[,] near, float[,] cover)
        {
            int res = td.detailResolution;
            int count = Math.Min(prototypes.Length, pending.Length);
            // 프리팹 이름은 Unity 오브젝트라 메인 스레드에서 미리 읽어 둔다.
            var grass = new bool[count];
            for (int l = 0; l < count; l++) grass[l] = IsGrass(prototypes[l].prototype);
            if (any)
            {
                Parallel.For(0, count, l =>
                {
                    var layer = pending[l];
                    if (layer == null) return;
                    bool isGrass = grass[l];
                    for (int z = 0; z < res; z++)
                    {
                        int row = z * res;
                        for (int x = 0; x < res; x++)
                        {
                            if (layer[row + x] == 0 || !(isGrass ? cover[z, x] > RockGrassCover : near[z, x])) continue;
                            layer[row + x] = 0;
                        }
                    }
                });
            }

            var buffer = new int[res, res];
            for (int l = 0; l < count; l++)
            {
                var layer = pending[l];
                if (layer == null) continue;
                for (int z = 0; z < res; z++)
                {
                    int row = z * res;
                    for (int x = 0; x < res; x++) buffer[z, x] = layer[row + x];
                }
                td.SetDetailLayer(0, 0, l, buffer);
            }
        }

        // 위에서 내려 쏘아 땅 위로 나온 바위 모양을 찾고, 그 자리의 칸을 적는다(감싸는 상자로 재면 돌아간 바위 둘레가 넓게 빈다).
        private bool MarkRock(Collider rock, Vector3 origin, float cell, bool[,] near, float[,] cover)
        {
            int res = near.GetLength(0);
            var b = rock.bounds;
            float step = Mathf.Clamp(Mathf.Max(b.size.x, b.size.z) / 12f, .2f, cell / 3f);
            bool any = false;
            for (float z = b.min.z + step * .5f; z < b.max.z; z += step)
                for (float x = b.min.x + step * .5f; x < b.max.x; x += step)
                {
                    var ray = new Ray(new Vector3(x, b.max.y + 1f, z), Vector3.down);
                    if (!rock.Raycast(ray, out var hit, b.size.y + 2f)) continue;
                    if (hit.point.y < Terrain.SampleHeight(hit.point) + origin.y) continue;
                    any = true;
                    int cx = Mathf.FloorToInt((x - origin.x) / cell), cz = Mathf.FloorToInt((z - origin.z) / cell);
                    if (cx >= 0 && cz >= 0 && cx < res && cz < res) cover[cz, cx] += step * step / (cell * cell);
                    int x0 = Mathf.Max(0, Mathf.FloorToInt((x - RockPlantMargin - origin.x) / cell));
                    int x1 = Mathf.Min(res - 1, Mathf.FloorToInt((x + RockPlantMargin - origin.x) / cell));
                    int z0 = Mathf.Max(0, Mathf.FloorToInt((z - RockPlantMargin - origin.z) / cell));
                    int z1 = Mathf.Min(res - 1, Mathf.FloorToInt((z + RockPlantMargin - origin.z) / cell));
                    for (int j = z0; j <= z1; j++)
                        for (int i = x0; i <= x1; i++) near[j, i] = true;
                }
            return any;
        }

        // 에디터 Play에서 배치된 섬의 TerrainData는 에셋이라 그대로 고치면 Play를 끝내도 남는다. 복사본으로 바꿔 낀다(IslandTerrainDigger와 같은 이유).
        private TerrainData OwnTerrainData(TerrainData td)
        {
#if UNITY_EDITOR
            if (!Application.isPlaying || !UnityEditor.AssetDatabase.Contains(td)) return td;
            var copy = Instantiate(td);
            copy.name = td.name;
            Terrain.terrainData = copy;
            var ground = Terrain.GetComponent<TerrainCollider>();
            if (ground != null) ground.terrainData = copy;
            _terrainData = copy;
            return copy;
#else
            return td;
#endif
        }

        private static bool IsRockName(string name)
        {
            foreach (var prefix in RockNames)
                if (name.StartsWith(prefix, StringComparison.Ordinal)) return true;
            return false;
        }

        // 바닥에 깔리는 잔디와 잔가지. 나머지는 잎이 넓은 식물·해초로 본다.
        private static bool IsGrass(GameObject plant) =>
            plant != null && (plant.name.StartsWith("Grass", StringComparison.Ordinal) || plant.name.StartsWith("Branch", StringComparison.Ordinal));
    }
}

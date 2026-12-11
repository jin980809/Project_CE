using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ProjectCE.Editor
{
    /// <summary>
    /// 타이틀 배경용으로 지형을 보이는 범위만 남긴다. Terrain은 그대로 써서 풀·지면 질감·노멀맵은 인게임과 같다.
    /// 1. 지형을 16칸 묶음으로 나눠, 어느 카메라에도 안 걸리는 묶음을 고른다(깊은 바닷속도 안 보이니 뺀다).
    /// 2. 보이는 묶음을 감싸는 정사각형만 새 지형(TerrainData)으로 잘라 낸다(높이·지면 텍스처·풀·나무).
    /// 3. 그 안에서도 안 보이는 묶음은 구멍(hole)을 뚫어 그리지 않는다.
    /// </summary>
    internal static class BackdropTerrainCropper
    {
        private const int Block = 16;

        /// <summary>바다 표면보다 이만큼 더 깊은 땅은 물에 가려 안 보인다고 본다.</summary>
        private const float HiddenDepth = 8f;

        public struct Result
        {
            public int KeptBlocks;
            public int TotalBlocks;
            public int RemovedTrees;
            public int Resolution;
        }

        /// <param name="isVisible">월드 상자가 어느 카메라에든 보이면 true</param>
        /// <param name="clear">대기실 무대: 이 안의 나무는 뺀다(캐릭터를 가리지 않게)</param>
        /// <param name="seaLevel">바다 높이. 없으면 null</param>
        public static Result Crop(Terrain terrain, System.Func<Bounds, bool> isVisible, Bounds clear, float? seaLevel, string assetPath)
        {
            var result = new Result();
            var data = terrain.terrainData;
            int res = data.heightmapResolution;
            int cells = res - 1;
            var size = data.size;
            float cell = size.x / cells;
            var origin = terrain.transform.position;
            var heights = data.GetHeights(0, 0, res, res);

            // 1. 보이는 묶음 고르기
            int blocks = Mathf.CeilToInt(cells / (float)Block);
            var visible = new bool[blocks, blocks];
            int minX = int.MaxValue, minZ = int.MaxValue, maxX = -1, maxZ = -1;
            for (int bz = 0; bz < blocks; bz++)
            {
                for (int bx = 0; bx < blocks; bx++)
                {
                    int x0 = bx * Block, z0 = bz * Block;
                    int x1 = Mathf.Min(x0 + Block, cells), z1 = Mathf.Min(z0 + Block, cells);
                    float low = float.MaxValue, high = float.MinValue;
                    for (int z = z0; z <= z1; z++)
                    {
                        for (int x = x0; x <= x1; x++)
                        {
                            float h = heights[z, x] * size.y;
                            low = Mathf.Min(low, h);
                            high = Mathf.Max(high, h);
                        }
                    }

                    var bounds = new Bounds();
                    bounds.SetMinMax(origin + new Vector3(x0 * cell, low, z0 * cell), origin + new Vector3(x1 * cell, high + 2f, z1 * cell));
                    bool underSea = seaLevel.HasValue && bounds.max.y < seaLevel.Value - HiddenDepth;
                    if (underSea || !isVisible(bounds))
                    {
                        continue;
                    }

                    visible[bz, bx] = true;
                    result.KeptBlocks++;
                    minX = Mathf.Min(minX, x0);
                    minZ = Mathf.Min(minZ, z0);
                    maxX = Mathf.Max(maxX, x1);
                    maxZ = Mathf.Max(maxZ, z1);
                }
            }

            result.TotalBlocks = blocks * blocks;
            if (maxX < 0)
            {
                Debug.LogWarning("[TitleBackdrop] 카메라에 보이는 지형이 없습니다. 카메라 자리를 확인하세요.");
                return result;
            }

            // 2. 보이는 범위를 감싸는 정사각형(2의 거듭제곱 칸)으로 자르기. 지형 높이맵은 정사각형이어야 한다.
            int span = Mathf.Max(maxX - minX, maxZ - minZ);
            int side = Mathf.Min(Mathf.NextPowerOfTwo(Mathf.Max(span, 32)), cells);
            int cx = Mathf.Clamp((minX + maxX - side) / 2, 0, cells - side);
            int cz = Mathf.Clamp((minZ + maxZ - side) / 2, 0, cells - side);
            // 원래 지형의 지면 텍스처·풀 해상도와 칸이 딱 맞게 시작점을 맞춘다.
            int align = Mathf.Max(1, cells / Mathf.Min(data.alphamapResolution, data.detailResolution));
            cx -= cx % align;
            cz -= cz % align;
            result.Resolution = side + 1;

            AssetDatabase.DeleteAsset(assetPath);
            var cropped = new TerrainData { name = System.IO.Path.GetFileNameWithoutExtension(assetPath) };
            // 높이·지면 텍스처를 채우기 전에 에셋으로 만들어야 지면 텍스처가 함께 저장된다(IslandWorld와 같은 이유).
            AssetDatabase.CreateAsset(cropped, assetPath);
            cropped.heightmapResolution = side + 1;
            cropped.size = new Vector3(side * cell, size.y, side * cell);
            cropped.SetHeights(0, 0, data.GetHeights(cx, cz, side + 1, side + 1));

            cropped.terrainLayers = data.terrainLayers;
            int alpha = data.alphamapResolution * side / cells;
            cropped.alphamapResolution = Mathf.Max(16, alpha);
            int ax = cx * data.alphamapResolution / cells, az = cz * data.alphamapResolution / cells;
            cropped.SetAlphamaps(0, 0, data.GetAlphamaps(ax, az, cropped.alphamapResolution, cropped.alphamapResolution));

            int detail = Mathf.Max(16, data.detailResolution * side / cells);
            cropped.SetDetailResolution(detail, data.detailResolutionPerPatch);
            cropped.detailPrototypes = data.detailPrototypes;
            int dx = cx * data.detailResolution / cells, dz = cz * data.detailResolution / cells;
            for (int layer = 0; layer < data.detailPrototypes.Length; layer++)
            {
                cropped.SetDetailLayer(0, 0, layer, data.GetDetailLayer(dx, dz, detail, detail, layer));
            }

            cropped.wavingGrassAmount = data.wavingGrassAmount;
            cropped.wavingGrassSpeed = data.wavingGrassSpeed;
            cropped.wavingGrassStrength = data.wavingGrassStrength;
            cropped.wavingGrassTint = data.wavingGrassTint;

            // 나무: 보이고 대기실 무대를 가리지 않는 것만, 새 지형 기준 위치로 옮겨 담는다.
            cropped.treePrototypes = data.treePrototypes;
            var newOrigin = origin + new Vector3(cx * cell, 0f, cz * cell);
            var trees = new List<TreeInstance>();
            foreach (var tree in data.treeInstances)
            {
                var world = origin + Vector3.Scale(tree.position, size);
                var local = world - newOrigin;
                bool inside = local.x >= 0f && local.z >= 0f && local.x <= cropped.size.x && local.z <= cropped.size.z;
                var trunk = new Bounds(world + Vector3.up * 2f, new Vector3(2f, 4f, 2f));
                var crown = new Bounds(world + Vector3.up * 8f, new Vector3(15f, 31f, 15f));
                if (!inside || trunk.Intersects(clear) || !isVisible(crown))
                {
                    result.RemovedTrees++;
                    continue;
                }

                var moved = tree;
                moved.position = new Vector3(local.x / cropped.size.x, tree.position.y, local.z / cropped.size.z);
                trees.Add(moved);
            }

            cropped.SetTreeInstances(trees.ToArray(), false);

            // 3. 안 보이는 묶음은 구멍. holes는 칸 단위(높이맵 - 1)이고 true가 땅이다.
            var holes = data.GetHoles(cx, cz, side, side);
            for (int z = 0; z < side; z++)
            {
                for (int x = 0; x < side; x++)
                {
                    if (!visible[(cz + z) / Block, (cx + x) / Block])
                    {
                        holes[z, x] = false;
                    }
                }
            }

            cropped.SetHoles(0, 0, holes);
            EditorUtility.SetDirty(cropped);

            // 같은 Terrain 컴포넌트(그리기 설정 그대로)에 새 지형만 바꿔 끼운다. 원래 지형은 메모리에만 있던 것이라 지운다.
            terrain.terrainData = cropped;
            terrain.transform.position = newOrigin;
            var collider = terrain.GetComponent<TerrainCollider>();
            if (collider != null)
            {
                collider.terrainData = cropped;
            }

            Object.DestroyImmediate(data);
            return result;
        }
    }
}

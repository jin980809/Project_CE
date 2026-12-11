using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 에디터에서 씬에 배치된 섬(Build WorldGen Test Scene)의 TerrainData는 에셋이라, Play 중에 그대로 고치면 Play를 끝내도 남는다(12-11).
    /// 지형을 고치기 전에 <see cref="Ensure"/>를 부르면 처음 한 번 복사본으로 바꿔 끼운다(지형·지형 콜라이더 둘 다).
    /// 게임 중에 만든 섬(에셋 아님)이나 빌드에서는 아무것도 하지 않는다. 덤불 숨기기(사냥)가 쓰고, 땅 파기(WorldGen)는 같은 일을 따로 한다.
    /// </summary>
    public static class TerrainRuntimeCopy
    {
        public static void Ensure(Terrain terrain)
        {
#if UNITY_EDITOR
            if (terrain == null || !Application.isPlaying) return;
            var data = terrain.terrainData;
            if (data == null || !UnityEditor.AssetDatabase.Contains(data)) return;
            var copy = Object.Instantiate(data);
            copy.name = data.name + " (Play 중 복사본)";
            terrain.terrainData = copy;
            var collider = terrain.GetComponent<TerrainCollider>();
            if (collider != null) collider.terrainData = copy;
#endif
        }
    }
}

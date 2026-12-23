using UnityEngine;

namespace ProjectCE.Features.Dock
{
    /// <summary>
    /// 선착장(출발 전 대기맵) 씬의 자리 정보. 메뉴 ProjectCE/Dock/Build Dock Scene이 채운다.
    /// 바다 높이와 땅은 헤엄칠 깊이를 재는 데, 입장 위치는 사람마다 서는 자리를 고르는 데 쓴다.
    /// </summary>
    public sealed class DockSite : MonoBehaviour
    {
        [SerializeField] private Terrain _terrain;
        [Tooltip("바다 표면 높이(월드 Y, m)")]
        [SerializeField] private float _seaLevel;
        [Tooltip("입장 위치. 순서 = 자리 번호")]
        [SerializeField] private Transform[] _spawns;

        public float SeaLevel => _seaLevel;

        /// <summary>자리 번호의 입장 위치. 자리보다 큰 번호는 처음부터 다시 쓴다. 하나도 없으면 null.</summary>
        public Transform Spawn(int seat) =>
            _spawns == null || _spawns.Length == 0 ? null : _spawns[Mathf.Abs(seat) % _spawns.Length];

        /// <summary>이 자리의 물 깊이(m, 바다 표면에서 바닥까지). 땅이면 0보다 작다.</summary>
        public float WaterDepth(Vector3 position) =>
            _terrain == null ? 0f : _seaLevel - (_terrain.SampleHeight(position) + _terrain.transform.position.y);
    }
}

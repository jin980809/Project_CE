using Mirror;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 호스트-클라이언트용 시드 동기화. 호스트(서버)가 시드를 정해 SyncVar로 보내고, 모두 같은 시드로 IslandWorld.Build를 부릅니다.
    /// 맵 데이터 자체는 보내지 않습니다. 쓰는 씬에서는 IslandWorld의 Build On Awake를 끄세요.
    /// 아직 싱글 테스트만 하므로 테스트 씬에는 넣지 않았습니다.
    /// </summary>
    public sealed class IslandNetworkSeed : NetworkBehaviour
    {
        [SerializeField] private IslandWorld _world;
        [Tooltip("0이면 호스트가 무작위 시드를 고릅니다. 개발 중 같은 섬을 보려면 값을 넣습니다.")]
        [SerializeField] private long _fixedSeed;

        [SyncVar(hook = nameof(OnSeedChanged))]
        private ulong _seed;

        public ulong Seed => _seed;

        public override void OnStartServer()
        {
            if (_world == null) _world = IslandWorld.Current;
            // 검증된 시드 목록이 있으면 그중에서 고릅니다(레벨 요청서 L01-01).
            if (_seed == 0) _seed = _fixedSeed != 0 ? (ulong)_fixedSeed : _world != null ? _world.NewSeed() : IslandSeeds.NewRandom();
            BuildIfNeeded(_seed);
        }

        public override void OnStartClient()
        {
            // 호스트는 OnStartServer에서 이미 만들었습니다.
            if (!isServer) BuildIfNeeded(_seed);
        }

        private void OnSeedChanged(ulong oldSeed, ulong newSeed)
        {
            if (!isServer) BuildIfNeeded(newSeed);
        }

        private void BuildIfNeeded(ulong seed)
        {
            if (seed == 0) return;
            if (_world == null) _world = IslandWorld.Current;
            if (_world == null)
            {
                Debug.LogError("[IslandNetworkSeed] IslandWorld를 찾지 못했습니다.", this);
                return;
            }
            if (_world.Map != null && _world.Seed == seed) return;
            _world.Build(seed);
        }
    }
}

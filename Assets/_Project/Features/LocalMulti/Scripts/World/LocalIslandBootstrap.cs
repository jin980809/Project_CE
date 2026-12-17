using Mirror;
using ProjectCE.Features.WorldGen;
using UnityEngine;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 섬 씬이 열리는 순간 섬을 만든다. 방장은 정한 시드(없으면 검증된 시드 목록에서 고름), 참가자는 인증 때 받은 시드로 만든다.
    /// 시드만 같으면 모든 PC가 같은 섬을 만든다(맵 데이터는 보내지 않음).
    ///
    /// 왜 Awake에서 먼저 도나: 사냥·생존·인벤토리 같은 기능이 Start에서 섬(지형·물·서식지)을 읽는다.
    /// 싱글 테스트 씬(IslandWorld의 Build On Awake)과 같은 순서를 맞추려고 실행 순서를 가장 앞으로 당겼다.
    /// 그래서 이 씬의 IslandWorld는 Build On Awake를 끈다(빌더가 끔).
    ///
    /// 로비를 거치지 않고 이 씬을 바로 Play하면 무작위 시드로 혼자 플레이한다.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class LocalIslandBootstrap : MonoBehaviour
    {
        [SerializeField] private IslandWorld _world;
        [Tooltip("내 PC의 생존자(싱글과 같은 구성). 자리 번호만큼 옆으로 옮겨 겹치지 않게 세운다.")]
        [SerializeField] private Transform _survivor;
        [Tooltip("자리 번호마다 옆으로 벌리는 거리(m).")]
        [SerializeField, Min(0.5f)] private float _slotSpacing = 1.8f;

        /// <summary>이 씬의 내 생존자. 네트워크 아바타가 이 위치를 따라가서 다른 사람에게 보낸다.</summary>
        public static Transform LocalSurvivor { get; private set; }

        private void Awake()
        {
            LocalSurvivor = _survivor;
            if (_world == null) _world = FindFirstObjectByType<IslandWorld>();
            if (_world == null)
            {
                Debug.LogError("[LocalMulti] 섬 씬에 IslandWorld가 없습니다. 메뉴 ProjectCE > LocalMulti > Build Local Multi Scenes를 다시 실행하세요.", this);
                return;
            }

            bool networked = NetworkServer.active || NetworkClient.active;
            if (LocalSession.Seed == 0)
            {
                if (networked && !NetworkServer.active)
                {
                    // 참가자인데 시드가 없으면 인증이 잘못된 것. 다른 섬을 만들지 않고 알린다.
                    Debug.LogError("[LocalMulti] 방장에게 섬 시드를 받지 못했습니다.", this);
                    return;
                }
                LocalSession.Seed = _world.NewSeed();
            }

            _world.Build(LocalSession.Seed);
            if (!networked) Debug.Log("[LocalMulti] 로비를 거치지 않아 혼자 플레이합니다. 시드 " + LocalSession.Seed);
            SpreadSpawn();
            // 섬 상태 동기화(시계·채집물·바닥 아이템 …). 혼자 플레이할 때는 붙이지 않아 싱글과 똑같이 돈다.
            if (networked)
            {
                gameObject.AddComponent<LocalWorldSync>();
                gameObject.AddComponent<LocalBuildSync>();
                gameObject.AddComponent<LocalStorageSync>();
                // 모닥불·증류기 칸과 증류기 설치(12-11).
                gameObject.AddComponent<LocalStationSync>();
                gameObject.AddComponent<LocalTorchSync>();
                gameObject.AddComponent<LocalCampSync>();
                // 연료통 들기·기장 급유(방장 판정). 연료통은 섬을 만들 때(위 Build) 이미 붙어 있다.
                gameObject.AddComponent<LocalEscapeSync>();
                // 연료통 기믹 상태(박치기 바위·늑대 굴, 방장이 정함).
                gameObject.AddComponent<LocalGimmickSync>();
                // 같은 모닥불에 함께 앉으면 밝힌 지도를 서로 합친다(12-11).
                gameObject.AddComponent<LocalMapSync>();
                // 동물 역할(방장/참가자)은 IslandField.Start 전에 정해야 해서 여기(Awake)에서 붙인다.
                gameObject.AddComponent<LocalWildlifeSync>();
            }
        }

        private void OnDestroy()
        {
            if (LocalSurvivor == _survivor) LocalSurvivor = null;
        }

        // 모두 캠프 앞 같은 자리에 서지 않게 자리 번호대로 좌우로 벌린다: 0, +1칸, -1칸, +2칸 …
        // 캠프(모닥불 둘레) 쪽으로 밀리지 않게 앞뒤가 아니라 옆으로만 옮긴다.
        private void SpreadSpawn()
        {
            int slot = LocalSession.Slot;
            if (_survivor == null || slot <= 0) return;
            int step = (slot + 1) / 2;
            float side = (slot % 2 == 1 ? 1f : -1f) * step * _slotSpacing;
            var target = _survivor.position + _survivor.right * side;
            var terrain = _world.Terrain;
            if (terrain != null) target.y = terrain.transform.position.y + terrain.SampleHeight(target) + 0.1f;

            var controller = _survivor.GetComponent<CharacterController>();
            if (controller != null) controller.enabled = false;
            _survivor.position = target;
            if (controller != null) controller.enabled = true;
            Physics.SyncTransforms();
        }
    }
}

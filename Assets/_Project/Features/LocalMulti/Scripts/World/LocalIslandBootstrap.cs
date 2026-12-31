using System;
using System.Collections;
using System.Collections.Generic;
using Mirror;
using ProjectCE.Core;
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
    /// 섬 만들기는 여러 프레임에 나눠 돈다(<see cref="IslandWorld.BuildSteps"/>, 12-18). 그 사이 출발 화면이 로딩바를 그린다(<see cref="IslandLoadProgress"/>).
    /// 섬을 읽는 기능이 섬보다 먼저 켜지지 않게, 이 오브젝트·섬·카메라·환경 말고 씬의 다른 최상위 오브젝트는 다 만들 때까지 꺼 둔다.
    /// 접속 준비(Ready)도 섬이 다 될 때까지 미룬다(<see cref="LocalNetworkManager"/>).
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

        // 섬을 만드는 동안 꺼 둔 최상위 오브젝트. 생존자가 든 것은 맨 뒤(다른 기능을 Awake에서 찾으므로 마지막에 켠다).
        private readonly List<GameObject> _parked = new List<GameObject>();
        private SimulationMode _simulation;
        private bool _networked;
        private bool _building;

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

            _networked = networked;
            // 섬 만들기를 여러 프레임에 나눠 출발 화면의 로딩바가 움직이게 한다(12-18).
            // 그동안 섬을 읽는 기능(생존자·사냥·건설)은 꺼 둔다. 예전처럼 섬이 다 된 뒤에 켜지게(Awake·Start 순서를 지키려고).
            IslandLoadProgress.Begin();
            ParkOthers();
            // 섬을 짓는 도중에 물리가 돌면 방금 놓은 것들이 움직일 수 있다. 예전처럼 다 지은 뒤에 돌게 멈춰 둔다.
            _simulation = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            _building = true;
            StartCoroutine(BuildIsland());
        }

        private IEnumerator BuildIsland()
        {
            // 날씨는 섬 시드와 날짜로 정해지므로 방장·참가자가 따로 주고받지 않아도 같다.
            WorldWeather.Seed = LocalSession.Seed;
            var steps = _world.BuildSteps(LocalSession.Seed);
            bool finishing = false;
            while (true)
            {
                bool more;
                try
                {
                    more = steps.MoveNext();
                }
                catch (Exception e)
                {
                    // 섬을 다 못 만들어도 화면이 영영 멈추지 않게 남은 일을 마친다.
                    Debug.LogException(e, this);
                    more = false;
                }
                if (!more) break;
                var step = steps.Current;
                IslandLoadProgress.Report(step.Progress, step.Label);
                if (step.Finishing && !finishing)
                {
                    // 마무리(랜드마크·탈출 자리·Built)는 생존자가 켜져 있어야 찾을 수 있다. 켠 뒤로는 쉬지 않고 끝까지 만든다.
                    finishing = true;
                    Unpark();
                }
                // 한 프레임 쉬어 로딩바를 그린다. 마무리부터는 쉬면 켜 둔 기능의 Start가 섬보다 먼저 돌아 쉬지 않는다.
                if (!finishing) yield return null;
            }
            Unpark();
            // 동기화를 다 붙인 뒤에 "다 됨"을 알린다. 그래야 미뤄 둔 접속 준비(Ready)·섬 상태 받기가 받을 곳이 생긴 뒤에 돈다.
            AfterBuilt();
            EndBuilding();
        }

        // 섬이 다 된 뒤(예전에는 Awake에서 Build 바로 뒤에) 하던 일.
        private void AfterBuilt()
        {
            bool networked = _networked;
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
                // 모닥불 옆에서 들어 옮기는 요리(12-31).
                gameObject.AddComponent<LocalDishSync>();
                // 침대와 모두 자면 아침으로 넘기기(12-23).
                gameObject.AddComponent<LocalBedSync>();
                gameObject.AddComponent<LocalTorchSync>();
                gameObject.AddComponent<LocalCampSync>();
                // 연료통 들기·기장 급유(방장 판정). 연료통은 섬을 만들 때(위 Build) 이미 붙어 있다.
                gameObject.AddComponent<LocalEscapeSync>();
                // 연료통 기믹 상태(박치기 바위·늑대 굴, 방장이 정함).
                gameObject.AddComponent<LocalGimmickSync>();
                // 같은 모닥불에 함께 앉으면 밝힌 지도를 서로 합친다(12-11).
                gameObject.AddComponent<LocalMapSync>();
                // 동물 역할(방장/참가자)은 IslandField.Start 전에 정해야 한다. 꺼 둔 사냥을 켠 같은 프레임에 붙여 Start보다 앞선다.
                gameObject.AddComponent<LocalWildlifeSync>();
                // 밭·들작물·먹이통·가축(12-29).
                gameObject.AddComponent<LocalFarmSync>();
            }
        }

        private void OnDestroy()
        {
            if (LocalSurvivor == _survivor) LocalSurvivor = null;
            // 다 만들기 전에 씬을 나갔으면(방 나가기 등) 물리·진행 상황을 되돌린다. 안 그러면 다음 방이 계속 "만드는 중"으로 남는다.
            EndBuilding();
        }

        private void EndBuilding()
        {
            if (!_building) return;
            _building = false;
            Physics.simulationMode = _simulation;
            IslandLoadProgress.Finish();
        }

        // 이 오브젝트·섬·카메라(섬 만들기가 Camera.main을 씀)·환경(IslandAtmosphere를 찾음)이 든 최상위 오브젝트만 켜 두고 나머지를 끈다.
        private void ParkOthers()
        {
            var keep = new HashSet<GameObject> { transform.root.gameObject, _world.transform.root.gameObject };
            GameObject survivorRoot = _survivor != null ? _survivor.root.gameObject : null;
            foreach (var root in gameObject.scene.GetRootGameObjects())
            {
                if (keep.Contains(root) || !root.activeSelf) continue;
                if (root.GetComponentInChildren<Camera>(true) != null || root.GetComponentInChildren<IslandAtmosphere>(true) != null) continue;
                root.SetActive(false);
                _parked.Add(root);
            }
            // 생존자의 HuntingWorker가 Awake에서 IslandField(사냥)를 찾으므로 생존자를 맨 마지막에 켠다.
            if (survivorRoot != null && _parked.Remove(survivorRoot)) _parked.Add(survivorRoot);
        }

        private void Unpark()
        {
            foreach (var root in _parked)
                if (root != null) root.SetActive(true);
            _parked.Clear();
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

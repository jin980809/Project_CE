using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Construction
{
    /// <summary>
    /// 건설 모드(B)에서 설계도 클릭 선택·배치, E 이어 짓기, X 철거 모드, C 중단을 처리합니다.
    /// (12-07부터 건설 모드 키 처리는 빠져 있고, 시설 세트 놓기와 근처 건축물 회수[B, ConstructionController.Reclaim.cs]만 씁니다.)
    /// 건설은 단계마다 재료를 내고 진행하며, 재료가 모자라면 멈춥니다.
    /// </summary>
    public partial class ConstructionController : MonoBehaviour
    {
        private int _campStart;
        [SerializeField] private ConstructionBlueprint[] _blueprints;
        [SerializeField] private MonoBehaviour _workerBehaviour;
        [SerializeField] private MonoBehaviour _resourcesBehaviour;
        [SerializeField] private FenceConnections _fences;
        [SerializeField] private Material _validPreviewMaterial;
        [SerializeField] private Material _invalidPreviewMaterial;
        [SerializeField] private Material _unfinishedMaterial;
        [SerializeField] private Shader _revealShader;
        [SerializeField, Min(.5f)] private float _workRange = 1.6f;
        [SerializeField, Min(2f)] private float _placementRange = 14f;
        private const int IgnoreRaycastMask = ~(1 << 2);
        private readonly List<ResourceCost> _missing = new List<ResourceCost>();
        private readonly List<ConstructionSite> _attachedPlanks = new List<ConstructionSite>();
        private IConstructionWorker _worker;
        private IResourceStore _resources;
        private Camera _camera;
        private ConstructionHud _hud;
        private GameObject _ghost;
        private Renderer[] _ghostRenderers;
        private Material[][] _validMaterials;
        private Material[][] _invalidMaterials;
        private ConstructionSite _activeSite;
        private bool _activeIsDemolition;
        private ConstructionSite _nearbySite;
        private ConstructionSite _demolishTarget;
        // 건설 기능 밖에서 만든 철거 가능한 시설(작업대 등). 지워진 오브젝트를 알아채려고 MonoBehaviour로 들고 있습니다.
        private MonoBehaviour _otherTarget;
        private bool _demolishMode;
        private int _selection = -1;
        private bool _buildMode;
        private float _yaw;
        private ConstructionSite _previewSupport;
        private float _foundationSkirt;
        public bool CampTab { get; private set; }
        public bool HasCampTab => _campStart > 0 && _campStart < _blueprints.Length;
        public int TabStart => CampTab ? _campStart : 0;
        public int TabCount => CampTab ? _blueprints.Length - _campStart : HasCampTab ? _campStart : _blueprints.Length;

        public void SetCampTab(bool camp)
        {
            if (camp == CampTab || camp && !HasCampTab) return;
            Cancel();
            CampTab = camp;
        }

        private void SelectSlot(int slot)
        {
            if (slot < TabCount) SelectBlueprint(TabStart + slot);
        }
        private bool _valid;
        private bool _previousValid;
        private FenceConnections.Guide _guide;
        private string _placementReason;

        public ConstructionBlueprint[] Blueprints => _blueprints;
        public int Selection => _selection;
        public bool DemolishMode => _demolishMode;
        // 건설 모드: 설계도 칸이 보이고 클릭으로 고른다.
        public bool BuildMode => _buildMode;
        public ConstructionSite ActiveSite => _activeSite;
        public ConstructionSite NearbySite => _nearbySite;
        public bool PlacementValid => _valid;

        public string Prompt
        {
            get
            {
                if (_activeSite != null)
                {
                    if (_activeIsDemolition) return "철거 중  ·  [C] 취소";
                    return StageLabel(_activeSite) + " 짓는 중  ·  [C] 중단";
                }
                if (_demolishMode)
                {
                    if (_demolishTarget == null && _otherTarget != null)
                    {
                        var other = (IDemolishable)_otherTarget;
                        return InWorkRange(other) ? "[좌클릭] " + other.DisplayName + " 철거 (만들 때 든 재료 전부 돌려받음)  ·  [C] 해제" : "가까이 가서 [좌클릭]으로 철거하세요";
                    }
                    if (_demolishTarget == null) return "철거 모드  ·  철거할 구조물에 마우스를 올리세요  ·  [C] 해제";
                    if (!_demolishTarget.IsComplete) return "[좌클릭] 즉시 철거 (미완성, 낸 재료 모두 돌려받음)  ·  [C] 해제";
                    return InWorkRange(_demolishTarget) ? "[좌클릭] 철거 (만들 때 든 재료 전부 돌려받음)  ·  [C] 해제" : "가까이 가서 [좌클릭]으로 철거하세요";
                }
                if (_selection >= 0)
                {
                    if (!_valid) return _placementReason;
                    string costs = ResourceTypeNames.Format(_blueprints[_selection].TotalCosts());
                    return _blueprints[_selection].IsPlank
                        ? "[좌클릭] 판자 착공  ·  " + costs + "  ·  [C] 취소"
                        : "[좌클릭] 착공  ·  [R] 회전  ·  전체 재료: " + costs + "  ·  [C] 취소";
                }
                if (_nearbySite != null)
                {
                    var stage = _nearbySite.CurrentStage;
                    return _nearbySite.StagePaid
                        ? "[E] 이어서 건설  ·  " + StageLabel(_nearbySite)
                        : "[E] 이어서 건설  ·  다음: " + stage.Name + " (" + ResourceTypeNames.Format(stage.Costs) + ")";
                }
                if (!_buildMode) return "[B] 건설 모드";
                // 3인칭은 커서가 잠겨 가운데 조준점으로 고른다. Alt를 누르면 커서가 풀려 칸을 클릭할 수 있다.
                if (Cursor.lockState == CursorLockMode.Locked)
                    return "숫자 부품 선택  ·  [Alt] 누른 채 칸·탭 클릭  ·  [X] 철거  ·  [B] 닫기";
                return HasCampTab ? "숫자·클릭 부품 선택  ·  위 탭 클릭 전환  ·  [X] 철거  ·  [B] 닫기"
                    : "숫자·클릭 부품 선택  ·  [X] 철거  ·  [B] 닫기";
            }
        }

        public static string StageLabel(ConstructionSite site)
        {
            if (site.IsComplete) return site.Blueprint.DisplayName;
            string label = site.CurrentStage.Name;
            return site.StageCount > 1 ? (site.StageIndex + 1) + "/" + site.StageCount + " " + label : label;
        }

        private readonly System.Collections.Generic.Dictionary<FacilityKind, IFacilityBuilder> _campFacilities =
            new System.Collections.Generic.Dictionary<FacilityKind, IFacilityBuilder>();

        private void Awake()
        {
            _worker = _workerBehaviour as IConstructionWorker;
            _resources = _resourcesBehaviour as IResourceStore;
            _camera = Camera.main;
            _hud = GetComponent<ConstructionHud>();
            if (_hud != null) _hud.enabled = false;
            // 통나무 묶음·문·집 설계도(12-10)는 설계도 없이 코드로 그려서 설계도 목록과 상관없이 등록한다.
            _boardBuilder = new BoardBuilder(_validPreviewMaterial, _invalidPreviewMaterial);
            Facilities.Register(FacilityKind.Board, _boardBuilder);
            _doorBuilder = new BoardBuilder(_validPreviewMaterial, _invalidPreviewMaterial, door: true);
            Facilities.Register(FacilityKind.Door, _doorBuilder);
            _houseBuilder = new HouseBuilder(_validPreviewMaterial, _invalidPreviewMaterial);
            Facilities.Register(FacilityKind.House, _houseBuilder);
            if (_blueprints == null) return;
            // 씬 목록에는 뺀 텐트가 남아 있어 켤 때 걸러 낸다(12-23). 모든 PC가 똑같이 걸러 목록 번호는 서로 맞는다.
            _blueprints = System.Array.FindAll(_blueprints, blueprint => blueprint == null || blueprint.Id != RemovedTentId);

            for (int i = 0; i < _blueprints.Length; i++)
            {
                var kind = CampFacilityKind(_blueprints[i]);
                if (kind == FacilityKind.None || _campFacilities.ContainsKey(kind)) continue;
                var builder = _blueprints[i].IsPlank ? new PlankFacilityBuilder(this, i) : new CampFacilityBuilder(this, i);
                _campFacilities.Add(kind, builder);
                Facilities.Register(kind, builder);
            }
        }

        private BoardBuilder _boardBuilder, _doorBuilder;
        private HouseBuilder _houseBuilder;

        private void OnDestroy()
        {
            foreach (var facility in _campFacilities) Facilities.Unregister(facility.Key, facility.Value);
            if (_boardBuilder != null) Facilities.Unregister(FacilityKind.Board, _boardBuilder);
            if (_doorBuilder != null) Facilities.Unregister(FacilityKind.Door, _doorBuilder);
            if (_houseBuilder != null) Facilities.Unregister(FacilityKind.House, _houseBuilder);
        }

        internal const string RemovedTentId = "tent";

        private static FacilityKind CampFacilityKind(ConstructionBlueprint blueprint)
        {
            if (blueprint == null || blueprint.CompletedPrefab == null || blueprint.Piece != ConstructionPiece.Legacy)
                return FacilityKind.None;
            if (blueprint.IsFencePost) return FacilityKind.FencePost;
            if (blueprint.IsPlank) return FacilityKind.FencePanel;
            return FacilityKind.None;
        }

        // 아이템으로 놓을 때도 설계도의 건설 시간만큼 망치질하게 한다(IFacilityBuildTime).
        private class CampFacilityBuilder : IFacilityBuilder, IFacilityBuildTime
        {
            protected readonly ConstructionController _owner;
            protected readonly int _index;
            protected ConstructionBlueprint Blueprint => _owner._blueprints[_index];

            public CampFacilityBuilder(ConstructionController owner, int index)
            {
                _owner = owner;
                _index = index;
            }

            public string Name => Blueprint.DisplayName;
            public float BuildSeconds => Blueprint.BuildSeconds;

            public GameObject BuildGhost()
            {
                var ghost = Instantiate(Blueprint.CompletedPrefab);
                ConstructionSite.SetGhost(ghost, _owner._validPreviewMaterial);
                return ghost;
            }

            public void SetGhostColor(GameObject ghost, Color color)
            {
                var material = color.g > color.r ? _owner._validPreviewMaterial : _owner._invalidPreviewMaterial;
                foreach (var renderer in ghost.GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer.sharedMaterial != material && !OutlineMarker.IsPart(renderer)) renderer.sharedMaterial = material;
                }
            }

            public virtual bool CheckSpot(Vector3 at, Quaternion rotation, Transform person, out Vector3 floor, out string reason)
            {
                floor = at;
                bool grounded = ConstructionPlacement.TryGround(new Ray(at + Vector3.up * 2f, Vector3.down), 4f, out var ground);
                // 목책은 통나무 바닥과 벽 위에도 세운다(12-29 사용자).
                if (Blueprint.IsFencePost && ConstructionPlacement.TryDeck(at, out var deck, out var board) && (!grounded || ground.point.y <= deck.y))
                {
                    bool fits = ConstructionPlacement.CanPlaceOnDeck(Blueprint, ref deck, board, rotation, out reason);
                    floor = deck;
                    return fits;
                }
                if (!grounded)
                {
                    reason = "땅 위에 놓아 주세요";
                    return false;
                }
                floor = ground.point;
                return ConstructionPlacement.CanPlace(Blueprint, floor, rotation, out reason);
            }

            public virtual void Build(Vector3 position, Quaternion rotation)
            {
                var site = _owner.PlaceRemote(_index, position, rotation, 0f, 0f, null, null, null);
                if (site != null) site.ApplyRemoteState(site.StageCount, true, 1f);
            }
        }

        // 울타리 판자 아이템(12-18): 땅 아무 데나 놓이던 것을 건설 모드처럼 다 지은 목책 두 개 사이(가이드)에만 걸게 한다.
        // 자리와 방향은 커서에 가장 가까운 가이드가 정하므로 IFacilityPose로 놓기 화면에 돌려준다.
        private sealed class PlankFacilityBuilder : CampFacilityBuilder, IFacilityPose
        {
            // 다 지을 때 다시 볼 때 자리가 가이드 가운데에서 이만큼(m) 안이면 같은 가이드로 본다.
            private const float SameSpot = .25f;

            public PlankFacilityBuilder(ConstructionController owner, int index) : base(owner, index)
            {
            }

            public string ToggleHint => null;

            public void Toggle()
            {
            }

            public bool CheckPose(RaycastHit hit, Quaternion rotation, Transform person, out Pose pose, out string reason)
            {
                pose = new Pose(hit.point, rotation);
                if (!TryGuide(hit.point, out var guide, out reason)) return false;
                FenceConnections.SpanPose(guide.A.transform.position, guide.B.transform.position, out var position, out var spanRotation, out _);
                pose = new Pose(position, spanRotation);
                return true;
            }

            public override bool CheckSpot(Vector3 at, Quaternion rotation, Transform person, out Vector3 floor, out string reason)
            {
                floor = at;
                if (!TryGuide(at, out var guide, out reason)) return false;
                FenceConnections.SpanPose(guide.A.transform.position, guide.B.transform.position, out var position, out _, out _);
                if ((position - at).sqrMagnitude > SameSpot * SameSpot)
                {
                    reason = "판자를 놓을 목책 사이가 바뀌었어요";
                    return false;
                }
                floor = position;
                return true;
            }

            public override void Build(Vector3 position, Quaternion rotation)
            {
                if (!TryGuide(position, out var guide, out _)) return;
                FenceConnections.SpanPose(guide.A.transform.position, guide.B.transform.position, out var at, out var spanRotation, out float length);
                var site = _owner.PlaceRemote(_index, at, spanRotation, length, 0f, null, guide.A, guide.B);
                if (site != null) site.ApplyRemoteState(site.StageCount, true, 1f);
            }

            private bool TryGuide(Vector3 point, out FenceConnections.Guide guide, out string reason)
            {
                guide = default;
                var fences = _owner._fences;
                if (fences == null)
                {
                    reason = "울타리 연결 설정이 없어요";
                    return false;
                }
                if (fences.Guides.Count == 0)
                {
                    reason = "목책 두 개 사이에만 놓을 수 있어요 (목책을 3m 안에 두 개 이상 세우세요)";
                    return false;
                }
                if (!fences.PickGuide(point, out guide, out _))
                {
                    reason = "목책 두 개 사이를 가리켜 주세요";
                    return false;
                }
                if (!guide.A.IsComplete || !guide.B.IsComplete)
                {
                    reason = "양쪽 목책을 먼저 완성하세요";
                    return false;
                }
                reason = null;
                return true;
            }
        }

        private void UpdateActiveWork()
        {
            // 이동 키를 누르면 제작처럼 그만두고 움직인다(짓던 만큼은 남음, 철거는 원래대로).
            if (PlayerFocus.CancelWorkRequested)
            {
                Cancel();
                return;
            }
            if (!InWorkRange(_activeSite))
            {
                StopWork();
                ShowMessage("현장에서 멀어져 작업을 멈췄어요");
                return;
            }
            if (_worker.Tired)
            {
                StopWork();
                ShowMessage(TiredMessage);
                return;
            }
            if (_activeIsDemolition)
            {
                ShowDemolishPreview(_activeSite);
                if (_activeSite.AdvanceDemolition(Time.deltaTime)) FinishDemolition();
                return;
            }

            var site = _activeSite;
            if (!site.StagePaid)
            {
                var stage = site.CurrentStage;
                if (!site.TryPayStage(_resources, _missing))
                {
                    StopWork();
                    ShowMessage(stage.Name + ": " + ResourceTypeNames.Format(_missing) + " 부족  ·  재료를 모아 와서 [E]", 4f);
                    return;
                }
                ShowMessage(StageLabel(site) + " 시작  ·  " + ResourceTypeNames.Format(stage.Costs) + " 사용", 2f);
            }
            string finishedStage = site.CurrentStage.Name;
            if (!site.Advance(Time.deltaTime)) return;
            if (site.IsComplete)
            {
                StopWork();
                ShowMessage(site.Blueprint.DisplayName + " 건설 완료");
            }
            else
            {
                // 단계마다 끊어서, 다음 단계는 E로 다시 시작합니다.
                StopWork();
                ShowMessage(finishedStage + " 완료  ·  [E] 다음 단계: " + site.CurrentStage.Name
                    + " (" + ResourceTypeNames.Format(site.CurrentStage.Costs) + ")", 3f);
            }
        }

        private const string TiredMessage = "지쳤어요. 잠깐 쉬었다가 하세요";

        public bool BeginWork(ConstructionSite site)
        {
            if (site == null || site.IsComplete || !InWorkRange(site)) return false;
            if (_worker.IsBusy)
            {
                ShowMessage("다른 작업을 마친 뒤 건설하세요");
                return false;
            }
            if (_worker.Tired)
            {
                ShowMessage(TiredMessage);
                return false;
            }
            StopWork();
            ClearPreview();
            _activeSite = site;
            _activeIsDemolition = false;
            site.SetWorking(true);
            _worker.BeginConstruction(site.transform.position);
            return true;
        }

        // 건설 모드를 끄면 고르던 설계도와 철거 모드도 끝낸다(짓던 현장은 그대로).
        public void SetBuildMode(bool on)
        {
            if (_buildMode == on) return;
            _buildMode = on;
            if (on) ShowMessage("건설 모드 · 숫자키나 아래 칸 클릭으로 고르세요 ([B] 닫기)");
            else
            {
                ClearPreview();
                SetDemolishMode(false);
            }
        }

        public void Cancel()
        {
            if (_activeSite != null)
            {
                bool demolition = _activeIsDemolition;
                StopWork();
                ShowMessage(demolition ? "철거를 취소했어요" : "건설 중단 · 가까이에서 [E]를 누르면 이어서 진행해요");
                return;
            }
            if (_demolishMode)
            {
                SetDemolishMode(false);
                ShowMessage("철거 모드 해제");
                return;
            }
            ClearPreview();
        }

        private void StopWork()
        {
            if (_activeSite == null) return;
            if (_activeIsDemolition)
            {
                _activeSite.CancelDemolition();
                _fences?.HidePreview();
            }
            else _activeSite.SetWorking(false);
            _activeSite = null;
            _activeIsDemolition = false;
            _worker?.StopConstruction();
        }

        // ---------------- 선택·배치 ----------------

        public void SelectBlueprint(int index)
        {
            if (index < 0 || index >= _blueprints.Length) return;
            StopWork();
            ClearPreview();
            SetDemolishMode(false);
            _selection = index;
            _yaw = 0f;
            _valid = false;
            if (_blueprints[index].IsPlank) return;
            _ghost = Instantiate(_blueprints[index].CompletedPrefab);
            _ghost.name = "PlacementPreview";
            ConstructionSite.SetGhost(_ghost, _validPreviewMaterial);
            _ghostRenderers = _ghost.GetComponentsInChildren<Renderer>(true);
            _validMaterials = new Material[_ghostRenderers.Length][];
            _invalidMaterials = new Material[_ghostRenderers.Length][];
            for (int i = 0; i < _ghostRenderers.Length; i++)
            {
                _validMaterials[i] = _ghostRenderers[i].sharedMaterials;
                _invalidMaterials[i] = new Material[_validMaterials[i].Length];
                for (int j = 0; j < _invalidMaterials[i].Length; j++) _invalidMaterials[i][j] = _invalidPreviewMaterial;
            }
            _previousValid = true;
            _ghost.SetActive(false);
        }

        private void UpdatePreview(Vector2 pointer)
        {
            _valid = false;
            _placementReason = "땅 위에 마우스를 올리세요";
            var blueprint = _blueprints[_selection];
            if (blueprint.Piece != ConstructionPiece.Legacy)
            {
                UpdateModularPreview(blueprint, _camera.ScreenPointToRay(pointer));
                return;
            }
            if (!ConstructionPlacement.TryGround(_camera.ScreenPointToRay(pointer), 300f, out var hit))
            {
                _ghost.SetActive(false);
                _fences?.HidePreview();
                return;
            }
            _ghost.SetActive(true);
            _ghost.transform.SetPositionAndRotation(hit.point, Quaternion.Euler(0, _yaw, 0));
            Vector3 delta = hit.point - _worker.WorkerTransform.position;
            if (new Vector2(delta.x, delta.z).magnitude > _placementRange)
                _placementReason = "설치할 위치에 더 가까이 이동하세요";
            else
                _valid = ConstructionPlacement.CanPlace(blueprint, hit.point, _ghost.transform.rotation, out _placementReason);

            // 목책은 세웠을 때 생길 판자 가이드(초록)와 없어질 가이드(빨강)를 함께 보여 줍니다.
            if (blueprint.IsFencePost && _valid) _fences?.ShowPlacementPreview(hit.point, _validPreviewMaterial, _invalidPreviewMaterial);
            else _fences?.HidePreview();

            if (_valid == _previousValid) return;
            for (int i = 0; i < _ghostRenderers.Length; i++) _ghostRenderers[i].sharedMaterials = _valid ? _validMaterials[i] : _invalidMaterials[i];
            _previousValid = _valid;
        }

        private void UpdateModularPreview(ConstructionBlueprint blueprint, Ray ray)
        {
            _previewSupport = null;
            _foundationSkirt = 0f;
            bool foundation = blueprint.Piece == ConstructionPiece.Foundation;
            if (!Physics.Raycast(ray, out var hit, 300f, IgnoreRaycastMask, QueryTriggerInteraction.Ignore))
            {
                _ghost.SetActive(false);
                return;
            }
            var pose = new Pose(hit.point, Quaternion.Euler(0, _yaw, 0));
            bool snapped = ConstructionSnap.TryFind(blueprint.Piece, blueprint.Height, hit.point, _yaw, out var snap, out var support);
            var aimedSite = hit.collider.GetComponentInParent<ConstructionSite>();
            if (blueprint.Piece == ConstructionPiece.Floor &&
                ConstructionSnap.TryStairLanding(aimedSite, hit.point, blueprint.Height, out var landing))
            {
                snapped = true;
                snap = landing;
                support = aimedSite;
            }
            if (snapped) { pose = snap; if (!foundation) _previewSupport = support; }
            _placementReason = "완성한 부품의 연결점을 조준하세요";
            if (Vector3.Distance(pose.position, _worker.WorkerTransform.position) > _placementRange)
                _placementReason = "설치할 위치에 더 가까이 이동하세요";
            else if (snapped || foundation && BuildSurface.Is(hit.collider))
            {
                if (!foundation || ConstructionPlacement.TryFoundation(ref pose, snapped, out _foundationSkirt, out _placementReason))
                    _valid = ConstructionPlacement.CanPlace(blueprint, pose.position, pose.rotation, out _placementReason, false, _foundationSkirt);
            }
            _ghost.SetActive(true);
            _ghost.transform.SetPositionAndRotation(pose.position, pose.rotation);
            if (_valid == _previousValid) return;
            for (int i = 0; i < _ghostRenderers.Length; i++)
                _ghostRenderers[i].sharedMaterials = _valid ? _validMaterials[i] : _invalidMaterials[i];
            _previousValid = _valid;
        }

        private void PlaceSelected()
        {
            var blueprint = _blueprints[_selection];
            Vector3 position = _ghost.transform.position;
            Quaternion rotation = _ghost.transform.rotation;
            var support = blueprint.Piece == ConstructionPiece.Legacy ? null : _previewSupport;
            ClearPreview();
            var site = new GameObject(blueprint.DisplayName).AddComponent<ConstructionSite>();
            site.transform.SetPositionAndRotation(position, rotation);
            site.Initialize(blueprint, _unfinishedMaterial, _revealShader, _fences,
                foundationSkirt: blueprint.Piece == ConstructionPiece.Foundation ? _foundationSkirt : 0f);
            site.Support = support;
            Physics.SyncTransforms();
            AfterPlaced(site);
        }

        // 판자: 목책 사이 가이드 중 마우스에 가까운 곳을 골라 착공합니다.
        private void UpdatePlankPlacement(Mouse mouse)
        {
            _valid = false;
            _placementReason = "판자를 놓을 목책 사이(가이드)에 마우스를 올리세요";
            int index = -1;
            if (_fences == null)
            {
                _placementReason = "울타리 연결 설정이 없어요";
                return;
            }
            if (!IsOverHud(mouse) && ConstructionPlacement.TryGround(_camera.ScreenPointToRay(Pointer(mouse)), 300f, out var hit)
                && _fences.PickGuide(hit.point, out _guide, out index))
            {
                Vector3 middle = (_guide.PositionA + _guide.PositionB) * .5f - _worker.WorkerTransform.position;
                if (!_guide.A.IsComplete || !_guide.B.IsComplete) _placementReason = "양쪽 목책을 먼저 완성하세요";
                else if (new Vector2(middle.x, middle.z).magnitude > _placementRange) _placementReason = "판자를 놓을 곳에 더 가까이 이동하세요";
                else _valid = true;
            }
            else if (_fences.Guides.Count == 0)
            {
                _placementReason = "판자를 놓을 목책 쌍이 없습니다  ·  목책을 3m 안에 두 개 이상 세우세요";
            }
            _fences.ShowPlankGuides(index, _unfinishedMaterial, _valid ? _validPreviewMaterial : _invalidPreviewMaterial);
            if (!mouse.leftButton.wasPressedThisFrame || IsOverHud(mouse)) return;
            if (!_valid)
            {
                ShowMessage(_placementReason);
                return;
            }
            PlacePlank(_guide);
        }

        private void PlacePlank(FenceConnections.Guide guide)
        {
            var blueprint = _blueprints[_selection];
            FenceConnections.SpanPose(guide.A.transform.position, guide.B.transform.position, out var position, out var rotation, out float length);
            ClearPreview();
            var site = new GameObject(blueprint.DisplayName).AddComponent<ConstructionSite>();
            site.transform.SetPositionAndRotation(position, rotation);
            site.Initialize(blueprint, _unfinishedMaterial, _revealShader, _fences, length);
            site.PlankA = guide.A;
            site.PlankB = guide.B;
            _fences.RegisterPlank(site, guide.A, guide.B);
            Physics.SyncTransforms();
            AfterPlaced(site);
        }

        // ---------------- 멀티(LocalMulti): 다른 PC에서 생긴 현장 ----------------

        /// <summary>
        /// 다른 PC가 착공한 현장을 이 PC에도 같은 모습으로 만든다(미리보기·자동 작업 시작 없이).
        /// 판자는 plankA·plankB 두 목책 사이에 걸고, 기초 받침 깊이와 판자 길이는 보낸 PC 값을 그대로 쓴다.
        /// </summary>
        public ConstructionSite PlaceRemote(int blueprintIndex, Vector3 position, Quaternion rotation, float spanLength, float foundationSkirt,
            ConstructionSite support, ConstructionSite plankA, ConstructionSite plankB)
        {
            if (_blueprints == null || blueprintIndex < 0 || blueprintIndex >= _blueprints.Length) return null;
            var blueprint = _blueprints[blueprintIndex];
            if (CampFacilityKind(blueprint) == FacilityKind.None) return null;
            var site = new GameObject(blueprint.DisplayName).AddComponent<ConstructionSite>();
            site.transform.SetPositionAndRotation(position, rotation);
            site.Initialize(blueprint, _unfinishedMaterial, _revealShader, _fences, spanLength, foundationSkirt);
            site.Support = support;
            if (blueprint.IsPlank && plankA != null && plankB != null && _fences != null)
            {
                site.PlankA = plankA;
                site.PlankB = plankB;
                _fences.RegisterPlank(site, plankA, plankB);
            }
            Physics.SyncTransforms();
            return site;
        }

        /// <summary>다른 PC가 철거한 현장을 이 PC에서도 없앤다. 내가 그 현장에서 일하던 중이면 먼저 멈춘다. 재료는 돌려주지 않는다.</summary>
        public void RemoveRemote(ConstructionSite site)
        {
            if (site == null) return;
            if (_activeSite == site) StopWork();
            if (_demolishTarget == site) SetDemolishTarget(null);
            Remove(site);
        }

        private void AfterPlaced(ConstructionSite site)
        {
            if (site.Blueprint.Piece != ConstructionPiece.Legacy)
            {
                ShowMessage("설계도를 놓았어요. 가까이 가서 [F]로 망치질하세요", 5f);
                return;
            }
            if (InWorkRange(site)) BeginWork(site);
            else ShowMessage("착공 자리를 표시했어요. 가까이 가서 [E]로 건설하세요", 5f);
        }

        // ---------------- 철거 ----------------

        public void ToggleDemolishMode()
        {
            bool enable = !_demolishMode;
            StopWork();
            ClearPreview();
            SetDemolishMode(enable);
        }

        private void SetDemolishMode(bool enabled)
        {
            _demolishMode = enabled;
            if (!enabled)
            {
                SetDemolishTarget(null);
                SetOtherTarget(null);
            }
        }

        private void UpdateDemolition(Mouse mouse)
        {
            bool overHud = IsOverHud(mouse);
            SetDemolishTarget(overHud ? null : FindDemolishTarget(Pointer(mouse)));
            SetOtherTarget(overHud || _demolishTarget != null ? null : FindOtherTarget(Pointer(mouse)));
            // 다른 목책이 완성돼 연결이 바뀌어도 미리보기가 따라오도록 매 프레임 갱신합니다(변화 없으면 재계산 안 함).
            ShowDemolishPreview(_demolishTarget);
            if (!mouse.leftButton.wasPressedThisFrame || overHud) return;
            if (_demolishTarget == null && _otherTarget != null)
            {
                DemolishOther();
                return;
            }
            var target = _demolishTarget;
            if (target == null)
            {
                ShowMessage("철거할 구조물에 마우스를 올리세요");
                return;
            }
            if (target.HasDependents)
            {
                ShowMessage("연결된 부품을 먼저 철거하세요");
                return;
            }
            if (!target.IsComplete)
            {
                // 미완성 현장은 해체할 것이 없으므로 바로 치우고 낸 재료를 모두 돌려줍니다.
                SetDemolishTarget(null);
                ShowMessage(target.Blueprint.DisplayName + " 건설 현장 철거" + RemoveWithRefund(target));
                return;
            }
            if (!InWorkRange(target))
            {
                ShowMessage("가까이 가서 철거하세요");
                return;
            }
            if (_worker.IsBusy)
            {
                ShowMessage("다른 작업을 마친 뒤 철거하세요");
                return;
            }
            if (_worker.Tired)
            {
                ShowMessage(TiredMessage);
                return;
            }
            SetDemolishTarget(null);
            if (!target.BeginDemolition()) return;
            _activeSite = target;
            _activeIsDemolition = true;
            _worker.BeginConstruction(target.transform.position);
        }

        private void FinishDemolition()
        {
            var site = _activeSite;
            _activeSite = null;
            _activeIsDemolition = false;
            _fences?.HidePreview();
            _worker.StopConstruction();
            ShowMessage(site.Blueprint.DisplayName + " 철거 완료" + RemoveWithRefund(site));
        }

        // 구조물(목책이면 붙은 판자까지)을 없애고 재료를 돌려준 뒤, 돌려받은 내용을 문구로 돌려줍니다.
        private string RemoveWithRefund(ConstructionSite site)
        {
            var costs = RemoveAndCollect(site, out int planks);
            foreach (var cost in costs) _resources.Add(cost.Type, cost.Amount);
            return (planks > 0 ? "  ·  판자 " + planks + "개 함께 철거" : string.Empty) + RefundText(costs);
        }

        /// <summary>
        /// 방장 PC: 참가자가 회수를 요청한 구조물을 이 섬에서 없애고, 그 사람이 돌려받을 재료를 refund에 담는다(방장 가방에는 넣지 않음).
        /// 판정(거리·위 부품)은 부른 쪽(HostAuthority)이 했다. 없어진 것은 LocalBuildSync가 모두에게 알린다.
        /// </summary>
        public void RemoveForPeer(ConstructionSite site, List<ResourceCost> refund)
        {
            if (site == null) return;
            refund.AddRange(RemoveAndCollect(site, out _));
        }

        // 구조물(목책이면 붙은 판자까지)을 없애고 돌려줄 재료를 모은다.
        private List<ResourceCost> RemoveAndCollect(ConstructionSite site, out int planks)
        {
            var refund = new Dictionary<ResourceType, int>();
            _attachedPlanks.Clear();
            if (site.Blueprint.IsFencePost) _fences?.CollectPlanks(site, _attachedPlanks);
            foreach (var plank in _attachedPlanks) AddRefund(plank, refund);
            AddRefund(site, refund);
            foreach (var plank in _attachedPlanks) Remove(plank);
            Remove(site);
            planks = _attachedPlanks.Count;

            var costs = new List<ResourceCost>();
            foreach (var pair in refund) costs.Add(new ResourceCost(pair.Key, pair.Value));
            costs.Sort((a, b) => a.Type.CompareTo(b.Type));
            return costs;
        }

        private static string RefundText(IReadOnlyList<ResourceCost> costs) =>
            costs.Count > 0 ? "  ·  돌려받음: " + ResourceTypeNames.Format(costs) : string.Empty;

        private static void AddRefund(ConstructionSite site, Dictionary<ResourceType, int> refund)
        {
            foreach (var cost in site.DemolitionRefund())
                refund[cost.Type] = (refund.TryGetValue(cost.Type, out int v) ? v : 0) + cost.Amount;
        }

        private static void Remove(ConstructionSite site)
        {
            if (site == null) return;
            site.gameObject.SetActive(false);
            Destroy(site.gameObject);
        }

        private ConstructionSite FindDemolishTarget(Vector2 pointer)
        {
            ConstructionSite site = null;
            float nearest = float.PositiveInfinity;
            foreach (var hit in Physics.RaycastAll(_camera.ScreenPointToRay(pointer), 300f, IgnoreRaycastMask, QueryTriggerInteraction.Collide))
            {
                if (hit.distance >= nearest) continue;
                var candidate = hit.collider.GetComponentInParent<ConstructionSite>();
                if (hit.collider.isTrigger && (candidate == null || !candidate.IsReservation(hit.collider))) continue;
                nearest = hit.distance;
                site = candidate;
            }
            if (site == null || site.IsDemolishing) return null;
            Vector3 delta = site.transform.position - _worker.WorkerTransform.position;
            return new Vector2(delta.x, delta.z).magnitude <= _placementRange ? site : null;
        }

        // 작업대처럼 다른 기능이 만든 시설: 단계·해체 시간 없이 바로 치우고 시설이 정한 재료를 돌려받습니다.
        private void DemolishOther()
        {
            var other = (IDemolishable)_otherTarget;
            if (!InWorkRange(other))
            {
                ShowMessage("가까이 가서 철거하세요");
                return;
            }
            if (other is PlacedBoard board && board.HasPosts)
            {
                ShowMessage("위에 세운 목책을 먼저 치우세요");
                return;
            }
            SetOtherTarget(null);
            var refund = other.Demolish();
            foreach (var cost in refund) _resources.Add(cost.Type, cost.Amount);
            ShowMessage(other.DisplayName + " 철거 완료" + (refund.Count > 0 ? "  ·  돌려받음: " + ResourceTypeNames.Format(refund) : string.Empty));
        }

        private MonoBehaviour FindOtherTarget(Vector2 pointer)
        {
            if (!Physics.Raycast(_camera.ScreenPointToRay(pointer), out var hit, 300f, IgnoreRaycastMask, QueryTriggerInteraction.Ignore))
                return null;
            var other = hit.collider.GetComponentInParent<IDemolishable>();
            if (other == null || hit.collider.GetComponentInParent<ConstructionSite>() != null) return null;
            Vector3 delta = other.Position - _worker.WorkerTransform.position;
            return new Vector2(delta.x, delta.z).magnitude <= _placementRange ? other as MonoBehaviour : null;
        }

        private void SetOtherTarget(MonoBehaviour target)
        {
            if (_otherTarget == target) return;
            // 철거·회수 대상은 칠하지 않고 빨간 아웃라인으로 보인다(12-23 사용자).
            _otherTarget = target;
            UpdateDemolishOutline();
        }

        private void SetDemolishTarget(ConstructionSite site)
        {
            if (_demolishTarget == site) return;
            // 빨간 아웃라인(SetOtherTarget과 같은 규칙).
            _demolishTarget = site;
            UpdateDemolishOutline();
            ShowDemolishPreview(site);
        }

        private readonly OutlineMarker _demolishOutline = new OutlineMarker();

        private void UpdateDemolishOutline()
        {
            var target = _demolishTarget != null ? _demolishTarget.gameObject : _otherTarget != null ? _otherTarget.gameObject : null;
            _demolishOutline.Set(target);
            if (target != null) _demolishOutline.Tint(RemoveLine);
        }

        // 목책·판자를 허물면 같이 사라질 판자·가이드는 빨강, 새로 생길 가이드는 초록으로 보여 줍니다.
        private void ShowDemolishPreview(ConstructionSite site)
        {
            if (_fences == null) return;
            if (site == null || !(site.Blueprint.IsFencePost || site.Blueprint.IsPlank)) _fences.HidePreview();
            else _fences.ShowDemolishPreview(site, _validPreviewMaterial, _invalidPreviewMaterial);
        }

        // ---------------- 공통 ----------------

        private static Vector2 Pointer(Mouse mouse) => Cursor.lockState == CursorLockMode.Locked
            ? new Vector2(Screen.width * .5f, Screen.height * .5f) : mouse.position.ReadValue();

        // 가방 창이 열려 있으면 그 창을 누르는 것이므로 건설 클릭으로 치지 않습니다.
        private bool IsOverHud(Mouse mouse) => PlayerFocus.CursorNeeded
            || (Cursor.lockState != CursorLockMode.Locked && _hud != null && _hud.IsOverHotbar(Pointer(mouse)));

        private bool InWorkRange(ConstructionSite site) => site.DistanceToWorker(_worker.WorkerTransform.position) <= _workRange
            && Mathf.Abs(site.transform.position.y - _worker.WorkerTransform.position.y)
                < (site.Blueprint.Piece == ConstructionPiece.Floor || site.Blueprint.Piece == ConstructionPiece.Roof ? 3.25f : 1.5f);

        // 통나무 묶음·문(12-10)은 가운데가 발보다 1.5m 넘게 높아도(세운 벽) 닿는다. 높이는 묶음의 DistanceTo가 위아래 끝으로 따로 본다.
        // 높이 쌓은 것은 물러서서 올려다봐야 조준되므로 놓는 거리만큼 떨어져도 회수할 수 있다(12-23).
        private bool InWorkRange(IDemolishable other) => other.DistanceTo(_worker.WorkerTransform.position) <= (other is PlacedBoard ? BoardReach : _workRange)
            && (other is PlacedBoard || Mathf.Abs(other.Position.y - _worker.WorkerTransform.position.y) < 1.5f);

        private ConstructionSite FindNearbySite()
        {
            ConstructionSite closest = null;
            float distance = _workRange;
            foreach (var site in ConstructionSite.All)
            {
                if (site == null || !site.isActiveAndEnabled || site.IsComplete || site.IsWorking || !InWorkRange(site)) continue;
                float current = site.DistanceToWorker(_worker.WorkerTransform.position);
                if (current > distance || !InteractFacing.Faces(_worker.WorkerTransform.position, site.transform.position, current)) continue;
                closest = site;
                distance = current;
            }
            return closest;
        }

        private void ClearPreview()
        {
            if (_ghost != null)
            {
                _ghost.SetActive(false);
                Destroy(_ghost);
            }
            _ghost = null;
            _selection = -1;
            _valid = false;
            _fences?.HidePreview();
        }

        // 12-21: 건설 알림도 생존·채집 알림과 같은 자리·모양(Shared GameNotice). 아래 안내 줄은 조작 안내만.
        private void ShowMessage(string message, float seconds = 3f) => ProjectCE.Shared.UI.GameNotice.Post(message, seconds);

        private void OnDisable()
        {
            StopWork();
            _doorOutline.Clear();
            _reclaimOutline.Clear();
            _demolishOutline.Clear();
            ClearPreview();
            SetDemolishMode(false);
            _buildMode = false;
            PlayerFocus.LeftClickTaken = false;
            PlayerFocus.BuildMenuOpen = false;
        }
    }
}

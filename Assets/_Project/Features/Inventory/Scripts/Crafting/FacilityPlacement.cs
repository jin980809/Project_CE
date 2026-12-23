using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 시설 놓기(작업대·모닥불·보관 상자·침대·목책·판자). 12-18 사용자(마인크래프트처럼): 퀵슬롯에 설치물을 들면 조준점(쿼터뷰는 커서) 자리에
    /// 흰 아웃라인 미리보기가 따라다니고, 움직임·시점은 막지 않습니다.
    /// - 놓을 수 있는 곳에서만 아웃라인이 보이고, 안 되는 곳이면 까닭을 화면 아래에 보여 줍니다(멀다, 경사, 겹침 등).
    /// - 통나무 묶음·문(IFacilitySlots, 12-23)은 근처 부품에 알아서 붙고, 못 놓을 때도 빨간 윤곽으로 자리를 보여 준다.
    ///   Ctrl(잠수 키)을 누르는 동안은 가리킨 곳에 세밀하게 맞춘다.
    /// - 좌클릭: 놓을 수 있으면 바로 설치(설치 시간 없음), 아니면 든 것의 평소 좌클릭. R: 90° 돌리기. 다른 칸을 들면 미리보기가 사라집니다.
    /// - 모닥불(불 피우기, IFacilityInstallWork)만 예전처럼 시간이 듭니다: 그 자리에 옅은 윤곽이 남고, 그 안이 진짜 모델 색으로 바닥부터 차오르며 위에 진행 막대가 뜹니다.
    ///   그동안 움직이지 못하고, 이동 키를 누르거나 쓰러지면 그만두고 아이템을 돌려받습니다(제작 취소와 같은 규칙).
    ///   다 지으면 그때 진짜 시설을 짓습니다(멀티에서도 이때 다른 PC에 나타남).
    /// 시설을 짓는 쪽은 Core의 Facilities에 등록된 IFacilityBuilder라서 이 화면은 시설 기능을 모릅니다.
    /// </summary>
    public class FacilityPlacement : MonoBehaviour, IFacilityInstaller
    {

        // 사람에서 이 거리(m) 안에만 놓는다. 제작하는 동안 움직이지 않으므로 손 닿는 곳이어야 한다.
        [SerializeField, Min(1f)] private float _reach = 3f;
        [Header("설치 시간(초). 목책·판자는 건설 설계도 시간을 씁니다")]
        [SerializeField, Min(.1f)] private float _workbenchSeconds = 4f;
        [SerializeField, Min(.1f)] private float _storageChestSeconds = 3f;
        [SerializeField, Min(.1f)] private float _campfireSeconds = 2f;
        [SerializeField, Min(.1f)] private float _defaultSeconds = 3f;
        private static readonly Color Valid = new Color(.35f, 1f, .45f, .45f);
        private static readonly Color Invalid = new Color(1f, .3f, .25f, .45f);
        private ICraftWorker _worker;
        private IResourceStore _store;
        private Camera _camera;
        private IFacilityBuilder _builder;
        private FacilityKind _kind;
        private string _label;
        private ResourceType _item;
        private GameObject _ghost;
        private float _turn;
        private bool _valid;
        private string _reason;
        private Vector3 _spot;
        private Quaternion _rotation;
        private int _startFrame;
        private GUIStyle _style;
        // 12-18 사용자: 미리보기는 반투명 초록·빨강 대신 흰 아웃라인만 그린다(놓을 수 있는 곳에서만 보임).
        private readonly OutlineMarker _outline = new OutlineMarker();
        private Renderer[] _ghostRenderers;
        private bool _outlined;
        // 자리를 시설이 찾아 주는 것(통나무 묶음·문)과 한 번에 놓을 개수, 미리보기에 그려 둔 개수.
        private static readonly Color BlockedLine = new Color(1f, .22f, .16f, .95f);
        private IFacilitySlots _slots;
        private int _count, _ghostCount;
        // 작업대·상자처럼 바닥에 두는 가구의 자리 찾기와 반 크기(가로, 앞뒤).
        private readonly FurnitureSpot _furniture = new FurnitureSpot();
        private Vector2 _half;

        // ---- 설치 중
        private IFacilityBuilder _installBuilder;
        private ResourceType _installItem;
        private string _installLabel;
        private Vector3 _installSpot;
        private Quaternion _installRotation;
        private float _installSeconds;
        private float _installElapsed;
        private float _installTop;
        private FacilityKind _installKind;
        // 윤곽 + 차오르는 부분(다른 사람 화면도 같은 모습을 FacilityInstallView로 그림).
        private FacilityInstallView _view;

        public bool Active => _builder != null;
        public bool Installing => _installBuilder != null;
        public float InstallProgress => Installing ? Mathf.Clamp01(_installElapsed / _installSeconds) : 0f;
        // 로컬 멀티: 다른 사람 화면에 설치 중 모습을 보이려고 NetworkSurvivor가 읽는다.
        public FacilityKind InstallKind => Installing ? _installKind : FacilityKind.None;
        public Vector3 InstallSpot => _installSpot;
        public Quaternion InstallRotation => _installRotation;
        public float InstallSeconds => _installSeconds;

        private void Awake()
        {
            _worker = GetComponent<ICraftWorker>();
            _store = GetComponent<IResourceStore>();
        }

        public bool BeginItem(ResourceType item)
        {
            var kind = Facilities.KindFor(item);
            if (Installing || _store == null || _store.Get(item) <= 0 || kind == FacilityKind.None ||
                !Facilities.TryGet(kind, out var builder) || _worker?.IsDown == true || _worker?.IsBusy == true)
                return false;
            // 정해진 자리에서만 놓는 시설(사다리)은 커서로 고르지 않는다.
            if (builder is IFacilityFixedSpot fixedSpot)
            {
                ShowMessage(fixedSpot.Guide);
                return false;
            }

            Cancel();
            _builder = builder;
            _kind = kind;
            _item = item;
            _label = ResourceTypeNames.Korean(item);
            _turn = 0;
            _valid = false;
            _startFrame = Time.frameCount;
            _slots = builder as IFacilitySlots;
            _slots?.Begin();
            _count = _ghostCount = 0;
            _ghost = builder.BuildGhost();
            _half = HalfOf(_ghost);
            _furniture.Clear();
            OutlineGhost();
            _ghost.SetActive(false);
            PlayerFocus.Placing = true;
            return true;
        }

        // 정해진 자리에 바로 설치를 시작한다(사다리를 들고 벽 앞에서 좌클릭, IFacilityInstaller).
        public bool InstallAt(ResourceType item, Vector3 spot, Quaternion rotation)
        {
            var kind = Facilities.KindFor(item);
            if (Installing || _store == null || _store.Get(item) <= 0 || kind == FacilityKind.None ||
                !Facilities.TryGet(kind, out var builder) || _worker?.IsDown == true || _worker?.IsBusy == true)
                return false;
            Cancel();
            if (!builder.CheckSpot(spot, rotation, transform, out var floor, out var reason))
            {
                ShowMessage(reason);
                return false;
            }
            _builder = builder;
            _kind = kind;
            _item = item;
            _label = ResourceTypeNames.Korean(item);
            _spot = floor;
            _rotation = rotation;
            // 미리보기는 자리 검사가 잰 길이·기울기로 만들어지므로 검사 뒤에 만든다.
            _ghost = builder.BuildGhost();
            OutlineGhost();
            _ghost.transform.SetPositionAndRotation(_spot, _rotation);
            builder.SetGhostColor(_ghost, Valid);
            bool placed = ConfirmPlacement();
            // 시간이 드는 설치면 미리보기가 윤곽으로 넘어가 _builder가 이미 비었다.
            Cancel();
            return placed;
        }

        public void Cancel()
        {
            if (_builder == null) return;
            _builder = null;
            _slots = null;
            PlayerFocus.Placing = false;
            ClearGhost();
        }

        private void Update()
        {
            if (Installing)
            {
                UpdateInstall();
                return;
            }
            if (_builder == null) return;
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            // 12-18 사용자(마인크래프트처럼): 퀵슬롯에 설치물을 든 동안 늘 미리보기가 뜨고(Quickbar가 시작·끝냄), 움직임·시점은 막지 않는다.
            // 우클릭·Esc로 끄지 않고, 다른 칸을 들면 사라진다.
            if (keyboard == null || mouse == null || PlayerFocus.CursorNeeded || _worker?.IsDown == true ||
                _worker?.IsBusy == true || _store.Get(_item) <= 0)
            {
                Cancel();
                return;
            }
            if (_slots != null)
            {
                UpdateSlots(mouse);
                return;
            }
            if (GameKeys.Pressed(GameAction.Rotate)) _turn = Mathf.Repeat(_turn + 90, 360);
            // T: 놓는 모양 바꾸기(판자 눕히기 ↔ 세우기). 모양을 고를 수 있는 시설만.
            if (GameKeys.Pressed(GameAction.Flip) && _builder is IFacilityPose shaped) shaped.Toggle();
            // 커서가 잠겨 있으면(3인칭) 화면 가운데 조준점, 아니면(쿼터뷰) 커서 자리.
            UpdateSpot(Pointer(mouse));
            // 놓을 수 없는 곳의 좌클릭은 여기서 쓰지 않는다(든 것의 평소 좌클릭으로 넘어감).
            if (Time.frameCount == _startFrame || !mouse.leftButton.wasPressedThisFrame || !_valid) return;

            ConfirmPlacement();
        }

        private static Vector2 Pointer(Mouse mouse) =>
            Cursor.lockState == CursorLockMode.Locked ? new Vector2(Screen.width * .5f, Screen.height * .5f) : mouse.position.ReadValue();

        // 통나무 묶음·문: 자리는 시설이 찾아 주고, 좌클릭 한 번에 한 번 놓는다.
        private void UpdateSlots(Mouse mouse)
        {
            if (GameKeys.Pressed(GameAction.Rotate)) _slots.Turn();
            if (GameKeys.Pressed(GameAction.Flip))
                _slots.Toggle();
            if (_camera == null) _camera = Camera.main;
            if (_camera == null)
            {
                _valid = false;
                _ghost.SetActive(false);
                return;
            }
            var aim = new FacilityAim
            {
                Ray = _camera.ScreenPointToRay(Pointer(mouse)),
                Person = transform,
                Reach = _reach + 1.5f,
                Centered = Cursor.lockState == CursorLockMode.Locked,
                Fine = GameKeys.Held(GameAction.Dive),
                Have = _store.Get(_item),
            };
            aim.HasHit = Physics.Raycast(aim.Ray, out aim.Hit, 300, SurfaceMask, QueryTriggerInteraction.Ignore);

            _valid = _slots.FindSlot(aim, out var pose, out _count, out _reason);
            if (_count > 0 && _count != _ghostCount) RebuildSlotGhost();
            _ghost.SetActive(_count > 0);
            _ghost.transform.SetPositionAndRotation(pose.position, pose.rotation);
            _outline.Tint(_valid ? (Color?)null : BlockedLine);
            _outline.Follow();
            if (!_outlined) _builder.SetGhostColor(_ghost, _valid ? Valid : Invalid);
            if (Time.frameCount == _startFrame || !mouse.leftButton.wasPressedThisFrame || !_valid) return;
            PlaceSlot(pose);
        }

        private void PlaceSlot(Pose pose)
        {
            if (!_store.TrySpend(new[] { new ResourceCost(_item, _count) }, null)) return;
            _slots.BuildSlot(pose, _count);
        }

        // 한 번에 놓는 단 수가 바뀌면 그만큼 다시 그린다.
        private void RebuildSlotGhost()
        {
            ClearGhost();
            _ghost = _builder.BuildGhost();
            _ghostCount = _count;
            OutlineGhost();
        }

        /// <summary>지금 미리보기 중인 아이템(Active일 때만 뜻이 있음).</summary>
        public ResourceType Item => _item;

        /// <summary>지금 조준한 자리에 놓을 수 있는지(좌클릭을 설치가 가져가는지).</summary>
        public bool CanPlaceHere => Active && _valid;

        // 아이템을 빼고 바로 짓는다(12-18 사용자: 설치 시간 없이). 모닥불처럼 설치하는 동안 할 일이 있는 시설만 예전처럼 시간을 들인다.
        private bool ConfirmPlacement()
        {
            if (!_store.TrySpend(new[] { new ResourceCost(_item, 1) }, null)) return false;
            if (_builder is IFacilityInstallWork)
            {
                BeginInstall();
                return true;
            }
            _builder.Build(_spot, _rotation);
            ShowMessage(_label + " 설치 완료");
            return true;
        }

        private void BeginInstall()
        {
            _installBuilder = _builder;
            _installItem = _item;
            _installLabel = _label;
            _installSpot = _spot;
            _installRotation = _rotation;
            _installSeconds = SecondsFor(_builder, _kind);
            _installKind = _kind;
            _installElapsed = 0f;

            // 놓기 미리보기를 그대로 옅은 윤곽으로 남기고, 같은 모양이 바닥에서 위로 차오른다.
            RestoreGhost();
            var outline = _ghost;
            _ghost = null;
            _builder = null;
            PlayerFocus.Placing = false;
            _view = new FacilityInstallView(_installBuilder, _installSpot, _installRotation, outline);
            _installTop = TopOf(outline, _installSpot.y);

            _worker?.BeginCraft(_installSpot);
            (_installBuilder as IFacilityInstallWork)?.InstallStarted(_installSpot);
        }

        private void UpdateInstall()
        {
            if (_worker != null && _worker.IsDown)
            {
                StopInstall(_installLabel + " 설치가 끊겼어요 (아이템을 돌려받음)");
                return;
            }
            // 이동 키를 누르면 그만두고 아이템을 돌려받는다.
            if (PlayerFocus.CancelWorkRequested)
            {
                StopInstall(_installLabel + " 설치를 그만뒀어요 (아이템을 돌려받음)");
                return;
            }
            _installElapsed += Time.deltaTime;
            _view?.SetProgress(InstallProgress);
            if (_installElapsed < _installSeconds) return;
            FinishInstall();
        }

        private void FinishInstall()
        {
            var builder = _installBuilder;
            var spot = _installSpot;
            var rotation = _installRotation;
            string label = _installLabel;
            // 짓는 동안 다른 사람·물체가 그 자리에 들어왔을 수 있어 한 번 더 확인한다.
            if (!builder.CheckSpot(spot, rotation, transform, out _, out var reason))
            {
                StopInstall(label + " 설치 실패: " + reason + " (아이템을 돌려받음)");
                return;
            }
            var item = _installItem;
            EndInstall();
            builder.Build(spot, rotation);
            ShowMessage(label + " 설치 완료");
            // 격자에 맞춰 여러 장 이어 놓는 부품(판자)은 남아 있으면 바로 다음 자리를 고른다.
            if (builder is IFacilityPose && _store.Get(item) > 0) BeginItem(item);
        }

        // 설치를 그만두고 시작할 때 뺀 아이템을 돌려준다(가방이 가득 차면 발밑에).
        private void StopInstall(string message)
        {
            var item = _installItem;
            EndInstall();
            if (_store.Add(item, 1) < 1)
                GroundItem.Spawn(item, 1, transform.position + transform.forward * .4f + Vector3.up, Vector3.up * 2);
            ShowMessage(message);
        }

        private void EndInstall()
        {
            if (!Installing) return;
            (_installBuilder as IFacilityInstallWork)?.InstallEnded();
            _installBuilder = null;
            _installElapsed = 0f;
            _view?.Dispose();
            _view = null;
            if (_worker is Object worker && worker != null) _worker.EndCraft();
        }

        private float SecondsFor(IFacilityBuilder builder, FacilityKind kind)
        {
            if (builder is IFacilityBuildTime timed) return Mathf.Max(.1f, timed.BuildSeconds);
            return kind switch
            {
                FacilityKind.Workbench => _workbenchSeconds,
                FacilityKind.StorageChest => _storageChestSeconds,
                FacilityKind.Campfire => _campfireSeconds,
                _ => _defaultSeconds,
            };
        }

        private static float TopOf(GameObject root, float floor)
        {
            float top = floor + .5f;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>())
                if (renderer.enabled && renderer.sharedMaterial != null && renderer.sharedMaterial.name != "Faint")
                    top = Mathf.Max(top, renderer.bounds.max.y);
            return top;
        }

        // 12-21: 시설 알림도 생존·채집·건설 알림과 같은 자리·모양(Shared GameNotice).
        private void ShowMessage(string message) => ProjectCE.Shared.UI.GameNotice.Post(message, 3f);

        private const int SurfaceMask = 1 | (1 << WorldLayers.Ground) | (1 << WorldLayers.Obstacle);

        private void UpdateSpot(Vector2 pointer)
        {
            if (_camera == null) _camera = Camera.main;
            if (_camera != null && IsFurniture(_kind))
            {
                UpdateFurniture(_camera.ScreenPointToRay(pointer));
                return;
            }
            RaycastHit hit = default;
            Pose found = default;
            var surface = _builder as IFacilitySurface;
            if (_camera == null || !(surface != null
                    ? surface.FindSurface(_camera.ScreenPointToRay(pointer), _turn, transform, out found)
                    : Physics.Raycast(_camera.ScreenPointToRay(pointer), out hit, 300, SurfaceMask, QueryTriggerInteraction.Ignore)))
            {
                _valid = false;
                _reason = "땅을 가리켜 주세요";
                _ghost.SetActive(false);
                return;
            }
            // 기본은 시설 앞쪽이 사람을 보게 놓고, R로 돌린다.
            var toPerson = transform.position - hit.point;
            toPerson.y = 0;
            var facing = toPerson.sqrMagnitude > .01f ? Quaternion.LookRotation(toPerson) : transform.rotation;
            _rotation = facing * Quaternion.Euler(0, _turn, 0);
            // 격자에 맞추는 시설(판자)은 자리와 방향을 시설이 정한다.
            if (surface != null)
            {
                _rotation = found.rotation;
                _valid = _builder.CheckSpot(found.position, _rotation, transform, out _spot, out _reason);
            }
            else if (_builder is IFacilityPose posed)
            {
                _valid = posed.CheckPose(hit, _rotation, transform, out var pose, out _reason);
                _spot = pose.position;
                _rotation = pose.rotation;
            }
            else _valid = _builder.CheckSpot(hit.point, _rotation, transform, out _spot, out _reason);
            // 사다리처럼 자리를 찾으며 방향까지 정하는 시설은 그 방향을 쓴다(벽에 맞춰 자동으로 돎).
            if (_valid && !(_builder is IFacilityPose) && _builder is IFacilitySpotRotation spotRotation) _rotation = spotRotation.SpotRotation;
            // 격자 부품(3m 통나무 묶음)은 가운데가 멀어도 가장자리가 손에 닿으면 되므로 1.5m 더 봐주고, 집처럼 큰 것은 시설이 정한 거리.
            float reach = _builder is IFacilityReach far ? far.Reach : _builder is IFacilityPose ? _reach + 1.5f : _reach;
            if (_valid && Vector2.Distance(new Vector2(_spot.x, _spot.z), new Vector2(transform.position.x, transform.position.z)) > reach)
            {
                _valid = false;
                _reason = "너무 멀어요 (" + reach.ToString("0.#") + "m 안에 놓기)";
            }
            _ghost.SetActive(_valid || !_outlined);
            _ghost.transform.SetPositionAndRotation(_spot, _rotation);
            _outline.Follow();
            _builder.SetGhostColor(_ghost, _valid ? Valid : Invalid);
        }

        // 바닥에 두는 가구(12-23): 벽에 붙이고, 막히면 옆 빈자리로 비켜 준다(FurnitureSpot).
        private static bool IsFurniture(FacilityKind kind) =>
            kind == FacilityKind.Workbench || kind == FacilityKind.StorageChest || kind == FacilityKind.Campfire || kind == FacilityKind.Distiller
            || kind == FacilityKind.Bed;

        private void UpdateFurniture(Ray ray)
        {
            bool hasHit = Physics.Raycast(ray, out var hit, 300, SurfaceMask, QueryTriggerInteraction.Ignore);
            _valid = _furniture.Find(_builder, ray, hasHit, hit, transform, _turn, _reach, _half, out _spot, out _rotation, out _reason);
            _ghost.SetActive(_valid || !_outlined);
            _ghost.transform.SetPositionAndRotation(_spot, _rotation);
            _outline.Follow();
            _builder.SetGhostColor(_ghost, _valid ? Valid : Invalid);
        }

        // 미리보기 모양의 반 크기(막 만들어 원점에 있을 때 잰다). 모닥불의 빛 반경 원판은 뺀다.
        private static Vector2 HalfOf(GameObject ghost)
        {
            var half = new Vector2(.3f, .3f);
            foreach (var renderer in ghost.GetComponentsInChildren<Renderer>())
            {
                if (renderer.sharedMaterial != null && renderer.sharedMaterial.name == "Faint") continue;
                var bounds = renderer.bounds;
                half.x = Mathf.Max(half.x, Mathf.Abs(bounds.center.x) + bounds.extents.x);
                half.y = Mathf.Max(half.y, Mathf.Abs(bounds.center.z) + bounds.extents.z);
            }
            return half;
        }

        private void ClearGhost()
        {
            _outline.Clear();
            _outlined = false;
            if (_ghost != null) Destroy(_ghost);
            _ghost = null;
        }

        // 미리보기 모양은 숨기고 흰 아웃라인만 그린다. 아웃라인 재질이 없으면 예전처럼 반투명 모양을 보인다.
        private void OutlineGhost()
        {
            _outline.Clear();
            _outlined = false;
            if (_ghost == null || !OutlineMaterials.Ready) return;
            _ghostRenderers = _ghost.GetComponentsInChildren<Renderer>(true);
            // 밝은 모래 위에서도 보이게 검은 테를 덧댄다. 모닥불의 빛 반경 원판(재질 이름 Faint)은 가림막이 되어 모닥불 윤곽을 지우므로 뺀다.
            _outline.Set(_ghost, includeHidden: true, onBright: true, skip: r => r.sharedMaterial != null && r.sharedMaterial.name == "Faint");
            if (_outline.Target == null) return;
            foreach (var renderer in _ghostRenderers) if (renderer != null) renderer.enabled = false;
            _outlined = true;
        }

        // 시간이 드는 설치(모닥불)는 미리보기를 설치 중 윤곽으로 넘기므로 모양을 되살린다.
        private void RestoreGhost()
        {
            _outline.Clear();
            if (_outlined && _ghostRenderers != null)
                foreach (var renderer in _ghostRenderers) if (renderer != null) renderer.enabled = true;
            _outlined = false;
            _ghostRenderers = null;
        }

        private void OnGUI()
        {
            if (ProjectCE.Shared.UI.GameUi.Covered) return;
            if (Event.current.type != EventType.Repaint) return;
            if (_builder == null && !Installing) return;
            float s = Mathf.Clamp(Screen.height / 720f, .7f, 1.6f);
            if (_style == null)
                _style = new GUIStyle(GUI.skin.label) { font = ProjectCE.Shared.UI.GameUi.BoldFont, alignment = TextAnchor.MiddleCenter };
            _style.fontSize = Mathf.RoundToInt(16 * s);

            if (Installing)
            {
                DrawInstallBar(s);
                DrawBottomLine(s, _installLabel + " 설치 중  ·  " + Mathf.RoundToInt(InstallProgress * 100) + "%  ·  이동 키 그만두기", Color.white);
                return;
            }
            if (_slots != null)
            {
                DrawBottomLine(s, SlotText(), Color.white);
                return;
            }
            if (_builder != null)
            {
                string toggle = (_builder as IFacilityPose)?.ToggleHint;
                string keys = "[R] 돌리기" + (toggle != null ? "  ·  " + toggle : string.Empty) + "";
                string text = _valid
                    ? _label + " 놓기  ·  [좌클릭] 설치  ·  " + keys
                    : _reason + "  ·  " + keys;
                DrawBottomLine(s, text, _valid ? Color.white : new Color(1, .7f, .65f));
                return;
            }
        }

        private string SlotText()
        {
            string keys = "[R] 방향" + (_slots.ToggleHint != null ? "  ·  " + _slots.ToggleHint : string.Empty) +
                          "  ·  [" + GameKeys.Name(GameAction.Dive) + "] 세밀하게";
            if (!_valid) return _reason + "  ·  " + keys;
            string name = _slots.ShapeName + (_count > 1 ? " (" + _count + "개)" : string.Empty);
            return name + "  ·  [좌클릭] 설치  ·  " + keys;
        }

        // 12-21: 다른 안내와 같은 알약(Shared GameUi.Prompt, [키]는 키 모양). 놓을 수 없을 때도 같은 모양(이유 글자로 알 수 있음).
        private static void DrawBottomLine(float s, string text, Color color) =>
            ProjectCE.Shared.UI.GameUi.Prompt(new Vector2(Screen.width * .5f, Screen.height - 125 * s), text, 13);

        // 설치 자리 위에 뜨는 진행 막대.
        private void DrawInstallBar(float s)
        {
            if (_camera == null) _camera = Camera.main;
            if (_camera == null) return;
            var screen = _camera.WorldToScreenPoint(new Vector3(_installSpot.x, _installTop + .35f, _installSpot.z));
            if (screen.z <= 0) return;
            float width = 120 * s, height = 12 * s;
            var back = new Rect(screen.x - width * .5f, Screen.height - screen.y - height * .5f, width, height);
            Fill(back, new Color(.055f, .075f, .075f, .85f));
            var inner = new Rect(back.x + 2, back.y + 2, (back.width - 4) * InstallProgress, back.height - 4);
            Fill(inner, new Color(.98f, .78f, .38f, 1f));
        }

        private static void Fill(Rect rect, Color color)
        {
            var old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
        }

        private void OnDisable()
        {
            Cancel();
            ClearGhost();
            // 꺼지는 중(씬 종료 등)에는 바닥에 새로 만들지 않고, 가방이 남아 있을 때만 돌려준다.
            if (!Installing) return;
            var item = _installItem;
            EndInstall();
            if (_store is Object store && store != null) _store.Add(item, 1);
        }
    }
}

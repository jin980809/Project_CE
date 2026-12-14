using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 시설 놓기(작업대·모닥불·보관 상자·텐트·목책·판자). 가방 창에서 고르면 창이 닫히고, 건설 모드처럼 커서 자리에 반투명 미리보기가 따라다닙니다.
    /// - 초록이면 놓을 수 있고, 빨강이면 안 되는 까닭을 화면 아래에 보여 줍니다(멀다, 경사, 겹침 등).
    /// - 좌클릭: 그 자리에서 설치 시작. R: 90° 돌리기. 우클릭·Esc: 취소(재료는 그대로).
    /// - 설치하는 동안에는 그 자리에 옅은 윤곽이 남고, 그 안이 진짜 모델 색으로 바닥부터 차오르며 위에 진행 막대가 뜹니다.
    ///   그동안 움직이지 못하고, 이동 키를 누르거나 쓰러지면 그만두고 아이템을 돌려받습니다(제작 취소와 같은 규칙).
    ///   다 지으면 그때 진짜 시설을 짓습니다(멀티에서도 이때 다른 PC에 나타남).
    /// 시설을 짓는 쪽은 Core의 Facilities에 등록된 IFacilityBuilder라서 이 화면은 시설 기능을 모릅니다.
    /// </summary>
    public class FacilityPlacement : MonoBehaviour, IFacilityInstaller
    {

        // 사람에서 이 거리(m) 안에만 놓는다. 제작하는 동안 움직이지 않으므로 손 닿는 곳이어야 한다.
        [SerializeField, Min(1f)] private float _reach = 3f;
        [SerializeField] private Font _font;
        [Header("설치 시간(초). 텐트·목책·판자는 건설 설계도 시간을 씁니다")]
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
        private string _message;
        private float _messageUntil;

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
            _ghost = builder.BuildGhost();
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
            _ghost.transform.SetPositionAndRotation(_spot, _rotation);
            builder.SetGhostColor(_ghost, Valid);
            ConfirmPlacement();
            if (Installing) return true;
            Cancel();
            return false;
        }

        public void Cancel()
        {
            if (_builder == null) return;
            _builder = null;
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
            if (keyboard == null || mouse == null || PlayerFocus.CursorNeeded || _worker?.IsDown == true ||
                _worker?.IsBusy == true || keyboard.escapeKey.wasPressedThisFrame ||
                mouse.rightButton.wasPressedThisFrame || _store.Get(_item) <= 0)
            {
                Cancel();
                return;
            }
            if (keyboard.rKey.wasPressedThisFrame) _turn = Mathf.Repeat(_turn + 90, 360);
            // T: 놓는 모양 바꾸기(판자 눕히기 ↔ 세우기). 모양을 고를 수 있는 시설만.
            if (keyboard.tKey.wasPressedThisFrame && _builder is IFacilityPose shaped) shaped.Toggle();
            UpdateSpot(mouse.position.ReadValue());
            if (Time.frameCount == _startFrame || !mouse.leftButton.wasPressedThisFrame || !_valid) return;

            ConfirmPlacement();
        }

        // 아이템은 설치를 시작할 때 뺀다(그만두면 돌려줌). 진짜 시설은 다 지었을 때 짓는다.
        private void ConfirmPlacement()
        {
            if (!_store.TrySpend(new[] { new ResourceCost(_item, 1) }, null)) return;
            BeginInstall();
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

        private void ShowMessage(string message)
        {
            _message = message;
            _messageUntil = Time.unscaledTime + 3f;
        }

        private void UpdateSpot(Vector2 pointer)
        {
            if (_camera == null) _camera = Camera.main;
            int mask = 1 | (1 << WorldLayers.Ground) | (1 << WorldLayers.Obstacle);
            RaycastHit hit = default;
            Pose found = default;
            var surface = _builder as IFacilitySurface;
            if (_camera == null || !(surface != null
                    ? surface.FindSurface(_camera.ScreenPointToRay(pointer), _turn, transform, out found)
                    : Physics.Raycast(_camera.ScreenPointToRay(pointer), out hit, 300, mask, QueryTriggerInteraction.Ignore)))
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
            else if (OnGrid(_item))
            {
                // 작업대·상자·모닥불·텐트(12-10): 1m 칸 가운데에 90° 단위로 놓는다(통나무 집 안에 반듯하게 들이도록).
                var at = new Vector3(Mathf.Floor(hit.point.x) + .5f, hit.point.y, Mathf.Floor(hit.point.z) + .5f);
                _rotation = Quaternion.Euler(0f, Mathf.Round(_rotation.eulerAngles.y / 90f) * 90f, 0f);
                _valid = _builder.CheckSpot(at, _rotation, transform, out _spot, out _reason);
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
            _ghost.SetActive(true);
            _ghost.transform.SetPositionAndRotation(_spot, _rotation);
            _builder.SetGhostColor(_ghost, _valid ? Valid : Invalid);
        }

        // 격자에 맞춰 놓는 시설. 사다리는 벽·절벽에 붙여야 해서, 울타리는 기둥끼리 이어 붙여서 빼 둔다.
        private static bool OnGrid(ResourceType item)
        {
            var kind = Facilities.KindFor(item);
            return kind == FacilityKind.Workbench || kind == FacilityKind.StorageChest || kind == FacilityKind.Campfire || kind == FacilityKind.Tent;
        }

        private void ClearGhost()
        {
            if (_ghost != null) Destroy(_ghost);
            _ghost = null;
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            bool message = Time.unscaledTime < _messageUntil;
            if (_builder == null && !Installing && !message) return;
            float s = Mathf.Clamp(Screen.height / 720f, .7f, 1.6f);
            if (_style == null)
                _style = new GUIStyle(GUI.skin.label) { font = _font, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _style.fontSize = Mathf.RoundToInt(16 * s);

            if (Installing)
            {
                DrawInstallBar(s);
                DrawBottomLine(s, _installLabel + " 설치 중  ·  " + Mathf.RoundToInt(InstallProgress * 100) + "%  ·  이동 키 그만두기", Color.white);
                return;
            }
            if (_builder != null)
            {
                string toggle = (_builder as IFacilityPose)?.ToggleHint;
                string keys = "R 돌리기" + (toggle != null ? "  ·  " + toggle : string.Empty) + "  ·  우클릭/Esc 취소";
                string text = _valid
                    ? _label + " 놓기  ·  좌클릭 여기에 설치  ·  " + keys
                    : _reason + "  ·  " + keys;
                DrawBottomLine(s, text, _valid ? Color.white : new Color(1, .7f, .65f));
                return;
            }
            DrawBottomLine(s, _message, Color.white);
        }

        private void DrawBottomLine(float s, string text, Color color)
        {
            var rect = new Rect(Screen.width * .5f - 380 * s, Screen.height - 140 * s, 760 * s, 30 * s);
            Fill(rect, new Color(.055f, .075f, .075f, .82f));
            _style.normal.textColor = color;
            GUI.Label(rect, text, _style);
        }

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

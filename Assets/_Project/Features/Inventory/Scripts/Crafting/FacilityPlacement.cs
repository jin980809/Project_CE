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
    /// - 설치하는 동안에는 그 자리에 옅은 윤곽이 남고, 구조물이 바닥에서 위로 차오르며 위에 진행 막대가 뜹니다.
    ///   그동안 움직이지 못하고, 이동 키를 누르거나 쓰러지면 그만두고 아이템을 돌려받습니다(제작 취소와 같은 규칙).
    ///   다 지으면 그때 진짜 시설을 짓습니다(멀티에서도 이때 다른 PC에 나타남).
    /// 시설을 짓는 쪽은 Core의 Facilities에 등록된 IFacilityBuilder라서 이 화면은 시설 기능을 모릅니다.
    /// </summary>
    public class FacilityPlacement : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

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
        // 설치 중 남는 윤곽(옅게)과 차오르는 부분(나무색). 윤곽은 초록 계열이어야 건설 쪽 미리보기도 초록 재질을 고른다.
        private static readonly Color Outline = new Color(.8f, 1f, .9f, .22f);
        private static readonly Color Filling = new Color(.86f, .7f, .48f, .9f);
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
        private GameObject _outline;
        private GameObject _filling;
        private readonly List<Material> _fillingMaterials = new List<Material>();
        private string _message;
        private float _messageUntil;

        public bool Active => _builder != null;
        public bool Installing => _installBuilder != null;
        public float InstallProgress => Installing ? Mathf.Clamp01(_installElapsed / _installSeconds) : 0f;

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
            _installElapsed = 0f;

            // 놓기 미리보기를 그대로 옅은 윤곽으로 남긴다.
            _outline = _ghost;
            _ghost = null;
            _builder = null;
            PlayerFocus.Placing = false;
            _outline.SetActive(true);
            _outline.transform.SetPositionAndRotation(_installSpot, _installRotation);
            _installBuilder.SetGhostColor(_outline, Outline);
            _installTop = TopOf(_outline, _installSpot.y);

            // 차오르는 부분: 같은 모양을 하나 더 만들어 나무색으로 칠하고, 바닥에서 위로 늘인다.
            _filling = _installBuilder.BuildGhost();
            _filling.transform.SetPositionAndRotation(_installSpot, _installRotation);
            PaintFilling(_filling);
            SetFillingHeight(0f);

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
            SetFillingHeight(InstallProgress);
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
            EndInstall();
            builder.Build(spot, rotation);
            ShowMessage(label + " 설치 완료");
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
            if (_outline != null) Destroy(_outline);
            if (_filling != null) Destroy(_filling);
            _outline = null;
            _filling = null;
            foreach (var material in _fillingMaterials) if (material != null) Destroy(material);
            _fillingMaterials.Clear();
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

        // 차오르는 부분은 시설마다 미리보기 재질이 달라서(공유 재질도 있음) 복사해 나무색으로 칠한다.
        // 모닥불의 빛 반경 원판(재질 이름 Faint)은 윤곽에만 남기고 차오르는 쪽에서는 끈다.
        private void PaintFilling(GameObject root)
        {
            var copies = new Dictionary<Material, Material>();
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                var source = renderer.sharedMaterial;
                if (source == null) continue;
                if (source.name == "Faint")
                {
                    renderer.enabled = false;
                    continue;
                }
                if (!copies.TryGetValue(source, out var copy))
                {
                    copy = new Material(source);
                    if (copy.HasProperty(BaseColorId)) copy.SetColor(BaseColorId, Filling);
                    if (copy.HasProperty(ColorId)) copy.SetColor(ColorId, Filling);
                    copies.Add(source, copy);
                    _fillingMaterials.Add(copy);
                }
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++) materials[i] = copy;
                renderer.sharedMaterials = materials;
            }
        }

        // 미리보기는 바닥 자리를 원점으로 만들어져 있어서, 세로로만 늘이면 바닥에서 위로 차오른다.
        private void SetFillingHeight(float progress)
        {
            if (_filling == null) return;
            float height = Mathf.SmoothStep(0f, 1f, progress);
            _filling.SetActive(height > .01f);
            _filling.transform.localScale = new Vector3(1f, Mathf.Max(.01f, height), 1f);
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
            if (_camera == null || !Physics.Raycast(_camera.ScreenPointToRay(pointer), out var hit, 300, mask, QueryTriggerInteraction.Ignore))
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
            _valid = _builder.CheckSpot(hit.point, _rotation, transform, out _spot, out _reason);
            if (_valid && Vector2.Distance(new Vector2(_spot.x, _spot.z), new Vector2(transform.position.x, transform.position.z)) > _reach)
            {
                _valid = false;
                _reason = "너무 멀어요 (" + _reach.ToString("0") + "m 안에 놓기)";
            }
            _ghost.SetActive(true);
            _ghost.transform.SetPositionAndRotation(_spot, _rotation);
            _builder.SetGhostColor(_ghost, _valid ? Valid : Invalid);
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
                string text = _valid
                    ? _label + " 놓기  ·  좌클릭 여기에 설치  ·  R 돌리기  ·  우클릭/Esc 취소"
                    : _reason + "  ·  R 돌리기  ·  우클릭/Esc 취소";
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

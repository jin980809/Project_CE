using ProjectCE.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 시설 놓기(작업대·모닥불). 가방 창에서 고르면 창이 닫히고, 건설 모드처럼 커서 자리에 반투명 미리보기가 따라다닙니다.
    /// - 초록이면 놓을 수 있고, 빨강이면 안 되는 까닭을 화면 아래에 보여 줍니다(멀다, 경사, 겹침 등).
    /// - 좌클릭: 그 자리에 놓기. R: 90° 돌리기. 우클릭·Esc: 취소(재료는 그대로).
    /// 시설을 짓는 쪽은 Core의 Facilities에 등록된 IFacilityBuilder라서 이 화면은 시설 기능을 모릅니다.
    /// </summary>
    public class FacilityPlacement : MonoBehaviour
    {
        // 사람에서 이 거리(m) 안에만 놓는다. 제작하는 동안 움직이지 않으므로 손 닿는 곳이어야 한다.
        [SerializeField, Min(1f)] private float _reach = 3f;
        [SerializeField] private Font _font;
        private static readonly Color Valid = new Color(.35f, 1f, .45f, .45f);
        private static readonly Color Invalid = new Color(1f, .3f, .25f, .45f);
        private ICraftWorker _worker;
        private IResourceStore _store;
        private Camera _camera;
        private IFacilityBuilder _builder;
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

        public bool Active => _builder != null;

        private void Awake()
        {
            _worker = GetComponent<ICraftWorker>();
            _store = GetComponent<IResourceStore>();
        }

        public bool BeginItem(ResourceType item)
        {
            var kind = Facilities.KindFor(item);
            if (_store == null || _store.Get(item) <= 0 || kind == FacilityKind.None ||
                !Facilities.TryGet(kind, out var builder) || _worker?.IsDown == true || _worker?.IsBusy == true)
                return false;

            Cancel();
            _builder = builder;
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

        private void ConfirmPlacement()
        {
            if (!_store.TrySpend(new[] { new ResourceCost(_item, 1) }, null)) return;
            _builder.Build(_spot, _rotation);
            Cancel();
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
            if (_builder == null || Event.current.type != EventType.Repaint) return;
            float s = Mathf.Clamp(Screen.height / 720f, .7f, 1.6f);
            if (_style == null)
                _style = new GUIStyle(GUI.skin.label) { font = _font, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _style.fontSize = Mathf.RoundToInt(16 * s);
            string text = _valid
                ? _label + " 놓기  ·  좌클릭 여기에 놓기  ·  R 돌리기  ·  우클릭/Esc 취소"
                : _reason + "  ·  R 돌리기  ·  우클릭/Esc 취소";
            var rect = new Rect(Screen.width * .5f - 380 * s, Screen.height - 140 * s, 760 * s, 30 * s);
            var old = GUI.color;
            GUI.color = new Color(.055f, .075f, .075f, .82f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
            _style.normal.textColor = _valid ? Color.white : new Color(1, .7f, .65f);
            GUI.Label(rect, text, _style);
        }

        private void OnDisable()
        {
            Cancel();
            ClearGhost();
        }
    }
}

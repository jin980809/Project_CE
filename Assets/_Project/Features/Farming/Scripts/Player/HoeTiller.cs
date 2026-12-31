using ProjectCE.Core;
using ProjectCE.Features.Inventory;
using ProjectCE.Shared.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Farming
{
    /// <summary>
    /// 괭이로 밭 갈기(12-29). 괭이를 들고 좌클릭을 누르고 있으면 몸 앞 1m 칸을 밭으로 만들고, 이미 밭이면 도로 맨땅으로 되돌린다.
    /// 삽(ShovelDigger)과 같은 조작이다.
    /// 괭이는 무기가 아니라서 짧게 눌러도 공격하지 않는다. Quickbar가 붙인다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HoeTiller : MonoBehaviour
    {
        private const float TillSeconds = 2f;
        private const float LineWidth = .06f, LineLift = .07f;
        // 자리를 다시 살피는 간격(초). 겹친 물건을 찾는 물리 검사를 매 프레임 하지 않는다.
        private const float LookEvery = .1f;
        private static readonly Color Ok = new Color(.95f, .85f, .45f, .9f), Blocked = new Color(.9f, .3f, .25f, .8f), Working = new Color(.93f, .6f, .25f, 1f), Undo = new Color(.45f, .75f, .95f, .9f);

        private Quickbar _quickbar;
        private IGatherWorker _worker;
        private LineRenderer _line;
        private Material _lineMaterial;
        private readonly Vector3[] _corners = new Vector3[4];
        private Vector3 _spot;
        private string _why;
        // 앞 칸이 이미 밭이면 그 밭(되돌릴 것).
        private FarmThing _plot;
        private long _undoing;
        private float _nextLook, _progress;
        private bool _tilling, _aiming;

        private void Awake() => _quickbar = GetComponent<Quickbar>();

        private void Update()
        {
            var mouse = Mouse.current;
            if (_worker == null) _worker = GetComponent<IGatherWorker>();
            bool holding = mouse != null && _quickbar != null && _quickbar.TryGetHeld(out var held) && held == ResourceType.Hoe && !PlayerFocus.LeftClickTaken;
            if (_tilling)
            {
                if (!holding || !mouse.leftButton.isPressed || PlayerFocus.CancelWorkRequested)
                {
                    Stop();
                    return;
                }
                _progress += Time.deltaTime / TillSeconds;
                if (_progress < 1) return;
                Stop();
                if (FarmField.Ask(new FarmRequest { Op = _undoing != 0 ? FarmOp.Untill : FarmOp.Till, Id = _undoing, Position = _spot }, null))
                    GetComponent<IHeldWear>()?.Wear(ResourceType.Hoe, TillSeconds * ItemDurability.WorkPerSecond);
                _nextLook = 0;
                return;
            }
            _aiming = holding && !PlayerFocus.CursorWanted && !PlayerFocus.HandsFull && (_worker == null || !_worker.IsBusy);
            if (!_aiming)
            {
                HideLine();
                return;
            }
            if (Time.time >= _nextLook)
            {
                _nextLook = Time.time + LookEvery;
                _spot = FarmField.Snap(TerrainDig.FrontOf(transform));
                _plot = FarmField.PlotAt(_spot);
                _why = _plot != null ? FarmField.Problem(new FarmRequest { Op = FarmOp.Untill, Id = _plot.Id }) : FarmField.TillProblem(_spot);
            }
            ShowLine(_why != null ? Blocked : _plot != null ? Undo : Ok);
            if (_why != null || !mouse.leftButton.wasPressedThisFrame) return;
            _tilling = true;
            _undoing = _plot != null ? _plot.Id : 0;
            _progress = 0;
            _worker?.BeginTill(_spot);
            ShowLine(Working);
        }

        private void Stop()
        {
            _tilling = false;
            _progress = 0;
            _worker?.StopDig();
        }

        private void OnGUI()
        {
            if (GameUi.Covered || Event.current.type != EventType.Repaint) return;
            var center = new Vector2(Screen.width * .5f, Screen.height * .72f);
            if (_tilling) GameUi.WorkProgress(center, (_undoing != 0 ? "밭 되돌리는 중" : "밭 가는 중") + "  ·  좌클릭에서 손을 떼면 멈춥니다", _progress);
            else if (_aiming) GameUi.HintPrompt("hoe", center, _why
                ?? (_plot == null ? "[좌클릭 길게] 밭 갈기" : _plot.State.Item.HasValue ? "[좌클릭 길게] 밭 되돌리기 (심은 것은 씨앗 1개로)" : "[좌클릭 길게] 밭 되돌리기"));
        }

        private void ShowLine(Color color)
        {
            if (_line == null) CreateLine();
            _line.enabled = true;
            _line.startColor = _line.endColor = color;
            const float half = FarmField.PlotSize * .5f;
            for (int i = 0; i < 4; i++)
            {
                var corner = _spot + new Vector3(i is 0 or 3 ? -half : half, 0, i < 2 ? -half : half);
                if (FarmField.GroundUnder(corner, out var hit)) corner.y = hit.point.y;
                _corners[i] = corner + Vector3.up * LineLift;
            }
            _line.SetPositions(_corners);
        }

        private void HideLine()
        {
            if (_line != null) _line.enabled = false;
        }

        private void CreateLine()
        {
            // 내 화면에만 보이는 안내라 몸이 아니라 월드에 둔다.
            _line = new GameObject("Hoe Preview") { layer = 2 }.AddComponent<LineRenderer>();
            _line.useWorldSpace = true;
            _line.loop = true;
            _line.positionCount = 4;
            _line.widthMultiplier = LineWidth;
            _line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _line.receiveShadows = false;
            var shader = Shader.Find("Sprites/Default");
            if (shader != null) _line.sharedMaterial = _lineMaterial = new Material(shader);
        }

        private void OnDisable()
        {
            if (_tilling) Stop();
            _aiming = false;
            HideLine();
        }

        private void OnDestroy()
        {
            if (_line != null) Destroy(_line.gameObject);
            if (_lineMaterial != null) Destroy(_lineMaterial);
        }
    }
}

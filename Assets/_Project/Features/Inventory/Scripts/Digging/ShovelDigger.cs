using ProjectCE.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 삽으로 땅 파기(12-10). 삽을 퀵슬롯으로 손에 들고 좌클릭을 길게 누르고 있으면 몸 앞 1.5m 땅을 판다(채집과 같은 "들고 좌클릭").
    /// 12-11: 짧게 누르면 파지 않고 삽으로 공격한다(Core ToolPress). 팔 수 없는 자리에서는 길게 눌러도 공격만 한다.
    /// <see cref="TerrainDig.DigSeconds"/>초 동안 누르고 있어야 하고(그동안 제자리), 손을 떼면 멈춘다.
    /// 삽을 들고 있으면 팔 자리를 땅 위 원으로 미리 보여 준다(팔 수 있으면 노란색, 못 파면 빨간색, 파는 중이면 주황색).
    /// 땅을 실제로 바꾸는 것은 섬(WorldGen)이 하고, 멀티면 방장이 허락한 뒤에 모두의 땅이 같이 바뀐다(<see cref="TerrainDig"/>).
    /// Quickbar가 붙인다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShovelDigger : MonoBehaviour
    {
        // 미리보기 원: 점 개수, 선 굵기(m), 땅에서 띄우는 높이(m, 땅에 묻혀 깜빡이지 않게).
        private const int RingPoints = 48;
        private const float RingWidth = .07f;
        private const float RingLift = .06f;
        private static readonly Color RingOk = new Color(.95f, .85f, .45f, .9f);
        private static readonly Color RingBlocked = new Color(.9f, .3f, .25f, .8f);
        private static readonly Color RingDigging = new Color(.93f, .6f, .25f, 1f);

        private Quickbar _quickbar;
        private readonly ToolPress _press = new ToolPress();
        private bool _canDigHere;
        private IGatherWorker _worker;
        private bool _digging;
        private float _progress;
        private Vector3 _spot;
        private string _hint;
        private string _message;
        private float _messageUntil;
        private LineRenderer _ring;
        private Material _ringMaterial;
        private Vector3 _ringAt;
        private bool _ringDirty = true;
        private readonly Vector3[] _ringPositions = new Vector3[RingPoints];

        /// <summary>화면 가운데 아래 안내. 할 것이 없으면 null.</summary>
        public string Prompt
        {
            get
            {
                if (Time.unscaledTime < _messageUntil) return _message;
                if (_digging) return "땅 파는 중  ·  좌클릭에서 손을 떼면 멈춥니다";
                return _hint;
            }
        }

        public bool Digging => _digging;

        /// <summary>파는 중 진행(0~1).</summary>
        public float Progress => _digging ? Mathf.Clamp01(_progress) : 0f;

        private void Awake()
        {
            _quickbar = GetComponent<Quickbar>();
            _worker = GetComponent<IGatherWorker>();
        }

        private void Update()
        {
            var mouse = Mouse.current;
            if (_quickbar == null || mouse == null)
            {
                HideRing();
                return;
            }
            if (_worker == null) _worker = GetComponent<IGatherWorker>();
            bool holding = _quickbar.TryGetHeld(out var held) && held == ResourceType.Shovel;
            // 사냥 쪽 휘두르기가 읽는다: 팔 수 있는 땅 앞이면 누른 순간 휘두르지 않고 짧게·길게를 기다린다.
            PlayerFocus.DigTargeted = _digging || _press.Pending || holding && _canDigHere;

            if (_digging)
            {
                if (!holding || !mouse.leftButton.isPressed || PlayerFocus.LeftClickTaken || PlayerFocus.CancelWorkRequested)
                {
                    StopDig();
                    HideRing();
                    return;
                }
                ShowRing(_spot, RingDigging);
                _progress += Time.deltaTime / TerrainDig.DigSeconds;
                if (_progress < 1f) return;
                StopDig();
                // 그사이 누가 옆에 건물을 지었을 수도 있으니 끝날 때 한 번 더 본다.
                if (!TerrainDig.CanDig(_spot, out var reason)) ShowMessage(reason);
                else
                {
                    TerrainDig.Request(_spot);
                    // 다 팠을 때만 걸린 시간만큼 닳는다(손을 떼면 판 만큼이 사라지므로). 부탁을 보낸 뒤라야 방장이 삽을 볼 수 있다.
                    GetComponent<IHeldWear>()?.Wear(ResourceType.Shovel, TerrainDig.DigSeconds * ItemDurability.WorkPerSecond);
                }
                // 땅 높이가 바뀌었으니 원을 새 땅에 다시 붙인다(멀티는 방장 답이 오면 바뀌므로 잠시 뒤에도 한 번 더).
                _ringDirty = true;
                Invoke(nameof(MarkRingDirty), .5f);
                return;
            }

            _hint = null;
            // 건설 모드·가방 창이 좌클릭을 쓰거나, 연료통을 들었거나, 다른 일(조준·줍기·치료 등) 중이면 파지 않는다.
            if (!holding || PlayerFocus.LeftClickTaken || PlayerFocus.CursorWanted || PlayerFocus.FuelCanHeld
                || (_worker != null && _worker.IsBusy) || TerrainDig.Current == null)
            {
                _canDigHere = false;
                _press.Step(false, false, mouse.leftButton.isPressed);
                HideRing();
                return;
            }
            var spot = TerrainDig.FrontOf(transform);
            bool can = TerrainDig.CanDig(spot, out var why);
            _hint = can ? "[좌클릭 길게] 땅 파기   [좌클릭] 공격" : why;
            ShowRing(spot, can ? RingOk : RingBlocked);
            bool start = _press.Step(can && _canDigHere, mouse.leftButton.wasPressedThisFrame, mouse.leftButton.isPressed);
            _canDigHere = can;
            if (!start) return;
            _spot = spot;
            _progress = 0f;
            _digging = true;
            _worker?.BeginDig(spot);
        }

        private void StopDig()
        {
            _digging = false;
            _progress = 0f;
            _worker?.StopDig();
        }

        private void ShowMessage(string message)
        {
            _message = message;
            _messageUntil = Time.unscaledTime + 1.5f;
        }

        // ---- 미리보기 원 ----

        private void MarkRingDirty() => _ringDirty = true;

        // 반지름 TerrainDig.Radius 원을 땅(Ground 레이어)을 따라 그린다. 자리가 거의 그대로면 점은 다시 재지 않는다.
        private void ShowRing(Vector3 center, Color color)
        {
            if (_ring == null) CreateRing();
            if (!_ring.enabled) _ring.enabled = true;
            _ring.startColor = _ring.endColor = color;
            if (!_ringDirty && (center - _ringAt).sqrMagnitude < .0004f) return;
            _ringDirty = false;
            _ringAt = center;
            int mask = 1 << WorldLayers.Ground;
            for (int i = 0; i < RingPoints; i++)
            {
                float angle = i * Mathf.PI * 2f / RingPoints;
                var point = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * TerrainDig.Radius;
                var from = new Vector3(point.x, center.y + 6f, point.z);
                point.y = Physics.Raycast(from, Vector3.down, out var hit, 20f, mask, QueryTriggerInteraction.Ignore) ? hit.point.y : center.y;
                point.y += RingLift;
                _ringPositions[i] = point;
            }
            _ring.SetPositions(_ringPositions);
        }

        private void HideRing()
        {
            if (_ring != null && _ring.enabled) _ring.enabled = false;
        }

        private void CreateRing()
        {
            // 내 화면에만 보이는 안내라 플레이어 밑이 아니라 월드에 따로 둔다(몸이 돌아도 원은 땅에 붙어 있게).
            var go = new GameObject("Shovel Dig Preview");
            go.layer = 2; // Ignore Raycast
            _ring = go.AddComponent<LineRenderer>();
            _ring.useWorldSpace = true;
            _ring.loop = true;
            _ring.positionCount = RingPoints;
            _ring.widthMultiplier = RingWidth;
            _ring.numCornerVertices = 2;
            _ring.alignment = LineAlignment.View;
            _ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _ring.receiveShadows = false;
            // Sprites/Default는 빌드에 늘 들어가는 셰이더(GraphicsSettings Always Included)이고 꼭짓점 색을 그대로 쓴다.
            var shader = Shader.Find("Sprites/Default");
            if (shader != null)
            {
                _ringMaterial = new Material(shader);
                _ring.sharedMaterial = _ringMaterial;
            }
            _ring.enabled = false;
            _ringDirty = true;
        }

        private void OnDisable()
        {
            _press.Cancel();
            if (_digging) StopDig();
            PlayerFocus.DigTargeted = false;
            _canDigHere = false;
            _hint = null;
            HideRing();
        }

        private void OnDestroy()
        {
            if (_ring != null) Destroy(_ring.gameObject);
            if (_ringMaterial != null) Destroy(_ringMaterial);
        }
    }
}

using ProjectCE.Core;
using ProjectCE.Features.Inventory;
using ProjectCE.Shared.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Farming
{
    /// <summary>
    /// 올가미로 동물 잡기(12-29). 올가미를 들고 사슴·토끼·닭을 바라보면 발밑에 고리가 뜨고, 좌클릭하면 줄이 날아가 잡는다.
    /// 상자덫은 동물이 스스로 와야 해서 언제 잡힐지 알 수 없었다. 그래서 겨눈 것은 확률 없이 잡히게 했다.
    /// Quickbar가 붙인다. 줄은 던진 사람 화면에만 보인다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LassoThrower : MonoBehaviour
    {
        // 줄이 날아가는 시간, 다시 던지기까지(초), 겨눈 동물을 다시 찾는 간격(초).
        private const float FlySeconds = .4f, Rest = .8f, LookEvery = .1f;
        // 날아가는 동안 동물이 달아나도 봐주는 거리(m).
        private const float ChaseSlack = 4f;
        private const float HandHeight = 1.3f, ArcHeight = 1.2f, LoopRadius = .45f;
        private const int RopePoints = 16, RingPoints = 24;
        private static readonly Color Rope = new Color(.78f, .64f, .4f, 1f), Mark = new Color(.98f, .85f, .4f, .95f);

        private readonly Vector3[] _ropePoints = new Vector3[RopePoints], _ringPoints = new Vector3[RingPoints];
        private Quickbar _quickbar;
        private IGatherWorker _worker;
        private Camera _camera;
        private LineRenderer _rope, _ring;
        private Material _material;
        private Transform _target;
        private ResourceType _kind;
        private float _nextLook, _readyAt, _flown = -1;
        // 팔을 휘두르는 중이면 줄이 손을 떠나는 때. 아니면 음수.
        private float _throwAt = -1;
        private bool _aiming;

        private void Awake() => _quickbar = GetComponent<Quickbar>();

        private void Update()
        {
            if (_flown >= 0)
            {
                Fly();
                return;
            }
            if (_worker == null) _worker = GetComponent<IGatherWorker>();
            if (_throwAt >= 0)
            {
                if (_worker is ICraftWorker { IsDown: true }) End();
                else if (Time.time >= _throwAt)
                {
                    _throwAt = -1;
                    _flown = 0;
                }
                else if (_target != null) Ring(_target.position + Vector3.up * .12f);
                return;
            }
            var mouse = Mouse.current;
            _aiming = mouse != null && _quickbar != null && _quickbar.TryGetHeld(out var held) && held == ResourceType.Lasso
                && !PlayerFocus.LeftClickTaken && !PlayerFocus.CursorWanted && !PlayerFocus.HandsFull && !PlayerFocus.Swimming && (_worker == null || !_worker.IsBusy);
            if (!_aiming)
            {
                _target = null;
                HideLines();
                return;
            }
            if (Time.time >= _nextLook || _target == null)
            {
                _nextLook = Time.time + LookEvery;
                if (_camera == null) _camera = Camera.main;
                var look = _camera != null ? _camera.transform.forward : transform.forward;
                _target = Livestock.Yard?.Aim(transform.position, look, FarmField.LassoReach, out _kind);
            }
            if (_target == null)
            {
                HideLines();
                return;
            }
            Lines();
            _rope.enabled = false;
            Ring(_target.position + Vector3.up * .12f);
            if (!mouse.leftButton.wasPressedThisFrame || Time.time < _readyAt) return;
            _throwAt = Time.time + (_worker != null ? _worker.PlayFarm(FarmMotion.Catch, _target.position) : 0);
        }

        private void Fly()
        {
            if (_target == null || FarmField.Flat(_target.position, transform.position) > FarmField.LassoReach + ChaseSlack)
            {
                End();
                GameNotice.Post("동물을 놓쳤어요");
                return;
            }
            _flown += Time.deltaTime / FlySeconds;
            float t = Mathf.Clamp01(_flown);
            var hand = transform.position + Vector3.up * HandHeight + transform.forward * .3f;
            var tip = Vector3.Lerp(hand, _target.position + Vector3.up * .3f, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * ArcHeight;
            for (int i = 0; i < RopePoints; i++)
            {
                float at = i / (RopePoints - 1f);
                _ropePoints[i] = Vector3.Lerp(hand, tip, at) + Vector3.down * Mathf.Sin(at * Mathf.PI) * .35f;
            }
            Lines();
            _rope.SetPositions(_ropePoints);
            Ring(tip);
            if (_flown < 1) return;
            var spot = _target.position;
            End();
            // 마지막 한 번에 끊어져도 방장이 올가미를 가진 것으로 보게, 부탁한 뒤에 닳는다.
            FarmField.Ask(new FarmRequest { Op = FarmOp.Catch, Position = spot }, null);
            GetComponent<IHeldWear>()?.Wear(ResourceType.Lasso, 1);
        }

        private void End()
        {
            _flown = _throwAt = -1;
            _readyAt = Time.time + Rest;
            _target = null;
            HideLines();
        }

        private void OnGUI()
        {
            if (!_aiming || _flown >= 0 || _throwAt >= 0 || GameUi.Covered || Event.current.type != EventType.Repaint) return;
            GameUi.HintPrompt("lasso", new Vector2(Screen.width * .5f, Screen.height * .72f), _target != null
                ? "[좌클릭] " + ResourceTypeNames.Korean(_kind).Replace("잡은 ", "") + "에게 올가미 던지기"
                : "사슴·토끼·닭을 " + FarmField.LassoReach + "m 안에서 바라보세요");
        }

        private void Ring(Vector3 center)
        {
            for (int i = 0; i < RingPoints; i++)
                _ringPoints[i] = center + Quaternion.Euler(0, i * 360f / RingPoints, 0) * Vector3.forward * LoopRadius;
            _ring.startColor = _ring.endColor = _flown >= 0 ? Rope : Mark;
            _ring.SetPositions(_ringPoints);
        }

        private void Lines()
        {
            if (_ring == null)
            {
                var shader = Shader.Find("Sprites/Default");
                if (shader != null) _material = new Material(shader);
                _ring = Line("Lasso Loop", RingPoints, true, .05f);
                _rope = Line("Lasso Rope", RopePoints, false, .035f);
                _rope.startColor = _rope.endColor = Rope;
            }
            _ring.enabled = _rope.enabled = true;
        }

        // 몸을 따라 기울지 않게 월드에 둔다.
        private LineRenderer Line(string title, int points, bool loop, float width)
        {
            var line = new GameObject(title) { layer = 2 }.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.loop = loop;
            line.positionCount = points;
            line.widthMultiplier = width;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            if (_material != null) line.sharedMaterial = _material;
            return line;
        }

        private void HideLines()
        {
            if (_ring == null) return;
            _ring.enabled = _rope.enabled = false;
        }

        private void OnDisable()
        {
            _flown = _throwAt = -1;
            _aiming = false;
            _target = null;
            HideLines();
        }

        private void OnDestroy()
        {
            if (_ring != null) Destroy(_ring.gameObject);
            if (_rope != null) Destroy(_rope.gameObject);
            if (_material != null) Destroy(_material);
        }
    }
}

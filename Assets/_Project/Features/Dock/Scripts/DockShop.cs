using System;
using ProjectCE.Core;
using ProjectCE.Features.Hunting;
using ProjectCE.Features.Inventory;
using ProjectCE.Shared.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Dock
{
    /// <summary>
    /// 선착장 기념품점(12-29 사용자): 진열된 물건 앞에서 [E]를 꾹 누르면 돈이 빠지고 산다. 산 것은 섬에서 받는다(<see cref="SouvenirShop"/>).
    /// 내가 처음 가는 섬일 때만 문을 연다. 아니면 덧문을 내리고 돈도 보이지 않는다.
    /// 방 없이 씬만 따로 켰으면 시험해 볼 수 있게 연다. 산 것은 내 화면에만 있고 물건은 줄지 않는다.
    /// </summary>
    [DefaultExecutionOrder(10)] // 내 캐릭터(DockWalker)가 움직인 뒤.
    public sealed class DockShop : MonoBehaviour
    {
        private const float Reach = 1.6f, BuySeconds = 1f, NoticeSeconds = 2.5f;

        [SerializeField] private DockWalker _walker;
        [Tooltip("문을 닫았을 때 앞을 막는 덧문")]
        [SerializeField] private GameObject _shutter;
        [Tooltip("물건을 놓을 자리(받침 윗면). SouvenirShop.Wares와 같은 순서")]
        [SerializeField] private Transform[] _spots = Array.Empty<Transform>();
        [Tooltip("물건 이름과 값을 적을 글자. 자리와 같은 순서")]
        [SerializeField] private Text[] _tags = Array.Empty<Text>();

        private bool _open, _mustRelease;
        private int _near = -1;
        private float _holding, _noticeUntil;
        private string _notice;

        private void OnEnable()
        {
            SouvenirShop.Open();
            SetOpen(ShouldOpen());
        }

        private void Start()
        {
            int count = Mathf.Min(SouvenirShop.Wares.Count, _spots.Length);
            for (int i = 0; i < count; i++)
            {
                var ware = SouvenirShop.Wares[i];
                Display(ware.Item, _spots[i]);
                if (i < _tags.Length && _tags[i] != null) _tags[i].text = ResourceTypeNames.Korean(ware.Item) + "\n" + Won(ware.Price);
            }
        }

        // 지도를 다시 받는 동안에는 지금 상태를 지킨다(잠깐 닫혔다 열리지 않게).
        private bool ShouldOpen()
        {
            var room = DockLobby.Room;
            return room == null || room.MapNew || _open && room.MapLoading;
        }

        private void SetOpen(bool open)
        {
            _open = open;
            if (_shutter != null) _shutter.SetActive(!open);
        }

        private void Update()
        {
            bool open = ShouldOpen();
            // 안에 있는 사람을 가두지 않는다.
            if (open != _open && (open || !Inside())) SetOpen(open);

            int near = CanShop() ? Nearest() : -1;
            if (near != _near)
            {
                _near = near;
                _holding = 0f;
            }

            if (!HuntInput.InteractHeld) _mustRelease = false;
            if (_near < 0 || _mustRelease || !HuntInput.InteractHeld || SouvenirShop.WhyNot(SouvenirShop.Wares[_near]) != null)
            {
                _holding = 0f;
                return;
            }

            _holding += Time.deltaTime;
            if (_holding < BuySeconds) return;
            _holding = 0f;
            // 손을 떼지 않으면 같은 것을 잇달아 사지 않는다.
            _mustRelease = true;
            var ware = SouvenirShop.Wares[_near];
            if (!SouvenirShop.Buy(ware)) return;
            _notice = ResourceTypeNames.Korean(ware.Item) + "을(를) 샀어요. 섬에 도착하면 가지고 있어요";
            _noticeUntil = Time.unscaledTime + NoticeSeconds;
        }

        private bool CanShop()
        {
            var room = DockLobby.Room;
            return _open && ShouldOpen() && _walker != null && _walker.Begun && _walker.Controlled && !DockLobby.WindowOpen
                && !(room != null && (room.MenuOpen || room.Departing)) && !_walker.Climbing && !_walker.Sitting && !_walker.Swimming;
        }

        // 문 가운데가 원점이고 방 안쪽이 -z다. 방은 문보다 동쪽으로 더 넓다. 문턱에 선 사람도 안에 있는 것으로 친다.
        private bool Inside()
        {
            if (_walker == null) return false;
            var at = transform.InverseTransformPoint(_walker.transform.position);
            return at.x > -1.8f && at.x < 2.6f && at.z < .7f && at.z > -4.5f;
        }

        private int Nearest()
        {
            int best = -1;
            float least = Reach * Reach;
            var feet = _walker.transform.position;
            for (int i = 0; i < _spots.Length && i < SouvenirShop.Wares.Count; i++)
            {
                var gap = _spots[i].position - feet;
                float far = gap.x * gap.x + gap.z * gap.z;
                if (Mathf.Abs(gap.y) > 2f || far >= least) continue;
                least = far;
                best = i;
            }

            return best;
        }

        // ---------------- 진열 ----------------

        private static void Display(ResourceType item, Transform spot)
        {
            var models = ItemHeldModels.Load();
            if (models == null || !models.TryGet(item, out var entry) || entry.Prefab == null) return;
            var model = Instantiate(entry.Prefab, spot, false);
            ItemHeldModels.Dress(model, item);
            foreach (var collider in model.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            // 작은 것은 눈에 띄게 조금 키우고, 납작한 것은 손님 쪽(+z)으로 기울여 놓는다.
            float size = item == ResourceType.ChocoBar ? 1.7f : item == ResourceType.BottlePureWater ? 1.3f : 1f;
            model.transform.localScale *= entry.Scale * size;
            var pose = item == ResourceType.SwissKnife ? Quaternion.Euler(35f, 0f, 0f) * Quaternion.Euler(0f, 70f, 0f) * Quaternion.Euler(90f, 0f, 0f)
                : item == ResourceType.ChocoBar ? Quaternion.Euler(35f, 0f, 0f) * Quaternion.Euler(0f, 15f, 0f) : Quaternion.identity;
            model.transform.localRotation = pose * model.transform.localRotation;

            // 모델마다 기준점이 달라, 바닥 가운데를 자리에 맞춘다.
            var renderers = model.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;
            var box = renderers[0].bounds;
            foreach (var renderer in renderers) box.Encapsulate(renderer.bounds);
            model.transform.position += spot.position - new Vector3(box.center.x, box.min.y, box.center.z);
        }

        // ---------------- 화면 ----------------

        private static string Won(int money) => money.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + "원";

        private void OnGUI()
        {
            if (!_open || !ShouldOpen() || _walker == null || !_walker.Begun || GameUi.Covered || Event.current.type != EventType.Repaint) return;
            var room = DockLobby.Room;
            if (DockLobby.WindowOpen || room != null && (room.MenuOpen || room.Departing)) return;
            Purse();
            if (Time.unscaledTime < _noticeUntil) GameUi.Prompt(new Vector2(Screen.width * .5f, Screen.height * .24f), _notice, 16f);
            if (_near < 0) return;

            var ware = SouvenirShop.Wares[_near];
            var at = _spots[_near].position + Vector3.up * .35f;
            string no = SouvenirShop.WhyNot(ware);
            string name = ResourceTypeNames.Korean(ware.Item);
            if (_holding > 0f) GameUi.WorldProgressRing(at, _holding / BuySeconds, 0, true, "E");
            else if (no != null) GameUi.WorldKey(at, "E", false, name + " · " + no);
            else GameUi.WorldKey(at, "E", true, name + " 사기 · " + Won(ware.Price));
        }

        // 오른쪽 위: 남은 돈과 산 것.
        private static void Purse()
        {
            float s = GameUi.Scale, w = 190f * s, pad = 14f * s, icon = 30f * s;
            var bought = SouvenirShop.Bought;
            var box = new Rect(Screen.width - w - 16f * s, 16f * s, w, (bought.Count > 0 ? 88f : 50f) * s);
            GameUi.Rounded(box, new Color(GameUi.Ink.r, GameUi.Ink.g, GameUi.Ink.b, .8f), 10f * s);
            var line = new Rect(box.x + pad, box.y + 10f * s, w - pad * 2f, 30f * s);
            GameUi.Text(line, "가진 돈", 13f, GameUi.Muted, TextAnchor.MiddleLeft);
            GameUi.Text(line, Won(SouvenirShop.Money), 17f, GameUi.Gold, TextAnchor.MiddleRight, true);
            for (int i = 0; i < bought.Count; i++) ItemIcons.Draw(new Rect(line.x + i * (icon + 4f * s), box.y + 46f * s, icon, icon), bought[i]);
        }
    }
}

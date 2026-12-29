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
    /// 선착장 기념품점(12-29 사용자): 진열된 물건 앞에서 [E]를 꾹 누르면 돈이 빠지고 산다. 산 것은 산 사람이 섬에서 받는다(<see cref="SouvenirShop"/>).
    /// 돈은 모두가 함께 쓴다. 살 수 있는지는 방장이 정한다(DockTeam).
    /// 내가 처음 가는 섬일 때만 문을 연다. 아니면 덧문을 내리고 돈도 보이지 않는다.
    /// 방 없이 씬만 따로 켰으면 시험해 볼 수 있게 연다. 진열된 물건은 줄지 않는다.
    /// </summary>
    [DefaultExecutionOrder(10)] // 내 캐릭터(DockWalker)가 움직인 뒤.
    public sealed class DockShop : MonoBehaviour
    {
        private const float Reach = 1.6f, BuySeconds = 1f, NoticeSeconds = 2.5f;

        [SerializeField] private DockWalker _walker;
        [Tooltip("문을 닫았을 때 앞을 막는 덧문")]
        [SerializeField] private GameObject _shutter;
        [Tooltip("물건을 놓을 자리(받침 윗면, 앞쪽이 손님 쪽). 칸 번호 순서이고 SouvenirShop.Wares보다 많다")]
        [SerializeField] private Transform[] _spots = Array.Empty<Transform>();
        [Tooltip("물건 이름과 값을 적을 글자. 자리와 같은 순서")]
        [SerializeField] private Text[] _tags = Array.Empty<Text>();

        private bool _open, _mustRelease;
        private int _near = -1;
        private float _holding, _noticeUntil;
        private string _notice;
        private DockTeamView _seen;

        private void OnEnable()
        {
            SouvenirShop.Open();
            _seen = null;
            SetOpen(ShouldOpen());
        }

        private void Start()
        {
            for (int i = 0; i < _spots.Length; i++)
            {
                if (i >= SouvenirShop.Wares.Count)
                {
                    // 빈 칸은 기획에서 물건을 정할 때 부를 수 있게 번호를 보인다.
                    if (i < _tags.Length && _tags[i] != null) _tags[i].text = (i + 1) + "번\n준비 중";
                    continue;
                }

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
            Sync(DockLobby.Team);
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
            DockLobby.AskTeam(DockAsk.Buy, _near);
        }

        // 방장이 정한 돈과 내가 산 것을 받는다.
        private void Sync(DockTeamView team)
        {
            if (ReferenceEquals(team, _seen)) return;
            _seen = team;
            int had = SouvenirShop.Bought.Count;
            SouvenirShop.Set(team.Money, team.Bought);
            if (team.Bought.Count <= had) return;
            _notice = ResourceTypeNames.Korean(team.Bought[team.Bought.Count - 1]) + "을(를) 샀어요. 섬에 도착하면 가지고 있어요";
            _noticeUntil = Time.unscaledTime + NoticeSeconds;
        }

        private bool CanShop()
        {
            var room = DockLobby.Room;
            return _open && ShouldOpen() && _walker != null && _walker.Begun && _walker.Controlled && !DockLobby.WindowOpen
                && !(room != null && (room.MenuOpen || room.Departing)) && !_walker.Climbing && !_walker.Sitting && !_walker.Swimming;
        }

        // 문 가운데가 원점이고 방 안쪽이 -z다. 방은 문보다 서쪽으로 더 넓다. 문턱에 선 사람도 안에 있는 것으로 친다.
        private bool Inside()
        {
            if (_walker == null) return false;
            var at = transform.InverseTransformPoint(_walker.transform.position);
            return at.x > -5f && at.x < 2.6f && at.z < .7f && at.z > -6.2f;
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

        // 오른쪽 위: 함께 쓰는 남은 돈과 내가 산 것.
        private static void Purse()
        {
            float s = GameUi.Scale, w = 210f * s, pad = 14f * s, icon = 30f * s;
            var bought = SouvenirShop.Bought;
            var box = new Rect(Screen.width - w - 16f * s, 16f * s, w, (bought.Count > 0 ? 88f : 50f) * s);
            GameUi.Rounded(box, new Color(GameUi.Ink.r, GameUi.Ink.g, GameUi.Ink.b, .8f), 10f * s);
            var line = new Rect(box.x + pad, box.y + 10f * s, w - pad * 2f, 30f * s);
            GameUi.Text(line, "함께 쓰는 돈", 13f, GameUi.Muted, TextAnchor.MiddleLeft);
            GameUi.Text(line, Won(SouvenirShop.Money), 17f, GameUi.Gold, TextAnchor.MiddleRight, true);
            for (int i = 0; i < bought.Count; i++) ItemIcons.Draw(new Rect(line.x + i * (icon + 4f * s), box.y + 46f * s, icon, icon), bought[i]);
        }
    }
}

using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 작업대 가까이서 E를 짧게 누르면 가방 창을 작업대 탭으로 연다(작업대 제작법만 만드는 "ㅁ + ㅁ = ㅇ" 패널).
    /// - 작업대에서 멀어지거나, 작업대가 철거되거나, 가방 창을 닫으면 작업대 탭이 닫힌다.
    /// - 보관 상자도 가까이 있으면 작업대가 먼저 열리고 그 상자를 가방 오른쪽에 같이 띄운다(12-18). 작업대 탭에서 상자 칸을 누르면 재료로 넣는다.
    /// - E는 사냥(줍기·손질·모닥불)·건설·연료통도 쓰므로 StorageChestWindow와 같은 조건으로 양보한다.
    /// 화면 아래 "[E 짧게] 작업대 쓰기" 안내는 StorageChestWindow가 상자 안내와 같이 그린다.
    /// </summary>
    [RequireComponent(typeof(InventoryWindow))]
    public class WorkbenchWindow : MonoBehaviour
    {
        // 짧게 눌렀다 뗐을 때만 연다(길게 누르기는 손질이 쓴다).
        private const float TapSeconds = .35f;
        // 열린 작업대에서 이만큼 멀어지면 닫는다(작업대 가장자리에서, m). 작업대 제작은 Workbench.UseRange 안에서만 시작된다.
        private const float CloseRange = 3f;

        private InventoryWindow _window;
        private StorageChestWindow _chestWindow;
        private IConstructionWorker _worker;
        private Workbench _bench;
        private float _pressedAt = -1;

        public Workbench Current => _bench;

        private void Awake()
        {
            _window = GetComponent<InventoryWindow>();
            _chestWindow = GetComponent<StorageChestWindow>();
            _worker = GetComponent<IConstructionWorker>();
        }

        private void OnDisable()
        {
            _outline.Clear();
            Close();
        }

        // E로 열 수 있는 가장 가까운 작업대에 흰 테두리(12-11). 옆에 보관 상자가 있어도 E는 작업대가 먼저다(12-18).
        private readonly OutlineMarker _outline = new OutlineMarker();

        private void LateUpdate()
        {
            _outline.Set(Offered != null ? Offered.gameObject : null);
        }

        private readonly InteractOffer _offer = new InteractOffer(InteractKind.Facility);
        private Workbench _near;

        /// <summary>지금 E로 열 작업대. E가 다른 것 몫이면 null.</summary>
        internal Workbench Offered => _near != null && _offer.Wins ? _near : null;

        private void Update()
        {
            // 사냥 쪽 일꾼은 시작 뒤에 붙을 수 있어 늦게 찾는다.
            if (_worker == null) _worker = GetComponent<IConstructionWorker>();
            _near = null;
            // 철거된 작업대는 Unity에서 null처럼 보이므로 참조 자체로 열려 있는지 본다.
            if (!ReferenceEquals(_bench, null))
            {
                if (_bench == null || !_window.BenchOpen || _bench.DistanceTo(transform.position) > CloseRange) Close();
                return;
            }
            if (!PlayerFocus.InteractTaken && !(_worker != null && _worker.IsBusy)) _near = Nearest(transform.position);
            if (_near != null)
            {
                InteractFacing.FrontOf(_near.transform, Workbench.Size, out float angle);
                _offer.Show(angle, _near.DistanceTo(transform.position));
            }
            if (GameKeys.Pressed(GameAction.Interact)) _pressedAt = Time.unscaledTime;
            if (!GameKeys.Released(GameAction.Interact) || _pressedAt < 0) return;
            bool tap = Time.unscaledTime - _pressedAt <= TapSeconds;
            _pressedAt = -1;
            if (tap && Offered != null) Open(_near);
        }

        /// <summary>UseRange 안에서 E가 향하는 작업대(<see cref="InteractPick"/>). 없으면 null.</summary>
        public static Workbench Nearest(Vector3 position)
        {
            Workbench best = null;
            var pick = new InteractPick();
            foreach (var bench in Workbench.All)
            {
                float gap = bench.DistanceTo(position);
                if (gap > Workbench.UseRange || !InteractFacing.Faces(position, bench.transform.position, gap)) continue;
                InteractFacing.FrontOf(bench.transform, Workbench.Size, out float angle);
                if (pick.Take(angle, gap)) best = bench;
            }
            return best;
        }

        private void Open(Workbench bench)
        {
            _bench = bench;
            _window.OpenWorkbench();
            // 옆에 보관 상자가 있으면 같이 띄워 그 안의 재료도 쓰게 한다(12-18).
            if (_chestWindow == null) _chestWindow = GetComponent<StorageChestWindow>();
            if (_chestWindow != null && ReferenceEquals(_chestWindow.Current, null)) _chestWindow.Attach(ChestBeside(bench, transform.position));
        }

        // 작업대 옆 보관 상자로 치는 거리(m): 작업대 가운데에서 상자 가장자리까지.
        private const float ChestBesideRange = 3f;

        // 작업대를 열 때 같이 띄울 상자: 작업대 가까이 있고, 상자 창이 멀어서 바로 닫히지 않을 만큼 나와도 가까운 것 중 작업대에 가장 가까운 것.
        // E로 상자를 열 때(StorageChest.Nearest)처럼 1.4m 안·바라보는 쪽을 요구하면, 작업대를 보고 서 있을 때 옆 상자를 못 찾는다(12-18).
        internal static StorageChest ChestBeside(Workbench bench, Vector3 person)
        {
            StorageChest best = null;
            float bestGap = ChestBesideRange;
            foreach (var chest in StorageChest.All)
            {
                if (chest == null || !chest.isActiveAndEnabled || chest.DistanceTo(person) > CloseRange) continue;
                float gap = chest.DistanceTo(bench.transform.position);
                if (gap > bestGap) continue;
                bestGap = gap;
                best = chest;
            }
            return best;
        }

        private void Close()
        {
            if (ReferenceEquals(_bench, null)) return;
            _bench = null;
            if (_window != null) _window.CloseWorkbench();
        }
    }
}

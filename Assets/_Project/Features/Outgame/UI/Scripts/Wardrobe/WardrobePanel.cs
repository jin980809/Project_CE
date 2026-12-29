using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 대기실의 옷 고르기 창. 부위마다 한 줄씩 고를 수 있는 옷을 늘어놓고, 누르면 바로 갈아입는다(WardrobeStep).
    /// 오른쪽 지도 자리 위에 떠서, 왼쪽에 선 캐릭터를 보면서 고를 수 있다.
    /// </summary>
    public sealed class WardrobePanel : MonoBehaviour
    {
        [Tooltip("부위별 칸이 들어갈 줄. 순서 = CosmeticPart")]
        [SerializeField] private RectTransform[] _rows;
        [SerializeField] private CosmeticCell _template;
        [SerializeField] private Text _status;
        [SerializeField] private Button _close;

        private readonly List<CosmeticCell> _cells = new List<CosmeticCell>();
        private OutgameFlow _flow;

        // 5번 자리 왼쪽 끝(-30)까지 비는 가로 위치. 창 너비는 900.
        private const float LeftX = -485f;
        private float? _homeX;

        /// <summary>고를 옷이 있는지. 옷 목록 에셋이 없으면 false라서 여는 버튼을 숨긴다.</summary>
        public bool HasOptions => _cells.Count > 0;

        public void Bind(OutgameFlow flow)
        {
            _flow = flow;
            _close.onClick.AddListener(() => Open(false));
            Open(false);

            var catalog = CosmeticCatalog.Current;
            if (catalog == null)
            {
                Debug.LogWarning("[Outgame] 옷 목록이 없어 옷 고르기를 숨깁니다. 메뉴 ProjectCE/Cosmetics/옷 색상 머터리얼 만들기를 실행하세요.");
                return;
            }

            for (var i = 0; i < _rows.Length; i++)
            {
                var part = (CosmeticPart)i;
                foreach (var option in catalog.For(part))
                {
                    if (Souvenirs.ShopOnly(part, option.Id)) continue;
                    var cell = Instantiate(_template, _rows[i]);
                    cell.gameObject.SetActive(true);
                    cell.Init(option, () => _flow.Wardrobe.Choose(part, option.Id));
                    _cells.Add(cell);
                }
            }
        }

        /// <summary>내 자리가 창이 뜨는 오른쪽이면 창을 왼쪽으로 옮긴다. 갈아입는 내 캐릭터가 창에 가리지 않게.</summary>
        public void KeepClearOf(int seat)
        {
            var rect = (RectTransform)transform;
            _homeX ??= rect.anchoredPosition.x;
            var covered = LobbySeatLayout.X(seat) > 0f;
            rect.anchoredPosition = new Vector2(covered ? LeftX : _homeX.Value, rect.anchoredPosition.y);
        }

        public void Toggle() => Open(!gameObject.activeSelf);

        public void Open(bool open)
        {
            if (gameObject.activeSelf != open)
            {
                gameObject.SetActive(open);
            }
        }

        public void Refresh()
        {
            var look = _flow.Wardrobe.Look;
            foreach (var cell in _cells)
            {
                var part = cell.Option.Part;
                var id = look.Get(part);
                // 목록에서 빠진 옷을 저장해 둔 계정은 기본 옷으로 보이므로 표시도 기본 옷에 한다.
                var shown = CosmeticCatalog.Current.Find(part, id) != null ? id : "";
                cell.SetWorn(cell.Option.Id == shown);
            }

            _status.text = _flow.Wardrobe.SaveFailed
                ? "저장하지 못했어요. 옷을 다시 누르면 저장해요."
                : "고르면 바로 갈아입고 저장돼요. 능력치는 바뀌지 않아요.";
        }
    }
}

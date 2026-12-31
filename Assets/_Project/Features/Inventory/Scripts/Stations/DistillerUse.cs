using ProjectCE.Core;
using ProjectCE.Shared.UI;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 정제기 앞에서 E(12-31 사용자, 전용 창 없음). 바닷물·연못 물을 들고 누르면 위 항아리에 붓고,
    /// 물이 다 떨어진 뒤 빈 그릇·코코넛 껍데기·물통을 들고 누르면 아래 그릇의 정제수를 옮겨 담는다.
    /// 지금 할 수 없을 때도 동그란 E 옆에 상태를 적고, 누르면 무엇이 필요한지 알린다.
    /// 플레이어에 InventoryWindow가 붙인다. 규칙은 ProcessStation.Still.cs.
    /// </summary>
    public sealed class DistillerUse : MonoBehaviour
    {
        private const float TapSeconds = .35f;

        private readonly InteractOffer _offer = new InteractOffer(InteractKind.Facility);
        private readonly OutlineMarker _outline = new OutlineMarker();
        private PlayerInventory _bag;
        private IHeldItem _held;
        private IConstructionWorker _worker;
        private ProcessStation _near;
        private float _pressedAt = -1f;

        // 지금 E가 향한 정제기. E가 다른 것 몫이면 null.
        private ProcessStation Offered => _near != null && _offer.Wins ? _near : null;

        private ResourceType? Held => _held != null && _held.TryGetHeld(out var type) ? type : (ResourceType?)null;

        private void Awake()
        {
            _bag = GetComponent<PlayerInventory>();
            _held = GetComponent<IHeldItem>();
            _worker = GetComponent<IConstructionWorker>();
        }

        private void OnDisable()
        {
            _near = null;
            _outline.Clear();
        }

        private void Update()
        {
            _held ??= GetComponent<IHeldItem>();
            _worker ??= GetComponent<IConstructionWorker>();
            _near = null;
            if (!PlayerFocus.InteractTaken && !(_worker != null && _worker.IsBusy)) _near = Nearest(transform.position);
            if (_near != null) _offer.Show(_near.Position);
            if (GameKeys.Pressed(GameAction.Interact)) _pressedAt = Time.unscaledTime;
            if (!GameKeys.Released(GameAction.Interact) || _pressedAt < 0f) return;
            bool tap = Time.unscaledTime - _pressedAt <= TapSeconds;
            _pressedAt = -1f;
            if (tap && Offered != null) Use(_near);
        }

        private void LateUpdate()
        {
            var station = Offered;
            _outline.Set(station == null ? null : station.OutlineBody);
        }

        private static ProcessStation Nearest(Vector3 position)
        {
            ProcessStation best = null;
            var pick = new InteractPick();
            foreach (var distiller in Distiller.All)
            {
                var station = distiller != null ? distiller.Station : null;
                if (station == null || !station.isActiveAndEnabled) continue;
                float gap = station.DistanceTo(position);
                if (gap > station.UseRange || !InteractFacing.Faces(position, station.Position, gap)) continue;
                if (pick.Take(station.Position, gap)) best = station;
            }
            return best;
        }

        private void Use(ProcessStation station)
        {
            if (_bag == null) return;
            if (!(Held is ResourceType held) || !station.CanPutStill(held))
            {
                GameNotice.Post(station.StillReady ? "빈 그릇을 들고 정제수를 담아 주세요"
                    : station.StillWorking ? "정제하는 중이에요. 위의 물이 다 떨어지면 담을 수 있어요"
                    : "바닷물이나 연못 물을 들고 부어 주세요");
                return;
            }
            var cost = new[] { new ResourceCost(held, 1) };
            // 담은 물이 들어갈 자리가 없으면 그대로 두고 알리기만 한다.
            var got = station.StillReady ? WaterVessels.Fill(held, ResourceType.PureWater) : WaterVessels.Empty(held);
            if (!_bag.FitsAfterSpending(cost, got, 1))
            {
                GameNotice.Post("가방이 가득 찼어요");
                return;
            }
            if (!_bag.TrySpend(cost, null)) return;
            // 멀티: 가방에서 먼저 빼고 방장에게 맡긴다. 돌려받을 그릇과 정제수, 못 넣은 것은 방장이 보낸다.
            if (ProcessStation.Net != null)
            {
                ProcessStation.Net.RequestPut(station, held, 1);
                return;
            }
            if (station.Put(held, 1) <= 0)
            {
                StorageChest.GiveToLocal(held, 1);
                return;
            }
            foreach (var back in station.GivenBack)
            {
                StorageChest.GiveToLocal(back.Type, back.Amount);
                if (!WaterVessels.IsEmptyVessel(back.Type)) GameNotice.Post("+" + ResourceTypeNames.Korean(back.Type) + " " + back.Amount);
            }
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || GameUi.Covered) return;
            var station = Offered;
            if (station != null) GameUi.WorldKey(station.OutlineBody.transform, label: Label(station));
        }

        private string Label(ProcessStation station)
        {
            bool can = Held is ResourceType held && station.CanPutStill(held);
            if (station.StillReady) return can ? "정제수 담기" : "정제수 · 빈 그릇 필요";
            if (station.StillWorking) return "정제하는 중";
            return can ? "물 붓기" : "정제기 · 물 필요";
        }
    }
}

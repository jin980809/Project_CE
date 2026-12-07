using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 바닥 재료 줍기와 버리기(기획서 5장, I-05).
    /// - 반경 2m 안의 바닥 재료(GroundItem)를 끌어당겨 가방에 넣는다. 통째로 들어가지 않으면 바닥에 남는다.
    /// - 내가 가방에서 버린 것은 3초 동안 나에게만 자동 줍기가 안 된다.
    /// 채집(C-01, ResourceGatherer)과 나눈 이유: 인벤토리 합의서(docs/INVENTORY_INTERFACE.md 4장)에서 줍기는 인벤토리 담당(I-05) 쪽으로 넘기기로 했다.
    /// 채집은 바닥에 떨구기까지만 하고, 가방에 넣는 일은 여기서만 한다. IInventory가 들어오면 이 파일만 바꾸면 된다.
    /// ResourceGatherer가 같은 오브젝트에 자동으로 붙이므로 씬·프리팹에 따로 넣지 않아도 된다.
    /// </summary>
    public sealed class GroundItemPicker : MonoBehaviour
    {
        [SerializeField, Min(.5f)] private float _autoPickupRadius = 2f;
        [SerializeField, Min(0)] private float _dropBlockSeconds = 3f;
        private IResourceStore _inventory;
        private ICraftWorker _crafter;
        private string _message;
        private float _messageUntil;
        private float _fullWarnAt;
        // 잠깐 사이에 주운 것을 "나무 +3"처럼 묶어서 보여 줍니다.
        private ResourceType _gainType;
        private int _gainAmount;

        /// <summary>줍기·버리기 알림("나무 +3", "가방이 가득 찼어요"). 보여 줄 게 없으면 null.</summary>
        public string Message => Time.unscaledTime < _messageUntil ? _message : null;

        public void Init(IResourceStore inventory, object worker)
        {
            _inventory = inventory;
            _crafter = worker as ICraftWorker;
        }

        private void Update()
        {
            if (_inventory == null) return;
            // 죽어 있는 동안은 줍지 않는다(죽은 자리에 쏟은 가방을 그 자리에서 바로 다시 줍지 않게).
            if (_crafter != null && _crafter.IsDown) return;
            AutoPickup();
        }

        /// <summary>가방의 한 칸을 통째로 앞쪽 바닥에 버립니다. 잠깐 동안은 내가 다시 줍지 않습니다.</summary>
        public void DropSlot(PlayerInventory inventory, int index)
        {
            var slot = inventory.TakeSlot(index);
            if (slot.Empty) return;
            var forward = transform.forward;
            GroundItem.Spawn(slot.Type, slot.Count, transform.position + forward * .5f + Vector3.up,
                forward * 2.2f + Vector3.up * 2, this, _dropBlockSeconds);
            ShowMessage(ResourceTypeNames.Korean(slot.Type) + " " + slot.Count + "개를 버렸어요");
        }

        // 반경 안의 바닥 재료를 끌어당기고, 도착한 것을 가방에 넣습니다.
        private void AutoPickup()
        {
            var items = GroundItem.All;
            Vector3 position = transform.position;
            float radiusSq = _autoPickupRadius * _autoPickupRadius;
            bool blockedByFull = false;
            for (int i = items.Count - 1; i >= 0; i--)
            {
                var item = items[i];
                if (item.Arrived)
                {
                    int added = _inventory.Add(item.Type, item.Amount);
                    if (added > 0) NoteGain(item.Type, added);
                    // 날아오는 사이 가방이 찼으면 남은 것을 발밑에 다시 떨어뜨립니다(인벤토리는 떨구지 않는다는 합의 3-3).
                    if (added < item.Amount)
                        GroundItem.Spawn(item.Type, item.Amount - added, position + Vector3.up, Vector3.up * 2);
                    Destroy(item.gameObject);
                    continue;
                }
                if (!item.Ready || item.BlockedFor(this)) continue;
                var delta = item.transform.position - position;
                if (Mathf.Abs(delta.y) > 2f || delta.x * delta.x + delta.z * delta.z > radiusSq) continue;
                // 통째로 들어가지 않으면 줍지 않고 바닥에 둡니다.
                if (_inventory.SpaceFor(item.Type) < item.Amount)
                {
                    blockedByFull = true;
                    continue;
                }
                item.FlyTo(transform);
            }
            if (blockedByFull && Time.unscaledTime >= _fullWarnAt)
            {
                _fullWarnAt = Time.unscaledTime + 3f;
                ShowMessage("가방이 가득 찼어요");
            }
        }

        private void NoteGain(ResourceType type, int amount)
        {
            if (Time.unscaledTime >= _messageUntil || type != _gainType) _gainAmount = 0;
            _gainType = type;
            _gainAmount += amount;
            ShowMessage(ResourceTypeNames.Korean(type) + " +" + _gainAmount);
        }

        private void ShowMessage(string message)
        {
            _message = message;
            _messageUntil = Time.unscaledTime + 1.5f;
        }
    }
}

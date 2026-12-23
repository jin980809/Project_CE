using ProjectCE.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Construction
{
    // 문 여닫기(12-10). 문(BoardDoor) 가까이에서 문 쪽을 보고 E를 누르면 열거나 닫는다. 열 때는 나와 반대쪽으로.
    // 안내는 회수 안내 줄에 "[E] 문 열기"로 붙인다. 문이 E 대상으로 골라졌을 때만(InteractArbiter) 쓴다.
    public partial class ConstructionController
    {
        // 문 가장자리까지 이 거리(m) 안이고, 대략 문 쪽을 보고 있어야 한다.
        private const float DoorReach = 1.8f;
        private BoardDoor _nearDoor;
        private readonly InteractOffer _doorOffer = new InteractOffer(InteractKind.Facility);
        // E로 여닫을 문에 흰 테두리(12-11).
        private readonly OutlineMarker _doorOutline = new OutlineMarker();

        private void UpdateDoor(Keyboard keyboard, bool free)
        {
            _nearDoor = free && !PlayerFocus.InteractTaken ? FindDoor() : null;
            if (_nearDoor != null) _doorOffer.Show(_nearDoor.transform.position);
            if (!_doorOffer.Wins) _nearDoor = null;
            // 도끼로 해체하려고 보는 문은 빨간 윤곽만 보이게 흰 선을 뺀다.
            bool removing = _nearDoor != null && _reclaimOther == _nearDoor.Board;
            _doorOutline.Set(_nearDoor != null && !removing ? _nearDoor.gameObject : null);
            if (_nearDoor == null || !GameKeys.Pressed(GameAction.Interact)) return;
            _nearDoor.Toggle(_worker.WorkerTransform.position);
        }

        private BoardDoor FindDoor()
        {
            var me = _worker.WorkerTransform;
            var position = me.position;
            BoardDoor best = null;
            var pick = new InteractPick();
            foreach (var door in BoardDoor.All)
            {
                if (door == null || door.Board == null) continue;
                float gap = door.Board.DistanceTo(position);
                if (gap >= DoorReach) continue;
                // 문 쪽을 보고 있을 때만(뒤에 있는 문을 실수로 여닫지 않게). 다른 E 대상과 같은 정면 판정(12-11, Core InteractFacing).
                if (!InteractFacing.Faces(position, door.transform.position, gap)) continue;
                if (pick.Take(door.transform.position, gap)) best = door;
            }
            return best;
        }

        private string DoorHint => _nearDoor == null ? null : _nearDoor.IsOpen ? "[E] 문 닫기" : "[E] 문 열기";
    }
}

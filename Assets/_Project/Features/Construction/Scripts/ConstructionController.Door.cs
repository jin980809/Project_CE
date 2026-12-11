using ProjectCE.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.Construction
{
    // 문 여닫기(12-10). 문(BoardDoor) 가까이에서 문 쪽을 보고 E를 누르면 열거나 닫는다. 열 때는 나와 반대쪽으로.
    // 안내는 회수 안내 줄에 "[E] 문 열기"로 붙인다. 연료통처럼 E를 먼저 가져간 기능이 있으면(PlayerFocus.InteractTaken) 쓰지 않는다.
    public partial class ConstructionController
    {
        // 문 가장자리까지 이 거리(m) 안이고, 대략 문 쪽을 보고 있어야 한다.
        private const float DoorReach = 1.8f;
        private BoardDoor _nearDoor;
        // E로 여닫을 문에 흰 테두리(12-11).
        private readonly OutlineMarker _doorOutline = new OutlineMarker();

        private void UpdateDoor(Keyboard keyboard, bool free)
        {
            _nearDoor = free && !PlayerFocus.InteractTaken ? FindDoor() : null;
            _doorOutline.Set(_nearDoor != null ? _nearDoor.gameObject : null);
            if (_nearDoor == null || !keyboard.eKey.wasPressedThisFrame) return;
            _nearDoor.Toggle(_worker.WorkerTransform.position);
        }

        private BoardDoor FindDoor()
        {
            var me = _worker.WorkerTransform;
            var position = me.position;
            var forward = me.forward;
            forward.y = 0f;
            BoardDoor best = null;
            float bestGap = DoorReach;
            foreach (var door in BoardDoor.All)
            {
                if (door == null || door.Board == null) continue;
                float gap = door.Board.DistanceTo(position);
                if (gap >= bestGap) continue;
                // 바로 붙어 있지 않으면 문 쪽을 보고 있을 때만(뒤에 있는 문을 실수로 여닫지 않게).
                var toward = door.transform.position - position;
                toward.y = 0f;
                if (gap > .6f && Vector3.Dot(forward.normalized, toward.normalized) < .2f) continue;
                bestGap = gap;
                best = door;
            }
            return best;
        }

        private string DoorHint => _nearDoor == null ? null : _nearDoor.IsOpen ? "[E] 문 닫기" : "[E] 문 열기";
    }
}

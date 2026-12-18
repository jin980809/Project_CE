#if UNITY_EDITOR
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 테스트용 바로 이동(에디터 메뉴 ProjectCE > Test > 구조물 이동). 빌드에는 들어가지 않는다.
    public sealed partial class IslandField
    {
        /// <summary>내 생존자를 point에 세우고 lookAt을 보게 한다. 옮길 수 없는 상태면 false와 이유.</summary>
        public bool DebugTravel(Vector3 point, Vector3 lookAt, out string reason)
        {
            reason = null;
            if (_player == null || body == null) reason = "생존자가 아직 준비되지 않았습니다.";
            else if (Health.Fainted) reason = "기절한 동안에는 이동할 수 없습니다.";
            else if (Climbing) reason = "사다리에서 내려온 뒤 이동하세요.";
            else if (Rafting) reason = "뗏목에서 내린 뒤 이동하세요.";
            else if (Resting) reason = "일어난 뒤 이동하세요.";
            if (reason != null) return false;
            var ahead = lookAt - point;
            ahead.y = 0f;
            knock = Vector3.zero;
            TeleportPlayer(point);
            // 멀티 참가자면 방장이 믿는 위치가 초당 9m씩만 따라와 그동안 연료통 내려놓기·채집 등이 거절된다.
            // 로컬 멀티(NetworkSurvivor)가 이 숫자가 바뀐 것을 보고 방장에게 알린다.
            DebugTravelCount++;
            if (ahead.sqrMagnitude > .01f) _player.rotation = Quaternion.LookRotation(ahead);
            // 수백 m를 카메라가 미끄러지듯 따라가지 않게 바로 붙인다.
            snapCamera = true;
            return true;
        }

        /// <summary>테스트 이동을 한 횟수. 바뀌면 순간이동한 것이다.</summary>
        public int DebugTravelCount { get; private set; }

        /// <summary>내 생존자의 지금 자리(돌아가기용).</summary>
        public Vector3 DebugPosition => _player != null ? _player.position : default;
    }
}
#endif

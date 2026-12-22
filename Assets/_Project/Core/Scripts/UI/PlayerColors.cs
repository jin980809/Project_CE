using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 사람을 구분하는 색(말풍선 채팅 제안서 12-22). 방장이 들어온 순서대로 남은 번호를 준다. 머리 위 닉네임, 말풍선 이름표, 플레이어 목록이 같이 쓴다.
    /// 초록(풀밭에 묻힘)과 빨강(위험·체력으로 보임)은 쓰지 않는다.
    /// </summary>
    public static class PlayerColors
    {
        // 한 방 최대 인원(RoomLimits.MaxPlayers)만큼 있어야 겹치지 않는다.
        private static readonly Color32[] Colors =
        {
            new Color32(0x5B, 0xC0, 0xFF, 255), // 하늘
            new Color32(0xFF, 0x9A, 0x3C, 255), // 주황
            new Color32(0xFF, 0xE1, 0x4D, 255), // 노랑
            new Color32(0xFF, 0x8F, 0xC7, 255), // 분홍
            new Color32(0xB7, 0x9C, 0xFF, 255), // 보라
            new Color32(0xFF, 0xFF, 0xFF, 255), // 흰색
        };

        public static Color Get(int index) => Colors[Mathf.Abs(index) % Colors.Length];
    }
}

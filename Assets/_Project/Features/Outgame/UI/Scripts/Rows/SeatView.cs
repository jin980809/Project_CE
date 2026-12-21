using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 대기실 자리 하나(와이어프레임 5p): 위에 닉네임과 상태(방장 / 준비완료 / 준비 중), 가운데는 뒤에 선 캐릭터(LobbyCharacters)가 보이는 빈 곳, 아래 자리 번호.
    /// 비어 있으면 "빈 자리"만 보인다.
    /// </summary>
    public sealed class SeatView : MonoBehaviour
    {
        // 12-21: 상태 칸이 작은 주황 판자 그림이 되어 색은 판자에 곱하는 밝기다. 방장·준비완료는 밝은 판자, 준비 중은 어둡게 바랜 판자에 옅은 글씨.
        private static readonly Color Strong = Color.white;
        private static readonly Color StrongText = new Color(.24f, .16f, .08f, 1f);
        private static readonly Color Weak = new Color(.62f, .6f, .56f, .9f);
        private static readonly Color WeakText = new Color(.24f, .16f, .08f, .6f);

        [SerializeField] private GameObject _filled;
        [SerializeField] private GameObject _empty;
        [SerializeField] private Text _name;
        [SerializeField] private Image _badge;
        [SerializeField] private Text _badgeText;
        [SerializeField] private Text _number;

        public void Set(RoomMember member, bool isMe, int seat)
        {
            Show(true, seat);
            // 12-21 피드백: 내 자리도 "나 (방장)" 대신 실제 닉네임을 보인다(방장 여부는 아래 상태 판자가 알려 줌).
            var name = string.IsNullOrEmpty(member.Nickname) && isMe ? "나" : member.Nickname;
            Write(_name, name);
            var strong = member.IsHost || member.Ready;
            Write(_badgeText, member.IsHost ? "방장" : member.Ready ? "준비완료" : "준비 중");
            if (_badge != null)
            {
                _badge.color = strong ? Strong : Weak;
            }

            if (_badgeText != null)
            {
                _badgeText.color = strong ? StrongText : WeakText;
            }
        }

        public void SetEmpty(int seat) => Show(false, seat);

        private void Show(bool filled, int seat)
        {
            if (_filled != null)
            {
                _filled.SetActive(filled);
            }

            if (_empty != null)
            {
                _empty.SetActive(!filled);
            }

            Write(_number, filled ? seat.ToString() : "");
        }

        private static void Write(Text label, string text)
        {
            if (label != null)
            {
                label.text = text;
            }
        }
    }
}

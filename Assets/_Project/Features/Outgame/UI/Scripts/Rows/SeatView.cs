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
        // 원래 아웃게임 색: 방장·준비완료는 강조(금색), 준비 중은 어두운 칸
        private static readonly Color Strong = new Color(.93f, .76f, .42f, 1f);
        private static readonly Color StrongText = new Color(.12f, .09f, .04f, 1f);
        private static readonly Color Weak = new Color(.11f, .15f, .14f, 1f);
        private static readonly Color WeakText = new Color(1f, 1f, 1f, .55f);

        [SerializeField] private GameObject _filled;
        [SerializeField] private GameObject _empty;
        [SerializeField] private Text _name;
        [SerializeField] private Image _badge;
        [SerializeField] private Text _badgeText;
        [SerializeField] private Text _number;

        public void Set(RoomMember member, bool isMe, int seat)
        {
            Show(true, seat);
            var name = member.Nickname;
            if (isMe)
            {
                name = member.IsHost ? "나 (방장)" : "나";
            }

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

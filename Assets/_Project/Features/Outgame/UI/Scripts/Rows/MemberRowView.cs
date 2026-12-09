using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>대기실 참가자 한 줄: 닉네임, 방장 표시, 준비 상태.</summary>
    public sealed class MemberRowView : MonoBehaviour
    {
        [SerializeField] private Text _name;
        [SerializeField] private GameObject _hostBadge;
        [SerializeField] private Text _state;

        public void Set(RoomMember member)
        {
            if (_name != null)
            {
                _name.text = member.Nickname;
            }

            if (_hostBadge != null)
            {
                _hostBadge.SetActive(member.IsHost);
            }

            if (_state != null)
            {
                _state.text = member.IsHost ? "" : member.Ready ? "준비 완료" : "준비 중";
                _state.color = member.Ready ? new Color(.55f, .9f, .6f, 1f) : new Color(1f, 1f, 1f, .55f);
            }
        }
    }
}

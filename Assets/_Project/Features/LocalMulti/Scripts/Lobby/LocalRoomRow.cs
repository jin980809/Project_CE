using System;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>방 찾기 목록의 한 줄: 방 이름, 방장·인원, 참가 버튼. 빌더가 만든 템플릿을 복제해서 쓴다.</summary>
    public sealed class LocalRoomRow : MonoBehaviour
    {
        [SerializeField] private Text _name;
        [SerializeField] private Text _detail;
        [SerializeField] private Button _join;

        private Action _onJoin;

        private void Awake()
        {
            if (_join != null) _join.onClick.AddListener(() => _onJoin?.Invoke());
        }

        public void Show(string roomName, string detail, Action onJoin)
        {
            if (_name != null) _name.text = roomName;
            if (_detail != null) _detail.text = detail;
            _onJoin = onJoin;
        }

        public void SetInteractable(bool interactable)
        {
            if (_join != null) _join.interactable = interactable;
        }
    }
}

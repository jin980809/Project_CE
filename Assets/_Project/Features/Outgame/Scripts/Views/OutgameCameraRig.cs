using UnityEngine;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 아웃게임 배경 카메라. 대기실(과 섬으로 넘어가는 중)에서는 대기실 자리, 나머지 화면에서는 타이틀 자리로 부드럽게 옮긴다.
    /// 대기실 자리는 캐릭터가 설 땅(LobbyStage)을 비춘다. 거기에 캐릭터를 세우는 것은 LobbyCharacters(데바데 로비처럼).
    /// 자리(Transform)는 구워 둔 타이틀 배경 프리팹 안에 있다(메뉴 ProjectCE/Outgame/Bake Title Backdrop).
    /// </summary>
    public sealed class OutgameCameraRig : MonoBehaviour
    {
        [SerializeField] private OutgameFlow _flow;
        [SerializeField] private Transform _titlePose;
        [SerializeField] private Transform _lobbyPose;
        [Tooltip("대기실 자리 4칸의 설 자리. 순서 = 자리 번호")]
        [SerializeField] private Transform[] _lobbySpots;
        [Tooltip("자리를 옮기는 데 걸리는 시간(초)")]
        [SerializeField, Min(0f)] private float _moveSeconds = .8f;

        private Transform _target;
        private Vector3 _velocity;

        /// <summary>대기실 자리(0부터)의 설 자리. 캐릭터 모델을 세울 때 쓴다. 없으면 null.</summary>
        public Transform LobbySpot(int seat) =>
            _lobbySpots != null && seat >= 0 && seat < _lobbySpots.Length ? _lobbySpots[seat] : null;

        private void OnEnable()
        {
            if (_flow != null)
            {
                _flow.Changed += OnChanged;
            }

            _target = PoseFor(_flow != null ? _flow.Current : OutgameStep.Login);
            Snap();
        }

        private void OnDisable()
        {
            if (_flow != null)
            {
                _flow.Changed -= OnChanged;
            }
        }

        private void OnChanged() => _target = PoseFor(_flow.Current);

        private Transform PoseFor(OutgameStep step)
        {
            var lobby = step == OutgameStep.WaitingRoom || step == OutgameStep.InGame;
            return lobby && _lobbyPose != null ? _lobbyPose : _titlePose;
        }

        private void Snap()
        {
            if (_target != null)
            {
                transform.SetPositionAndRotation(_target.position, _target.rotation);
            }
        }

        private void LateUpdate()
        {
            if (_target == null)
            {
                return;
            }

            if (_moveSeconds <= 0f)
            {
                Snap();
                return;
            }

            var position = Vector3.SmoothDamp(transform.position, _target.position, ref _velocity, _moveSeconds * .5f);
            var t = 1f - Mathf.Exp(-6f / _moveSeconds * Time.unscaledDeltaTime);
            transform.SetPositionAndRotation(position, Quaternion.Slerp(transform.rotation, _target.rotation, t));
        }
    }
}

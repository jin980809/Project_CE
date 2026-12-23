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
        [Tooltip("대기실 자리의 설 자리. 순서 = 자리 번호. 최대 인원보다 적으면 실행할 때 늘린다")]
        [SerializeField] private Transform[] _lobbySpots;
        [Tooltip("자리를 옮기는 데 걸리는 시간(초)")]
        [SerializeField, Min(0f)] private float _moveSeconds = .8f;

        private Transform _target;
        private Vector3 _velocity;

        /// <summary>대기실 자리(0부터)의 설 자리. 캐릭터 모델을 세울 때 쓴다. 없으면 null.</summary>
        public Transform LobbySpot(int seat) =>
            _lobbySpots != null && seat >= 0 && seat < _lobbySpots.Length ? _lobbySpots[seat] : null;

        /// <summary>타이틀 배경과 이 카메라를 켜고 끈다. 대기실로 선착장 씬을 겹쳐 여는 동안 끈다(OutgameDock).</summary>
        public void Show(bool on)
        {
            if (_titlePose != null)
            {
                _titlePose.root.gameObject.SetActive(on);
            }

            gameObject.SetActive(on);
        }

        private void Awake() => ExtendSpots();

        // 배경 프리팹이 4자리로 구워져 있으면 같은 줄을 옆으로 이어 최대 인원만큼 만든다.
        // 간격도 함께 좁혀야 화면의 자리 칸과 맞아서, 있던 자리도 새로 계산한다. 6자리로 다시 구우면 아무것도 하지 않는다.
        private void ExtendSpots()
        {
            var baked = _lobbySpots != null ? _lobbySpots.Length : 0;
            if (baked < 2 || baked >= LobbySeatLayout.Count || _lobbySpots[0] == null || _lobbySpots[baked - 1] == null)
            {
                return;
            }

            var first = _lobbySpots[0];
            var last = _lobbySpots[baked - 1];
            var terrain = first.root.GetComponentInChildren<Terrain>();
            var spots = new Transform[LobbySeatLayout.Count];
            for (var i = 0; i < spots.Length; i++)
            {
                var ratio = LobbySeatLayout.BakedRatio(i, baked);
                var point = Vector3.LerpUnclamped(first.position, last.position, ratio);
                if (terrain != null)
                {
                    point.y = terrain.SampleHeight(point) + terrain.transform.position.y;
                }

                var spot = new GameObject($"Seat{i + 1}").transform;
                spot.SetParent(first.parent, false);
                var facing = _lobbyPose != null ? _lobbyPose.position - point : first.forward;
                facing.y = 0f;
                spot.SetPositionAndRotation(point, facing.sqrMagnitude > .01f ? Quaternion.LookRotation(facing) : first.rotation);
                spots[i] = spot;
            }

            _lobbySpots = spots;
        }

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

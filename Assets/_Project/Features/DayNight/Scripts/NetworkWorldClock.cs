using Mirror;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.DayNight
{
    /// <summary>
    /// 섬 시간 동기화(B-03). 호스트가 시간의 기준이고, 참가자는 호스트가 보내는 일차·시각으로 WorldClock을 맞춥니다.
    /// 참가자도 DayNightCycle이 그 사이 시간을 스스로 흘리므로, 여기서는 가끔(기본 1초) 어긋남만 바로잡습니다.
    /// 네트워크 기반(B-04)이 들어오면 NetworkIdentity와 함께 씬의 네트워크 오브젝트에 붙입니다. 아직 싱글 테스트만 하므로 테스트 씬에는 넣지 않았습니다.
    /// </summary>
    public sealed class NetworkWorldClock : NetworkBehaviour
    {
        [Tooltip("호스트가 시각을 보내는 간격(초). 아침·밤이 바뀔 때는 바로 보냅니다.")]
        [SerializeField, Min(.1f)] private float _sendInterval = 1f;

        [SyncVar] private int _day = 1;
        [SyncVar(hook = nameof(OnTimeChanged))] private float _time;

        private float _nextSendAt;
        private bool _wasNight;

        public override void OnStartServer()
        {
            WorldClock.IsAuthority = true;
            Send();
        }

        public override void OnStartClient()
        {
            // 호스트는 서버이기도 하므로 기준 그대로 둡니다.
            if (isServer) return;
            WorldClock.IsAuthority = false;
            Apply();
        }

        public override void OnStopClient()
        {
            if (!isServer) WorldClock.IsAuthority = true;
        }

        [ServerCallback]
        private void Update()
        {
            if (!WorldClock.Running) return;
            if (Time.unscaledTime < _nextSendAt && WorldClock.IsNight == _wasNight) return;
            Send();
        }

        [Server]
        private void Send()
        {
            _nextSendAt = Time.unscaledTime + _sendInterval;
            _wasNight = WorldClock.IsNight;
            _day = WorldClock.Day;
            _time = WorldClock.Time;
        }

        // SyncVar는 같은 메시지 안에서 선언 순서대로 들어오므로 _time 훅에서는 _day도 이미 새 값입니다.
        private void OnTimeChanged(float oldTime, float newTime)
        {
            if (!isServer) Apply();
        }

        private void Apply()
        {
            if (!WorldClock.Running) return;
            WorldClock.Sync(_day, _time);
        }
    }
}

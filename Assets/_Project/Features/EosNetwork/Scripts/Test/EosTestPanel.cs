using System;
using Mirror;
using UnityEngine;

namespace ProjectCE.Features.EosNetwork
{
    /// <summary>
    /// EOS P2P 연결 시험 화면(시험 씬 Scenes/Test/EosP2PTest 전용, 게임에서는 쓰지 않음).
    /// PC 두 대로: 한 쪽은 "방 열기" 후 내 주소를 복사해 전달, 다른 쪽은 주소를 붙여 넣고 "접속".
    /// 접속되면 왕복 시간(RTT)과 연결 방식이 보이고, "큰 메시지"로 조각 나눠 보내기가 되는지 확인한다.
    /// </summary>
    public sealed class EosTestPanel : MonoBehaviour
    {
        // 큰 메시지 시험: 이 크기를 보내고 받은 쪽이 크기와 합계를 돌려준다.
        public struct BigMessage : NetworkMessage
        {
            public byte[] Data;
        }

        public struct BigEcho : NetworkMessage
        {
            public int Size;
            public long Sum;
        }

        private string _address = "";
        private string _log = "";
        private int _bigSize = 300 * 1024;

        private void Start()
        {
            NetworkServer.RegisterHandler<BigMessage>(OnServerBig, false);
            NetworkClient.RegisterHandler<BigEcho>(OnClientEcho, false);
        }

        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(20, 20, 720, 600), GUI.skin.box);
            var eos = EosPlatform.Instance;
            GUILayout.Label($"EOS: {(eos != null ? eos.Status : "없음")}");
            GUILayout.BeginHorizontal();
            GUILayout.Label("내 주소: " + (eos != null ? eos.LocalAddress : ""), GUILayout.Width(560));
            if (GUILayout.Button("복사") && eos != null)
            {
                GUIUtility.systemCopyBuffer = eos.LocalAddress;
            }

            GUILayout.EndHorizontal();

            var manager = NetworkManager.singleton;
            if (!NetworkClient.active && !NetworkServer.active)
            {
                GUI.enabled = eos != null && eos.IsLoggedIn;
                if (GUILayout.Button("방 열기 (호스트)"))
                {
                    manager.StartHost();
                }

                GUILayout.BeginHorizontal();
                GUILayout.Label("방장 주소", GUILayout.Width(80));
                _address = GUILayout.TextField(_address, GUILayout.Width(460));
                if (GUILayout.Button("붙여넣기"))
                {
                    _address = GUIUtility.systemCopyBuffer.Trim();
                }

                GUILayout.EndHorizontal();
                if (GUILayout.Button("접속"))
                {
                    manager.networkAddress = _address.Trim();
                    manager.StartClient();
                }

                GUI.enabled = true;
            }
            else
            {
                GUILayout.Label(NetworkServer.active ? $"방장 · 참가자 {NetworkServer.connections.Count - 1}명" : NetworkClient.isConnected ? "참가 중" : "접속 중…");
                if (NetworkClient.isConnected && !NetworkServer.active)
                {
                    GUILayout.Label($"왕복 시간(RTT): {Math.Round(NetworkTime.rtt * 1000)}ms");
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("큰 메시지(바이트)", GUILayout.Width(120));
                    int.TryParse(GUILayout.TextField(_bigSize.ToString(), GUILayout.Width(120)), out _bigSize);
                    if (GUILayout.Button("보내기"))
                    {
                        SendBig();
                    }

                    GUILayout.EndHorizontal();
                }

                if (GUILayout.Button("끊기"))
                {
                    if (NetworkServer.active) manager.StopHost();
                    else manager.StopClient();
                }
            }

            GUILayout.Label(_log);
            GUILayout.EndArea();
        }

        private void SendBig()
        {
            var data = new byte[Mathf.Max(1, _bigSize)];
            new System.Random(1).NextBytes(data);
            NetworkClient.Send(new BigMessage { Data = data });
            _log = $"보냄: {data.Length}바이트, 합계 {Sum(data)}";
        }

        private void OnServerBig(NetworkConnectionToClient conn, BigMessage message)
        {
            conn.Send(new BigEcho { Size = message.Data.Length, Sum = Sum(message.Data) });
        }

        private void OnClientEcho(BigEcho echo)
        {
            _log += $"\n방장이 받음: {echo.Size}바이트, 합계 {echo.Sum}";
        }

        private static long Sum(byte[] data)
        {
            long sum = 0;
            foreach (var b in data) sum += b;
            return sum;
        }
    }
}

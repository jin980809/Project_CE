using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Mirror;
using ProjectCE.Features.WorldGen;
using UnityEngine;

namespace ProjectCE.Features.LocalMulti
{
    // 모든 PC에서 함께 켜고 끄기, 참가자 결과를 방장에게 모으기, 통신량 세기.
    public sealed partial class PerfRecorder
    {
        // 메시지 하나가 EOS 패킷 하나(약 1170바이트)에 들어가게 한다.
        private const int PartBytes = 900, MaxParts = 120;
        private const float ReportTimeout = 20f;
        private const string Title = "멀티 성능 기록";

        private sealed class Incoming
        {
            public string Name;
            public bool SamePc;
            public int Next, Count;
            public readonly List<byte> Data = new List<byte>();
            public string Text;
        }

        // 기록하는 동안의 역할. 방이 닫힌 뒤에 결과를 만들 수도 있어 미리 적어 둔다.
        private bool _hosted;
        private int _slot;
        private Transport _transport;

        // 방장: 결과를 기다리는 참가자(연결 번호별).
        private readonly Dictionary<int, Incoming> _incoming = new Dictionary<int, Incoming>();
        private bool _waiting;
        private double _waitUntil;
        private string _own, _file;
        private readonly List<string> _roomFacts = new List<string>();

        // 참가자: 보내는 중인 결과.
        private byte[] _outgoing;
        private int _sent;

        public static void RegisterServerHandlers()
        {
            NetworkServer.ReplaceHandler<PerfMessages.ReportPart>((conn, msg) =>
            {
                if (Instance != null) Instance.OnReportPart(conn, msg);
            });
        }

        public static void RegisterClientHandlers()
        {
            // 이 도구가 꺼진 빌드(일반 빌드)에서도 처리기는 있어야 한다. 모르는 메시지를 받으면 Mirror가 접속을 끊는다.
            NetworkClient.ReplaceHandler<PerfMessages.Control>(msg =>
            {
                if (Instance != null && !NetworkServer.active) Instance.OnControl(msg);
            });
        }

        /// <summary>방장: 기록하는 중에 들어온 사람도 기록하게 한다.</summary>
        public static void SendSnapshot(NetworkConnectionToClient conn)
        {
            if (Instance != null && Instance.Recording) Instance.TellStart(conn);
        }

        private static string NameOf(NetworkConnectionToClient conn) => "참가자 " + LocalWorldSync.SlotOf(conn);

        // ---- 방장 ----

        private void StartAsHost()
        {
            _waiting = false;
            _incoming.Clear();
            _hosted = NetworkServer.active;
            _slot = 0;
            Begin(0f);
            if (!NetworkServer.active) return;
            foreach (var conn in NetworkServer.connections.Values)
                if (conn.isReady) TellStart(conn);
        }

        private void TellStart(NetworkConnectionToClient conn)
        {
            if (conn is LocalConnectionToClient) return;
            string address = conn.address ?? "";
            bool same = address.Contains("127.0.0.1") || address == "localhost" || address == "::1";
            _incoming[conn.connectionId] = new Incoming { Name = NameOf(conn), SamePc = same };
            conn.Send(new PerfMessages.Control { Recording = true, Elapsed = Elapsed });
        }

        private void FinishAsHost()
        {
            if (NetworkServer.active)
                foreach (var conn in NetworkServer.connections.Values)
                    if (_incoming.ContainsKey(conn.connectionId)) conn.Send(new PerfMessages.Control { Recording = false });
            Prepare();
            _own = End();
            _waiting = _incoming.Count > 0;
            _waitUntil = Time.realtimeSinceStartupAsDouble + ReportTimeout;
            if (!_waiting)
            {
                Done();
                return;
            }
            // 기다리는 동안 게임이 꺼져도 방장 것은 남게 먼저 한 번 저장한다.
            WriteFile();
            Toast($"기록을 끝냈습니다. 참가자 {_incoming.Count}명의 결과를 받는 중이니 방을 닫지 마세요.", ReportTimeout);
        }

        private void Prepare()
        {
            _file = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".md";
            _roomFacts.Clear();
            _roomFacts.Add($"시작 {_startedAt}, 끝난 때 {PerfLog.Clock(Elapsed)}");
            var world = IslandWorld.Current;
            if (world != null) _roomFacts.Add("섬 시드 " + world.Seed);
            if (_transport != null && (_hosted || _slot > 0)) _roomFacts.Add("연결 방식 " + _transport.GetType().Name);
        }

        private void OnReportPart(NetworkConnectionToClient conn, PerfMessages.ReportPart msg)
        {
            // 방장이 기록을 끝내고 기다리는 동안, 기록하라고 알린 사람 것만 차례대로 받는다.
            if (!_waiting || !_incoming.TryGetValue(conn.connectionId, out var from) || from.Text != null) return;
            if (msg.Data == null || msg.Data.Length == 0 || msg.Data.Length > PartBytes || msg.Count < 1 || msg.Count > MaxParts || msg.Index != from.Next) return;
            if (msg.Index == 0) from.Count = msg.Count;
            else if (msg.Count != from.Count) return;
            from.Data.AddRange(msg.Data);
            from.Next++;
            if (from.Next < from.Count) return;
            from.Text = Encoding.UTF8.GetString(from.Data.ToArray());
            if (_incoming.Values.All(i => i.Text != null)) Done();
        }

        private void WaitReports()
        {
            if (_waiting && (Time.realtimeSinceStartupAsDouble >= _waitUntil || !NetworkServer.active)) Done();
        }

        private void Done()
        {
            _waiting = false;
            string path = WriteFile();
            string people = _incoming.Count > 0 ? $"참가자 {_incoming.Values.Count(i => i.Text != null)}/{_incoming.Count}명 포함. " : "";
            Toast("성능 기록 완료. " + people + "결과를 클립보드에 복사했습니다.\n" + path);
        }

        private string WriteFile()
        {
            var packages = new List<string> { _own };
            var notes = new List<string>();
            foreach (var from in _incoming.Values.OrderBy(i => i.Name, StringComparer.Ordinal))
            {
                if (from.Text != null) packages.Add(from.Text);
                else notes.Add(from.Name + "의 결과를 받지 못함(중간에 나갔거나 이 도구가 꺼진 빌드). 그 PC의 Logs/MultiPerf에 따로 있을 수 있음");
                if (from.SamePc) notes.Add(from.Name + "는 방장과 같은 PC에서 실행. 서로 성능을 나눠 써서 실제보다 느리게 나옴");
            }
            string text = PerfLog.Merge(Title, _roomFacts, packages, notes);
            GUIUtility.systemCopyBuffer = text;
            return Save(_file, text);
        }

        // ---- 참가자 ----

        private void OnControl(PerfMessages.Control msg)
        {
            if (msg.Recording)
            {
                _outgoing = null;
                _hosted = false;
                _slot = LocalSession.Slot;
                Begin(Mathf.Max(0f, msg.Elapsed));
                Toast("방장이 성능 기록을 시작했습니다. 평소처럼 플레이하세요.", 6f);
                return;
            }
            if (!Recording) return;
            _outgoing = Encoding.UTF8.GetBytes(SaveOwn("이 PC의 결과만 있음. 모두 모인 파일은 방장 PC에 있다."));
            _sent = 0;
            Toast("성능 기록이 끝나 결과를 방장에게 보냅니다.", 6f);
        }

        // 한 프레임에 한 조각씩 보내 게임 통신을 밀어내지 않는다.
        private void SendReport()
        {
            if (_outgoing == null) return;
            int count = (_outgoing.Length + PartBytes - 1) / PartBytes;
            if (!NetworkClient.isConnected || count > MaxParts)
            {
                _outgoing = null;
                return;
            }
            int from = _sent * PartBytes;
            var data = new byte[Mathf.Min(PartBytes, _outgoing.Length - from)];
            Array.Copy(_outgoing, from, data, 0, data.Length);
            NetworkClient.Send(new PerfMessages.ReportPart { Index = _sent, Count = count, Data = data });
            if (++_sent >= count) _outgoing = null;
        }

        private string SaveOwn(string note)
        {
            Prepare();
            string own = End();
            // 한 PC에서 창을 여러 개 띄우면 같은 폴더에 같은 시각으로 저장되므로 자리 번호로 나눈다.
            Save(_slot > 0 ? _file.Replace(".md", "-p" + _slot + ".md") : _file, PerfLog.Merge(Title, _roomFacts, new[] { own }, new[] { note }));
            return own;
        }

        // 방이 닫히거나 게임이 꺼져 결과를 모을 수 없을 때.
        private void FinishAlone(string note)
        {
            SaveOwn(note);
            Toast(note + "\n" + Folder);
        }

        // ---- 통신 ----

        // 기록하는 동안 방을 열거나 나가는 것을 지켜본다.
        private void WatchSession()
        {
            if (_transport != Transport.active) ListenTransport(true);
            if (NetworkServer.active) _hosted = true;
            else if (_hosted) FinishAlone("방이 닫혀서 여기까지만 기록했다. 참가자 결과는 받지 못했다.");
            else if (_slot > 0 && !NetworkClient.active) FinishAlone("방에서 나와 여기까지만 기록했다.");
        }

        private void ListenTransport(bool on)
        {
            if (_transport != null)
            {
                _transport.OnServerDataSent -= OnServerSent;
                _transport.OnServerDataReceived -= OnServerReceived;
                _transport.OnClientDataSent -= OnClientSent;
                _transport.OnClientDataReceived -= OnClientReceived;
            }
            _transport = on ? Transport.active : null;
            if (_transport == null) return;
            _transport.OnServerDataSent += OnServerSent;
            _transport.OnServerDataReceived += OnServerReceived;
            _transport.OnClientDataSent += OnClientSent;
            _transport.OnClientDataReceived += OnClientReceived;
        }

        private void OnServerSent(int id, ArraySegment<byte> data, int channel) => Sent(data.Count);
        private void OnServerReceived(int id, ArraySegment<byte> data, int channel) => Received(data.Count);
        private void OnClientSent(ArraySegment<byte> data, int channel) => Sent(data.Count);
        private void OnClientReceived(ArraySegment<byte> data, int channel) => Received(data.Count);

        private void Sent(int bytes)
        {
            if (_log != null) _log.Now.SentBytes += bytes;
        }

        private void Received(int bytes)
        {
            if (_log != null) _log.Now.ReceivedBytes += bytes;
        }

        private void OnMessageOut(NetworkDiagnostics.MessageInfo info) => _log?.Message(info.message.GetType().Name, info.bytes, info.count, true);
        private void OnMessageIn(NetworkDiagnostics.MessageInfo info) => _log?.Message(info.message.GetType().Name, info.bytes, info.count, false);
    }
}

using System.Collections.Generic;
using Mirror;
using ProjectCE.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using Msg = ProjectCE.Features.LocalMulti.LocalMultiMessages;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 지도 공유(12-11 사용자 결정): 동료를 3m 안에서 바라보고 E를 2초 누르면 상대에게 "지도를 공유하시겠습니까?" 창이 뜬다.
    /// - 한쪽으로만: 누른 사람의 밝힌 곳 → 상대. 상대가 "예"를 누르면 자기 지도에 더하고, "아니오"면 버린다.
    /// - 보낸 사람에게는 상대가 받았는지 거절했는지 알려 준다.
    /// - 방장이 두 사람이 정말 가까운지(방장이 믿는 위치) 본 뒤 받는 사람에게 넘긴다. 답도 방장을 거쳐 보낸 사람에게 간다.
    /// - 받은 지도는 MapReveal에 더해지고, 받은 사람의 지도 보고(HostAuthority)로 섬 세이브에도 들어간다.
    /// </summary>
    public sealed class LocalMapSync : MonoBehaviour
    {
        private const float Reach = 3f;
        private const float HoldSeconds = 2f;
        // 화면 가운데에서 이 각도(도) 안에 동료 몸이 있으면 "보고 있다".
        private const float AimAngle = 18f;
        // 방장 판정은 위치가 늦게 오는 만큼 넉넉하게 본다.
        private const float HostReach = Reach + 3f;
        private const float NoticeSeconds = 3f;
        private const int MaxMapBytes = 64 * 1024;

        private static LocalMapSync _instance;

        private sealed class Offer
        {
            public uint Giver;
            public string From;
            public byte[] Map;
        }

        // 받은 공유 묻기(먼저 온 것부터 하나씩 묻는다). 같은 사람이 다시 보내면 새 지도로 바꾼다.
        private readonly List<Offer> _offers = new List<Offer>();
        // 묻는 창 때문에 커서를 켰는지(다른 창이 켠 커서를 함부로 끄지 않게).
        private bool _cursorOwned;

        private NetworkSurvivor _target;
        private NetworkSurvivor _holding;
        private float _held;
        // 한 번 보낸 뒤 E를 뗄 때까지는 다시 세지 않는다(누른 채로 계속 보내지 않게).
        private bool _waitRelease;
        private string _notice;
        private float _noticeUntil;
        private GUIStyle _text, _title, _button;
        private float _styleScale;

        private void Awake() => _instance = this;

        private void OnDestroy()
        {
            PlayerFocus.MapShareTargeted = false;
            if (_cursorOwned) PlayerFocus.CursorNeeded = false;
            if (_instance == this) _instance = null;
        }

        private void Update()
        {
            // 묻는 창이 떠 있는 동안 버튼을 누를 수 있게 커서를 보인다.
            if (_offers.Count > 0)
            {
                PlayerFocus.CursorNeeded = true;
                _cursorOwned = true;
            }
            else if (_cursorOwned)
            {
                PlayerFocus.CursorNeeded = false;
                _cursorOwned = false;
            }

            _target = _offers.Count > 0 ? null : FindTarget();
            PlayerFocus.MapShareTargeted = _target != null;
            var keys = Keyboard.current;
            bool down = keys != null && keys.eKey.isPressed;
            if (!down) _waitRelease = false;
            if (_target == null || !down || _waitRelease)
            {
                _holding = null;
                _held = 0f;
                return;
            }
            if (_holding != _target)
            {
                _holding = _target;
                _held = 0f;
            }
            _held += Time.deltaTime;
            if (_held < HoldSeconds) return;

            _waitRelease = true;
            _holding = null;
            _held = 0f;
            Share(_target);
        }

        // 3m 안에서 화면 가운데에 가장 가까운 동료. 커서를 쓰는 창이 열려 있거나 연료통을 들고 있으면 없음.
        private static NetworkSurvivor FindTarget()
        {
            var me = LocalIslandBootstrap.LocalSurvivor;
            var cam = Camera.main;
            if (me == null || cam == null || !MapReveal.Ready || PlayerFocus.CursorWanted || PlayerFocus.FuelCanHeld) return null;
            NetworkSurvivor best = null;
            float bestAngle = AimAngle;
            var eye = cam.transform.position;
            var forward = cam.transform.forward;
            foreach (var other in NetworkSurvivor.All)
            {
                if (other == null || other.isLocalPlayer) continue;
                var at = other.transform.position;
                var flat = at - me.position;
                flat.y = 0f;
                if (flat.sqrMagnitude > Reach * Reach) continue;
                // 몸통 가운데(발에서 1m 위)를 겨눈다.
                float angle = Vector3.Angle(forward, at + Vector3.up - eye);
                if (angle > bestAngle) continue;
                bestAngle = angle;
                best = other;
            }
            return best;
        }

        private void Share(NetworkSurvivor target)
        {
            var map = MapReveal.ToBytes();
            if (map == null || !NetworkClient.isConnected) return;
            NetworkClient.Send(new Msg.MapShare { Target = target.netId, Map = map });
            Show($"{Name(target)}에게 지도 공유를 물어봤어요");
        }

        private void AddOffer(Msg.MapOffer msg)
        {
            var offer = _offers.Find(o => o.Giver == msg.Giver);
            if (offer == null) _offers.Add(offer = new Offer { Giver = msg.Giver });
            offer.From = string.IsNullOrEmpty(msg.From) ? "동료" : msg.From;
            offer.Map = msg.Map;
        }

        private void Answer(bool accepted)
        {
            if (_offers.Count == 0) return;
            var offer = _offers[0];
            _offers.RemoveAt(0);
            if (accepted)
            {
                bool added = MapReveal.Load(offer.Map, true);
                Show(added ? $"{offer.From}에게서 지도를 받았어요" : $"{offer.From}에게서 지도를 받았어요 (새로 밝혀진 곳 없음)");
            }
            if (NetworkClient.isConnected) NetworkClient.Send(new Msg.MapAnswer { Giver = offer.Giver, Accepted = accepted });
        }

        private void Show(string text)
        {
            _notice = text;
            _noticeUntil = Time.unscaledTime + NoticeSeconds;
        }

        private static string Name(NetworkSurvivor survivor)
            => survivor == null || string.IsNullOrEmpty(survivor.Nickname) ? "동료" : survivor.Nickname;

        private void OnGUI()
        {
            bool notice = _notice != null && Time.unscaledTime < _noticeUntil;
            if (_target == null && !notice && _offers.Count == 0) return;
            float s = Mathf.Clamp(Screen.height / 720f, .7f, 1.6f);
            EnsureStyles(s);

            float width = 300 * s, y = Screen.height * .62f;
            if (_target != null)
            {
                var box = new Rect(Screen.width * .5f - width * .5f, y, width, 30 * s);
                Shade(box, .45f);
                GUI.Label(box, $"[E] 길게 눌러 {Name(_target)}에게 지도 공유하기", _text);
                if (_holding != null && _held > 0f)
                {
                    var bar = new Rect(box.x + 10 * s, box.yMax + 4 * s, box.width - 20 * s, 6 * s);
                    GUI.color = new Color(0f, 0f, 0f, .5f);
                    GUI.DrawTexture(bar, Texture2D.whiteTexture);
                    GUI.color = new Color(.95f, .82f, .45f, 1f);
                    GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(_held / HoldSeconds), bar.height), Texture2D.whiteTexture);
                    GUI.color = Color.white;
                }
                y += 46 * s;
            }
            if (notice)
            {
                var box = new Rect(Screen.width * .5f - width * .5f, y, width, 30 * s);
                Shade(box, .45f);
                GUI.Label(box, _notice, _text);
            }
            if (_offers.Count > 0) DrawOffer(_offers[0], s);
        }

        // 받는 사람에게 묻는 창: "○○님이 지도를 공유하려 해요 / 지도를 공유하시겠습니까?" [예] [아니오]
        private void DrawOffer(Offer offer, float s)
        {
            var panel = new Rect(Screen.width * .5f - 170 * s, Screen.height * .5f - 75 * s, 340 * s, 150 * s);
            Shade(panel, .75f);
            GUI.Label(new Rect(panel.x + 12 * s, panel.y + 12 * s, panel.width - 24 * s, 26 * s), $"{offer.From}님이 지도를 보여 주려 해요", _title);
            GUI.Label(new Rect(panel.x + 12 * s, panel.y + 44 * s, panel.width - 24 * s, 30 * s), "지도를 공유하시겠습니까?", _text);
            float bw = 120 * s, bh = 38 * s, by = panel.yMax - bh - 16 * s;
            if (GUI.Button(new Rect(panel.center.x - bw - 8 * s, by, bw, bh), "예", _button)) Answer(true);
            else if (GUI.Button(new Rect(panel.center.x + 8 * s, by, bw, bh), "아니오", _button)) Answer(false);
        }

        private void EnsureStyles(float s)
        {
            if (_text != null && Mathf.Approximately(_styleScale, s)) return;
            _styleScale = s;
            _text = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(15 * s), wordWrap = false };
            _text.normal.textColor = Color.white;
            _title = new GUIStyle(_text) { fontSize = Mathf.RoundToInt(17 * s), fontStyle = FontStyle.Bold };
            _title.normal.textColor = new Color(.95f, .82f, .45f, 1f);
            _button = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(16 * s) };
        }

        private static void Shade(Rect box, float alpha)
        {
            GUI.color = new Color(0f, 0f, 0f, alpha);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        // ================= 메시지 처리기 =================

        public static void RegisterServerHandlers()
        {
            NetworkServer.ReplaceHandler<Msg.MapShare>(OnServerShare);
            NetworkServer.ReplaceHandler<Msg.MapAnswer>(OnServerAnswer);
        }

        public static void RegisterClientHandlers()
        {
            NetworkClient.ReplaceHandler<Msg.MapOffer>(OnOffer);
            NetworkClient.ReplaceHandler<Msg.MapShareResult>(OnResult);
        }

        private static NetworkSurvivor SurvivorOf(NetworkConnectionToClient conn)
        {
            foreach (var survivor in NetworkSurvivor.All)
                if (survivor != null && survivor.connectionToClient == conn) return survivor;
            return null;
        }

        // 방장: 보낸 사람과 받는 사람이 정말 가까운지 보고 받는 사람에게 묻게 한다.
        private static void OnServerShare(NetworkConnectionToClient conn, Msg.MapShare msg)
        {
            if (msg.Map == null || msg.Map.Length > MaxMapBytes) return;
            if (!NetworkServer.spawned.TryGetValue(msg.Target, out var identity) || identity == null) return;
            var target = identity.GetComponent<NetworkSurvivor>();
            var targetConn = identity.connectionToClient;
            if (target == null || targetConn == null || targetConn == conn) return;

            var sender = SurvivorOf(conn);
            if (sender == null) return;
            var from = HostAuthority.HostAuthorityServer.PositionOf(conn) ?? sender.transform.position;
            var to = HostAuthority.HostAuthorityServer.PositionOf(targetConn) ?? target.transform.position;
            var gap = to - from;
            gap.y = 0f;
            if (gap.sqrMagnitude > HostReach * HostReach)
            {
                Debug.Log($"[LocalMapSync] 접속 {conn.connectionId} 지도 공유를 받지 않음 (상대와 {gap.magnitude:0.0}m)");
                return;
            }
            targetConn.Send(new Msg.MapOffer { Giver = sender.netId, From = Name(sender), Map = msg.Map });
        }

        // 방장: 받는 사람의 답을 보낸 사람에게 전한다.
        private static void OnServerAnswer(NetworkConnectionToClient conn, Msg.MapAnswer msg)
        {
            if (!NetworkServer.spawned.TryGetValue(msg.Giver, out var identity) || identity == null) return;
            var giverConn = identity.connectionToClient;
            if (giverConn == null || giverConn == conn) return;
            giverConn.Send(new Msg.MapShareResult { To = Name(SurvivorOf(conn)), Accepted = msg.Accepted });
        }

        // 받는 사람: 바로 더하지 않고 묻는 창을 띄운다.
        private static void OnOffer(Msg.MapOffer msg)
        {
            if (msg.Map == null || msg.Map.Length > MaxMapBytes) return;
            if (_instance != null) _instance.AddOffer(msg);
        }

        // 보낸 사람: 상대의 답.
        private static void OnResult(Msg.MapShareResult msg)
        {
            if (_instance == null) return;
            string to = string.IsNullOrEmpty(msg.To) ? "동료" : msg.To;
            _instance.Show(msg.Accepted ? $"{to}님이 지도를 받았어요" : $"{to}님이 지도 공유를 거절했어요");
        }
    }
}

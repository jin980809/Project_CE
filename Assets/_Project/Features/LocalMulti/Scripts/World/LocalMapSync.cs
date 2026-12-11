using System.Collections.Generic;
using System.Text;
using Mirror;
using ProjectCE.Core;
using ProjectCE.Features.HostAuthority;
using UnityEngine;
using Msg = ProjectCE.Features.LocalMulti.LocalMultiMessages;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 모닥불에서 지도 맞춰 보기(12-11 사용자 결정): 켜진 같은 모닥불 곁에 둘 이상이 앉아(Z 휴식) 3초가 지나면
    /// 앉은 사람 모두의 밝힌 곳을 합쳐 모두에게 준다. 묻지 않고 바로 합치고, 새로 밝혀진 곳이 있으면 안내만 띄운다.
    /// 계속 앉아 있으면 ShareInterval마다 다시 합친다(그사이 들어온 사람·늦게 온 지도 보고도 반영).
    ///
    /// 판정과 합치기는 방장이 한다: 방장은 모든 아바타의 동작(앉음)·위치와 모닥불, 사람마다 보고받은 밝힌 지도
    /// (HostAuthority, 섬 세이브용)를 모두 알고 있다. 합친 지도는 방장 사본에도 바로 넣어 세이브에 남긴다.
    /// </summary>
    public sealed class LocalMapSync : MonoBehaviour
    {
        // 모닥불에서 이만큼(수평 m) 안에 앉아야 그 불에 앉은 것으로 본다.
        private const float FireReach = 4f;
        // 함께 앉은 지 이만큼(초) 지나야 합친다(잠깐 스쳐 앉은 것은 빼려고).
        private const float SitSeconds = 3f;
        // 계속 앉아 있으면 이 간격(초)으로 다시 합친다.
        private const float ShareInterval = 3f;
        private const float CheckInterval = .5f;
        private const float NoticeSeconds = 4f;
        // MapReveal 저장 형식의 머리 크기(형식 1 + 가로 2 + 세로 2바이트).
        private const int HeaderSize = 5;

        private static LocalMapSync _instance;

        // 방장만 씀: 아바타별로 어느 불에 언제부터 앉아 있는지, 불별로 마지막으로 합친 때.
        private sealed class Seat
        {
            public FireSource Fire;
            public float Since;
        }

        private readonly Dictionary<NetworkSurvivor, Seat> _seats = new Dictionary<NetworkSurvivor, Seat>();
        private readonly Dictionary<FireSource, float> _sharedAt = new Dictionary<FireSource, float>();
        private readonly Dictionary<FireSource, List<NetworkSurvivor>> _groups = new Dictionary<FireSource, List<NetworkSurvivor>>();
        private readonly List<NetworkSurvivor> _gone = new List<NetworkSurvivor>();
        private float _nextCheck;

        private string _notice;
        private float _noticeUntil;
        private GUIStyle _text;
        private float _styleScale;

        private void Awake() => _instance = this;

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        private void Update()
        {
            if (!NetworkServer.active || Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + CheckInterval;
            float now = Time.unscaledTime;

            // 앉은 사람마다 앉은 불을 찾고, 같은 불에 SitSeconds 넘게 앉은 사람끼리 모은다.
            foreach (var group in _groups.Values) group.Clear();
            foreach (var survivor in NetworkSurvivor.All)
            {
                if (survivor == null) continue;
                var fire = survivor.Sitting ? FireAt(survivor.transform.position) : null;
                if (fire == null)
                {
                    _seats.Remove(survivor);
                    continue;
                }
                if (!_seats.TryGetValue(survivor, out var seat) || seat.Fire != fire)
                    _seats[survivor] = seat = new Seat { Fire = fire, Since = now };
                if (now - seat.Since < SitSeconds) continue;
                if (!_groups.TryGetValue(fire, out var members)) _groups[fire] = members = new List<NetworkSurvivor>();
                members.Add(survivor);
            }
            _gone.Clear();
            foreach (var survivor in _seats.Keys)
                if (survivor == null) _gone.Add(survivor);
            foreach (var survivor in _gone) _seats.Remove(survivor);

            foreach (var pair in _groups)
            {
                if (pair.Value.Count < 2)
                {
                    _sharedAt.Remove(pair.Key);
                    continue;
                }
                if (_sharedAt.TryGetValue(pair.Key, out var at) && now - at < ShareInterval) continue;
                _sharedAt[pair.Key] = now;
                Share(pair.Value);
            }
        }

        // 앉은 자리에서 가장 가까운, 켜진 모닥불(FireReach 안). 횃불처럼 장작을 넣지 않는 불은 빼고 본다.
        private static FireSource FireAt(Vector3 position)
        {
            FireSource best = null;
            float bestDistance = FireReach * FireReach;
            foreach (var fire in FireSource.All)
            {
                if (fire == null || !fire.Feedable || !fire.Lit) continue;
                var gap = fire.Position - position;
                gap.y = 0f;
                float distance = gap.sqrMagnitude;
                if (distance > bestDistance) continue;
                bestDistance = distance;
                best = fire;
            }
            return best;
        }

        // 방장: 함께 앉은 사람들의 지도(방장 사본)를 합쳐, 합친 것과 다른 사람에게만 보낸다.
        private static void Share(List<NetworkSurvivor> members)
        {
            byte[] merged = null;
            foreach (var member in members)
            {
                var map = MapOf(member);
                if (map == null) continue;
                if (merged == null) merged = (byte[])map.Clone();
                else if (!OrInto(merged, map)) return; // 칸 수가 다르다(있을 수 없지만 섞지 않음)
            }
            if (merged == null) return;

            foreach (var member in members)
            {
                var conn = member.connectionToClient;
                if (conn == null) continue;
                var map = MapOf(member);
                if (map != null && Same(map, merged)) continue;
                if (HostPlayers.TryGet(conn.connectionId, out var player)) player.Map = (byte[])merged.Clone();
                conn.Send(new Msg.MapCampfire { With = OthersOf(members, member), Map = merged });
            }
        }

        private static byte[] MapOf(NetworkSurvivor survivor)
        {
            var conn = survivor.connectionToClient;
            return conn != null && HostPlayers.TryGet(conn.connectionId, out var player) ? player.Map : null;
        }

        private static bool OrInto(byte[] into, byte[] add)
        {
            if (add.Length != into.Length || add.Length < HeaderSize) return false;
            for (int i = 0; i < HeaderSize; i++)
                if (add[i] != into[i]) return false;
            for (int i = HeaderSize; i < into.Length; i++) into[i] |= add[i];
            return true;
        }

        private static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return false;
            return true;
        }

        private static string OthersOf(List<NetworkSurvivor> members, NetworkSurvivor me)
        {
            var names = new StringBuilder();
            foreach (var member in members)
            {
                if (member == me) continue;
                if (names.Length > 0) names.Append(", ");
                names.Append(string.IsNullOrEmpty(member.Nickname) ? "동료" : member.Nickname);
            }
            return names.ToString();
        }

        private void Show(string text)
        {
            _notice = text;
            _noticeUntil = Time.unscaledTime + NoticeSeconds;
        }

        private void OnGUI()
        {
            if (_notice == null || Time.unscaledTime >= _noticeUntil) return;
            float s = Mathf.Clamp(Screen.height / 720f, .7f, 1.6f);
            if (_text == null || !Mathf.Approximately(_styleScale, s))
            {
                _styleScale = s;
                _text = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(15 * s), wordWrap = false };
                _text.normal.textColor = Color.white;
            }
            float width = 360 * s;
            var box = new Rect(Screen.width * .5f - width * .5f, Screen.height * .62f, width, 30 * s);
            GUI.color = new Color(0f, 0f, 0f, .45f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(box, _notice, _text);
        }

        // ================= 메시지 처리기 =================

        public static void RegisterClientHandlers()
        {
            NetworkClient.ReplaceHandler<Msg.MapCampfire>(OnCampfire);
        }

        // 함께 앉은 사람: 묻지 않고 내 지도에 더한다. 새로 밝혀진 곳이 있으면 큰 지도가 열려(MapHud)
        // 내 자리에서부터 서서히 드러나고, 안내를 띄운다.
        private static void OnCampfire(Msg.MapCampfire msg)
        {
            var me = LocalIslandBootstrap.LocalSurvivor;
            var area = MapReveal.Area;
            var from = me != null ? me.position : new Vector3(area.center.x, 0f, area.center.y);
            if (!MapReveal.Share(msg.Map, from) || _instance == null) return;
            string with = string.IsNullOrEmpty(msg.With) ? "동료" : msg.With;
            _instance.Show($"모닥불에서 {with}와(과) 지도를 맞춰 봤어요");
        }
    }
}

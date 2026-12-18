using System.Collections.Generic;
using Mirror;
using ProjectCE.Core;
using ProjectCE.Features.HostAuthority;
using UnityEngine;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 나간 자리에서 다시 시작하기. 방장 PC에서만 일한다(방장 자신도 같은 길).
    /// 섬에 들어온 사람에게 저장된 자리가 있으면 그리로 보내고, 그 뒤부터 서 있는 자리를 계속 적는다.
    /// 켜진 모닥불 곁에 앉으면(Z) 그 자리도 적고 알려 준다. 기절하면 거기서 깨어난다(IslandField.Respawn).
    /// 먼저 보내고 나중에 적어야 한다. 거꾸로 하면 들어온 직후의 시작 지점이 저장된 자리를 덮는다.
    /// </summary>
    public sealed class PlayerSpotKeeper : MonoBehaviour
    {
        private const float RecordSeconds = .25f;
        // 보낸 자리에 이만큼(m) 가까워지면 도착한 것으로 본다. 자리가 막히면 몇 m 옆에 설 수 있다.
        private const float ArriveDistance = 6f;
        // 이 시간(초)이 지나도 도착하지 않으면 포기하고 지금 자리를 적는다. 참가자가 섬을 만드는 데 1분 넘게 걸려서 넉넉히 둔다.
        private const float ArriveSeconds = 180f;
        // 첫 가방 보고 뒤 그 사람의 위치가 방장에게 도착할 여유(초). 그 전의 아바타는 원점에 있다.
        private const float SettleSeconds = 1f;
        // 모닥불에서 이만큼(수평 m) 안에 앉아야 그 불에 앉은 것으로 본다(지도 맞춰 보기 LocalMapSync와 같은 거리).
        private const float FireReach = 4f;
        // 같은 불에서 이만큼(m) 옮겨 앉으면 자리를 새로 적는다.
        private const float SeatMoved = .5f;

        private static PlayerSpotKeeper _instance;

        private sealed class Visit
        {
            public bool Sent;
            public Vector3 Target;
            public float GiveUpAt;
            public float RecordFrom = -1f;
            public PlayerSpotSaveSection.Rest? Rest;
        }

        private readonly Dictionary<NetworkSurvivor, Visit> _visits = new Dictionary<NetworkSurvivor, Visit>();
        private readonly List<NetworkSurvivor> _gone = new List<NetworkSurvivor>();
        private float _nextRecord;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create() => DontDestroyOnLoad(new GameObject(nameof(PlayerSpotKeeper), typeof(PlayerSpotKeeper)));

        private void Awake() => _instance = this;

        private void Update()
        {
            // 저장 시계는 저장본을 되살린 뒤에 켜진다. 그 전에 적으면 되살릴 자리와 섞인다.
            if (!NetworkServer.active || WorldSaveRunner.Current == null)
            {
                _visits.Clear();
                return;
            }

            bool record = Time.unscaledTime >= _nextRecord;
            if (record) _nextRecord = Time.unscaledTime + RecordSeconds;

            foreach (var avatar in NetworkSurvivor.All)
            {
                var conn = avatar != null ? avatar.connectionToClient : null;
                if (conn == null) continue;
                // 계정을 모르는 손님(같은 공유기 방)은 null. 가방처럼 자리도 저장하지 않고, 앉은 모닥불만 이번 접속 동안 쓴다.
                string key = HostPlayers.SaveKeyOf(conn.connectionId);
                if (!_visits.TryGetValue(avatar, out var visit)) _visits[avatar] = visit = Begin(avatar, key);
                if (visit.Sent && !Arrived(avatar, visit)) continue;
                if (!record) continue;
                WatchRest(avatar, key, visit);
                if (key != null) Record(avatar, conn, key, visit);
            }
            if (record) DropGone();
        }

        private static Visit Begin(NetworkSurvivor avatar, string key)
        {
            var visit = new Visit();
            if (key == null) return visit;
            // 깨어나는 자리를 먼저 알린다. 나갔던 자리에 설 수 없으면 그리로 간다.
            if (PlayerSpotSaveSection.Instance.TryGetRest(key, out var rest))
            {
                visit.Rest = rest;
                avatar.SendRest(rest.Seat, rest.Fire, false);
            }
            if (!PlayerSpotSaveSection.Instance.TryGet(key, out var spot)) return visit;
            visit.Sent = true;
            visit.Target = spot.Feet;
            visit.GiveUpAt = Time.unscaledTime + ArriveSeconds;
            avatar.SendToSpot(spot.Feet, spot.Yaw);
            return visit;
        }

        /// <summary>아침으로 되감은 뒤: 깨어나는 자리도 아침 것으로 맞춘다. 되감기를 알리기(SendRolledBack) 전에 부른다.</summary>
        internal static void ResendRests()
        {
            if (_instance == null) return;
            foreach (var pair in _instance._visits)
            {
                if (pair.Key == null || pair.Key.connectionToClient == null) continue;
                string key = HostPlayers.SaveKeyOf(pair.Key.connectionToClient.connectionId);
                if (key == null) continue;
                bool known = PlayerSpotSaveSection.Instance.TryGetRest(key, out var rest);
                pair.Value.Rest = known ? rest : (PlayerSpotSaveSection.Rest?)null;
                if (known) pair.Key.SendRest(rest.Seat, rest.Fire, false);
                else pair.Key.SendNoRest();
            }
        }

        private static void WatchRest(NetworkSurvivor avatar, string key, Visit visit)
        {
            if (!avatar.Sitting) return;
            var seat = avatar.transform.position;
            var fire = LitFireNear(seat);
            if (fire == null) return;
            bool sameFire = visit.Rest.HasValue && (visit.Rest.Value.Fire - fire.Position).sqrMagnitude < 1f;
            if (sameFire && (visit.Rest.Value.Seat - seat).sqrMagnitude < SeatMoved * SeatMoved) return;
            var rest = new PlayerSpotSaveSection.Rest(seat, fire.Position);
            visit.Rest = rest;
            if (key != null) PlayerSpotSaveSection.Instance.SetRest(key, rest);
            avatar.SendRest(rest.Seat, rest.Fire, !sameFire);
        }

        // 횃불처럼 장작을 넣지 않는 불은 뺀다.
        private static FireSource LitFireNear(Vector3 position)
        {
            FireSource best = null;
            float bestGap = FireReach;
            foreach (var fire in FireSource.All)
            {
                if (fire == null || !fire.Feedable || !fire.Lit) continue;
                var gap = fire.Position - position;
                gap.y = 0f;
                if (gap.magnitude > bestGap) continue;
                bestGap = gap.magnitude;
                best = fire;
            }
            return best;
        }

        private static bool Arrived(NetworkSurvivor avatar, Visit visit)
        {
            // 방장이 믿는 위치(B1)가 이 순간이동을 바로 따르게 한다. 안 그러면 한동안 줍기·놓기가 거절된다.
            HostAuthorityServer.NoteWoke(avatar.connectionToClient);
            var gap = avatar.transform.position - visit.Target;
            gap.y = 0f;
            if (gap.magnitude > ArriveDistance)
            {
                if (Time.unscaledTime < visit.GiveUpAt) return false;
                Debug.LogWarning($"[Save] {avatar.Nickname} 님을 나갔던 자리로 옮기지 못해 지금 자리에서 시작합니다.");
            }
            visit.Sent = false;
            return true;
        }

        private static void Record(NetworkSurvivor avatar, NetworkConnectionToClient conn, string key, Visit visit)
        {
            if (!HostPlayers.TryGet(conn.connectionId, out var player) || !player.BagKnown) return;
            if (visit.RecordFrom < 0f) visit.RecordFrom = Time.unscaledTime + SettleSeconds;
            // 쓰러진 동안은 업혀 다닐 수 있어 마지막으로 서 있던 자리를 남긴다.
            if (Time.unscaledTime < visit.RecordFrom || avatar.Down) return;
            PlayerSpotSaveSection.Instance.Set(key, new PlayerSpotSaveSection.Spot(avatar.transform.position, avatar.transform.eulerAngles.y));
        }

        private void DropGone()
        {
            _gone.Clear();
            foreach (var avatar in _visits.Keys)
                if (avatar == null) _gone.Add(avatar);
            foreach (var avatar in _gone) _visits.Remove(avatar);
        }
    }
}

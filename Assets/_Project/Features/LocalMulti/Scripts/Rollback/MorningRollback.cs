using System;
using System.Collections;
using System.Collections.Generic;
using Mirror;
using Newtonsoft.Json.Linq;
using ProjectCE.Core;
using ProjectCE.Core.Api;
using ProjectCE.Features.HostAuthority;
using ProjectCE.Features.Hunting;
using ProjectCE.Features.Inventory;
using UnityEngine;
using Msg = ProjectCE.Features.LocalMulti.LocalMultiMessages;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 전원 기절 → 그날 아침으로 되돌리기(H-04). 방장 PC에서만 일한다.
    ///
    /// 방장 섬과 각자의 가방·장비·수치는 <see cref="WorldSaveRunner.RollbackToMorning"/>이 되돌린다(플레이어 칸이 참가자에게도 보냄).
    /// 시계·연료통·건축물은 원래 있던 동기화가 바뀐 것을 찾아 알린다. 여기서는 그 동기화가 알리지 않는 것만 참가자에게 맞춘다:
    /// 채집물, 바닥 아이템, 판 땅, 모닥불, 모닥불·증류기 칸, 사라진 덤불.
    ///
    /// 아침 저장본이 없거나 실패하면 되돌리지 않고 각자 거점에서 깨운다(IslandField.WakeWithoutRollback).
    /// 동물과 딴 열매는 저장본에 없어서 되돌리지 않는다.
    /// </summary>
    public sealed class MorningRollback : MonoBehaviour
    {
        // 쓰러진 화면을 잠깐 보여 준 뒤, 모두 부활 버튼을 누르면 되돌린다(12-22).
        private const float ShowSeconds = 1.5f, FaintShare = .4f;

        // 없어진 채집물은 되돌린 다음 프레임에 다시 나타난다. 그 뒤의 상태를 보낸다.
        private const float NodeSettleSeconds = .3f;
        // LocalStationSync가 새 증류기를 찾는 간격(0.2초)보다 길게.
        private const float StationSettleSeconds = .5f;

        // 새 섬의 첫 아침 저장본은 섬이 열리자마자 만들어져서, 그때는 가방을 보고한 사람이 없다.
        // 그대로 두면 첫날에는 사람이 되돌아가지 않는다. 처음 이 시간(초) 안에 들어온 사람까지 담아 다시 저장한다.
        // 참가자는 자기 PC에서 섬을 만드는 데 1분 넘게 걸려서 넉넉히 둔다(12-18).
        private const float FirstMorningSeconds = 180f;
        // 들어온 직후의 시작 옷·가방이 보고될 시간.
        private const float ReportSettleSeconds = 3f;

        private WorldSaveRunner _watched;
        private float _beganAt, _resaveAt;
        private int _savedPlayers;

        private const float AskWaitSeconds = 20f;
        private float _firstAskAt = -1f;

        private readonly AllFaintRule _rule = new AllFaintRule();
        private IslandField _field;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create() => DontDestroyOnLoad(new GameObject(nameof(MorningRollback), typeof(MorningRollback)));

        private void Update()
        {
            var runner = WorldSaveRunner.Current;
            if (!NetworkServer.active)
            {
                _rule.Reset();
                _firstAskAt = -1f;
                return;
            }

            if (runner != null) SaveFirstMorning(runner);

            int players = 0, down = 0, asked = 0;
            foreach (var avatar in NetworkSurvivor.All)
            {
                if (avatar == null) continue;
                players++;
                if (avatar.Down) down++;
                if (avatar.ReviveAsked) asked++;
            }
            // 자리를 비운 사람 때문에 나머지가 계속 갇히지 않게, 처음 누른 뒤 이만큼 지나면 기다리지 않는다.
            if (asked == 0 || down < players) _firstAskAt = -1f;
            else if (_firstAskAt < 0f) _firstAskAt = Time.time;
            bool ready = asked >= players || _firstAskAt >= 0f && Time.time - _firstAskAt >= AskWaitSeconds;
            if (!_rule.Tick(players, down, Time.time, Delay(), ready)) return;
            if (runner != null) Run(runner);
            else WakeEveryone();
        }

        private void SaveFirstMorning(WorldSaveRunner runner)
        {
            if (runner != _watched)
            {
                _watched = runner;
                _beganAt = Time.time;
                _resaveAt = -1f;
                _savedPlayers = 0;
            }
            // 이어하는 섬의 아침 저장본은 건드리지 않는다.
            if (WorldLaunch.Save != null || WorldClock.Day > 1) return;

            int known = 0;
            foreach (var player in HostPlayers.All)
                if (player.BagKnown && HostPlayers.SaveKeyOf(player.ConnectionId) != null) known++;
            if (known > _savedPlayers && Time.time - _beganAt < FirstMorningSeconds)
            {
                _savedPlayers = known;
                _resaveAt = Time.time + ReportSettleSeconds;
            }
            if (_resaveAt < 0f || Time.time < _resaveAt) return;
            _resaveAt = -1f;
            try
            {
                runner.Session.SaveLocal(true, WorldSaveRunner.DaysSurvived);
                Debug.Log($"[Rollback] 첫날 아침 저장본에 {known}명을 담았습니다.");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Rollback] 첫날 아침 저장본을 다시 쓰지 못했습니다: " + e.Message);
            }
        }

        // 되돌리지 못하면 버튼을 눌러도 계속 쓰러져 있게 되므로 각자 깨운다.
        private static void WakeEveryone()
        {
            foreach (var avatar in NetworkSurvivor.All)
                if (avatar != null && avatar.connectionToClient != null) avatar.SendWakeAlone();
        }

        private float Delay()
        {
            if (_field == null) _field = FindFirstObjectByType<IslandField>();
            return _field != null ? Mathf.Min(ShowSeconds, _field.SurvivalRules.FaintSeconds * FaintShare) : ShowSeconds;
        }

        private void Run(WorldSaveRunner runner)
        {
            // 되돌리면 알 수 없게 되는 것을 먼저 적어 둔다.
            var items = new List<long>();
            foreach (var item in GroundItem.All)
                if (item != null && item.NetId != 0) items.Add(item.NetId);
            var nodes = ReadNodes();
            var restores = new Dictionary<NetworkSurvivor, int>();
            foreach (var avatar in NetworkSurvivor.All)
                if (avatar != null) restores[avatar] = RestoreSeq(avatar);

            if (!runner.RollbackToMorning())
            {
                Debug.LogWarning("[Rollback] 아침으로 되돌리지 못해 각자 깨어납니다.");
                // 일부 칸만 되돌아갔을 수 있으므로 섬은 그래도 맞춘다.
                SyncIsland(items);
                StartCoroutine(SyncNodes(nodes));
                StartCoroutine(SyncStations());
                WakeEveryone();
                return;
            }

            LocalBuildSync.Instance?.RemoveFiresNotIn(SavedFires(runner));
            SyncIsland(items);
            StartCoroutine(SyncNodes(nodes));
            StartCoroutine(SyncStations());

            var states = new List<BushState>();
            if (_field != null) _field.CollectBushStates(states);
            var bushes = states.ToArray();
            PlayerSpotKeeper.ResendRests();
            foreach (var pair in restores)
            {
                if (pair.Key == null || pair.Key.connectionToClient == null) continue;
                // 저장본에 없던 사람(아침 뒤에 처음 들어옴)은 번호가 그대로다. 그 사람은 원래대로 깨어난다.
                pair.Key.SendRolledBack(RestoreSeq(pair.Key) != pair.Value, bushes);
            }
            Debug.Log($"[Rollback] 모두 기절해 {WorldClock.Day}일째 아침으로 되돌렸습니다.");
        }

        private static int RestoreSeq(NetworkSurvivor avatar) =>
            avatar.connectionToClient != null && HostPlayers.TryGet(avatar.connectionToClient.connectionId, out var player) ? player.RestoreSeq : 0;

        // ---- 참가자 섬 맞추기 ----

        private static void SyncIsland(List<long> oldItems)
        {
            // 방장이 치운 옛 바닥 아이템. 저장본에서 되살린 것은 새 번호로 이미 알렸다(GroundItem.Spawned).
            foreach (long id in oldItems) SendToGuests(new Msg.ItemTaken { Id = id, By = -1 });

            var digs = TerrainDig.Current?.Digs;
            int count = digs?.Count ?? 0;
            var xs = new float[count];
            var zs = new float[count];
            var fills = new bool[count];
            for (int i = 0; i < count; i++)
            {
                xs[i] = digs[i].x;
                zs[i] = digs[i].y;
                fills[i] = digs[i].Fill;
            }
            SendToGuests(new Msg.DigSnapshot { Xs = xs, Zs = zs, Fills = fills });
        }

        // 되돌리기 전에 손댄 것과 지금 손댄 것을 모두 보낸다. 지금 목록에 없으면 처음 상태로 돌아온 것.
        private static IEnumerator SyncNodes(Dictionary<int, JObject> before)
        {
            yield return new WaitForSeconds(NodeSettleSeconds);
            if (!NetworkServer.active) yield break;
            var now = ReadNodes();
            var ids = new HashSet<int>(before.Keys);
            ids.UnionWith(now.Keys);
            var msg = new Msg.NodeSnapshot
            {
                NodeIds = new int[ids.Count], Remaining = new float[ids.Count], Standing = new bool[ids.Count],
                Pieces = new int[ids.Count], Yaws = new float[ids.Count],
            };
            int i = 0;
            foreach (int id in ids)
            {
                now.TryGetValue(id, out var node);
                msg.NodeIds[i] = id;
                msg.Standing[i] = node == null || ((bool?)node["standing"] ?? false);
                msg.Remaining[i] = (float?)node?["remaining"] ?? 0f;
                msg.Pieces[i] = (int?)node?["pieces"] ?? 0;
                msg.Yaws[i] = (float?)node?["yaw"] ?? 0f;
                i++;
            }
            if (ids.Count > 0) SendToGuests(msg);
        }

        // 평소 동기화(LocalStationSync)는 내용이 있는 칸만 다시 보낸다. 되돌려서 빈 칸은 여기서 보내야 참가자 화면에서도 비워진다.
        // 새로 놓은 증류기에 번호가 붙고 참가자에게 알려진 뒤에 보낸다.
        private static IEnumerator SyncStations()
        {
            yield return new WaitForSecondsRealtime(StationSettleSeconds);
            if (!NetworkServer.active) yield break;
            foreach (var station in ProcessStation.All)
                if (station != null && station.NetId != 0) SendToGuests(LocalStationSync.ContentsMessage(station));
        }

        // 저장 칸이 만드는 목록을 그대로 쓴다. 채집물 번호 규칙을 여기에 또 적으면 한쪽만 바뀔 수 있다.
        private static Dictionary<int, JObject> ReadNodes()
        {
            var nodes = new Dictionary<int, JObject>();
            if (ResourceNodeSaveSection.Instance.Capture()["depleted"] is JArray list)
                foreach (var entry in list)
                    if (entry is JObject node) nodes[(int)node["id"]] = node;
            return nodes;
        }

        // 아침 저장본에 있던 모닥불 자리. 저장본에 모닥불 칸이 없으면 null(치우지 않음).
        private static List<Vector3> SavedFires(WorldSaveRunner runner)
        {
            var save = runner.Session.Store.Read(SaveSlot.Morning);
            if (save == null || !save.Sections.TryGetValue("build.fires", out var section) || section?.Data == null) return null;
            var spots = new List<Vector3>();
            if (section.Data["fires"] is JArray fires)
                foreach (var fire in fires)
                    if (SaveVectors.TryRead(fire["p"]?.ToObject<float[]>(), out Vector3 at)) spots.Add(at);
            return spots;
        }

        internal static void SendToGuests<T>(T msg) where T : struct, NetworkMessage
        {
            foreach (var conn in NetworkServer.connections.Values)
                if (conn != null && conn.isReady && !(conn is LocalConnectionToClient)) conn.Send(msg);
        }
    }
}

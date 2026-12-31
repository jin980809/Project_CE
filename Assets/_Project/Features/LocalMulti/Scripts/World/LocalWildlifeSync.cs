using System;
using System.Collections.Generic;
using Mirror;
using ProjectCE.Core;
using ProjectCE.Features.Hunting;
using UnityEngine;
using Msg = ProjectCE.Features.LocalMulti.LocalMultiMessages;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 섬 상태 동기화 3단계: 동물·사냥·손질.
    ///
    /// 동물은 방장 PC에서만 생각하고 움직인다(IslandField.WildlifeRole = Host). 참가자 PC(Remote)는 방장이 보낸 동물만 두고
    /// 0.1초마다 오는 위치를 따라간다. 참가자가 화살·칼로 맞히면 방장에게 알리고, 방장이 판정해서 죽으면 모두가 같은 쪽으로 쓰러뜨린다.
    /// 쓰러진 몸은 먼저 "줍겠다/손질하겠다"고 한 사람 것. 그 사람 화면에만 남고(허리에 매달기·손질·고기는 그 사람 가방),
    /// 다른 사람 화면에서는 사라진다. 멧돼지가 참가자를 들이받으면 그 참가자 PC에 피해를 보낸다.
    ///
    /// 덤불 열매(12-08)도 여기서 맞춘다: 먼저 따겠다고 한 사람이 따고, 모두 화면에서 같이 비었다가 같이 다시 열린다.
    /// 손질한 자리의 뼈·피 웅덩이(12-09)도 모두 화면에 같은 모양으로 남긴다(늦게 들어온 사람에게도).
    ///
    /// 맞추지 않는 것: 다시 내려놓은 몸(가져간 사람 화면에만), 나무 위 다람쥐(섬에 없음).
    /// 날아가는 화살과 허리에 매단 몸은 NetworkSurvivor가 보이게만 한다.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class LocalWildlifeSync : MonoBehaviour
    {
        private const float PoseInterval = .1f;
        private const int PosesPerMessage = 24;
        // 덤불 훑기로 바닥에 떨어질 잔가지·풀잎을 장부에 남겨 두는 시간(초). 덤불로 다가간 뒤 떨어진다.
        private const float StripGrantSeconds = 20f;

        public static LocalWildlifeSync Instance { get; private set; }

        private IslandField _field;
        private bool _host;
        private float _nextPose;
        // 참가자: 섬 준비(IslandField.Start) 전에 온 소식은 모아 두었다가 준비되면 적용한다.
        private readonly List<Action<IslandField>> _pending = new List<Action<IslandField>>();
        private readonly List<WildlifePeer> _peers = new List<WildlifePeer>();
        private readonly List<long> _ids = new List<long>();
        private readonly List<Vector3> _positions = new List<Vector3>();
        private readonly List<Quaternion> _rotations = new List<Quaternion>();
        private readonly List<byte> _acts = new List<byte>();
        // 방장: 참가자 아바타마다 머리·엉덩이 뼈(늑대가 깔 때 누운 방향을 본다). 모델이 늦게 만들어지면 다시 찾는다.
        private readonly Dictionary<NetworkSurvivor, (Transform head, Transform hips)> _bones = new Dictionary<NetworkSurvivor, (Transform, Transform)>();
        private readonly List<WildlifeAnimal> _animals = new List<WildlifeAnimal>();
        // 방장: 이미 누가 가져간 몸.
        private static readonly HashSet<long> ServerTaken = new HashSet<long>();

        private void Awake()
        {
            Instance = this;
            ServerTaken.Clear();
            _host = NetworkServer.active;
            // IslandField.Start보다 먼저(섬 부트스트랩 Awake에서 붙음) 역할을 정해야 참가자 PC가 동물을 직접 만들지 않는다.
            _field = FindFirstObjectByType<IslandField>();
            if (_field == null)
            {
                Debug.LogWarning("[LocalMulti] IslandField가 없어 동물을 맞추지 않습니다.", this);
                return;
            }
            _field.WildlifeRole = _host ? WildlifeRole.Host : WildlifeRole.Remote;
            _field.AnimalSpawned += OnAnimalSpawned;
            _field.AnimalKilled += OnAnimalKilled;
            _field.AnimalRemoved += OnAnimalRemoved;
            _field.PeerGored += OnPeerGored;
            _field.PeerPinChanged += OnPeerPinChanged;
            _field.PinEscapeRequested += OnPinEscapeRequested;
            _field.HitRequested += OnHitRequested;
            _field.StartleRequested += OnStartleRequested;
            _field.ClaimRequested += OnClaimRequested;
            _field.BerryClaimRequested += OnBerryClaimRequested;
            _field.BerryPicked += OnBerryPicked;
            _field.BushCleared += OnBushCleared;
            _field.BushStripped += OnBushStripped;
            _field.RemainsLeft += OnRemainsLeft;
            _field.FishSpawned += OnFishSpawned;
            _field.FishRemoved += OnFishRemoved;
            _field.FishCaught += OnFishCaught;
            _field.FishScareRequested += OnFishScareRequested;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_field == null) return;
            _field.AnimalSpawned -= OnAnimalSpawned;
            _field.AnimalKilled -= OnAnimalKilled;
            _field.AnimalRemoved -= OnAnimalRemoved;
            _field.PeerGored -= OnPeerGored;
            _field.PeerPinChanged -= OnPeerPinChanged;
            _field.PinEscapeRequested -= OnPinEscapeRequested;
            _field.HitRequested -= OnHitRequested;
            _field.StartleRequested -= OnStartleRequested;
            _field.ClaimRequested -= OnClaimRequested;
            _field.BerryClaimRequested -= OnBerryClaimRequested;
            _field.BerryPicked -= OnBerryPicked;
            _field.BushCleared -= OnBushCleared;
            _field.BushStripped -= OnBushStripped;
            _field.RemainsLeft -= OnRemainsLeft;
            _field.FishSpawned -= OnFishSpawned;
            _field.FishRemoved -= OnFishRemoved;
            _field.FishCaught -= OnFishCaught;
            _field.FishScareRequested -= OnFishScareRequested;
        }

        private void Update()
        {
            if (_field == null) return;
            if (_pending.Count > 0 && _field.WildlifeReady)
            {
                foreach (var action in _pending) action(_field);
                _pending.Clear();
            }
            if (!_host)
            {
                SendLure();
                return;
            }

            // 동물이 함께 볼 다른 참가자(IslandField.Update보다 먼저: 실행 순서 -50).
            _peers.Clear();
            foreach (var avatar in NetworkSurvivor.All)
            {
                if (avatar == null || avatar.isLocalPlayer) continue;
                var (head, hips) = BonesOf(avatar);
                _peers.Add(new WildlifePeer
                {
                    Slot = avatar.Slot, Position = avatar.transform.position, Down = avatar.Down,
                    Head = head ? head.position : Vector3.zero, Hips = hips ? hips.position : Vector3.zero,
                    Swimming = avatar.Swimming, Rafting = Drives(avatar.Slot),
                    Eye = avatar.SightEye, Look = avatar.SightLook, Span = avatar.SightSpan,
                });
            }
            _field.SetPeers(_peers);

            if (Time.unscaledTime < _nextPose || !NetworkServer.active) return;
            _nextPose = Time.unscaledTime + PoseInterval;
            _field.CollectPoses(_ids, _positions, _rotations, _acts);
            // 순서 보장 없는 채널은 한 번에 보낼 수 있는 크기가 작아서 나눠 보낸다(한 마리 36바이트).
            for (int start = 0; start < _ids.Count; start += PosesPerMessage)
            {
                int count = Mathf.Min(PosesPerMessage, _ids.Count - start);
                NetworkServer.SendToReady(new Msg.AnimalPoses
                {
                    Ids = _ids.GetRange(start, count).ToArray(),
                    Positions = _positions.GetRange(start, count).ToArray(),
                    Rotations = _rotations.GetRange(start, count).ToArray(),
                    Acts = _acts.GetRange(start, count).ToArray(),
                }, Channels.Unreliable);
            }
            SendFishPoses();
        }

        // 이 자리 번호의 사람이 뗏목을 몰고 있는지(방장 화면의 상어가 뗏목 탄 사람도 쫓게, 12-17).
        private static bool Drives(int slot)
        {
            foreach (var raft in FieldRaft.All)
                if (raft != null && raft.Driver == slot) return true;
            return false;
        }

        // ================= 헤엄치는 물고기(12-09) =================
        // 방장이 모든 생존자 둘레에 물고기를 만들고 움직인다. 참가자는 받은 물고기만 두고, 잡으면 자기 화면에서 바로 없앤 뒤 알린다.

        private const float LureInterval = .25f;
        private float _nextLure;
        private readonly List<long> _fishIds = new List<long>();
        private readonly List<Vector3> _fishPositions = new List<Vector3>();
        private readonly List<Quaternion> _fishRotations = new List<Quaternion>();

        private void SendFishPoses()
        {
            _field.CollectFish(_fishIds, _fishPositions, _fishRotations);
            for (int start = 0; start < _fishIds.Count; start += PosesPerMessage)
            {
                int count = Mathf.Min(PosesPerMessage, _fishIds.Count - start);
                NetworkServer.SendToReady(new Msg.FishPoses
                {
                    Ids = _fishIds.GetRange(start, count).ToArray(),
                    Positions = _fishPositions.GetRange(start, count).ToArray(),
                    Rotations = _fishRotations.GetRange(start, count).ToArray(),
                }, Channels.Unreliable);
            }
        }

        // 참가자: 낚시 중인 동안 그 자리를 방장에게 알린다(방장 물고기가 그쪽으로 모여들게). 끊기면 방장이 잠시 뒤 잊는다.
        private void SendLure()
        {
            if (!NetworkClient.isConnected || !_field.WildlifeReady || Time.unscaledTime < _nextLure) return;
            var lure = _field.FishLure;
            if (!lure.HasValue) return;
            _nextLure = Time.unscaledTime + LureInterval;
            NetworkClient.Send(new Msg.FishLure { Point = lure.Value }, Channels.Unreliable);
        }

        private void OnFishSpawned(long id, Vector3 at, Quaternion facing)
        {
            if (NetworkServer.active) NetworkServer.SendToReady(new Msg.FishSpawn { Id = id, Position = at, Rotation = facing });
        }

        private void OnFishRemoved(long id)
        {
            if (NetworkServer.active) NetworkServer.SendToReady(new Msg.FishRemove { Id = id });
        }

        private void OnFishCaught(long id, Vector3 at, bool rod)
        {
            if (!NetworkClient.isConnected || NetworkServer.active) return;
            NetworkClient.Send(new Msg.FishCatch { Id = id, Point = at, Rod = rod });
        }

        private void OnFishScareRequested(Vector3 point, float radius)
        {
            if (NetworkClient.isConnected && !NetworkServer.active) NetworkClient.Send(new Msg.FishScare { Point = point, Radius = radius });
        }

        private (Transform head, Transform hips) BonesOf(NetworkSurvivor avatar)
        {
            if (_bones.TryGetValue(avatar, out var found) && found.head && found.hips) return found;
            found = (SurvivorBody.Bone(avatar.transform, "Head"), SurvivorBody.Bone(avatar.transform, "Hips"));
            _bones[avatar] = found;
            return found;
        }

        // 참가자: 섬이 준비됐으면 바로, 아니면 준비된 뒤에.
        private void Apply(Action<IslandField> action)
        {
            if (_field == null) return;
            if (_field.WildlifeReady && _pending.Count == 0) action(_field);
            else _pending.Add(action);
        }

        // ================= IslandField → 네트워크 =================

        private static Msg.AnimalSpawn SpawnMessage(WildlifeAnimal a) => new Msg.AnimalSpawn
        {
            Id = a.Id, Kind = (byte)a.Kind, Position = a.Position, Rotation = a.Rotation, Dead = a.Dead, DeadAge = a.DeadAge,
        };

        private void OnAnimalSpawned(WildlifeAnimal a)
        {
            if (NetworkServer.active) NetworkServer.SendToReady(SpawnMessage(a));
        }

        private void OnAnimalKilled(long id, Vector3 blow, Vector3 point)
        {
            if (NetworkServer.active) NetworkServer.SendToReady(new Msg.AnimalKill { Id = id, Blow = blow, Point = point });
        }

        private void OnAnimalRemoved(long id)
        {
            if (NetworkServer.active) NetworkServer.SendToReady(new Msg.AnimalRemove { Id = id });
        }

        private void OnPeerGored(int slot, Vector3 from, Vector3 push, float damage, bool charge)
        {
            foreach (var conn in NetworkServer.connections.Values)
                if (LocalWorldSync.SlotOf(conn) == slot && !(conn is LocalConnectionToClient))
                {
                    conn.Send(new Msg.PeerGore { From = from, Push = push, Damage = damage, Charge = charge });
                    return;
                }
        }

        private void OnPeerPinChanged(int slot, long wolfId, bool on)
        {
            foreach (var conn in NetworkServer.connections.Values)
                if (LocalWorldSync.SlotOf(conn) == slot && !(conn is LocalConnectionToClient))
                {
                    conn.Send(new Msg.PeerPin { WolfId = wolfId, On = on });
                    return;
                }
        }

        private void OnPinEscapeRequested(long wolfId)
        {
            if (NetworkClient.isConnected && !NetworkServer.active) NetworkClient.Send(new Msg.PinEscape { WolfId = wolfId });
        }

        private void OnHitRequested(long id, Vector3 blow, Vector3 point)
        {
            if (NetworkClient.isConnected) NetworkClient.Send(new Msg.AnimalHit { Id = id, Blow = blow, Point = point });
        }

        private void OnStartleRequested(Vector3 point)
        {
            if (NetworkClient.isConnected) NetworkClient.Send(new Msg.AnimalStartle { Point = point });
        }

        private void OnClaimRequested(long id)
        {
            if (NetworkClient.isConnected) NetworkClient.Send(new Msg.AnimalClaim { Id = id });
        }

        // 덤불 열매(12-08): 참가자는 방장에게 묻고, 방장이 딴 것은 모두에게 알린다.
        private void OnBerryClaimRequested(Vector3Int key)
        {
            if (NetworkClient.isConnected) NetworkClient.Send(new Msg.BerryClaim { Key = key });
        }

        private void OnBerryPicked(Vector3Int key, float left)
        {
            if (NetworkServer.active) NetworkServer.SendToReady(new Msg.BerryPicked { Key = key, Left = left, By = LocalSession.Slot });
        }

        // 다 딴 덤불이 사라짐(12-11): 방장은 바로 모두에게, 참가자는 방장에게 보내 방장이 모두에게 전한다.
        private void OnBushCleared(Vector3Int key, float left)
        {
            var msg = new Msg.BushCleared { Key = key, Left = left, By = LocalSession.Slot };
            if (NetworkServer.active) NetworkServer.SendToReady(msg);
            else if (NetworkClient.isConnected) NetworkClient.Send(msg);
        }

        // 잔가지·풀잎 훑기: 참가자만 방장에게 알린다(방장 자신의 가방은 장부를 거치지 않음).
        // 꺾은 횟수는 방장이 세어 모두에게 알린다(덤불이 모두에게 같은 크기로 보이게).
        private void OnBushStripped(Vector3Int key, int count)
        {
            var msg = new Msg.BushStripped { Key = key, Count = count };
            if (NetworkServer.active) NetworkServer.SendToReady(msg);
            else if (NetworkClient.isConnected) NetworkClient.Send(msg);
        }

        // 손질한 자리의 뼈(12-09): 방장은 바로 모두에게, 참가자는 방장에게 보내 방장이 모두에게 전한다.
        private void OnRemainsLeft(Vector3 point, float size, int seed, CarcassRemains.Kind kind, bool dry)
        {
            var msg = new Msg.RemainsLeft { Point = point, Size = size, Seed = seed, Kind = (byte)kind, By = LocalSession.Slot, Dry = dry };
            if (NetworkServer.active) NetworkServer.SendToReady(msg);
            else if (NetworkClient.isConnected) NetworkClient.Send(msg);
        }

        // ================= 늦게 들어온 사람 =================

        /// <summary>방장: 지금 있는 동물(살아 있는 것과 아무도 가져가지 않은 쓰러진 몸)을 보낸다.</summary>
        public void SendSnapshot(NetworkConnectionToClient conn)
        {
            if (_field == null || !_field.WildlifeReady) return;
            _field.CollectAnimals(_animals);
            foreach (var a in _animals) conn.Send(SpawnMessage(a));
            // 비어 있는 덤불.
            _field.CollectPickedBushes(_bushKeys, _bushLefts);
            for (int i = 0; i < _bushKeys.Count; i++) conn.Send(new Msg.BerryPicked { Key = _bushKeys[i], Left = _bushLefts[i], By = -1 });
            // 가지를 꺾어 작아진 덤불.
            _field.CollectBushStrips(_bushKeys, _bushStrips);
            for (int i = 0; i < _bushKeys.Count; i++) conn.Send(new Msg.BushStripped { Key = _bushKeys[i], Count = _bushStrips[i] });
            // 다 따서 사라진 덤불.
            _field.CollectClearedBushes(_bushKeys, _bushLefts);
            for (int i = 0; i < _bushKeys.Count; i++) conn.Send(new Msg.BushCleared { Key = _bushKeys[i], Left = _bushLefts[i], By = -1 });
            // 손질한 자리에 남아 있는 뼈.
            _field.CollectRemains(_remains);
            foreach (var r in _remains) conn.Send(new Msg.RemainsLeft { Point = r.Point, Size = r.Size, Seed = r.Seed, Kind = (byte)r.Species, Age = r.Age, By = -1, Dry = r.Dry });
            // 헤엄치는 물고기.
            _field.CollectFish(_fishIds, _fishPositions, _fishRotations);
            for (int i = 0; i < _fishIds.Count; i++)
                conn.Send(new Msg.FishSpawn { Id = _fishIds[i], Position = _fishPositions[i], Rotation = _fishRotations[i] });
        }

        private readonly List<CarcassRemains.Entry> _remains = new List<CarcassRemains.Entry>();

        private readonly List<Vector3Int> _bushKeys = new List<Vector3Int>();
        private readonly List<float> _bushLefts = new List<float>();
        private readonly List<int> _bushStrips = new List<int>();

        // ================= 메시지 처리기 =================

        public static void RegisterServerHandlers()
        {
            ServerTaken.Clear();
            NetworkServer.ReplaceHandler<Msg.AnimalHit>((conn, msg) =>
            {
                if (conn is LocalConnectionToClient) return; // 방장 자신은 이미 판정했다
                var field = Instance?._field;
                if (field == null) return;
                // 방장 판정(B7): 거리·무기·맞은 자리·공격 간격. 거절하면 맞지 않은 것으로 둔다(맞힌 사람 화면은 깜빡이기만 했음).
                Vector3? at = field.TryGetAnimalPosition(msg.Id, out var position) ? position : (Vector3?)null;
                if (!HostAuthority.HostAuthorityServer.AllowAnimalHit(conn, msg.Id, at, msg.Blow, msg.Point)) return;
                field.ApplyHit(msg.Id, msg.Blow, msg.Point);
            });
            NetworkServer.ReplaceHandler<Msg.AnimalStartle>((conn, msg) =>
            {
                if (conn is LocalConnectionToClient) return;
                // 방장 판정: 화살이 떨어질 수 있는 거리인지. 늑대에게서 빠져나오기(PinEscape)는 깔린 사람 번호를 이미 본다.
                if (!HostAuthority.HostAuthorityServer.InReach(conn, msg.Point, HostAuthority.ReachRule.Startle, "동물 놀라게 하기")) return;
                Instance?._field?.ApplyStartle(msg.Point);
            });
            NetworkServer.ReplaceHandler<Msg.AnimalClaim>(OnServerClaim);
            NetworkServer.ReplaceHandler<Msg.PinEscape>((conn, msg) =>
            {
                if (conn is LocalConnectionToClient) return;
                Instance?._field?.ApplyPinEscape(LocalWorldSync.SlotOf(conn), msg.WolfId);
            });
            NetworkServer.ReplaceHandler<Msg.BerryClaim>(OnServerBerryClaim);
            NetworkServer.ReplaceHandler<Msg.BushCleared>((conn, msg) =>
            {
                if (conn is LocalConnectionToClient) return; // 방장 자신은 이미 적용하고 모두에게 보냈다
                var field = Instance?._field;
                if (field == null || !field.TryGetBush(msg.Key, out var center, out float radius)) return;
                // 덤불은 크기가 제각각이라 가장자리까지 잰다(열매 따기 AllowBerry와 같게). 가운데까지 재면 큰 덤불에서 거절된다.
                if (!HostAuthority.HostAuthorityServer.InReach(conn, center, HostAuthority.ReachRule.Berry + radius, "덤불")) return;
                float left = Mathf.Clamp(msg.Left, 1f, IslandField.BushClearSecondsMax);
                field.ApplyBushCleared(msg.Key, left);
                NetworkServer.SendToReady(new Msg.BushCleared { Key = msg.Key, Left = left, By = LocalWorldSync.SlotOf(conn) });
            });
            // 잔가지·풀잎 훑기: 손이 닿으면 바닥에 떨어질 수 있는 만큼 장부에 적는다(12-22부터 바닥에 떨어짐. 다가간 뒤 떨어지므로 길게).
            // 가방에 들어오는 것은 줍기를 허락할 때 따로 적는다.
            NetworkServer.ReplaceHandler<Msg.BushStripped>((conn, msg) =>
            {
                if (conn is LocalConnectionToClient) return;
                var field = Instance?._field;
                if (field == null || !field.TryGetBush(msg.Key, out var center, out float radius)) return;
                if (!HostAuthority.HostAuthorityServer.InReach(conn, center, HostAuthority.ReachRule.Berry + radius, "덤불 훑기")) return;
                HostAuthority.HostAuthorityServer.ExpectDrops(conn, ResourceType.Twig, IslandField.TwigsPerStripMax, StripGrantSeconds);
                HostAuthority.HostAuthorityServer.ExpectDrops(conn, ResourceType.Herb, IslandField.HerbsPerStripMax, StripGrantSeconds);
                NetworkServer.SendToReady(new Msg.BushStripped { Key = msg.Key, Count = field.CountBushStrip(msg.Key) });
            });
            // 물고기: 참가자가 잡은 것은 방장 화면에서 없애고(FishRemoved로 모두에게 알려짐), 놀라게 한 것은 흩어지게 한다.
            NetworkServer.ReplaceHandler<Msg.FishCatch>((conn, msg) =>
            {
                if (conn is LocalConnectionToClient) return;
                var field = Instance?._field;
                // 방장 판정: 물고기 번호가 있으면 방장 물속에 있는지, 잡은 자리가 닿는 거리인지, 창·낚싯대가 있는지,
                // 낚싯대는 너무 자주 잡지 않는지. 허락하면 그 사람이 가방에 넣고, 아니면 놓친 것으로 한다.
                Vector3? fish = msg.Id != 0 && field != null && field.TryGetFishPosition(msg.Id, out var position) ? position : (Vector3?)null;
                // 종류는 방장 물속의 그 물고기를 따른다. 없애기 전에 읽는다.
                var type = field != null ? field.CaughtSpecies(msg.Id, msg.Point) : ResourceType.Salmon;
                bool ok = HostAuthority.HostAuthorityServer.AllowFishCatch(conn, msg.Id, fish, msg.Point, msg.Rod, type);
                if (ok && msg.Id != 0) field?.RemoveFish(msg.Id);
                conn.Send(new Msg.FishLanded { Ok = ok, Rod = msg.Rod, Type = (int)type });
            });
            NetworkServer.ReplaceHandler<Msg.FishScare>((conn, msg) =>
            {
                if (conn is LocalConnectionToClient) return;
                if (!HostAuthority.HostAuthorityServer.InReach(conn, msg.Point, HostAuthority.ReachRule.FishScare, "물고기 겁주기")) return;
                Instance?._field?.ApplyFishScare(msg.Point, msg.Radius);
            });
            NetworkServer.ReplaceHandler<Msg.FishLure>((conn, msg) =>
            {
                if (conn is LocalConnectionToClient) return;
                // 자주 오므로 기록 없이 거른다: 낚싯대·창이 닿지 않는 곳으로 물고기를 끌어모으지 못하게.
                if (!HostAuthority.HostAuthorityServer.Near(conn, msg.Point, HostAuthority.ReachRule.Fish)) return;
                Instance?._field?.SetPeerLure(LocalWorldSync.SlotOf(conn), msg.Point);
            });
            NetworkServer.ReplaceHandler<Msg.RemainsLeft>((conn, msg) =>
            {
                if (conn is LocalConnectionToClient) return; // 방장 자신은 이미 남기고 모두에게 보냈다
                if (!HostAuthority.HostAuthorityServer.InReach(conn, msg.Point, HostAuthority.ReachRule.Corpse, "손질 자국")) return;
                // 크기는 동물 중 가장 큰 것 근처로 막는다(잘못 온 값으로 거대한 뼈가 생기지 않게).
                float size = Mathf.Clamp(msg.Size, .1f, 2f);
                if (msg.Kind > (byte)CarcassRemains.Kind.Rabbit) return;
                Instance?._field?.ApplyRemains(msg.Point, size, msg.Seed, (CarcassRemains.Kind)msg.Kind, 0, msg.Dry);
                NetworkServer.SendToReady(new Msg.RemainsLeft { Point = msg.Point, Size = size, Seed = msg.Seed, Kind = msg.Kind, By = LocalWorldSync.SlotOf(conn), Dry = msg.Dry });
            });
        }

        // 먼저 말한 사람이 딴다. 방장 덤불은 여기서 비우고, 모두에게 알린다(딴 사람은 그 소식을 받고 따는 동작·열매를 얻음).
        private static void OnServerBerryClaim(NetworkConnectionToClient conn, Msg.BerryClaim msg)
        {
            var field = Instance?._field;
            if (field == null) return;
            // 방장 판정: 덤불에 손이 닿는지. 멀면 다른 사람이 딴 것처럼 거절한다(덤불은 그대로).
            Vector3? center = field.TryGetBush(msg.Key, out var at, out float radius) ? at : (Vector3?)null;
            if (!HostAuthority.HostAuthorityServer.AllowBerry(conn, center, radius, IslandField.BerriesPerPickMax))
            {
                conn.Send(new Msg.BerryDenied { Key = msg.Key });
                return;
            }
            if (!field.ApplyBerryClaim(msg.Key))
            {
                conn.Send(new Msg.BerryDenied { Key = msg.Key });
                return;
            }
            NetworkServer.SendToReady(new Msg.BerryPicked { Key = msg.Key, Left = IslandField.BerryRegrowSeconds, By = LocalWorldSync.SlotOf(conn) });
        }

        private static readonly List<(ResourceType Type, int Amount)> ButcherYield = new List<(ResourceType Type, int Amount)>();

        // 먼저 말한 사람이 가져간다. 방장 화면은 여기서 바로 적용하고, 모두에게 알린다.
        private static void OnServerClaim(NetworkConnectionToClient conn, Msg.AnimalClaim msg)
        {
            if (ServerTaken.Contains(msg.Id)) return;
            // 방장 판정(C7): 쓰러진 몸이 손 닿는 곳에 있는지. 아니면 그 사람에게만 알려 가까이 가서 다시 묻게 한다.
            var field = Instance?._field;
            Vector3? at = field != null && field.IsAnimalDead(msg.Id) && field.TryGetAnimalPosition(msg.Id, out var position) ? position : (Vector3?)null;
            if (!HostAuthority.HostAuthorityServer.AllowCorpseTake(conn, at))
            {
                conn.Send(new Msg.AnimalClaimDenied { Id = msg.Id });
                return;
            }
            ServerTaken.Add(msg.Id);
            // 장부: 이 몸을 손질하면 바닥에 나올 고기·가죽. 들고 가서 나중에 손질할 수 있어 오래 기다린다.
            if (field != null && field.TryGetButcherYield(msg.Id, ButcherYield))
                foreach (var (type, amount) in ButcherYield)
                    HostAuthority.HostAuthorityServer.ExpectDrops(conn, type, amount, HostAuthority.HostAuthorityServer.CorpseSeconds);
            int by = LocalWorldSync.SlotOf(conn);
            Instance?._field?.ApplyTaken(msg.Id, by == LocalSession.Slot);
            NetworkServer.SendToReady(new Msg.AnimalTaken { Id = msg.Id, By = by });
        }

        public static void RegisterClientHandlers()
        {
            // 방장 PC에도 같은 메시지가 오지만, 방장은 이미 자기 동물에 적용했다.
            NetworkClient.ReplaceHandler<Msg.AnimalSpawn>(msg =>
            {
                if (NetworkServer.active) return;
                var a = new WildlifeAnimal { Id = msg.Id, Kind = (WildlifeKind)msg.Kind, Position = msg.Position, Rotation = msg.Rotation, Dead = msg.Dead, DeadAge = msg.DeadAge };
                Instance?.Apply(f => f.SpawnRemote(a));
            });
            NetworkClient.ReplaceHandler<Msg.AnimalPoses>(msg =>
            {
                if (NetworkServer.active || msg.Ids == null) return;
                var sync = Instance;
                if (sync == null || sync._field == null || !sync._field.WildlifeReady) return; // 위치는 다음 것이 곧 온다
                int count = Mathf.Min(msg.Ids.Length, Mathf.Min(msg.Positions?.Length ?? 0, msg.Rotations?.Length ?? 0));
                for (int i = 0; i < count; i++)
                    sync._field.SetAnimalPose(msg.Ids[i], msg.Positions[i], msg.Rotations[i], msg.Acts != null && i < msg.Acts.Length ? msg.Acts[i] : (byte)0);
            });
            NetworkClient.ReplaceHandler<Msg.AnimalKill>(msg =>
            {
                if (NetworkServer.active) return;
                Instance?.Apply(f => f.KillRemote(msg.Id, msg.Blow, msg.Point));
            });
            NetworkClient.ReplaceHandler<Msg.AnimalRemove>(msg =>
            {
                if (NetworkServer.active) return;
                Instance?.Apply(f => f.RemoveRemote(msg.Id));
            });
            NetworkClient.ReplaceHandler<Msg.AnimalClaimDenied>(msg => Instance?._field?.ApplyClaimDenied(msg.Id));
            NetworkClient.ReplaceHandler<Msg.AnimalTaken>(msg =>
            {
                if (NetworkServer.active) return;
                bool mine = msg.By == LocalSession.Slot;
                Instance?.Apply(f => f.ApplyTaken(msg.Id, mine));
            });
            NetworkClient.ReplaceHandler<Msg.BerryPicked>(msg =>
            {
                if (NetworkServer.active) return;
                bool mine = msg.By == LocalSession.Slot;
                Instance?.Apply(f => f.ApplyBerryPicked(msg.Key, msg.Left, mine));
            });
            NetworkClient.ReplaceHandler<Msg.FishLanded>(msg =>
            {
                if (NetworkServer.active) return;
                Instance?.Apply(f => f.ApplyFishLanded(msg.Ok, msg.Rod, (ResourceType)msg.Type));
            });
            NetworkClient.ReplaceHandler<Msg.BushStripped>(msg =>
            {
                if (NetworkServer.active) return;
                Instance?.Apply(f => f.ApplyBushStrips(msg.Key, msg.Count));
            });
            NetworkClient.ReplaceHandler<Msg.BushCleared>(msg =>
            {
                // 방장은 이미 적용했고, 사라지게 한 본인도 자기 화면에 이미 적용했다.
                if (NetworkServer.active || msg.By == LocalSession.Slot) return;
                Instance?.Apply(f => f.ApplyBushCleared(msg.Key, msg.Left));
            });
            NetworkClient.ReplaceHandler<Msg.BerryDenied>(msg =>
            {
                if (NetworkServer.active) return;
                Instance?.Apply(f => f.ApplyBerryDenied(msg.Key));
            });
            NetworkClient.ReplaceHandler<Msg.RemainsLeft>(msg =>
            {
                // 방장은 이미 남겼고, 손질한 본인도 자기 화면에 이미 남겼다.
                if (NetworkServer.active || msg.By == LocalSession.Slot) return;
                Instance?.Apply(f => f.ApplyRemains(msg.Point, msg.Size, msg.Seed, (CarcassRemains.Kind)msg.Kind, msg.Age, msg.Dry));
            });
            NetworkClient.ReplaceHandler<Msg.PeerGore>(msg =>
            {
                if (NetworkServer.active) return;
                Instance?.Apply(f => f.ApplyGore(msg.From, msg.Push, msg.Damage, msg.Charge));
            });
            NetworkClient.ReplaceHandler<Msg.FishSpawn>(msg =>
            {
                if (NetworkServer.active) return;
                Instance?.Apply(f => f.SpawnFishRemote(msg.Id, msg.Position, msg.Rotation));
            });
            NetworkClient.ReplaceHandler<Msg.FishPoses>(msg =>
            {
                if (NetworkServer.active || msg.Ids == null) return;
                var sync = Instance;
                if (sync == null || sync._field == null || !sync._field.WildlifeReady) return; // 위치는 다음 것이 곧 온다
                int count = Mathf.Min(msg.Ids.Length, Mathf.Min(msg.Positions?.Length ?? 0, msg.Rotations?.Length ?? 0));
                for (int i = 0; i < count; i++) sync._field.SetFishPose(msg.Ids[i], msg.Positions[i], msg.Rotations[i]);
            });
            NetworkClient.ReplaceHandler<Msg.FishRemove>(msg =>
            {
                if (NetworkServer.active) return;
                Instance?.Apply(f => f.RemoveFish(msg.Id));
            });
            NetworkClient.ReplaceHandler<Msg.PeerPin>(msg =>
            {
                if (NetworkServer.active) return;
                Instance?.Apply(f => f.ApplyPeerPin(msg.WolfId, msg.On));
            });
        }
    }
}
